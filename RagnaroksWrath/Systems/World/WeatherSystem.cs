using System;
using System.Collections.Generic;
using HarmonyLib;
using UnityEngine;
using RavenIron.RagnaroksWrath.Config;
using RavenIron.RagnaroksWrath.Core;
using RavenIron.RagnaroksWrath.Feedback;
using RavenIron.RagnaroksWrath.Net;

namespace RavenIron.RagnaroksWrath.Systems.World
{
    /// <summary>
    /// Gameplay-only weather, and Devastating Storms.
    ///
    /// RULE 4 IN FULL. This system READS weather and never selects it. Seasonality (RustyMods,
    /// 558K downloads) owns environment selection, and two mods forcing it on one client is a
    /// straight conflict where whoever patches last silently wins. The only line in this mod that
    /// can ever set `m_forceEnvironment` sits behind `StormsForceWeather`, default false, and
    /// exists for owners who run no weather mod at all.
    ///
    /// STORMS ARE REAL VANILLA EVENTS. A `RandomEvent` is appended to `RandEventSystem.m_events`
    /// and triggered by name, so it inherits vanilla's banner, timer, music and network
    /// replication — none of which we would get right by reimplementing. What we add is when it
    /// fires and what it means; what it looks like stays vanilla's. The one vanilla behaviour we
    /// switch OFF is pause-when-nobody-is-near: see `StormArea.ClockPausesWithNobodyInside`.
    ///
    /// STORMS ARE POSITIONAL, AND SO ARE THEIR EFFECTS. A vanilla event has a position and a
    /// range, so a storm 5 km away must not change fire risk here. Every multiplier this system
    /// exposes takes a position and answers for that spot, using <see cref="StormArea"/> — the
    /// same containment test vanilla uses for the banner, so the two cannot drift apart.
    /// </summary>
    public class WeatherSystem : IWorldSystem
    {
        /// <summary>
        /// Prefixed because event names share one namespace with the base game and every other
        /// mod, exactly like routed-RPC names. A collision here would have us triggering someone
        /// else's event, or them triggering ours.
        /// </summary>
        /// <remarks>
        /// The names and the roll live in <see cref="StormLook"/>, in Core, so the harness can pin
        /// them — a storm whose name stops being recognised reads as no storm at all. These two
        /// stay here because callers outside this file have always used them.
        /// </remarks>
        public const string StormEventName = StormLook.WetEventName;

        /// <summary>
        /// The dry storm's event, added 2026-09-18. A storm now rolls one of two looks per
        /// episode and the look has teeth: the wet one soaks and only the dry one can burn.
        /// With a sky forced, FireSystem gates on the ROLLED look — <see cref="StormIsDry"/> —
        /// and NOT on `EnvMan.IsWet()`, because a forced sky never reaches a dedicated server
        /// and the engine's weather there is not the storm's. See `LightningStrike.SkyAllows`.
        /// </summary>
        public const string StormDryEventName = StormLook.DryEventName;

        public string Name => "WeatherSystem";
        public bool Enabled => ModConfig.EnableWeather.Value;
        public float IntervalSeconds => ModConfig.WeatherIntervalSeconds.Value;

        // ---- read-only weather state -----------------------------------------------------

        /// <summary>Vanilla's current environment name, or "" before EnvMan exists. Read, never set.</summary>
        public static string CurrentEnvironment { get; private set; } = "";

        // ---- storm state -----------------------------------------------------------------

        public static bool StormActive { get; private set; }
        public static Vector3 StormCentre { get; private set; }
        public static float StormRange { get; private set; }

        /// <summary>
        /// Which look the live storm rolled. Derived from the ACTIVE EVENT'S NAME, never from the
        /// roll that started it, so it is correct on a pure client (which never rolls), correct
        /// after a server restart mid-storm (which re-reads vanilla's saved event), and correct
        /// for anyone who joins halfway through. Meaningless-but-harmless when
        /// StormsForceWeather is off: both events force nothing, so neither look is visible.
        /// </summary>
        public static bool StormIsDry { get; private set; }

        /// <summary>World closing (WorldTick.EndWorld): drop the static state the old world left.</summary>
        internal static void ResetWorldState()
        {
            CurrentEnvironment = "";
            StormActive = false;
            StormIsDry = false;
            StormCentre = Vector3.zero;
            StormRange = 0f;
            _live = null;
        }

