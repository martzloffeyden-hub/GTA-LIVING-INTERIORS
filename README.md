<p align="center"><img src="docs/media/banner.png" alt="Living Interiors - Bars, offices and clinics fill with staff and customers by hour; building doors open" width="100%"></p>

<p align="center">
  <a href="https://github.com/martzloffeyden-hub/GTA-LIVING-INTERIORS/releases/latest"><img alt="download" src="https://img.shields.io/badge/download-v1.0.0-FFC24D?style=for-the-badge&labelColor=0B1220"></a>
  <a href="#status"><img alt="status" src="https://img.shields.io/badge/status-loaded%20in%20game-FFC24D?style=for-the-badge&labelColor=0B1220"></a>
  <img alt="tests" src="https://img.shields.io/badge/tests-3136%20checks-7CFFB2?style=for-the-badge&labelColor=0B1220">
  <img alt="warnings" src="https://img.shields.io/badge/warnings-0-7CFFB2?style=for-the-badge&labelColor=0B1220">
  <img alt="GTA V" src="https://img.shields.io/badge/GTA%20V-Legacy-E8F1FF?style=for-the-badge&labelColor=0B1220">
  <a href="#compatibility"><img alt="Enhanced" src="https://img.shields.io/badge/Enhanced-not%20yet-5A6478?style=for-the-badge&labelColor=0B1220"></a>
  <a href="LICENSE"><img alt="license" src="https://img.shields.io/badge/license-MIT-E8F1FF?style=for-the-badge&labelColor=0B1220"></a>
</p>

<p align="center">
  <a href="https://github.com/martzloffeyden-hub/GTA-LIVING-INTERIORS/releases/latest"><b>Download</b></a> &nbsp;·&nbsp; <a href="#install">Install</a> &nbsp;·&nbsp; <a href="#controls">Controls</a> &nbsp;·&nbsp; <a href="#configuration">Configuration</a> &nbsp;·&nbsp; <a href="docs/ARCHITECTURE.md">Architecture</a> &nbsp;·&nbsp; <a href="https://github.com/martzloffeyden-hub/LOS-SANTOS-ATELIER">City life mods in Los Santos Atelier</a>
</p>

---

**Living Interiors** · Every interior you walk into is surveyed and filled with staff and customers who follow the hour and the day of the week, then pay and leave. Pull a weapon and people panic, someone calls 911, and an entry team has to reach the door and clear the rooms. Residential and office facades also become doors you open with E.

## Highlights

- Identifies the venue (bar, club, restaurant, casino, hospital, office, shop...) from map blip, furniture models and game scenarios
- Hourly occupancy curves per venue, busier on Friday and Saturday nights, bars closed 2 a.m. to 11 a.m.
- Staff at their post by real ratios: 1 bartender per ~25 drinkers, 1 waiter per ~12 diners, 1 nurse per 4 patients
- Armed threat or gunfire triggers panic, delayed 911 calls, then an entry team that clears rooms with weapons up
- A dense crowd hides you from officers; sprinting or a drawn weapon gives you away; witnesses point out where you went
- Facades of homes, hotels and offices open with E into real game interiors, with service exits and no loading screen

## Status

> [!NOTE]
> **Loaded in game, lightly played.** LivingInteriors.log in the game scripts folder has 14 lines (HH:mm:ss only, no dates) covering 3 starts. Three entries were a protagonist's home (left untouched by design) and one survey of an office interior (venue=Office, 55 spots, 8 seats) where no NPCs were spawned (npcs=0 team=0 spawned=0). No errors in the log. The build report states gameplay was not tested. Bug reports from longer sessions are very welcome.

## Install

**1. Script-mod basics** (GTA V Legacy, story mode):

