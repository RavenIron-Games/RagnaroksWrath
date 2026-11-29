<!--
  SOURCE of the store README (README schema v3.1). Edit THIS file, never README.md. Forge it from the repo root with:
    python3 ../libs-Tools/readme-forge/forge_readme.py README.src.md README.md --manifest manifest.json --code-root RagnaroksWrath --check-badges
  tools/package.ps1 ships the root README.md. Every setting name goes through {{key ...}} and is checked against the C# source.
  One NEW IN section only: when a version ships, REPLACE it; the old one lives in CHANGELOG.md.
-->
# ⛈️ Ragnarok's Wrath

{{rune ᚺ | RAGNAROK'S WRATH | THE LAND REMEMBERS | 4a6b2e}}
{{badge VERSION | {{version}} | 8b1e1e}}
{{badge CLIENT + SERVER | ONE DLL ON BOTH | 1f4e79}}

| ⛈️ **Storms** | 🦠 **Plague** | 🧠 **Every zone** | 🚫 **No HUD** |
|:-:|:-:|:-:|:-:|
| with their own sky and lightning | that spreads, and gets into you | remembers, across restarts | the world shows you itself |

> *The land remembers who walked it. It remembers who burned the old forest, who left the plague to fester, who planted where others only took. The skalds say the world keeps its own saga, and Ragnarok is only the last page of it.*

### The world reacts, and it remembers.

Seasons turn, storms rage, plague takes root and creeps, fire leaves scars, farmed soil tires, the wild wages war on the blight, and the land holds grudges against the people who hurt it, then raises stone monuments where its stories end. Every zone quietly keeps score of what has happened there, across restarts, forever.

There is no tracker, no dashboard, no HUD. The world tells you itself: a sickly fog in a blighted valley, ash drifting over an old burn scar, a deer that staggers, a bush that refuses your hand specifically, runes glowing on a stone that remembers a fire.

---

{{rune ᛞ | NEW IN {{version}} | THE LAND KEEPS ITS STONES | 8b1e1e}}

**Barren ground lets you pick up stone and flint again (and wisps, jelly and hair strands), and storms and titles stop shouting across the whole server.**

| You | It |
|---|---|
| **Walk barren ground** | berries, mushrooms and crops still refuse you, but stone, flint, branches, ores, cores, eggs, old remains, wisps, royal jelly and hair strands can be taken again. They lie on the land; they do not grow from it |
| **Run the server** | {{key BarrenIgnoredPickables}} lists what barren ground never blocks. Add a name to free it, remove one to lock it, empty it to block everything |
| **Stand far from a storm** | you no longer hear about it. The storm's own banner still greets everyone inside it, and anyone who walks in |
| **Earn a title** | you are told, and so are the players standing near you. Nobody else |
| **Update from 0.31.1** | a server keeps the list it already wrote: add the eight new names, or delete the {{key BarrenIgnoredPickables}} line to take the new default |
| **Update** | the server and every player together: a player on any other version is refused at the door |

🔹 Everything else in this version, and every version before it, is in the CHANGELOG.

---

{{rune ᚾ | BEFORE YOU INSTALL | READ THIS | b8860b}}

| | If… | Then… |
|---|---|---|
| 🤝 | you play on a **server** | install it on the server **and every player**: the same DLL does both jobs. Every player must run **exactly the server's version**, or the server turns them away with a message naming both. |
| 🔥 | you install **by hand** | install **FireFront** (Raven Iron) too, and keep it current. Mod managers bring it for you. Without it, fire scars, arson and storm lightning sleep; everything else runs. |
| ⚖️ | you change the **config** | change it on the server: every player gets the server's settings at login and whenever they change, and only admins can change them from in game. Each player keeps their own visual effects. |
| ☁️ | you play single player on a **Steam Cloud** world | the land's memory lives beside the local save and does not travel with the cloud: move machines and the land starts fresh. Dedicated servers and local worlds are unaffected. |
| 🧪 | you want to know **how finished it is** | every system is live and checked on a dedicated server, most rates to four decimal places against prediction, but it is an early, evolving mod. Report anything strange: the logs are chatty in all the right places. |

---

{{rune ᛊ | I | SEASONS | 4a6b2e}}

**Spring, Summer, Fall, Winter: they change how the world plays, never how it looks.**

| The season | What it does |
|---|---|
| 🍂 **Gameplay, not paint** | plague growth, frost, farming and how fast burnt land heals all swing with the season |
| 🔄 **One clock, never two** | runs its own clock, or uses the season from **Seasonality** or **Seasons** (shudnal) when one is installed |

---

{{rune ᚦ | II | DEVASTATING STORMS | 4a6b2e}}

**Real vanilla events, with banner, music and timer, on the wrath's own schedule.**

| The storm | What it does |
|---|---|
| ⛈️ **Positional** | a storm has an area: plague spreads faster inside it and nowhere else |
| ⚔️ **It feeds the war** | a storm over contested ground escalates the fight beneath it |
| 🌩️ **Its own sky** | each storm rolls a rain-lashed thunderstorm or Eikthyr's dry, crackling dark, through the game's own event override; it works alongside Seasonality, and one setting hands the sky back to your weather mod |
| ⚡ **Real lightning** | with FireFront: a jagged, branching bolt from the clouds, flickering through its return strokes, a flash that lights the trees, and thunder at the speed of sound, a crack overhead or a rumble seconds after a distant flash |
| 🌲 **It finds the tallest thing** | a bolt goes for the highest tree or ridge near where it was heading, and never lands near anything player-built |
| 🔥 **It burns and it hurts** | it starts a real fire unless it rains there, and anyone within a few metres takes lightning damage and is thrown back |
| 🎛️ **Admins steer it** | `wrath storm start`, `stop`, `strike`, and `set` the sky, length, size (a radius up to 5 km) or lightning while it rages |

<details>
<summary>📖 <b>Read the saga</b> — wet storms and dry storms</summary>

Each storm rolls wet or dry. The wet sky brings rain: its bolts strike, flash and hurt just the same, but start no fire. The dry sky is dark and thundery with no rain, and it is the warning that this storm can set the land alight. {{key StormDryChance}} decides the mix. Changing the sky takes effect at once, on every player, even in a storm already raging.

</details>

---

{{rune ᛇ | III | PLAGUE | 4a6b2e}}

**A spreading, curable sickness that lives in the ground, and then in you.**

| The plague | What it does |
|---|---|
| 🦠 **It starts on its own** | every so often an outbreak quietly takes root where people live and walk, likelier on corrupted or burnt land, carried by storms |
| 🐛 **It creeps** | it grows where players linger, spreads along its frontier, feeds on corruption, rides storms, and dies back through winter or neglect |
| 🌫️ **You see the land go wrong** | a **grey-green miasma** where it runs deep: no marker, no map icon |
| 🤒 **It gets into you** | stand in it and exposure builds over tens of minutes into a real sickness, stamina first, then healing, shown as a vanilla status icon |
| 🍯 **You can shake it** | leaving drains it, rest drains it faster, poison-resist mead slows the intake. Relogging is not a cure |
| ❄️ **The cold bites too** | on high-frost ground you are chilled where vanilla would not call it cold, and your breath fogs; a campfire or frost-resist mead answers it |

---

{{rune ᚲ | IV | FIRE SCARS | 4a6b2e}}

**With FireFront, a fire chars the land itself.**

| The fire | What it leaves |
|---|---|
| 🔥 **Scorch** | burning zones gain scorch, which holds back recovery and outlives the flames |
| 🌋 **Ash** | grey ash drifts over old burn scars, thinning as the land heals |
| 🕯️ **Arson has a name** | FireFront tells the wrath who lit each fire, across its whole spread |

<details>
<summary>📖 <b>Read the saga</b> — why FireFront, and what if it is missing</summary>

**FireFront owns every flame.** Ragnarok's Wrath ships no second fire simulation: it reads where FireFront is burning, records the scorch, and asks FireFront to light what storm lightning strikes. FireFront is a dependency, so mod managers install the pair together.

**Without FireFront the fire systems sleep.** An older FireFront does not error either: a feature it cannot reach is simply never reached, and the log names what it could not find, at boot or the first time it looks. Keep FireFront current for all of it.

</details>

---

{{rune ᛒ | V | LAND THAT KEEPS SCORE | 4a6b2e}}

**Sick land acts like it. Tired land grows slow.**

| The land | What it does |
|---|---|
| 🌱 **Tired fields** | fertility tires under dense crops, and crops in depleted soil take up to twice as long, so resting a field genuinely pays |
| ☠️ **Corruption** | blighted and burnt ground corrupts, and corruption feeds the plague |
| 🫐 **Barren ground** | berry bushes, mushrooms and crops stop yielding on plagued or burnt ground; stone, flint and what else lies on the land can still be taken |
| 🦌 **Sick wildlife** | animals stagger visibly sick |
| 🥀 **Withering crops** | crops in deeply blighted soil wither and die |
| ⭐ **Meaner spawns** | creatures born on corrupted ground come up **starred** |
| 🌍 **The world's condition** | Flourishing, Stable, Ailing, Stricken: the world judges itself and announces the turning points to everyone |

Player structures are never touched.

---

{{rune ᛏ | VI | THE LAND TAKES SIDES | 4a6b2e}}

**Every act is remembered, per zone, per player.**

| You | The land |
|---|---|
| 🌿 **Care** | planting and a healing presence book care; tended ground heals faster for its keeper and sheds their sickness sooner |
| 🔥 **Harm** | arson books harm to the arsonist by name |
| 😠 **Grudges** | grudged ground drifts harsher under your feet, refuses you berries it gives freely to others, and marks you **Ashbringer** |
| 🏅 **Standing** | regional standing earns **Warden** or **Despoiler** |
| ⚔️ **Spawn wars** | where blight and genuine care collide, the zone goes to war: the blight's spawns star harder, the wild pours in to answer, storms escalate it, and it ends one way or the other with a single line to whoever stands there |

---

{{rune ᚢ | VII | THE NEMESIS | 4a6b2e}}

**The creature that kills you is marked in that moment.**

| The nemesis | What it does |
|---|---|
| ⭐ **It grows** | it gains a star, and its nameplate remembers: *slayer of Nomad*, counted on repeat offences |
| 👑 **Bosses too, fairly** | a boss is marked but never gains a star: its health bar carries the name, and the fight stays the size it was built to be |
| 💾 **It remembers** | the mark lives in the creature's own body and survives server restarts. If it despawns, it got away |
| 🗡️ **The only cure** | kill it |

---

{{rune ᛜ | VIII | RELICS | 4a6b2e}}

**The world writes its own monuments.**

| The stone | What it does |
|---|---|
| ✨ **Blessed stones** | a great fire fully healed, a plague driven out: blessed ground heals quicker and sheds sickness faster |
| 🩸 **Cursed stones** | a war lost to the blight: cursed ground sickens you and breeds meaner things |
| 🗿 **The rare one** | the land recovering from Stricken raises one rare stone on the ground that healed the most |
| ᚱ **Glowing runes** | standing stones wear runes, gold or blood-red |
| 🔨 **Vandals** | the stones can be broken, but the land books the vandal, and it does not forget |

---

{{rune ᚨ | IX | TITLES | 4a6b2e}}

**Earned from what happened to you, never from tracked stats.**

| Title | Earned by |
|---|---|
| ⛈️ **Stormrider** · ☣️ **Plaguewalker** · ❄️ **Winterborn** | caught in a storm, stood in badly plagued ground, lived through Winter |
| 🔥 **Ashbringer** · 🌿 **Warden** · 💀 **Despoiler** | lasting harm or care to the land |

Every title you earn is kept, and you choose which one shows under your nameplate: type `/wrath title` in chat to see yours, `/wrath title <name>` to wear one, `/wrath title auto` to wear each new one as you earn it (the default), or `/wrath title none`.

---

{{rune ᚠ | THE TOOLBOX | QUICK START · COMMANDS · HOW-TO | 1b1b1b | 8b1e1e | e8c35a}}

**First ten minutes:** install it with your mod manager on the server and every player (FireFront comes with it) → play; there is nothing to press → type `wrath status` in the console to see the world's state → walk into a fog and feel it.

| Command | | Where it runs |
|---|---|---|
| `wrath status` | the world at a glance | anywhere |
| `wrath zone [x y]` | one zone's full story, underfoot when you leave out x and y | anywhere |
| `wrath relics` | peaks, stones, pending, era | anywhere |
| `wrath zone set x y field value` | set a zone's `fert`, `corr`, `scorch`, `frost` or `plague` | on the server (admin) |
| `wrath care set x y playerId value` · `wrath harm set x y playerId value` | set one player's care or harm in a zone | on the server (admin) |
| `wrath save` | write every store now | on the server (admin) |
| `wrath title [name · auto · none]` | the titles you have earned, and which one you wear | anyone, for their own title (`/wrath title` in chat) |
| `wrath storm` | the storm settings in effect | anywhere |
| `wrath storm start [dry · wet] [x z]` · `wrath storm stop` | a storm now, where you stand, or end the one raging | on the server (admin) |
| `wrath storm strike` | one lightning bolt now, near a player under the storm | on the server (admin) |
| `wrath storm set name value` | `sky`, `duration`, `size`, `wetsky`, `drysky`, `drychance`, `lightning`, `lightningon`: saved, and live at once | on the server (admin) |

Typed in game by an **admin**, the server commands go through vanilla's own admin gate, run where the world lives, and reply to your screen. Chat works too: start the line with `/`.

<details>
<summary>🛠️ <b>Fix a zone by hand</b></summary>

Stand in the zone and type `wrath zone` to read it, then `wrath zone set x y field value` with a value from 0 to 1. Server owners never need to hand-edit a save file, though they can: every store is plain tab-separated text.

</details>

<details>
<summary>🛠️ <b>Keep players on the same rules</b></summary>

Nothing to do: ServerSync sends the server's settings to every player at login and again whenever one changes. A player's own file is never overwritten, and it comes back when they leave the server. With {{key LockConfiguration}} on (the default), only admins on `adminlist.txt` can change the settings from in game, for instance in a configuration manager, and their change goes to the server and out to everyone. `wrath status` says where your game's settings are coming from.

</details>

---

{{rune ᚷ | MULTIPLAYER | ONE WORLD, ONE MEMORY | 1f4e79}}

| 🌍 Works with vanilla players | 🏰 Needs it on the server | 🤝 Needs it on both ends |
|---|---|---|
| no: install it on the server and every player | the simulation and every zone's memory · storms and outbreaks · relic stones · the world's condition and announcements · the server commands | the miasma, ash, frost breath and runes · sickness and chill · tired soil · the land's consequences · grudge-refused picking · spawn wars · the nemesis · relic auras |

**Versions must match.** The server runs the simulation, and each player's game shows what it pushes and acts where that player stands. A player without the mod, or on any other version, is refused when joining, with a message naming both versions, so update the server and every player together.

---

{{rune ᛗ | COMPATIBILITY | PLAYS WELL WITH OTHERS | 2e5e3a}}

| Mod | How they get on |
|---|---|
| **FireFront** | A listed dependency, installed with it by mod managers. It unlocks fire scars, arson by name and storm lightning. Removing it is safe: those systems simply sleep. |
| **Seasonality · Seasons** (shudnal) | Found and used by themselves: their season drives the wrath, and it runs no clock of its own. |
| **Weather mods** | A storm gives itself a sky through the game's own event override, which works alongside Seasonality. If another weather mod fights it, turn {{key StormsForceWeather}} off and the storm leaves the sky alone. |
| **AwayFromHome** | Deliberately compatible: drift never ticks on zone load state, unattended bases never burn, and sweeps are staggered off its rescan. |

The mod adds **no prefabs, no assets, no bundles**: every visual is generated in code, and the thunder and sky flash are the game's own, on purpose.

---

{{rune ᛚ | SETTINGS | BEPINEX CONFIG | b8860b}}

Two files in `BepInEx/config/`. `com.raveniron.ragnarokswrath.cfg` holds every system's on/off switch and the settings most servers change; `com.raveniron.ragnarokswrath.advanced.cfg` holds the tuning (rates, thresholds, intervals and lists) under the same section names. {{gen settings}} settings in all. Every setting has a plain description in the file. Edit the files with the game or server closed, or change a setting while it runs with a configuration manager or `wrath storm set`. **The server's settings are everyone's:** they reach every player through ServerSync, except the visual effects and {{key VerboseLogging}}, which each machine keeps for itself.

<details>
<summary>🔒 <b>On the server</b> — the server's own file decides</summary>

| Section | Setting | What it does |
|---|---|---|
| 01 - General | {{key LockConfiguration}} | only admins may change the settings from in game |
| 02 - Season | {{key EnableSeason}} · {{key SeasonLengthDays}} · {{key AnnounceSeasonChange}} | the season clock, its length in game days, and the message when it turns |
| 03 - Weather | {{key EnableWeather}} · {{key StormMinIntervalSeconds}} · {{key StormMaxIntervalSeconds}} · {{key StormDurationSeconds}} | Devastating Storms, the shortest and longest gap between them, and how long one lasts |
| 03 - Weather | {{key StormDryChance}} | the chance a storm rolls dry instead of wet |
| 04 - Biome state | {{key EnableBiomeState}} | each zone's slow drift and healing |
| 05 - Fire | {{key EnableFire}} · {{key StormLightningEnabled}} · {{key LightningMeanMinutes}} | scorch from FireFront's fires, storm lightning, and how often a bolt falls |
| 06 - Plague | {{key EnablePlague}} · {{key PlagueGenesisEnabled}} · {{key PlagueGenesisMeanHours}} | the plague, outbreaks that start on their own, and how often |
| 07 - Ecology | {{key EnableEcology}} | land corruption |
| 10 - Consequence | {{key AnnounceConsequences}} | the one-line message when you enter sick ground |
| 11 - Rivalry | {{key AnnounceContests}} | announce a contested zone changing hands |
| 13 - Titles | {{key EnableTitle}} · {{key AnnounceTitles}} | earned titles, and the message when one is earned |
| 14 - World state | {{key EnableWorldState}} | the world's overall condition |
| 15 - Visuals | {{key EnableZoneSync}} | send zone state to players, which the fog, frost breath and ash need |

</details>

<details>
<summary>🖥️ <b>On each player's own game</b> — the gameplay ones come from the server</summary>

**Read on each player's game, and sent there from the server:**

| Section | Settings |
|---|---|
| **03 - Weather** | {{key StormsForceWeather}} · {{key StormForcedEnvironment}} · {{key StormDryEnvironment}} (a storm's own sky, wet and dry; changes at once, even mid-storm) |
| **05 - Fire** | {{key LightningHurtsPlayers}} · {{key LightningDamage}} · {{key LightningHurtRadiusMeters}} (who a bolt hurts, and how badly) |
| **08 - Farming** | {{key EnableFarming}} |
| **09 - Health** | {{key EnableHealth}} · {{key FrostChillEnabled}} |
| **10 - Consequence** | {{key EnableConsequence}} · {{key ConsequenceBarren}} · {{key BarrenIgnoredPickables}} (what barren ground still lets you pick) · {{key ConsequenceEmpower}} · {{key ConsequenceSicken}} · {{key ConsequenceWither}} |
| **11 - Rivalry** | {{key EnableRivalry}} · {{key EnableNemesis}} · {{key NemesisMaxLevel}} |
| **12 - Relic** | {{key EnableRelic}} |

**Yours alone:**

| Section | Settings |
|---|---|
| **15 - Visuals** | {{key PlagueFogEnabled}} · {{key FrostBreathEnabled}} · {{key ScorchAshEnabled}} · {{key RelicRunesEnabled}} · {{key LightningBoltsEnabled}} |
| **01 - General** | {{key VerboseLogging}} (a log line for every pass of every system, on whichever machine turns it on) |

</details>

---

{{rune ᛟ | CREDITS | THANK YOU | 1b1b1b | c9a227 | 1b1b1b}}

**Needs:** [BepInExPack Valheim](https://valheim.thunderstore.io/package/denikson/BepInExPack_Valheim/) · **FireFront** by Raven Iron · **Carries:** ServerSync by blaxxun

*A world-simulation mod by Raven Iron.* Every Raven Iron mod is free, and stays free: all of it, always. Nothing is held back for patrons, and nothing ever will be. If you would like to help cover server hosting and test hardware: [ravenirongames.com](https://ravenirongames.com/) · [Patreon](https://www.patreon.com/cw/RavenIronGames) · [Discord](https://discord.gg/AGKDEurAVa), a channel per mod, and where the testing happens.

<details>
<summary>ᛟ <b>The runes on this page</b> — every banner is sealed with one</summary>

{{runes}}

</details>