        /// <summary>True for either storm event. Liveness must accept both names, or a dry storm reads as no storm.</summary>
        public static bool IsStormEvent(string eventName) => StormLook.IsStorm(eventName);

        private float _sinceStormEnded;
        private readonly System.Random _rng = new System.Random();

        // Wild-anchor machinery (0.26.0): scratch for Homestead's sector scan, the
        // filtered candidate list, and a latch so a held storm logs its hold once per
        // episode instead of every tick it stays overdue.
        private readonly List<ZDO> _sectorScratch = new List<ZDO>(256);
        private readonly List<ZDO> _wildCandidates = new List<ZDO>(8);
        private bool _holdLogged;

        // Latches for the two other reasons a due storm waits: another event holds vanilla's
        // single event slot, or our storm event is missing from the list. Logged once each.
        private bool _eventHoldLogged;
        private bool _missingEventLogged;

        /// <summary>Valkyrie's Cargo's merchant visit (its CargoEvent.Name). Named only so the
        /// hold line can say what it waited for; the hold applies to every event that is not ours.</summary>
        private const string ValkyriesCargoEventName = "valkyries_cargo";

        /// <summary>
        /// RandEventSystem.m_randomEvent is PRIVATE, so liveness comes through a cached field
        /// accessor per rule 5 — publicized assemblies are compile-time only and Mono refuses the
        /// direct access at runtime. Everything else we need off the event (m_name, m_pos,
        /// m_eventRange) is genuinely public, so this is the only private member touched.
        /// </summary>
        private static AccessTools.FieldRef<RandEventSystem, RandomEvent> _activeEventRef;
        private static bool _activeEventResolved;

        public void Initialise()
        {
            _live = this;

            RagnaroksWrath.Log.LogInfo(
                $"[{Name}] storms every {ModConfig.StormMinIntervalSeconds.Value:F0}-" +
                $"{ModConfig.StormMaxIntervalSeconds.Value:F0}s, duration " +
                $"{ModConfig.StormDurationSeconds.Value:F0}s, range {ModConfig.StormRangeMeters.Value:F0}m, " +
                $"forceWeather={ModConfig.StormsForceWeather.Value}.");

            // Info, not a warning, since 2026-09-03: the sky is set through vanilla's own event
            // override, which EnvMan consults BEFORE the biome weather list. Seasonality only
            // rewrites that list (decompiled, then seen by eye), so the two coexist. A weather mod
            // that patches the override path itself is a different story, hence the last clause.
            if (ModConfig.StormsForceWeather.Value)
                RagnaroksWrath.Log.LogInfo(
                    $"[{Name}] StormsForceWeather is ON: each storm rolls one of two skies through " +
                    $"vanilla's event override, which outranks the biome weather list - wet " +
                    $"'{ModConfig.StormForcedEnvironment.Value}' or dry " +
                    $"'{ModConfig.StormDryEnvironment.Value}', dry {ModConfig.StormDryChance.Value:P0} " +
                    "of the time. Both throw lightning; only the dry one's bolts can start fires. " +
                    "Coexists with Seasonality (verified 2026-09-03); a mod that patches the " +
                    "override path itself may still win.");
        }

