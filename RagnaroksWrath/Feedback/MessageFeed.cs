using System;
using System.Collections.Generic;
using UnityEngine;
using RavenIron.RagnaroksWrath.Config;

namespace RavenIron.RagnaroksWrath.Feedback
{
    /// <summary>
    /// The only way this mod speaks to players.
    ///
    /// There is no HUD and no dashboard, so vanilla's MessageHud is the entire output surface.
    /// Everything funnels through here rather than calling MessageHud directly, for three reasons:
    /// a single place to rate-limit (a world-sim mod can generate a *lot* of events), a single
    /// place to enforce that a headless server never tries to render, and a single try/catch so a
    /// message failure can never abort the system that raised it.
    ///
    /// HOUSE STYLE RULE 3: this is a cosmetic path. Nothing in here may throw into a caller.
    /// </summary>
    public static class MessageFeed
    {
        /// <summary>Matches vanilla's MessageHud.MessageType. Kept local so callers don't need the game type.</summary>
        public enum Placement
        {
            /// <summary>Small text above the hotbar. For ambient, frequent, low-stakes events.</summary>
            TopLeft = 1,
            /// <summary>Large centre-screen text. For rare, significant events only.</summary>
            Centre = 2
        }

        // Last rate-limited message time PER PLAYER (player id). One process-wide slot meant a
        // line for one player silenced a one-time line for another player across the map, and
        // the one-time callers never retry.
        private static readonly Dictionary<long, float> _lastMessageTime = new Dictionary<long, float>(8);

        /// <summary>World closing (WorldTick.EndWorld): forget the old world's players.</summary>
        internal static void ResetWorldState() => _lastMessageTime.Clear();

        /// <summary>
        /// Tell one player something. No-op on a headless server (no local player to tell) and
        /// no-op if <paramref name="player"/> is null.
        /// </summary>
        public static void ToPlayer(Player player, string text, Placement where = Placement.TopLeft)
        {
            if (player == null || string.IsNullOrEmpty(text)) return;

            try
            {
                player.Message((MessageHud.MessageType)where, text);
            }
            catch (Exception ex)
            {
                RagnaroksWrath.Log.LogWarning($"MessageFeed.ToPlayer failed: {ex.Message}");
            }
        }

        /// <summary>
        /// Tell the local player something. Safe to call from anywhere: returns immediately on a
        /// dedicated server, where Player.m_localPlayer is always null.
        /// </summary>
        public static void ToLocalPlayer(string text, Placement where = Placement.TopLeft)
        {
            if (string.IsNullOrEmpty(text)) return;
            if (RagnaroksWrath.IsDedicated()) return;

            Player local = Player.m_localPlayer;
            if (local == null) return;

            if (!PassesRateLimit(local.GetPlayerID())) return;

            ToPlayer(local, text, where);
        }

        /// <summary>
        /// Tell every player within <paramref name="radius"/> of a world position.
        ///
        /// This is the right call for a zone-local event — a fire starting, a plague taking hold —
        /// because it reaches exactly the people who can see it happen, and it works from the
        /// server without needing our own RPC.
        /// </summary>
        public static void ToPlayersNear(Vector3 pos, float radius, string text,
                                         Placement where = Placement.TopLeft, long exceptPlayerId = 0L)
        {
            if (string.IsNullOrEmpty(text)) return;

            try
            {
                // MEASURED 2026-08-27: a dedicated server holds ZERO Player instances even
                // with players connected (the instrumented flip line settled the reference
                // sheets' old contradiction) — so Player.MessageAllInRange from headless
                // reaches nobody, ever. Deliver like everything else in this mod finds
                // players: LOCAL instances first (listen host, singleplayer), then remote
                // players by CHARACTER ZDO, each sent vanilla's own "ShowMessage" routed
                // RPC at its owning peer — the same handler ToEveryone already targets.
                int recipients = 0, limited = 0;

                // Distances are XZ-PLANAR, deliberately: callers pass zone centres, and
                // ZoneKey.ToWorldPos() sits at y=0 — "not ground level", its own comment
                // warns. A 3D check made every player on terrain above ~55m unreachable
                // from a 64m radius (measured 2026-08-27: a player standing dead centre
                // of the zone was "77m away"). Vertical distance is meaningless for
                // "who is near this ground".
                var players = Player.GetAllPlayers();
                for (int i = 0; i < players.Count; i++)
                {
                    Player p = players[i];
                    if (p == null) continue;
                    if (exceptPlayerId != 0L && p.GetPlayerID() == exceptPlayerId) continue;
                    if (Utils.DistanceXZ(p.transform.position, pos) >= radius) continue;
                    if (!PassesRateLimit(p.GetPlayerID())) { limited++; continue; }
                    p.Message((MessageHud.MessageType)where, text);
                    recipients++;
                }

                ZNet znet = ZNet.instance;
                ZRoutedRpc rpc = ZRoutedRpc.instance;
                if (znet != null && rpc != null && znet.IsServer())
                {
                    long selfUid = ZNet.GetUID();
                    List<ZDO> characters = znet.GetAllCharacterZDOS();
                    if (characters != null)
                    {
                        for (int i = 0; i < characters.Count; i++)
                        {
                            ZDO zdo = characters[i];
                            if (zdo == null || !zdo.IsValid()) continue;
                            long playerId = zdo.GetLong(ZDOVars.s_playerID, 0L);
                            if (playerId == 0 || playerId == exceptPlayerId) continue;

                            long owner = zdo.GetOwner();
                            if (owner == 0 || owner == selfUid) continue;   // locals already served
                            if (Utils.DistanceXZ(zdo.GetPosition(), pos) >= radius) continue;
                            if (!PassesRateLimit(playerId)) { limited++; continue; }

                            rpc.InvokeRoutedRPC(owner, "ShowMessage", (int)where, text);
                            recipients++;
                        }
                    }
                }

                // Zone-local lines are rare by policy; one eaten by the limiter deserves a
                // trace, or a missing announcement is indistinguishable from a broken pipe.
                if (limited > 0)
                    RagnaroksWrath.Log.LogInfo(
                        $"MessageFeed: rate-limited '{text}' for {limited} player(s).");
                if (recipients == 0 && limited == 0)
                    RagnaroksWrath.Log.LogInfo(
                        $"MessageFeed: ZERO recipients for '{text}' at {pos}.");
            }
            catch (Exception ex)
            {
                RagnaroksWrath.Log.LogWarning($"MessageFeed.ToPlayersNear failed: {ex.Message}");
            }
        }

