using System;
using System.Collections.Generic;

namespace RavenIron.RagnaroksWrath.Core
{
    /// <summary>Which consequences a zone's drift has earned. A zone announces at most once,
    /// on its FIRST crossing into any flag — the mixed-by-weight voice from the task 12
    /// conversation: per-bush and per-deer effects are silent, the zone speaks once.</summary>
    [Flags]
    public enum ConsequenceFlags
    {
        None = 0,
        /// <summary>Pickables refuse the hand — plagued or scorched ground bears nothing.</summary>
        Barren = 1,
        /// <summary>Hostile spawns come up starred on corrupted ground.</summary>
        Empowered = 2,
        /// <summary>Passive wildlife sickens and slows in plagued zones.</summary>
        Sickening = 4,
        /// <summary>Planted crops wither and die in blighted soil.</summary>
        Withering = 8,
    }

    /// <summary>
    /// The drift store growing hands — task 12's pure half. Maps zone state to the
    /// consequences the owner chose: the land goes QUIET (barren pickables), the teeth live
    /// in creatures (starred hostiles, staggering wildlife), crops die in blight, and player
    /// structures are NEVER touched — that domain was deliberately excluded, and no function
    /// in this file can express it.
    /// </summary>
    public static class ConsequenceMath
    {
        /// <summary>Plagued or scorched ground yields nothing. Ash bears nothing either.</summary>
        public static bool Barren(float plague, float scorch, float plagueThreshold, float scorchThreshold)
        {
            if (!float.IsNaN(plague) && plague >= plagueThreshold) return true;
            if (!float.IsNaN(scorch) && scorch >= scorchThreshold) return true;
            return false;
        }

        /// <summary>Passive wildlife sickens where plague has taken hold.</summary>
        public static bool SickensWildlife(float plague, float threshold)
            => !float.IsNaN(plague) && plague >= threshold;

        /// <summary>Blighted soil kills what is planted in it. Blight is the worse of plague
        /// and corruption — either poisons a field. Growth-RATE effects belong to
        /// FarmingSystem; this is only the kill line.</summary>
        public static bool WithersCrops(float plague, float corruption, float threshold)
        {
            float blight = Math.Max(float.IsNaN(plague) ? 0f : plague,
                                    float.IsNaN(corruption) ? 0f : corruption);
            return blight >= threshold;
        }

        /// <summary>
        /// Multiplier for vanilla's own level-up roll on corrupted ground: 1.0 below the
        /// threshold, ramping linearly to <paramref name="multiplierAtFull"/> at corruption
        /// 1. Fed into `SpawnSystem.Spawn`'s own `levelUpMultiplier` argument, so vanilla's
        /// loop, caps and `SetLevel` path all stay in charge — we decorate the odds, never
        /// the mechanism.
        /// </summary>
        public static float EmpowerLevelUpMultiplier(float corruption, float threshold, float multiplierAtFull)
        {
            if (float.IsNaN(corruption) || float.IsNaN(threshold) || float.IsNaN(multiplierAtFull)) return 1f;
            if (corruption < threshold || threshold >= 1f) return 1f;

            float t = (corruption - threshold) / (1f - threshold);
            if (t > 1f) t = 1f;
            float full = Math.Max(1f, multiplierAtFull);
            return 1f + (full - 1f) * t;
        }

        /// <summary>
        /// Task 13 phase D, the wild side: the chance a wildlife spawner rolls in a zone at war.
        /// Vanilla's own chance at peace; at war, raised to <paramref name="warChance"/> but never
        /// lowered below vanilla's — the wild answers, it does not retreat. A war chance of 0 turns
        /// the answer off. Only the CHANCE moves: vanilla's cap and group budget still decide how
        /// many can stand there, so the war refills toward the stock cap and never past it.
        /// </summary>
        public static float WarSpawnChance(float vanillaChance, float war, float warChance)
        {
            if (float.IsNaN(vanillaChance)) return vanillaChance;
            if (float.IsNaN(war) || war <= 0f) return vanillaChance;
            if (float.IsNaN(warChance) || warChance <= 0f) return vanillaChance;

            float raised = warChance > 100f ? 100f : warChance;
            return raised > vanillaChance ? raised : vanillaChance;
        }

        /// <summary>Every consequence this zone state has earned, for the announcer.</summary>
        public static ConsequenceFlags FlagsFor(ZoneState state,
            float barrenPlague, float barrenScorch, float sickenPlague,
            float empowerCorruption, float witherBlight)
        {
            ConsequenceFlags flags = ConsequenceFlags.None;
            if (Barren(state.Plague, state.Scorch, barrenPlague, barrenScorch)) flags |= ConsequenceFlags.Barren;
            if (!float.IsNaN(state.Corruption) && state.Corruption >= empowerCorruption) flags |= ConsequenceFlags.Empowered;
            if (SickensWildlife(state.Plague, sickenPlague)) flags |= ConsequenceFlags.Sickening;
            if (WithersCrops(state.Plague, state.Corruption, witherBlight)) flags |= ConsequenceFlags.Withering;
            return flags;
        }