        public void Tick(float deltaSeconds)
        {
            bool wasActive = StormActive;

            ReadWeather();
            RefreshStormState();

            // The sky is the evidence. Naming the environment at both ends of a storm is what
            // turns "we did not force weather" from a claim into something a log can settle:
            // with StormsForceWeather off these follow vanilla's own cycle, and a value that
            // snapped to ThunderStorm on start and back afterwards would be visible here.
            if (StormActive != wasActive) ReportTransition();

            // Only the authority schedules. A client running this would fire storms into its own
            // copy of the world and nowhere else - the same failure shape as a console command
            // executing where it was typed.
            if (!RagnaroksWrath.IsSimulationAuthority()) return;

            if (StormActive)
            {
                _sinceStormEnded = 0f;
                return;
            }

            // The clock only runs while somebody is online. Accruing on an empty server meant
            // the interval was long past its maximum by the time anyone connected, so the storm
            // fired the instant their character ZDO appeared — while they were still on the
            // loading screen, with no HUD to show the announcement to. A storm nobody can see is
            // worse than a storm slightly delayed.
            if (!TryPickStormCentre(out Vector3 centre)) return;

            _sinceStormEnded += deltaSeconds;
            if (_sinceStormEnded < ModConfig.StormMinIntervalSeconds.Value) return;

            // Between the min and max interval the chance ramps from 0 to 1, so a storm is
            // guaranteed by the max rather than merely likely. A flat per-tick roll has a long
            // tail: with bad luck a server could go a real day without one and it would look
            // broken rather than unlucky.
            float span = Math.Max(1f, ModConfig.StormMaxIntervalSeconds.Value - ModConfig.StormMinIntervalSeconds.Value);
            float progress = (_sinceStormEnded - ModConfig.StormMinIntervalSeconds.Value) / span;
            if (_rng.NextDouble() > progress) return;

            // Vanilla has ONE event slot, and SetRandomEvent ends whatever is in it (decompiled
            // 1.0.15: SetActiveEvent(null, end: true), then OnStop). So a storm started now would
            // cut short a raid at someone's base, or Valkyrie's Cargo's merchant mid-trade. The
            // storm waits with its accrual intact and breaks once the slot is free.
            string other = ForeignEventName();
            if (other != null)
            {
                if (!_eventHoldLogged)
                {
                    _eventHoldLogged = true;
                    RagnaroksWrath.Log.LogInfo(
                        $"[{Name}] storm holds - another event is running ('{other}'" +
                        (other == ValkyriesCargoEventName ? ", Valkyrie's Cargo's merchant visit" : "") +
                        "); it breaks when that event ends.");
                }
                return;
            }
            _eventHoldLogged = false;

            // The roll succeeded — the storm WANTS to fire. Only now pay for the wild
            // filter (0.26.0): a storm anchored on a player at their homestead announces
            // drama it structurally cannot deliver — lightning grounds out on the standoff
            // and cleared base ground gives fire nothing to eat — so the anchor must be a
            // player out in the wild. If everyone online is behind their own walls, the
            // overdue storm HOLDS with its accrual intact: the sky breaks the moment
            // somebody steps back out. Deliberately checked after the roll so the scan
            // costs nothing on the quiet ticks.
            if (ModConfig.StormAvoidBaseMeters.Value > 0f)
            {
                if (!TryPickWildCentre(out Vector3 wild))
                {
                    if (ModConfig.VerboseLogging.Value && !_holdLogged)
                    {
                        _holdLogged = true;
                        RagnaroksWrath.Log.LogInfo(
                            $"[{Name}] storm holds — every player is at a homestead; " +
                            "it breaks when someone steps into the wild.");
                    }
                    return;
                }
                centre = wild;
            }

            _holdLogged = false;
            StartStorm(centre);
        }

        // ---- weather, read-only ----------------------------------------------------------

        private static void ReadWeather()
        {
            EnvMan env = EnvMan.instance;
            if (env == null) return;

            try
            {
                EnvSetup current = env.GetCurrentEnvironment();
                CurrentEnvironment = current != null ? current.m_name : "";
            }
            catch (Exception ex)
            {
                RagnaroksWrath.Log.LogWarning($"[WeatherSystem] could not read environment: {ex.Message}");
            }
        }

        // ---- storms ----------------------------------------------------------------------

        /// <summary>
        /// Append our storm to the event list. Called from a prefix on RandEventSystem.Awake,
        /// which only assigns m_instance and never touches m_events, so the serialized list is
        /// already populated by the time we see it.
        ///
        /// Idempotent: Awake runs once per world load, and appending a second copy would leave
        /// vanilla able to pick either.
        /// </summary>
        public static void RegisterStormEvent(RandEventSystem system)
        {
            if (system == null) return;

            // TWO events, one per storm look, and the reason is worth reading before touching
            // this. Vanilla syncs the active event BY NAME and nothing else: SendCurrentRandomEvent
            // invokes the "SetEvent" RPC with m_randomEvent.m_name, and the receiving client calls
            // SetRandomEventByName -> GetEvent(name), which walks THAT CLIENT'S OWN m_events list
            // and reads THAT CLIENT'S OWN m_forceEnvironment (all four bodies decompile-verified
            // 2026-09-18). So a server that rolls the dry storm cannot hand a client an
            // environment - but it can hand it a NAME, and the client resolves its own sky from
            // it. That is why a per-storm random look needs no new networking at all, and why
            // trying to sync the environment string instead would fight the engine.
            //
            // CONSEQUENCE: both events must be registered on EVERY machine, unconditionally, even
            // when StormsForceWeather is off and the two are identical in effect. GetEvent returns
            // null for a name it does not have, and SetRandomEvent(null) means that player simply
            // gets NO STORM while everyone else has one. A client on an older version that knows
            // only the original name sees exactly that if the server rolls dry - VersionSync
            // already warns on mismatch, which is the machinery for it.
            RegisterOne(system, StormEventName,    Wet: true);
            RegisterOne(system, StormDryEventName, Wet: false);
        }

