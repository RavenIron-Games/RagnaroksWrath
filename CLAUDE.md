# Ragnarok's Wrath

A Valheim world-simulation mod by **Raven Iron**. The world reacts and remembers: fire
spreads, plague takes root, seasons and storms drive real gameplay consequences, and each
zone quietly drifts based on what has happened there.

**Not** a tracker, dashboard, HUD, or companion app. Those were deliberately cut. If a task
seems to call for player-facing UI, that is a signal to re-read the scope section, not to
build UI.

---

## Commands

```powershell
.\tools\fetch-libs.ps1     # once per machine: copies game/BepInEx DLLs into libs\
.\tools\run-tests.ps1      # off-game logic tests (net10) — run before every commit
# After ANY Valheim update, before shipping: does the game still have what we reach for?
# Covers ALL SIX mods since 2026-09-11 (122 surfaces since 2026-09-25), not just this one and FireFront.
dotnet build tools\apiprobe\Probe.csproj -v q --nologo
.\tools\apiprobe\bin\Debug\net10.0\Probe.exe "<Valheim>\valheim_Data\Managed"
# And the other half of that question, which apiprobe CANNOT answer: does the binary we ALREADY
# SHIPPED still bind? Run it over dist\ and over what the store is serving. A mod that needed no
# source change is the one nobody re-checks, and that is exactly how Undertow 0.5.1 and RavenEye
# 0.1.0 stayed broken on Hexium for two days after 1.0.7.
dotnet build tools\revprobe\RevProbe.csproj -v q --nologo
.\tools\revprobe\bin\Debug\net10.0\RevProbe.exe "<Valheim>\valheim_Data\Managed" <dll-or-folder>
python3 fold-package.py --check-badges --check-store   # Linux: forge README, stage HexiumDist/, fold the zip
                           # (DLL + matching PDB; add --hexium-only when a pin is Hexium-only). Run it in a
                           # FRESH CLONE of the release commit, after `dotnet build -c Release` there.
.\tools\package.ps1        # Windows: same zip layout, no README forge or PDB check
.\place-files.ps1          # sorts loose files in root into their project folders
python tools\dnread.py libs\assembly_valheim_publicized.dll ZNet EnvMan
                           # BROKEN on Skadi's box: `python` there is the Microsoft Store
                           # stub, not an interpreter. Use ilspycmd instead (below).
```

To inspect a game member — signature, accessibility, default parameter values, or the actual
method body — decompile it. `dotnet tool install -g ilspycmd`, then:

```powershell
$m = "<Valheim>\valheim_Data\Managed"
ilspycmd -r $m $m\assembly_valheim.dll -t World
```

Read the body, do not infer it from the shape of the output. Two of the three Persistence bugs
found on 2026-08-25 were "a plausible-looking value from a method I had not read".

Build in Visual Studio, or `dotnet build RagnaroksWrath\RagnaroksWrath.csproj`.

To test in-game: copy `RagnaroksWrath\bin\Debug\RagnaroksWrath.dll` into
`<Valheim>\BepInEx\plugins\`, load a world, read `<Valheim>\BepInEx\LogOutput.log`.

**Skadi's client runs through Gale**, not the Steam folder — the live plugin path is
`%APPDATA%\com.kesomannen.gale\valheim\profiles\<profile>\BepInEx\plugins\`, and the log sits
beside it. Dropping a DLL into the Steam install loads nothing and looks exactly like a broken
mod. Valheim locks the DLL while running, so close the game before copying.

**Testing on a dedicated server** needs Steam app `896660` (a separate download from the client)
and its own BepInEx — the server install ships none. Copy `winhttp.dll`, `doorstop_config.ini`,
`doorstop_libs\`, `.doorstop_version` and `BepInEx\core\` into the server root; doorstop's config
uses a relative path, so a copy from any BepInEx install works. Keep that install minimal —
only this plugin — so a failure there is unambiguously ours. Confirm it took by checking
Valheim's own `isModded:` line flips to `True`.

---

## Layout

```
RagnaroksWrath/            server plugin (net472) — all simulation
  Config/ModConfig.cs      config surface; every system has an on/off toggle. TWO files since
                           0.28.0 (main + .advanced.cfg); ConfigLedger plans moves between
                           layouts, ConfigMigration applies them. docs/CONFIG.md is the guide
  Core/                    WorldTick, ZoneClock, ZoneKey, ZoneState, Persistence, IWorldSystem
  Feedback/MessageFeed.cs  the ONLY player-facing output channel
  Systems/World/           the simulation systems
  Net/                     TitleSync, ZoneSync — server-to-client state
  Vendor/ServerSync.cs     blaxxun's ServerSync, vendored byte-identical to Valkyrie's Cargo's
                           copy (since 2026-11-17). Never edit; Config/ServerSyncSetup.cs wires it.
                           NOT in a "Libs" folder: .gitignore's libs/ would silently drop it.
                           Every setting follows the server except SyncRules' locals. Version gate
                           is ModRequired + minimum = this build: every player runs exactly this
                           version or is refused at join
  Visuals/                 client-side procedural effects (PlagueFog); gated on a real GPU
  Patches/                 Harmony patches