        /// <summary>
        /// Tell the one player whose character this is, wherever they stand. For a line that
        /// belongs to that player alone (a title they earned). Not rate-limited: callers send it
        /// once and never retry, so a limiter would lose it for good. Locally owned characters
        /// (singleplayer, a listen host's own) get the HUD directly; anyone else gets vanilla's
        /// "ShowMessage" routed RPC at the peer that owns their character.
        /// </summary>
        public static void ToCharacter(ZDO character, string text, Placement where = Placement.TopLeft)
        {
            if (character == null || !character.IsValid() || string.IsNullOrEmpty(text)) return;

            try
            {
                long playerId = character.GetLong(ZDOVars.s_playerID, 0L);
                Player local = Player.m_localPlayer;
                if (local != null && playerId != 0L && local.GetPlayerID() == playerId)
                {
                    ToPlayer(local, text, where);
                    return;
                }

                long owner = character.GetOwner();
                ZRoutedRpc rpc = ZRoutedRpc.instance;
                if (owner == 0L || rpc == null)
                {
                    RagnaroksWrath.Log.LogInfo($"MessageFeed: no peer owns the character for '{text}'.");
                    return;
                }
                rpc.InvokeRoutedRPC(owner, "ShowMessage", (int)where, text);
            }
            catch (Exception ex)
            {
                RagnaroksWrath.Log.LogWarning($"MessageFeed.ToCharacter failed: {ex.Message}");
            }
        }

        /// <summary>
        /// Tell everyone on the server. Reserve this for genuinely world-scale events — a season
        /// turning, the world's condition shifting. NOT a storm and NOT a title: a storm is
        /// announced by vanilla to the players inside it, and a title to its earner and the
        /// players beside them (owner, 2026-11-29: players far away saw both). A world-sim mod that broadcasts routine zone
        /// drift becomes noise within an hour and players turn it off.
        ///
        /// Goes through ZRoutedRpc rather than MessageHud. MessageHud.MessageAll is an *instance*
        /// method, and MessageHud.instance is null on a headless server — there is no HUD to be an
        /// instance of. Calling it there would silently do nothing on exactly the configuration
        /// this mod is built for. The routed RPC targets MessageHud's own registered
        /// "ShowMessage" handler on each client, so it works identically from a dedicated server,
        /// a listen server, or singleplayer.
        /// </summary>
        public static void ToEveryone(string text, Placement where = Placement.Centre)
        {
            if (string.IsNullOrEmpty(text)) return;

            try
            {
                ZRoutedRpc rpc = ZRoutedRpc.instance;
                if (rpc != null)
                {
                    rpc.InvokeRoutedRPC(ZRoutedRpc.Everybody, "ShowMessage", (int)where, text);
                    return;
                }

                // Singleplayer before networking is up: fall back to the local HUD.
                MessageHud hud = MessageHud.instance;
                if (hud != null)
                {
                    hud.ShowMessage((MessageHud.MessageType)where, text);
                }
            }
            catch (Exception ex)
            {
                RagnaroksWrath.Log.LogWarning($"MessageFeed.ToEveryone failed: {ex.Message}");
            }
        }

        /// <summary>
        /// Minimum gap between messages TO ONE PLAYER, so a cascade of simultaneous world events
        /// can't spam a player off their own screen. Per player, so one player's line never
        /// silences another's. Deliberately not applied to ToEveryone: those are rare by policy,
        /// and silently dropping a season change would be worse than the noise.
        /// </summary>
        private static bool PassesRateLimit(long playerId)
        {
            float now = Time.realtimeSinceStartup;
            float gap = Mathf.Clamp(ModConfig.MessageMinIntervalSeconds.Value, 0f, 300f);

            if (_lastMessageTime.TryGetValue(playerId, out float last) && now - last < gap)
                return false;

            _lastMessageTime[playerId] = now;
            return true;
        }

        /// <summary>Diagnostic line, only emitted when VerboseLogging is on.</summary>
        public static void Verbose(string text)
        {
            if (!ModConfig.VerboseLogging.Value) return;
            RagnaroksWrath.Log.LogInfo(text);
        }
    }
}
