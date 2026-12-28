# Orbital Habitats

Stations and platforms with habitat modules add population, food, credits or research to the planet they orbit.
They work whenever the content has a habitat module; the standard game has none.

## Habitat modules

Four module XML fields, named and measured like the building ones:

| Field | Gives the planet | Unit |
|---|---|---|
| `MaxPopIncrease` | max population | millions (1000 = +1 billion) |
| `PlusFlatFoodAmount` | food per turn | |
| `Income` | credits per turn | taxed like a building's Income |
| `PlusFlatResearchAmount` | research per turn | gets the race's research bonus |

`PlusFlatResearchAmount` is not `ResearchPerTurn`: that one makes a research station.

## What counts as a habitat

- A station or platform design with at least one habitat module.
- Never a shipyard, a research station or a mining station, even with a habitat module; the log warns about such a
  design.
- Every habitat module adds its bonuses to the others', as cargo or research modules do. A negative value adds nothing.

## Habitat hulls

- `Role=Habitat` in a `.hull` file makes a habitat hull. It plays as a platform everywhere (design role, build
  rules, AI, planet bonuses, saves); only its role name and headings differ.
- The shipyard lists habitat hulls, and the designs built on them, under their own "Habitat" heading.
- Wherever a design's or a ship's role is shown, a habitat's reads "Habitat", and the colony build list groups
  habitat designs under Habitat.
- A habitat hull takes a module when the module's `HabitatModule` is true (the default) and the module either fits a
  platform (`PlatformModule`) or is a habitat module. To keep habitat modules off ordinary platforms and stations,
  set `PlatformModule` and `StationModule` to false on them; to keep a platform module off habitat hulls, set its
  `HabitatModule` to false.
- While a habitat is designed, the stats list shows its Max Population (billions), Food, Credits Per Turn and
  Research p/turn, labeled as in the module tooltip, each only when above 0. The design hover card (Load Design,
  build lists) shows the same totals and leaves out a DPS of 0, and the Load Design list shows a habitat's Max
  Population next to its Strength.
- A module's `ModuleCategory` (any module, habitat or not) is its heading in its tab of the module list, in any tab
  but Weapons, e.g. `<ModuleCategory>Housing</ModuleCategory>`, as a weapon's `WeaponType` is its heading in the
  Weapons tab. The text is shown as written. The tab still follows the module's `ModuleType`, and a module without a
  category keeps its type's heading. See [module-categories.md](module-categories.md).

## What it gives

- Only the planet owner's own habitats count. Another empire's habitat in orbit gives nothing.
- Max population adds to the planet's like a building's. Food and research add to the colony's flat output and
  credits to its building income.
- Its upkeep is paid from the colony's civilian budget, like a building's, not the space defense budget.
- A cybernetic empire's governor and AI value habitat food at nothing.

## Where it can be built, and who owns it

- Only at the builder's own planets: never at an unowned or foreign planet, never in deep space. A constructor whose
  planet changes hands scuttles itself; a habitat finished at a planet left with no owner, or one that changed hands
  that very turn, is removed and its cost refunded, with a notice saying why.
- It can be boarded and taken by rebels like any station. A captured habitat stops giving its bonus to the planet, so
  the extra population leaves a little each turn (none during combat); retaking it brings the bonus back. While it
  sits in the old owner's orbit it is treated like any foreign orbital there: the governor can scrap it, and its upkeep
  is not charged to that planet's civilian budget.
- It moves with its planet when the planet is invaded or traded.
- A planet left to no one (the colony wiped out) loses its habitats.
- A refit never turns a habitat into another orbital or another orbital into a habitat. The AI never refits one.

## Globals settings

| Setting | Default | Meaning |
|---|---|---|
| `MaxHabitatsPerPlanet` | 2 | habitats a planet's owner may have there, built plus queued; 1 to 10, below 1 reads as 2 |
| `MaxHabitatPopPerPlanet` | 0 | the most all of a planet's habitats together may add; 0 = no cap. Millions |
| `MaxHabitatFoodPerPlanet` | 0 | as above, food per turn |
| `MaxHabitatCreditsPerPlanet` | 0 | as above, credits per turn before tax |
| `MaxHabitatResearchPerPlanet` | 0 | as above, research per turn |

Since modules add up, a design packed with habitat modules has no ceiling unless these caps are set: a mod that adds
habitat modules should set all four caps to suit its numbers. They stay 0 by default because vanilla has no habitat
modules.

Habitats also take orbital room: they count toward the 27-orbital limit of a planet like any station or platform.

## Governor and AI

- A governed colony (an AI colony, or a player colony with a governor, even with "manages orbitals" off, but never a
  Specialized Trade Hub) orders a habitat when all of these hold:
  - its population is at 90% of its max or more, and there is no fighting near it;
  - it has a space port and no habitat already on the way (one at a time);
  - it is under the habitat limit, and the habitat doesn't take orbital room the governor still wants for its
    platforms, stations and shipyards;
  - its civilian budget covers the upkeep, and the build time is worth the cost.
- It picks the design with the best total value per cost: +1 billion max population counts as 2 per turn, food and
  research at face value, credits at the tax rate. A bonus already at the planet's cap is worth nothing.
- The governor never scraps, refits or replaces one of the planet owner's own habitats as a defense orbital, and
  never builds one as such. A habitat another empire has taken is handled like any foreign orbital: the governor may
  scrap it, never refit it.
- Colonies the player runs by hand never get one automatically.

## Text

- 7633-7636: the ship designer tooltips. The labels reuse Max Population (1403), Food (161), Credits per turn (4369)
  and Research p/turn (4417), in the module tooltip and in a design's habitat totals.
- 7637: the notice when a habitat is refunded because its planet is no longer its empire's.
- 7638: the Habitat role name, wherever a habitat's role is shown. A module's `ModuleCategory` heading is its own
  text, not a text id.
- 4228, 4231 (civilian budget) and 4230, 4233 (orbitals budget): reworded to say habitat upkeep is in the civilian
  figure, not the orbitals one.
- Codex: the entry `expansion_orbital_habitats` (100304-100306), linked from the designer tooltips.
