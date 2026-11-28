# Living Interiors - architecture

Single-player GTA V (Legacy) script, built as one .NET Framework 4 assembly on ScriptHookVDotNet 3
(`LivingInteriors.dll`, entry type `LivingInteriors.InteriorsScript`). No Script Hook V native code, no
LemonUI, no third-party library other than SHVDN itself.

## Problem

In the base game almost every interior is an empty shell. Bars, offices and restaurants have no staff and no
customers, apartment buildings are solid walls, and the police do not follow you indoors in any believable way.
Living Interiors adds three things on top of the interiors the game (or a companion mod) has already loaded:

1. **Life**: when the player walks into a room, the mod identifies what kind of venue it is, then fills it with
   staff and customers that follow the hour and the day of the week.
2. **Police and witnesses**: an entry team that must physically reach the door and clear the rooms one by one;
   witnesses who point out where the player went; crowds that hide the player.
3. **Doors**: facades of residential, hotel and office buildings become enterable (E key) into real game interiors.

It does not load interiors itself except for the handful of templates it needs behind facades (see
"Enable All Interiors" below).

## Files

| File | Role |
|---|---|
| `src/InteriorsScript.cs` | `Script` subclass: config, tick loop, interior tracking, bus publishing, helpers |
| `src/Survey.cs` | Multi-tick walk-through of the current room (`Survey`, `Spot`); venue identification |
| `src/Director.cs` | Staff and customer spawning, per-person state machine, threats, panic, 911 calls |
| `src/IndoorPolice.cs` | Entry team, room clearing, witnesses, perimeter outside the door |
| `src/BuildingDoors.cs` | Facade detection, template interiors, enter/exit, back exits, warm-up |
| `src/InteriorRules.cs` | Pure rules with no GTA types: curves, ratios, probabilities, door planning, addresses |
| `src/PropCatalog.cs` | Generated: model hashes of furniture by category (`tools/GEN_PROPS.ps1`) |
| `tests/InteriorTests.cs` | Console bench for `InteriorRules` and `PropCatalog` (no game needed) |

`InteriorsScript` is a `partial` class spread over `Survey.cs`, `Director.cs`, `IndoorPolice.cs` and
`BuildingDoors.cs`; the shared state lives in fields of that one class.

## Main loop

`OnTick` runs every frame but does heavy work on two timers:

- every frame: `DoorFrame` (help text and the E key);
- every 100 ms: `TrackInterior`, `SurveyStep`, `DoorScan`;
- every 500 ms: `Direct` (people) and `Police` (only when the survey is `Ready`), `PoliceOutside`, `Publish`.

During a mission, cutscene or player switch the script calls `ReleaseEverything` and stops: missions script their
own interiors and the mod must not add pedestrians to them. `Aborted` also releases everything (peds are marked
as no longer needed, perimeter officers and warm-up streaming are cancelled, the screen fade is reset).

### Interior tracking

`TrackInterior` reads `GET_INTERIOR_FROM_ENTITY` for the player. A new interior id starts a `Survey`. A short step
out of the door (under 6 s) keeps the room and its people; a longer absence calls `EndInterior`, which releases
everything. The three protagonists' homes are never touched (`InteriorRules.Homes`, 35 m radius), so story
interiors stay as the game scripts them.

### Survey

The room is analysed over several ticks so the frame rate never dips (stages 0-5 in `SurveyStep`):

1. candidate points on rings around the player and around the interior origin;
2. each candidate is snapped to the navmesh (`GET_SAFE_COORD_FOR_PED`) and kept only if
   `GET_INTERIOR_AT_COORDS` says it is in this very interior (max 48 spots, 1.6 m apart);
3. loose furniture within 35 m is classified by model hash through `PropCatalog`; chairs become extra seat spots,
   kitchen and bar props mark the nearest spot; the game's own scenario types (`PROP_HUMAN_SEAT_BAR`,
   `PROP_HUMAN_SEAT_COMPUTER`, strip-club watch scenarios) and the nearest map blip sprite are recorded;
4. each spot is tested for a scenario point (`DOES_SCENARIO_EXIST_IN_AREA`);
5. sight lines from the door and from the "hall" (the spot with most neighbours) give each spot a `Conceal`
   value; spots invisible from both and far from the door are marked `Back` (kitchen, storeroom);
