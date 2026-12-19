# Orbital Habitats: stations that grow the planet they orbit

Branch `feature/orbital-habitats`, cut from `main` at release 1.60.00105 (no `jupiter-1.60/fixes_NN` branch was
open; the pull request moves to the next one when it opens). Status (2026-12-19): steps 1-10 are done and tested,
not yet merged. The feature is a new-game rule that is off by default, so vanilla BB+ and mods that don't use it play
as before.

## The rules

### What a habitat is

- **Habitat modules.** Four module fields, named and measured like the building ones:
  - `MaxPopIncrease`: max population, in millions (1000 = +1 billion);
  - `PlusFlatFoodAmount`: food per turn;
  - `Income`: credits per turn, taxed like a building's Income;
  - `PlusFlatResearchAmount`: research per turn. It is not `ResearchPerTurn`, so a habitat is never a research
    station.

  They live in `ShipModuleFlyweight` (read-only, set from the module XML) and are read through `ShipModule`
  properties, like the other module stats.
- **A habitat** is a station or platform design with at least one habitat module (`ShipDesign.IsHabitat`).
  - Each bonus is the biggest module's on the design, like `MaxPopIncrease` from the first step. Two modules don't
    add up.
  - A shipyard never counts as a habitat. The log warns once if a shipyard design carries a habitat module.

### What it gives

- Only the planet owner's own, active habitats count. Another empire's habitat in orbit gives nothing.
- Max population goes into `Planet.PopulationBonus` with the buildings'. Food and research go into the colony's flat
  bonus, and credits into its building income, all like a building's flat values. Research gets the race's research
  bonus; credits are taxed.
- **When it is counted:** inside the existing shipyard recount (`Planet.UpdateShipyards` calls `UpdateHabitats`).
  That happens when an orbital is tethered or arrives, is destroyed, scrapped or untethered, changes owner, when the
  planet changes owner, and on game load. The every-turn colony update only reads the stored totals.

### Where it can be built, and who owns it

- **Only at the builder's own planets:** never at an unowned or foreign planet, never in deep space.
- **Never captured on its own:** it can't be boarded (players, AI, pirates) and rebels can't take it. It changes
  hands only with its planet (invasion, or a planet traded in diplomacy).
- **Gone with its colony:** a planet left to no one (the colony wiped out) destroys its habitats.

### Limits

- **`MaxHabitatsPerPlanet`** (Globals, default 2, 0 = no limit): habitats the planet owner has there, built plus
  queued. Other orbitals don't count towards it, and habitats don't use up the other orbital limits. A blocked build
  says "Max N habitats per planet".
- **Per-planet caps** (Globals, default 0 = no cap): the most all of a planet's habitats together may add.
  - `MaxHabitatPopPerPlanet` (millions)
  - `MaxHabitatFoodPerPlanet`
  - `MaxHabitatCreditsPerPlanet` (before tax)
  - `MaxHabitatResearchPerPlanet`

### AI and governor

- **The governor leaves habitats alone.** It never scraps, refits or replaces one as a defence platform or station,
  and never picks a habitat design as a defence orbital or combat ship (skipped like shipyards).
- **Governed colonies build them** (AI colonies, and player colonies with a governor, even with "manages orbitals"
  off). A colony orders one when all of these hold:
  - its population is at 90% of its max or more;
  - no fighting on the planet or in space near it;
  - it has a space port;
  - no habitat is already queued there (one at a time);
  - it is under the habitat limit and the orbitals cap;
  - its civilian budget covers the habitat's upkeep, and the build time is worth the cost.
- **Which design:** the best total value per cost. +1 billion max population counts as 2 per turn, food and
  research at face value, credits at the empire's tax rate. At a planet, a bonus already at that planet's cap is worth
  nothing; with every cap full, no habitat is built there.
- Colonies the player runs by hand never get one automatically.

## Switches

- **New-game rule "Orbital Habitats"** in Rule Options, under the other feature rules, saved with the universe
  (`UniverseParams.OrbitalHabitats`, always written).
