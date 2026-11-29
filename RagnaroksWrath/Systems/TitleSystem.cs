using System;
using System.Collections.Generic;
using UnityEngine;
using RavenIron.RagnaroksWrath.Config;
using RavenIron.RagnaroksWrath.Core;
using RavenIron.RagnaroksWrath.Feedback;
using RavenIron.RagnaroksWrath.Net;
using RavenIron.RagnaroksWrath.Systems.World;

namespace RavenIron.RagnaroksWrath.Systems
{
    /// <summary>
    /// Earned titles, from world-sim events — POINTEDLY not from tracked stats. The locked
    /// decision: data mining is The Raven's Call's job, and per the reference sheets a server
    /// cannot read player stats anyway. Everything here is earned by being SOMEWHERE when the
    /// world DID something, which is exactly the data this mod already owns.
    ///
    /// The v1 titles, one per running system, so each is provable end to end today:
    ///
    ///  - Stormrider: inside a Devastating Storm's area while it rages.
    ///  - Plaguewalker: stood in a zone with plague at or past the spread threshold.
    ///  - Winterborn: a configurable stretch of time online through Winter.
    ///
    /// One title WORN per player. By default the latest earned wins — a title is where you have
    /// been lately. Since 2026-11-17 every title earned is also kept, and a player can choose which
    /// to wear (or none) with `wrath title`; a choice sticks until they change it. See TitleStore. The Winterborn clock is in-memory and resets on restart, accepted for v1:
    /// under-awarding a title is a shrug, double-awarding announcements is spam.
    /// </summary>
    public class TitleSystem : IWorldSystem
    {
        public string Name => "TitleSystem";
        public bool Enabled => ModConfig.EnableTitle.Value;
        public float IntervalSeconds => ModConfig.TitleIntervalSeconds.Value;

        public const string Stormrider = "Stormrider";
        public const string Plaguewalker = "Plaguewalker";
        public const string Winterborn = "Winterborn";

        /// <summary>How near another player must stand to see someone earn a title: the same
        /// reach as every other zone-local line this mod speaks.</summary>
        private const float TitleWitnessRadius = 64f;
        public const string Ashbringer = "Ashbringer";
        public const string Warden = "Warden";
        public const string Despoiler = "Despoiler";

        private readonly Dictionary<long, float> _winterSeconds = new Dictionary<long, float>(8);
        private readonly HashSet<long> _knownOnline = new HashSet<long>();
        private readonly HashSet<long> _seenThisTick = new HashSet<long>();

        // EVERY title awards on the RISING EDGE of its condition only (TitleEdge). The zonal
        // titles used to re-award every tick their condition held, so any two that held
        // together (a storm over plague, plague in winter, a grudge in the outbreak) swapped
        // back and forth every tick, each swap announced to everyone and saved to disk.
        // Edge-triggered, a title lands once and then cedes to whatever comes next.
        private readonly HashSet<long> _stormHeld = new HashSet<long>();
        private readonly HashSet<long> _plagueHeld = new HashSet<long>();
        private readonly HashSet<long> _winterbornHeld = new HashSet<long>();   // re-arms when winter ends
        private bool _sawWinter;   // this process has seen the current winter, so its end is real
        private readonly HashSet<long> _ashbringerHeld = new HashSet<long>();

        // Phase C's standing titles, edge-triggered for the same anti-flap reason.
        private readonly HashSet<long> _wardenHeld = new HashSet<long>();
        private readonly HashSet<long> _despoilerHeld = new HashSet<long>();
        private bool _storeLoaded;

        public void Initialise()
        {
            RagnaroksWrath.Log.LogInfo(
                $"[{Name}] titles: {Stormrider} (in a storm's area), {Plaguewalker} " +
                $"(plague >= {ModConfig.PlagueSpreadThreshold.Value:F2} underfoot), {Winterborn} " +
                $"({ModConfig.WinterbornSeconds.Value:F0}s online in Winter). Latest earned wins.");
        }