|  | Version |  |
|---|---|---|
| ScriptHookV | matching your game build | [link](http://www.dev-c.com/gtav/scripthookv/) |
| ScriptHookVDotNet 3 | 3.7.0 nightly (built against nightly.188) | [link](https://github.com/scripthookvdotnet/scripthookvdotnet-nightly/releases) |
| Enable All Interiors (third-party) *(optional)* | any | [link](https://www.gta5-mods.com/scripts/enable-all-interiors-wip) |
| Tactical Pursuit *(optional)* | any |  |

**2. [Download Living Interiors](https://github.com/martzloffeyden-hub/GTA-LIVING-INTERIORS/releases/latest)** (`GTA-LIVING-INTERIORS-v1.0.0.zip`), right-click the zip → *Properties* → *Unblock*, then copy its `scripts` folder into your GTA V folder. It adds:

```
scripts/LivingInteriors.dll
scripts/LivingInteriors.ini
```

**3. Play.** Load story mode and press E (INPUT_CONTEXT) to enter a building facade, leave through the front door, or use the service exit when prompted.

Uninstall: delete those files (or run `scripts\uninstall.ps1 -GameDir "<GTA V>"` from a clone, which moves them aside). Your existing `.ini` is never overwritten by `scripts\install.ps1`.

> [!WARNING]
> Single-player only. Never load script mods in GTA Online.

## Controls

| Keys | Action |
|---|---|
| E (INPUT_CONTEXT) | Enter a building facade, leave through the front door, or use the service exit when prompted |

## How it works

A tick loop (frame, 100 ms and 500 ms timers) tracks the player's interior id. A new interior starts a multi-tick survey that samples navmesh spots inside that interior, classifies loose furniture by model hash through a generated catalog, reads scenario types and the nearest map blip, and tests sight lines from the door and the hall to find hiding places and back-of-house areas. The pure rules in InteriorRules (occupancy curves, staff ratios, Little's-law arrival chance, log-normal stays, panic odds, 911 delays, entry-team timing, door planning) pick who to spawn; a per-person state machine drives scenarios, walking loops and payment. Police are spawned only after a delay computed from the distance to the door, then clear the surveyed spots. Facades are detected with raycasts, mapped by a hash of the 30 m cell to template interiors that are pinned in memory while you approach.

The full design (main loop, engine facts it relies on, decisions and their reasons) is in **[docs/ARCHITECTURE.md](docs/ARCHITECTURE.md)**.

## Works with the rest of the Atelier

Mods in [Los Santos Atelier](https://github.com/martzloffeyden-hub/LOS-SANTOS-ATELIER) never reference each other: they share values through `AppDomain.CurrentDomain.SetData/GetData`. Each one runs fine alone; together they react to each other.

|  | Key | Type / source | Meaning |
|---|---|---|---|
| publishes | `LivingInteriors.Inside` | bool | True while the player is inside a surveyed interior; Dense Traffic LS pauses on it |
| publishes | `LivingInteriors.Crowd` | double[] | { crowd cover 0..0.8, game time ms }; 0 when alone, sprinting or armed |
| publishes | `LivingInteriors.Tip` | double[] | { x, y, z, game time ms } witness tip about where the player went |
| reads | `TacticalPursuit.Phase` | from Tactical Pursuit | int: -1 absent, 0 idle, 1 contact, 2 lost, 3 search |
| reads | `TacticalPursuit.Lkp` | from Tactical Pursuit | float[3] last known position of the player |

**Player safety.** Nothing here injures the player directly: crowds only react, 911 calls only raise the wanted level (1 star for threats, 2 for gunfire). The indoor police are the exception: once you have a wanted level and they engage, they fight like ordinary police (TASK_COMBAT_PED). There is no dedicated player shield in this mod.

## Configuration

Everything lives in `scripts/LivingInteriors.ini` (created by the zip, commented in English, never overwritten by the installer).

| Key | Default | Meaning |
|---|---|---|
| `[General]` `Enabled` | `true` | Master switch for the whole mod |
| `[General]` `Notifications` | `true` | Show place name, venue type and crowd level when you enter an interior |
| `[Life]` `MaxPeds` | `16` | Cap on peds added in an interior, including the police team (clamped 4-40; 16 advised on integrated graphics) |
| `[Life]` `Density` | `1.0` | Crowd multiplier: 0.5 half as many people, 1.5 more (clamped 0.2-2) |
| `[Life]` `Conversations` | `true` | People who chat really talk to each other with game voices |
| `[Life]` `WitnessesCall911` | `true` | An employee or customer calls 911 after an armed threat or gunfire |
| `[Police]` `IndoorSearch` | `true` | Entry team and room-by-room search |
| `[Police]` `WitnessesPoint` | `true` | Witnesses tell officers where you went |
| `[Police]` `CrowdCover` | `true` | A dense crowd around you reduces what officers see (published as LivingInteriors.Crowd) |
| `[Police]` `MaxOfficersInside` | `6` | Maximum officers sent inside (clamped 0-10) |
| `[Doors]` `BuildingDoors` | `true` | Residential, hotel and office facades open with E |
| `[Doors]` `BackExits` | `true` | Service exit to the street behind when the building has one |
| `[Doors]` `IntrusionCallsPolice` | `false` | A resident surprised at home calls the police even if you are unarmed (false: he shouts and backs away without a call; an armed threat always calls) |
| `[Doors]` `FadeMs` | `250` | Door fade duration in milliseconds, 0 for a hard cut (clamped 0-1000) |

INI key names are kept from the original release so existing configurations keep working.

## Compatibility

|  |  |
|---|---|
| GTA V Legacy | supported (built and checked against game build 1.0.3889) |
| ScriptHookVDotNet | 3.7.0 nightly (built against nightly.188) |
| GTA V Enhanced | not yet: Ped.Create, Ped.CreateRandom (compile probe against ScriptHookVDotNet Enhanced 3.9.0) |

Every PC owner of GTA V Enhanced also owns GTA V Legacy (Steam, Epic and Rockstar Launcher list both), which is where the script-mod ecosystem lives.

## Build from source

```powershell
.\scripts\build.ps1 -GameDir "C:\Path\To\Grand Theft Auto V"
.\scripts\install.ps1 -GameDir "C:\Path\To\Grand Theft Auto V"
```

The build uses the .NET Framework 4 compiler that ships with Windows, treats every warning as an error, runs the test benches, checks the script entry points by reflection and writes `build\BUILD_REPORT.txt` with SHA-256 hashes. The game folder is only read, for compile-time references. Add `-ShvdnEnhancedDir <folder>` to probe the API against ScriptHookVDotNet Enhanced.

**Test bench:** 3136 automated checks in `tests/InteriorTests.cs` - Console bench for the pure rules and the furniture catalog: venue classification, hourly occupancy and closing times, staff ratios and the ped cap, stay durations, Little's-law arrivals, panic and 911 odds, entry-team timing, concealment and crowd cover, search order, deterministic door planning and addresses, facade filtering. No game calls are exercised.

## Limitations

- Gameplay evidence is thin: the log shows the mod loaded and surveyed one office, with no crowd observed
- Venue detection is heuristic; rooms it cannot classify, or with fewer than 3 walkable spots, stay empty
- The furniture catalog comes from one name list and regex rules, so custom or renamed props are missed
- Facade doors lead to a small set of shared template interiors, not to unique buildings
- Building doors need the online-map interiors (for example via Enable All Interiors); otherwise no door is offered
- Indoor police fight the player once they engage; there is no player shield
- SHVDN Enhanced compile probe fails on Ped.Create and Ped.CreateRandom; Enhanced runtime is untested

## Roadmap

- Observe and tune a full crowd session in bars, clubs and the casino with a real log
- Port ped creation to the API shared by SHVDN Legacy and Enhanced
- Add more template interiors behind facades
- Add a player shield to the indoor police team

## Credits

Concept, game design, rules and in-game testing by **[martzloffeyden-hub](https://github.com/martzloffeyden-hub)**. Code, test benches and documentation written with **[Claude](https://www.anthropic.com/claude)** (Anthropic) in Claude Code, as an AI pair-programmer. Decisions that shaped this mod:

- The project owner set the 16-ped default and the FPS caps (MaxPeds, MaxOfficersInside) for a laptop with integrated graphics, as the INI comment states
- The project owner's rule that story interiors are left as the game scripts them: protagonist homes are never touched and nothing runs during missions
- The project owner wanted the mod to build on Enable All Interiors rather than load interiors itself

Interior entry coordinates were cross-checked with the open-source bob74_ipl project (Bob74).

Part of **[Los Santos Atelier](https://github.com/martzloffeyden-hub/LOS-SANTOS-ATELIER)**, an ecosystem of GTA V mods built by one player and Claude.

## Legal

Living Interiors is an independent, non-commercial fan project. It is not affiliated with or endorsed by Rockstar Games or Take-Two Interactive. *Grand Theft Auto* and *GTA V* are trademarks of Take-Two Interactive. This repository contains no game files; the mod uses the game you own at runtime. Code is released under the [MIT License](LICENSE).