        private static bool _lastPushLogged;

        /// <summary>
        /// Push the storm settings in effect on this machine into the two registered events, in
        /// place. This is what makes the sky, the duration and the range LIVE: the events were
        /// built once at world load. A storm already running is a COPY of one of them, so it is
        /// edited too; EnvMan asks that copy for its forced sky each time it picks an environment,
        /// and the copy's own timer reads the duration each frame.
        ///
        /// Called when a baked setting changes: a config edit, the `wrath storm` command, a
        /// configuration manager, or ServerSync applying the server's value on a client (which
        /// raises SettingChanged like any other change). Walks the public `m_events` list rather
        /// than vanilla's private lookup (rule 5), touches nothing but our two names, and does
        /// nothing when the world has no event system yet: the next registration reads the same
        /// settings.
        /// </summary>
        public static void RefreshStormEvents()
        {
            try
            {
                StormLive.Settings live = StormLive.FromConfig();

                RandEventSystem system = RandEventSystem.instance;
                if (system != null && system.m_events != null)
                {
                    // The registered events are only TEMPLATES. Vanilla runs an event from a copy
                    // (SetRandomEvent: `m_randomEvent = ev.Clone()`, decompiled 1.0.20 on
                    // 2026-11-17), and EnvMan asks that copy for its sky. So a storm already
                    // raging is changed only by editing the copy as well, on every machine, which
                    // is what the first cut of this missed: the owner toggled the sky mid-storm on
                    // Storm10 and it never moved, while the log said the change was live.
                    var targets = new List<RandomEvent>(3);
                    foreach (RandomEvent ev in system.m_events) targets.Add(ev);
                    RandomEvent running = ActiveEvent(system);
                    if (running != null && StormLook.IsStorm(running.m_name) && !targets.Contains(running)) targets.Add(running);

                    int changed = 0;
                    foreach (RandomEvent ev in targets)
                    {
                        if (ev == null || !StormLook.IsStorm(ev.m_name)) continue;

                        string sky = StormLive.SkyFor(live, ev.m_name == StormEventName);
                        if (Math.Abs(ev.m_duration - live.Duration) > 0.001f ||
                            Math.Abs(ev.m_eventRange - live.Range) > 0.001f ||
                            !string.Equals(ev.m_forceEnvironment, sky, StringComparison.Ordinal))
                        {
                            ev.m_duration = live.Duration;
                            ev.m_eventRange = live.Range;
                            ev.m_forceEnvironment = sky;
                            changed++;
                        }
                    }

                    if (changed > 0)
                        RagnaroksWrath.Log.LogInfo(
                            $"[WeatherSystem] storm settings now live on {changed} event(s)" +
                            (running != null && StormLook.IsStorm(running.m_name) ? ", the running storm included" : "") + ": " +
                            $"{(live.Force ? $"sky wet '{live.WetSky}' / dry '{live.DrySky}'" : "no sky forced")}, " +
                            $"duration {live.Duration:F0}s, range {live.Range:F0}m.");
                }
            }
            catch (Exception ex)
            {
                // A failed refresh must never take a config edit or a packet handler down with it.
                if (!_lastPushLogged)
                {
                    _lastPushLogged = true;
                    RagnaroksWrath.Log.LogWarning($"[WeatherSystem] could not push storm settings: {ex.Message}");
                }
            }
        }