        public void Tick(float deltaSeconds)
        {
            // Registration is instance-keyed and cheap; doing it here keeps the server side
            // armed. Clients arm through the nameplate patch, which runs where they render.
            TitleSync.EnsureRegistered();

            if (!Persistence.IsLoaded) return;

            if (!_storeLoaded)
            {
                TitleStore.Load();
                _storeLoaded = TitleStore.IsLoaded;
            }
            if (!_storeLoaded) return;

            ZNet znet = ZNet.instance;
            if (znet == null) return;

            List<ZDO> characters;
            try { characters = znet.GetAllCharacterZDOS(); }
            catch { return; }
            if (characters == null) return;

            bool winter = SeasonSystem.Current == Season.Winter;
            if (!winter)
            {
                _winterSeconds.Clear();          // each winter's clock starts from zero, online or not

                // Everyone may earn Winterborn again next winter. Only on a winter we SAW end:
                // right after a boot the season can read as the Spring default for a tick
                // before it resolves, and clearing then would undo the persisted marks.
                if (_sawWinter) TitleStore.ClearWinterborn();
                _sawWinter = false;
            }
            else _sawWinter = true;
            float plagueThreshold = ModConfig.PlagueSpreadThreshold.Value;

            _seenThisTick.Clear();

            for (int i = 0; i < characters.Count; i++)
            {
                ZDO zdo = characters[i];
                if (zdo == null || !zdo.IsValid()) continue;

                // The identity long, not the session long — see PLAYER-IDENTITY-FACTS. A zero
                // means the ZDO predates SetPlayerID this session; skip rather than record it.
                long playerId = zdo.GetLong(ZDOVars.s_playerID, 0L);
                if (playerId == 0) continue;

                _seenThisTick.Add(playerId);
                Vector3 pos = zdo.GetPosition();

                // A newly appeared player gets the full title table replayed at them — their
                // cache started empty, and a nameplate that shows titles only for people who
                // earned one since you joined reads as broken.
                // The WORN titles, not the latest earned: a player who chose one must not have
                // their choice overwritten on everyone's screen each time somebody joins.
                if (_knownOnline.Add(playerId))
                    foreach (KeyValuePair<long, string> kv in TitleStore.AllShown())
                        TitleSync.Broadcast(kv.Key, kv.Value);

                // At most ONE award per player per tick: titles earned together resolve to the
                // last in this order (latest earned wins), announced once, saved once.
                string earned = null;

                if (TitleEdge.Rises(_stormHeld, playerId, WeatherSystem.IsStormAt(pos)))
                    earned = Stormrider;

                if (TitleEdge.Rises(_plagueHeld, playerId,
                        Persistence.Get(ZoneKey.FromWorldPos(pos)).Plague >= plagueThreshold))
                    earned = Plaguewalker;

                float winterSeconds = TitleEdge.WinterSeconds(_winterSeconds, playerId, winter, deltaSeconds);
                // Once per winter: re-arms when the season turns, and the clock restarts with it.
                // The persisted mark makes it once per winter across restarts too: the clock and
                // held set are in memory, so without it a restart mid-winter could award it again.
                if (TitleEdge.Rises(_winterbornHeld, playerId,
                        winter && winterSeconds >= ModConfig.WinterbornSeconds.Value)
                    && !TitleStore.WinterbornThisWinter(playerId))
                {
                    TitleStore.MarkWinterborn(playerId);
                    earned = Winterborn;
                }

                // Task 13 phase B: the land's grudge made visible to everyone. Harm is
                // all fire today, so the name is true; more harm writers may earn more
                // names later.
                if (ModConfig.EnableRivalry.Value && RivalryLedger.IsLoaded)
                {
                    // Re-arms once the land forgives.
                    if (TitleEdge.Rises(_ashbringerHeld, playerId,
                            RivalryLedger.MaxGrudgeFor(playerId, ModConfig.GrudgeScale.Value)
                            >= ModConfig.AshbringerGrudge.Value))
                        earned = Ashbringer;

                    // Phase C standing: holding enough zones' memory earns the name.
                    if (TitleEdge.Rises(_wardenHeld, playerId,
                            World.RivalrySystem.CareZonesHeld(playerId) >= ModConfig.WardenZonesHeld.Value))
                        earned = Warden;
                    if (TitleEdge.Rises(_despoilerHeld, playerId,
                            World.RivalrySystem.HarmZonesHeld(playerId) >= ModConfig.DespoilerZonesHeld.Value))
                        earned = Despoiler;
                }

                if (earned != null) Award(playerId, zdo, earned);
            }

            _knownOnline.RemoveWhere(id => !_seenThisTick.Contains(id));
        }

        private void Award(long playerId, ZDO zdo, string title)
        {
            if (TitleStore.Get(playerId) == title) return;   // latest-earned already this

            string wornBefore = TitleStore.Shown(playerId);
            TitleStore.Set(playerId, title);                  // also adds it to what they have earned
            string worn = TitleStore.Shown(playerId);

            // A player who chose a title keeps wearing it: the new one is earned and kept, and
            // they can switch to it with `wrath title`. Only auto (the default) puts it on.
            if (!string.Equals(wornBefore, worn, StringComparison.Ordinal))
                TitleSync.Broadcast(playerId, worn ?? "");

            string name = zdo.GetString(ZDOVars.s_playerName, "");
            RagnaroksWrath.Log.LogInfo($"[{Name}] {name} ({playerId}) earned {title}" +
                (worn == title ? "." : $"; still wearing {worn ?? "nothing"} by choice."));

            if (!ModConfig.AnnounceTitles.Value) return;

            // The earner hears it wherever they stand, and the players beside them see it happen.
            // Nobody else: a whole server told that one player became Winterborn was noise, and
            // the owner asked for it to stop (2026-11-29).
            MessageFeed.ToCharacter(zdo, worn == title
                ? $"You are now {title}."
                : $"You have earned {title}. Type /wrath title in chat to wear it.");

            // Reject the placeholder names the identity sheet warns about; an announcement
            // naming "Stranger" is worse than none.
            if (!string.IsNullOrEmpty(name) && name != "Stranger" && name != "...")
                MessageFeed.ToPlayersNear(zdo.GetPosition(), TitleWitnessRadius,
                    worn == title ? $"{name} is now {title}." : $"{name} has earned {title}.",
                    MessageFeed.Placement.TopLeft, exceptPlayerId: playerId);
        }
    }
}