6. `Finish` picks the venue: exact identity first (a known place by coordinates, or the building entered through
   a door), then `InteriorRules.Classify` (blip sprite first, then furniture counts), then computes capacity.

## Key design decisions

- **Pure rules separated from game calls.** Everything numeric (occupancy by hour, staff ratios, arrival rate,
  panic odds, entry delays, address generation, facade validation) is in `InteriorRules`, which compiles without
  GTA references and is what the test bench exercises. The rest is glue.
- **Realistic ratios instead of random fill.** Occupancy is a 24-value curve per venue type, boosted on Friday and
  Saturday nights. Staff follow stated ratios (1 bartender per ~25 drinkers, 1 waiter per ~12 diners, 1 cook per
  ~15 covers, 1 nurse per 4 emergency patients, 1 doctor per 10). Bars are closed from 2 a.m. to 11 a.m.
- **Little's law for the door.** `ArrivalChance` derives the chance that a group walks in during a 500 ms tick
  from `L = lambda * W` (target occupancy, mean stay, mean group size), with a 2.5x boost below 70 % of target.
  Stays are log-normal, clamped to 0.25x-3x the mean, so the room neither empties nor fills in lockstep.
- **Staff first.** A place with customers and nobody behind the bar is not believable, so `Populate` spawns one
  missing staff role per pass before any customer. The first fill happens out of the player's sight (`warp`);
  after that, arrivals use the door.
- **FPS budget.** `MaxPeds` (default 16, clamped 4-40) caps added peds including the police team; `TargetCustomers`
  subtracts staff first. The owner plays on integrated graphics, so the default is deliberately low.
- **Game-native behaviour.** Seating, drinking, dancing, phones and cooking use the game's scenarios and
  animations; waiters, nurses and cleaners run short walking loops between the kitchen, tables and rooms.
  Cigarettes are never used indoors (tested).
- **Hiding is a measured quantity.** `Concealment` combines visibility from the door and the hall, distance and
  back-of-house. `CrowdCover` (published for other mods) counts non-police humans within 4 m; sprinting or a
  drawn weapon gives zero cover, walking reduces it.
- **Police are slow on purpose.** `EntryDelayMs` is travel time at 3.5 m/s plus 4-10 s to stack (35-60 s for
  SWAT at 4+ stars). Team size is 2/3/4/6 officers for 1/2/3/4+ stars, capped by `MaxOfficersInside`. Officers
  clear spots from the door inward, or from a witness tip if there is one, walking with weapons up
  (`TASK_GO_TO_COORD_WHILE_AIMING_AT_COORD`). When all spots are cleared they report and leave.
- **Cooperation with Tactical Pursuit without a hard reference.** The phase (`TacticalPursuit.Phase`) and last
  known position (`TacticalPursuit.Lkp`) are read from the AppDomain; if absent, the mod falls back to vanilla
  wanted-level logic (phase -1).

## Building doors

`DoorScan` casts a ray ahead of the player every 200 ms. A wall counts as a facade when it is vertical, within
1.4 m, still a wall at head height and at least 5 m tall (`IsFacade`). If there is already a real interior behind
the wall, the game's own door is used and no fake door is offered. Otherwise `PlanDoor` picks a template interior
from the neighbourhood class of the zone (`ClassOfZone`: beach, upscale, business, tourist, midtown, working
class) and the building height: tall towers downtown are about 75 % offices, beach towers are sea-view
apartments, industrial and port zones get no door. The choice is a hash of the 30 m grid cell, so the same
building always gets the same address, floor and interior.

Template interiors are online-map interiors at fixed coordinates (studio, apartments, four office floors, a
penthouse suite). `TemplateId` resolves each to an interior id, requesting its IPL for the two templates that
need one. While you stand at a facade, the interior is pinned in memory (`PIN_INTERIOR_IN_MEMORY`); at the exit
the street is streamed with `NEW_LOAD_SCENE_START_SPHERE`, so both transitions take a fade instead of a loading
screen. `FadeMs` controls the fade.