- **Globals flag `EnableOrbitalHabitats`** (default false): only whether the rule starts ticked in a new game. It is
  not a hard switch like `EnableSalvageOps`: a player can tick the rule in any mod.
- **Off:**
  - habitat designs are not buildable (`CanBeAddedToBuildableShips`) and can't be queued;
  - habitats give no bonuses;
  - the governor and AI never build or pick one;
  - the ship designer hides habitat modules (`ModuleSelectScrollList.IsTurnedOff`).
- **Old saves** load fine. They have no saved value, so the rule follows the Globals flag: off unless the mod turns it
  on.

## Text

- 7301 "Max {0} habitats per planet"
- 7302 / 7303: the rule's label and tooltip
- 7304 "Credits", 7305-7308: the ship designer tooltips for population, food, credits and research
- Reused: Population 385, Food 161, Research 4067

All in ENG, RUS, SPA, UKR and PTB. The non-English texts need checking by native speakers.

## Ship designer

A module's stats panel shows its habitat bonuses in green, each only when above 0, with a tooltip. Population is
shown in billions.

## Steps (commits)

1. Habitat stations: modules with `MaxPopIncrease` add max population. Limit per planet, owned planets only, no
   boarding or rebel capture, destroyed with an unowned planet, shipyards excluded.
2. The governor and AI never treat a habitat as a defence orbital.
3. Governed colonies build habitats when nearly full.
4. Modules can add food, credits and research per turn.
5. The Orbital Habitats new-game rule.
6. Globals per-planet caps for each bonus.
7. The AI picks by total value per cost.
8. Clearer comments.
9. Read-only flyweight stats, tests for when bonuses are recounted.
10. Habitat bonuses in the ship designer.

## Tests

40 new unit tests, with their own test-only content in `game/Content` like other BB+ test content
(`TEST_HabitatModule`, `TEST_HabitatFarmModule`, `TEST_Habitat`, `TEST_HabitatFarm`). Happy to move them.

- `UnitTests/Planets/HabitatStationTests.cs` (11): population bonus, limit and setting, queued count, only habitats
  count, other empires, destroyed, invasion, boarding, unowned planet, shipyards.
- `UnitTests/Planets/HabitatGovernorTests.cs` (16): never scrapped, refit, replaced or picked as defence; builds at
  90%; not below it, at the limit, while fighting, on a low budget, with no design, without a governor or with the
  rule off; still builds with "manages orbitals" off; best value per cost; capped bonuses worth nothing.
- `UnitTests/Planets/HabitatBonusTests.cs` (12): food, credits and research like a building's; not a research
  station; other empires, destroyed and scrapped give nothing; recounted on load and not every turn; caps; rule off.
- `UnitTests/Serialization/BinarySerializerTests.cs` (1): the rule is saved with the game.

## Next, if wanted (not done)

- **Content.** Vanilla ships no habitat modules or designs, so the feature does nothing there until some are added.
  The Star Trek mod has its own Habitat Module in testing.
- **Colony screen.** Show the habitats' share of food, credits, research and population in the planet's breakdowns.
- **Governor trigger.** Today a colony only orders a habitat at 90% population, even when the best one gives no
  population. It could also order food habitats when short of food, or research ones on research worlds.
- **Balance.** "+1 billion people = 2 per turn" is an estimate; playtesting should settle it.
- **Mod inheritance.** `EnableOrbitalHabitats` is inherited by mods like any vanilla value. If vanilla ever turns it
  on, mods inherit it; clearing it in the `GamePlayGlobals` constructor, as `EnableSalvageOps` is, would stop that.

## Risks and catches

- Biggest module, not the sum: two food modules on one habitat give the bigger one only.
- Credits are taxed: `Income` 4 at 25% tax gives 1 credit, as for buildings.
- A Globals cap changed mid-game takes effect at the planet's next recount, not straight away.
- Separate, already in official 1.60.00104: **Edit** on some station designs in the colony build list can crash the
  designer (index out of range in `ModuleGridFlyweight`). Not caused by this branch.