        /// <param name="Wet">
        /// Which of the two looks this event carries. It selects a config key, nothing more: with
        /// StormsForceWeather off BOTH events force nothing and the distinction is invisible,
        /// which is the locked decision's default and stays that way.
        /// </param>
        private static void RegisterOne(RandEventSystem system, string name, bool Wet)
        {
            try
            {
                if (system.HaveEvent(name)) return;

                // The values this machine's events should carry. On a client that is the server's
                // config, through ServerSync, once the handshake has delivered it; until then its own.
                // Either way RefreshStormEvents pushes every later change into the live events.
                StormLive.Settings live = StormLive.FromConfig();

                var storm = new RandomEvent
                {
                    m_name = name,
                    m_enabled = true,

                    // We schedule storms ourselves, so vanilla's roll must not also pick this.
                    // Two schedulers for one event would double the rate and neither would know.
                    m_random = false,

                    m_duration = live.Duration,
                    m_eventRange = live.Range,

                    // A storm is weather, not a raid: it should reach wilderness, not only bases.
                    m_nearBaseOnly = false,

                    // OFF, deliberately. With it on, vanilla adds no time to the storm while
                    // nobody is inside it, so a storm everyone left never ended (0.27.5). Only
                    // name, time and position are saved, so a storm frozen in an older world
                    // picks this up on load and finishes the time it had left.
                    m_pauseIfNoPlayerInArea = StormArea.ClockPausesWithNobodyInside,

                    m_biome = (Heightmap.Biome)(-1),   // every biome

                    // Plain text, not "$tokens": we register no localisation, and vanilla
                    // renders an unknown token as visible garbage in the event banner.
                    m_startMessage = "A devastating storm rages",
                    m_endMessage = "The storm passes",

                    // THE LOCKED DECISION, in one line. Empty means the event runs with the
                    // player's real sky: full vanilla event, no environment override, no fight
                    // with Seasonality. The config below is the only thing that may fill it.
                    m_forceEnvironment = StormLive.SkyFor(live, Wet),
                };

                system.m_events.Add(storm);

                RagnaroksWrath.Log.LogInfo(
                    $"[WeatherSystem] registered event '{name}' ({(Wet ? "wet" : "dry")} look, " +
                    $"duration {storm.m_duration:F0}s, range {storm.m_eventRange:F0}m, " +
                    $"forceEnvironment='{storm.m_forceEnvironment}').");
            }
            catch (Exception ex)
            {
                RagnaroksWrath.Log.LogError($"[WeatherSystem] could not register storm event '{name}': {ex}");
            }
        }

        /// <summary>
        /// Log a storm's beginning or end, with its look and its multipliers, and tell everyone when
        /// it passes. Called from <see cref="Tick"/> when the refreshed state differs from the last
        /// tick's, and from <see cref="StartStorm"/> the moment this machine starts one. Since 0.27.5
        /// a storm runs out whether or not anyone is near it, so at the shortest legal duration (30 s)
        /// and the longest legal weather interval (60 s) it could otherwise begin and end between two
        /// ticks and never be reported, announced as passed, or seen by anything reading StormActive.
        /// </summary>
        private void ReportTransition()
        {
            // The multiplier a storm applies, reported at its own centre at both ends of its life.
            // This line USED to print fire risk and wind alongside plague spread, worded as though
            // all three drove gameplay, and it was cited as the in-game verification that they
            // did. They did not: only plague spread ever had a consumer, and printing the other
            // two next to it is how that went unnoticed for three weeks. Their settings
            // (StormFireRiskMultiplier, StormWindMultiplier) were retired in 0.28.0 rather than
            // left as dials that do nothing; a storm that makes fire worse is a feature to build,
            // not a number to print.
            Vector3 probe = StormCentre;

            // Whose sky is this? On a dedicated server CurrentEnvironment is the SERVER'S
            // own weather, which a forced storm never overrides — reading it as "the
            // storm's sky" is what made 'Clear' look normal under a ThunderStorm all
            // through the 2026-09-18 session. Name the owner of the value, always. With no
            // sky forced it is still not the storm's on a dedicated server: headless, EnvMan
            // never rolls weather at all (no camera), so it reads its startup default all run
            // unless a debug environment is forced — which vanilla's override path still honours
            // headless: FireFront's `fireweather force Rain` made it read 'Rain' on 2026-09-24.
            // This line said "so this IS the storm's" through 0.27.5, which was true only on a
            // listen host.
            string skyText = ModConfig.StormsForceWeather.Value
                ? $"clients see '{(StormIsDry ? ModConfig.StormDryEnvironment.Value : ModConfig.StormForcedEnvironment.Value)}'" +
                  $", this machine's own sky is '{CurrentEnvironment}' and is NOT the storm's"
                : "no sky forced, so the storm has the world's own weather" +
                  (RagnaroksWrath.IsDedicated()
                      ? $"; this server's own sky reads '{CurrentEnvironment}', but headless it never rolls " +
                        "weather (only a sky forced by command moves it), so lightning asks FireFront whether " +
                        "it rains where each bolt would land"
                      : $", '{CurrentEnvironment}' where this machine's player stands");

            RagnaroksWrath.Log.LogInfo(
                $"[{Name}] storm {(StormActive ? "began" : "ended")} - {(StormIsDry ? "DRY" : "wet")} " +
                $"look, {skyText} " +
                $"(forceWeather={ModConfig.StormsForceWeather.Value}); at the centre: " +
                $"plagueSpread x{PlagueSpreadMultiplierAt(probe):F2}.");

            // No line of our own when it ends: vanilla shows the event's end message ("The storm
            // passes") to every player still inside it, and nobody else has reason to hear it.
        }