        /// <summary>
        /// Whether a spawned object's prefab is on the passive-wildlife list — exact, because
        /// "Boar" must not match "BoarPiggy" and quietly sicken someone's breeding pen.
        /// </summary>
        public static bool IsPassivePrefab(string objectName, string csvList)
            => IsOnPrefabList(objectName, csvList);

        /// <summary>
        /// The pickables barren ground still lets a player take, by prefab name. Barren is
        /// "the land bears nothing": a berry bush or a mushroom is the land's living yield,
        /// a stone, a flint, a fallen branch, an ore, a core or a dragon egg is not, and the
        /// first release refused those too (reported 2026-11-29). Same matching as the
        /// wildlife list: exact after the "(Clone)" is cut, case-insensitive.
        /// </summary>
        public static bool IsBarrenExempt(string objectName, string csvList)
            => IsOnPrefabList(objectName, csvList);

        /// <summary>The shipped exemption list. Minerals and dead wood, the boss cores and
        /// eggs that summoning and crafting need, the remains, shards and dwarven goods
        /// that lie on the ground rather than grow from it, and (0.31.2) hair strands, wisps,
        /// royal jelly, glow worms, meat piles and rock offspring. Every name was read out of
        /// Valheim's own prefab list (ZNetScene, 1.0.15); a name that does not exist simply
        /// never matches.</summary>
        public const string DefaultBarrenExemptPickables =
            "Pickable_Stone,Pickable_StoneRock,Placeable_Stone,Pickable_Flint," +
            "Pickable_Branch,Pickable_Branch_Snow," +
            "Pickable_Tin,Pickable_Obsidian,Pickable_MountainCaveObsidian,Pickable_MountainCaveCrystal," +
            "Pickable_BogIronOre,Pickable_Meteorite,Pickable_SulfurRock,Pickable_Ashstone," +
            "Pickable_Tar,Pickable_TarBig,Pickable_Snowball," +
            "Pickable_SurtlingCoreStand,Pickable_BlackCoreStand,Pickable_MoltenCoreStand,Pickable_FrostCoreHanger," +
            "Pickable_DragonEgg,Pickable_VoltureEgg,goblin_totempole," +
            "Pickable_ForestCryptRemains01,Pickable_ForestCryptRemains02,Pickable_ForestCryptRemains03," +
            "Pickable_ForestCryptRemains04,Pickable_MountainRemains01_buried,Pickable_Charredskull," +
            "Pickable_Swordpiece1,Pickable_Swordpiece2,Pickable_Swordpiece3,Pickable_Pot_Shard," +
            "Pickable_DvergrLantern,Pickable_DvergrStein,Pickable_DvergerThing,Pickable_DvergrMineTreasure," +
            "Pickable_MorkHallaTreasure,Pickable_Fishingrod," +
            // Added in 0.31.2 at the owner's word: rock offspring, meat piles, hair strands, wisps,
            // royal jelly and glow worms are taken from the land, not grown by it.
            "Pickable_HardRockOffspring,Pickable_MeatPile,Pickable_Hairstrands01,Pickable_Hairstrands02," +
            "hanging_hairstrands,LuredWisp,Pickable_RoyalJelly,Pickable_GlowWorm";

        /// <summary>
        /// Whether an object's prefab is on a comma-separated list. Instantiated objects are
        /// named "Deer(Clone)", so the name is truncated at the first '(' before an exact,
        /// case-insensitive match. Exact, because "Boar" must not match "BoarPiggy".
        /// The parsed list is cached against the string it came from, so a hover line that
        /// asks every frame does not split the list every frame; a new value (an edit, or
        /// the server's copy arriving through ServerSync) is a new string and reparses.
        /// </summary>
        public static bool IsOnPrefabList(string objectName, string csvList)
        {
            if (string.IsNullOrEmpty(objectName) || string.IsNullOrEmpty(csvList)) return false;

            int paren = objectName.IndexOf('(');
            string name = (paren >= 0 ? objectName.Substring(0, paren) : objectName).Trim();
            if (name.Length == 0) return false;

            return ParsedList(csvList).Contains(name);
        }

        private static readonly object _listLock = new object();
        private static readonly Dictionary<string, HashSet<string>>
            _lists = new Dictionary<string, HashSet<string>>(StringComparer.Ordinal);

        private static HashSet<string> ParsedList(string csvList)
        {
            lock (_listLock)
            {
                if (_lists.TryGetValue(csvList, out var set)) return set;

                set = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                foreach (string entry in csvList.Split(','))
                {
                    string e = entry.Trim();
                    if (e.Length > 0) set.Add(e);
                }
                // A handful of lists live at once (wildlife, barren exemptions, and whatever
                // an admin typed on the way to their final value); never let edits grow this.
                if (_lists.Count >= 16) _lists.Clear();
                _lists[csvList] = set;
                return set;
            }
        }
    }
}
