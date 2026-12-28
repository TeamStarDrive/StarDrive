# Module categories

`<ModuleCategory>` gives a ship module its own heading in the shipyard's module list, the way a weapon's
`WeaponType` gives a weapon its heading in the Weapons tab.

## What it does

- A module with `<ModuleCategory>` is listed under that text in its tab of the module list. The text is shown as
  written; it is not a text id, so it is the same in every language.
- It works in every tab but Weapons: Power, Defense and Special. Weapons keep their `WeaponType` headings.
- The tab a module is in still follows its `ModuleType`, and so does every rule that reads the type (damage, power,
  ship roles and the rest). The category only changes the heading.

## Fallback

- A module without `<ModuleCategory>` keeps its usual heading, so the base game and mods that do not use the field
  look the same:
  - Power: PowerPlant (with the power conduits), Engine, and the Power Cell heading for fuel cells, in the game's
    language.
  - Defense: Shield, Countermeasure, Armor, and Regen Armor, Power Armor and Bulkhead for those armor kinds, in the
    game's language.
  - Special: its type, such as Command, Storage, Hangar, Troop or Special.
- When it is opened for the first time, the Power tab opens PowerPlant and the Defense tab Shield when those headings
  are shown, and their first heading otherwise. The Special tab opens Command and Storage when they are shown.

## Same name as a heading

A category with the same text as another heading in its tab, upper or lower case aside, joins that heading instead of
making a second one with the same name: `<ModuleCategory>Shield</ModuleCategory>` on an armor plate lists it under the
usual Shield heading. The usual heading keeps its own spelling. A heading that is shown in the game's
language, such as Power Cell, is matched in that language.

## Example

```xml
<ShipModule>
  <UID>Stn_HabitatQuarters_Small</UID>
  <ModuleType>Special</ModuleType>
  <ModuleCategory>Housing</ModuleCategory>
  ...
</ShipModule>
```

This module sits in the Special tab, under a Housing heading of its own.