        // ---- forced storms (`wrath storm start` / `stop`) -----------------------------------

        /// <summary>The live instance, so the console can drive it. Systems are rebuilt per world.</summary>
        private static WeatherSystem _live;

        /// <summary>
        /// Start a storm NOW, on the authority, skipping the schedule, the homestead hold and the
        /// interval. Refuses (and says why) rather than cutting another event short: vanilla has one
        /// event slot and starting ours would end a raid or Valkyrie's Cargo's merchant mid-visit.
        /// </summary>
        /// <param name="centre">Where to centre it; null picks a random online player.</param>
        /// <param name="dry">Force the look; null rolls StormDryChance as a scheduled storm does.</param>
        public static bool TryForceStart(Vector3? centre, bool? dry, out string message)
        {
            message = null;
            if (!RagnaroksWrath.IsSimulationAuthority()) { message = "storms start on the server only."; return false; }
            if (!ModConfig.EnableWeather.Value) { message = "weather is turned off (EnableWeather = false)."; return false; }
            WeatherSystem live = _live;
            if (live == null || RandEventSystem.instance == null) { message = "the world is not running yet."; return false; }

            RefreshStormState();
            if (StormActive) { message = $"a storm already rages at ({StormCentre.x:F0}, {StormCentre.z:F0}); `wrath storm stop` first."; return false; }
            string other = ForeignEventName();
            if (other != null) { message = $"another event is running ('{other}'); a storm would end it. Try again when it is over."; return false; }

            Vector3 at;
            if (centre.HasValue) at = centre.Value;
            else if (!live.TryPickStormCentre(out at)) { message = "nobody is online to centre a storm on; give coordinates: wrath storm start <x> <z>."; return false; }

            if (!live.StartStorm(at, dry)) { message = "the storm could not start; the server log says why."; return false; }
            message = $"a {(StormIsDry ? "dry" : "wet")} storm rages at ({at.x:F0}, {at.z:F0}) for " +
                      $"{ModConfig.StormDurationSeconds.Value:F0}s.";
            RagnaroksWrath.Log.LogInfo($"[WeatherSystem] storm forced by command: {message}");
            return true;
        }

        /// <summary>End our storm now. Never touches an event that is not ours.</summary>
        public static bool TryForceStop(out string message)
        {
            message = null;
            if (!RagnaroksWrath.IsSimulationAuthority()) { message = "storms stop on the server only."; return false; }
            RandEventSystem system = RandEventSystem.instance;
            if (system == null || _live == null) { message = "the world is not running yet."; return false; }

            RefreshStormState();
            if (!StormActive) { message = "no storm is raging."; return false; }

            system.ResetRandomEvent();   // public; ends the slot's event, which we just proved is ours
            RefreshStormState();
            if (StormActive) { message = "the storm did not end; the server log may say why."; return false; }
            _live.ReportTransition();    // "storm ended" in the log now rather than next tick (vanilla tells the players inside)
            _live._sinceStormEnded = 0f;
            message = "the storm is over.";
            RagnaroksWrath.Log.LogInfo("[WeatherSystem] storm ended by command.");
            return true;
        }

