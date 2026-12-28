# Module categories

`<ModuleCategory>` gives a ship module its own heading in the shipyard's module list, the way a weapon's
`WeaponType` gives a weapon its heading in the Weapons tab.

## What it does

- A module with `<ModuleCategory>` is listed under that text in its tab of the module list. The text is shown as
  written; it is not a text id.
- It works in every tab but Weapons: Power, Defense and Special. Weapons keep their `WeaponType` headings.
- The tab a module is in still follows its `ModuleType`, and so does every rule that reads the type (damage, power,
  ship roles and the rest). The category only changes the heading.

## Fallback

- A module without `<ModuleCategory>` keeps its type's heading, as before: PowerPlant, Engine, Shield, Armor, Special
  and so on. The base game and mods that do not use the field look the same.
- The Power tab still opens on PowerPlant and the Defense tab on Shield when those headings are shown, and on their
  first heading otherwise.

## Same name as the normal heading

A category written exactly as the module's normal heading joins that heading instead of making a second one with the
same name. `<ModuleCategory>Shield</ModuleCategory>` on a shield lists it under the usual Shield heading.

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