tests/CoreTests/           net10 harness; compiles the REAL source against stubs
tools/                     scripts
libs/                      gitignored; populated by fetch-libs.ps1
docs/                      roadmap; docs/reference/ = engine fact sheets (read its README)
```

Reference assemblies are **publicized** (`assembly_valheim_publicized.dll`) and resolved
through a relative `libs\` path, never a hardcoded Steam path — Skadi clones this repo too.

---

## House style — non-negotiable

Each rule came from a measured production failure. Do not relitigate them in code review.

1. **Harmony: prefixes for behaviour (`Priority.Low`, honour `__runOriginal`, "no opinion"
   means `return true`) — and, amended 2026-08-25, RESULT-DECORATING postfixes at default
   priority where appending to a return value is the whole point (first use: the nameplate
   title). A decorating postfix never replaces logic and cedes every fight: whoever rewrites
   the value outright wins, and we decorate what survives.**
   The max-priority-prefix-replace + min-priority-postfix-reassert pattern is
   formally retracted: it cost ~50% of a sibling mod's entire patch-layer CPU, and
   `int.MaxValue` defeats every other mod's ordering including explicit `HarmonyBefore`. Cede
   the final say. If one specific third-party mod ever forces the issue, put it behind a
   default-off config toggle, never in the default path.

2. **No long-lived coroutines. Use a time-budgeted cursor driven from a single `Update`.**
   Every long-lived coroutine in this codebase's lineage independently grew the same bug: a
   `while (true)` whose body can `continue` past its only `yield`, hard-locking the game. It
   reached production once. `WorldTick` is the cursor; systems implement `IWorldSystem` and
   own no timers of their own.

3. **Keep cosmetics off the gameplay path.** A VFX call that throws inside a shared prefix
   aborts everything downstream. Visual work goes in its own try/catch with a `finally` that
   advances whatever state it owns.

4. **Never patch `EnvMan` environment selection. Never touch materials or textures.**
   Seasonality (RustyMods, 558K downloads, 608 dependent mods) owns that ground. Two mods
   forcing environment selection on the same client is a straight conflict where whoever
   patches last silently wins. We consume season/weather as **read-only gameplay state** —
   fire risk, plague growth, farming yield, contest escalation — and never drive visuals with
   it. When Seasonality is installed, read its global keys (`season_winter`, `season_summer`,
   `season_spring`, `season_fall`) rather than running a competing clock. Amended 2026-08-27:
   Seasons (shudnal) is the second recognised season source — read by reflection
   (`Seasons.seasonState.GetCurrentSeason()`), NOT by global keys, which are default-off and
   server-renameable in that mod. The two season mods declare `BepInIncompatibility` against
   each other, so at most one is ever loaded.

5. **Publicized assemblies are COMPILE-TIME ONLY.** At runtime the game loads the real
   assembly with original accessibility, and Mono refuses private access:
   `Method 'EnvMan.GetCurrentDay()' is inaccessible from method '...'`. **The build is clean
   and the failure appears only in-game.** Reach private members through a cached
   `AccessTools.MethodDelegate` / `AccessTools.FieldRefAccess`, resolved once and stored in a
   static. Keep retrying resolution until it succeeds rather than latching a failure; if the
   member is genuinely absent, log an error naming it, because that means Valheim's API moved.
   See `SeasonSystem.TryGetCurrentDay` for the reference implementation.

**Debugging discipline.** A silent success and a silent no-op are indistinguishable from
outside the game. When something "doesn't work", spend the round-trip on **one log line
proving the code ran at all** before spending it on another guess. When a symptom survives
several confident fixes, stop fixing and audit the instrument — a confident, well-formed,
wrong measurement is the most common cause of a long debugging session here.

---

## Locked decisions — do not revisit without asking

| Decision | Answer |
|---|---|
| HUD / companion app / dashboard | **None.** Cut deliberately. |
| Data mining (kills, deaths, playtime, gear) | **None.** That is The Raven's Call's job, a separate mod. No data connection between them. |
| Old Steve / SkaldSaga source | Folded into The Raven's Call. **Not referenced here.** Clean build. |
| `EnvMan` / textures / materials | **Never touched.** See rule 4. |
| Devastating Storms | `RandEventSystem` event with `m_forceEnvironment` **left empty** — full vanilla event (name, duration, music, spawns, banner) without overriding weather. A `StormsForceWeather` toggle exists for owners who want the storm to look like one: **default false until the owner flipped it to TRUE on 2026-11-17** (config version 4, which also resets a file still holding the old `false`, along with `StormDurationSeconds` 300 → 600 and `LightningMeanMinutes` 15 → 4); verified 2026-09-03 to coexist with Seasonality 3.8.0 because vanilla consults the event override before the biome weather list Seasonality rewrites. |
| Persistence | **World-scoped sparse file**, keyed by world uid. ZDO custom keys rejected: they attach to an *object*, drift attaches to a *coordinate*, and an anchor prefab per zone would trigger the `ZNetScene.CreateObjectsSorted` → `DestroyZDO` landmine. |
| FireSystem | **A bridge to FireFront, never a second fire sim.** FireFront (com.raveniron.firefront, same studio) owns ignition, spread, burning, VFX. RW reads its fires by reflection (`FireManager.CollectActiveFirePositions`, public since FireFront 0.17.2) and raises zone `Scorch`. Without FireFront, FireSystem is dormant. Decided 2026-08-25. Amended 2026-08-27 (0.23.0): the bridge carries ONE write — storm lightning calls FireFront's own `IgniteGroundNear` — which keeps the decision intact: RW decides when/where, FireFront owns every consequence. Also since 0.23.0 FireFront is a listed manifest dependency (packaging only; the code stays soft-dependent and dormant without it). |
| Client visuals | **One role-aware DLL** (amended 2026-08-26; was "separate client plugin"): headless simulates, clients render, hosts do both. Visual-only, no HUD, procedural effects only — no assets, no bundles. `RagnaroksWrath.Client` retired. |
| Spawn war wild side | **Refill pressure, never a mod-owned spawner, never past vanilla's cap.** Decided 2026-08-26 as vanilla's pheromone machinery ("war horn" SEs, no spawn patch at all). **Amended 2026-09-25 by the owner:** Valheim 1.0.7 stopped reading the pheromone spawn fields, so the wild side has been dead since 0.27.0; it is now a `Priority.Low` prefix on `SpawnSystem.UpdateSpawnList` (`Patch_SpawnWar`) that raises ONLY the wildlife list's spawn chance in a zone at war, in place, restored by a finalizer. Vanilla's cap (ZDOs in the zone's 5x5 snapshot) still decides how many stand there. The raise applies only on a pass where vanilla makes exactly ONE attempt for that spawner. A catch-up pass sizes each group from a stale count and can overshoot, which vanilla's low chance hides and 100% would not. Spawners with no cap are never raised. `ContestWildMaxSpawned` retired (config version 3): it never added an animal even on 0.221. |
| Timeline | Open-ended. Done when it's done. |
| Console prefix | `wrath` (e.g. `wrath status`) |
| GUID / namespace | `com.raveniron.ragnarokswrath` / `RavenIron.RagnaroksWrath` |

---

## Compatibility constraints

**Seasonality (RustyMods)** — see rule 4. Detect via
`Chainloader.PluginInfos.ContainsKey("RustyMods.Seasonality")`.
✅ **GUID VERIFIED 2026-08-26** against their published source (`Seasonality/Plugin.cs`,
v3.7.8: `ModGUID = Author + "." + ModName` = `"RustyMods.Seasonality"`). Detection is
sound.

✅ **STORM SKY UNDER SEASONALITY, VERIFIED BY EYE 2026-09-03 (Seasonality 3.8.0, decompiled
the same day):** `StormsForceWeather` DOES show its environment with Seasonality installed,
and not by patch order. Vanilla's `EnvMan.UpdateEnvironment` asks `GetEnvironmentOverride()`
FIRST — debug env, intro, then `RandEventSystem.GetEnvOverride()` (the active event's
`m_forceEnvironment`), then `EnvZone` — and only falls through to the biome weather list when
all are empty. Seasonality patches exactly three `EnvMan` members: a postfix on
`GetAvailableEnvironments` (rewrites that fallback list), a postfix on `Awake` (registers its
own environments, sets `m_environmentDuration`) and `IsCold`. It never touches the override
path, so our vanilla event wins for the storm's duration by the engine's own precedence, and
Seasonality's sky returns when the event ends. Rule 4 still stands — we patch nothing in
`EnvMan` — but its "owners not running Seasonality" caveat on the toggle is stricter than the
engine requires *for this one mod at this version*; it says nothing about other weather mods.
The boot warning WeatherSystem prints when the toggle is on still calls Seasonality a
conflict; soften it in a future version (backlog task 16). Operational gotcha that cost a
round-trip: the forced environment is baked into the CLIENT's copy of the event from the
client's config at game launch — editing the cfg and reconnecting changes nothing; the game
must be fully relaunched.

**Seasons (shudnal)** — the OTHER major season mod, and the only one published on Hexium
(Seasonality is Thunderstore-only as of 2026-08-27). Detect via
`Chainloader.PluginInfos.ContainsKey("shudnal.Seasons")`.
✅ **ALL SURFACES VERIFIED 2026-08-27, twice** — first against their published source
(github.com/shudnal/Seasons), then by decompiling the SHIPPING DLL (Thunderstore package
1.8.2, ilspycmd): `[BepInPlugin("shudnal.Seasons", ...)]`; `public static SeasonState
seasonState` on the plugin class (null until their mod initialises — a quiet retry, not an
error); `public Seasons.Season GetCurrentSeason()` on `public class SeasonState` returning
`m_season`; enum `Season { Spring, Summer, Fall, Winter }` = 0..3, numerically identical to
ours, so the reflected cast is a mapping, not a guess. NOTE the enum is NESTED in the plugin
class (`Seasons.Seasons.Season`) — irrelevant to our read, which casts the boxed value to
int and never names the enum type. Their global keys were REJECTED as a read surface:
`enableSeasonalGlobalKeys` defaults to **false** and every key name is a server-configurable
string (`Season_Fall` etc.). They declare `[BepInIncompatibility("RustyMods.Seasonality")]`
(confirmed in the shipping DLL), so the two season sources are strictly either/or. In-game
verification of the reflected read is still pending — a clean build proves nothing about
member access.

**AwayFromHome (Wubarrk)** — runs farms where no player stands, by rotating a "keeper" that
loads a site for ~180s then unloads it.
- 🚫 **Never patch `GetPlayersInZone` or `FindBaseSpawnPoint`.** AFH's "peaceful pen"
  guarantee is an *omission*, not code. Patching those makes hostiles spawn at their sites and
  their users will report it against them.
- **Never tick drift on zone load state.** The keeper rotation would make zones drift based on
  whether someone built a stone nearby. `ZoneClock`'s credit-on-contact design already handles
  this; keep it that way.
- **Stagger our ZDO sweep.** AFH rescans the full object index every 60s by default.
- ⚠️ **`FireSystem` must not burn unattended bases.** AFH's whole selling point is production
  continuing where nobody stands. Fire spreading to structures in an unloaded or keeper-held
  zone reads as griefing-by-mod. Require a real player in the zone for fire to propagate to
  player-built pieces, behind a config toggle.

**FireFront (Raven Iron)** — our own structure-fire mod; the fire simulation this mod's
FireSystem bridges to instead of competing with. FIVE reflected surfaces, all documented in
FireFront's source as load-bearing cross-mod contracts: the read API
(`FireManager.CollectActiveFirePositions(List<Vector3>)`, 0.17.2+ — renaming it silently
disarms Scorch here, and FireSystem warns every tick when it cannot resolve), the igniter
property (`CurrentFireIgniterPlayerId`, 0.17.3+ — arson attribution; optional, absence logs
once), the per-fire igniters (`CollectActiveFiresWithIgniters(List<Vector3>, List<long>)`,
1.0.2+ — per-fire arson blame; optional, older FireFront falls back to the single igniter blamed
only where its fire spread, and a 1.0.2+ FireFront without it warns that the API moved), the
write (`IgniteGroundNear(Vector3, float)`, promoted 2026-08-27 — storm lightning's spark;
optional, absence logs once), and the rain read (`FireFront.Utils.ValheimBridge.IsRainingAt(Vector3)`,
public static since 0.21.0, used by storm lightning since 0.28.0 whenever no storm sky is forced; it
FAILS CLOSED — a missing surface warns once and a thrown call warns, and either withholds the bolt;
a FireFront older than 0.21.0 is named at boot). apiprobe cannot see these: it loads only the
Valheim assemblies. It does probe the six `EnvMan` members `IsRainingAt` itself reaches into, since
those move with Valheim, not with FireFront. Since 0.23.0 FireFront is also a listed
manifest dependency — packaging only; the code stays soft.

**SkyNet Redux** patches `EnvMan`
 and `ZoneSystem` for performance throttling — a third
overlap if it is ever installed alongside.

---

## Known traps

- **Vanilla can stop READING a field it still declares, and no probe here can see it.** Valheim
  1.0.7 rewrote `SpawnSystem.UpdateSpawnList` and dropped its pheromone read, but kept every
  `SE_Stats.m_pheromone*` field. So the war horns compiled, bound, passed apiprobe and revprobe, and
  did nothing from 0.27.0 on, while the 1.0.7 port edited a line in the very function that set them
  and noted "no gameplay change". Found 2026-09-25 by an IL scan (`ilspycmd -il` and a grep for
  `ldfld` of the field) across six game builds: read in 0.221.4, .12 and the .13 PTB, and read
  nowhere in 1.0.12, 1.0.15 or 1.0.16. **After a Valheim update, for every vanilla FIELD this mod
  WRITES in order for vanilla to act on it, check that vanilla still loads it.**
  A signature check answers "does it exist", never "does anyone still read it".
- **A vanilla `RandomEvent` registered with `m_pauseIfNoPlayerInArea = true` never ends once everyone
  leaves it.** It reads like "pause while nobody is watching" and it is a freeze: `RandomEvent.Update`
  returns before `m_time += dt` whenever the flag is on and no character ZDO is within `m_eventRange`
  of `m_pos` (decompiled from 1.0.15), so the event can never pass its duration. Two mods here hit it
  independently — Valkyrie's Cargo's merchant visit (its PR #97) and this mod's storm (0.27.5) — and
  both had once described the flag as a vanilla behaviour worth inheriting. Only name, time and
  position are saved, so a changed registration reaches an event already frozen in a world on its
  next load. The flag here is `StormArea.ClockPausesWithNobodyInside`, pinned false by a test.
- **A manifest dependency is what a mod manager INSTALLS, not a floor it improves on.** Hexium's
  packaging page calls dependency versions minimums; this repo's upload notes said the same from
  2026-08-27 ("managers install that or newer"), and the 2026-09-18 handoff called the stale pin
  harmless because pins "resolve forward". On 2026-09-23 a manager installing RW 0.27.3 fetched
  exactly `RavenIronStudios-FireFront-0.21.2` while FireFront 1.0.0 was live, so 0.27.4 exists
  only to move that line. **Before every RW release, compare the FireFront pin with
  `valheim.hexium.gg/api/experimental/package/RavenIronStudios/FireFront/`**, and move it whenever a
  FireFront release has shipped since (after checking the reflected surfaces still resolve). **The pin may
  also LEAD the store, and then the upload order is the gate:** on 2026-09-24 the manifest pinned
  `RavenIronStudios-FireFront-1.0.2` (per-fire arson blame) while the store's newest was 1.0.1. Upload
  FireFront first, confirm `…/package/RavenIronStudios/FireFront/<pin>/` answers 200 rather than
  404, and only then upload this mod; a pin the store cannot resolve fails the install. (0.30.0 pins
  1.0.4, which both stores already served with a 200 on 2026-11-17, so no ordering applies.) Hexium DOES
  list the current BepInExPack whatever the zip says — every Raven Iron listing reads 5.4.2350,
  including one uploaded before 5.4.2350 existed, so it resolves when it lists rather than on
  upload — and does NOT do that for any other dependency, which is why this one stayed wrong.
  (README's "FireFront 0.18.0+ for storm lightning" is conservative, not proven necessary: the
  0.17.3 build in FireFront's `dist\` already has a public `IgniteGroundNear`. 0.18.0 was chosen as
  the earliest version FireFront's git history can show; nothing older is on the store. Since 0.28.0
  the README adds "0.21.0+ unless the storm sky is forced", which IS necessary: that is the first
  FireFront with a public `IsRainingAt`, and without it no unforced bolt falls.)

- **BepInEx's `ConfigDefinition` is ORDINAL AND CASE-SENSITIVE**, and the config migration was
  written on the opposite assumption until 2026-09-18. `Equals` is
  `string.Equals(Key, other.Key) && string.Equals(Section, other.Section)` — the two-argument
  overload — over a case-sensitive `GetHashCode` (read out of `libs\BepInEx.dll` with `ilspycmd`).
  So `stormdrychance` and `StormDryChance` are two DIFFERENT keys: one binds, the other sits in the
  orphan table and is written back on every save. `ConfigLedger.ParseIni` keyed its snapshot
  OrdinalIgnoreCase, so a file with one mis-cased line answered "present" for a key BepInEx
  considered absent — which SKIPPED the 0.27.0 backfill, took the shipped `StormDryChance` of 0.5,
  and stamped. A silent change to a live world, made permanent by the stamp, from the one mechanism
  built to prevent exactly that. Fixed in 0.27.1; the harness pins it.

- **`ConfigEntryBase.SetSerializedValue` SWALLOWS a value it cannot parse.** Its whole body is a
  try/catch that logs a BepInEx warning and leaves the entry untouched. So the try/catch this repo
  wrapped around it was unreachable code, and a wrong value in `ConfigLedger` was a silent no-op
  followed by a confident version stamp. **And `ConfigEntry<T>`'s setter CLAMPS** into the entry's
  `AcceptableValueRange` rather than refusing, so an out-of-range value parses, stores something
  else, and MOVES the entry — which a did-it-move check calls success. `ApplyBackfill` now reads the
  value back and names the slot when what landed is not what was asked for.

- **Never put an `AcceptableValueRange` on `ConfigVersion`.** BepInEx clamps out-of-range values
  silently, so a ceiling would one day refuse the stamp and turn the migration into something that
  re-applies on every boot. Removed 2026-09-18. For the same reason a NEGATIVE stamp is reachable by
  hand, and `Plan` must clamp it — unclamped it counted up from the stored number, measured at
  eighteen seconds on the boot thread for -2000000000.

- **The version stamp is a HIGH-WATER MARK, not an assignment.** A file carrying a higher version was
  written by a newer build whose rungs have already run. Writing `CurrentVersion` unconditionally
  drags it down on a rollback, and the next upgrade then replays those rungs against values the owner
  has since chosen — which a rebase cannot distinguish from the old default it happens to equal.

- **`ConfigFile.OrphanedEntries` is PRIVATE and BepInEx writes every orphan back out on each `Save`.**
  A key you simply stop binding rides along in the file forever. Dropping one is `Bind` under a
  throwaway default then `Remove`, both public. Never name the property — house rule 5's Mono JIT
  failure applies. (RW's first retire rung is 0.28.0's: `ConfigMigration.Drop`.)

- **A migration's summary is written BEFORE any step runs, so a refusal has to be folded back in.**
  `LastSummary` comes from `ConfigLedger.Describe(_plan)` inside `Begin`, and `wrath status` prints
  it verbatim. `Apply` can then refuse a step — a ledger row naming a key this build no longer binds
  warns and moves on — so the one line an owner actually reads claimed a value had moved that was
  never found, with the only contradiction a warning hundreds of log lines earlier. `_refused` counts
  them and `Finish` appends to the summary. Found by an adversarial audit of FireFront's port of this
  same code, 2026-09-18; all three mods had it.

- **RW has retirement machinery since 0.28.0, and it came WITH the gate, in the same change.** Two
  settings were retired (`StormFireRiskMultiplier`, `StormWindMultiplier`), and every moved setting's
  old line is dropped the same way. `ConfigMigration.Drop` is `Bind` under a throwaway default then
  `Remove`, refuses any key this build still binds, and returns false when a drop throws — which
  withholds the version stamp, because a stamped file never migrates again and a transient file lock
  must not become permanent. That is the gate FireFront and Undertow gained on 2026-09-18. Until
  0.28.0 there was nothing here that could fail that way, which is why it was not ported earlier.

- **BepInEx's `ConfigFile.Save` is not atomic: it EMPTIES the file before writing.** It opens with
  `new StreamWriter(ConfigFilePath, append: false, ...)` (read out of `libs\BepInEx.dll`), so a save
  that throws part-way — a full disk, a transient I/O error — leaves a TRUNCATED file, not the
  untouched one a try/catch around `Save()` suggests. `ConfigMigration.TrySave` reads the bytes just
  before saving and writes them back on failure, or deletes a file that did not exist before. The
  harness stub's `ThrowMidSave` reproduces it; its `ThrowOnSave` (a lock, failing before any write)
  never could, and was the only failure the first 0.28.0 tests modelled. Found by the 0.28.0 review.

- **A migration split across two files has a window where a setting lives in BOTH places.** The
  advanced file is saved first; if the main save then fails, the main file stays unstamped with its
  old lines, while the new place is what the mod reads from then on — and may be edited, by hand or
  through a config manager. The next boot re-plans from the old lines. Overwriting the destination
  blindly reverted that edit silently (the review reproduced it). The planner now records what the
  destination already held (`MovedSlot.AlreadyThere`), and `ApplyCarry` keeps the new place's value
  unless it equals the shipped default — which is what an interrupted run leaves when it could not
  carry anything — naming both values in the log either way. Also: when the advanced save or a drop
  fails, the main file is not saved AT ALL (it once was, writing each main-file setting twice).

- **A section name can be both an old one and a new one.** `13 - Titles` is layout 1's and layout
  2's. The sweep that drops leftovers from emptied sections once dropped `AnnounceTitles`, which never
  moved, and `EnableTitle` the moment it had been carried in. `ConfigLedger.Plan` never sweeps a
  section any move of the same rung lands in, whatever `EmptiedSections` lists. Caught by the harness
  binding ModConfig against the move table, before anything shipped.

- **Since 0.28.0 renamed every section, a migration that cannot READ the file costs the boot its
  settings.** BepInEx matches a stored line only by exact section and key, so with no plan every moved
  setting binds at its default. `Begin` retries the read three times, 100 ms apart; if it still fails,
  `Finish` writes NOTHING (a save would put defaults beside the old lines), and both the log and
  `wrath status` say the session may be running on defaults until a restart. The old code said
  "every value binds exactly as it always did", which stopped being true the day the sections moved.

- **Many settings are read on each PLAYER's game, not the server's — 49 of the 152** by `guides.json`'s client flags on 2026-11-29 (stale whenever a setting is added or moves where it is read). The health
  switch, regen effects and exposure tiers, frost chill, the farming switch, crop list and growth
  slowdown, the whole Consequence section and the wildlife list (`Patch_Consequence` and
  `ConsequenceEffects` run where pickables, plants and spawns are live, which a dedicated server never
  is), the rivalry switch, grudge-refused picking, the wild side of a spawn war, the nemesis (the
  victim's client decides it), the relic switch, cursed-ground star bonus and stone list, and every
  visual. A server-only config change does nothing for those. **0.28.0's first draft of the flags
  missed twenty of them, including the whole Consequence section, which the README of 0.27.x had
  named correctly**; the docs check caught it by grepping every `ModConfig.<Name>.Value` read site and
  tracing its gate. Do that, not a recollection, whenever the list is touched. `docs/CONFIG.md` marks each one; it is generated by
  `tools/config-guide/gen-config-md.js` from the two files a real boot wrote, plus the guide texts and
  client-read flags in `tools/config-guide/guides.json` — regenerate it whenever a setting is added,
  moved or re-described, and re-check the flags against the code when a setting changes where it is read.

- **BepInEx orders config sections by NAME when it writes the file**, so the `Meta` section lands at
  the BOTTOM, not the top. A comment in `ModConfig` asserted the opposite and was wrong; corrected,
  and the section name is deliberately left alone, because renaming it now would orphan the stamp in
  every file already written. Undertow, which had not shipped one, uses `0 - Meta`.

- **`libs\BepInEx.dll` is NOT publicized** — fetch-libs copies it verbatim from the game's
  `BepInEx\core` — so what compiles against it is what runs, and house rule 5's trap does not apply
  to BepInEx members. It very much still applies to the publicized Valheim assemblies.


- **Valheim 1.0.15 (live 2026-09-18) needed NOTHING, and that is worth writing down.** Found by
  reading a client's console banner mid-session — `Valheim 1.0.15 (network version 40)` — not by
  anyone noticing an update. The full drill was run the same hour: all **93 apiprobe surfaces
  resolve**, and revprobe says every already-BUILT and already-SHIPPED binary for all seven mods
  (RW, FireFront, Undertow, Cairn, RavenEye, ValkyriesCargo, TheRavensCall) **binds clean**.
  Network version stayed **40**, so 1.0.12 and 1.0.15 interoperate — unlike the 1.0.7 → 1.0.12
  step. Save formats did not move: `Version.Player` **46**, `Version.World` **41**, read out of
  the live 1.0.15 binary. Every member this project reaches for is unchanged, including the ones
  1.0.7 moved (`ZoneSystem.s_instance`, the `ConsoleCommand` ctor, `FileHelpers.FileSource`
  values, the 6-parameter RPC caps, `SaveSystem.GetWorldsSaveRootPath`). **Record the null result,
  because a release that needed no change is the one nobody re-checks** — which is exactly how
  Undertow 0.5.1 and RavenEye 0.1.0 stayed broken on Hexium for two days after 1.0.7.
  One amendment to the entry below: at 1.0.15 the owner publicized into the IN-GAME
  `valheim_Data\Managed\publicized_assemblies` folder, so for once that folder is the CURRENT set
  rather than the stale trap it was at 1.0.7. Do not learn "the in-game folder is stale" as a
  rule — learn "let `fetch-libs.ps1`'s per-file staleness guard decide", which is what it is for.
- **Valheim 1.0.12 (2026-09-11) bumped the NETWORK VERSION, 39 → 40.** Two days after 1.0.7, and the
  only thing in it that matters to anyone here. `ZNet.RPC_PeerInfo` refuses outright any peer whose
  number differs, so a 1.0.12 client cannot join a 1.0.7 server or the reverse — everyone updates
  together or nobody plays together. Nothing a mod does can bridge it. The two SAVE formats did NOT
  move (`Version.Player` 46, `Version.World` 41), so no world and no character needed migrating.
  **No mod needed a code change**: all six build clean, all 93 probe surfaces resolve, and a full
  decompile diff of the two builds (81 hunks in 170k lines) touched nothing any mod depends on except
  three benign bodies — `Terminal.InitTerminal` gained a vanilla command and dropped a cheat gate,
  `TerrainComp.PaintCleared` gained a null guard, and `ZNet.ListContainsId` had a real bug FIXED
  (`flag =` → `flag |=`), so an admin list that 1.0.7 broke works again untouched.
- **A Valheim update does NOT regenerate `valheim_Data\Managed\publicized_assemblies`.**
  Found 2026-09-10, the day the game shipped **1.0.7** (the 1.0 release, up from 0.2x): the
  in-game folder still held July files, so `fetch-libs.ps1` — which read exactly that folder —
  would have rebuilt every mod against the DEAD API. The build is clean; the mod throws
  `MissingMethodException` in-game. This is rule 5's failure mode wearing a different hat.
  The owner publicizes into `%USERPROFILE%\Desktop\ValheimModding\publicized_assemblies`;
  `fetch-libs.ps1` now searches several locations, takes the newest, and REFUSES when the
  publicized set predates `assembly_valheim.dll`. It also finds BepInEx in the Gale profiles,
  because the Steam install is vanilla — the script could not previously run on this machine
  at all. Four repos hold byte-identical copies (RW, Cairn, Undertow, RavenEye); keep them so.
  **Amended 2026-09-11 (1.0.12): the two folders are not stale or current as a UNIT, and choosing
  between them as one was a bug in this script.** That day the in-game folder's
  `assembly_valheim_publicized.dll` was one minute newer than the Desktop copy, so the in-game
  folder won outright — and dragged along its `assembly_utils_publicized.dll`, still from July and
  two months older than the game's own `assembly_utils.dll`. Five of the six publicized files in
  every repo were the wrong ones. Nothing broke only because `Vector2s` happens to exist in both
  copies; had 1.0.7 put it anywhere else, six repos would have built clean against a dead API.
  `fetch-libs.ps1` now resolves each FILE independently, newest copy across all candidates, and
  applies the staleness guard per file against its own game assembly — so it will say
  `assembly_utils_publicized.dll ... newest copy found in <folder>` and refuse just that one.
  All six repos now carry the script (FireFront and ValkyriesCargo got it the same day, which
  closes the hand-refresh hole) and the copies are byte-identical; keep them so.
- **1.0.7 renumbered `FileHelpers.FileSource` into a `[Flags]` enum: `Local` went from 1 to 2.**
  The quietest change in the whole update. Code that passes the SYMBOL is unaffected; anything
  that ever stored, serialised or hardcoded the number now means something else. Nothing here
  does, and it must stay that way. Same shape of hazard as any renumbered enum: no error, no
  log line, just wrong data. The other 1.0.7 moves are loud by comparison and are recorded in
  the changelog: `World.GetWorldSavePath` → `SaveSystem.GetWorldsSaveRootPath`, zone ids
  `Vector2i` → the short-backed `Vector2s` (which lives in **assembly_utils**, not
  assembly_valheim), `ZDOMan.FindSectorObjects`'s `(area, distantArea)` ints → a
  `SimulationDistance` struct where `classic: true` is what reproduces the old square sweep,
  and `SpawnSystem.GetNrOfInstances(GameObject)` deleted in favour of the ranged overload.
- **Setting a ZDO's position does not move an object.** It is a suggestion the owning machine
  overwrites next frame — and with a `Rigidbody`, continuously, all the way out of the world.
  `ZSyncTransform` makes the fall *persistent*. `ZoneSystem.GetGroundHeight` returns its own
  input on a raycast miss, so "is it underground?" is permanently false on a headless server.
  Applies the moment `FireSystem` or `ConsequenceSystem` destroys or relocates anything: move
  the live instance and `rb.position`, not just the ZDO, and re-assert for ~5s.
- **A mod adding a prefab MUST ship server-side** or `ZNetScene.CreateObjectsSorted` calls
  `DestroyZDO` on any hash it cannot resolve — silent data loss. We currently add no prefabs;
  keep it that way unless deliberately decided otherwise.
- **Valheim never releases ownership of a persistent ZDO when its owner disconnects.** An
  object a player touched then logged off from is frozen for everyone else.
- **`ZNet.UpdateNetTime` returns early at zero players**, so the world clock stops on an empty
  server. Never patch the global clock — AwayFromHome credits offline production the same way
  and unfreezing it would double-credit every furnace. `ZoneClock` keeps its own real-UTC
  ledger instead.
- **`Tameable` counts down on real frame time**, so taming keeps working while production sits
  dead on an empty server. Know whether a system is timestamp-clocked or tick-clocked before
  debugging it.
- **A cloud-saved world has NO filesystem path, and the API says so by returning `""`.**
  `Utils.GetSaveDataPath` returns an empty string for `FileSource.Auto` and `.Cloud` whenever
  Steam Cloud is enabled, because cloud saves are addressed by a *relative* path through Steam's
  cloud API. `World.GetWorldSavePath()` defaults to `Auto`, so it yields a bare `"/worlds"` —
  which reads as a broken absolute path and is actually a correct relative one. Any mod writing a
  sidecar file with plain `File.*` must pass `FileSource.Local` explicitly. Consequence, accepted
  deliberately in `Persistence`: on a cloud world the drift store stays on that machine and does
  not travel with the save.
- **Always use `InvariantCulture` for anything written to or parsed from disk.** A
  comma-decimal locale otherwise produces save files that work locally and corrupt on a
  European server owner's machine.
- **Driving a vanilla piece: copy the caller's ORDER, not just its arguments.** `Smelter`
  checks `IsItemAllowed` *before* `RemoveItem` because the RPC re-validates on arrival and
  silently drops what it rejects. Put every irreversible step after every check.
- `ZRoutedRpc.Register` tops out at **6** type parameters. `ZNetView.Register` was **4** and
  is **6** as of 1.0.7 — verified in both assemblies on 2026-09-10. A widening breaks nothing,
  but the old number turns away a design that is now legal.
- **`ZoneSystem`'s singleton backing field was renamed `m_instance` → `s_instance` in 1.0.7.**
  The public `instance` property is unchanged, so this is invisible unless something reflects
  the field BY NAME — FireFront did, and the only symptom was its water check silently
  no-opping so ground fire could cross rivers. `ZNetScene` and `EnvMan` were always `s_`;
  `GameCamera` is still `m_`. There is no rule to infer here, which is the point: reflect the
  public property where one exists, and try both spellings when it does not.

---

## Current state

**0.31.2 LIVE ON HEXIUM (2026-11-29 18:45 UTC, upload id 732) AND THUNDERSTORE (later the same day), the same
zip on both (md5 6b0fea28…; Thunderstore's copy downloaded back, every file identical).** Thunderstore needed
FireFront 1.0.6 first: Hexium's 1.0.6 package went up there unchanged except `manifest.json`, which is the
repo's `v1.0.6` one (Hexium's served copy has the BepInExPack dependency stripped). Before the RW upload the
fold's `--check-store` resolved all four pins on both stores (0 failed of 30). **0.31.2 was folded from
`937735c`, merged to `main` by PR (see git log) and tagged `v0.31.2`; 0.31.1 is tagged `v0.31.1` on `d78a5f3`.**
The only change from 0.31.1: eight more names in the default `BarrenIgnoredPickables` (owner, 2026-11-29):
`Pickable_HardRockOffspring`, `Pickable_MeatPile`, `Pickable_Hairstrands01/02`, `hanging_hairstrands`,
`LuredWisp`, `Pickable_RoyalJelly`, `Pickable_GlowWorm`; 48 names now. A file 0.31.1 wrote keeps its list
(BepInEx never replaces a written value), which the changelog tells owners. Zip md5 6b0fea28…, inner DLL
240153d8…, byte-identical to the DLL the autotest passed 18/18 with FireFront 1.0.6 (new B09: jelly, wisp,
hair strand pick on barren ground); fold 0 failed of 28; revprobe 219/219 members on client and server;
harness 559/559. CDN copy matches file for file except `manifest.json` (Hexium's rewrite).
NOT ASSESSED, as for 0.31.1: a real client's eyes, a second real player, a clean mod-manager install, old saves.

**0.31.1 LIVE ON HEXIUM ONLY since 2026-11-29 18:40 UTC (RavenIronStudios, upload id 732, the owner's call;
never sent to Thunderstore, which then had no FireFront 1.0.6; Thunderstore went from 0.30.0 to 0.31.2).** Branch `release/0.31.1` (local,
not pushed when this was written): `cafb762` the fixes, `2709b42` the merge of `origin/release/0.31.0`
plus the bump, `d78a5f3` the forged README. **0.31.0 was already live (2026-11-25) from
`origin/release/0.31.0`, a branch `main` never received** (version, FireFront 1.0.5 pin, changelog;
no code): check the store's latest, not this file, before choosing a version. Zip
`HexiumDist/RagnaroksWrath-v0.31.1.zip` (md5 a7af8819…, inner DLL e3b06a5b…), folded by the new
`fold-package.py` from a fresh clone of `d78a5f3`; the clone's DLL was byte-identical to the one tested.
The CDN copy matches it file for file except `manifest.json` (Hexium's rewrite).
Pins: BepInExPack 5.4.2360, **FireFront 1.0.6** (all five reflected surfaces read out of the shipped 1.0.6 DLL,
and a test server logged `FireFront 1.0.6 detected — bridging`, per-fire igniters and a storm bolt
through `IgniteGroundNear`).
What 0.31.1 fixes: (1) barren ground refused EVERY pickable, stone and flint included; it now spares
the names in the new main-file setting `BarrenIgnoredPickables` (40 vanilla prefabs by default:
minerals, dead wood, cores, eggs, remains, dwarven goods; `ConsequenceMath.DefaultBarrenExemptPickables`).
The grudge refusal does not read the list. (2) Storms and titles reached the whole server:
`WeatherSystem` sent its own "A devastating storm gathers." / "The storm passes." to everybody on top of
vanilla's in-area banner, and `TitleSystem` sent every title to everybody. Both `ToEveryone` calls are
gone: vanilla's `m_startMessage`/`m_endMessage` already reach every player inside the storm (client
side, `RandEventSystem.SetActiveEvent`, end=true on clear, natural or `wrath storm stop`), and a title
goes to its earner (`MessageFeed.ToCharacter`, not rate-limited) and to players within 64 m
(`ToPlayersNear` with `exceptPlayerId`). Owner's call; it reverses the old "world-wide on purpose" comment.
**Gate:** Release build 0 warnings; revprobe 74/74 types and 219/219 members on the 1.0.31 client and
server; harness 559/559; **headless 1.0.31 dedicated-server autotest
`~/valheim-testbed/autotest-ragnarokswrath/run.sh` (outside the repo) 17/17 on the shipped DLL, with
FireFront 1.0.6 loaded.** It drives real Pickable prefabs through `Pickable.Interact` (a probe on
`RPC_Pick` records the pick and skips its body), and three FAKE players (persistent character ZDOs with
their own owner uid, appended to `ZNet.GetAllCharacterZDOS`) with a probe recording every `ShowMessage`
and its addressee. **Control: the same rig on the pre-fix `main` (0.30.0 code) FAILS T01/T02/T03/S04.**
NOT ASSESSED: a real client's eyes on the hover line and banner, a second real player, a clean
mod-manager install of the zip, old saves (gate steps 9-11). No `LICENSE.md` ships: none was ever chosen.
Built on Linux against a `libs\` made by publicizing libs-Tools' 1.0.31 set.

**0.30.0 cut 2026-11-17 (pins FireFront 1.0.4, BepInExPack 5.4.2360; both live on Hexium and
Thunderstore that day), packaged from a fresh clone, NOT uploaded.** Merged to `main` the same
day as PR #16 (`186b87a`), right after PR #15 brought 0.29.1 in, and tagged `v0.30.0`, the repo's
first tag. `main`'s tree is byte-identical to the commit the zip was built from. Its contents were VERIFIED IN-GAME
2026-11-17 on Storm10 (Valheim 1.0.20, FireFront 1.0.4, the `testing` Gale client):**
- **ServerSync** handshake: both sides sent `Ragnarok's Wrath version 0.29.0 and minimum version
  0.29.0`; the client logged `Received 138 configs … from the server`; an admin's Configuration
  Manager edit reached the server (`Received 1 configs … from client`) and came back down.
- **Forced storms**: `wrath storm start` forwarded the player's position; `stop` ended it.
- **Live storm settings**: `sky off/on` and `size 1500/150` reached the RUNNING storm on server and
  client ("the running storm included"). The first cut changed only the templates, because vanilla
  runs an event from `ev.Clone()`; the owner caught it by eye ("the sky never changed").
- **Realistic lightning**: every bolt that cleared the homestead standoff took a TREE, FireFront
  caught each one, the client built the bolt material (`Sprites/Default`) and found vanilla's
  ThunderStorm `Thunder`, and the owner confirmed by eye that it looks good. Close-strike DAMAGE was
  not exercised (nobody stood within 8 m); natural bolts take the same path as `wrath storm strike`.
- **Chosen titles**: choosing a title with `/wrath title` in chat works, confirmed by the owner in
  game 2026-11-17, after Stormrider was earned.
- Still unverified: lightning damage, and whether a non-admin client's own file stays untouched
  under ServerSync (the admin's did change, via CM).

**0.29.0 cut 2026-09-25: the wild answers a spawn war again**, the fix below, with the BepInExPack
pin moved to 5.4.2351 (Hexium's current) and FireFront left at 1.0.2. Its code is the tested build's;
only the version strings changed. **0.28.0 and FireFront 1.0.2 went live on Hexium 2026-09-24**
(23:32–23:33 UTC). Valheim 1.0.16 (2026-09-25) needed nothing: network version still 40, all 122
apiprobe surfaces resolve on client and server, and revprobe binds the shipped RW 0.28.0 and
FireFront 1.0.2 clean on both. The other four mods' shipped binaries were not revprobed on 1.0.16.

**VERIFIED IN-GAME 2026-09-25 (Storm10 + the `testing` client, both on Valheim 1.0.16 and this build,
md5 7b1e8d46): the wild answers.** One Meadows forest zone, (5,-5), three 15-minute rounds, culling
every 60 s so only the chance roll decided. Deer spawns per round (deer spawned in brackets):

| Round | Deer | Boar spawns | `SpawnWar` lines |
|---|---|---|---|
| C1, no war | 2 (5) | 3 | 0 |
| W, war | 9 (16), one every 101 s, 9 of 9 rolls | 6 | 9 |
| C2, no war | 5 (9) | 4 | 0 |

- Every W spawn followed a `war census … Deer 50% -> 100%, 0 of cap 4` line. That also confirms
  vanilla 1.0.16's deer and boar numbers: chance 50%, cap 4, interval about 100 s.
- The war resolved `Wild`, with relics off on the server.
- The config migration removed `ContestWildMaxSpawned` from both advanced files ON DISK under real
  BepInEx.
- Hostile spawns: 2 / 4 / 1. There's no sign of the same-pass side effect at this size.
- **The cap held**, in a follow-up 10-minute war round with NO culling (11:19–11:29).
  - Deer sat at `4 of cap 4` with the chance raised to 100%, and nothing spawned.
  - Boar went from `3 of cap 4` to one `Spawned Boar x 1`, where boar groups are otherwise up to 3.
    The group budget trimmed it to fit. Then `4 of cap 4`, and nothing more.
  - So the war refills toward vanilla's cap and never past it.

**Ships in 0.29.0 (PR #13): the wild answers a spawn war again.** `Patch_SpawnWar` replaces the dead
war horns (see the first known trap and the locked-decisions row); `ContestWildMaxSpawned` retires at
config version 3. An Opus review of the first cut found six things, all fixed or documented:
- the catch-up overshoot (hence the one-attempt gate);
- alt-biome lists and out-of-biome spawners in the log;
- two stale doc claims;
- two real migration bugs. `ConfigMigration.Finish` never saved an ADVANCED-file drop, because
  `ConfigFile.Remove` does not save, so every 0.28.0 install would have been told the key was gone,
  stamped, and kept it. And a retirement ignored a line an interrupted run left at the key's new place.

Vanilla's shared same-pass counter can let a war's wildlife spawn cost a later hostile spawner one
interval. That one is documented in `Patch_SpawnWar`, not fixed.

Harness 491/491, and each new test was proved to fail without its fix. apiprobe resolves every
surface on 1.0.15 and 1.0.16. **In-game acceptance was an A/B on the same Meadows
spot: no war, war, no war** (passed; results above). The war arm must refill deer clearly faster, counted from `Spawned Deer
x N` in the CLIENT's LogOutput, because the zone owner runs the spawns. The first raise logs
`SpawnWar: the wild answers the war in zone ...` once; under VerboseLogging a `SpawnWar: war census`
line every minute gives each raised spawner's chance and its ZDO count against the cap. Full
protocol: `_handoffs/RW-warhorn-pheromone-check.md` (outside the repo). `docs/CONFIG.md` was
regenerated for 0.29.0 from the two files that build wrote on Storm10 (config version 3).

**Built and VERIFIED IN-GAME (2026-09-24, 0.28.0, dedicated server Storm10 on Valheim 1.0.15 with
FireFront 1.0.2): storm lightning checks the rain where it would land, and the config is two files.**
0.28.0 is the rain fix and the config layout (worked on as "0.27.6", never released under that
number) stacked on PR #9 (`fix/review-2026-09-24`, a separate session's review fixes), so one test
covered the combined build. **Rain**, `StormsForceWeather` off: `fireweather force Rain` — FireFront's
own admin command, which sets the server's `EnvMan.m_debugEnv`, the first override vanilla's resolver
checks and one `IsRainingAt` replays — gave 3 of 3 bolts `withheld ... FireFront reads rain there`;
`force Clear` let the next bolt strike (FireFront then showed 5 ground fires); after `reset`, natural
weather let five bolts strike under a clear sky. Note the forced debug environment also moves the server's
own `CurrentEnvironment` headless (the storm line read 'Rain'); the storm-start text now says so.
**Layout**: Storm10's layout-1 config with custom values (its production file as 0.27.5 wrote it,
plus the rain-test timings, last saved by the unreleased 0.27.6 test build) migrated under real
BepInEx on Storm10 and on a copy of it (`ValheimServers\Storm28`, port 2479) with all 146 values
unchanged by name-for-name comparison — 145 moved and `AnnounceTitles` already in place, which is
why the boot line says 145; the production file exactly as 0.27.5 wrote it is the harness fixture
`tests\CoreTests\fixtures\written-by-0.27.5.cfg`; the second boot was a byte-identical no-op; a player's own
client config migrated the same way on launch; and an interrupted migration rebuilt by hand kept a
value edited in the new place (with its warning) while a default left there lost to the old value.
The five findings of the 0.28.0 adversarial review (the two-file traps above) are fixed, and each fix
is pinned by a test that fails without it (proved by reverting each).

**Built and VERIFIED IN-GAME (2026-09-23, 0.27.5, dedicated server Storm10 on Valheim 1.0.15): storms
end unwatched.** Reported the same day: a storm never stopped once its zone emptied. Cause in the
known trap above. Three phases, each the control for the next: on **0.27.4** a player walked out of a
180 s storm and stayed online, and at 5 min 12 s it had not ended (they logged off 3 s later, and it
still had not ended when the server stopped 16 s after that); the server was stopped with that
frozen storm saved, booted on **0.27.5** with nobody online, vanilla restored the storm by name
(`Random event set: ragnarokswrath_devastating_storm_dry`) and it logged `storm ended` within 2½ min;
on 0.27.5 a player walked out of a fresh 180 s storm and it ended at 181 s. The same run showed the
review fix: `storm began` now lands in the same second as `storm started`, where 0.27.4 logged it a
weather tick later. Storm10 is back on its production storm settings (`.pre-stormclock-20260923`
holds them); the test settings (60–120 s interval, 180 s storms, verbose) are kept beside the cfg as
`.stormclock-test-20260923`. It still runs RW 0.27.5, with 0.27.4 kept as `.0.27.4.bak`.
**0.27.4 (2026-09-23): the FireFront pin moved 0.21.2 → 1.0.0, and BepInExPack 5.4.2333 → 5.4.2350.
No code changed.** See the dependency trap above. FireFront 1.0.0's surfaces were checked by
decompiling the copy Hexium serves and by booting Storm10 on RW 0.27.4 + FireFront 1.0.0 (both
now left in place there; the replaced DLLs sit beside them as `.0.27.3.bak` / `.0.24.0.bak`):
`FireFront 1.0.0 detected — bridging` and a minute of ticks without a warning. The igniter and
lightning members resolve lazily, only with a fire or a storm, so that boot did not exercise them;
the decompile does.

**Ships in 0.27.3 (merged 2026-09-23): the build no longer embeds the build machine's folders.**
Every shipped DLL through 0.27.2 carried the absolute PDB path (C:\Users\<name>\…) in its PE
debug directory. The csproj now sets DeterministicSourcePaths and always names the repo root as
a SourceRoot, so the DLL carries /_/…/RagnaroksWrath.pdb and neither the DLL nor the PDB names a
local path; the IL is unchanged. The 0.27.3 changelog says so without quoting a path. Keep in
mind the md5 now follows the commit AND the source bytes rather than the checkout folder (the
PDB's Source Link URL carries the commit, and each source file's checksum feeds the PDB id the
DLL embeds), so a DLL built from a dirty tree and one built from the commit that records it
differ byte-wise with identical IL. **Line endings are source bytes, and this repo has no
`.gitattributes`:** on 2026-09-23 the working tree held 23 CRLF and 51 LF `.cs` files (tools
write LF; a Git for Windows checkout writes CRLF), so a package built in the working tree was
reproducible by nobody. A verification agent proved it both ways — a plain clone built a
different md5, and the same clone with the working tree's exact bytes copied over matched.
**Package from a fresh clone of the pushed commit**, not from this folder; 0.27.3 was.

**Built and VERIFIED IN-GAME (2026-09-23, 0.27.3, dedicated server Storm10 on Valheim 1.0.15):
a boss that kills you is marked and never levelled.** Reported live the same day: a Queen who had
killed the owner twice reached `NemesisMaxLevel` 3 and, with vanilla's LINEAR health scaling
(`GetMaxHealthBase() * level`), fought at three times her health — almost unbeatable. The fix is
the owner's choice among four offered (one extra star on bosses, mark but never level, leave
it, a default-off toggle): mark, never level (`Patch_Nemesis`, gated on `IsBoss()`). Verified with a control, because a guard that suppressed EVERY level-up looks the
same on the boss row: Eikthyr killed TestNomad twice and logged `kills 2, level 1, boss — marked
but never levelled`, and the owner read `slayer of TestNomad x2` on his boss bar by eye; a
greydwarf killed them twice and climbed 1 → 2 → 3. **The instrument trap that cost a round-trip:
the death hook runs on the VICTIM'S CLIENT, so its `Nemesis:` lines are in the client's
LogOutput (the Gale profile's), never the server's.** Lowering the cap was never a fix —
`NemesisMark.NextLevel` refuses to demote by design, so marks already in a world stay where
they are; a `wrath nemesis` recovery command is designed but deliberately unbuilt.

**Built and VERIFIED IN-GAME (2026-09-18, 0.27.2, dedicated server Storm10 on Valheim 1.0.15):
two-sky storms, AND the rain gate they hang off — which turned out to have never worked on a
dedicated server.** Two phases, one config key apart, same binary:
`StormDryChance 0` gave **4 wet storms and 0 bolts** (one of them a storm RESUMED across a
restart, which also proves liveness re-derives the look from the live event's name);
`StormDryChance 1` gave a bolt on the **first** dry storm, into a tree, spreading to ground fire
and banked as scorch. The second phase is the control that matters: four silent wet storms look
identical to a `FireSystem` that never ran, and only the dry storm striking immediately tells
those apart. Under the pre-fix gate, four clean wet storms was a ~0.16% outcome.
The owner confirmed the client half by eye and, for the first time here, by `devcommands` then
`env`, which prints `Environment: EnvSetup: ThunderStorm.` / `Eikthyr.` — an authoritative
client-side read of the storm sky. Vanilla's own `env` is `onlyServer:true, isCheat:true` and is
useless to a joined client; ServerDevcommands' override is what makes this work, and only for a
player on the adminlist. **The instrument lesson: the old `storm began` line said `sky is
'Clear'` while every client stood in a thunderstorm, and that is why the 2026-08-27 "verification"
passed. It now names whose sky the value is.** See the storm-lightning entry above for the
mechanism and `LightningStrike.SkyAllows` for the fix.

**Built and VERIFIED IN-GAME (2026-09-03, 0.26.0, on a CLONED server install with the full
Ravenrest modpack and Seasonality 3.8.0 live): storms anchor in the wild.** The owner stood
inside their base with the storm overdue: no event, no banner, and the verbose
`storm holds — every player is at a homestead` line exactly once. They stepped into the open
and the next weather tick set the vanilla event and logged `storm started at (-6, 41)`; the
storm ran under Seasonality's untouched `Clear` sky and lifted on schedule. Backlog task 16.
Later the same session, with `StormsForceWeather` on and `Eikthyr` staged on BOTH the clone and
the client: Eikthyr's dark sky and thunder rendered over Seasonality's winter, confirmed by
the owner's eyes, and bolts landed and FireFront burned ground under it — see the compatibility
section for why the toggle works alongside Seasonality after all. The three earlier storms under
the production config (forced weather off) were invisible except for a four-second banner and
rolled no bolt: the storm look is a config choice, not a fault.
Operational lesson from the same run, recorded in memory: verification runs get their OWN
cloned install (`C:\Users\donfr\ValheimServers\StormTest`, port 2476, own `-savedir`, plugins
mirrored from the owner's `raveniron` Gale profile) — the Steam install IS Ravenrest and its
plugin set had already drifted behind the profile far enough for Jotunn to refuse the join.

**Built and VERIFIED IN-GAME (2026-09-03, on the LIVE Ravenrest server, with Seasonality installed — 0.25.0+): season sync.** `SeasonSync`
broadcasts the season to every client on `SeasonSystem`'s own 10s cadence, because
`Current` was only ever assigned on the simulation authority and a pure client therefore
believed it was Spring for the whole session. Every in-mod gameplay consumer of the
season runs server-side, so nothing here looked broken — the cost landed on Undertow,
which computes its current field on the peer that OWNS a hull and asked us for a season
it could never get. Absolute and unconditional rather than on-change, so a joining
client is right within a tick and a dropped packet heals itself; the receiver refuses to
act on the authority, which absorbs a listen host's copy of its own broadcast.
**The instrument is `wrath status`, which now names the season's SOURCE on both sides** —
mandatory here, because Spring is index 0 and so is "nothing has ever told us", so the
season alone cannot distinguish a working sync from none. VERIFIED by exactly that instrument: a pure client on Ravenrest typed `wrath status` and read
back `season Summer (synced from the server), day 141` — non-Spring, source-marked, and
agreeing with Seasonality's own HUD. The same screenshot is the first live proof of the
rule-4 deference with Seasonality actually installed: the server resolved Summer through
its global keys, not our clock.

**Built and verified in-game (2026-08-27, 0.23.0, dedicated server): storm lightning** —
the first post-roadmap feature. Six strikes over three storms: dry-sky gate, FireFront
ignition and spread, scorch banked in the store, rivalry billing NOBODY (natural fire by
construction), the homestead standoff refusing a real bolt by log line, Centre line and
the Eikthyr storm look confirmed by the owner's eyes. FireFront became a listed store
manifest dependency the same day (packaging only — the code stays soft-dependent).
Key operational fact: a WET forced storm look (`ThunderStorm`, the default) suppresses
lightning; `Eikthyr` is the dry storm that allows both. See backlog task 15.
**CORRECTED 2026-09-18 (0.27.2): this used to say "via the rain gate", and that mechanism was
never real on a dedicated server.** `EnvMan.IsWet()` cannot see a forced sky there — vanilla
resolves the override only via `RandEventSystem.GetEnvOverride()`, whose `m_activeEvent` is set
behind a `(bool)Player.m_localPlayer` gate — and cannot see natural weather either, because
`EnvMan.UpdateEnvironment`'s biome roll returns early when `Utils.GetMainCamera()` is null. Both
gates are permanently true headless, so `IsWet()` is FROZEN at `Awake`'s default `EnvSetup` for
the process lifetime. The 2026-08-27 run that "verified" this most likely watched that frozen
default happen to agree with the roll. Caught live on Storm10 on 2026-09-18 by a bolt landing
one log line after the mod announced rain would suppress it, in both of that session's wet
storms, while the client showed the vanilla `Wet` status. `FireSystem` now gates on
`WeatherSystem.StormIsDry` whenever `StormsForceWeather` is on — see `LightningStrike.SkyAllows`
— and until 0.28.0 consulted `EnvMan.IsWet()` when no sky was forced. **That fallback was honest
only on a listen host.** On a dedicated server the same camera gate froze it at `Awake`'s default
(dry), so with no sky forced — the DEFAULT config — lightning ignored natural rain. Fixed in 0.28.0:
each unforced bolt asks FireFront's `IsRainingAt` about the spot it would land, and never reads
`EnvMan.IsWet()` at all (verified in-game 2026-09-24, see the top of Current state). A listen host was never affected by the forced-sky bug either: it has a local player, so the override resolves and old and new
agree. **FireFront was never affected either** — it already reads the authoritative
`RandEventSystem.GetCurrentRandomEvent()`; an early reading of its `raining 0/0` heartbeat as a
shared bug was wrong, that ratio is `wet/burning` and simply meant nothing was alight.

**Built and verified in-game:** plugin loads, config binds, `WorldTick` drives systems,
`SeasonSystem` resolves a real season from the world day (confirmed: logged `Summer` on an
established world, not the `Spring` enum default — a brand-new world legitimately logs `Spring`
at day 0, so read that line together with `resolved EnvMan.GetCurrentDay accessor` above it).
`Persistence` is covered by the paragraph below.

**Built and unit-tested (477/477 at 0.28.0; this line started at 117):** `ZoneKey`, `ZoneClock` (credit-on-contact drift timing),
`ZoneState`, `Persistence` (world-scoped, atomic, fail-safe), `ModConfig`, `MessageFeed`.

**Verified in-game, both paths:** `Persistence`, verified 2026-08-25 at v0.1.6
on **both** paths — singleplayer (a Steam Cloud world) and a real dedicated server (a
`worlds_local` world) — with `dedicated=True` logged on the server binary, which is the one fact
no client run can establish. Store written, file on disk, read back with values intact, `.bak`
rotated, no `.tmp` orphaned. The two worlds produced two separate stores in the same directory,
so world-scoping is now demonstrated rather than only unit-tested.

**Known open bugs:** one in every SHIPPED build from 0.27.0 through 0.28.0: the wild side of a
spawn war does nothing (Valheim 1.0.7 stopped reading the pheromone fields it relied on). Fixed in
0.29.0 and verified in-game; it stays open for every server until 0.29.0 is on the store and
installed. See the top of Current state. The one found 2026-09-23 (with `StormsForceWeather` off, a dedicated server's storm lightning
ignored natural rain) is fixed in 0.28.0 and verified in-game.

The wholly-corrupt-file case was fixed 2026-08-25. `File.ReadAllLines`
does not throw on binary garbage — it returns junk strings that each fail per-line parsing — so
`Load()` now also treats "the file had content, nothing parsed, and at least one line failed" as
corruption: error-level log naming the file, then quarantine to `.corrupt` so the next autosave
cannot overwrite the evidence. A header-only file stays on the quiet path (nothing failed, so
nothing is wrong) and a partially-corrupt one stays on per-line isolation. One non-obvious part of
the fix: the version header is now recognised by **content**, not by being line 1 — skipping line 1
unconditionally swallowed the only line a short binary file has, which is what hid the bug.

**Built and verified in-game (2026-08-26, v0.7.1, by eye):** `ZoneSync` + `PlagueFog` — the
server-to-client state sync and the first visual. A player stood in the outbreak and SAW the
miasma: store -> per-peer ring push -> routed RPC -> client cache -> emission math ->
particles, every link live. Valheim strips standard particle shaders; `Sprites/Default` is
the first that ships, and the chosen shader is logged.

**Built and verified in-game (2026-08-26, v0.6.0, dedicated server):**
 `TitleSystem` +
`TitleStore` + `TitleSync` + the first amended-rule-1 postfix — Plaguewalker earned live by
walking into the outbreak, titles file created beside the zone store. `FarmingSystem` fully
verified headless: planted crops counted from the world save with nobody online, depletion
matching the configured rate. Nameplate RENDER still needs a second player's eyes.

**Built and verified headless (2026-08-25, v0.5.0, dedicated server):**
 `WorldStateSystem`
(initial condition Stable, burden 2.08 vs 2.1 predicted, no announcement on boot by design)
and `EcologySystem` (+0.00022 corruption in one tick with nobody online, matching the
predicted rate). `FarmingSystem` is built and registered; its sweep needs crops planted to
verify, and its growth/yield CONSUMER side waits for the client plugin's state sync.

**Built and verified in-game (2026-08-25, v0.4.0, dedicated server):**
 `PlagueSystem` +
plague growth in `BiomeDrift`. Spread, growth, cure and persistence all observed live from a
hand-seeded patient zero; every measured rate matched prediction once credit-on-contact
backlogs were accounted. Uncontacted zones neither grow nor heal — drift acts only where
players are, in both directions.

**Built and verified in-game (2026-08-25, v0.3.0 + FireFront 0.17.2, dedicated server):**

`FireSystem`, end to end with a player-lit fire: client patch -> RPC forward -> server sim ->
reflection bridge -> scorch in four zones (rate matched prediction to four decimals) ->
survived a server restart -> recovered via BiomeDrift once the fires were gone. FireFront must
be installed client-side too: ignition damage processes on the piece's owner.

**Built and verified in-game (2026-08-25, v0.2.2, dedicated server):**
 `WeatherSystem` +
`WindSystem` (+ `StormArea`, `WindState`). A scheduler-fired Devastating Storm was seen by a
player: announcement and banner on screen, `fireRisk x1.80, plagueSpread x1.50, wind x2.00` at
the storm centre returning to x1.00 when it lifted, and the sky logged `'Clear'` at every
transition across three storms — rule 4 held by evidence, not assertion. One unplanned case
passed too: vanilla saves the active event into the world file, and a storm resumed across a
server restart was picked up correctly because storm liveness reads vanilla's own event state
rather than a parallel timer.

**Built and verified in-game (2026-08-25, v0.1.8, dedicated server):** `BiomeStateSystem` +

`BiomeDrift`. Contact detection reads live character ZDOs — `drifted 9 of 9 contacted zone(s)`
for a contact radius of 1, the 9 zones landing in the store as a 3x3 block around the player,
frost climbing 0.0024 to 0.0117 across two saves. Measured 0.280/h against a predicted 0.28/h.

**Nothing is "not started".** This line read *"Not started: every other system, all Harmony
patches, the entire client plugin"* until 2026-09-18, by which time all three claims were false:
every system on the roadmap is built, seven Harmony patches ship in `Patches\`, and the separate
client plugin was not built because it was **retired by decision** in favour of one role-aware DLL
— see the locked-decisions table. The client-side work that line was waiting for exists as
`Net\` (six syncs) and `Visuals\` (five procedural effects).

**Two empty `// TODO: implement` stubs were deleted the same day: `Patch_EnvMan.cs` and
`Patch_ZNetScene.cs`.** Neither was referenced anywhere, and both were named after the two things
this file most insists must never happen — rule 4's "never patch `EnvMan` environment selection",
and the `ZNetScene.CreateObjectsSorted` → `DestroyZDO` prefab landmine. An empty file called
`Patch_EnvMan.cs` sitting in `Patches\` reads as pending work rather than as a decision, which is
exactly backwards. If either name ever reappears, it should be because someone deliberately
revisited a locked decision, not because a stub invited them to fill it in.


See `docs/BACKLOG.md` for what to build next and in what order.

---

## Working agreement

- **Run `.\tools\run-tests.ps1` before every commit.** It is two seconds and it covers exactly
  the logic that fails silently.
- **Add tests for anything with serialization, parsing, or drift math.** The harness compiles
  the *shipping* source, not a copy — a harness that duplicates logic proves nothing and
  drifts.
- **At least one serialization test must round-trip through the SHIPPING writer.** Every
  `Persistence` fixture was hand-built with `File.WriteAllLines`, which emits no BOM, while the
  writer used `Encoding.UTF8`, which does. The tests agreed with each other and disagreed with
  the file on disk for as long as they existed. Assert on bytes the mod actually wrote.
- **A rounding floor near a per-tick delta does not slow a system, it stops it.** `BiomeDrift`
  snapped any decayed value under 5e-4 to zero, which also ate the ~3e-5 a tick of frost adds:
  each pass zeroed what the last one gained, so frost could never accumulate in any season while
  every log line looked healthy. Epsilon is a float-dust guard now (1e-6), and the regression
  tests run at the real default rates and interval so a tuning change cannot quietly restore it.
- **Prove a new test fails without its fix.**
 The BOM was first written up here as a
  quarantine bug; reverting the fix showed `File.ReadAllLines` consumes a BOM and `Load()` was
  never affected — a format defect, not a correctness one. One revert-and-rerun turned a
  confident guess into a fact, and corrected the claim before it reached the docs.
- **A clean build proves nothing about member access.** Anything reaching into game internals
  needs one in-game run before it is done.
- **Verify game APIs with `tools\dnread.py` rather than assuming.** It reports whether a method
  exists and whether it is static, without launching Valheim.
- **Ask before changing anything in the locked-decisions table.** Those were deliberate calls,
  several of them reversals of an earlier plan.