        /// <returns>True when the storm event was set.</returns>
        private bool StartStorm(Vector3 centre, bool? forceDry = null)
        {
            RandEventSystem system = RandEventSystem.instance;
            if (system == null) return false;

            // THE ROLL, and it happens exactly here: once per storm, on the authority, before the
            // event is named. Everything downstream - the clients' skies, our own liveness read,
            // whether lightning can strike - follows from the NAME this picks, because that name
            // is the only thing vanilla replicates. Rolling anywhere else (per tick, per client,
            // per query) would give two machines different storms. A forced storm may name its look.
            string eventName = forceDry.HasValue
                ? (forceDry.Value ? StormLook.DryEventName : StormLook.WetEventName)
                : StormLook.Roll(_rng.NextDouble(), ModConfig.StormDryChance.Value);
            bool dry = StormLook.IsDry(eventName);

            // GetEvent returns null for a name the list lacks, and SetRandomEvent(null) would end
            // whatever runs, start nothing, and still let us announce a storm. Refuse instead.
            if (!system.HaveEvent(eventName))
            {
                if (!_missingEventLogged)
                {
                    _missingEventLogged = true;
                    RagnaroksWrath.Log.LogError(
                        $"[WeatherSystem] storm event '{eventName}' is not in RandEventSystem's list " +
                        "(registration failed, or another mod rebuilt the list) - no storm will start.");
                }
                return false;
            }
            _missingEventLogged = false;

            try
            {
                system.SetRandomEventByName(eventName, centre);
            }
            catch (Exception ex)
            {
                RagnaroksWrath.Log.LogError($"[WeatherSystem] could not start storm: {ex.Message}");
                return false;
            }

            _sinceStormEnded = 0f;

            // No line of our own: vanilla's banner ("A devastating storm rages") reaches every
            // player inside the storm, and again whenever one walks in. Through 0.31.0 this also
            // told the whole server "A devastating storm gathers.", and players far from it read
            // that as a storm on them (owner, 2026-11-29). The storm belongs to those under it.

            // The look is named here because it is the difference between a storm that can start
            // fires and one that cannot, and because "no bolts fell" has two causes - a wet sky,
            // or lightning genuinely not rolling - that are indistinguishable without this line.
            // That exact ambiguity cost a round-trip on 2026-09-03.
            RagnaroksWrath.Log.LogInfo(
                ModConfig.StormsForceWeather.Value
                    ? $"[WeatherSystem] storm started at ({centre.x:F0}, {centre.z:F0}) - rolled " +
                      $"{(dry ? $"DRY ('{ModConfig.StormDryEnvironment.Value}'), so its bolts can start fires" : $"WET ('{ModConfig.StormForcedEnvironment.Value}'), so its bolts strike but start no fire")} " +
                      $"(StormDryChance {ModConfig.StormDryChance.Value:F2})."
                    : $"[WeatherSystem] storm started at ({centre.x:F0}, {centre.z:F0}) - rolled " +
                      $"{(dry ? "dry" : "wet")}, but StormsForceWeather is off so the sky is the " +
                      "world's own and the roll changes nothing visible. Lightning follows the " +
                      "world's weather where each bolt would land, as FireFront reads it.");

            // Report the beginning now rather than on the next tick, so the storm's end is always a
            // transition this system sees, however short the storm (see ReportTransition).
            bool wasActive = StormActive;
            RefreshStormState();
            if (StormActive != wasActive) ReportTransition();
            return true;
        }

        /// <summary>
        /// The name of a running event that is not one of our storms, or null when the slot is
        /// free (or holds our own storm). GetCurrentRandomEvent is public in 1.0.15.
        /// </summary>
        private static string ForeignEventName()
        {
            try
            {
                RandEventSystem system = RandEventSystem.instance;
                if (system == null) return null;   // Unity null: never use ?. on a UnityEngine.Object
                RandomEvent current = system.GetCurrentRandomEvent();
                if (current == null || IsStormEvent(current.m_name)) return null;
                return current.m_name ?? "";
            }
            catch (Exception ex)
            {
                RagnaroksWrath.Log.LogWarning($"[WeatherSystem] could not read the current event: {ex.Message}");
                return null;
            }
        }

        /// <summary>
        /// Somewhere a player actually is. Character ZDOs rather than Player instances, for the
        /// same reason BiomeStateSystem uses them: a dedicated server instantiates nothing where
        /// players are. Vanilla's own IsAnyPlayerInEventArea reads the same list.
        /// </summary>
        private bool TryPickStormCentre(out Vector3 centre)
        {
            centre = Vector3.zero;

            ZNet znet = ZNet.instance;
            if (znet == null) return false;

            try
            {
                List<ZDO> characters = znet.GetAllCharacterZDOS();
                if (characters == null || characters.Count == 0) return false;

                var valid = new List<ZDO>(characters.Count);
                for (int i = 0; i < characters.Count; i++)
                {
                    ZDO zdo = characters[i];
                    if (zdo != null && zdo.IsValid()) valid.Add(zdo);
                }

                if (valid.Count == 0) return false;

                centre = valid[_rng.Next(valid.Count)].GetPosition();
                return true;
            }
            catch (Exception ex)
            {
                RagnaroksWrath.Log.LogWarning($"[WeatherSystem] could not pick a storm centre: {ex.Message}");
                return false;
            }
        }