Inside, the service exit is the furthest hidden spot found by the survey; outside, `FindBack` casts rays through
the building to find the street behind. Officers who saw you enter wait at the door (and at the back from 3
stars). Bodyguards in the player's group are warped along. A `DoorCtx` is dropped if the player leaves the
building another way (death, arrest, teleport).

### Enable All Interiors

Living Interiors does not duplicate the third-party Enable All Interiors mod. Without it:

- the survey, crowds and police work in any interior that is loaded in your game (story-mode interiors and any
  interior opened by other means);
- the building doors depend on the online-map template interiors being loaded; `Available` falls back to
  alternative templates and, when none exists, logs `DOORS no template interior available` and offers no door.

With it, the Nightclub, Diamond Casino, arcade, recording studio and office interiors become reachable and the
doors have something to open into. It is therefore a recommended companion rather than a hard requirement.

## Game-engine facts it relies on

- `GET_INTERIOR_FROM_ENTITY`, `GET_INTERIOR_AT_COORDS`, `GET_INTERIOR_LOCATION_AND_NAMEHASH` identify rooms;
  the Legacy build exposes them to scripts.
- The navmesh answers `GET_SAFE_COORD_FOR_PED` inside loaded interiors, so spots can be sampled without a map
  of the room.
- Scenario points and scenario types exist as data in interiors (`DOES_SCENARIO_EXIST_IN_AREA`,
  `DOES_SCENARIO_OF_TYPE_EXIST_IN_AREA`), which is a cheap way to find seats and desks.
- Map blip sprites at an entrance identify shops, hospitals, strip clubs and bars (sprite ids in `Classify`).
- One game minute lasts 2 real seconds by default; `MsPerGameMinute` reads the real value.
- `Game.IsMissionActive`, `IS_CUTSCENE_ACTIVE` and `IS_PLAYER_SWITCH_IN_PROGRESS` mark when scripts must back off.

## Interop (AppDomain keys)

Published every 500 ms by `Publish` / `PublishTip`:

- `LivingInteriors.Inside` (`bool`): the survey is ready and the player is inside. Dense Traffic LS pauses on it.
- `LivingInteriors.Crowd` (`double[2]`): `{ coverage 0..0.8, game time ms }`.
- `LivingInteriors.Tip` (`double[4]`): `{ x, y, z, game time ms }`, a witness tip about where the player went.

Read: `TacticalPursuit.Phase` (`int`: -1 absent, 0 idle, 1 contact, 2 lost, 3 search) and `TacticalPursuit.Lkp`
(`float[3]`, last known position).

## Test bench

`tests/InteriorTests.cs` compiles `InteriorRules.cs` and `PropCatalog.cs` into a console program (3136
passing checks, 109 check sites; the surplus comes from loops over every hour and venue). It proves:
venue classification from blips and furniture; occupancy curves per hour and day (bars closed at 3 a.m., packed
club at 1 a.m. on Saturday, empty offices on Sunday); staff ratios and the FPS cap; mean stays (a 4000-sample
draw is checked against the 75 min bar mean and the 0.25x-3x bounds); Little's-law arrivals; panic odds (about
62 % flee under gunfire); call delays and stars; entry team size and delays; concealment and crowd cover; search
order; door planning determinism (same cell, same seed), the 75 % office share downtown and the facade filter;
and the generated catalog (`prop_bar_stool_01` is a seat, `prop_fridge_01` is kitchen). It does not exercise any
GTA call: ped behaviour, navmesh sampling, door transitions and police AI are verified only by playing.

## Limitations

- Gameplay evidence is thin (see `facts.json` status): the log shows the mod loaded and surveyed an office
  but no crowd was observed.
- `PropCatalog` is built from one name list (Map Editor `ObjectList.ini`) with regex rules; custom or renamed
  furniture is missed, and some props may be miscategorised.
- Venue detection is heuristic; an unrecognised room (`Venue.Unknown`) or one with fewer than 3 spots is left empty.
- Facade doors lead to a small set of shared template interiors, not to unique buildings.
- Indoor police do fight the player once the wanted level makes them engage (`TASK_COMBAT_PED`); there is no
  dedicated player shield in this mod.
- The mod never touches a mission interior and does not run during missions, cutscenes or player switches.
- SHVDN Enhanced: the build probe fails on `Ped.Create` / `Ped.CreateRandom`, and runtime there is untested.