        /// <summary>
        /// A storm anchor out in the WILD: a random online player standing farther than
        /// `StormAvoidBaseMeters` from anything player-built. False when everyone online
        /// is at a homestead — the caller holds the storm rather than announcing one that
        /// cannot deliver. The scan fails OPEN inside Homestead (an uncheckable world
        /// counts as wild): a storm without lightning still carries wind, plague and the
        /// war, so a broken scan must dull the filter, never kill the weather.
        /// </summary>
        private bool TryPickWildCentre(out Vector3 centre)
        {
            centre = Vector3.zero;

            ZNet znet = ZNet.instance;
            if (znet == null) return false;

            try
            {
                List<ZDO> characters = znet.GetAllCharacterZDOS();
                if (characters == null || characters.Count == 0) return false;

                _wildCandidates.Clear();
                float radius = ModConfig.StormAvoidBaseMeters.Value;
                for (int i = 0; i < characters.Count; i++)
                {
                    ZDO zdo = characters[i];
                    if (zdo == null || !zdo.IsValid()) continue;
                    if (Homestead.IsNearPlayerBuilt(zdo.GetPosition(), radius, _sectorScratch,
                            resultWhenUncheckable: false)) continue;
                    _wildCandidates.Add(zdo);
                }

                if (_wildCandidates.Count == 0) return false;

                centre = _wildCandidates[_rng.Next(_wildCandidates.Count)].GetPosition();
                return true;
            }
            catch (Exception ex)
            {
                RagnaroksWrath.Log.LogWarning($"[WeatherSystem] wild-centre pick failed: {ex.Message}");
                return false;
            }
        }

        /// <summary>
        /// Refresh our view of whether a storm is running, from vanilla's own active event rather
        /// than from a timer of our own. Vanilla may pause a storm when nobody is in its area or
        /// clear it outright, and a second timer would keep insisting the storm was live while
        /// the banner had gone.
        /// </summary>
        private static void RefreshStormState()
        {
            RandEventSystem system = RandEventSystem.instance;
            if (system == null)
            {
                StormActive = false;
                return;
            }

            if (!_activeEventResolved)
            {
                try
                {
                    _activeEventRef = AccessTools.FieldRefAccess<RandEventSystem, RandomEvent>("m_randomEvent");
                    _activeEventResolved = _activeEventRef != null;
                }
                catch (Exception ex)
                {
                    // Do not latch the failure: keep retrying, per rule 5. If it never resolves,
                    // this line names the member so a moved API is obvious rather than silent.
                    RagnaroksWrath.Log.LogWarning(
                        $"[WeatherSystem] could not resolve RandEventSystem.m_randomEvent: {ex.Message}");
                    StormActive = false;
                    return;
                }
            }

            try
            {
                RandomEvent active = _activeEventRef(system);

                if (active == null || !IsStormEvent(active.m_name))
                {
                    StormActive = false;
                    return;
                }

                StormActive = true;
                StormIsDry = StormLook.IsDry(active.m_name);
                StormCentre = active.m_pos;
                StormRange = active.m_eventRange;
            }
            catch (Exception ex)
            {
                RagnaroksWrath.Log.LogWarning($"[WeatherSystem] could not read the active event: {ex.Message}");
                StormActive = false;
            }
        }

        /// <summary>
        /// The event vanilla is running right now (its private copy, see RefreshStormEvents), or
        /// null. Through the same cached accessor liveness uses, resolved here if it has not been.
        /// </summary>
        private static RandomEvent ActiveEvent(RandEventSystem system)
        {
            if (system == null) return null;
            if (!_activeEventResolved)
            {
                try
                {
                    _activeEventRef = AccessTools.FieldRefAccess<RandEventSystem, RandomEvent>("m_randomEvent");
                    _activeEventResolved = _activeEventRef != null;
                }
                catch { return null; }   // RefreshStormState names the member when this fails
            }
            return _activeEventResolved ? _activeEventRef(system) : null;
        }

        // ---- what a storm means, at a position -------------------------------------------

        /// <summary>True when <paramref name="position"/> is inside a running storm.</summary>
        public static bool IsStormAt(Vector3 position)
            => StormActive && StormArea.Contains(StormCentre, StormRange, position);

        /// <summary>Plague spread multiplier at a position. 1.0 outside a storm.</summary>
        public static float PlagueSpreadMultiplierAt(Vector3 position)
            => IsStormAt(position) ? ModConfig.StormPlagueSpreadMultiplier.Value : 1f;
    }
}
