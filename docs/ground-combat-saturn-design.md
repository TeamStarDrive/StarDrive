# Ground combat redesign (BlackBox Saturn)

Status: all six phases are merged into `saturn-1.70`: 1 (PR #588), 2 (PR #590), 3 (PR #591, the zoomed fight),
4 (PR #593, troop design), 5 (PR #603, one field for the whole planet, 3271) and 6 (PR #616, boarding, the troops tab,
bombing and the Codex). What phase 6's galaxy probe left to weigh waits until after Saturn's release prep, under
[After the release prep](#after-the-release-prep). Progress is tracked under [Release plan](#release-plan). Decisions
2815-3961 are settled (the numbers skip a few). For what is built now and what a mod needs, read
[Current state, for mods](#current-state-for-mods) first.

## Summary

A troop is a squad that ships carry and land as before: 12 soldiers in 3 fireteams of 4 for infantry, 3 vehicles,
or a few creatures. Every squad on a planet fights on one field, the whole planet's, and every soldier fights on his
own there, with his own HP, armor and weapon. The planet changes hands when no defending squad or combat building is
left. Combat buildings fight with real ground weapons, effects and sounds. The player can open the planet's field in
a large view and watch the soldiers move and fight, RimWorld-like. The fighting stays automatic: the player decides what to send and when, not how each troop
moves. Phase 4 adds troop design: in the Armory the player gives each fireteam its weapon, armor and gear and whether
it closes in, and colonies and the AI build squads from the empire's designs.

It ships in BlackBox Saturn, not as a Jupiter patch (2815 A). The win rule, the AI's invasion planning, the saved state,
bombing and the Codex all change, and the mods need time to add data. Combined Arms and Star Trek keep working on Jupiter
until they are ready.

## Current state, for mods

This section describes ground combat as it is built now on `saturn-1.70`, with phase 6 merged (decisions up to 3961).
The decision log below records how it got here, in order; where an older decision or a later section of this document
says otherwise, this section is right. Phases 1 to 6 are built; what phase 6's galaxy probe left to weigh waits until
after Saturn's release prep (3941, under [After the release prep](#after-the-release-prep)), and the numbers may change
in later balance passes (3276).

### What a mod needs for Saturn

- **A basic troop design for every troop type**: the troop XML's `BasicDesign` names a design in `TroopDesigns` whose
  `Troop` is that type, `<troop type> Basic` in vanilla (4105). A troop type naming none, or a design that is missing or
  made for another type, is left out at load with a warning (2917 A), so a mod's races have no troops until it adds
  them; a design in `TroopDesigns` that no troop type names is left out too. A mod that keeps vanilla's ground content
  changes a vanilla body's basic design with a file of the same name in its own `TroopDesigns`; a mod body that
  replaces a vanilla one and names a basic design of its own leaves vanilla's `<body> Basic` out, with a warning.
- **Ground weapons** in a `GroundWeapons` folder, and `GroundWeaponsUnlocked` lists in the mod's techs, including its
  own `Colonization.xml` when it replaces vanilla's.
- **Armor and gear**: `GroundGearUnlocked` lists in the mod's techs. Vanilla's pieces load with the mod unless it turns
  vanilla's ground content off (4088), but only a tech that lists a piece unlocks it, so a mod whose copies of vanilla's
  armor, shield and other gear techs leave the lists out never gets those pieces, and nothing at load says so.
- **Combat buildings**: `Attackable` true, `GroundHP` (400 when left out, 3901), `DefaultGroundWeapon` and
  `GroundWeaponSlots`. A building's old `Strength` and `CombatStrength` are not read, so one that keeps them and leaves
  out `Attackable` loads as a building troops do not fight, and nothing at load says so (3459-3463).
- **Whole numbers** in `GroundArmorPiercing`, a piece's `Armor` and `APResist`, a troop's `UnitArmor` and
  `UnitAPResist`, and a building's `GroundArmor` and `APResist` (3440, 3442): a fraction in any of them stops the mod
  from loading.
- **Troop XML**: `TeamCount` for any troop of more or fewer than 3 teams, and `UnitHP` for one that is not 40 a soldier,
  400 a ground vehicle or 240 an airborne one (3471, 3901); every vanilla body names its own.
- **HP scale**: `GroundHPScale` in Globals.yaml, 1 in vanilla and 0.1 or more, multiplies as the content loads a troop's
  `UnitHP` or its default, a building's `GroundHP`, a piece's `ShieldPowerMax`, `ShieldRechargeRate`,
  `ShieldRechargeCombatRate` and `HealPerSecond`, and `BoardingDefenseHPPerPoint`, and with them a strength point (20
  HP), the reference squad's HP (400), a building's strength point (80 HP) and a bomb's hit after the target's shield
  and armor, so bombs and strength points keep their share (3905). Weapon damage and armor are not scaled. Vanilla's
  files hold the real numbers, its ground HP doubled in phase 6 (3901-3904), and the numbers in this document are
  vanilla's. Squads and buildings in a save keep their HP, so the scale is set before a game starts.
- Vanilla's ground content (its troop bodies, its premade, AI and faction troop designs, its ground weapons and its
  armor and gear) loads in every mod, even one that turns vanilla weapons off, unless the mod's `Globals.yaml` sets
  `UseVanillaGround: false`; then only the mod's own loads, a vanilla technology, building or race the mod keeps that
  names a missing piece gets a warning at load, and a vanilla event that spawns a missing troop spawns none (4088). A
  mod replaces one with a file of the same name (2921 A).
- **Bombs**: a bomb's `BombTroopDamageMin`/`Max` and `BombHardDamageMin`/`Max` are now the HP each soldier, and each
  vehicle or building, in its burst loses, no longer points shared out over a squad (vanilla's Nuclear Bomb 8 and 60,
  3907);
  its `ExplosionRadius` is the burst's radius on the field, in field units, 5 when left out (vanilla's 5, where it was
  75 in space units: a bomb that keeps 75 bursts across most of the field); and the new `BombPlanetDamage` takes the
  planet's shield down, wrecks tiles and biospheres, raises volcanoes and adds bombing intensity as the old hard damage
  did, so a mod's old `BombHardDamage` values go there (3688-3692).
- **Air defense**: a combat building's `InterceptChance`, in percent, adds to its planet's chance of shooting down an
  enemy landing craft, at most 75% (vanilla's Military Outpost 5, Gun Emplacement 10, Planetary Shield 10, Planet
  Fortification 20 and Capital City 20, 3726, 3804); a building with no ground weapons intercepts nothing and gets a
  warning in the log at load. `InvadeInjurePoints` is no longer read: landing injuries are gone (3698-3709, 3726). The
  field draws a race's crafts from `Textures/GroundCombat/Crafts/<ShipType>_<shuttle|troop>_<0-3>.png`, four frames from
  flight to landed facing right, each with a paint mask in `Crafts/Paint/` (the hull's tint map, white where it is
  painted) and the craft's wreck in `Crafts/Wrecks/`, all 256x256 with the landed frame's lowest point three quarters
  down; a race with none flies the Terran crafts (3722-3724, 3729, 3743, 3747).
- **Pirates and the Remnant**: `FactionInfantryDesigns` and, for vehicles, `FactionVehicleDesigns` in the race XML,
  naming the designs their ships carry, pirates' infantry in three tiers; a pirate faction or the Remnant naming no
  infantry gets a warning at load and fills its ships with its best infantry, the Wyvern while it has none and the
  Wyvern is loaded. Designs only factions use go in a `FactionTroopDesigns` folder and are never offered to an
  empire; vanilla's six load in every mod that keeps vanilla's ground content (3876-3885, 4088).
- Optional: **premade designs for the AI** in a `GroundUnitsDesigns` folder, which load beside vanilla's unless the
  mod turns vanilla's ground content off (3188, 4088); vanilla's races have theirs in vanilla's.

### Troop types (the body)

A troop type's XML (`Troops/*.xml`) is the body, as a hull is for a ship (2895); its weapons come from its design. The
fields the ground fight reads:

| Field | Meaning | Default |
|---|---|---|
| `TeamCount` | Teams in a squad: 4 soldiers or creatures a team, 1 vehicle a team. Every soldier fires at his weapon's own rate and pays for his gear in full (3471, 3472). Vanilla writes it in every troop type: 3, the Skeleton 5, the Antlion 4 and the Wyvern 3 (3473). `Soldiers`, `UnitCount` and `Strength` are no longer read. | 3 |
| `UnitHP` | Each soldier's or vehicle's HP (3471). | 40 for infantry, 400 for a ground vehicle, 240 for an airborne one (3901) |
| `UnitArmor` | Armor of every soldier, a whole number, taken off each hit his AP resist keeps from being pierced. Vanilla: 5 for the ground vehicles, 2 for the Skeletons, none for the others (3442, 3446, 3455). | 0 |
| `UnitAPResist` | AP resist of every soldier's body, a whole number, added to his pieces' (3438, 3439). Vanilla: 0 (3448). | 0 |
| `UnitSpeed` | Field units per second, before its weapons' and pieces' `GroundSpeed` (3243). 0 for a body that does not move by itself, though its weapons' and pieces' `GroundSpeed` still add to it; a negative or endless value, or one that is not a number, loads as 5, with a warning in the log (3229, 3558). Vanilla: soldiers 5, the Skeleton 4, the Antlion 6, the Wyvern 9, the ground vehicles 10 and every airborne vehicle, the Ancient Assault Drone included, 25 (3452, 3474, 3501, 4051). | 5 |
| `WeaponSlots` | A vehicle's weapon slots, at most 6 on a ground vehicle and 3 on an airborne one; each holds its own weapon, which fires on its own (3217-3219, 3481). A soldier always has one. | 1 |
| `GearSlots` | Equipment slots, armor included: there is no armor slot of its own (3475, 3476). At most 4 for a soldier or an airborne vehicle and 8 for a ground vehicle (3481). Each holds a different piece, at most one of each `Group` (3220, 3477), and the pieces add up. Vanilla: the ground vehicles 3, every other body 2. | 2 |
| `TargetType` | `Hard` makes the body a vehicle: vehicle weapons, one vehicle per fireteam, the vehicle defaults above. | |
| `Airborne` | `true` makes a vehicle fly above the field: it carries at most 3 weapon slots and 4 equipment slots and is hit as any unit is, at the chance its speed leaves, with no miss of its own (3493), while a weapon with less than 10 range cannot hit it at all (3287), unless its wielder is airborne too (3336). The Armory's body list says it is airborne, and its tooltip says what that means. A body that is not a vehicle ignores it, with a warning (3233-3235). In the zoomed fight an airborne unit flies 0.6 of its picture's height above a dark shadow at its spot, bobbing slowly out of step with the others, drawn over every ground unit and the building, with its jets under it and its health and shield bars above it; shots leave from and land on it up there, while its reach is measured on the ground (3238-3240). When it dies it crashes in 0.6 s, falling faster and faster while it tips nose-down by 35 degrees, trailing smoke, keeping its speed if it was moving or sliding 2 forward if not; where it lands it bursts and turns to its wreck, whose fire starts then (3291). | false |
| `JetPoints` | Where an airborne unit's jets start, as `<Vector2><X>..</X><Y>..</Y></Vector2>` points in its `TexturePath` frame's pixels, the frame facing right; each jet points down, flickering in length, and turns with the unit (3241). | two, at 48,87 and 80,87, under the sides of a 128-pixel frame's hull |
| `JetColor` | The jets' color, as `R,G,B` from 0 to 255 (3241). | 255,150,60, orange |
| `UnitDrawSize` | Size in the zoomed view. | 1 |
| `animated`, `idle_path`, `num_idle_frames`, `first_frame` | With `animated` true, the body's frames: `idle_path`'s file name followed by the frame's number in two digits, from `first_frame`, read from the folder of `TexturePath` (the folder in `idle_path` is not read). A unit shows them in the zoomed fight, on the combat screen's grid and in the panels, while it fires as at any other time; the shots show the firing. A body needs no attack frames: `num_attack_frames`, `attack_path` and `attack_width` are no longer read (3326). | `first_frame` 1 |
| `LargeIdlePath` | A vehicle's idle frames at twice their size, for its card in the Armory: the path under `Textures/Troops` before the frame's number, numbered as the idle frames, such as `FederationGunship/Large/gunship_idle`. The card draws the vehicle cut to its solid pixels and as large as the card allows, at most at the large frames' own size; a vehicle without them is drawn from its idle frames at up to twice their size, which looks softer. A body painted from masks (`PaintMask`) needs masks for the large frames too, in the `Large` folder's `Paint` folder. Vanilla's race vehicles have them, made from their master pictures; the Spider Tank and the Ancient Assault Drone have none (3351). | none |
| `UnitBodyPictures` | Pictures of a fallen unit, each a `<string>` path under `Textures` (vanilla's are in `Troops/Fallen`: two for each body, three for the Spider Tank and the Ancient Assault Drone). Each unit that falls gets one of those that load, picked at random. A vehicle shows it the moment it dies; a soldier tips over backward in 0.2 s first. Drawn at the frames' scale, facing right (a body's head on the left), its bottom edge on the ground and its middle where the unit stood (3278-3280). Any vehicle (`TargetType` `Hard`) that falls burns where it lies, with or without these pictures: for 5 s, then its flames die down over 2 s into heavy smoke, which thins to a quarter over 10 s and rises until the fight ends, all larger for a body drawn larger (3283). It burns its first 5 s even if the fight ends sooner (3285), and its wreck lies there until then before it fades, 5 s from when it lands for an airborne one (3294); a shot that kills a vehicle leaves no fire of its own (3284). | none: the unit tips over and its frame lies there |
| `BasicDesign` | The design in `TroopDesigns` the body comes with, its premade design: an empire that has the body can always build it, its weapons are available to designs, factions and squads with no owner carry it, a new design in the Armory starts from it, and an AI empire weighs it with its designs for the AI (4105). Vanilla names `<body> Basic` for each body. | none: the body is left out |
| `Cost` | The price of the body's basic design (`BasicDesign`); the body costs this less that design's gear (3054 A, 4105). Vanilla: the soldiers 80, the ground vehicles 100, the airborne vehicles 120 and the creatures 25 (3501). | |
| `PaintHue` | The hue, 0 to 360 degrees, of the body's paint: the part of its art that takes its team's color (3045 A). | none |
| `PaintHueRange` | How far from `PaintHue`, in degrees, the paint reaches; it fades out over 12 more. | 20 |
| `PaintGray` | `true` makes the paint the art's gray parts instead, as the Spider Tank's plates. | false |
| `PaintMaxBrightness` | Parts brighter than this, from 0 to 1, stay as drawn, such as a flash in the paint's hue. | 1 |
| `PaintMask` | `true` takes the paint from mask pictures instead: for each picture, one of the same name and size in a `Paint` folder beside it, white where the paint is. | false |

Vanilla: every race has one infantry body, unlocked at Colonization (3104): 12 soldiers in 3 teams of 4, each with 40
HP, so a squad has 480 (3276, 3471, 3901). The Spider Tank, the Opteris' ground vehicle, which
the Armor tech unlocks for them only, and the Ancient Assault Drone (the Remnant troop tech) are vehicles, 3 a squad
with 400 HP each; the drone is airborne, with 240 (3286, 3471, 3901). The Spider Tank has 1 weapon slot and 3 equipment
slots, the drone 3 weapon slots and
2 equipment slots, its premade design carrying three Remnant Pulse Cannons (3322, 3325, 3502, 3515). The Terrans have
their own: the Federation Battle Tank, which Armor unlocks for them only, with the Spider Tank's numbers and the
Autocannon in its premade design (3507), and the Federation Gunship, airborne, which Fighter Theory unlocks for them
only, with the drone's HP, 2 weapon slots, a speed of 25 and the Multibarrel Cannon (3323, 3331, 3501, 3509, 4051). So has every other race, made the same
way: the Owlwok Stomper, the Draylok Skitter, the Kulrathi Battle Sledge, the Pollop Root Crawler, the Ralyeh Shrine
Crawler and the Vulfar War Wagon at Armor, and the Cordrazine War Orb, the Draylok Crescent Skimmer, the Kulrathi
Kite Gunship, the Pollop Sky Skrode, the Ralyeh Jellyship and the Vulfar Howler, airborne, at Fighter Theory; and the
Opteris have the Opteris Beetle Gunship, airborne, at Fighter Theory (2b-3). A mod with its own `Armor.xml` or
`FighterTheory.xml`, as Combined Arms and Star Trek have, unlocks these
vehicles only once it adds their `UnlockedTroop` entries. A troop on a technology that unlocks other things leaves
its type for the AI's research as those make it; only a technology of troops alone is a ground-combat one (3335). A troop for one race is not
that race's own content of its technology, as no other race can get it, so the races' vehicles leave Armor and
Fighter Theory to be leeched, stolen and traded as any other technology (3338). The creatures (the Skeleton, 5 teams of
4 with 20 HP each, the Antlion, 4 with 60, and the Wyvern, 3 with 120 (3901);
3455, 3472) come only from
events. A race may have several vehicles. Rebels rise as their race's soldier, and as a vehicle only in a race that
has no soldier, whatever its troop files' names (3337).

Squad colors (3040 A, 3045 A, 3046, 3110-3112, 3347, 3348): every squad of one of the player's designs wears the one
color its design gives it in the Armory, the empire's color or one of 11 swatches, and follows it when the player
changes it. Every other squad (AI squads, the player's automatic and premade designs) and a design left on Original,
the first swatch and the default, keeps the art's own colors; the hull color boxes do not change troops (3348). The game finds the paint in each picture of
the body (its frames, its icon and its fallen-unit pictures) when the picture is first drawn, keeps the art's shading up
to the paint's brightest part (the 95th percentile of the paint's brightness in the body's `TexturePath` frame), and
draws it again over the picture in the squad's color: on the field, on the combat screen's grid, in the troop panels,
the colony build list and queue and the colony screen. Hue paint takes pixels with a saturation of about 0.25 or more
that are not near black; gray paint takes pixels with a saturation under about 0.2 and a brightness over about 0.3.
Only `.png` and `.dds` pictures are read, and a picture or mask whose size is not the size drawn is left unpainted. A
body without paint fields, as the creatures, is drawn as its art. Vanilla paint: the Space
Marine's red armor (340, range 30), the Spider Tank's gray plates, the Kulrathi Swordsbear's gold plates (45), the
Opteris Warrior's red stripes (340, 15), the Owlwok's blue armor and gun (220), the Pollop's blue shell (205, 12), the
Ralyeh Cleric's staff glow (185, 10), the Draylok's brown armor (22, 12, brightness 0.9, so its red slash stays), the
Vulfar's blue armor (220), the Ancient Assault Drone's gold trim (35, 12, brightness 0.85, so its flash stays),
the Terran vehicles' crimson panels (355, 20, brightness 0.85, so their orange lights stay), the Cordrazine War
Orb's bronze plates (30, 15), the Owlwok Stomper's blue armor (220), as its soldier's, the Draylok Crescent
Skimmer's purple hull (310), the Draylok Skitter's brown plates (12, 6, brightness 0.75, so its gold trim stays),
the Kulrathi vehicles' gold plates (45, as the Swordsbear's; the Battle Sledge's brightness 0.9, so its amber lights
stay), the Opteris Beetle Gunship's red stripes (355, 15), the Pollop vehicles' blue shells (205, 12), as their
soldier's, the Ralyeh vehicles' red bands (352, 5, narrow, so the Shrine Crawler's reddish tentacles and both
vehicles' cyan glow keep their own colors), the Vulfar Howler's blue armor (220), as the Grunt's, and the Vulfar War
Wagon's gray plates, as the Spider Tank's.

### Fireteams and troop designs

An infantry squad is made of fireteams of 4 soldiers (12 soldiers are 3 teams), a vehicle squad of one vehicle per
team, as many teams as its type's `TeamCount` (3471). A design that lists more teams than its body has,
such as one saved when infantry squads had 5 teams or edited by hand, is left out at load with a warning and shows in
no list (3321). Each team carries one weapon and as many pieces as
its type's `GearSlots`, armor among them, and each vehicle as many weapons as its type's `WeaponSlots` (3089, 3090,
3217, 3475). A design file (`.troop`, plain text):

```
Version=5
Name=Rocket Marines
Troop=Space Marine
Weapons=Laser Rifle; Laser Rifle; Rocket Launcher
Ranges=Max; Max; Close
BackAway=No; No; Yes
KeepFormation=true
Resolve=35
Color=200,50,50
Default=true
```

- `Weapons`, `Gear`, `Ranges` and `BackAway` list one entry per team, separated by `;`. `-` means none. A shorter
  list repeats its last entry for the remaining teams, so `Weapons=Basic Rifle` arms every team. In the example team 3
  carries Rocket Launchers, and teams 1 and 2 keep their range and hold their ground while it closes in and backs
  away.
- A team's slots go on its entry in order, joined by `+`: `Weapons=Heavy Laser + Autocannon` gives every
  vehicle both, `Gear=Flak Vest + Medkit` a vest and a kit. An extra weapon slot left out or `-` stays empty,
  though the first must hold a weapon (3223); a piece goes on a unit once, and one piece of each `Group` (3220,
  3477): a design that breaks either is left out at load with a warning. An `Armor` entry is no longer read (3475). A slot
  the body's premade design does not name starts empty in a new design and after Clear (3222).
- `Ranges`: `Close` (the default) makes the team close in to its weapon's effective range; `Max` makes it stop as soon
  as an enemy is within the weapon's max range (3099, 3101, 3893).
- `BackAway`: `Yes` (the default) makes the team back away from a nearer enemy that can walk; `No` makes it hold its
  ground until its squad falls back (4107). Any other entry leaves the design out at load with a warning, as a bad
  `Ranges` entry does.
- `KeepFormation=true` has the squad's teams walk at the speed of its slowest team that can walk, and keeps any team
  from going more than 10 farther toward the enemy than its rearmost one (4106).
- `Resolve`: the squad's own share of its full HP below which it falls back, 0 (never) to 50, attacking and defending
  alike, in place of the Troop Doctrine's or the AI's personality's; left out, or outside 0 to 50 with a warning, the
  squad follows the doctrine (4108). Vanilla's designs leave the three out.
- `Gear` names each team's GroundGear pieces, armor among them, that fit the body (below); vanilla's premade designs
  name none.
- `Color`, `Default` and `Obsolete` are the player's; premade designs leave them out. `Color` is the squad's one color:
  `Empire` for the empire's color, `R,G,B` for a swatch's, `-` for Original; a design without the line keeps the
  art's colors (3112, 3347).
- Every team needs a weapon that fits the body, its `GroundMount` letters naming the body's kind (3082, 3150,
  3482). A design is rejected at load when a weapon does not exist or does not fit, a list is longer than the squad's
  teams, a team lists more weapons or pieces than the body's slots, a piece is on a unit twice or two pieces of one
  group are (3477), or none of its weapons does damage. Versions 4 and 5 are read; a version 4 file, from before slots, has one of each (3224).
- The player's designs are saved in a `Saved Troop Designs` folder beside Saved Designs, shared by every game; premade
  designs stay read-only in Content (3041 A). A design saved in a mod records it in a `ModName=<mod>` line, one saved
  in vanilla has none, and each loads only where it fits, as ship designs do: a mod's only in that mod, vanilla's in
  vanilla and in mods that keep vanilla ships (`UseVanillaShips`), so not in Combined Arms or Star Trek. Saving a
  design writes the mod it is saved in, any letter of the mod's name outside Latin-1 as `?` (3187). Saving one of
  the player's designs over itself reprices every squad of it in the player's build queues, and every refit to it, at
  its new cost, keeping the production already spent; deleting one is refused while a squad of it is queued or
  refitting to it, and the message names the colonies (3293).
- A `GroundUnitsDesigns` folder, in Content and in a mod's Content, holds premade designs for the AI in the same format,
  loaded beside vanilla's, or only the mod's in a mod that sets `UseVanillaGround: false` (4088). Unlike a
  body's premade design, one is built only once every weapon and piece in it is unlocked; its name is taken, as a
  premade design's is, a later file's design of the same name replacing an earlier one's; `Color`, `Default` and
  `Obsolete` mean nothing in it. For each body an AI empire builds the strongest it can build, rated as a fresh squad at
  the empire's lowest troop level, unless its automatic design rates `AutomaticTroopDesignGain` percent above it, 50 in
  vanilla (3776), and trains and refits its squads in that choice, each in its choice of when the squad is done (3188).
  The player's squads keep the player's default or the automatic design; the player sees these designs in the build
  list, the Armory and the shipyard's troop choices once they can be built, can mark them obsolete, and can copy one in
  the Armory as a design of their own (3189). While `Empire.AutomaticTroopDesignsOn` is false in the code, as it is now
  (3920), no empire builds an automatic design: every empire, the player too for a body with no default design, builds
  the strongest of these and the body's basic design it can build, passing over one it marked obsolete (4105).
- Vanilla's race designs, in `GroundUnitsDesigns/<race>/`, give each race's soldiers, ground vehicles and airborne
  vehicles one design for each of three tiers, 72 in all (3765), following the race's own research as its AI researches
  (3913): `<body> Mk I` is built from what the race has by the time it gets its ground vehicle, `Mk II` from what it has
  by its Ceramic Vest and `Mk III` from later research, each tier's design needing something the tier below did not
  have. Soldiers carry one heavy team when their race has one: the Vulfen research no heavy weapon, so their soldiers
  carry none, the Cordrazine none until the Heavy Disruptor and then two a squad, and the Pollops' Mk I and Mk II
  soldiers none, as a rocket team in their armor and healing kit would fall below half speed (3917). Ground vehicles
  carry one cannon and airborne vehicles any two guns their race has (3914). Each keeps its race's signature pieces
  (3763, 3774): the Kulrathi always close in, their soldiers with Jump Jets; the Vulfen's soldiers wear Jump Jets; the
  Draylok keep their distance, their soldiers with Scopes and their later vehicles with Stabilizers; the Ralyeh wear a
  shield once they have one, from Mk II (3915); the Opteris' later vehicles carry Stabilizers; and the Pollops wear
  armor and a healing kit once they have both (3784). Their weapons are the ones each race researches: the Kulrathi's
  soldiers carry beam rifles, the Draylok plasma, photon and polaron weapons, the Ralyeh lasers and then magnetic and
  hypervelocity rifles, and the Opteris fusion and phasor rifles, where 3763 had given the Kulrathi plasma, the Draylok
  rail rifles and the Opteris kinetic and magnetic weapons, which their research never reaches. The rest of their gear
  and whether they keep their distance were picked by the rating among each race's loadouts, keeping every soldier team
  and every airborne vehicle at half of its body's speed or more, as the automatic design does (3886, 3891, 4057,
  4058), which a test checks. At their tier's
  research the automatic design rates 50% above 6 of the 72, which the AI would leave for it while automatic designs are
  on (3776, 3920), where it was 46 before 3913. In 20 duels each against the automatic design of their tier, winning or
  losing 14 or more, 15 win clearly, 12 lose clearly and 45 come out near even; the 9 of those that lose that are still
  built are kept for 4c's galaxies to weigh, a duel being one squad against one on an empty field (3916). Each body's
  basic design, the `<body> Basic` design in `TroopDesigns` its `BasicDesign` names, is built once the body is: the
  soldiers with the Basic Rifle alone, the ground vehicle with the Autocannon and the airborne vehicle with two
  Multibarrel Cannons, the guns their bodies' technologies unlock with them, and the creatures with their own, 28 in
  all (3921, 4105).
- The weapons a body's premade design carries are available to designs once the empire has that body, even without
  the tech that unlocks them for others.
- In the Armory each team's card has a weapon row and an equipment row (3479), a box for each item's picture at full size (a weapon's
  `GroundPicture`, a piece's `Picture`, below), shrunk to keep its shape on a card too narrow or too tall for the
  screen. A body with more than one weapon or equipment slot shows a box for each: weapons three to a line and
  equipment four to a line, at most two lines of each, a shorter last line centered below, a 2x2 picture being
  smaller (3480). A box shows its item's
  picture, its name and stats in the panel below the gear list when the cursor is on it, as the shipyard does; an
  item without a picture yet shows its name in its box, and an empty box its slot's kind, Weapon or Gear,
  with no number (3227, 3342, 3349). The box is the slot: there is no frame around it,
  and it alone takes a click or a drop (3344). The cards stand five to a line; a body of more than five teams shows as many lines as
  fit and scrolls a line at a time with the mouse wheel, or a screenful by a click on the scroll bar beside them
  (3225, 3226). While an item rides on the cursor every slot that can take it is outlined in green (3228), the one
  under the cursor in white (3370). The gear list shows each picture shrunk beside its name with its size
  in tiles, with no frame behind it and no highlight behind the items the teams carry, under category headers, as the
  shipyard's module list does (3191, 3192): weapons under Kinetic, Energy, Plasma or
  Missile by their damage tag, else under their `WeaponType`, else under Other, which comes last; pieces under
  their `Group`'s header, Armor, Shields or Kits, a mod's own group under its name and a piece of no group under
  Other (3211, 3479). A category closed
  stays closed while the Armory is open. An item's name sits in the middle of its row beside the picture, with
  nothing under it (3194); the Active Item panel below the list shows the stats of the item the cursor is on (3193).
  An item clicked in the list rides on the cursor and goes into each team's slot clicked,
  until a right-click lets it go, as do another tab, body or design,
  Save, Load, Refit and a click on a color; an item is not dragged out of the list (3369). Double-clicking an item
  gives it to every team, a weapon in its first slot (3148, 3149) and a piece in place of the piece of its group the
  team wears, else in its first empty equipment slot, else in its first.
- The Armory's Active Item panel shows a weapon's damage per shot as soft / hard (3374), armor piercing, shield pen when it has any (3503), shots per firing, firing time,
  effective range and max range as two rows, hit chance, aim, "Guided" if it is guided (3230), the bodies it mounts on,
  what it hits from the body shown, airborne units left out where it cannot reach them (3287, 3482), and its speed if it has
  one (with its sign), damage per second as soft / hard and cost (3172, 3243); on the Building weapons page without its speed,
  mount, guidance and cost, as buildings never move and arming them costs nothing (3366). The Gear tab lists
  the unlocked pieces that fit the body, armor first under its own header (3479); a piece's panel lists the bodies it mounts on and every stat it has (armor, speed, shield,
  its recharge, pause and recharge under fire, healing, hit chance, steady fire on the move) and its cost, and the squad's stats
  show its damage per second as soft / hard, its average armor, its shield per unit, its healing a second and its speed from its slowest team to its fastest, as
  "4.25-5", or one number when every team walks as fast (3175, 3184, 3249), in red, with a note that a team carries
  too much to move, when the design cannot be built for that (3248).
- Each card shows its team's stats under its slots, in two columns: its main weapon's hit chance with its gear's aim,
  its damage per second as soft / hard, its main weapon's effective and max range and its speed, in red when the team cannot move;
  then its armor, its shield per unit, its healing a second and its cost. The teams' damage, healing and costs add up
  to the squad's (3250, 3345, 3350, 3353). No hint text stands under the cards (3354).
- A card is framed as the screen's side panels are, with its team or vehicle number in the frame's tab (3357).
  Blue-gray lines part its pictures from its slots, its slots from its stats and its stats from its Close in box,
  and one runs down between its two stat columns (3355).
- Each card has a Back away box beside its Close in box, or under it on a card too narrow for both; Copy to all
  copies both boxes and Clear gives a team its basic design's (4107). An Orders box under Squad stats holds the
  design's Keep formation box and its Resolve slider, Doctrine at its least step, then Never and 5% to 50% (4106,
  4108). A squad that differs from its design in any of them can be refit to it, as with Close in, and keeps its
  own until then.
- No line above the cards names the body, its units and its teams or slots: the cards and the body list show them
  (3358).
- The Armory is one screen of three pages, Troop designs, Building weapons and Troop Doctrine, under a title bar as
  the Ship List and Empire Management screens have, running from the left edge to the top bar's Main Menu button:
  ARMORY on its left and a button for each page on its right, the open page's red and not clickable. The side panels change
  with the page; Save As, Load, New and Refit belong to Troop designs (3418). Changes not executed on Building weapons
  or Troop Doctrine are kept while another page is open, a troop design in the Doctrine's changes being as safe from
  deletion as one in the Doctrine (3404), and leaving the Armory from any page, by Escape, the close button, the top
  bar or a planet in the Statistics, asks once whether to execute them, after asking about an unsaved troop design
  (3419).
- Building weapons have a page of their own in the Armory, under its Building weapons tab (3359, 3418): the weapons on
  the left, the three automatic settings first, Balanced, Infantry and Vehicle automatic (3361), the slots in the
  middle, as many as the largest building has weapon slots, at most five, a building with more starting over at slot
  1 (3360), and on the right the total of combat buildings and each planet with them, its population, combat buildings
  and weapon slots, a click opening its colony screen (3365). Each slot row gives its weapon's damage per second as one
  line, DPS (soldiers/vehicles): soft against soldiers, hard through the enemies' vehicles' armor (3366, 3374). An
  automatic slot takes a better weapon at once (3362);
  Execute switches every combat building 25 turns later, times the production pace, at no cost, a building in a fight
  when its fight is over, and a flashing line counts the turns down (3363, 3364). A mod building with
  `GroundWeaponSlots` above 5 starts over: its sixth slot fires slot 1's weapon, its seventh slot 2's.

### Ground weapons

Each ground weapon is a file in `GroundWeapons`, in the ship weapon XML format and loaded by the same code (2880 A,
2896 B). Damage technologies apply through its `Tag_*` tags, and the armor piercing technologies to a kinetic weapon
(3174); range and speed technologies do not (2934 A, 2957 A).

| Field | Meaning |
|---|---|
| `UID`, `NameIndex` | Its id and the text id of its display name; without `NameIndex` the id shows. |
| `GroundDescriptionIndex` | The text id of its description, which the research screen gives under its name among a technology's unlocks, without numbers; the Armory gives its numbers (3873). Left out, nothing shows under the name. Vanilla's are 7679-7703. |
| `GroundDamageSoft`, `GroundDamageHard` | Damage per shot, or a beam's damage a second (3197): soft against soldiers and creatures, hard against vehicles (a body with `TargetType` `Hard`) and combat buildings (3371). Left out, 0: the weapon does nothing to that kind of target. A weapon with neither is reported at load and cannot be carried or fired by a building. `DamageAmount` is not read (3372). Vanilla's are the balance pass's, soft and hard apart (3457, 3458, 3504-3506, 3511, 3520). The screens show them as soft / hard (3374). |
| `HitChance`, `CritChance` | Hit and critical chance in percent. |
| `FireDelay`, `SalvoCount`, `SalvoTimer`, `ProjectileCount` | Seconds between firings; a salvo fires its shots evenly over `SalvoTimer`, each projectile a shot with its own hit and critical roll, and the weapon is ready again its `FireDelay` after the salvo ends (3026 B). Vanilla: the Photon Rifle 2 shots over 1 s and the Multibarrel Cannon 8 over 1.6 s (3504, 3511, 3512). |
| `GroundEffectiveRange` | Full hit chance out to this distance, in field units (3101). |
| `GroundMaxRange` | The weapon's reach. The hit chance falls evenly from full at the effective range to half at the max range. Left out, it equals the effective range and the weapon loses nothing over distance. |
| `GroundArmorPiercing` | Its armor piercing level, a whole number: a shot whose level is above its target's AP resist, a soldier's body's and pieces' added up, a vehicle's or a combat building's, ignores the target's whole armor, and otherwise the whole armor comes off (3438, 3440). Left out, 0. Vanilla: the Magrail and Hypervelocity Rifles 3, the Remnant Pulse Cannon and the Heavy Disruptor 2, and the Rail, Photon and Phasor Beam Rifles, the Plasma Thrower and Cannon, the Mass Driver, the Polaron Cannon and the creatures' Mandibles and Talons 1 (3504-3506). A kinetic weapon (`Tag_Kinetic`) adds its empire's armor piercing technologies, Armor Piercing +1 and Armor Phasing +2 in vanilla, as kinetic ship weapons do; the Armory shows the total, in gold when a technology raised it (3174). |
| `ShieldPenChance` | The chance, in percent, that a hit gets past the target unit's shield to its armor and HP, the shield left as it was, with its empire's shield penetration bonuses added as for ship weapons; a beam rolls once when it starts, for its whole burn (3503). Left out, 0. The Armory shows the chance with the bonuses, in gold when they raised it. Vanilla: the Polaron Rifle and Cannon 100, the Remnant Pulse Cannon 10, the Rail, Magrail and Hypervelocity Rifles and the Heavy Disruptor 5 and the Mass Driver 2 (3504-3506). |
| `GroundTarget` | `Units` fires at enemy soldiers first, `Buildings` at the combat building first, though a unit on the move fires at the enemy units within its reach before it walks on to a building beyond it (3893); left out, either at random (2968 A). Among units, a weapon whose hard damage is above 5 times its soft goes for vehicles first and one below that for soldiers; right on that line, as before (3375, 3470): the line is the strength rating's reference shots, 60 against 12 (`GroundFight.VehiclesFirstRatio`). |
| `ExplosionRadius` | Above 0, the weapon's shot bursts where it lands, hit or miss, hurting every other enemy unit within the radius, widened by the empire's explosion radius technologies, as [The fight](#the-fight) describes (3807-3812, 3818-3820), and explodes on the field with a flash, smoke and a short fire, as a missile's, a torpedo's or a bomb's always does, as big as the radius over 5 makes it (3803). Left out, 0. A bomb's is the reach of its burst on the field (3692). |
| `GroundMount` | Required: the bodies that carry it, as letters in any combination: `I` soldiers, `V` ground vehicles, `A` airborne vehicles, `x` all of them, in either case (3482, 3485). A combat building's slot takes a weapon that mounts on `V`. The creatures' natural weapons mount `I`; no technology unlocks them, so no design and no Armory offers them (3485). A file whose GroundMount is missing or not such letters, such as the old words `Infantry` and `Vehicle`, is left out with a warning, and so is every design carrying it (3150). Vanilla: `I` on infantry weapons and the creatures' own, `VA` on most vehicle weapons, `V` on the Plasma Cannon and the Basic Cannon (3506, 3516) and `A` on the Multibarrel Cannon (3509). |
| `Hits` | What it fires at, as the same letters: `I` soldiers and creatures, `V` ground vehicles and combat buildings, `A` airborne vehicles, `x` all of them (3482, 3485). Its wielder picks targets only among those, a weapon that hits nothing there holding fire, and the strength rating and the AI's picks count it only against them (3483). Left out, `x`; letters it does not know are reported at load and read as `x`. Vanilla: `x` on every weapon. |
| `GroundCost` | Production cost per soldier carrying it, in full (3059 A, 3471). |
| `GroundSpeed` | Points it adds to the speed of the unit carrying it, in field units per second: negative slows it, positive speeds it up. A unit's speed is its body's `UnitSpeed` plus the `GroundSpeed` of all its weapons and pieces, never below 0. A design that would leave a team at 0 cannot be built, unless its body's own `UnitSpeed` is 0 (3248); a unit at 0 stays where it stands and fires only at what comes within its reach, picking a new target there when it must. At most 1,000 either way; left out, 0 (3243). The Armory shows it with its sign. Vanilla: the Basic and Laser Rifles, the creatures' weapons and the Basic Cannon 0, the Rail, Magrail and Polaron Rifles -0.25, the other rifles, the beam rifles, the Heavy Disruptor and the Remnant Pulse Cannon -0.5, the Plasma Thrower and the other vehicle weapons -1, and the Rocket Launcher, the Mass Driver and the Photon Cannon -2 (3504-3506). |
| `AirborneSpeed` | Its `GroundSpeed` on an airborne vehicle, at most 1,000 either way; left out, its `GroundSpeed` (3487). The Armory shows the speed for the body being designed. Vanilla: the Remnant Pulse Cannon -0.5, the Autocannon and the Multibarrel Cannon -2, the Heavy Laser -3 and the Mass Driver and the Photon, Hypervelocity and Polaron Cannons -5 (3506, 3511). |
| `GroundPicture` | Its picture in the Armory and among a technology's unlocks on the research screen (3196), a path under `Textures` without the extension, as a module's `IconTexturePath`; `.png`, `.dds` or `.xnb`. Draw it at ship module scale, 48 px a tile: an infantry weapon 3x2 (144 x 96), a vehicle weapon 3x3 (144 x 144); armor and gear pieces are 2x2 (96 x 96). Other sizes are scaled to fit, keeping their shape. Left out, or naming a file that does not exist (reported at load), its box stays empty and the research screen shows the soldier or vehicle that carries it (3148, 3151, 3196). Vanilla has every infantry weapon's so far, the Basic Rifle's `GroundWeapons/BasicRifle`, the Rail Rifle's `GroundWeapons/RailRifle`, the Magrail Rifle's `GroundWeapons/MagrailRifle`, the Laser Rifle's `GroundWeapons/LaserRifle`, the Photon Rifle's `GroundWeapons/PhotonRifle`, the Polaron Rifle's `GroundWeapons/PolaronRifle`, the Hypervelocity Rifle's `GroundWeapons/HypervelocityRifle`, the Plasma Thrower's `GroundWeapons/PlasmaThrower`, the Rocket Launcher's `GroundWeapons/RocketLauncher`, the Fusion Beam Rifle's `GroundWeapons/FusionBeamRifle` and the Phasor Beam Rifle's `GroundWeapons/PhasorBeamRifle`; and every vehicle weapon its own (3269): `GroundWeapons/Autocannon`, `GroundWeapons/MassDriver`, `GroundWeapons/HeavyLaser`, `GroundWeapons/MultibarrelCannon` (3510), `GroundWeapons/PhotonCannon`, `GroundWeapons/PlasmaCannon` (redrawn, 3518), `GroundWeapons/HypervelocityCannon`, `GroundWeapons/PolaronCannon`, `GroundWeapons/RemnantPulseCannon` and the Basic Cannon's `GroundWeapons/BasicCannon` (3516). The Heavy Disruptor has none yet. |
| `ProjectileSpeed` | Field units per second; left out, the shot lands at once (2957 A). |
| `IsBeam`, `BeamDuration` | A beam, as on ships (3197-3201): one hit and one critical roll when it starts, then it stays on its target for `BeamDuration` seconds, burning its soft damage a second on a soldier and its hard damage on a vehicle or a combat building, the one for what it burns at each moment (3371), and the weapon is ready again its `BeamDuration` plus `FireDelay` after the beam started, so a beam cut short does not fire sooner. `SalvoCount` and `SalvoTimer` do nothing for a beam, and each of its `ProjectileCount` is a beam. Armor, less armor piercing, is taken off each second of beam, a critical beam ignores armor, and a shield takes it first unless the beam's one shield penetration roll, when it started, got past (3503). When its target falls, a beam that hit swings with no new roll to the enemy soldier or vehicle nearest where its target stood within the shooter's `GroundMaxRange`, passing over units it cannot hit, airborne ones out of its reach among them (3287, 3482), and landing there only at the share of its chance the new target's speed leaves, nothing taken off for a guided beam or within 5, ending if it misses (3498); it ends when none is, when its target gets out of that reach, or when its shooter falls or changes sides. A combat building's beam reaches its whole tile, as its shots do (2974 A). A running beam is saved. A beam with no `BeamDuration` fires single shots (reported at load). |
| `BeamTexture`, `BeamThickness` | A beam's look in the zoomed fight: a strip under `Textures/Beams`, as a ship beam's, as wide as `BeamThickness` against a ship beam's 20 (from half to three times a shot's flash); without a `BeamTexture` its `ProjectileTexturePath`. It fades in and out, flickers, throws sparks where it burns and flashes the shield it meets; its `FireCueName` sounds when it starts. |
| Art and sound | `ProjectileTexturePath`, `ModelPath`, `Scale`, `FireCueName`, `DieCue` (impact), `InFlightCue`, `WeaponType`, `WeaponTrailEffect`, as for ship weapons. With no `FireCueName` a shot plays its shooter body's `sound_attack`. Every shot sounds its fire cue (3388), unless its weapon sets `SalvoSoundInterval`, as ship weapons do: a salvo's first shot sounds it, then every that many shots, and the salvo's size or more sounds it once a salvo; left out, 1 (3514). Vanilla: the Photon Rifle once a salvo. A flying shot with a `ProjectileTexturePath` is drawn as a tracer of it; with none, or `blank`, as a flame, which no vanilla weapon is since the plasma weapons took a green ball (3513). A missile (`Tag_Missile`) flies as its `ModelPath` mesh, drawn once from above into a picture that the game keeps, and plays its `WeaponTrailEffect` from its tail as in space, at about a third of its size beside a missile in space (4050); with no such effect it has a glow at its tail for the engine's flame and a smoke trail behind it, and with no such mesh it is a glow (4048). |

A ground weapon can be a beam (`IsBeam`, 3197-3201): it burns one target at a time for its `BeamDuration`, armor coming
off each second of it, and swings to the next enemy when its target falls. Its damage per second, which the Armory, the
squad's strength and the AI's picks use, counts its damage a second over its beam time, at its hit chance, over the beam
time plus its `FireDelay`. The Armory gives a beam's damage a second and how long it lasts in place of its shots.
Vanilla has the Fusion Beam Rifle and the Phasor Beam Rifle, infantry beams the Fusion Beam and Phasors technologies
unlock for every race, each burning for 2 s, with the ship fusion and phasor beams' purple and red beams and beam firing
sounds (3469, 3504, 3513). The Armory lists beams under Energy (3203, 3204).

A tech unlocks ground weapons as it unlocks troops (2908 A):

```
<GroundWeaponsUnlocked>
  <UnlockedGroundWeapon>
    <Name>Laser Rifle</Name>
    <Type>ALL</Type>
  </UnlockedGroundWeapon>
</GroundWeaponsUnlocked>
```

Bad numbers are replaced at load with a warning. A ground weapon that still has only the old `Range` is reported: it
needs `GroundEffectiveRange`.

In vanilla every race starts with the one Basic Rifle, the Terran Rifle renamed, which Colonization unlocks for every
race (`<Type>ALL</Type>`) and every race's premade infantry design carries; it fires with the `Flak` sound (3513).
Vanilla has no race rifles: the seven others, the same rifle with each race's own firing sound, are gone (3190).
The Autocannon, which every race started with before, comes with Armor (3507), so until an empire unlocks a weapon its
combat buildings can take, they fire their default, the Basic Cannon, which no technology unlocks (2918 A, 3516).

### Armor and equipment pieces

Each piece is a file in `GroundGear`, one per piece, loaded from vanilla and the mod together (3165). As on ship
modules, every stat works on any piece, whatever its slot: an armor piece can carry a shield and a gear piece armor or
a speed (3175). A unit's armor and shield are those of its pieces added up, and its speed is its body's plus the
`GroundSpeed` of its weapons and pieces (3243).

| Field | Meaning |
|---|---|
| `UID`, `NameIndex` | Its id and the text id of its display name; without `NameIndex` the id shows. |
| `DescriptionIndex` | The text id of its description on the research screen, as a weapon's `GroundDescriptionIndex` (3873). Left out, nothing shows under the name. Vanilla's are 7704-7723. |
| `Group` | A unit wears at most one piece of each group (3477). Vanilla: `Armor` (the 10 armor pieces, under the Armory's Armor header), `Shield` (the 4 shields) and `Healing` (the Medkit, the Field Surgery Kit and the Repair Kit); the Jump Jets, the Scope and the Stabilizers have none. Left out, none. `Slot` is no longer read (3475). |
| `GroundMount` | Required: the bodies that wear it, as a weapon's letters (3484): vanilla's infantry pieces `I`, its vehicle pieces `VA`. A file whose GroundMount is missing or not such letters is left out with a warning. |
| `Armor` | Armor it adds to its wearer's body armor, a whole number, taken off every hit its wearer's AP resist keeps from being pierced (3163, 3442). |
| `APResist` | AP resist it adds to its wearer's, a whole number; a unit's resist is its body's and its pieces' added up (3438). Left out, 0. |
| `GroundSpeed` | Points it adds to its wearer's speed, as a weapon's `GroundSpeed` does: negative slows, positive speeds up, at most 1,000 either way; left out, 0 (3243). Vanilla: the infantry armor -0.25 to -1.25 by tier, the vehicle armor -0.5 to -2.5, the infantry shields -0.25 and -0.5 and the vehicle shields -1 and -2, the Medkit -0.25, the Field Surgery Kit -0.5, Jump Jets +4, and the Repair Kit, the Scope and the Stabilizers 0 (3474, 3504). The Armory shows it as it does a weapon's. `SpeedPenalty`, a share of speed, is gone. |
| `AirborneSpeed` | Its `GroundSpeed` on an airborne vehicle, as a weapon's (3487). Vanilla: the vehicle armor -2 to -10 by tier, the Vehicle Shield Projector -4, the Heavy Vehicle Shield -10, and the Repair Kit and the Stabilizers -2 (3502). |
| `ShieldPowerMax` | A personal shield of this many points. Every hit spends it first, critical hits too, unless the hit's shield penetration roll gets it past (3503); armor piercing does nothing to it, and what gets through meets armor. Bombs, boarding and ship beams that wound troops aboard spend it too (3176, 3179). At most 1,000,000, as are the four below. |
| `ShieldRechargeRate` | Points a second it recharges once its unit has gone `ShieldRechargeDelay` seconds without a hit (3177). |
| `ShieldRechargeCombatRate` | Points a second it recharges during that pause, under fire, as a ship shield's combat rate does. Left out, none. |
| `ShieldRechargeDelay` | The pause, in seconds, after the unit's last hit; with two shielded pieces the longer. A unit's shield and rates are its pieces' added up. |
| `HealPerSecond` | HP a second its living wearer heals in a fight, given to the most wounded living unit of its squad; never the dead, and nothing outside a fight (3182, 3183). |
| `Stabilized` | `true`: its wearer's shots on the move keep their whole chance, as guided weapons' do (3230). The Armory shows "Steady fire on the move". Left out, false. Vanilla: the Stabilizers (3246). |
| `HitChanceBonus` | A share of its wearer's weapons' own hit chance added to it, at every range: 0.25 makes a 40% rifle hit 50% of the time at a target standing at speed 0, and adds a quarter to what a moving target's speed leaves (3492), never above 100%, and a chance already above 100% stays as it is; with two such pieces the shares add up. Left out, 0; at most 10 (3258). The Armory shows "Hit chance +25%"; the damage per second the Armory, the colony screen and the troop panel show counts it. Vanilla: the Scope, 0.25. |
| `GroundCost` | Production cost per soldier or vehicle wearing it, in full, as a weapon's. |
| `Picture` | Its picture in the Armory and on the research screen, a path under `Textures` without the extension, 2x2 at 48 px a tile (96 x 96); left out, or naming a file that does not exist (reported at load), its box stays empty and the research screen shows the soldier or vehicle that wears it (3148, 3151, 3196). Vanilla's armor pieces have theirs, from the ship armor module of the technology that unlocks them: an infantry piece a vest ChatGPT painted as made of that module's plating, in its color (3267), a vehicle piece a set of armor plates made for the Spider Tank, painted the same way (3268): `GroundGear/FlakVest`, `GroundGear/CeramicVest`, `GroundGear/HeavyPlate`, `GroundGear/CompositeVest`, `GroundGear/CrystalWeave`, `GroundGear/VehiclePlating`, `GroundGear/CeramicHullPlates`, `GroundGear/HeavyReactivePlates`, `GroundGear/CompositeHullPlates` and `GroundGear/CrystalHullPlates`. The shields have theirs, painted from the ship shield module of their technology, a backpack for infantry and a device for vehicles, then repainted by ChatGPT (3214, 3265): `GroundGear/PersonalShield`, `GroundGear/HeavyPersonalShield`, `GroundGear/VehicleShieldProjector` and `GroundGear/HeavyVehicleShield`. The other gear pieces have theirs, repainted by ChatGPT from ComfyUI designs, each in the style of the ship module or building of its technology (3266): `GroundGear/Medkit`, `GroundGear/FieldSurgeryKit`, `GroundGear/RepairKit`, `GroundGear/Scope`, `GroundGear/JumpJets` and `GroundGear/Stabilizers`. |

A tech unlocks pieces as it unlocks ground weapons:

```
<GroundGearUnlocked>
  <UnlockedGroundGear>
    <Name>Flak Vest</Name>
    <Type>ALL</Type>
  </UnlockedGroundGear>
</GroundGearUnlocked>
```

- Vanilla has ten armor pieces on the armor techs: five for infantry, from the Flak Vest (+1) to the Crystal
  Weave (+5), and five for vehicles, from Vehicle Plating (+5) to Crystal Hull Plates (+25), with AP resist 0 to 4
  by tier (3167, 3207, 3445-3447, 3456, 3504).
  Armor Theory is a starting tech for militaristic races (Human, Kulrathi, Opteris and Vulfen in vanilla), so they
  have the Flak Vest and Vehicle Plating from the first turn; the others research them (3169, 3209). The research
  popup shows (Infantry) or (Vehicles) after the name of each ground weapon and piece a technology unlocks, as it
  shows a ship module's size; a creature weapon gets neither (3210).
- Each unit's armor is its body's plus that of every piece its team wears. A shot, its weapon's soft damage on a soldier and its hard damage on a vehicle (3371),
  first spends the unit's shield, if it has one and the shot's shield penetration roll does not get past it (3176, 3503); what is left loses that armor unless its weapon's armor
  piercing level, with a kinetic weapon's empire's armor piercing technologies (3174), is above the unit's AP resist,
  its body's and its pieces' added up, which ignores the armor (3438); a hit no stronger than the armor is deflected
  unless it is critical (3170, 3465). Each team walks at its own speed, its weapon's and pieces' `GroundSpeed` added to its body's; the Armory's stats
  show the squad's average armor, its shield per unit, its healing and its speed from its slowest team to its fastest.
  A squad's reference fights count each unit's armor on every hit, and the formula under its strength its units'
  average armor (3168, 3770).
- Vanilla has four personal shields, two for infantry and two for vehicles, each recharging after
  4 s without a hit: on Energy Shielding the Personal Shield (20, 2 a second) and the Vehicle Shield Projector (60, 6),
  on Heavy Shields the Heavy Personal Shield (50, 4) and the Heavy Vehicle Shield (160, 10) (3902). No race starts with
  one (3178, 3212, 3474).
- Shields spend themselves on bombs, boarding hits and ship beams that wound troops aboard as well (3179).
- Vanilla has three kits: for infantry the Medkit (1 HP a second per wearer, Sustained Warfare) and Field Surgery Kit
  (2.5, Rapid Cloning); for vehicles the Repair Kit (4, Fleet Supply) (3474, 3903). A squad's
  reference fights count its kits' healing as it heals, and the formula under its strength 20 s of it as HP (3184,
  3215, 3769).
- Vanilla has three more gear pieces: for infantry the Scope (`HitChanceBonus` 0.25, cost 1, Crystalline Optics,
  `Coherency`) and Jump Jets (speed +4, cost 2, Reaction Drive); for vehicles the Stabilizers (`Stabilized`, speed 0,
  -2 on an airborne vehicle, cost 4, Rapid Fire PD) (3246, 3257, 3258). Strength counts them through the damage that lands in the reference
  fight (The fight, below).
- In the zoomed fight small green plus signs rise off a unit whose HP goes up in a fight: one when it starts, and
  another every 0.35 s while the healing goes on, each a little to the side of the last, rising from the chest to just
  above the head of the unit's drawn frame over 1 s as it fades. They need no picture (3185).
- In the zoomed fight a unit's health bar shows only once it has lost HP, and a shielded unit's thin blue shield bar
  under it only once its shield is not full (3526). While its shield has points left, a shielded unit has a bubble
  round it in its empire's color, its alpha half the share of shield left and a little
  smaller as it drains; a hit its shield takes flashes the bubble to the share left (at least 20%) for 0.4 s
  (3213). The bubble is `Textures/GroundCombat/shield_bubble.png`, a white disc, faint inside and bright at the
  rim, that a mod can replace; it is tinted and sized to the unit's drawn frame. The troop panel has a Shield row
  (3180, 3181).
- What a shield has spent is saved, set to none when the game is saved if it has recharged; a shield still
  recharging comes back with what it had regained, and its pause goes on from where it was when the game was saved.
  In a squad's reference fights its shields soak hits before its armor and recharge as they do, and the formula under
  its strength counts them, at their most, as HP that armor does not protect (3178, 3770).
- The AI's reference picks (Who builds what, below) fill, on every team, each equipment slot with the unlocked
  piece that adds the
  most strength to a body unit with its main weapon and what it already wears, never two of one group (3477): the unit's effective HP (its HP and 20 s of its pieces' healing against a reference shot, 12 for a
  soldier and 60 for a vehicle, of which its armor takes off what it can and only the critical hits, 5%, get through
  thicker armor, plus its shields; 3464, 3465) times the share of its weapon's damage that lands in the reference fight (The fight,
  below), so a piece's speed, its steady aim and its hit chance count too, its speed also as the evasion it gives or
  takes away, as the strength rating counts it (3494); ties go to the faster piece, then the cheaper (3251, 3253). A vehicle's extra weapon slots rate the weapon for the other kind of target as it fires
  behind the main one (3256). It wears a piece only when it adds strength, so a piece that slows the unit more than
  it helps is left off, and fills an extra weapon slot only when the weapon adds to the damage that lands: a slot
  the alternating weapon would not add to takes the other one, and stays empty when neither would (3259). It skips
  any weapon or piece that would bring a unit's speed to 0, or a soldier's team or an airborne vehicle below half its
  body's speed (3886, 4058), unless the body's own speed is 0. It spends the body's speed in this order: the main and
  heavy weapons, the extra weapon slots, then its pieces, the best first (3168, 3178, 3184, 3237, 3244, 3475).
- A mod whose techs unlock no pieces has no armor; vanilla's pieces load with the mod unless it turns vanilla's ground
  content off (4088), so its techs can name them.

### Combat buildings

- `GroundWeaponSlots`: how many ground weapons it fires, each on its own cooldown and target (2903 B); 1 when left out
  for a building that attacks. Vanilla: the Capital City and the Planet Fortification 4, the shield buildings 1, the
  others as the balance sheet has them (3521, 3534).
- A building's slots fire at their weapon's fire delay divided by its planet's level and by its share of HP left, never
  slower than the weapon's own delay, as its space weapon fires; a salvo's spacing and a beam's length stay (3523).
  After each firing a slot waits up to a tenth of that delay more at random, so a building's slots drift out of step
  (3528, 3531). Its info panel's damage per second counts both, the random wait at its average, a twentieth of the
  delay (3523, 3528, 3531); the Building weapons page and the automatic picks rate weapons at their own fire delay.
- In a fight a combat building that has lost HP shows a health bar in its owner's color under it (3527).
- `DefaultGroundWeapon`: what its slots fire while the owner has no ground weapon that fits a building (2918 A).
- An AI colony, or a player's with the governor's ground defense on, builds the combat building that scores the most
  for its cost among those whose upkeep fits the colony's ground defense budget, one at a time: its ground strength by
  the formula at full health, its planetary shield strength, 20 for each point of its intercept chance, 50 if it
  trains infantry, its defense ships by role and a tenth of its space weapon's offense, the score of before phase 3 with
  its new parts (3929), each scored for that colony as it picks, and the one it scraps the same way (3942). The Ion
  Cannon costs 0.2 a turn, where it cost nothing and so always fit (3930).
- Only vehicle weapons fit a building slot (3113, 3150). Each empire sets each slot number for all its combat
  buildings; a building with two slots fires slots 1 and 2 (2904). There are as many slots as the game's largest
  building has weapon slots, at most five, 4 in vanilla, the Capital City's and the Planet Fortification's (3534); a
  building with more starts over, its sixth slot firing slot 1's (3360).
  A slot holds a weapon or Balanced, Infantry or Vehicle automatic; at the start slot 1 is Balanced, slot 2
  Infantry, slot 3 Vehicle, slot 4 Infantry and slot 5 Vehicle, which the AI keeps (3361, 3378). The player sets them on the
  Armory's Building weapons page and presses Execute: every combat building of theirs
  switches 25 turns later, times the production pace, at no cost; executing again starts the wait over and Cancel
  drops it (3359, 3363). The slots, and a switch waiting with its date, are saved with the empire.
- The automatic settings (3114, 3361, 3796) compare each weapon's reference fights as a building's: a building with the
  median health, armor and AP resist of the game's armed combat buildings, 900, 5 and 0 in vanilla, armed with the
  weapon alone at full health, against the empire's reference soldiers, ground vehicles and airborne vehicles, those of
  the strength rating (3768), in the armor, AP resist and shields of the enemy forces the empire remembers meeting in
  its own ground fights, of the empires at war with it (3380), worked out again at each of the empire's turns and at
  load. So a weapon's soft and hard damage, its hit chance against each kind's speed and with its falloff, its armor
  piercing, critical hits and shield penetration all count, and the enemy fires back (3790). Infantry automatic takes
  the weapon whose fight against soldiers scores highest, Vehicle automatic against vehicles, the airborne ones weighed
  by the share of the enemy vehicles met that fly, to a tenth (3483), and Balanced the best all-rounder, the weapon
  whose weaker side scores highest (3379); a tie goes to the better other side, for Balanced the higher average of the
  two, then to the first by name. A fight scores as in the automatic troop design's tie-break (3771): by the square
  law's losses, then the damage each side got through, then how soon it was over. At peace, and for factions, which
  remember nothing, the reference enemies wear their own armor. The Building weapons page's slot rows show each weapon's
  damage per second at 30 units against soldiers and through the armor of the enemy vehicles met, 5 while none has been
  met at war and none at peace, at the reference speeds (3494). No automatic pick aims at soldiers first (2973 A,
  2977 A). An automatic slot takes a better weapon as soon as the empire has it, with no switch to wait for (3362).
  Until the empire has a weapon its buildings can take, the page shows the default they fire, the Basic Cannon, in
  every automatic slot and setting (3519).
- The weapons that fit are those unlocked by tech plus those the premade designs of the empire's troop bodies carry,
  the same list as the Armory's; a mod whose techs unlock no ground weapons arms its buildings with those.
- A building in a fight keeps the weapons it had when the fight started, or when it first fires if it was
  finished during the fight, until the fight is over, then takes the current picks; saved with the building (3118).
- `GroundArmor`, a whole number (5 when left out; 3442, 3453), `APResist` (0 when left out; 3439), vanilla's from the
  balance sheet: the Bunker 20 and 2, the Military Outpost, Planet Fortification, Outpost, Ion Cannon and Underhive
  Smugglers 10, Planet Fortification's resist 1, and the Gun Emplacement 7 and 1 (3521); and `ZoomedPicture` (an optional picture for the zoomed view, a path under
  Textures).
- `GroundHP`: the building's HP (3459, 3460), 400 when left out; vanilla's are the balance sheet's, doubled (3521,
  3901). Troops' hits take off their damage less its armor, a
  bomb its hard damage less the same armor (3688, 3691), and a turn's repair gives back 80 HP a point, up to its
  `GroundHP` (3462, 3904); the AI counts a combat building as one strength point for each 80 of its HP.
- `Attackable`: `true` for a building troops fight (3461), false when left out. It stands in the fight until it is
  destroyed, has field weapon slots and counts as military. Saved games take it from the building's file. The old
  `Strength` and `CombatStrength` are not read (3463).

### The fight

- Every squad on a planet fights on one field, the whole planet's (3271): 250 x 120, a staging area 50 wide at its
  left and the battlefield, 200 x 120 (3296). Squads of empires that do not own the planet enter in the staging area,
  in a lane, and walk across it; nobody stops in it but a squad falling back, fires from it or fires into it, and a
  unit that cannot move enters at its edge. The owner's side and its allies enter at the right end and never go into
  the staging area. Squads already on the planet when a fight starts take the garrison's spots just in front of the
  combat buildings, or the invaders' spots just past the staging area; a fight on a planet whose squads already stand
  on the field, with shots still flying, leaves them where they stand.
- The combat buildings stand in a block at the battlefield's right end, 12 across, in columns of 5 rows 24 apart and
  20 apart from the right end toward the attackers, each scattered up to 4 off its row; the buildings without weapons,
  such as shields, stand at the back (3300, 3303). The other buildings are not on the field, except an event's
  building, which stands at its tile's spot on the battlefield: the tile grid's 7 columns spread over the
  battlefield's left three quarters and its 5 rows over its depth (3312). A crashed ship's wreck stands at its tile's
  spot too, or, when the ship crashed on a combat building, in that building's place among the combat buildings,
  also during a fight (3302).
- At most 35 squads a side may be on a planet; the owner's side, its allies counting in it, has room for 35 less its
  combat buildings (3301). No squad lands, rebases or comes back from a refit beyond its side's room. A colony
  still trains queued troops past it, as in Jupiter: its queue counts two squads for each tile without a combat
  building, less every squad on the planet, and a finished troop with no room on its side launches to orbit (3307).
  When a combat building leaves the owner's side over its room, finished or repaired, its last squads launch to
  orbit at the planet's next ground turn with no fight, the owner's own, last landed first, before its allies'
  (3317).
- Each soldier fires first at what is within his weapon's reach, picking there as a unit that stands does, and keeps
  that target while it is in reach (3893). With none in reach he picks by his weapon's aim one of the 3 enemy
  soldiers nearest to him, at random, or the nearest building, and walks toward it, looking for one in reach every 4
  sim steps on his way. With no aim he goes for the nearer of the building and the soldiers. He walks
  at his full speed until it is within his weapon's max range, then, if his team closes in, keeps walking at full
  speed while he fires, until it is within the effective range (2976 A, 3101, 3254). While his target is a unit that can walk, one with a
  weapon and a speed above 0, and is nearer than where he stops, the effective range or, if his team does not close in,
  the max range, he backs away from it at three quarters of his speed while he fires (3386), until it is that far
  again; never into the staging area or off the field, standing where he can back no further (3381), and not once
  it is within 5 of him:
  then they are in melee and he stands and fights (3383, 3486). A team whose design's `BackAway` is `No` never
  backs away: it holds its ground and fires standing until its squad falls back (4107). The teams of a squad whose
  design keeps formation walk at the speed of its slowest team that can walk, and none goes more than 10 farther
  toward the enemy than its rearmost one, a team already past that waiting and none pulled back; shots at each team
  still roll against its own speed, and a squad falling back is no longer held together, each team falling back
  at its own pace (4106). A unit at speed 0 stands still
  and fires only at what is within its reach, picking a new target there when its own is not (3243), at random among
  the enemies in reach and the nearest building if it is in reach. A combat building's weapons reach as far as their
  max range, as a unit's do. A weapon whose hard damage is above 5 times its soft looks first among vehicles, and one
  below that among soldiers (3375, 3470): a unit picking in reach, on the move or standing, and a combat building
  among that kind in reach, and a unit with none in reach among the 3 nearest of that kind anywhere on the field, past
  nearer units of the other kind (3893); each picks among the others only when none of that kind is there. A weapon
  that aims at either then goes, with nothing in its reach, for the nearer of the building and that unit. A unit or a
  combat building about to fire leaves a target that the hits already on their way will kill, their damage through its
  armor at least its HP and shield, for one in reach that they will not, picking among the doomed only when every enemy
  in reach is (3894).
- A shot fired on the move, by a unit closing in or backing away (3381) or by a vehicle's other weapons while it drives for its first one,
  hits at 15% less of its chance (after the falloff with distance), less 1.5 points for each level of its squad, so
  nothing at level 10. A guided weapon (`Tag_Guided`) and a unit wearing a `Stabilized` piece lose nothing; a unit
  standing still, a unit at speed 0 and a combat building never lose it (3230).
- A weapon with an `ExplosionRadius` above 0, beams aside, bursts where its shot lands, hit or miss (3807, 3812): every
  unit of an empire at war with the shooter within the radius but the shot's target takes 30% of the shot's damage, soft
  against a soldier and hard against a vehicle, with the shooter's techs and level and no falloff, 2 points less for
  each level of its squad, 10% at level 10 (3888), through its own shield, with a shield-penetration roll of its own,
  and its armor, never as a critical hit (3810), while the shooter's own side and its allies take none of it (3820). The
  empire's explosion radius technologies widen the radius as they do a ship weapon's, each of the weapon's tags adding
  its bonus share of it, and the Armory shows a widened radius in gold (3819). A hit on an airborne vehicle bursts on
  airborne units only; a hit on a ground unit, a shot at a combat building, bursting where it lands on the building's
  edge, also when the building fell while the shot flew, and a miss, landing on the ground just beyond its burst's reach
  beside its target, its radius plus 1, on a side the fight picks, burst on ground units only (3809, 3811, 3818); a miss
  by a weapon that does not burst lands 5 beside its target. No building takes a burst and no unit in the staging area,
  and a burst that finishes off a squad levels the shooter up (3810, 3811).
- A squad falls back once its living units' HP is below its share of the squad's full HP, its dead counting as lost
  (3589). The player's shares are the Troop Doctrine's, one for attacking and one for defending for each of infantry,
  vehicle and airborne squads, 0% (never) to 50% in steps of 5%, 25% by default (3602), set on the Troop Doctrine
  page's Resolve tab, a third beside Ships and Garrison: a row for each kind with the race's own soldier, ground
  vehicle and airborne unit, picked from the bodies its technologies unlock for it alone (the Space Marine, the
  Federation Battle Tank and the Opteris Beetle Gunship for a race with none), and an Attacking and a Defending slider
  beside it, 0% reading Never; they count as changes to execute, refit no squad, and apply once executed (3643-3645,
  3650, 3651). The AI's come from its personality, the same for every kind of squad (3617). A design's own `Resolve`
  takes the place of either, attacking and defending alike; a squad keeps the share it was built or refitted with,
  and factions still never fall back (4108). Attackers, the squads
  not on the owner's side, turn their backs and walk straight to the staging area at their full speed, firing at what
  is in reach on the move, and stop 10 inside it; a unit inside is safe, no shot or beam hurting it and its own beam
  ending, and the squad launches when its last living unit is in (3588, 3591). Its troop ship flies to the nearest ship
  of its empire within its sensor range with a sickbay, room for a squad, the squads out in its assault shuttles
  counting, and no boarders aboard; a vehicle squad's flies to the nearest with room and a working troop bay free for
  it, sickbay or not, each vehicle squad aboard, out in its assault shuttles or on its way there taking a bay (3632,
  3636); with none, the AI's goes to its nearest safe planet with room and the player's waits in orbit (3592). A
  colony loading its troops onto a ship, a ship calling troop ships to it, a squad leaving a ship and a refit squad
  going back to its ship send a vehicle squad only to a ship with a working troop bay free for it, a refit one with
  none staying on the colony as with no room (3634, 3653), and a ship refuses a vehicle squad arriving or touching
  down when its bays are taken by the vehicle squads aboard and out in its shuttles, as a full ship refuses any squad
  (3635, 3652).
  Defenders, the owner's side with its allies, back away facing the enemy at three quarters of their speed, firing, to
  the rightmost spot of the combat buildings' block, 6 in from the field's right end, whether or not buildings stand
  there, and stand there firing until the fight ends; one already behind that line stands where it is
  (3601, 3605-3607, 3616). Only a squad in the fight falls back, one at war with an enemy squad on the field or with
  the owner's combat buildings (3622). A squad holds while one of its living units cannot move, falling back once none
  is stuck (3588, 3612, 3623); the squads of factions hold, attacking or defending, and so does an attacking squad whose
  empire's troop ship design does not exist, while a major empire's creature squads fall back like any other (3598,
  3611, 3618). A squad that lands below its share, on its own or an ally's planet,
  falls back at once. When the fight ends a squad falling back stops and stays (3597). Squads in the staging area
  launch one at a time, so of two last foes that reach it on the same tick, one launches and the other, left with no
  foe, stays (3961).
- No squad below its Attacking share lands as an attacker, the player's or the AI's, on a planet that is neither its
  own nor an ally's, one with no owner included; on its own or an ally's planet it may land (3599, 3613). A ship whose
  squads are all below their share takes no order to land there, from a right-click, Send Troops, Land All or a fleet
  invasion, and a player's order shows why at the cursor; the combat screen's Land button is grayed out for such a
  squad, Land All leaves it out of its count and its order (3610), and a carrier's squads that may land are listed
  first (3627). A carrier's shuttles take only the squads that may land, a shuttle out with one that may not is not
  sent, and a carrier or troop ship left with none that may stops its assault and orbits (3624); a carrier whose
  squads aboard may not land still takes the order when a shuttle of it out carries one that may (3628). A fleet
  invasion counts only the squads that may land; Send Troops and the AI's gathering of troops for an invasion pass
  over troop ships and squads that may not (3625), and the planet list's Send Troops is grayed out while none can be
  sent there (3629). At touchdown such a squad stays aboard, and its ship takes off again with it, as when the planet
  has no room. No squad lands on the planet of another empire its own is not at war with, ally or not: a ship
  ordered to land there does not, going back to the nearest colony unless it is in a fleet, one whose war ends on
  its way keeps its squads aboard, and the combat screen's Land and Land All are grayed out there (3924), as is the
  planet list's Send Troops, while the planet panel shows none and a click where it would be sends nothing (3925).
- The AI gathers troop ships for an invasion from its fleet pool until the strength of their squads, as they are,
  reaches what the invasion asks (3928), counting only the squads aboard that may land on the target, as many as each
  ship's assault room lets down; an invasion fleet's count of the strength it brings and a task's call for more troops
  count them the same way (3945). So does every check of the troops it has against an invasion's need: a new or a kept
  fleet taking an invasion counts the squads that may land in the fleet pool and aboard its own troop ships, and when
  they fall short the squads on its colonies make up the rest or the task waits; a fleet turning to a new planet takes
  more troops only when the squads that may land, its own and the pool's, with its colonies' squads, reach the new
  planet's need; and a fleet that has taken a planet and turns to another in the same system goes straight in only when
  the squads that may land aboard its troop ships there outweigh the new planet's defenders, with the losses to its air
  defense expected (3948). Its typical squad, its strongest body's in its standard loadout, sizes only the least an
  invasion asks (2946).
- A target's speed, its body's with what its weapons and pieces add, comes off every shot's hit chance, whether the
  target moves or not, as it is taking evasive action: off the weapon's own chance, before a piece's `HitChanceBonus`,
  the falloff with distance and the moving-fire penalty (3490, 3492). A guided weapon loses nothing, and neither does a
  shot at a target within 5 of its shooter, in melee (3490, 3493). A chance that ends under 1% is 1%, and such a shot
  is never a critical hit (3491, 3495). An airborne unit has no miss of its own: its speed makes it hard to hit, as
  any unit's does (3493; 3234 is replaced). A weapon with less than 10 range, such as claws and talons, cannot hit an airborne unit, so its wielder
  never picks one as a target and goes for the combat building, or nothing, when only airborne enemies are left; the
  Armory's Hits row leaves airborne units out for such a weapon (3287). A squad's strength counts being airborne only
  through its speed, as evasion (3288, 3494).
- A weapon fires only at what its `Hits` letters name: soldiers and creatures (I), ground vehicles and combat
  buildings (V) and airborne vehicles (A). Its wielder picks targets only among those, the combat building too, and
  holds fire while none is there (3482, 3485). The AI's heavy teams carry only a weapon that hits combat buildings.
- A vehicle with more than one weapon slot drives for its first weapon's target. Every other weapon fires on its own
  cooldown at a target of its own, picked by its aim among the enemies, or the building, within its max range, and
  holds fire while none is (3219).
- A shot rolls its hit and critical when fired and lands after its flight, with its soft damage on a soldier and its
  hard damage on a vehicle or a combat building (3371). A unit's shield takes the hit first,
  unless the shot's shield penetration roll gets it past (3176, 3503); then the armor comes off what is left, unless the weapon's armor piercing level is above the unit's AP
  resist (3438) or it is a critical hit, and a hit no stronger than the armor is deflected (3170, 3465). Damage beyond what
  the soldier has left is lost, so heavy weapons waste much of theirs on infantry (3097 B).
- A unit's pieces' `HitChanceBonus` raises each of its weapons' hit chance by that share of the weapon's own, never
  above 100%, before the falloff with distance and the moving-fire penalty (3258).
- Each level adds 5% to HP and damage and a point of critical chance (2894 A), and takes 1.5 points off the moving-fire
  penalty (3230). A squad's strength, which the AI and the screens use, rests on its reference fights (3769): against a
  reference enemy of its owner's tech for each kind of squad, its soldiers, ground vehicles and airborne vehicles: the
  strongest of the owner's bodies of that kind, or else the first such body its own technology unlocks, or any
  technology, in the automatic design that rates strongest against that body in the loadout the owner's reference picks
  give it (Who builds what, below), found in a first round (3775), with the armor, AP resist and shields of the enemies
  the owner has met at war in place of its own, rounded to halves of armor and whole points of the rest (3768). A fight
  runs on a line, the two sides 100 apart with 50 of room behind each, every team walking to where it stops, backing
  away from a nearer enemy that can walk at three quarters of its speed and firing as on the field: with falloff, the
  moving penalty, its hit chance against the target's speed, critical hits, armor and armor piercing, shields, their pen
  chance and recharging, and healing (3770), and bursts: a hit also reaches the share of the other units on the target's
  ground or in its air that the burst covers, its radius as the empire's technologies widen it squared over 8 squared,
  8 being how far from their spot a squad's units stand as a fight starts, at most all, and a miss that share of the
  units on the ground but its target, each at its level's share of the shot's damage, never critical (3813, 3818,
  3819, 3888); until one side falls or 6 minutes pass (3906), in steps of 0.2 s,
  with average damage and no dice. Its outcome gives a ratio by the square law, the root of 1 less the enemy's share of
  HP left squared over 1 less its own squared, each loss raised by 0.01 so that a scratch against an untouched enemy is
  near even (3775), at most 4 times either way; against each kind the squad rates the reference squad's formula
  strength, below, times that ratio, and its strength is the mean of its rating against soldiers and against vehicles,
  ground and airborne vehicles weighed by the share of the vehicles met that fly, to a tenth. Each loadout is rated once
  while the owner's weapons, gear, bodies, weapon techs and the forces it has met stay as they are. A wounded squad
  keeps the share of its rating its living units have by the formula; a faction's squads, with no tech to rate against,
  keep the formula, and an unarmed squad rates nothing. The formula rates a squad from its living soldiers' HP, shields,
  healing, armor and the damage their weapons land in a reference fight, the average of their soft and hard damage
  (3376), a weapon's soft damage counting only if it hits soldiers and its hard damage for the share of vehicles it
  hits: the ground ones if it hits V, the airborne ones if it hits A and reaches them, by the share of the enemy
  vehicles the empire's fights met that fly, none outside the AI's picks (3483). It counts the squad's average speed as
  evasion, its effective HP times 50 over 50 less its speed, as against a reference shot of 50%, and each weapon's
  chance against a reference target's speed, 5 for soldiers and 10 for vehicles, unless it is guided (3494). Against the
  reference squad's 400 HP and 10 damage a second (3464, 3904), a fresh Space Marines squad with the Basic Rifle and no
  armor
  rates about 26 with vanilla's balance-pass numbers (2966 A, 3251, 3276, 3471, 3517).
- The reference fight (3251, 3253-3256): a target standing still 100 away, half the field (`ReferenceFightDistance`).
  The unit walks at its full speed until the target is within its first weapon's max range, then on to that weapon's
  effective range if its team closes in, or stands there if it does not, and fires for 60 s (`ReferenceFightTime`) from
  first reaching it; the walk counts in the time, so a slow unit lands less but never
  nothing. Each of its weapons lands its hit chance, falling off past its effective range, whenever the target is
  within its own max range, a vehicle's other weapons too while it drives, and loses the moving-fire penalty on the
  move unless guided or `Stabilized`. A unit that cannot move, or has no first weapon, waits for its target to walk
  in at the default speed of 5 and loses nothing on the move. Each weapon's damage per second counts at the share of
  it that lands, set against that of a reference rifle of 20 and 40, the Basic Rifle's ranges, at speed 5 closing in
  (`ReferenceEffectiveRange`, `ReferenceMaxRange`), which counts whole; a fresh Space Marines squad rates by its HP and
  damage alone while its rifle keeps those ranges. The damage per second the screens show is the whole chance with any `HitChanceBonus`,
  and leaves the fight out. Boarding and landing still go by strength, so a squad's speed and stance count there too,
  though they mean nothing aboard (3186, phase 6).
- Only infantry boards ships: a vehicle or airborne squad never goes aboard an enemy ship, by shuttle, transporter or
  troop ship, a planet sends only infantry against bombers, and the AI weighs only its infantry against a ship's
  boarding defense. Vehicles land on planets as before (3564).
- A ship's mechanical boarding defense, its internal defenses: a vehicle or airborne squad aboard adds half its
  strength to their most while aboard, and the ship's troop defense counts only its infantry (3567). What is left of
  them only falls with their most: a vehicle leaving, or a command module destroyed or without power, takes its points
  from it, never below 0, and a rise in their most, a vehicle arriving or a module back, leaves it to repair (3569,
  3579). They repair out of combat, up to their most with the vehicles' share, and not while boarders are aboard.
  Boarders take the ship once no infantry and no defenses are left, and the vehicles aboard are lost with it (3567).
- A boarding fight runs every tick, all at point-blank, nobody moving (3565). Each living soldier aboard fires his
  weapons at their full hit chance, with no moving or target speed penalty: the boarders at the ship's internal
  defenses while they stand, and then at the crew, the crew at the boarders. Each shot goes at the first or the last
  living soldier of the other side, by even chance, in the order the squads came aboard, so the fire falls on a few at a
  time and the winners lose soldiers too (3583); vehicles aboard neither fire nor are fired at (3564). The boarders hit
  the defenses with hard damage, as a combat building, less their armor of 10 unless the weapon's armor piercing beats
  their AP resist of 2, each 20 HP of it taking a point off them (3566, 3573, 3901). Soft and hard damage, armor, armor
  piercing, shields, critical hits and level count as on the field, each shot fires only at what its weapon's Hits
  letters name, healing kits heal, and a beam lands its whole burn at once. Unlike on the field, every hit wounds at
  least 1: a shot does at least 1 damage, what gets past a soldier's shield wounds him at least 1 HP through his armor,
  and a hit on the defenses takes at least 1 HP off them (3582). The defenses fire one shot a second for every 10 points
  left, 40% of that while the ship is EMPed, each with a 50% chance of 20 soft damage to a boarder, his shield first
  and his armor counting, and a 5% chance that the hit is critical and gets past his armor (3570, 3573, 3584). The
  ship's sickbays heal the most wounded of its crew in the fight, 20 HP a turn for each point of `HealPerTurn` (3574,
  3903).
  The defenses' numbers are `Globals.yaml` settings, `BoardingDefenseShotDamage` (1 or more), `BoardingDefenseHitChance`
  (1 to 100), `BoardingDefenseCritChance`, `BoardingDefenseHPPerPoint`, `BoardingDefenseArmor` and
  `BoardingDefenseAPResist`, a value out of range used as the nearest allowed one with a warning in the log (3577). A
  mod's boarders whose weapons do not hit buildings never wear the defenses down; give them armor that stops the
  defenses' shot and kits that heal faster than 1 a hit, and that fight need not end. A troop type's `BoardingStrength`
  is gone, and with it the Boarding line of a squad's hover info in the colony screen's build list; a mod's troop file
  that still has it loads, the line ignored (3580).
- Squads aboard a ship heal each turn, in space combat too, pools per squad: its sickbays heal its infantry squads,
  each point of `HealPerTurn` one wounded squad 20 HP, and no vehicles (3576, 3603); its hangar crews mend each wounded
  vehicle squad 10 HP, sickbay or not; and an infantry squad its sickbays do not reach, on a ship with none or past
  their points, heals 4 HP (3603, 3608, 3631, 3903). None of it runs while boarders are aboard (3633). What the sickbays
  have
  left after its own squads heals the infantry aboard the other ships of its fleet within its sensor range, in the
  fleet's order, on top of those ships' own heals, so a hospital ship with no squads of its own heals its fleet; a
  ship fighting boarders keeps its sickbays for its crew (3574, 3575, 3637). A colony heals the squads aboard the
  ships in its supply range, infantry and vehicles, once their combat is over, on top of those heals (3576, 3609,
  3615). A squad on a planet heals 20 HP a turn (3903), when the planet has seen no recent combat and its bombing allows
  (3604).
- While boarders are aboard a ship, the ship info panel shows the Intruders view in place of its module picture, and
  its grid button, shown then even on a ship the player cannot scan, switches between the two, leaving the module
  grid's own setting as it was; a new boarding and another ship selected show the view again, while the same ship
  selected again keeps the player's choice for that fight (3568). A tug of war weighs the boarders' strength, from the
  left, against the ship's internal defenses, shaded next to the middle, and its crew's, its infantry alone, at the
  right end, each side's total over its end, below the troop count's row; under it the defenses' own bar shows how
  much of them stands, grayed out on a ship with none (3572). The sides' strengths are counted on the sim thread every
  step, paused too, and the panel reads them. The player's side and its allies are green and their foes red; between
  two others the boarders are red and the defenders gray (3585); while boarders are aboard, the troop count beside the
  view gives the boarders' squads, then the crew's, in the same colors (3586). A ship with a fight aboard that the
  player sees close up shows small flashes and sparks on its hull, at a random module, about three a second at any
  game speed, their dice the particles' own so the fight's draws do not depend on the camera (3571).
- Each empire remembers the enemy forces its own ground fights meet (3380). When a fight starts, a squad joins it or
  a combat building is finished during it, and every 5 s while it goes on, so that a war declared during a fight
  counts, each empire there notes every squad of an empire it is at war with, as soldiers or as a vehicle with its
  average armor and AP resist, whether its squads or its combat buildings fight it, and an invader notes each combat building
  standing there; each once per fight, and a squad that leaves the planet and lands again is met again. It keeps the
  last 30 per enemy, saved with the empire; who has met each squad and building in a running fight is saved with that
  squad or building. Factions are never noted and note nothing. The building picks and the AI's heavy teams read only what it remembers of the empires it
  is at war with now; it has no sight of squads it never fought.
- Air defense (3698-3700, 3708, 3709, 3715-3719, 3726, 3733, 3734), in place of landing injuries: a building's
  `InterceptChance`, in percent, adds to its planet's while the building is armed and standing, at most 75%. A craft
  landing a squad on a planet that is neither its own nor an ally's, an assault shuttle or a single troop ship, stays
  down after its touchdown in space for its approach on the field: its squad is held aboard for 5 s, then lands in the
  staging area at the craft's spot, and the craft waits 1 s before it takes off (a single troop ship and a shuttle with
  no carrier are spent as their squad lands). As the approach starts the craft rolls once against the planet's chance, a
  troop ship's 5 points more, slower than an assault shuttle, at most 75% and only where the planet has a chance (3777),
  cut by 5% of it for each level of the squad; a hit destroys the craft and its squad. Half the crafts hit blow up in
  the sky 0.5 to 4 s in (3759) and kill nothing on the ground; the other half crash (3761): such a craft is hit over the
  battlefield, before it reaches the staging area, when its speed will carry it onto a spot picked at random across the
  battlefield, from the staging area's edge to where a craft hit as it comes over the field lands, at a random depth
  (3897), and 1.5 s later it lands there, killing every ground unit within 5 plus half the square root of its surface
  area, airborne units and the staging area spared, as a crash does. A hostile approach starts the fight
  when the planet has anything that would fight its squad, and the fight lasts, the owner's allies staying, while
  hostile crafts come in. A craft with no room left on its side, counting the crafts of its side coming in, takes off
  again with its squad. During a fight a defender's squad arriving by craft flies in too, never rolled, and lands behind
  the combat buildings; one landing through its owner's space port, or with no fight on, lands at once. An approach is
  saved with its planet. Transporters are never intercepted but beam troops down onto an enemy only once the planet's
  shields are down. The planet panel shows the planet's chance and the colony screen's building info a building's; on
  the combat screen a Space tab row whose craft would be rolled gives its squad's chance after its level in red, as its
  Land tooltip does, and Land All's tooltip gives the chances of the squads listed, one number or a range (3736, 3737);
  the troop level's tooltip names the cut. The AI reads a planet's chance once it has explored the planet, as the planet
  panel shows it to the player (3738): the troops it asks grow by 1 / (1 - the chance), at most its difficulty's
  `AirDefenseLossCap`, 1.25 Normal to 4 Insane, and a fleet over the planet goes in only when its troops beat the ground
  strength times the same (3739); an assault's bombing time grows a minute for each 5%, minutes that troops do not make
  up when its bombers fall short (3742), and while one of its tasks plans troops for the planet its bombs that hit where
  they aim with no fight on go for a standing interceptor first (3740). The field shows each approach (3701-3704,
  3722-3724, 3729, 3743, 3744, 3747): the craft, its empire's race's assault shuttle or troop ship, or for a race with
  none of its own its design's race's (3896), else the Terran's, as an assault shuttle when its design is any race's
  assault shuttle, painted in its empire's hull color when the empire wears its colors as its model is in
  space, comes in from
  high above, an attacker's from the right and a defender's from the left, eases down onto its spot turning its front
  toward the camera, waits and climbs out straight up, with a shadow under it, a trail of smoke from its engines in
  flight and a cloud of dust and smoke as it lands and lifts off (3760), its engine winding down as it starts coming in
  and roaring up as it lifts off, a craft seen from its start sounding once and no sound again within 1 s, so crafts
  moving together sound once (3762, 3805). The armed interceptors fire flak shells at an attacker's craft while it comes
  in, one every 0.2 s each, bursting at least 20 above the field in a flash and a dark puff (3708, 3745, 3757). A craft
  hit tips nose down and drops onto its fall spot, carried on its way by 30% of its speed, slowing over the ground as it
  falls ever faster, never rising (3898), trailing fire and smoke, its wreck lying there at its own
  angle, from -45 to 45 degrees (3793), burning and then smoking heavily until the fight ends, also when the field is
  opened later (3703, 3735, 3792), or blows up into burning pieces of its picture that fly apart at a quarter of their
  first speed (3758, 3899), falling at half speed, and fade in 1.5 s, those that reach the ground lying there as they
  fade, leaving nothing (3733, 3746, 3754, 3758). The
  flak and the crafts' smoke follow the game's time, so a paused game fires and smokes nothing new, while shells already
  in the air burst (3750). A squad that lands waits for the planet's next ground turn to launch.
- Bombing on the field (3681-3696). Once a planet's shields are down, a bomb dropped during a fight on the field aims
  at a ground unit at war with the bomber on the battlefield, out of the staging area, picked at random, or, with none
  there, at a combat building, and lands within 5 of it if it rolls under its bomber's hit chance, 85% plus the ship's
  level, times its health, and anywhere on the battlefield if not (3681, 3695). It bursts across its weapon's
  `ExplosionRadius`, in field units, 5 when it has none (3692, 3696), and every ground unit at war with the bomber
  within the burst, outside the staging area (3695), takes the bomb's whole damage unless it dodges the burst, 4% of the
  time for each point of its speed, at most 75% (3908), a soldier its `BombTroopDamage`
  and a ground vehicle its `BombHardDamage`, from his shield first, then as HP less his armor; airborne units, the
  bomber's own squads, its allies' and those of empires at peace with it are never hit (2944 A, 3179, 3682). A squad
  bombed to its last unit leaves the planet. A burst that covers a combat building strikes that building's tile, any
  other burst a random tile without one (3681).
- With no fight on the field, a bomb lands on a tile as before, a combat building's tile when no squad at war with the
  bomber is on the planet. On a tile without a combat building it hits one squad at war with the bomber, picked at
  random among those not airborne, each of its units at the share of a squad its burst covers, the burst's radius over
  a squad's spread of 8, squared: 39% at a radius of 5 (3687), and each unit hit dodges as in a burst (3908).
- On the tile it strikes, a bomb hits the building there at 50% plus 5% a level of its bomber, less the building's
  `Defense`, from 10% to 95%, taking off its `BombHardDamage` less the building's `GroundArmor` (3684, 3691); it
  kills population and lowers fertility, a quarter of it and a tenth on an uninhabitable tile, as before. Its
  `BombPlanetDamage` comes off the planet's shield while the shield holds, and once it is down wrecks tiles, breaks
  biospheres, raises volcanoes and adds bombing intensity, each point of it as a point of hard damage did before
  (3690). Vanilla's Nuclear Bomb deals 8 to soldiers and 60 to vehicles and buildings, its planet damage 1; Death Spores
  deal 12 (3907) to soldiers and nothing to vehicles, buildings or the planet; vanilla's three bombs burst across 5
  (3688, 3689, 3692).
- A meteor or a ship crashing on the planet during a fight bursts on the field at its crash tile's spot, or at the
  place of the combat building it falls on, across 5 plus half the square root of its surface area, and kills every
  ground unit inside, of any side, whatever its shield and armor; airborne units and the staging area are out of its
  reach (3685, 3694, 3713). Only a crash that comes down bursts: one the planet's crash roll lets leave a crater or a
  crash site, so a ship that burns up, a meteor its shield stops and a crash past the planet's crash sites (5, 10 for
  meteors) kill no squad (3712). With no fight on the field it kills no squad (3697). The crater, the crash site and the
  troops that survive the crash stay as before.
- What the field shows of it (3686, 3710, 3711): a combat building destroyed during a fight leaves a ruin in its place,
  one of three burnt heaps of rubble picked by its spot, on the bare ground with no pad or rim, burning with fire and
  smoke until the fight ends, and the field opened later shows them too; a scrapped building leaves none, nor one
  destroyed with no fight. A ship's wreck that takes a combat building's place (3302) burns there with the building's
  fire and smoke but no rubble over it (3720). The ruins are not saved. A bomb's burst or a crash's explodes on the
  field in view and leaves a black scorch, 1.4 times as wide as the burst and at 75% at first, which fades away
  over 20 s (3714).
- The ship designer's panel for a bomb bay gives the bomb's own numbers in place of a space weapon's (3693): its damage
  to soldiers and to vehicles and buildings, the middle of each range, its burst, the millions of colonists it kills at
  most, its planet damage, its delay and the ordnance a bomb costs.
- The planet falls when none of the owner's squads and no combat building is left, and holds when no invader is
  left (3274). Squads at war with each other fight on, so an ally of the owner still at war with an invader keeps
  it from falling, while one at peace with the invaders does not and launches when the planet changes hands.
  Invaders at peace with each other are one side, and the planet goes to the one with the most squads, the first to
  land on a tie (3305).
- Events and crash sites wait until the planet's fight is over; at the first ground turn after it, a squad anywhere
  on the planet sets them off (3304).
- The combat screen shows the tile grid beside its side panels at peace and switches to the field over the whole
  screen when a fight starts on the planet, or when it opens during one (3310); a right click or the field's close
  button brings back the grid, and Escape leaves the combat screen (3319). A fight starting while the screen is open
  switches to the field over 0.9 s: the planet's map and its grid fade out as the field fades in, at the same time,
  the field rising into place from a tenth of its height below (3385, 3390, 3391). 2 s after the fight is over the field switches back the same way, fading as it sinks while the map
  fades back in, unless it was closed during the fight; a fight starting again before the field has gone turns the
  switch around from where it is and keeps the field (3394), and closing the field during a switch ends it (3385).
  The two pictures the switch blends are the universe's, made once at the screen's size while a switch plays. The field is fitted to the screen with no scrolling: on a 1920 x 1080 screen 7.25 px a field unit, so the
  128 px frame of a troop type of `UnitDrawSize` 1 is drawn 49 px tall at the front (3311), with the universe showing
  around it as around the grid, no dark box behind it (3392). While the combat screen or the colony screen is open the
  camera stays over the planet as it moves along its orbit, also as it glides in, whatever is selected (3393). Every
  living unit has a thin black outline (3306).
- While the combat screen shows a planet whose fight goes on, unpaused, distant blasts sound now and then (3384):
  near ones (`sd_ground_rumble_near`, the `Explo1` sounds), muffled ones with a short echo
  (`sd_ground_rumble_muffled`) and far ones, a low rumble with a long tail (`sd_ground_rumble_far`), each at random
  15 to 30, 9 to 18 and 7 to 14 s after the last of its kind, never two within 2 s, the first 2 s or more after the
  fight starts. The muffled and far sounds are the game's explosion sounds filtered low with an echo added. They are
  in the Explosions audio category, where the fight's shots cannot crowd them out (3387).
- Every shot sounds its weapon's fire cue, or its shooter's attack sound, as it is fired, however many fire at once,
  but for the shots of a salvo its `SalvoSoundInterval` leaves silent (3514); the audio categories' own limits on
  sounds a frame and at once still apply (3388).
- The combat screen's assets panel stands at the top left, over the grid and over the field alike, with no bar
  (3395); on the grid the squad and building details show under it. Over the field an arrow at the end of its tab
  row folds it to its tabs, and the other arrow or a click on another tab opens it again; on the grid it is always
  open, and over the field again it is as it was left (3401). Its list holds 5 rows on a screen up to 1200 px high
  and 7 on a taller one, the panel 470 px wide (3402). Its three tabs, brown as the Armory's, are
  Surface, the player's squads on the planet, Space, the player's squads in orbit that can land now, and Bombers,
  each title giving its count; it opens on Space when squads are in orbit, else on Surface, and stays on the tab the
  player picks. A squad's row shows its picture, its design's name (its body's when it has none) in its empire's
  color, its level and strength under it in gold, and on the Space tab its ship's name (3396), with a button:
  Launch on the Surface tab, grayed out while the squad is in a fight or landed this turn, and Land on the Space
  tab, grayed out while the planet has no room for another of the player's squads or the war with its owner is less
  than 5 turns old. On the planet of an empire the player is not at war with, Land and Land All are grayed out, their
  tooltips saying where troops land (3924). A double click on a row does nothing (3397). Land brings the squad down
  at once through the space port of the player's colony that has one; otherwise a ship with troop bays launches an
  assault shuttle with it, and a lone troop ship, or a ship with no troop bays, is sent down to land all its squads,
  as Land All does (3398). Under each tab's list, inside its border, is its button for all: Launch All, Land All and Bombard All
  (3399). The Bombers tab lists, when another empire holds the planet, the player's ships with bomb bays in its
  system within 15,000 of it, each with its ordnance and, while it bombs the planet, Bombarding, and a Bombard
  button that reads Cancel while it does and then calls it back to orbit; Bombard All orders every one to bomb the
  planet, or calls them all back while any is bombing it (3400).
- While the planet has no fight, the colony screen and the combat screen's grid draw the squads on the tiles, as in
  Jupiter (3313): the owner's side one squad to a tile, any other squad in a tile's second spot, none beyond that,
  and no squad on a tile with a combat building (3316). A squad arriving takes a free spot at random and keeps it
  while it stays, on both screens, moving only when a combat building is finished on its tile; the tile is for the
  screens only and is not saved. Pointing at a squad shows it in the panel, a click on it selects it on the combat
  screen, and a right click on one of the player's launches it, the screen staying open (3912). During a fight no squad is drawn on the tiles.
- The colony screen's grid panel has a Battle tab beside Colony (3656), grayed out with a tooltip while the planet has
  no fight to show. The screen opens on it when opened during a fight and switches to it once when a fight starts
  while it is open, then stays on the tab the player picks (3657); while it is shown the tiles take no clicks or
  hovers. It shows the fight a second at a time: at the top a line for each empire with its squads, units alive and
  strength, the defenders, the owner and its allies, on the left with a line for the combat buildings, the
  attackers on the right (3660, 3661); under it the strength graph, each empire a band in its color, the
  defenders above the line with the combat buildings stacked on them in the owner's color at half brightness, the
  attackers below it (3668, 3672, 3673), and under that the HP and units alive graphs, a line for each empire in
  its color (3674). Strength is the rating squads have elsewhere, of their living units, and a combat building is
  rated the same way, by its reference fights, at full health, standing and firing at any distance, its HP left and
  its slower fire wounded giving it its share of that by the formula, as a hard target from its HP, armor and weapons
  (3659, 3772). The graphs cover the whole
  fight, at least its first minute; past 300 samples the older ones are thinned, a sample every 2 s, then 4 s and
  so on. After the fight the graphs stay, under a banner, Defended when no attacker is left, until the next fight
  starts (3658); the record is not saved, so a fight going on after a load starts a new one (3662), and it is
  dropped when the planet changes owner (3670).
- The grid panel's third tab, Troops, lists the squads on the planet, grayed out with a tooltip while there is none
  (3663, 3669): under a title with their count the defenders, the owner's squads and then its allies', and under
  another the others, Attackers during a fight and Other squads at peace. A row shows the squad's picture, its
  design's name in its empire's color with a stripe and an HP bar in that color (3671), and its level, strength and
  units alive in gold. A row of the player's squad among the defenders has a Launch button, grayed out while the
  squad cannot launch, in a fight or landed this turn, as the combat screen's; the others have none. Pointing at a
  row shows the squad in the panel below. A fight starting switches the screen to the Battle tab from either tab.
  A right click on the Battle or Troops tab closes the colony screen, as it does elsewhere on it (3675).

### Who builds what

- Every squad an empire gets carries its design for that body: the player's default design while the player can build
  it, else the empire's automatic design (3044 B). AI empires build the strongest premade design for the AI they can
  build for a body, a race's or a mod's, and their automatic design only where none can be built or where it rates
  `AutomaticTroopDesignGain` percent above it, 50 in vanilla's `Globals.yaml` (below, 3188, 3776). While
  `Empire.AutomaticTroopDesignsOn` is false in the code, as now (3920), there is no automatic design: the player's
  squads of a body with no default design and its refits to it, and every AI empire's squads, take the strongest of the
  body's basic design and its premade designs for the AI that the empire can build (4105); the build list's first row is
  the body's basic design, not the best loadout, and it cannot be marked obsolete.
- An AI empire's colonies train the squads its troop planner asks for: a vehicle, the Troop Doctrine's garrison vehicle
  pick, while its vehicles stay at or under the Doctrine's garrison share of the squads on its colonies and in their
  queues, a quarter by default, as a player's garrison does, else its garrison infantry pick (3923).
- A faction's squads come from the designs its race XML names (3876, 3885): `FactionInfantryDesigns`, its infantry
  by tier, and `FactionVehicleDesigns`, its vehicles if it has any. A faction's ship fills its squads as the Doctrine
  does, vehicles for the squads beyond its troop bays up to the number of bays and infantry for the rest, and a
  faction's ships take new squads from its infantry. A pirate faction's tier is the one its level gives its ships,
  Basic, Improved or Advanced, the first, second or third design it names, and a ship takes the tier of the moment
  it is built (3881); a faction naming one design has it at every tier. The designs live in `FactionTroopDesigns`,
  found by name but never offered to an empire, nor their names to a player's design (3877). Vanilla: the Corsairs
  on the Space Marine and the Draugar on the Vulfar Grunt (3880), each with three designs about even aboard a ship
  with an empire's squad of their tier (3883, 3884), and the Remnant the Wyvern and the Ancient Assault Drone (3885).
  A pirate faction or the Remnant naming no infantry, or a faction naming a design that does not exist, is reported
  at load (3878); one naming none fills its squads with the premade design of its best infantry, the Wyvern while it
  has none. A ship design with troop bays whose squads are all vehicles has a design issue, with an icon of its own
  (3909), saying it cannot board
  (3882).
- An automatic design is the loadout that rates strongest (3771): from the reference picks below, its main weapon, for
  soldiers among those that aim at troops first while the reference picks' does (3801), its heavy teams' weapon, each
  extra weapon slot, empty unless a weapon rates above none there, each gear slot and whether it keeps its distance,
  each changed in turn while that rates stronger, until a pass changes nothing, three passes at most; a tie in strength
  goes to the loadout whose fights were won more quickly or lost more slowly, more of its damage getting through. Its
  heavy teams follow the reference picks' count. It never slows a soldier's team or an airborne vehicle below half its
  body's speed, nor does the reference design the search starts from; a ground vehicle may lose more (3886, 4058).
- The reference picks, whose squads the empire's first-round reference enemies are (3768, 3775), arm its infantry teams
  with the best weapon that aims at troops first the empire can use on the body, or, when none fits, the best that
  does not aim at buildings first (3801), by the share of its soft damage per second with its techs that lands in the
  reference fight (3251), preferring weapons that reach 40 or more, and its last team, or none, with the best weapon
  that does not aim at troops first, by its hard damage (3374, 3798).
  Whether it gets that heavy team depends on the combat buildings and vehicle squads among what it remembers meeting of
  the empires at war with it (3380): under 10% none, from 10% one, never more; one at peace, and while it has met
  nothing of them (3093, 3100 A, 3320). Vehicles carry the best vehicle weapon on every vehicle, by the average of its
  soft and hard damage; a vehicle's other weapon slots take the best weapon that aims first at the other kind of
  target, troops when the main weapon does not aim at troops first, by its soft damage, and buildings when it does,
  by its hard damage, or one that aims at anything when none fits, when it adds to the average damage that lands
  (3256, 3259, 3374, 3802); creatures keep their own.
- A colony queues a squad by its design at the design's price; a "best loadout" squad gets the loadout of when it is
  finished (3102 A).
- The colony build list's Troops tab has a header per body the empire can train, naming the body alone with no count of
  its designs (3900), infantry before vehicles, all open at first. Under each come the body's best loadout, the player's
  default design (tagged "default"), the premade design,
  the `GroundUnitsDesigns` designs the empire can build and the player's other designs by name; a design the empire cannot build yet is left out. A design that would leave
  a team at speed 0 is listed with its name in red, and a click on it builds nothing (3248). An AI empire's list holds
  its best loadout, the premade design and the `GroundUnitsDesigns` designs it can build, and a creature's only its own
  design. A row shows its design's strength, "Str" in orange, and its price; hovering it opens the troop design overlay
  with its picture, stats and each team's weapons and gear (3058, 3096, 3103 B, 4059, 4061).
- The button on a row marks a premade design or one of the player's obsolete, or brings it back: an obsolete design
  leaves the list unless Show obsolete is checked (3052 A, 3095). Each empire keeps its marks on premade designs in the
  save; a player design's mark is `Obsolete=true` in its file, and marking it also clears its `Default`. A design whose
  file has both flags is not used as the default. The best loadout cannot be marked. In the Armory, saving a design as
  the default, or under a new name, saves it without the mark.
- A new ship comes with the squads its troop modules supply (modules with `TroopsSupplied`, other than hangars:
  barracks and sickbays). In the ship designer each is set to the Doctrine or to one design by name (3403). A design
  by name is built as saved while the empire can build it, even once obsolete, else the module follows the Doctrine;
  the designer lists no obsolete design. AI ships always follow the Doctrine (3409). Creatures are never picked.
- The Doctrine makes vehicles of the ship's squads beyond its troop bays, up to their number, none on a ship without
  troop bays (3108), the first from vehicle slot 1, the second from slot 2 and so on, and infantry of the others from
  the infantry slots the same way, starting over after slot 5 (3406). Squads by name come first, and their vehicles
  count against the bays. With no vehicle body researched, all are infantry.
- Vehicles are offered only for a design with troop bays, and the designer refuses a module or a choice that would
  give the ship more vehicle squads than troop bays; vehicles set on a ship whose bays were taken out come as infantry
  (3109). A troop module's choice is saved in its slot's hangar column of the `.design` file: empty for the Doctrine,
  else a troop design's name. A body's current design saved before the Doctrine (`*` and the troop type,
  `*Space Marine`) now follows the Doctrine (3403).
- The Armory's Troop Doctrine page, under its Troop Doctrine tab, sets the Doctrine (3405, 3411, 3418): the
  designs on the left with Troops and Vehicles tabs, the three automatic settings first, and on the Ships tab 5
  infantry slots and 5 vehicle slots, each a design or Balanced, Infantry or Vehicle automatic. They start Balanced,
  Infantry, Vehicle, Infantry, Vehicle. Infantry automatic takes the design strongest against soldiers, by its soft
  damage and how long it lasts; Vehicle automatic the one strongest against vehicles, by its hard damage through the
  armor of the enemy vehicles the empire's own fights met (3380), at peace by its hard damage alone; Balanced the one
  whose weaker side is strongest. The player's slots choose among every design the player can build that is not
  obsolete, the best loadouts with them; an AI's among its bodies, each in the design it builds for it (3188, 3413),
  and its slots stay as they start (3409).
- A change on the screen is a draft until Execute (3407, 3414). The Statistics panel gives the production cost of the
  refits, the ships and squads aboard that differ from the draft, and each ship design with its refits. Execute makes
  the draft the Doctrine and marks the squads aboard that differ for refit, below, matching each ship's squads to what
  its barracks give it now, each squad first to its own design and a squad left over refitting first within its body;
  a squad that matches again loses its old mark, and Execute stays lit while one differs without its mark or matches
  with one (3416). New ships follow the Doctrine executed;
  squads on planets are not refit by it. When research changes what an automatic slot picks, the squads aboard that
  differ are marked at once, with no quarter-stronger rule and no tenth at a time (3408). The Doctrine is saved with
  the empire (`Doctrine`: `Infantry`, `Vehicles`, `GarrisonInfantry`, `GarrisonVehicles`, `GarrisonVehiclePercent`).
- The Garrison tab holds one infantry slot and one vehicle slot, both Balanced automatic at first, and the vehicles'
  share, 0 to 100% in steps of 5%, 25% at first (3410, 3412). A planet with auto garrison trains the vehicle slot's
  design while one more keeps its vehicles at or under that share, else the infantry slot's, still stopping at the
  planet's room (3301), and trains nothing the empire cannot build (3417). On this tab the Statistics list the planets
  with auto garrison, each with its garrison size and the infantry and vehicles on it. Squads on planets are not refit
  automatically; the AI has no auto garrison, but its troop planner trains by the same share across its colonies (3923).
- A troop design that a barracks of one of the player's saved ship designs names, or of a design one of the
  player's ships is built to, or that a Doctrine slot holds, cannot be deleted; the Armory says which ship designs or
  slots hold it (3404).
- A refitted ship comes with new squads, at full strength, and they take over the levels of as many old squads, the
  most experienced, each to a squad of its own body while one is left; old squads left over take any free room, and
  the rest leave to rebase (3107). A station refitted in place does the same.
- A squad refits to another design from the Armory's Refit button, which works on a saved design the player can
  build (3126, 3142). Its popup lists the player's squads that can take the design, infantry for an infantry design
  and vehicles for a vehicle one, any body of the class, by troop type with a row per design under it, the squads
  already on the design with its gear left out, each with how many refit now and later and the cost (3136 B).
  Ticking marks the squads, and the mark is the squad's `RefitTo` in the save, a design's name or, for an automatic
  design, `*` and its troop type (3415); unticking a marked row clears it, and a squad that changes sides loses it
  (3137).
- A marked squad on a colony of its empire that trains squads (a building with `AllowInfantry`) with no enemy troops
  on it leaves the field for that colony's queue, where its refit goes ahead of the other items as a ship refit does;
  others keep the mark until they stand on such a colony (3131 A, 3134 B). The refit costs the price difference,
  never below 0, the old price counting half when the body changes, plus a tenth of the new price (3127 A, 3141).
  Done, the squad comes back on the colony in the new design with its level, at full strength, or launches to
  rebase with no room for it; cancelled, it comes back as it was, unmarked; a colony lost with it in the queue loses it,
  and a colony given away launches it as it was, unmarked, with the colony's other squads (3128 B, 3138-3140, 3144).
  The queue item holds the squad (`RefitTroop`) in the save.
- A ship carrying marked squads goes when it is idle: no orders of its own (idle, holding position or in orbit), not
  in combat, and outside fleets or in a fleet with no task. It flies to the safe colony that trains squads where
  their refits would be done soonest, counting the trip there and back, as a `RefitShipSquads` goal (saved). In orbit
  it hands them to the queue; refit, they board it again, or fly up to it in a shuttle if a fight has taken it away
  from the colony, and it returns to its fleet position or to where it left from. A fight does not end the trip;
  new orders do, and squads already refitting then stay on the colony. A busy ship goes once it is idle, and the
  popup counts its squads as later. A lone troop ship rebases to that colony, one with room, and lands its
  squad (3130, 3132 A, 3133 C, 3145 A-3147 A).
- A station or platform tethered to a colony that trains squads refits them through that colony's queue without
  moving, waiting while that colony has enemy troops; one elsewhere sends as many as the chosen colony has room
  for in shuttles to rebase there, and refit, they fly back to it (3153, 3154, 3156). A squad away from its ship or
  station for a refit names it (`RefitHome`, saved) until it boards any ship; one unmarked or landed on a colony that
  cannot train squads flies back unrefitted (3155), and one whose home is gone, no longer its empire's or full stays where
  it is.
- From the start of its trip until its squads are back, a ship or station holds their room (`OnSquadRefitTrip`,
  saved, worked out again each turn): the colony loads no other squads aboard, and it asks for no troops to
  resupply (3132 A).
- AI empires refit their squads on planets and aboard lone troop ships to the design they build for the squad's
  body, the automatic one or a premade design for the AI (3188); squads aboard their ships with barracks follow the
  Doctrine instead, above (3413). A squad qualifies when a fresh squad
  of that design, at the squad's level, has at least a quarter more squad strength than it, which takes a big jump in
  weapon, armor or shield (3129 A, 3157). The AI checks its squads when its automatic design
  changes (a new ground weapon, armor or gear piece or weapon tech, a new body, or another number of heavy teams against its
  enemies), as it checks its ships for refits when a tech arrives, and then each turn until
  no squad that could go qualifies: squads on colonies that do not train squads never count (3162), and a colony
  that starts training squads starts the check again (3295).
  Qualifying squads on its safe colonies (not quarantined and not in a likely war zone) that train squads with no
  enemy troops leave for the queue, which places them with the ship refits; idle ships, as above, take theirs to such
  a colony and hand them over only while it is safe, and a station refits at its colony only while that is safe
  (3135 B, 3159, 3160). At most a tenth of an empire's squads outside ships with barracks, at least one, are
  refitting at once, counting all those in the queues and those on their way (3158). Ships get that room first: a
  ship goes with all its qualifying squads, or with as many as the room holds when nothing else is refitting. The AI marks a squad only while it is on its way; a
  refit is priced by that design when it is queued and comes back in the design the AI builds when the refit is
  done. A squad refitting to come back to its colony still counts in its system's garrison, one from a ship
  or station does not, and refit items never fill a colony's room for two new troops in its queue (3161). Factions
  do not refit.

### Parked

- Aimed weapons (phase 4, step 6, 3270).

### Built in phase 6

- Boarding with squads of units (3186, designed by 3564-3577; infantry boarding, the internal defenses, the fight,
  the sickbays and the Intruders view are built, 3564-3577, 3579, 3580, 3582-3586). A badly wounded squad falling
  back, attackers to the staging area to launch and defenders to their combat buildings, at shares the player sets on
  the Troop Doctrine page's Resolve tab and the AI's personality sets, no wounded squad landing as an attacker, and
  squads healing aboard ships without a sickbay and 20 HP a turn on planets (3903, 3297, designed by 3588-3625,
  3627-3629,
  3631-3638, 3643-3645, 3650-3655; falling back on the field, the landing rule, healing and the Resolve tab are
  built). Premade troop designs for each race at its tech tiers (3581, designed by 3763-3766).
- Bombing on the field (3318, designed by 3681-3697, 3710-3714, 3720 and 3721; built: the bombs' rules, meteors and
  crashing ships, and what the player sees).
- Air defense in place of landing injuries (3525, 3529, designed by 3698-3709, 3715-3719, 3722-3740 and 3742-3761;
  built: the rule, the tooltips, the AI and what the player sees).
- Squad strength by reference fights, which the automatic design picks by, and combat buildings' too, with a unit
  walking into range firing in the same step (3767-3773; built).
- The AI-only galaxy probe (2969 A, 3532), with the AI's ship-technology check (3335 B) and the AI's balance notes from
  phase 5 (3557): from it the AI gathers invasion troops by their squads' real strength (3928), scores its combat
  buildings whole again (3929) and pays upkeep for the Ion Cannon (3930); what it left to weigh waits until after the
  release prep (3941).
- The Codex and tooltips for phases 4, 5 and 6 (3292, 3339).

## Decided

The decision log, in order. Later decisions revise earlier ones, and most say which; the notes in brackets were added
later. [Current state, for mods](#current-state-for-mods) gives the result.

| # | Decision |
|---|---|
| 2815 A | Saturn release. Built on its own branch; `main` keeps the Jupiter patches and is merged into it regularly. When Saturn ships, Jupiter moves to a `jupiter-1.60` branch for hotfixes, as Mars did with `mars-1.51`. |
| 2816 B | Every tile must be entered by an attacking troop. A taken tile stays taken after the troops leave, until an enemy troop enters it. A troop may move on only when its own tile has no fight, and it moves one tile per turn. |
| 2817 B | Only combat buildings fight, as now, but with real weapons, effects and sounds. |
| 2818 A | The zoomed view draws each troop's existing animated sprite small, as 5-10 soldiers. No new art. Revised by 2868 A: the view shows the squad's real units, not soldiers acting out a troop-level result. |
| 2819 A | When the attacker's last troop on the planet is gone, every tile it took returns to the owner at once. |
| 2820 A | With two or more invading empires, the planet changes hands when every tile is held by invaders allied with each other. It goes to the one holding the most tiles; on a tie, to the one that landed first. |
| 2821 A | Bombs land only on tiles the bomber and its allies do not hold. A hit still prefers tiles with enemy troops or combat buildings. The bomber's own troops are never hit. |
| 2822 A | A taken tile has no other effect on the colony in Saturn: its buildings keep working for the owner. Only the tile color and the win rule change. |
| 2823 A | Troop design (armor, equipment, troop techs) is phase 4 of Saturn, so the mods add the troop techs in the same release. Phases 1-3 do not depend on it, so it can slip to a Saturn patch without holding up the release. Adjusted by 2874 A; revised by 2892: phase 4 ships in Saturn. |
| 2868 A | Each unit fires its own weapon at one enemy unit. Armor cuts the damage, a unit at 0 HP dies, and the squad is gone when its last unit dies. The zoomed view shows the real units and what actually happens. |
| 2869 A | The troop designer gives one loadout to all of a squad's units: a squad commits to a role, and the player counters by sending the right mix of squads. The data is per unit, so a mod or premade troop can mix loadouts. Revised by 2920 B. [2920 B was in turn replaced by fireteams, 3088-3092.] |
| 2870 C | A unit's speed only sets how fast it moves in the zoomed view. Squads still move one tile per turn (2816 B). Revised by 2878: speed sets how fast a unit gets within its weapon's range, so it changes the fight. |
| 2871 A | Armor is taken off each hit's damage. A hit no stronger than the armor does nothing unless it is a critical hit (2879). |
| 2872 A | Healing heals the wounded units first, then brings dead units back one at a time, free, at today's rate. Healing at colonies and aboard ships carries over. |
| 2873 A | A troop with no unit data becomes identical units with HP of Strength divided by its unit count, so every mod works on day one. There is no soft or hard attack: combat works more like space combat. The weapon part was dropped: no weapon is made from the old numbers (2917 A, 2918 A). |
| 2874 A | Units and premade loadouts are in phase 1, since the new combat is built on them. Only the player's troop designer and the equipment list stay in phase 4. |
| 2875 A | When a squad-size tech is researched, every squad the empire has gets the new empty slot at once, filled by healing like a dead unit. Dropped by 3028: there are no squad-size techs. |
| 2876 A | Each troop type sets its unit count in its XML, 5 when left out. Antlion, Wyvern, Spider Tank and Ancient Assault Drone have 3; Skeleton and all infantry have 5. Infantry went to 10 with 3027. [Now squads have `Soldiers` 20 / 4 / 8, balanced as `UnitCount` 10 / 3 units: 3073, 3078, 3087, 3089, 3105.] |
| 2877 A | A squad-size tech names the troop class it applies to, such as "+1 unit for Infantry". The Spider Tank's XML class moves from Infantry to Armor. Event creatures belong to a faction that never researches. Dropped by 3028, the class move with it. |
| 2878 | Units have positions on their tile and fire only when their target is within their weapon's range; speed sets how fast a unit gets there. The fight runs this way on every fighting tile, watched or not, and the zoomed view draws the real positions. |
| 2879 A | Each weapon has its own critical chance, and a critical hit ignores armor. Targeting gear and techs can raise it. Every fight ends, since any weapon can crit. |
| 2880 A | Ground weapons are written in the existing weapon XML with a ground tag, so weapon tech bonuses, projectile art and sounds come with them. The ground fight reads only the fields it needs. |
| 2881 | Units fight only on their own tile. Nothing fires into another tile; a squad fights an enemy by entering its tile. |
| 2882 A | An attacking squad may enter a combat building's tile. The building stands in the middle of the tile and fires at units within its weapon's range; the tile can be taken once the building is destroyed and no defender is left. [The building stands near the owner's edge since 3086.] |
| 2883 A | The zoomed tile is drawn 2.5D side-on: across the tile is left to right, depth is up and down, units are drawn back to front and smaller further back. Each unit's weapon is drawn on it, aimed at its target, RimWorld-like; the troop art changes for that (2887). |
| 2892 | Saturn ships with the whole ground combat change, all four phases: the player's troop designer, the equipment list and the troop techs included. |
| 2893 A | While Saturn is built, Jupiter gets bug fixes only; AI kept fleets and new Jupiter features wait. |
| 2895 | Troops are built like ships. The troop type XML is the body (art, unit count, each unit's HP, armor and speed), as a hull is. Each ground weapon has its own XML file, as ship weapons do. A troop design file names the troop type and its units' weapons (later equipment), as a ship design names a hull and modules. A design is a template: the empire's bonuses (weapon techs, troop strength bonus, level) are applied to the troop built from it, never written into the files. |
| 2894 A | Each level adds 5% to every unit's max HP and weapon damage, and raises its weapons' critical chance (starting at +1 point per level, tuned with the probe). Today's +1 strength per level and +1 range from level 5 go. |
| 2896 B | Ground weapons live in a new GroundWeapons folder, in the weapon XML format and loaded by the same code; their ground tag lets techs give them bonuses. |
| 2898 A | Every tile is a field 100 units wide, from the attackers' side to the defenders', and 60 deep. Weapon range, unit speed (units per second) and unit positions are in these units, never pixels; the zoomed view scales the field to its size on screen. A troop with no unit data gets a range of 40 times its old `Range`. [200 x 120 since 3031 B.] |
| 2897 A | Troop design files are plain text like ship `.design` files: `Version`, `Name`, `Troop` (the troop type) and `Weapons` (one weapon for every unit, or a list that fills the units in order, the last repeating). The phase 4 designer saves the player's troop designs the same way. [Version 4 lists one entry per fireteam: 3089-3099.] |
| 2884 B | To start with, the zoomed tile's background is the tile's own piece of the planet picture, blown up. A small grid in a corner shows which tile is open. The view may grow past half the screen. |
| 2885 C | A combat building's XML can name a larger picture for the zoomed tile, possibly an upscale of its icon; without one, its 64 px icon is drawn on a dark pad with a shadow. |
| 2887 A | A troop's XML can name body frames without the weapon and the point where the hand is. The weapon's picture comes with its ground weapon and is drawn at the hand, aimed at the target, with a muzzle flash and a kick when it fires; a tank's turret can be its weapon. Troops without the new art, and creatures that fight without weapons, are drawn as today with their attack frames. [Amended by 3326: no troop shows attack frames; one without the new art shows its idle frames as it fires.] |
| 2899 | The experience level tooltip (2138) says each level adds 5% to the troop's base attack values and its maximum strength, in place of 1 to its maximum strength. |
| 2900 A | Step 1's review nits were all fixed: the attack values use the same 5% level bonus, the troop panel and orbit list read wounded troops and strength from the units, a troop loaded from XML gets its Strength from its units, and the tests wound troops through their units. |
| 2901 B | Saturn saves are version 30, leaving 22-29 free so a Jupiter hotfix that bumps the save version never collides with Saturn. |
| 2902 | Troop techs are part of the current tech tree, not a tree of their own: an empire that researches lasers also gets a laser rifle. The AI gets its troop gear through the research it already does; phase 4 adds an AI step for picking troop designs from what it has unlocked. |
| 2903 B | A combat building keeps its one space weapon and gets several slots for ground weapons; its XML sets how many. Each slot fires on its own, at its own target. |
| 2904 | The player picks a ground weapon for each slot number (slot 1, slot 2, slot 3), once, for all the empire's buildings. A building with one slot fires the slot 1 weapon, a building with two fires slots 1 and 2, and so on. The empire's weapon techs apply to them (2880 A). |
| 2905 A | Any ground weapon the empire has unlocked fits a building slot: the same list as the troop designer. [Replaced by 3113: vehicle weapons only.] |
| 2906 A | A slot the player has not picked takes the empire's strongest unlocked ground weapon, by a rule the AI also uses for its own picks. This is how buildings fight in phases 1-3 and in a new game, so ground weapons get their tech link in phase 1 step 2. [At war the AI's and Automatic's picks follow 3114 and 3115.] |
| 2907 A | A building whose XML sets no slot count has one slot. |
| 2908 A | A tech unlocks ground weapons through a `GroundWeaponsUnlocked` list in its XML, like the modules, buildings and troops it unlocks. A merged federation gets its members' unlocked ground weapons, as it does troops. |
| 2909 B | Phase 1 gives every vanilla troop its own ground weapon, with today's numbers converted, and adds ground weapons along the ship weapon techs (a laser rifle with the laser techs, plasma weapons with the plasma techs), so research makes buildings stronger from phase 1. The list and its numbers are approved from a sheet before they go in. Each ground weapon has its own projectiles and effects, as space weapons do. |
| 2910 A | The strongest weapon (2906 A) is the one with the most damage per second after hit chance, with the empire's weapon techs, against a unit with no armor. |
| 2911 | Troop designs are `TroopDesigns/<name>.troop`. A unit's default speed is 10 field units per second. The fallback weapon fires every 10 s, as troops attack today, with a 5% critical chance. (No fallback weapon is made after 2917 A and 2918 A.) Speed and critical chance are tuned with the probe in step 6. |
| 2912 | The weapon sheet under [Vanilla ground weapons](#vanilla-ground-weapons) is approved as it stands. |
| 2913 | A building with no attack, such as a shield, has no ground weapon slots. |
| 2914 A | The Kulrathi Swordsbear carries the Kulrathi rifle, with the bear's own attack sound and the same numbers as the other race rifles. |
| 2915 B | Unlocking a ground weapon does not change what kind of tech it is, so AI research stays as it is until phase 4's AI step. |
| 2916 A | A race's own ground weapons unlock for an empire that gains that race's content (conquest, a stolen or traded tech), as its ship modules do. |
| 2917 A | No ground weapon is made in code from a troop's or building's old numbers; default weapons are XML files (Gilad). A troop's weapons are named in its premade troop design, never in the troop XML, which is the body (2895). A troop type with no premade design is left out at load, with a warning, so a mod's troops need designs and ground weapons to fight on Saturn. |
| 2918 A | A combat building's XML names its default ground weapon, which its slots fire while the owner has unlocked none: a pre-warp empire before Colonization, a faction, a building with no owner. Every vanilla combat building names the Autocannon, so a building fires the same for everyone at the start. [Since 3507 the Autocannon comes with Armor, so buildings fire this default until their owner unlocks a weapon they can take. Amended by 3516: the default is the Basic Cannon, which no technology unlocks.] |
| 2919 A | Each unit has its own armor, equipment and weapon slot (Gilad). A unit's armor is its body's (0.75 for tanks and drones) plus the piece in its armor slot; the armor slot stays empty until phase 4's armor list. Armor and equipment pieces are unlocked by techs, as ground weapons are (Gilad). [Per fireteam since 3090.] |
| 2920 B | The troop designer sets each unit's slots on their own, with a way to copy one unit to the rest, so a squad can mix rifles with a heavy weapon. Revises 2869 A. [Replaced by 3071, then by fireteams, 3088-3092.] |
| 2921 A | Ground weapons and troop designs always load alongside vanilla, also in a mod that turns off vanilla weapons; a mod replaces one by giving its file the same name. [Revised by 4088: unless the mod sets `UseVanillaGround: false`.] |
| 2922 A | A combat building's tile takes up to two squads of different empires, like any tile, so a defender can stand with its building. Landing never picks a combat building's tile. |
| 2923 B | A unit fires at a random enemy unit or building on its tile, and keeps it as its target until it dies. |
| 2924 A | A shot hits or misses the moment it is fired. Its flight is drawn in phase 3 and changes nothing, so the fight has no projectile speed. |
| 2925 A | A combat building has armor 0.75, as today's hard targets get. |
| 2926 A | A bomb rolls for each unit on its tile: 50% less 4 per level, a quarter of that for the bomber's own units. A hit unit takes the bomb's troop damage divided by its squad's unit count, less its armor. [Revised by 2944 A and 2980 A; replaced by 3682: no roll, the whole damage.] |
| 2927 A | In step 3 the troop panels on the colony and combat screens show the squad's weapon, its damage per second, armor and units in place of Soft Attack, Hard Attack and Range. |
| 2933 A | A squad cannot leave a tile with a fight; it fights to the end. |
| 2934 A | Range technologies do not apply to ground weapons: each keeps the range in its file. Damage technologies do apply. |
| 2935 | Ground combat is automated: the player gives troops no orders on the ground, neither moves nor attacks (Gilad, for now). The player still lands troops from orbit, chooses where they land, and launches them back. |
| 2933 A, launching | A squad in a fight cannot launch to orbit either, the AI's included, even in a forced launch. |
| 2938 B | A planet with a ground fight on it cannot be given away: like a threatened colony it leaves the diplomacy colony list, and the AI does not offer it, until the fight ends. |
| 2939 A | In a deal that makes peace, a planet whose only ground fight is with the other party of that deal can be offered or demanded: the peace is signed first and ends that fight before the planet changes hands. |
| 2940 A | One move per turn: each planet has a ground turn, `TurnTimer` seconds long. At each one, every troop not in a fight moves one tile, all in the same pass; a troop that landed or moved this turn waits for the next one to move or launch. The per-troop move timer, `MoveTimerBase`, `MaxStoredActions` and the veterans' faster moves go. |
| 2941 A | A troop takes a tile only from an empire it is at war with. Entering a tile its own side holds changes nothing, and the owner's ally retakes a tile for the owner. |
| 2942 A | Invaders at peace with each other count as one side for the win, as allied invaders do: the planet goes to the one holding the most tiles (tie: first landed), and the other's troops launch. Extends 2820 A. |
| 2943 A | A taken tile returns to the owner at once when its holder has no troop left on the planet or is no longer at war with the owner, per empire, even while its allies still fight there. Settles 2819 A with several invaders. |
| 2944 A | A bomb hits only the troops of empires at war with the bomber: its own, its allies' and those at peace with it are spared. Replaces 2926 A's quarter chance for the bomber's own units. |
| 2945 A | Only landing blocks launching: a troop that landed this turn waits for the next turn to launch, but a troop that moved can launch at any time outside a fight. Otherwise a sweeping troop, which moves every turn, could never launch. Revises 2940 A. |
| 2946 A | The fewest troops the AI brings to an invasion, and asks for again while its troops sweep, is four squads of its strongest troop, in place of a flat 40 strength: still four squads once troops grow stronger, about 47 s to sweep an empty planet. |
| 2947 A | Where troops land when enemies are present (the AI, Land All and invasion orders; not a tile the player picks): a tile its side does not hold with no enemy on it scores highest, since landing takes it at once. Today's other terms stay: next to its own troops (so troops still land next to each other when they can, Gilad), next to enemy troops, next to a stronger enemy building it would step into, next to shields and anti-troop buildings. The stale -1 next to any building with ground weapons goes. |
| 2948 A | A landing tile scores -1 next to an enemy combat building only when the building fires and is stronger than the troop; one with no ground weapons cannot hurt it, so stepping into it is safe. Clarifies 2947 A. |
| 2949 A | The invasion floor is exactly four squads of the strongest troop, so a race with weaker troops asks less than today's 40; a defended planet still asks by its defenders' strength. |
| 2950 A | While its troops sweep, an invasion fleet whose troops are all down asks for another four squads for the same planet each time, as today's 40, without subtracting the troops already there. |
| 2951 A | Step 6 runs in this order: the leftover fixes, then a sheet of measured fights and the tuning Gilad approves from it, then one AI-only galaxy probe on the tuned numbers, then the Codex and tooltips, written from the final numbers. |
| 2952 A | Each ground weapon XML names a text id for its display name; the 30 vanilla weapons get English names at 7310-7339. A weapon without one, such as a mod's, shows its id. |
| 2953 A | On a tile, the squads take turns acting first, swapping every tick, so exact ties even out with no extra random rolls. |
| 2954 A | The ground combat texts no code uses (2207, 231, 232, 233, 1965, 2218, 2219) are deleted, once no code, test or mod is found using them. |
| 2955 B | The galaxy probe plays 10 galaxies x 1,500 turns (5 AIs, Brutal, the same galaxies on both sides), Jupiter `main` cc328667f against phase 1, with invasion measures added. Gilad changed it from A (20 galaxies). |
| 2956 | A ground weapon has a projectile speed, and the time its shot takes to reach the target is worked out from that speed and the target's position (Gilad). Revises 2924 A. |
| 2957 A | A ground weapon's speed is the `ProjectileSpeed` in its XML, in field units per second; a weapon without one lands at once (melee, and mods' weapons until they add one). Speed technologies do not apply, as range technologies do not (2934 A). |
| 2958 A | A shot's flight time is the distance to its target when it is fired, divided by its speed; the target moving afterwards does not change when it lands. |
| 2959 A | A shot's hit and critical rolls are made when it is fired; its damage lands when it arrives. |
| 2960 A | A shot whose target died before it arrives is wasted. |
| 2961 A | Shots in flight are saved with their tile, so a loaded fight carries on exactly where it was. |
| 2962 A | Vanilla ground weapon speeds, in field units per second: melee and lasers none (at once); photon, polaron and the Remnant Pulse Cannon 300; race rifles 200; rail and magrail rifles 400; hypervelocity rifle and cannon 600; Autocannon and Spider Tank Cannon 150; Mass Driver 250; Plasma Thrower 40; Plasma Cannon 50; Kulrathi Grenade Launcher 40; Rocket Launcher 30. Speeds and fire delays are defaults for now, tweaked later (Gilad). [The Kulrathi Grenade Launcher was deleted with its troop by 3104; the Rocket Launcher's shots fly at 50 since 4054.] |
| 2963 | A soldier starts with 20 HP, and rifles and other ground weapons fire faster; the fire rates are then balanced (Gilad, from the fight sheet: with 2 HP soldiers one rifle hit kills, so levels, traits and techs worked in steps and damage techs did nothing against infantry). |
| 2964 | Heavy weapons fire at buildings when they can; each weapon may name a target priority in its XML (Gilad, from the fight sheet: buildings with several slots cost far more squads than today). |
| 2965 A | The critical chance per level stays +1 point; checked again after the rescale. |
| 2966 A | A troop's strength (what the AI's estimates, troop counts, ships' troop strength and the screens use) becomes a combat rating, separate from HP: from its living units' HP and their weapons' damage per second, with level and techs, scaled so a fresh level-0 Space Marines squad with the Terran Rifle is 10 as today [20 since 3098], falling as units are hurt or die. Better weapons raise it (Gilad). Weapons, bombs, landing injuries and healing act on the soldiers' HP. Revises step 1's "Strength is the total HP". |
| 2967 A | Every ground weapon fires 10 times as often (a rifle every second), with the same damage per shot and armor, so fights last about as long as measured; combat buildings get 10 times their Strength as ground HP. Fire rates are then balanced weapon by weapon. A slow-weapon warning means over 5 s to cross the field, and the combat screen limits its shot sounds. Gilad sees ground fights more like space battles: machine guns, rockets. [Amended by 3388: every shot sounds its fire cue.] |
| 2968 A | A weapon's XML may set `GroundTarget`: `Buildings` fires at an enemy combat building on its tile while one stands, else at units; `Units` fires at units while any are on the tile, then at the building; left out picks at random (2923 B). Vanilla: cannons and launchers `Buildings`, rifles and the Plasma Thrower `Units`, melee left out. Buildings' own weapons fire at units. |
| 2969 A | The galaxy probe leaves phase 1 and runs once the troop balance settles, after phase 4. Phase 1 ends with the rescale, the fight sheet measured again for Gilad's approval, then the Codex. Replaces 2955 B. [Amended by 3532: in phase 6, once bombing and air defense are in.] |
| 2970 A | The weapons are balanced to targets, then shown on a weapon sheet for Gilad's approval: equal squads about 30 s and even; each rifle tier beats the one before about 65-75% of the time; a Bunker costs about 3 Space Marines squads with the Autocannon (today 2.8) and buildings with several slots within about 20% of today's counts; late building weapons make buildings at most about 1.5 times harder; rifles fire often for low damage, like machine guns, and cannons and rockets fire slowly for high damage and break buildings and armor. |
| 2971 B | Troop strength bonuses (race traits, Genetic Manipulation, artifacts, troop strength techs) raise the units' HP only, so the rating rises by about the square root; their tooltips say HP. |
| 2972 A | The rebalanced weapon sheet and building changes are approved as measured (see Fight sheet, "Rebalanced for 2970 A"): rifles fire every 1-1.5 s for 2-3.4 damage, cannons and rockets every 4-6 s for 10-19, the Autocannon every 2.6 s for 5; slots Capital City 3, Planet Fortification 3, MegaCity 2, Gun Emplacement 3; ground armor Underhive Smugglers 1.0, Ion Cannon 1.1, Outpost 1.25. |
| 2973 A | A building slot's default pick (2906 A, 2910 A) only considers weapons not set to fire at units first: cannons, launchers and heavy weapons, never rifles or the Plasma Thrower. The player's own picks in phase 4 stay free (2905 A). |
| 2974 A | A building's ground weapons reach anywhere on its tile: buildings are static and overlook their tile, so the range in a weapon's XML only limits troops. Long-range attackers can no longer stand out of a building's reach, and a short-range cannon (the Plasma Cannon) still defends. Building costs are measured again against 2970 A's targets. |
| 2975 A | Weapons miss more at longer range (Gilad): a weapon hits at its full chance out to half its range, then the chance falls evenly to half of it at its full range. A weapon's XML can set its own falloff (guided rockets none, for example). A building firing beyond its XML range (2974 A) keeps falling, to no less than a quarter of its chance. [Revised by 3101: GroundEffectiveRange and GroundMaxRange replace the half-range rule and GroundHitFalloff.] |
| 2976 A | Once in range, a unit keeps closing in at half its speed until it reaches its full-chance distance (half its range), firing whenever its weapon is ready (Gilad: half speed). Melee units are unaffected. [To the effective range since 3101; at full speed since 3254.] |
| 2977 A | A building's default pick judges "strongest" (2910 A) by damage per second after hit chance at 30 units from it, half the tile's depth, where attackers end up after closing in (2976 A): the falloff counts, so a short-range weapon such as the Plasma Cannon, or a melee weapon, ranks below longer-range cannons. |
| 2978 A | After a Jupiter fixes PR merges, `saturn-1.70` moves forward to `main` while it has no commits of its own (2026-12-13: cc328667f to 8a0344e73, PR #587); the phase 1 branch takes `main` once, just before phase 1 merges into `saturn-1.70`. |
| 2980 A | A bomb's share of damage for each unit becomes HP (10 for each point of the bomb's troop damage) before the unit's armor comes off, so armor counts the same against bombs as against shots. The whole bombing process is reviewed once the feature is complete (Gilad, 2026-12-13). [Replaced by 3682 and 3688: a unit in a burst takes the bomb's whole damage, in HP.] |
| 2981 A | Boarding keeps using the squad's strength rating (2966 A), so a squad's weapons count there too and a wounded squad keeps more of its strength than its HP alone. Boarding is reworked once the feature is complete (Gilad, 2026-12-13). [Replaced by 3565 in phase 6.] |
| 2982 A | Before the phase 1 PR: 2980 A, the third-party troop test that mixed HP and strength, and the text leftovers (1966 deleted, tooltip 7305, Codex 100130). The review's other findings wait for later (see Phase 1, the PR review's leftovers). |
| 2984 | A tile with an active fight pulses its tint (2985 A) on the combat screen (Gilad, 2026-12-13). |
| 2985 A | Once a ground battle starts on a planet, every tile on the combat screen is tinted in the color of the empire that holds it: the owner's tiles in the owner's color, taken tiles in the taker's. |
| 2986 B | The tint shows on the combat screen only, not on the colony screen. |
| 2987 | Weapon effects show only in the zoomed tile view (phase 3), buildings' included; phase 2 adds none to the combat screen. |
| 2988 | Until the troop design phase draws new tech and weapon icons, a ground weapon on the research screen shows the soldier icon of its race. [Amended by 3196: its picture once it has one.] |
| 2989 A | The tech popup gives a ground weapon's damage per shot, how often it fires, its range, and whether it aims at troops or buildings first. [Amended by 3873: the research screen gives a description, not numbers.] |
| 2990 A | Phase 2 starts with phase 1's leftovers: the combat screen's per-frame waste, the building weapon pick cached per empire, the Send Troops buttons refreshed, load checks on ground weapons (a troop whose design names no existing weapon is left out), the Bunker's CombatStrength 50 to 40, and the troop panel showing the building when the building is clicked. The Soft/Hard troop picks wait for phase 4, the translations for the release. |
| 2995 A | Until phase 3's tile view, the combat screen keeps today's shot sounds, small explosions and troop attack frames. [The attack frames ended with 3326.] |
| 2997 A | A fight's pulse runs from 80 to 160 (of 255) once a second, in real time, so it keeps pulsing while the game is paused. |
| 2998 | The tints sit between the white grid lines, which stay untinted. A tile with a fight keeps a steady frame in the owner's color, and its inner square pulses in the invading empire's color (2997 A); the frame does not flash (Gilad, 2026-12-13). Revises 2984. |
| 2999 A | Fights the owner is not a side of (on a planet nobody owns, or the owner's ally against an empire at peace with the owner) get no tint or frame; the squads' attack frames and hits still show them. |
| 3000 | The fight frame in the owner's color is fully solid (Gilad, 2026-12-13). |
| 3001 A | A left click on a tile with a fight opens the zoomed view; the click still selects the squad or building under it for the left panel. Escape, the close button in its corner or a right click closes it, and only then do they close the combat screen. A fighting tile clicked on the view's small grid opens in its place. While a squad is dragged from the In Orbit list the view hides, so it can be dropped on any tile. [Replaced by 3271, 3310 and 3315: no tile view, and a squad lands by a double click on the In Orbit list, not by dragging.] |
| 3002 B | The view takes all the room right of the side panels and the In Orbit list, its bottom on the grid's: 1200 px wide at 1680 x 1050, about 11.3 px for each field unit. It covers most of the grid; the small grid shows the other tiles. [Replaced by 3299 and 3311: the field over the whole screen.] |
| 3003 B | The zoomed ground is flat: the tile's piece of the planet picture blown up unsquashed, cropped at its top and bottom to the field's 5:3. The ground around the field, the neighbors' edges, shows dimmed. |
| 3004 A | When the open tile's fight ends, the view stays open on the survivors until it is closed; the field's outline shows who holds the tile. |
| 3005 | W, A, S and D move the open view to the next tile in that direction, any tile, with a fight or not; at the grid's edge it stays (Gilad, 2026-12-13). The arrow keys do the same, as the game pairs them with W, A, S and D. |
| 3006 | B: a click on any tile in the open view's small grid opens it, with a fight or not, to match W, A, S and D; a click on the large grid still opens only a fighting tile (3001 A) (Gilad, 2026-12-13). |
| 3007 B | In the zoomed view a unit's 128 px troop frame is drawn 15 field units tall, so a Space Marine at the front is about 82 px tall at 1680 x 1050 (Gilad, 2026-12-13). |
| 3008 A | Units are drawn the same size at every depth; back to front, but not smaller further back. This replaces the "smaller further back" part of 2883 A, as the ground is the flat planet picture seen from above (Gilad, 2026-12-13). |
| 3009 B | Each unit has a health bar under it in its empire's color, which tells the sides apart and shows how hurt the unit is; no glow (Gilad, 2026-12-13). |
| 3010 B | A troop's XML can give it a `UnitDrawSize`, 1 when left out, read from the troop's template. The Ancient Assault Drone, the Antlion and the Wyvern, 3 to a squad like the Spider Tank, get 1.5; the Spider Tank's art already fills its frame (Gilad, 2026-12-13). |
| 3011 A | The small grid stays where step 1 put it, over the field's back-left corner (Gilad, 2026-12-13). |
| 3012 B | A tile holds two squads at most, and a second squad comes onto it only to fight the first: never a squad of the same empire, an ally's, or one at peace with it (`PlanetGridSquare.CanEnter`). Before, only the same empire was refused, so the player could drag a squad onto an ally's garrisoned tile (Gilad, 2026-12-13). |
| 3013 B | Distances to and from a combat building are measured from its edge, 8 field units from the middle (`TileFight.BuildingRadius`), so units close in on it only as far as its edge; the zoomed view's pad is drawn at that size (Gilad, 2026-12-13). |
| 3014 A | A building still judges its weapons (2977 A) by how they hit 30 units from it, now from its edge (38 from the middle) since 3013 B (Gilad, 2026-12-13). |
| 3015 | Squads already on a tile when its fight starts (an invader walking into a garrison, or a declaration of war) each start at a random spot close to the middle, within 15 field units (`TileFight.StartSpread`), and on a combat building's tile not on the building: at least 10 units out, its edge plus 2 (Gilad's own pick, 2026-12-13). The zoomed view scatters a squad on a tile without a fight the same way, at fixed spots. [Since 3086 the owner's squad on a combat building's tile starts in front of the building, near the owner's edge.] |
| 3016 B | A projectile in the zoomed view is drawn 4 field units long, times its weapon's XML `Scale` (Gilad, 2026-12-14). |
| 3017 B | A missed shot lands on the ground beside its target with a puff of dust (Gilad, 2026-12-14). |
| 3018 | A killed unit tips over backward and its body lies there until the tile's fight is over, then fades. A troop's XML can name the body's picture (`UnitBodyPicture`); until there is art, the tipped-over frame lies there (Gilad, 2026-12-14). [Amended by 3278: it tips over in 0.2 s; by 3279: a vehicle shows its wreck at once; by 3280: a list of pictures, `UnitBodyPictures`.] |
| 3019 B | On the open tile the fire sound plays when the shot leaves, and a hit plays the weapon's own impact sound (`DieCue`); other tiles keep the old sounds on landing (Gilad, 2026-12-14). [Amended by 3382: a miss makes no sound.] |
| 3020 C+ | Fire and smoke: a destroyed combat building burns until the fight ends; critical hits and kills leave a small fire; flamers set the ground alight where they land; every explosion leaves fire and smoke for several seconds. Effects use the particle system (Gilad, 2026-12-14). [Amended by 3283: a vehicle's wreck burns, then smokes until the fight ends; by 3284: a shot that kills a vehicle leaves no fire, its wreck's fire takes its place.] |
| 3021 | Units are drawn at 0.3 of 3007 B: a 128 px troop frame is 4.5 field units tall (a Space Marine about 25 px at 1680 x 1050), so the field feels bigger; the chest height shots fly at and the health bar shrink with them. Seen in game (Gilad, 2026-12-14). |
| 3022 | Units are drawn at 0.75 of 3021: a 128 px troop frame is 3.375 field units tall; the chest height shots fly at and the health bar shrink with them (Gilad, 2026-12-14). |
| 3023 | Every troop moves at half its speed: the default `UnitSpeed` is 5 field units per second (was 10, see 2911), and the vanilla troops that set their own are halved (Antlion 7.5, Wyvern 9, Vulfar Alpha 6, Ancient Assault Drone 4, Skeleton 4, Spider Tank 3.5) (Gilad, 2026-12-14). [The Vulfar Alpha was deleted by 3104.] |
| 3024 B | The seven ranged ground weapons with no impact sound (Autocannon, Heavy Laser, Laser Rifle, Polaron Cannon and Rifle, Plasma Cannon and Thrower) get `sd_weapon_impact_explode_01` as their `DieCue`; melee weapons keep the generic troop hit (Gilad, 2026-12-14). [Amended by 4053: the Laser and Polaron Rifles' is `energy_light_1`.] |
| 3025 B | A critical hit or a kill plays the weapon's own impact sound like any hit, and the `Explo1` explosion too when the weapon is one that explodes (cannons, rockets) (Gilad, 2026-12-14). |
| 3026 B | The ground fight reads `SalvoCount`, `SalvoDuration` and `ProjectileCount`: a weapon fires its whole salvo over the salvo's duration each time it is ready, each shot rolling its own hit, and the damage ratings (troop strength, the tech popup, the AI's and buildings' weapon picks) count every shot. No vanilla ground weapon sets them yet. Its own step after step 3 (Gilad, 2026-12-14). |
| 3027 | Infantry squads have 10 units: `UnitCount` is 10 when the troop XML leaves it out (was 5, 2876 A), so Space Marines, Skeletons and every racial infantry squad have 10. Vehicles and the large creatures keep the 3 their XML sets (Spider Tank, Ancient Assault Drone, Antlion, Wyvern). A unit's HP is the troop's Strength split across its units, so a squad keeps its total HP and each Space Marine has 10 HP (was 20) (Gilad, 2026-12-14). [Revised by 3089 and 3098: 20 soldiers, each with one unit's HP.] |
| 3028 | No technology changes a squad's unit count: there are no squad-size techs (drops 2875 A and 2877 A, and with them the Spider Tank's class move) (Gilad, 2026-12-14). |
| 3029 C | Weapons stay as they are with 3027: each unit still fires its own weapon, so a 10-unit infantry squad deals twice the damage of a 5-unit one with the same total HP. A fresh level-0 Space Marines squad rates 10 x sqrt(2), about 14.1 (was 10); infantry beats tanks, drones and buildings more easily, and fights with infantry end sooner. The duel figures in the vanilla ground weapons section are from 5-unit squads (Gilad, 2026-12-14). [A fresh Space Marines squad rates 20 since 3098.] |
| 3030 | While a tile is open in the zoomed view, the combat screen plays only that tile's fight: the other tiles' shots make no sound and no flash on the grid, and the open tile's own shots land only in the view. Bombs too: a bomb on another tile is neither heard nor shown, one on the open tile is heard. Other tiles' shots are not even queued for the screen, so they cannot crowd the open tile's out of the 64-shot queue (Gilad, 2026-12-14). [The queue holds 512 shots since phase 5 step 1b, for a whole planet's fight.] |
| 3031 B | The fight's field is 200 x 120 (was 100 x 60, 2898 A), drawn in the same room on screen, so a field unit takes half the pixels. Units keep their size on screen: the frame is 6.75 field units (was 3.375, 3022), and the health bar, chest height, the miss beside a target and the view's margins (6 at the sides, 16 above, 4 below) double with it. Everything else keeps its numbers, so on screen it halves: weapon ranges, speeds (a unit takes 40 s to cross), the scatter of squads that start near the middle (15), the building (radius 8), the quiet-tile scatter, projectiles and particle effects. A squad that joins a fight still enters at the field's edge, so it starts 100 from the middle (was 50): Space Marines arriving beside a combat building walk about 10 s under its fire before they can shoot back (was about 0.4 s). The building weapon pick distance stays 30 (3014 A) and the slow-shot load warning moves to 10 s to cross, the same 20 units a second (Gilad, 2026-12-14). |
| 3032 | Projectiles draw at half the size they had: with 3031 B their 4 field units times the weapon's Scale (3016 B) already are half on screen, so no further factor (Gilad, 2026-12-14, "for now"). |
| 3033 A | Strength used outside the tile fight stays as it is with 3029 C: infantry boarding gets about 41% stronger against a ship's mechanical defense, and the AI's least invasion force of 40 strength is 3 Marine squads instead of 4 (Gilad, 2026-12-14). |
| 3034 | Aimed weapons (phase 3 step 4, 2887 A) move to phase 4, after the troop designer: they need the new troop visuals, which come with the squad design. Phase 3 ends with salvos and its Codex and tooltips (Gilad, 2026-12-14). |
| 3035 | A combat building fires from every one of its weapon slots, as a ship fires all its weapons: a building with two slots uses both, each with its own cooldown, target and salvo. The fight already does this; by default every slot fires the empire's strongest pick (2973 A), and a different weapon per slot comes with the player's picks (2904, phase 4 step 4) (Gilad, 2026-12-14). |
| 3036 A | The zoomed view's small grid gets a tooltip, linked to the Ground Battle Codex entry: "The planet's tiles, with the open one framed in white. Click a tile to open it, or press W, A, S or D to move to the neighboring one. Escape or a right-click closes the view." No other tooltip for the view (Gilad, 2026-12-14). |
| 3037 C | The ground design screen opens from its own button on the universe screen's top bar, beside Shipyard, and from a button on the ship designer that jumps to it (Gilad, 2026-12-14). |
| 3038 A | One designer for every buildable troop body: its scroll list on the left groups the bodies, Infantry and Vehicles, as the ship designer groups hulls. Creatures (Antlion, Wyvern, Skeleton) come only from events and are not listed (Gilad, 2026-12-14). |
| 3039 | A vehicle body sets how many weapon mounts each of its units carries (a soldier carries one), and vehicles get their own armor and equipment pieces, apart from infantry's (Gilad, 2026-12-14; weapon size classes not chosen). [Since 3090 extra mounts fire the unit's one weapon again.] [Amended by 3218: weapon and gear slots replace mounts.] |
| 3040 A | The squad color is part of the troop design: every squad built from a design wears its color (Gilad, 2026-12-14). [Per fireteam from 3119; one per squad again with 3347.] |
| 3041 A | The player's troop and vehicle designs are saved in a Saved Troop Designs folder beside Saved Designs, shared by every game; the premade designs stay read-only in Content. A design is buildable once its body and all its gear are unlocked (Gilad, 2026-12-14). |
| 3042 A | A design's gear adds to its production cost: each weapon, armor and equipment piece has a cost, paid once for every unit carrying it, on top of the body's cost, as modules add to a hull (Gilad, 2026-12-14). |
| 3043 A | The designer comes before the equipment lists: weapon mounts work from the start, and the armor and equipment slots are shown but empty until step 1 fills them (Gilad, 2026-12-14). |
| 3044 B | The player marks one design per body as the default for automatic builds (the colony governor, events); a body with no default, and every AI empire, builds an automatic design: the strongest unlocked weapon on each mount and the best armor and gear, refreshed as research unlocks more (Gilad, 2026-12-14). [Refined by 3093 and 3100 A.] |
| 3045 A | The squad color recolors the troop's paint, as ship tint maps do: each troop type names its paint (a hue in its XML, or a mask picture), so for example the marine's red armor and the Kulrathi bear's gold plates take the color. Chosen from a sheet of paint, whole tint, outline and ring (Gilad, 2026-12-14). |
| 3046 | The squad color shows in the zoomed fight, on the combat screen's tile grid, and in the troop panels (combat screen, its In Orbit list, colony screen) (Gilad, 2026-12-14). |
| 3047 A | The ground design screen is laid out like the ship designer: the body list (Infantry, Vehicles) and the gear list (Weapons, Armor, Equipment tabs) on the left, the squad in the middle with the picked unit's slots under it and Copy to all units, and the squad's stats, its color with the Default for automatic builds box, and the building weapons panel on the right. Chosen from a sheet of three layouts (Gilad, 2026-12-14). [Revised by 3065 and 3092.] |
| 3048 A | Saved designs load from a Load screen, as ship designs do: a list filterable by body, with delete for the player's own; premade designs are listed but cannot be deleted (Gilad, 2026-12-14). |
| 3049 C | A design's color is picked from a row of swatches: the empire's own color first, then about 11 fixed colors (Gilad, 2026-12-14). [Original comes first by 3112; a swatch is dragged onto a team's card by 3120, and clicked to color the squad by 3347.] |
| 3050 B | A squad on one of its empire's colonies can refit to another design of the same body, paying the production cost difference, as ships refit (Gilad, 2026-12-14). |
| 3051 C | Every empire keeps an array of building weapon picks, one per slot number, saved with it. The AI fills its own with a mix: a weapon against buildings and armor (cannons, launchers), one against infantry (rifles, flamers), and the strongest overall, weighted by what its enemies field (more anti-armor against empires with many vehicles), and picks again when research unlocks better weapons (Gilad, 2026-12-14). [Settled by 3114; rifles no longer fit buildings by 3113.] |
| 3052 A | A design can be marked obsolete, as ship designs can: it leaves the colony build lists, and the Load screen still shows it (Gilad, 2026-12-14). |
| 3053 | Phase 4 runs in this order: the designer, squad colors, building weapons, refit, armor and equipment with vehicle gear and their techs, aimed weapons, and the Codex (Gilad, 2026-12-14). |
| 3054 A | Gear costs leave today's prices as they are: each body's cost drops by the cost of its premade design's gear, so every premade design costs what its troop costs today and only better gear costs more (Gilad, 2026-12-14). |
| 3055 C | The Spider Tank keeps one weapon mount until step 5's vehicle gear; a body's mount count is still read from its XML (Gilad, 2026-12-14). |
| 3056 A | A unit with more than one weapon mount fires each mount on its own cooldown, and each mount picks its own target by its weapon's aim (a cannon at buildings and vehicles, a machine gun at infantry), as building slots do; the unit walks toward its first mount's target. Built in step 1 (Gilad, 2026-12-14). [Replaced by 3090.] |
| 3057 A | Gear is about half of a premade design's price (for example a Space Marine body 45 and its rifles 45), so better gear costs about what it adds in strength; the cost of each ground weapon comes on a sheet for approval (Gilad, 2026-12-14). |
| 3058 | The colony screen's build list lists the troop designs the empire can build, as it lists ship designs, in place of today's troop types (Gilad, 2026-12-14). |
| 3059 A | Gear costs, per unit carrying the piece, from the price a squad's strength is worth next to ten Terran-rifle Marines at 90: a weapon costs 9 x (the square root of its damage per second over the Terran Rifle's 0.8, less 0.5), rounded to 0.5. Race rifles 4.5, Rail Rifle 5, Autocannon and Heavy Laser 5.5, Laser Rifle, Kulrathi Grenade Launcher, Magrail Rifle and Plasma Thrower 6, Photon Rifle 6.5, Hypervelocity Rifle, Spider Tank Cannon, Mass Driver and Polaron Rifle 7, Plasma Cannon 7.5, Vulfar Alpha Rifle, Rocket Launcher and Remnant Pulse Cannon 8, Photon Cannon 8.5, Hypervelocity Cannon 9.5, Polaron Cannon 11; the creatures' natural weapons 0. A vehicle's gear is only about a fifth of its price, so its upgrades are cheap; to be revisited in the balance pass (Gilad, 2026-12-14). [The Kulrathi Grenade Launcher and the Vulfar Alpha Rifle were deleted by 3104.] |
| 3060 A | The Ground Forces button always sits beside Shipyard on the top bar, and the gaps between the bar's button groups shrink from 40 to 20 px; at 1680 wide the Fleets button no longer fits and is left off the bar (its J key still works), at 1920 and wider every button fits. The button has no key of its own: every letter is taken. Chosen from a sheet of four (Gilad, 2026-12-14). |
| 3061 | Ground weapons come in classes, named by a GroundMount tag in each weapon's XML: Infantry, Vehicle or Both. An infantry body carries Infantry and Both weapons; a vehicle's first mount takes Vehicle and Both, its other mounts any weapon; building slots take any weapon; a weapon with no tag, as in mods, counts as Both. A body is a vehicle when its TargetType is Hard (Gilad, 2026-12-14, settling the weapon size classes 3039 left open). [Per-mount rule revised by 3082; Both and weapons with no tag removed by 3150.] |
| 3062 A | The split: every rifle, the Plasma Thrower, the Kulrathi Grenade Launcher and the Rocket Launcher are Infantry; the Autocannon, Heavy Laser, Mass Driver and every cannon are Vehicle; nothing is Both yet. The creature weapons are never listed in the designer (Gilad, 2026-12-14). [The Kulrathi Grenade Launcher was deleted by 3104.] |
| 3063 A | An extra weapon mount whose target is beyond its weapon's range picks again among the enemies within that range, by the weapon's aim, and keeps its target when nobody is in range; otherwise it could stay silent all fight while its strength counted in full (Gilad, 2026-12-14, from the review of 1a and 1a2). [Replaced by 3090.] |
| 3064 | On the research screen a vehicle-class ground weapon shows under the Spider Tank (the cheapest vehicle a tech unlocks), not the race's soldier, since soldiers cannot carry it; the Codex line says so (Gilad, 2026-12-14). [Amended by 3196: its picture once it has one.] |
| 3065 | The ground forces designer is laid out as the shipyard is: the gear list (Weapons, Armor, Equipment tabs) at the top left like the module list, with a Gear Stats panel below it that shows the pointed-at or picked gear's stats and a frame for its picture (none drawn yet); the body list at the top right like the hull list, with Squad Stats and Squad color below it (Gilad, 2026-12-14, after a first look in the game). |
| 3066 | The designer draws its troops and vehicles 1.5 times the size that fits their cell (Gilad, 2026-12-14). |
| 3067 | The troop designer is the Armory: that is its top bar button's name and the ship designer's button's (was Ground Forces) (Gilad, 2026-12-14). |
| 3068 A | The third gear tab is Gear (was Equipment), so the whole of what a unit carries is its loadout: the cost reads body + loadout, a unit's standard loadout, Copy to all units gives the unit's loadout, and the panel under the list is Item Stats [Active Item since 3124]. Chosen over keeping gear for both and over equipment for the whole (Gilad, 2026-12-14). |
| 3069 | The designer draws its troops and vehicles at half the size that fits their cell. Replaces 3066, which had them 1.5 times bigger by a misreading (Gilad, 2026-12-14). |
| 3070 | An item's picture shows beside it in the gear list, as the shipyard's module list shows each module's picture; the Item Stats panel has no picture frame. Amends 3065. Until there is art the list shows an empty frame (Gilad, 2026-12-14). |
| 3071 | Squad loadouts replace unit loadouts: a design gives its squad up to 3 weapons, 3 armor pieces and 3 gear pieces, each with a share of the squad. Replaces 2919 A (each unit's own slots), 2920 B (Copy to all units) and the per-unit design of 1a and 1b (Gilad, 2026-12-14). |
| 3072 | The tile fight is a squad fight, everything averaged: each side's squad is a line of its soldiers that starts at its own edge and moves toward the middle at the squad's average speed. Each weapon fires once its target is within its range, at its own rate times the living soldiers times its share (so in a mix every weapon keeps its own rate); others join as the lines close, and a squad stops at its shortest weapon range. The squad's HP is one pool (soldier HP times soldiers); a soldier falls for every soldier's worth of HP lost, and the fire drops with it. A hit lands on a soldier with a shield or a piece of armor with that piece's share as its chance. Which soldier fires and which is hit is random and only for the looks. Replaces the per-unit fight of phases 1 to 3 (Gilad, 2026-12-14). |
| 3073 | An infantry squad has 20 soldiers, for now (Gilad, 2026-12-14). |
| 3074 | Vehicles use the same 3 weapons, 3 armor and 3 gear by share; a vehicle body's weapon mounts multiply its fire. The player sets only the shares (Gilad, 2026-12-14). [Amended by 3218: weapon slots replace mounts.] |
| 3075 | In the Armory the player drags up to 3 items into a row's slots: one item takes 100%, two get a bar that divides the shares, three a triangle handle (a new UI control) (Gilad, 2026-12-14). |
| 3076 | Loadout shares snap to 5%, one soldier in 20, so the drawn line can show the right number of soldiers for each item once items have art (Gilad, 2026-12-14). |
| 3077 | In the squad fight a combat building stands behind its defenders and gives them fire support. Each weapon's aim still decides where its shots go: buildings-first weapons fire at the building while it stands, troops-first ones at the enemy squad; range to the building counts from its edge, and the building's slots fire at the enemy squad (Gilad, 2026-12-14). |
| 3078 | A vehicle squad has 4 vehicles (Gilad, 2026-12-14). |
| 3079 | Salvo weapons fire at their average rate in the squad fight; the view may still draw them in bursts (Gilad, 2026-12-14). |
| 3080 | Order of the rework: the design format and the Armory's loadout slots first, then the squad fight and the zoomed view, then 1c (build lists, defaults, automatic designs) (Gilad, 2026-12-14). |
| 3081 B | The Armory's loadout sits in three columns, Weapons, Armor and Gear, each with its 3 slots stacked and its bar or triangle under them. Chosen from a sheet of three layouts (Gilad, 2026-12-14). |
| 3082 | A vehicle's loadout takes only Vehicle weapons (and weapons without a class); its extra mounts only multiply its fire. An infantry squad takes Infantry weapons. Replaces 3061's per-mount rule (Gilad, 2026-12-14). [Amended by 3218: a vehicle's weapon slots each hold their own weapon.] |
| 3083 | The Armory's share controls use the colony slider's look: two items get a colony bar (gradient fills meeting at the gold crosshair, frame color, a tick every 10%); three get a triangle filled with a red-green-blue blend, edged in the frame color with no ticks, the crosshair as its handle and each corner's name and share beside it. Slots 1-3 are red, green and blue, and every filled slot shows its share as a small bar under the weapon name (sheet E). The squad view draws one soldier at the art's size instead of the whole squad (Gilad, 2026-12-14). |
| 3084 | C: the zoomed view is seen in perspective, replacing 3003 B's flat ground: the field's far edge is 80% of its near edge, depth runs evenly down a field drawn 0.875 as deep, and units, health bars, falls, the building, shots and particles shrink toward the back (80% at the far edge); the building's pad and shadow are ellipses 0.56 as tall as wide. The ground is the tile's piece of the planet picture drawn row by row at each depth's width, the ground outside the field dimmed (phase 3 step 1 sheet C; Gilad, 2026-12-14). |
| 3085 | A: going to 20 soldiers (4 vehicles) keeps each squad's totals: its HP, damage per second, price and strength stay as its troop's numbers give them today, and the soldiers only divide them (a soldier has the squad's HP over its soldiers and fires at its weapon's rate times today's units over its soldiers), so buildings, bombs, prices and the AI's sums stay where they are (Gilad, 2026-12-14). |
| 3086 | A: a combat building stands about 20 units in from its defenders' edge, and the defenders' line starts just in front of it; the attackers start at their own edge (Gilad, 2026-12-14). |
| 3087 | The creatures (Antlion, Wyvern) double their squad from 3 to 6 for now; balance later (Gilad, 2026-12-14). [Revised by 3105: 8.] |
| 3088 | The averaged squad fight is dropped after seeing it in the game: the line looked strange, and soldiers moving on their own were more interesting. Shares cannot say which soldiers carry what (laser riflemen with shields, the rest only armor), so the design goes back to giving each figure its own loadout, and the fight back to every soldier on his own (phases 1-3). Replaces 3071's shares, 3072, 3075, 3076, 3079 and 3083 (Gilad, 2026-12-14). |
| 3089 | B: an Armory figure is a fireteam: an infantry squad of 20 is 5 fireteams of 4 soldiers, a vehicle squad's 4 vehicles are 4 figures of one. The squad keeps 20/4/6 soldiers (3073, 3078, 3087) and its totals (3085) (Gilad, 2026-12-14). [Revised by 3105: the larger creatures have 8.] |
| 3090 | A: each figure carries 1 weapon, 1 armor piece and 1 gear piece; a vehicle's extra mounts fire its one weapon again (3074) (Gilad, 2026-12-14). [Amended by 3217 and 3218: a vehicle has as many weapon and gear slots as its type sets.] |
| 3091 | A: drop the uncommitted line fight and go back to the per-soldier fight, keeping 20/4/6 soldiers with their totals and the building on the owner's side (3086); replace 1d's shares, bar and triangle with the fireteam Armory in a new commit on top; the perspective commit stays (Gilad, 2026-12-14). |
| 3092 | B: in the fireteam Armory every team is a card with its own weapon, armor and gear slots, always visible and editable, each with its own Copy to all and Clear; an item dragged onto a card's slot goes to that team, and a double-click gives it to every team. Chosen from a sheet of two layouts (Gilad, 2026-12-14). |
| 3093 | C: an automatic design (3044 B) arms 0 to 2 of an infantry squad's 5 fireteams with the best buildings-first weapon the body can use (the Rocket Launcher, or a body's own launcher), more when the empires at war with it field more combat buildings and vehicles; the other teams carry the best troops-first weapon; vehicles carry the best vehicle weapon on all 4; best = damage per second with the empire's techs, weapons under 40 range only when nothing else fits; the design changes as research and enemies change (Gilad, 2026-12-14). [Amended by 3380: counted from the enemy forces its own fights met.] |
| 3094 | Troops that come with ships work like hangar fighters: in the ship designer each troop module is either dynamic (the empire's current design for the body: the player's default, else the automatic design) or static (one design the player picks); the AI always uses dynamic (Gilad, 2026-12-14). [Amended by 3403: the Doctrine replaces dynamic and a body's current design.] |
| 3095 | A: a premade design can be marked obsolete; each empire keeps the list, saved with the game, as obsolete ship modules are kept (Gilad, 2026-12-14). |
| 3096 | A: the colony build list shows each buildable body's automatic design as an entry of its own ("best loadout"), beside its premade design and the player's designs; it updates as research unlocks weapons (Gilad, 2026-12-14). |
| 3097 | B: a hit's damage beyond the soldier's HP stays lost, so heavy weapons do less against infantry than against buildings and vehicles; weapons, armor and gear get balanced later (Gilad, 2026-12-14). |
| 3098 | Every soldier has his troop's old unit HP (10 for a Space Marine; the troop's strength over its UnitCount), so a squad of 20 has twice the HP of the old 10-unit squad; fire rate, price and bombs keep the soldier's share (Gilad, 2026-12-14). |
| 3099 | Each fireteam card has a Close in checkbox: checked (the default), the team closes in to half its weapon's range, where it hits most often; unchecked, it stops as soon as its target is in range and fires from there, missing more often (Gilad, 2026-12-14). [Since 3101 it closes in to the effective range, and unchecked it stops at the max range.] |
| 3100 A | Automatic designs count the enemies' armored share once per turn: their combat buildings plus vehicle squads over their combat buildings plus all their squads, over the empires at war with it; 0 heavy teams under 10%, 1 under 30%, 2 from 30%; 1 at peace (Gilad, 2026-12-14). [Amended by 3380: counted from the enemy forces its own fights met.] |
| 3101 | Ground weapons get GroundEffectiveRange and GroundMaxRange in place of Range and GroundHitFalloff: full hit chance out to the effective range, then falling evenly to half at the max range; a weapon with no max range (guided rockets) has its effective range as its max and loses nothing; buildings firing beyond max range keep falling to a quarter (2974 A). Close in closes to the effective range, so automatic designs close in with every team. The 30 vanilla weapons keep today's numbers: effective half of the old range, max the old range; the Rocket Launcher effective 60 with no max (Gilad's idea, 2026-12-14). |
| 3102 A | A queued "best loadout" squad gets the best loadout when it is finished; its price is the one when queued (Gilad, 2026-12-14). |
| 3103 B | The colony build list's Troops tab groups the designs under a header per body, opened and closed like the ship list's roles, the best loadout first (sheet phase4/c2) (Gilad, 2026-12-15). |
| 3104 | One infantry body per race, and possibly several vehicles, since a squad's loadout is now designed (Gilad, 2026-12-15). Vanilla already unlocks one infantry body per race at Colonization; the Kulrathi Grenadier and the Vulfar Alpha are unlocked by nothing, in vanilla or the mods. |
| 3105 | The larger creatures (Antlion, Wyvern) come in whole fireteams: 8 creatures, two teams of 4, in place of 6. They keep the firepower of 3 units and each creature its HP, so a squad has a third more HP than with 6 until the balance pass (Gilad, 2026-12-15). |
| 3106 | C: in the ship designer, a selected barracks or sickbay shows a Choose Troops list: Dynamic first (new modules start on it), then each body's current design, then the designs by name (sheet phase4/c3). Barracks and sickbays offer only infantry unless the ship has troop bays, and its vehicle squads never outnumber its troop bays. Troop bays hold no troops, in vanilla or Combined Arms; only the pirates' assault bays do (Gilad, 2026-12-15). [Amended by 3403: the Doctrine first, then the designs by name, with no body's current design.] |
| 3107 | A refit gives new loadouts and keeps levels: the refitted ship's squads come from its modules' choices, and take over the old squads' levels, the most experienced first, each to a squad of its own body while one is left; old squads no new squad takes over leave to rebase, after filling any free room (Gilad, 2026-12-15). |
| 3108 | Dynamic keeps today's numbers with their bug fixed: vehicles only for the squads beyond the ship's troop bays, up to the number of bays. The old count (`<=` where `<` was meant) gave a ship without troop bays one tank, and one tank too many whenever the squads beyond the bays outnumbered them (Gilad, 2026-12-15). [Amended by 3406: the Doctrine keeps these numbers.] |
| 3109 | The designer blocks a vehicle choice or module that would give a ship more vehicle squads than troop bays; on a ship whose bays were later taken out, those squads come as infantry (Gilad, 2026-12-15). |
| 3110 | Each body's paint, chosen from a sheet: the Space Marine's red armor, the Spider Tank's gray plates, the Kulrathi Swordsbear's gold plates, the Opteris Warrior's red stripes, the Owlwok Infantry's blue armor and gun, the Pollop Skroderiders' blue shell, the Ralyeh Cleric's staff glow, the Draylok Infiltrator's brown armor (its red slash kept), the Vulfar Grunt's blue armor and the Ancient Assault Drone's gold trim (its flash kept). The creatures keep their own colors (Gilad, 2026-12-15). |
| 3111 | A squad follows its design's color: changing a design's color in the Armory repaints every squad of that design, and a squad whose design was deleted wears its empire's color (Gilad, 2026-12-15). [Since 3112 such a squad keeps the art's own colors.] |
| 3112 | The Armory's first swatch is Original, an empty square in the panels' brown, and it is the default: a squad of a design left on it keeps the art's own colors. Only a squad of one of the player's designs with a picked color is painted; AI squads and the player's automatic and premade squads keep the art's colors. The swatches sit 23 px apart so all 13 fit (Gilad, 2026-12-15). |
| 3113 | The player picks building weapons in a Building weapons panel in the Armory's right column, under Squad color: its slots are a scroll list, since buildings in mods may have more than 3 slots, and weapons are dragged onto them. Only vehicle weapons fit a building slot (and mods' weapons without a class). Replaces 2905 A's any unlocked weapon (Gilad, 2026-12-15). [Weapons without a class removed by 3150. The panel replaced by a screen of its own, 3359.] |
| 3114 | The AI fills its building slots by the squads of the empires it is at war with: slot 1 the strongest against their share of vehicles (damage per second at 30 units against infantry times 1 - v, plus against their vehicles' armor times v), slot 2 the best against infantry, slot 3 the best against vehicles; at peace every slot keeps the strongest; picked again when its research or its enemies' squads change. Settles 3051 C (Gilad, 2026-12-15). [The player's slots became Balanced, Infantry and Vehicle automatic, which the AI keeps, 3361.] [Amended by 3374 and 3378: the picks go by soft and hard damage, at peace too, and slots 4 and 5 start Infantry and Vehicle.] [Amended by 3380: from the enemy forces its own fights met.] [Amended by 3796: the picks compare reference fights.] |
| 3115 | A player's slot left on Automatic fires the AI's pick for that slot, shown as Automatic (weapon) (Gilad, 2026-12-15). [Replaced by three automatic settings, 3361.] |
| 3116 | The weapons for building slots are listed in a fourth gear tab of the Armory, Buildings, which lists the unlocked vehicle weapons (Gilad, 2026-12-15). [Moved to the Building weapons screen, 3359.] |
| 3117 | Building weapon picks take effect only when the player presses the panel's Execute button, which arms every combat building of the player's at no cost; the panel explains what it does. Leaving the Armory with picks not executed asks to execute or discard them (Gilad, 2026-12-15). [Amended by 3363: the buildings switch 25 turns after Execute, times the production pace.] |
| 3118 | A combat building fighting on its tile keeps its weapons until the fight on its tile is over, then re-arms; buildings not fighting switch at once. This holds for Execute, for Automatic and for the AI's new picks (Gilad, 2026-12-15). [Execute's switch now waits 25 turns, times the production pace, 3363.] |
| 3119 | Squad colors are per fireteam, not per squad: each team of a design wears its own color (Gilad, 2026-12-15). Revises 3040 A. [Reversed by 3347.] |
| 3120 | C: a team gets its color by dragging a swatch from the Squad color panel onto its card, as weapons are dragged; double-clicking a swatch colors every team. Chosen from a sheet of three (Gilad, 2026-12-15). [Replaced by 3347: a click on a swatch colors the squad.] |
| 3121 | A picture that stands for the whole squad (the combat screen's grid, the In Orbit list, the troop panel, the colony screen's icon, the build list and the queue) wears team 1's color; the zoomed fight shows each soldier in his team's color (Gilad, 2026-12-15). [Gone with 3347: a squad has one color.] |
| 3122 | A card's Copy to all gives every team its color too, and Clear sets the team back to Original (Gilad, 2026-12-15). [Gone with 3347: Copy to all and Clear leave the squad's color.] |
| 3123 | The Armory's gear tabs read WPN, ARM, GR and BLD, so all four fit the 320 px column (Gilad, 2026-12-15). [Replaced by 3359: WEAPONS, ARMOR and GEAR.] |
| 3124 | The panel under the gear list is Active Item, as the shipyard's Active Module (was Item Stats, 3068 A) (Gilad, 2026-12-15). |
| 3125 | The design's name sits at the bottom of the Armory, as in the shipyard: a 210 x 25 box of the shipyard's gray on the bottom button row, the name white while saved and orange-red with changes not saved, still typed in place (Gilad, 2026-12-15). |
| 3126 | Squads are refit from the Armory: its Refit button opens a list of the empire's squads by troop type, with how many can refit now and how many later (those in a fight), and a box beside each type marks its squads for refit to the shown design. Infantry refits to any infantry design and vehicles to any vehicle design (Gilad, 2026-12-15; revises 3050 B, which kept the body). |
| 3127 A | A squad's refit is paid as a ship's: a queue item at its colony costing the price difference, never below 0, plus 10% of the new design's price (Gilad, 2026-12-15). |
| 3128 B | A refitting squad leaves its tile for the colony's queue, as a refitting ship leaves the map, and cannot fight meanwhile; it comes back on a free tile with its level, at full strength (Gilad, 2026-12-15). |
| 3129 A | AI empires refit their squads on colonies out of a fight when their automatic design has become clearly stronger, about 25% or more, a few at a time (Gilad, 2026-12-15). |
| 3130 | Squads aboard ships refit too: a new empire goal takes each ship carrying squads marked for refit to one of its empire's colonies, where it lands them for their refit (Gilad, 2026-12-15). |
| 3131 A | The squads that refit later are those on a colony with enemy troops on it: none of its squads leaves its tile for a refit until they are gone, since a refitting squad's tile would be left to the enemy (Gilad, 2026-12-15). |
| 3132 A | A ship landing its squads for refit waits in orbit, holding its room for them, and loads no other squads meanwhile; refit, they board it again, and it goes back to its fleet position, or else to where it left from (Gilad, 2026-12-15). |
| 3133 C | The ships that take their squads for refit are those outside fleets and those of fleets with no task; a fleet with a task keeps its ships until the task ends, and the popup counts their squads as later (Gilad, 2026-12-15). |
| 3134 B | Squads refit only at colonies that can train squads (a building with `AllowInfantry`, as barracks and capitals have); squads on other colonies count as later and keep their mark until moved to one, and ships take their squads only to such colonies (Gilad, 2026-12-15). |
| 3135 B | AI empires also send idle ships, those outside fleets with tasks, to refit their squads at colonies when their automatic design has become clearly stronger (Gilad, 2026-12-15). [Amended by 3413: an AI ship with barracks refits its squads by its Doctrine.] |
| 3136 B | The Refit popup groups the squads by troop type, with a row under each type for every design its squads carry, the best loadout included, each with the troop's picture in that design's color; the box on a type ticks all its designs. Its columns are squads, now, later and cost, with the totals and the Refit button at the bottom, and the Armory's Refit button sits left of New. Chosen from a sheet of three (Gilad, 2026-12-15). |
| 3137 | Ticking marks the squads, and the mark is saved with each squad; a marked squad refits as soon as it can, on a colony that trains squads with no enemy troops on it, or when its ship is free to take it to one (Gilad, 2026-12-15). |
| 3138 | Cancelling a squad's refit in the queue puts the squad back as it was, on a free tile or aboard its ship, and clears its mark (Gilad, 2026-12-15). |
| 3139 | A colony lost while squads refit in its queue loses those squads, as it loses a ship being built there (Gilad, 2026-12-15). |
| 3140 | A refit squad with no free tile to come back to launches to rebase, as the old squads left over from a ship refit do (Gilad, 2026-12-15). |
| 3141 | A refit to another body counts the old squad's price at half, as a ship refit to another hull does (Gilad, 2026-12-15). |
| 3142 | The Armory's Refit button is off while the shown design has changes not saved or cannot be built yet, and squads already on the shown design, with its gear, are not listed (Gilad, 2026-12-15). |
| 3143 | Step 4 is built in three parts, each shown before its commit: 4a squads on colonies, the popup and the queue; 4b the ships' goal; 4c the AI (Gilad, 2026-12-15). |
| 3144 | A colony given away in diplomacy launches the squads refitting in its queue as they were, unrefitted, with its other squads, which launch before it changes hands (Gilad, 2026-12-15; 3139 still holds for colonies taken or lost). |
| 3145 A | Only idle ships take their marked squads for refit: those with no orders of their own (idle, holding position or orbiting) and the ships of an idle fleet. A ship busy with an order or in combat goes once it is done, and the popup counts its squads as later; new orders during the trip end it, and squads already refitting then stay on the colony (Gilad, 2026-12-15). |
| 3146 A | A lone troop ship, used up when it lands, carrying a marked squad rebases to a colony that trains squads and lands; the squad refits there as squads on the colony do and stays in its garrison (Gilad, 2026-12-15). |
| 3147 A | A ship takes its marked squads to the colony, among those that train squads with no enemy troops, where their refits would be done soonest, counting the trip there and back, as a ship refit picks its port (Gilad, 2026-12-15). |
| 3148 | Gear pictures are at ship module scale, 48 px a tile: equipment 2x2 (96 x 96), infantry weapons 3x2 (144 x 96), vehicle and building weapons 3x3 (144 x 144). The team cards show them full size; the gear list shows each shrunk to fit 30 px beside its name with its size, as the shipyard's module list does; Active Item shows none, as the shipyard's Active Module does (Gilad, 2026-12-15). |
| 3149 | Gear is picked as modules are in the shipyard: clicking a list item puts its full-size picture on the cursor, clicking a team's slot puts it there, and again on more teams, until a right-click lets go. Dragging from the list as before keeps working (Gilad, 2026-12-15). [Dragging removed by 3369.] |
| 3150 | Every ground weapon has a class, Infantry, Vehicle or Creature: a ground weapon file that names none is left out with a warning, and a design carrying it fails to load as one with any missing weapon does (Gilad, 2026-12-15; revises 3061 and 3113, which let a weapon of no class, Both, fit every body and building slot). |
| 3151 | A gear picture is named by a new field in its XML, the ground weapons' now and the armor and gear items' in step 5, so mods add their own; with none named the box stays empty (Gilad, 2026-12-15). |
| 3152 | The gear pictures are built as their own step once 4b is committed, before 4c (Gilad, 2026-12-15). |
| 3153 | A station or platform tethered to a colony that trains squads hands its marked squads to that colony's queue and takes them back, as a ship waiting in orbit does (Gilad, 2026-12-15). |
| 3154 | A station or platform elsewhere, in deep space or tethered to a planet or colony that does not train squads, sends its marked squads in shuttles to rebase to a colony that does; refit, they fly back to it, and it holds their room meanwhile (Gilad, 2026-12-15). |
| 3155 | A squad unticked while it flies out to a colony for refit lands there and flies back to its ship or station unrefitted, as a cancelled refit comes back as it was (Gilad, 2026-12-15). |
| 3156 | A station tethered to a colony that trains squads waits while that colony has enemy troops on it, its squads counted as later, rather than sending them to another colony (Gilad, 2026-12-15). |
| 3157 | An AI squad qualifies for a refit when a fresh squad of its empire's automatic design for its body, at the squad's level, has at least 25% more squad strength than it (the game's strength: the square root of toughness through armor times damage per second), checked as 3162 says. With vanilla weapons that takes a big weapon jump, such as a starting rifle to a Hypervelocity or Polaron rifle; the Laser Rifle's 15% does not (Gilad, 2026-12-15; settles 3129 A's "about 25%"). [Since 3769 the strength of the squads' reference fights.] |
| 3158 | At most a tenth of an AI empire's squads, at least one, are refitting at once, counting those in refit queue items and those marked on their way to a colony (Gilad, 2026-12-15; settles 3129 A's "a few at a time"). [Amended by 3413: squads aboard ships with barracks no longer count, though their refits in the queues do.] |
| 3159 | The AI refits squads only on its safe colonies, not quarantined and not in a likely war zone, that train squads with no enemy troops on them; its ships and stations hand squads over only while their colony is safe (Gilad, 2026-12-15). |
| 3160 | An AI's squad refit goes in its colony's queue as a ship refit does: with the ship refits, behind the items kept first and the shipyards, and ahead of new buildings and ships (Gilad, 2026-12-15). |
| 3161 | A squad refitting in its colony's queue to come back to that colony still counts in its system's garrison for the AI's troop planning, while one from a ship or station does not, and refit items never count toward the two new troops a colony's queue takes at once, so the AI neither builds nor sends troops to cover a refit (Claude, 2026-12-15, following from 3129 A). |
| 3162 | The AI checks its squads for refits when its automatic design changes (a new ground weapon or weapon tech, a new body, or another number of heavy teams), as AI ships are checked when a tech arrives, and then each turn until a check finds no squad left that qualifies and could go: those on colonies that do not train squads are not counted. The cap of 3158 lets only some go at once, and others wait for a safe colony or an idle ship, so one check at the change would miss them (Gilad, 2026-12-15; revises 3157's every turn). [A new armor piece too, since 5a.] |
| 3163 | An armor piece adds to its wearer's armor, taken off every hit as the body's is; the heavier pieces also slow their wearer, a trade against closing in and crossing the tile (Gilad, 2026-12-15; the armor half of 2919 A and 3039). |
| 3164 | Vanilla equipment comes in four kinds, each in tiers unlocked by techs and in infantry and vehicle versions where that makes sense: a personal shield that absorbs damage and recharges after a pause, a medkit (repair kit for vehicles) that heals the team's wounded during a fight, a scope (targeting for vehicles) that raises the hit chance at range, and a jump pack (servos for vehicles) that makes the wearer faster (Gilad, 2026-12-15). |
| 3165 | Armor and equipment pieces are files in one GroundGear folder, one XML per piece naming its slot (Armor or Equipment), its class (Infantry or Vehicle), its picture, its cost and its effect; techs unlock them with a GroundGearUnlocked list, as they unlock ground weapons (Gilad, 2026-12-15). |
| 3166 | Step 5 is built in parts, each shown before its commit: 5a the GroundGear data, the armor pieces, the Armory's Armor tab, costs, tech unlocks and the AI picking armor; 5b the equipment, one kind at a time (Gilad, 2026-12-15). |
| 3167 | The vanilla armor pieces, approved from a table of eleven: infantry Flak Vest (+0.3 armor, cost 1, Armor Theory), Ceramic Vest (+0.6, 2, Ceramic Armor), Heavy Plate (+1.0, slows 20%, 3, Reactive Armor), Composite Vest (+0.9, 3.5, Composite Armor), Crystal Weave (+1.2, 5, Crystal Armor) and Powered Armor (+1.6, slows 30%, 6, Crystal Armor); vehicle Vehicle Plating (+0.5, 4, the Armor tech that brings the Spider Tank), Ceramic Hull Plates (+1.0, 8), Composite Hull Plates (+1.5, 12), Heavy Reactive Plates (+2.0, slows 20%, 12) and Crystal Hull Plates (+2.0, 18), each at its ship armor tech. How armor works in ground combat may change later (Gilad, 2026-12-15). |
| 3168 | Each team walks at its own speed, a slowing piece slowing only the team that wears it, and the Armory's stats show the slowest; a squad's strength counts its units' average armor; and the AI's automatic design wears the strongest unlocked armor piece that does not slow, on every team (Gilad, 2026-12-15, with 3167). |
| 3169 | The Flak Vest stays on Armor Theory, so the militaristic races, for whom it is a starting tech, have it from the first turn (Gilad, 2026-12-15). |
| 3170 | Ground weapons can pierce armor: a weapon's `GroundArmorPiercing` of 1 ignores 1 point of its target's armor, a soldier's, a vehicle's or a combat building's, and adds nothing against less armor. A hit no stronger than the armor left does nothing unless it is a critical hit, which ignores armor (Gilad, 2026-12-15, keeping 2871 A and 2879 A). The AI's building weapon picks count it against enemy vehicles' armor. |
| 3171 | The vanilla armor-piercing weapons: the Rail Rifle, Magrail Rifle, Hypervelocity Rifle and Plasma Thrower, 1 each, so the kinetic rail line and the plasma flamer answer armored infantry while the energy rifles hit harder; costs unchanged until the balance pass (Claude's proposal, approved by Gilad, 2026-12-15). [The balance pass set every weapon's level, 3504-3506.] |
| 3172 | The Armory's Active item panel shows a weapon's effective range and max range as two rows, in place of one range row with two numbers, and its armor piercing (Gilad, 2026-12-15). |
| 3173 | Parked for a performance pass after phase 4: a squad at full health outside a fight could drop its per-soldier list and keep only a shared loadout, rebuilding the soldiers when a fight starts (Gilad's idea). Measured 2026-12-15: an infantry squad's soldier list is about 1.8 KB of memory and 220 bytes of save, a vehicle squad's 0.4 KB and 37 bytes, so 2,000 squads hold about 3.6 MB and 0.45 MB; 52 places in 8 files read the list (Gilad, 2026-12-15). |
| 3174 | The armor piercing technologies, which give kinetic ship weapons armor piercing (Armor Piercing +1, Armor Phasing +2), give kinetic ground weapons the same in points of armor; the AI's building weapon picks count it (Gilad, 2026-12-15). |
| 3175 | As on ship modules, every stat works on any piece in either slot: an armor piece can carry a shield, a gear piece armor or a slowdown; a unit's armor, shield and slowdown are its two pieces' added up, the slowdown at most 0.9 (Gilad, 2026-12-16). |
| 3176 | A personal shield takes every hit first, critical hits too, and armor piercing does nothing to it; what gets through meets armor as before (Gilad, 2026-12-16). [Amended by 3503: a hit whose shield penetration roll succeeds skips the shield.] |
| 3177 | A spent shield recharges at its `ShieldRechargeRate` once its unit has gone its `ShieldRechargeDelay` without a hit, and at its `ShieldRechargeCombatRate` during that pause, as ship shields do (Gilad, 2026-12-16). |
| 3178 | The vanilla shields, approved from a table of seven on the ship shield techs, all in the gear slot and recharging after 4 s: Personal Shield (4, 1/s, cost 2, Energy Shielding), Heavy Personal Shield (7, 1.5/s, 4, Heavy Shields), Armored Shield Pack (6, 1.5/s, +0.4 armor, 5, Armored Shield), Canopy Shield (10, 2/s, 6, Canopy Shields); Vehicle Shield Projector (10, 3/s, 6), Heavy Vehicle Shield (20, 5/s, 10), Canopy Vehicle Shield (30, 7/s, 14). The AI's automatic design wears the gear piece that adds a body unit the most effective HP and does not slow, and a squad's strength counts shields as HP that armor does not protect (Gilad, 2026-12-16). |
| 3179 | Bombs, landing injuries and boarding fights spend personal shields first too, and so do beams that wound troops aboard their target (Gilad, 2026-12-16). [Landing injuries went with air defense, 3709.] |
| 3180 | B: a hit a unit's shield takes flashes a bubble round the unit in its empire's color for 0.4 s; its alpha is the share of shield left, never below 20%, and it is a little smaller the less is left, down to 0.85 of its size. Chosen from a sheet of four looks (blue bubble, empire-colored bubble, impact arc, color by shield left) (Gilad, 2026-12-16). |
| 3181 | A shielded unit has a thin blue shield bar under its health bar in the zoomed fight; the troop panel gets a Shield row (the planetary shield icon, as the strength row has the shield icon), showing the shield left per living unit and its most while it recharges, and the colony build list's hover shows a design's shield per unit (Claude, 2026-12-16, with 3180). |
| 3182 | A medkit, or a vehicle's repair kit, heals the whole squad: each living wearer heals the most wounded living unit anywhere in its squad at its `HealPerSecond`; the dead never come back in a fight (Gilad, 2026-12-16; revises 3164's "the team's wounded"). |
| 3183 | Kits heal only while their tile has a fight, every moment, under fire or not; outside fights squads heal as before (Gilad, 2026-12-16). |
| 3184 | The vanilla kits, approved from a table of five, all in the gear slot: Medkit (0.05 HP/s per wearer, cost 1.5, Sustained Warfare), Field Surgery Kit (0.1, 3, Rapid Cloning), Nanite Medkit (0.2, 5, Advanced Nanoweave Metallurgy), Repair Kit (0.4, 4, Fleet Supply), Nanite Repair Swarm (1.0, 10, Advanced Nanoweave Metallurgy). A squad's strength counts 20 s of its kits' healing as HP, and the AI's automatic design weighs kits against shields that way (Gilad, 2026-12-16). |
| 3185 | A: in the zoomed fight a unit being healed has small green plus signs rise off it and fade, chosen from a sheet of four looks (rising plus signs, a green glow, a medic link from carrier to patient, a health bar flash) (Gilad, 2026-12-16). The view starts one when the unit's HP rises between frames of a fight, then one every 0.35 s while it keeps rising; each rises from the chest to above the head over 1 s (Claude, with the choice). |
| 3186 | Boarding gets its own phase, phase 5: how squads of units fight aboard ships is designed there, with what kits, shields and armor do in it. Until then boarding keeps rolling on squad strength (2981 A), which counts 20 s of kits' healing (3184) though kits do not heal aboard (Gilad, 2026-12-16). [Boarding is phase 6 since 3271; designed by 3564-3577.] |
| 3187 | A player troop design records the mod it was saved in, as ship designs do: `ModName=<mod>` in its file, none in vanilla. A design saved in a mod loads only in that mod; one saved in vanilla loads in vanilla and in mods that keep vanilla ships (`UseVanillaShips`), so not in Combined Arms or Star Trek (Gilad, 2026-12-16). Saving a design writes the mod it is saved in (Claude, with the choice). |
| 3188 | A `GroundUnitsDesigns` folder, in Content and in a mod's Content, holds premade designs for the AI, each buildable once every weapon and piece in it is unlocked. For each body the AI builds the strongest of them it can build, unless its automatic design is a quarter stronger (the refit threshold); then the automatic one (Gilad, 2026-12-16) [since 3776 unless it rates `AutomaticTroopDesignGain` percent above it, a setting, 50 in vanilla]. The folder loads as ship designs do, vanilla's and the mod's, or only the mod's in a mod that turns vanilla ships off; the `TroopDesigns` premade designs, one per body and buildable with the body, stay as they are (Claude, with the choice). [Since 4088 the folder follows `UseVanillaGround` in place of `UseVanillaShips`.] |
| 3189 | The player sees and builds the premade AI designs too, read-only in the Armory and the build lists once every weapon and piece in them is unlocked, as premade ship designs show in the shipyard, and can mark them obsolete (Gilad, 2026-12-16). |
| 3190 | One Basic Rifle for every race, for now: the Terran Rifle becomes the Basic Rifle, id and name, unlocked by Colonization for every race and carried by all eight races' premade infantry designs, with the Terran trooper's firing sound; the seven other race rifles, which differed only in their race's firing sound, are removed with their texts (Gilad, 2026-12-16). |
| 3191 | The Armory's gear list looks like the shipyard's module list: no frame behind an item's small picture and no blue background behind the items the teams carry (Gilad, 2026-12-16). Amends 3070: an item with no picture shows a blank space, not an empty frame. |
| 3192 | The Armory's gear list groups its items under category headers, as the shipyard does: weapons under Kinetic, Energy, Plasma and Missile by their damage tag (a mod's weapon with none under its WeaponType), armor under Armor and Heavy Armor (pieces that slow), gear under Shields and Kits (a piece doing several under its shield, then its healing); chosen over the shipyard's WeaponType names and over a category field in each XML (Gilad, 2026-12-16). Clicking a header keeps the item on the cursor, as in the shipyard. |
| 3193 | The gear list shows no stats line under an item's name, the space left empty for now; the Active Item panel under the list shows the stats of the item the cursor is on (Gilad, 2026-12-16). |
| 3194 | With no stats line, an item's name in the gear list sits in the middle of its row, beside its picture (Gilad, 2026-12-16). |
| 3195 | The four rifle pictures are remade in ComfyUI in place of the first ChatGPT ones, each drawn from its old picture's shape and painted in the old Laser Rifle's bronze gunmetal, so the set shares one metal; later weapon pictures are made the same way (Gilad, 2026-12-16). [The four ChatGPT pictures are back in the game since 3262.] |
| 3196 | On the research screen a ground weapon or piece shows its own picture, kept to its shape, in place of the soldier or vehicle that carries it; one without a picture yet still shows its carrier. Amends 2988 and 3064; the Codex line says so (Gilad, 2026-12-16). |
| 3197 | A ground beam's `DamageAmount` is damage a second, not a ship beam's damage a frame (Gilad, 2026-12-16). [Amended by 3372: `GroundDamageSoft` and `GroundDamageHard`, each a second.] |
| 3198 | Armor, less armor piercing, is taken off each second of a beam, so a beam no stronger a second than the armor left does nothing, as a shot no stronger than it does nothing; a critical beam ignores armor for its whole run (Gilad, 2026-12-16). |
| 3199 | When its target falls, a beam that hit swings to the enemy nearest where its target stood, within the shooter's reach, for the rest of its time, with no new roll; a beam that missed ends instead (Gilad, 2026-12-16). [Amended by 3287: it passes over airborne units it cannot hit. 3234's airborne miss on a swing went with it in 3493; by 3498 a swing rolls what the new target's speed takes off.] |
| 3200 | Vanilla gets two beam weapons (Gilad, 2026-12-16). |
| 3201 | The rest of the beam proposal, its open choices answered by 3197-3200: one hit and one critical roll when a beam starts; it stays on its target for its `BeamDuration`, and the weapon is ready again its `BeamDuration` plus `FireDelay` after it started; a shield takes it first; it ends when its target gets out of reach or its shooter falls or changes sides; combat buildings fire beams the same way, reaching their whole tile; a running beam is saved; the zoomed fight draws it from its start to its end, fading in and out; the Armory, the research popup and the Codex give its numbers, and its damage per second counts its beam time (Gilad, 2026-12-16). [Amended by 3873: the research screen gives a description, not numbers.] |
| 3202 | The four rifle pictures are remade once more with simple bold shapes, few large panels and minimal detail, in the same metal; later weapon pictures are made the same way. Amends 3195 (Gilad, 2026-12-16). [Replaced by 3262.] |
| 3203 | The first vanilla beam is the Fusion Beam Rifle, an infantry weapon the Fusion Beam technology unlocks for every race: 3 damage a second for 1.5 s, every 3 s, 60% hit, range 25-50, the ship fusion beam's purple beam, the larger fusion beam turrets' firing sound, and a picture after the ship fusion beam's needle threaded with disc coils, its tip unlit. The vehicle beam becomes a phasor gun, its design to come (Gilad, 2026-12-16). |
| 3204 | The second vanilla beam is the Phasor Beam Rifle, in place of a phasor gun for vehicles: an infantry weapon the Phasors technology (cost 1200) unlocks for every race, 4 damage a second for 1.5 s, every 3 s, 60% hit, range 25-50, cost 7, with the ship phasor's red beam, the larger phasor turrets' firing sound and Gilad's own picture, its body in the house metal and its red disc-coil barrel as drawn. Amends 3203's vehicle phasor gun. The Armory lists a beam with no damage type under Energy, as beams are energy weapons, not under its `WeaponType` (Gilad, 2026-12-16). |
| 3205 | A vehicle armor piece's picture is a circle cut from the ship armor module of the technology that unlocks it: Vehicle Plating steel, Heavy Reactive Plates plasteel (Advanced Materials, 3208), and the Ceramic, Composite and Crystal Hull Plates their own (Gilad, 2026-12-16). [Plates since 3268.] |
| 3206 | An infantry armor piece's picture is one stripe cut from the middle of the same module, with stars in technology order: the Flak Vest one silver star, Heavy Plate two, the Ceramic Vest three, the Composite Vest one gold star and the Crystal Weave two. Chosen over painted vests, a shield cut and stripes without ranks (Gilad, 2026-12-16). [Vests since 3267.] |
| 3207 | Powered Armor is removed, so the Crystal Armor technology unlocks the Crystal Weave alone. Amends 3167 (Gilad, 2026-12-16). |
| 3208 | Heavy Plate and Heavy Reactive Plates move from Reactive Armor to Advanced Materials, the plasteel technology before Ceramic Armor, so every armor piece's technology, picture color and stars follow the tech tree, each of the five technologies with a ship armor module unlocking one infantry piece. There they give the Ceramic pieces' armor one technology early at a speed cost: Heavy Plate +0.6, slows 15%, cost 1.5; Heavy Reactive Plates +1.0, slows 15%, cost 6. Reactive Armor unlocks no ground gear. Amends 3167 (Gilad, 2026-12-16). |
| 3209 | Vehicle Plating moves from the Armor technology that brings the Spider Tank to Armor Theory, the steel armor technology, beside the Flak Vest, so the militaristic races, for whom Armor Theory is a starting technology, have it from the first turn. Amends 3167 (Gilad, 2026-12-16). |
| 3210 | The research popup shows (Infantry) or (Vehicles), in gray after the name, for every infantry or vehicle ground weapon and armor or gear piece a technology unlocks, as it shows a ship module's size (Gilad, 2026-12-16). |
| 3211 | The Armory lists every armor piece under Armor, slowing or not; the Heavy Armor category is gone. Amends 3192 (Gilad, 2026-12-16). |
| 3212 | Two shields for each body class, on the first two ship shield technologies: the Personal Shield and the Vehicle Shield Projector on Energy Shielding, the Heavy Personal Shield and the Heavy Vehicle Shield on Heavy Shields. The Armored Shield Pack, the Canopy Shield and the Canopy Vehicle Shield are removed, so Armored Shield and Canopy Shields unlock no ground gear. Amends 3178 (Gilad, 2026-12-17). |
| 3213 | In the zoomed fight a unit's shield bubble shows all the time its shield has points left, at half strength times the share left, fading to nothing as it drains; a hit still flashes it to the share left, at least 20%, for 0.4 s. Amends 3180 (Gilad, 2026-12-17). |
| 3214 | The shields' pictures are painted in ComfyUI from the ship shield module of their technology, the shield module for Energy Shielding and the heavy shield module for Heavy Shields, in those modules' blue and red: a backpack generator for infantry, a generator device on a mount for vehicles, seed 1002 of three for each (Gilad, 2026-12-17). [ChatGPT's repaints of them are in the game since 3265.] |
| 3215 | The Nanite Medkit and the Nanite Repair Swarm are removed, so Advanced Nanoweave Metallurgy unlocks no ground gear and vanilla has three kits. Amends 3184 (Gilad, 2026-12-17). |
| 3216 | A planet's gravity, from its scale, slowing or speeding its ground units was proposed (1 g at a typical colony's scale of 2.25, speed times the square root of 2.25 over the scale, kept between 50% and 150%) and is dropped for now; ground speed does not depend on the planet (Gilad, 2026-12-17). |
| 3217 | A vehicle troop type's XML sets `WeaponSlots` and `GearSlots`, 1 when left out, at most 6 weapon slots and 4 gear slots; the armor slot stays one. Infantry always has one weapon, one armor piece and one gear piece, and a value set on an infantry type is reported at load and ignored (Gilad, 2026-12-17). [Amended by 3475, 3476 and 3481: no armor slot; equipment slots on every body, 2 when left out, at most 4, 4 and 8.] |
| 3218 | `WeaponMounts` is removed in favor of `WeaponSlots`: a vehicle that wants twin guns puts the same weapon in two slots. Amends 3039, 3074, 3082 and 3090 (Gilad, 2026-12-17). |
| 3219 | Each weapon slot fires on its own, with its own cooldown, salvo and target picked by its weapon's aim, as ship turrets do. The vehicle drives for its first weapon's target; another weapon fires only at a target within its reach. Gear in every slot adds up, and price, strength and a troop type's rating count every slot (Gilad, 2026-12-17). |
| 3220 | A gear piece goes on a vehicle once; putting a piece a vehicle carries into another of its slots moves it there (Gilad, 2026-12-17). |
| 3221 | The AI's automatic design fills a vehicle's extra weapon slots with its best weapon for the other kind of target, troops when its first weapon aims at buildings and buildings otherwise, then its best weapon again, alternating; it fills extra gear slots with its next best pieces (Gilad, 2026-12-17). [Since 3771 the reference picks, which the automatic design starts from.] |
| 3222 | A body's premade design names each slot's standard item, what a new design and Clear give a team; a slot it does not name starts empty (Gilad, 2026-12-17). |
| 3223 | A design may leave a vehicle's extra weapon slots empty, costing nothing; its first slot must hold a weapon (Gilad, 2026-12-17). |
| 3224 | Design files go to version 5, a team's slots joined by `+` on its entry; version 4 files still load, with one of each (Gilad, 2026-12-17). |
| 3225 | In the Armory a vehicle's weapon slots show three to a line on its card, a shorter last line centered below, and its gear slots all on one line, up to four, a 2x2 picture being smaller; each box shrinks its picture to keep its shape, and a card too tall for the screen shrinks every picture until it fits (Gilad, 2026-12-17). [Amended by 3480: four equipment slots to a line, at most two lines.] |
| 3226 | The Armory's cards stand five to a line, and a body of more than five teams scrolls them a line at a time with the mouse wheel, or a screenful by a click on the scroll bar beside them (Gilad, 2026-12-17). |
| 3227 | The Armory's slot boxes drop the item's name under its picture: the name and stats show in the panel below the gear list when the cursor is on the slot, as in the shipyard, and an item without a picture yet shows its name inside its box (Gilad, 2026-12-17). |
| 3228 | While an item rides on the cursor in the Armory, every slot that can take it, on every card shown, is outlined in green (Gilad, 2026-12-17). |
| 3229 | A troop type's unit speed is to be checked when it loads, built later: a negative or non-number `UnitSpeed` becomes 5 with a warning in the log, and 0 stays allowed, for a unit that does not move (Gilad, 2026-12-17). [Built in phase 5 by 3557, an endless one too (3558).] |
| 3230 | A unit firing while it moves hits at 15% less of its chance, at any range, unless its weapon is guided. Vehicle Stabilizers take the penalty away, and each level of the unit's squad takes 1.5 points off it, so a squad at the top level, 10, fires on the move as well as standing still (Gilad, 2026-12-17; step 5b). |
| 3231 | Every ground weapon and every armor and gear piece weighs a number of speed points, in place of 3175's shares of speed and their 90% cap: a unit's speed is its body's speed less the weights of all it carries, and it can fall to 0, where the unit stays where it is and fires from there. The weights for now: the Basic and Laser Rifles 0; the heavier rifles and the beam rifles 0.25; the Plasma Thrower, the Rocket Launcher and vehicle weapons 0.5; infantry vests 0.25; Heavy Plate 0.75; vehicle armor pieces 0.5; shields 0.25; kits 0 (Gilad, 2026-12-17). [The balance pass set every item's speed, 3474, 3502, 3504-3506.] |
| 3232 | Jump Jets, 3164's jump pack for infantry, add 3 speed points (Gilad, 2026-12-17). |
| 3233 | A vehicle troop type's XML can mark it airborne. An airborne body has at most 3 weapon slots and 2 gear slots, and the Armory and its tooltip say it is airborne (Gilad, 2026-12-17). [Amended by 3481: 3 weapon slots and 4 equipment slots.] |
| 3234 | Unguided weapons hit an airborne unit at 25% less of their chance; guided weapons hit it as they hit anything else (Gilad, 2026-12-17). [Replaced by 3493: its speed makes it hard to hit.] |
| 3235 | Airborne squads take tiles and buildings as any other squad does (Gilad, 2026-12-17). |
| 3236 | Vanilla gets an airborne vehicle with its own side-on idle and attack frames, painted in ComfyUI (Gilad, 2026-12-17). [Amended by 3286: the Ancient Assault Drone and one for each race.] |
| 3237 | The AI's automatic troop designs keep every unit's speed above 0 (Gilad, 2026-12-17). [Amended by 3886: and a soldier's team at half its body's speed or more.] |
| 3238 | In the zoomed fight an airborne unit is drawn raised above its spot by 0.6 of its picture's height, over a dark shadow on the ground at its spot, with a slow bob, each unit out of step with the others. Airborne units are drawn after every ground unit and the building; shots start from and land on the raised picture, and reach is measured from the spot (Gilad, 2026-12-17; option B of a preview sheet, at the middle of three heights). |
| 3239 | An airborne unit has two short orange jets pointing down from under its hull, one under each side, flickering in length and ending well above its shadow (Gilad, 2026-12-17; J3 of a preview sheet of none, one blue, two blue and two orange). |
| 3240 | An airborne unit's health and shield bars are drawn above it, not below as a ground unit's are, which also tells airborne units from ground units at a glance (Gilad, 2026-12-17). |
| 3241 | An airborne body's XML can set where its jets sit in its picture and their color; left out, it gets 3239's two orange jets under the sides of its hull (Gilad, 2026-12-17). |
| 3242 | Vanilla gets pictures of fallen units for `UnitBodyPicture` (3018), bodies for infantry and wreckage for vehicles, painted in ComfyUI, after step 5b (Gilad, 2026-12-17). [Amended by 3280: a list of pictures; by 3281: ChatGPT paints them.] |
| 3243 | One XML field, `GroundSpeed`, on ground weapons and on armor and gear pieces alike, gives the points each adds to its unit's speed: negative slows, positive speeds up. A unit's speed is its body's plus all of its weapons' and pieces', never below 0. 3231's weights become negative speeds (Heavy Plate -0.75, and so on) and 3232's Jump Jets +3; replaces `SpeedPenalty` (Gilad, 2026-12-17). |
| 3244 | The AI's automatic design picks each armor and gear piece by the strength it adds, a tie going to the faster piece, then the cheaper; it skips any weapon or piece that would bring a unit's speed to 0. Replaces 3168's rule that it wears only pieces that do not slow (Gilad, 2026-12-17). [Since 3771 the reference picks, which the automatic design starts from.] [Amended by 3886: or a soldier's team below half its body's speed.] |
| 3245 | Squad strength counts a Scope and Stabilizers by a formula, as ship strength counts weapons and modules; the formula comes for approval with the pieces (Gilad, 2026-12-17). [Built as 3251-3256.] |
| 3246 | The three new pieces, in the gear slot: the Scope for infantry, its weapons' effective range 25% longer but never past their maximum range, speed 0, cost 1.5, on Crystalline Optics; Jump Jets for infantry, speed +3, cost 2, on Reaction Drive; Stabilizers for vehicles, no moving-fire penalty, speed -0.25, cost 4, on Rapid Fire PD. Their fields are `EffectiveRangeBonus` (a share) and `Stabilized` (true or false), and any piece can carry them (Gilad, 2026-12-17). [The Scope raises hit chance instead, `HitChanceBonus` (3258); the Stabilizers do not slow (3257).] |
| 3247 | Step 5b's gear is built in three parts, each committed after Gilad sees it: speed in points (3231, 3243, 3244, 3237), firing on the move (3230), then the Scope, Jump Jets and Stabilizers (3245, 3246) (Gilad, 2026-12-17). |
| 3248 | A design that would leave any of its teams at speed 0 cannot be built, by the player or the AI, unless its body's own speed is 0: the colony's build list still shows it, with its name in red, and a click on it builds nothing and plays the negative click; the Armory shows the squad's speed in red and says a team carries too much to move; a player's default design that cannot move is passed over for the best loadout (Gilad, 2026-12-17). |
| 3249 | The Armory's squad stats show the squad's speed from its slowest team to its fastest, as "2-5", or one number when every team walks as fast (Gilad, 2026-12-17). |
| 3250 | The Armory is to show stats per team, not only the squad's: each team's speed and the other stats its loadout gives it; planned, step 12 (Gilad, 2026-12-17). |
| 3251 | Every squad's strength counts each weapon's damage by the share of it that lands in a reference fight: a still target half the field away, the unit walking at its full speed until the target is within its weapon's max range, closing in to the effective range while it fires, then firing for a minute from first reaching it, the walk counting in the time; set against a Basic Rifle's at the default speed, so fresh Space Marines stay at 20. The AI's automatic design rates weapons and pieces by the same measure (Gilad, 2026-12-17; B of A, only the Scope and Stabilizers counted so, and B, every squad). [Since 3769 the formula under a squad's rating, its reference fights the rating, and since 3771 the reference picks' measure.] |
| 3252 | The Scope also lifts a weapon's chance at its max range from 50% to 75% (Gilad, 2026-12-17; B of A, as 3246, B, this, and C, only this). [Replaced by 3258 before it was built.] |
| 3253 | Speed counts in strength through the reference fight's walk, so Jump Jets add strength and the AI's designs can carry them (Gilad, 2026-12-17; B of A, leave them to the player, and B). [Since 3769 speed counts through the reference fight's walking and backing away.] |
| 3254 | Every team in a fight walks at its full speed until its target is within its weapon's max range, and, if it closes in, on to the effective range at full speed while it fires; replaces 2976 A's half speed (Gilad, 2026-12-17). |
| 3255 | Strength counts a team with Close in unchecked as standing at its weapon's max range, where it hits at half its chance (Gilad, 2026-12-17). [Since 3769 only in the formula; in the reference fight a team keeping its distance backs away as on the field.] |
| 3256 | Strength counts a vehicle's other weapons as firing, on the move, from wherever it is while it drives for its first weapon's target, as they do in the fight (Gilad, 2026-12-17). |
| 3257 | The Stabilizers do not slow: speed 0 in place of 3246's -0.25 (Gilad, 2026-12-17; B of A, keep them as decided, B, and C, hold them back until step 10). |
| 3258 | The Scope raises its wearer's hit chance by a quarter of the weapon's own at every range, never above 100%, so a 40% rifle hits 50% of the time, in place of 3246's longer effective range and 3252; one field, `HitChanceBonus`, which strength counts through the damage it adds (Gilad, 2026-12-17; A of A, a quarter of its own, and B, 25 points). |
| 3259 | The AI's automatic design wears an armor or gear piece only when it adds strength, and fills an extra weapon slot only when the unit's weapons together land more with the new one than without it, counting how much it slows the others: the alternating weapon, else the other one, else the slot stays empty (Gilad, 2026-12-17). [Since 3771 the reference picks, which the automatic design starts from.] |
| 3260 | The six gear pieces without pictures, the Scope, Jump Jets, Stabilizers and the three kits, get pictures painted in ComfyUI as their own step after step 5b, each from a ship module where its technology has one and the Jump Jets from a ship engine module (Gilad, 2026-12-17; A of A, after 5b, and B, the three new pieces before 5b is committed). [ChatGPT repainted the ComfyUI designs; see 3266.] |
| 3262 | The ComfyUI weapon pictures look good but not like StarDrive's art, and the first ChatGPT ones do: a weapon picture is designed in ComfyUI, then repainted by ChatGPT, given the ComfyUI picture and its nearest ChatGPT rifle and asked to keep the design in that rifle's style. The Hypervelocity Rifle's repaint goes into the game, the other six weapons drawn in ComfyUI follow, each seen by Gilad before it replaces the game's picture, and the four first ChatGPT pictures (the Basic, Rail, Magrail and Laser Rifles) go back into the game in place of 3202's (Gilad, 2026-12-17; A of A, this and the other six, B, the Hypervelocity Rifle only, and C, keep it as a trial). [ChatGPT refused the other six; see 3263.] |
| 3263 | The six weapons ChatGPT would not repaint, the Photon, Polaron, Fusion Beam and Phasor Beam Rifles, the Plasma Thrower and the Rocket Launcher, take their ComfyUI design recolored to the metal of their nearest ChatGPT rifle, each color mapped and the glows kept: the Laser Rifle's for the four energy weapons, the Magrail Rifle's for the Plasma Thrower and the Basic Rifle's for the Rocket Launcher. The five ChatGPT pictures, the four first rifles and the Hypervelocity Rifle's repaint, are the others in the game (Gilad, 2026-12-17; picked from a sheet of the design, its recolor and light ComfyUI repaints at 35% and 50%, in place of more repaints of the Photon Rifle, its 50% repaint or ChatGPT again). [The Plasma Thrower keeps its own colors since 3264.] |
| 3264 | The Plasma Thrower's picture is its ComfyUI design in its own colors, in place of 3263's recolor to the Magrail Rifle's metal (Gilad, 2026-12-17). |
| 3265 | The four shields' pictures are ChatGPT's repaints of their ComfyUI designs, each given its ComfyUI picture and the ship shield module of its technology as the style, the Shield 1KW for Energy Shielding's and the Shield 10KW for Heavy Shields', in place of the ComfyUI pictures (Gilad, 2026-12-17). |
| 3266 | The six gear pieces' pictures, the Scope, Jump Jets, Stabilizers, Medkit, Field Surgery Kit and Repair Kit, are ChatGPT's repaints of their ComfyUI designs, each given its design and, as the style, the ship module or building of its technology: a ship engine for the Jump Jets, the Phalanx PD for the Stabilizers, the Sickbay for the Medkit, the Cloning Center for the Field Surgery Kit and the Repair Drone for the Repair Kit; the Scope, whose technology unlocks neither, the ChatGPT Laser Rifle it fits on (Gilad, 2026-12-18). |
| 3267 | The five infantry armor pieces' pictures are vests painted by ChatGPT, in place of 3206's stripes: the Flak Vest drawn from the ship's steel armor plating alone, then each later tier as a vest of the same family made of its own module's plating, each a little different in shape, Heavy Plate the heaviest. A piece's tier shows in its module's color alone, without 3206's stars (Gilad, 2026-12-18; color only, over stars at the bottom or in the corner). |
| 3268 | The five vehicle armor pieces' pictures are sets of armor plates painted by ChatGPT, in place of 3205's circles: Vehicle Plating a hull plate and leg guards made for the Spider Tank, drawn from the Spider Tank and the ship's steel armor plating in its three sizes, then each later tier a set of the same family made of its own module's plating, each a little different: reactive blocks on the Heavy Reactive Plates, overlapping tiles on the Ceramic Hull Plates, bonded layers on the Composite Hull Plates and facets on the Crystal Hull Plates (Gilad, 2026-12-18; picked over a single slab, a blend of the three module sizes and a tank leg wearing the plates). |
| 3269 | The nine vehicle weapons have pictures, painted by ChatGPT as one family of vehicle turrets, each with one barrel on the same kind of rotating base: the Autocannon from the ship's Flak Turret, then each other one from the ship weapon module of its technology with a detail of its own, the Heavy Laser's red lens, the Hypervelocity Cannon's rail, the Mass Driver's ringed coils, the Photon Cannon's blue coils, the Polaron Cannon's purple rings and the Remnant Pulse Cannon's green alien parts; the Plasma Cannon green like the infantry Plasma Thrower, and the Spider Tank Cannon from the Spider Tank's own (Gilad, 2026-12-18; one barrel for the Autocannon over its first twin barrels, and the green Plasma Cannon over an orange one with a flared nozzle). |
| 3270 | Step 6, aimed weapons, is parked: with the whole planet as one field (3271) the weapon drawn at the hand may not be needed (Gilad, 2026-12-18). |
| 3271 | The tiles go for troops: every squad on a planet fights on one field, the whole planet's, 200 x 120, in the zoomed fight's perspective (3084), and there is no tile view, since a tile's fight, one squad a side, looks empty. The player sees all the units fight together, tanks, infantry and aircraft. It is phase 5, built on its own branch once phase 4 is merged: phase 4 is finished with steps 12, 11 and 10 and its Codex, then merged after its PR review. Boarding moves to phase 6 (Gilad, 2026-12-18). [Amended by 3296: a staging area makes the field 250 x 120.] |
| 3272 | On the planet's field the squads that do not own the planet enter from the left, and the owner's and its allies' from the right; the garrison already on the planet when attackers land starts in the right half, near the buildings (Gilad, 2026-12-18). [Amended by 3296: the attackers enter through the staging area.] |
| 3273 | At most 30 squads a side on a planet, allies counting in their side's 30, in place of the room the tiles gave (Gilad, 2026-12-18). [Replaced by 3301.] |
| 3274 | The planet changes hands when no defending squad and no combat building is left, and its owner keeps it when no attacker is left, as before Saturn; invaders hostile to each other fight on until one side is left. Replaces 2816 B and 2819 A; 2820 A's rule for allied invaders is to be decided again (Gilad, 2026-12-18). [Decided by 3305.] |
| 3275 | Buildings stay on their tile's spot on the field. Combat buildings fight there, drawn on the pad with the owner's color rim as in the zoomed tile; the other buildings are drawn at half alpha (Gilad, 2026-12-18). [Replaced by 3303.] |
| 3276 | Infantry squads have 12 soldiers in 3 teams of 4, vehicle squads 3 vehicles, one per team. The balance numbers (`UnitCount`), squad HP and prices wait for the balance pass after phase 5 (Gilad, 2026-12-18; over 5 teams of 2, 4 teams of 3 and 2 vehicles). [Settled by 3533: 3 teams and the default HP stay, with the balance pass's prices.] |
| 3277 | C: the Armory shows each team's stats in a table under the cards, a row a team: damage per second, range, speed, armor, shield, healing a second and cost. It shows five rows and scrolls the rest, since a body may have more teams, and gives no soldier count, every team having as many (Gilad, 2026-12-18; picked from a sheet of three over the stats on each card and the team under the cursor in the Squad panel). The teams' damage, healing and costs add up to the squad's, and a team's speed shows in red when it cannot move (Claude, with the choice). [Reversed by 3345: the stats are on each card.] |
| 3278 | A killed unit tips over in 0.2 s, in place of 0.35 s (Gilad, 2026-12-18). |
| 3279 | A vehicle does not tip over when it dies: it shows its wreck picture at once. A vehicle with no picture still tips over, the only look it has. An airborne vehicle will crash instead, with step 10 (Gilad, 2026-12-18). [Amended by 3291: how it crashes.] |
| 3280 | A body's XML lists its fallen pictures (`UnitBodyPictures`, in place of 3018's one `UnitBodyPicture`), and each unit that falls gets one of them at random, so a field of fallen units looks varied. Vanilla gives 2 or 3 a body; a picture that does not load is skipped (Gilad, 2026-12-18). |
| 3281 | ChatGPT paints the fallen units' pictures from each unit's own frames, in the sprites' look, colors and angle: a soldier lying on his back, head to the left, without his weapon; a vehicle wrecked. ComfyUI's tries read the rifle as a raised limb and left the Spider Tank whole (Gilad, 2026-12-18). The Space Marine lies on his back or on his side; the Spider Tank's wreck is collapsed on its broken legs, blown apart, or its hull alone. |
| 3282 | A vehicle's wreck smokes, the smoke made by the particle system rather than painted in its pictures (ChatGPT's smoke is cut away), built after every fallen picture is in (Gilad, 2026-12-18). |
| 3283 | A vehicle's wreck burns as an explosion's fire does, flames and smoke, for 5 s; the flames die down over 2 s into heavy smoke (10 puffs a second, half as large again), which thins to a quarter over 10 s and stays a wisp until the fight ends, when its wreck starts to fade. A body drawn larger burns and smokes as much larger. A fallen soldier does not burn (Gilad, 2026-12-18: C, then D, from a preview sheet of four). [Amended by 3294: a wreck starts to fade only once its 5 s of flames are over.] |
| 3284 | A: a shot that kills a vehicle leaves no fire of its own (an explosion's or a flamer's), so its wreck burns as 3283 says and not twice as hard; a shot that kills a soldier, or hits a building, leaves its fire as before (Gilad, 2026-12-18). |
| 3285 | A: a wreck burns its first 5 s even if the fight ends sooner, so the fight's last vehicle burns too; only the smoke after its flames stops with the fight (Gilad, 2026-12-18). |
| 3286 | C: the Ancient Assault Drone becomes airborne, and each race gets an airborne vehicle of its own (Gilad, 2026-12-18). |
| 3287 | B: a weapon with less than 10 range cannot hit an airborne unit at all, so its wielder, or a combat building's slot, never picks one as a target. Vanilla's are the creatures' claws, mandibles and talons, at 5 (Gilad, 2026-12-18). |
| 3288 | A: a squad's strength does not count being airborne until the balance pass after phase 5 (Gilad, 2026-12-18). [Amended by 3494: its speed counts as evasion.] |
| 3289 | Each race also gets a ground vehicle of its own, and the Spider Tank becomes one race's (Gilad, 2026-12-18). |
| 3290 | A: the races' own airborne and ground vehicles come in phase 5, with its balance pass; which race gets the Spider Tank, the technologies that unlock them and their art are decided then. Phase 4 ends with the Ancient Assault Drone airborne, the crash and the Codex (Gilad, 2026-12-18). [Amended by 3292: the Codex moves to phase 5.] |
| 3291 | B, with C's smoke trail: a killed airborne unit crashes over 0.6 s, falling from its height faster and faster while it tips nose-down by 35 degrees, its jets out, trailing smoke; one that was moving keeps its speed and direction while it falls, one standing still slides 2 forward; where it lands it bursts as an explosion and turns to its wreck, whose fire (3283) starts then (Gilad, 2026-12-18; from a preview of three). |
| 3292 | Phase 4's Codex and tooltips (step 7) move to phase 5, whose step 3 writes them for both phases: phase 5 changes the squads and the field that text would describe. Phase 4 merges into `saturn-1.70` after its PR review without them (Gilad, 2026-12-18). |
| 3293 | B: saving one of the player's designs over itself reprices every squad of it queued on the player's colonies, and every refit to it, at the new design's cost, keeping the production already spent; deleting a design is refused while a squad of it is queued or refitting to it, naming the colonies, as the ship designer does for ships. A queued squad is priced when it is queued and built from the design as it is when it is done, so a design changed in between came out at the old price. A, refusing to save over such a design too, was chosen first and dropped when the review of the fixes found it would mostly block the player's default design, which the garrison keeps queued (Gilad, 2026-12-18; from the phase 4 PR review). |
| 3294 | A: a vehicle's wreck starts to fade only once its 5 s of flames are over, counted from when it lands for an airborne one, even when its death ends the fight; before, the fight's last vehicle faded at once while its fire burned on, and an airborne one faded as it fell (Gilad, 2026-12-18; from the phase 4 PR review). Amends 3283. |
| 3295 | A: a colony that starts training squads (a barracks built, or a colony with one gained) starts the AI's refit check again, so squads on it that qualify refit there; squads on colonies that cannot train squads still never keep the check going (3162 kept). Counting them as waiting, which the PR review suggested, would run the check every turn while an AI holds a colony without a barracks (Gilad, 2026-12-18; from the review of the PR review's fixes). |
| 3296 | The planet's field is 250 x 120: its left 50 is a staging area where the attackers enter, and the 200 x 120 battlefield of 3271 lies to its right. A unit cannot stop in the staging area but moves on until it is out of it, it cannot fire from it, and nothing can fire into it (Gilad, 2026-12-18). The defenders never go into it (Claude, with the choice). |
| 3297 | Retreat comes in phase 6: a badly wounded squad may fall back into the staging area and launch to space from there (Gilad, 2026-12-18). [Designed in 3588-3625, 3627-3629, 3631-3638, 3643-3645, 3650-3655.] |
| 3298 | The colony screen gets a tab listing the troops on the planet, which the player toggles with the tile map, each row with a button that launches its squad, in place of the troops drawn on their tiles (Gilad, 2026-12-18). [Amended by 3313: the squads are drawn on their tiles again, and what the tab shows is decided later. Moved to phase 6 by 3318.] |
| 3299 | B: the field is drawn over the whole screen with the side panels folded into a bar, at 8.2 px a field unit on a 1920 x 1080 screen, a soldier's frame 55 px. The staging area adds 50 to its width at the same scale, so the field is wider than the screen and the view scrolls along it (Gilad, 2026-12-18; over A, the whole 250 x 120 on the screen at 6.8 px). [Amended by 3311: the field is fitted to the screen, with no scrolling. Amended by 3395: no bar.] |
| 3300 | A combat building on the field is 12 across, 75% of the zoomed tile's 16 (Gilad, 2026-12-18; over 16 and 10 across, from a sheet with 20 and 35 buildings). |
| 3301 | At most 35 squads a side on a planet, allies counting in their side's; the owner's side holds at most 35 less its combat buildings, at war or at peace. Replaces 3273 (Gilad, 2026-12-18). |
| 3302 | B: a ship that crashes on a combat building leaves its wreck in that building's place among the combat buildings; one that crashes on any other tile leaves it at that tile's spot on the battlefield (Gilad, 2026-12-18; over A, ships never crashing on a combat building, and C, the building gone from among the others while the wreck lies at its tile's spot). |
| 3303 | B: the combat buildings stand at the right end of the battlefield, after Roland's comment that a building's random tile would decide whether it meets the landing alone or backs the garrison: in columns of 5 rows 24 apart, the columns 20 apart, each building scattered up to 4 up or down so the rows do not read as lines, the block filled from the back of the battlefield's right quarter and growing left a column at a time; the guns in front, the combat buildings without weapons (the Planetary and Colony Shields) at the back. The other buildings are not drawn, but an event's building stays at its tile's spot, where squads walk to it. Replaces 3275 (Gilad, 2026-12-18; over columns 16 apart, from a sheet with 8, 20 and 35 buildings). |
| 3304 | Events and crash sites wait until the fight is over: while enemies are on the planet no squad goes for one, and once none are left a squad walks to the nearest and sets it off there (Gilad, 2026-12-18). |
| 3305 | When the defenders are gone and only allied invaders are left, the one with the most squads left takes the planet, and on a tie the one that landed first. Replaces 2820 A's rule of the most tiles held (Gilad, 2026-12-18). |
| 3306 | B: every living unit on the field, airborne ones included, has a black outline so it stands out on any ground: its sprite drawn in black behind itself, 1 px off on each of the four diagonals, as the game draws outlined text. Fallen bodies and wrecks have none (Gilad, 2026-12-18; over a drop shadow 2 px down and right, both together, and a soft halo, from a sheet on a green and an ice planet). |
| 3307 | A colony keeps training queued troops when its side is full, as in Jupiter: the queue counts two squads for each tile without a combat building, less every squad on the planet, and drops a queued troop only when that is used up; a finished troop with no room on its side launches to orbit (Gilad, 2026-12-19). Room on the field stays 3301's for landing, rebasing and refits. |
| 3308 | Until bombing on the field is designed (phase 5, step 1c): meteors and crashing ships kill no squad, a bomb on a combat building's tile hits no squad, and a bomb on any other tile hits one squad at war with the bomber, picked at random on the planet. A point to return to (Gilad, 2026-12-19). [Moved to phase 6 by 3318; replaced by 3681-3697.] |
| 3309 | The Codex entries and tooltips that phase 5 step 1a makes wrong are fixed with phase 4's and 5's in step 3, under 3292 (Gilad, 2026-12-19). |
| 3310 | A: at peace the combat screen shows the tile grid beside its side panels. When a fight starts on the planet, or when the screen opens during one, it switches at once to the field over the whole screen, with the panels folded into a bar under the game's top bar (3299): Land All, Launch All, Bombard and an In Orbit button that drops the In Orbit list under it. A click on the grid of a planet with squads opens the field too. Escape, a right click or the field's close button brings back the grid and its panels, and the field does not open by itself again until the next fight starts; once a fight is over the field stays until it is closed. While a squad is dragged from the In Orbit list the field stays, and dropping the squad anywhere lands it, entering at its side's edge (Gilad, 2026-12-19; over C, the field at all times with the grid deleted, and B, A with the field growing out of the grid over half a second). [Amended by 3314 and 3315: a click on the grid no longer opens the field, and squads land by a double click, not by dragging. Amended by 3319: Escape leaves the combat screen. Amended by 3385: the switch is a dive of 0.9 s, and 2 s after a fight is over the field dives back to the grid by itself. Amended by 3390: a fade and a rise in place of the dive. Amended by 3395: no bar; the assets panel stays at the top left over the field.] |
| 3311 | The field is fitted to the screen instead of scrolling: the whole 250 x 120 under the bar, 7.25 px a field unit on a 1920 x 1080 screen, a soldier's frame 49 px. Amends 3299's 8.2 px and scrolling (Gilad, 2026-12-19: "the size of the map should change to fit that resolution"; over scrolling with the mouse at the screen's edge or the keys, a scroll bar, and dragging the field). |
| 3312 | An event's building, or a crashed ship's wreck not on a combat building, stands on the battlefield at its tile's spot: the tile grid's 7 columns spread over the battlefield's left three quarters, clear of the combat buildings up to 15 of them, and its 5 rows over the field's depth; a bigger block's front columns cover the spots of the rightmost tiles, which only changes how they are drawn. It is drawn as its icon with a shadow, on no pad (Claude, with the choice, 2026-12-19). |
| 3313 | The colony screen and the combat screen draw the squads on their tiles while the planet has no fight, as in Jupiter: the owner's side one squad to a tile without a combat building, which always fits since its room is 35 less its combat buildings and a planet has 35 tiles, and any other squad in a tile's second spot, none beyond that. The tile is for the screens only: a squad keeps its tile while it stays, and it is not saved. A click on a squad selects it and a right click launches it. During a fight no squad is drawn on the tiles. The troops tab of 3298 stays, and what it shows is decided later, perhaps fight statistics. Amends 3298; built in phase 5 step 1c (Gilad, 2026-12-19; the placement as Claude proposed it). [Amended by 3316: no squad on a combat building's tile, of any side.] |
| 3314 | The field opens only by itself, when a fight starts on the planet or when the combat screen opens during one; a click on the grid no longer opens it, and at peace a click on the grid selects the building under it, and from 1c the squad (3313), for the left panel. Amends 3310 (Gilad, 2026-12-19). |
| 3315 | A squad lands from the In Orbit list by a double click on it, or with Land All; dragging it out of the list goes, since where a squad is dropped no longer matters on the field. Amends 3310 (Gilad, 2026-12-19). [Amended by 3397: a row's Land button in place of the double click.] |
| 3316 | No squad stands on a tile with a combat building, of any side: the second spot of 3313 is on the tiles without one, and a squad on a tile where a combat building is finished moves to a free tile. Amends 3313 (Gilad, 2026-12-19). |
| 3317 | When a combat building leaves the owner's side with more squads than its room of 3301, its squads over the room launch into space, as a finished troop with no room does (3307): at the planet's next ground turn with no fight, the owner's own squads first, the last landed first, then its allies'. In place of the owner's squad over the room taking a second spot, as Claude proposed (Gilad, 2026-12-19; which squads and when as Claude proposed it). |
| 3318 | The colony screen's troops tab (3298) and bombing on the field (3308), the open parts of phase 5's step 1c, move to phase 6; step 1c ends with the squads on the tiles (3313, 3316, 3317) (Gilad, 2026-12-19). |
| 3319 | Escape on the field leaves the combat screen for the universe, during a fight or after it, as it does from the grid; a right click or the field's close button still closes the field and brings back the grid. Amends 3310 (Gilad, 2026-12-19). |
| 3320 | An automatic infantry design gets at most one heavy team: under 10% of combat buildings and vehicles among what the empires at war with it field none, from 10% one, and one at peace, so a squad of three teams keeps two for its main weapon. Amends 3093 and 3100 A for step 2's squads of 3 teams (Gilad, 2026-12-19; over keeping up to two). [Amended by 3380: counted from the enemy forces its own fights met.] |
| 3321 | A troop design that lists more teams than its body has, such as one saved when infantry squads had 5 teams or a design file edited by hand, is left out at load with a warning and shows in no list; the player deletes the old ones (Gilad, 2026-12-19; over keeping its first teams). |
| 3322 | The Spider Tank becomes the Opteris ground vehicle (Gilad, 2026-12-19; over Terran and Draylok). |
| 3323 | Each race's ground vehicle is unlocked by Armor (450) and its airborne vehicle by Fighter Theory (550), each for its own race only, as Colonization unlocks the races' infantry (Gilad, 2026-12-19; over both at Armor, and the airborne one at Reaction Drive). |
| 3324 | A new vehicle needs its idle frames and a picture; attack frames are to be removed from the combat (Gilad, 2026-12-19). |
| 3325 | The races' vehicles start with the numbers of the vehicle of their kind, the ground ones the Spider Tank's and the airborne ones the Ancient Assault Drone's, until the balance pass (3290); the Spider Tank gets 2 gear slots first, so its copies do too (Gilad, 2026-12-19; over giving each race its leaning now). [The balance pass gave the races' airborne vehicles their own speed and price and the drone 3 weapon slots, 3501, 3502.] |
| 3326 | Attack frames go from the combat now, for every troop: units show their idle frames while they fire, and the shots and their muzzle effects show the firing; the field, the grid and the panels draw idle frames only, so a body needs none (Gilad, 2026-12-19; over a fallback only for bodies without them). |
| 3327 | Each new vehicle has its idle frames, an icon and 2 wreck pictures (Gilad, 2026-12-19). |
| 3328 | Airborne vehicles keep 1 gear slot and get 2 weapon slots, the Ancient Assault Drone first and its copies after it (Gilad, 2026-12-19; over 2 gear slots). [The drone has 3 since 3502.] |
| 3329 | The Ancient Assault Drone's premade design keeps one weapon, its second slot empty, until the balance pass, so Remnant and event drones fire one Remnant Pulse Cannon (Gilad, 2026-12-19; over two). [Replaced by 3515: three.] |
| 3330 | The troops' attack frames, 194 pictures that nothing reads after 3326, are deleted from the game, and kept in the art archive outside the repository (Gilad, 2026-12-19). |
| 3331 | The races' vehicles, from a sheet of three names and looks each (airborne, then ground): Terran Federation Gunship, a squat armored VTOL with stub wings, downward thrust nozzles and a chin gun, and Federation Battle Tank, a low tracked tank with a long turret, both grey with the marines' red; Draylok Crescent Skimmer, a crescent flyer like their ships, purple and white with gold trim and glowing blade edges, and Draylok Skitter, a low six-legged lizard-like walker with a blade-cannon head; Opteris Beetle Gunship, a golden beetle shell like their ships with its wing cases open; Ralyeh Jellyship, a pale translucent jellyfish bio-craft with a cyan core and trailing tentacles, and Ralyeh Shrine Crawler, a war-altar on tentacle limbs carrying a glowing obelisk gun; Cordrazine War Orb, a bronze-plated orb in the masters' image whose one cyan eye is its gun, and Owlwok Stomper, a stubby owl-shaped two-legged walker with round sensor eyes and a gun under its beak; Vulfar Howler, a heavy armored brick with jet pods and a wolf-head prow whose jaws are the gun, and Vulfar War Wagon, a crude spiked six-wheeled armored truck with a gun on top; Kulrathi Kite Gunship, a war-kite flyer in gold lacquered plates with a banner, and Kulrathi Battle Sledge, a heavy tracked sledge with a blade plough and twin guns; Pollop Sky Skrode, a skrode lifted by a glowing seed bulb with a Pollop riding it, and Pollop Root Crawler, a plant walking on root legs under a blue shell with a thorn gun in front (Gilad, 2026-12-19; his own picks for the Kulrathi and Pollops ground vehicles, over the Ironclad and the Great Skrode). |
| 3332 | The Terran vehicles are made first, as the pilot for the races' art (Gilad, 2026-12-19; over the Opteris and the Kulrathi). |
| 3333 | ChatGPT paints one side-on master picture of each vehicle, from a pack of the game's sprites and the race's colors, and then its 2 wrecks in the same chat; its idle frames, 2 to 4, and its icon are made from the master (Gilad, 2026-12-19; over ChatGPT painting every frame, and over ComfyUI). [The ground vehicles' frames stand still since 3741.] |
| 3334 | On the combat screen the mouse wheel zooms the field toward the pointer, a little a notch, up to twice its size, and back to the whole field; a zoomed field moves by dragging it with the left button or with WASD or the arrow keys while the combat screen has the input, and never past its edges; the field's outline in its owner's color zooms with it, its close button and the bar stay as they are, and a field that closes forgets its zoom (Gilad, 2026-12-19; smooth over one step to twice, and dragging and WASD over dragging alone). |
| 3335 | A: a troop unlock makes a technology a ground-combat technology for the AI's research only when nothing else it unlocks gives it a type, as ground weapons leave a technology's type alone, so Fighter Theory stays a ship technology for every race though it unlocks the Terrans' gunship, and Armor stays a ground-combat one. B, the AI's ship-technology check reading every type a technology has, so a technology can be both a ship and a ground-combat one, comes with the balance pass, since 18 vanilla technologies already have both kinds, the hull technologies among them, and it moves how every AI climbs the hull line (Gilad, 2026-12-19; over B now and over unlocking the airborne vehicles at a ground-combat technology). [3922: A stays, after the galaxy runs of 4c.] |
| 3336 | An airborne unit's weapon with less than 10 range, such as claws or talons, reaches an airborne target: 3287 keeps such weapons from units in the air only when their wielder is on the ground or is a combat building. The Armory says such a weapon cannot hit airborne units only when the body being designed is not airborne (Gilad, 2026-12-19). |
| 3337 | Rebels rise as their race's soldier, whether an espionage operation or an agent raises them or an empire that cannot pay its way: the first troop type the empire can build that is not a vehicle, or the first vehicle if it has no other. Before, they rose as the first troop type it could build in file-name order, so a Terran empire past Armor raised Federation Battle Tanks and a Cordrazine one past Fighter Theory Cordrazine War Orbs (Gilad, 2026-12-19; over leaving it). |
| 3338 | A: a troop unlocked for one race only no longer counts as that race's own content of its technology, as a ground weapon, a hull, a building or a module for one race does: no other race can get the troop, whether by espionage, by spying or by trade. Before, the races' vehicles made Armor and Fighter Theory every race's own content, so espionage could leech neither from anyone, stealing either failed half the time, and either could be traded to an empire that already had it for nothing; now they are leeched, stolen and traded as on main (Gilad, 2026-12-19; over leaving it). |
| 3339 | The Codex and tooltips for phases 4 and 5, phase 5's step 3, move to the last phase, phase 6, as its last step, which writes them for phases 4, 5 and 6; phase 5 merges into `saturn-1.70` without them, as phase 4 did. Amends 3292 and 3309 (Gilad, 2026-12-19). |
| 3340 | Phase 5's step 3 becomes UI improvements, in place of the Codex; which ones is to be decided (Gilad, 2026-12-19). |
| 3341 | In the Armory a card's team or vehicle number stands at its top, above the team's soldiers or its vehicle (Gilad, 2026-12-19). [Amended by 3357: in the tab of the card's frame.] |
| 3342 | An empty slot names its kind inside its picture box, Weapons, Armor or Gear, with its number when the kind has more than one; a filled slot shows only its item (Gilad, 2026-12-19). [Amended by 3349: Weapon, Armor or Gear, with no number.] |
| 3343 | While an item rides on the cursor, the slots that can take it light up on their picture boxes (Gilad, 2026-12-19). |
| 3344 | The wider frames around the slots' picture boxes go, with the titles they held: the picture box is the slot, and it alone takes a click or a drop (Gilad, 2026-12-19). |
| 3345 | Each card shows its team's stats under its slots, damage per second, range, speed, armor, shield, healing a second and cost, so the player sees a team's numbers change where he puts its gear; the table under the cards goes. Reverses 3277 C (Gilad, 2026-12-19). |
| 3346 | The color panel sits above the Squad stats panel in the Armory's right column: the bodies, the colors, the squad's stats, then the building weapons (Gilad, 2026-12-19). [The building weapons now a button opening their own screen, 3359.] |
| 3347 | One color per squad again: a design has one color, which every unit of its squads wears wherever a squad is drawn, the field, the grid, the panels and the Armory. A click on a swatch colors the squad, and the chosen swatch is framed; Copy to all and Clear leave the color as it is. A design file holds it on a `Color=` line; the per-team `Colors=` line, never released, is no longer read. The panel is Squad color again. Reverses 3119 and replaces 3120-3122: with every squad on one field, a color picks out a squad, which three colors a squad would not (Gilad, 2026-12-19; Claude's proposal). |
| 3348 | A squad always wears its design's color: the hull color boxes (Your Hull Color, Opponents' Hull Color) do not touch troops, and squads of automatic, premade and AI designs keep the art's own colors (Gilad, 2026-12-19; over the boxes giving them their empire's color). |
| 3349 | An empty slot's box names just its kind, Weapon, Armor or Gear, with no number, in the print size of the panels, or in the small one where that does not fit. Amends 3342 (Gilad, 2026-12-19). |
| 3350 | B: a card's team stats stand in two columns in the panels' print size, damage, range, speed and armor on the left and shield, healing and cost on the right (Gilad, 2026-12-19; picked from a sheet of three over the small one-column rows of 3345 and one larger column in the middle of the card). |
| 3351 | A vehicle is drawn larger on its Armory card, cut to its solid pixels and as large as the card allows: from copies of its idle frames at twice their size (`LargeIdlePath`), which the 15 race vehicles get from their master pictures, or from its idle frames at up to twice their size for a vehicle without them, as the Spider Tank and the Ancient Assault Drone (Gilad, 2026-12-19). |
| 3352 | An empty slot's name is in bold, in the panels' size of print or, where that does not fit, the small one. Amends 3349 (Gilad, 2026-12-19). |
| 3353 | A card's team stats begin with the team's hit chance, its main weapon's with its gear's aim as the fight counts it, above its damage per second, and the second column begins with its armor: hit chance, damage, range and speed on the left, armor, shield, healing and cost on the right. Amends 3350 (Gilad, 2026-12-20). |
| 3354 | The hint under the Armory's cards ("Click an item in the list to pick it up...") goes, and its text with it (Gilad, 2026-12-20). |
| 3355 | An Armory card draws four lines in its frame's color: one between its pictures and its Weapon slots, one between its Gear slots and its stats, one between its stats and its Close in box, and one down between its two stat columns. D of the preview sheet, with the line above the slots added (Gilad, 2026-12-20). [Amended by 3357: the frame is now the panels' brown one; the lines keep their blue-gray.] |
| 3356 | The Rail Rifle moves from Kinetic Weapons to Magnetic Artillery, beside the Mass Driver, so the militaristic races, for whom Kinetic Weapons is a starting technology, no longer have it from the first turn (Gilad, 2026-12-20). |
| 3357 | An Armory card is framed as the screen's side panels are, the brown panel frame, with its team or vehicle number in the frame's tab, in the panels' tab font, in place of the thin blue-gray outline and the number in print at its top. B of the preview sheet. Amends 3341 and 3355 (Gilad, 2026-12-20). |
| 3358 | The line above the Armory's cards naming the body, airborne or not, its units and its teams or slots ("Space Marine: 12 soldiers in 3 fireteams") goes, and its four texts with it: the cards and the body list show the same. The cards stay where they were, under an empty band, not moved up to the side panels' tabs (A of the preview sheet) (Gilad, 2026-12-20). |
| 3359 | Building weapons leave the Armory for a screen of their own, opened by a Building weapons button under the Squad stats; the Armory's gear tabs read WEAPONS, ARMOR and GEAR, its Buildings tab and building weapons panel gone. The screen lists the building weapons on the left with the Active Item panel under them, the slots in the middle as rows in one panel with Execute and Cancel under them (B of the preview sheet), and Statistics on the right. Replaces 3113's panel and 3116's tab (Gilad, 2026-12-20).[Amended by 3418: a page of the Armory under its Building weapons tab, the button gone.] |
| 3360 | The screen has as many slots as the game's largest building has weapon slots, at most five, three in vanilla; a building with more starts over at slot 1, its sixth slot firing slot 1's weapon and its seventh slot 2's (Gilad, 2026-12-20). |
| 3361 | A slot holds a weapon or one of three automatic settings, listed first and dragged onto a slot as a weapon is: Balanced automatic, the best against the enemies' mix of soldiers and vehicles, Infantry automatic, the best against soldiers, and Vehicle automatic, the best against vehicles; at peace each takes the strongest. At the start slot 1 is Balanced, slot 2 Infantry, slot 3 Vehicle and slots 4 and 5 Balanced, the AI's picks of 3114, which the AI keeps. A right-click sets a slot back to its first setting. Replaces 3115's Automatic (Gilad, 2026-12-20). [Amended by 3374: at peace too each picks by its focus; by 3378: slots 4 and 5 start Infantry and Vehicle; by 3379: Balanced takes the best all-rounder; by 3380: from the enemy forces its own fights met.] |
| 3362 | An automatic slot takes a better weapon for its focus as soon as the empire has it, with no switch to wait for (Gilad, 2026-12-20). |
| 3363 | Execute switches every combat building of the empire to the screen's slots 25 turns later, times the production pace (50 turns at pace 3), all at once and at no cost; a building fighting keeps its weapons until its fight is over (3118). Executing again starts the wait over with the new slots, executing the slots the buildings have drops it, and Cancel drops it too, with the changes not executed. A building finished meanwhile switches with the rest; one captured takes its new owner's slots at once. Leaving the screen with changes not executed asks to execute or discard them. Amends 3117 (Gilad, 2026-12-20). |
| 3364 | While a switch waits, a flashing gold line at the top of the screen gives its turns left, and each slot it will change shows in gold with what the buildings fire now (Gilad, 2026-12-20). |
| 3365 | The screen's Statistics panel gives the empire's total of combat buildings, then lists each planet with combat buildings: its picture, its population and its most, its number of combat buildings and their total weapon slots. A click on one leaves the screen and the Armory for its colony screen (Gilad, 2026-12-20). |
| 3366 | The screen's Active Item panel shows a weapon's numbers as the Armory's does, without its cost, since arming buildings costs nothing, and as before without its speed and guidance; each slot row gives its weapon's damage per second against soldiers and against the enemies' vehicles, and its range (Claude's proposal, approved by Gilad, 2026-12-20). [Amended by 3374: the two in one line, DPS (soldiers/vehicles).] |
| 3367 | The note under the Building weapons screen's Execute and Cancel buttons is in bold, and the slot rows get no green outline while a weapon rides on the cursor, since every listed weapon fits every slot; the Statistics panel's first line reads Total combat buildings (Gilad, 2026-12-20). |
| 3368 | The Building weapons screen's Execute and Cancel stay in place, grayed out when there is nothing to do, as the Armory's Refit is: Execute lights up when the slots differ from those set or waiting, Cancel when a switch waits or slots were changed and not executed (Gilad, 2026-12-20). |
| 3369 | In the Armory and on the Building weapons screen an item is no longer dragged out of the list: a click picks it up, it rides on the cursor and a click on a slot puts it there, again on more slots, until a right-click lets it go. Reverses 3149's dragging (Gilad, 2026-12-20). |
| 3370 | While an item rides on the cursor, the slot under it that can take it is framed in white, a card's slot in the Armory over its green outline (3228) and a slot row on the Building weapons screen, in a thin 1-pixel frame (Gilad, 2026-12-20). |
| 3371 | A ground weapon has two damages: soft damage against soldiers and creatures, hard damage against vehicles (a body with `TargetType` `Hard`, airborne ones too) and combat buildings. A shot gets the one for its target when it is fired; a beam burns with the one for what it burns at each moment, after a swing too (Gilad, 2026-12-20). |
| 3372 | They are `GroundDamageSoft` and `GroundDamageHard` in the weapon's file, in place of `DamageAmount`, which ground weapons no longer read: Saturn is not out, so no mod has ground weapons yet. One left out is 0, and the weapon does nothing to that kind of target; a weapon with neither is reported at load and cannot be carried or fired by a building (Gilad, 2026-12-20). |
| 3373 | Armor and armor piercing stay as they are, taken off after: a hit deals its soft or hard damage, then loses the target's armor less the weapon's armor piercing. Damage technologies raise both, and a critical hit still ignores armor (Gilad, 2026-12-20). |
| 3374 | The screens show both as soft / hard: the Armory's Active Item panel "Damage (soft/hard)" ("Damage a second (soft/hard)" for a beam) and "DPS (soft/hard)", a card's team and the squad's stats "DPS (soft/hard)", as do the colony screen's troop panel and the combat screen's troop and building panel ("12.5 / 12.5"), and the research popup "2 / 2 damage per shot (soft/hard)". The Building weapons screen's slot rows give one line, "DPS (soldiers/vehicles)", in place of Vs soldiers and Vs vehicles (3366). Infantry automatic picks by soft damage, Vehicle automatic by hard damage through the enemies' vehicles' armor and Balanced by both, weighed by the enemies' share of vehicles, at peace too, half and half and with no armor there, where before every automatic slot took the strongest at peace; the AI arms its main infantry teams by soft damage and its heavy team by hard, a vehicle by the average of the two, and a vehicle's other weapon slots with the best weapon for the other kind of target, by hard damage for buildings first and soft for troops first, when it adds to the average that lands (Gilad's "DPS (soft/hard)" and slash; the picks Claude's proposal, approved by Gilad, 2026-12-20). [Amended by 3379: Balanced takes the best all-rounder, not weighed by the mix.] [Amended by 3801: the main teams take a weapon aiming at troops first when one fits; by 3802: a vehicle's other slots aim first at the kind its main weapon does not.] [Amended by 3873: the research screen gives a description, not numbers.] |
| 3375 | Among units, a weapon whose hard damage is higher goes for vehicles first and one whose soft damage is higher for soldiers: a moving unit picks among the 3 nearest of that kind, a unit that stands and a combat building at random among that kind in reach, and either picks among all the others when none of that kind is there. With both alike, as before. Units or the combat building first stays with `GroundTarget` (Gilad, 2026-12-20). [Amended by 3470: vehicles first above 5 times the soft damage.] [Amended by 3893: a unit on the move picks among the 3 nearest only with no enemy in reach.] |
| 3376 | A squad's strength counts the average of its soft and hard damage per second in the reference fight (Gilad, 2026-12-20). |
| 3377 | Every vanilla ground weapon, the creatures' too, gets soft and hard damage equal to its old damage, so nothing changes in play until the balance pass sets them apart (Gilad, 2026-12-20). [Step 4c part 4 set them apart.] |
| 3378 | Combat buildings' weapon slots start as Balanced, Infantry, Vehicle, Infantry and Vehicle automatic, which the AI keeps: slots 4 and 5 Infantry and Vehicle in place of 3361's Balanced and Balanced. A building with one slot, such as the Bunker, fires Balanced's weapon (Gilad, 2026-12-20). |
| 3379 | Balanced automatic takes the best all-rounder: the weapon whose weaker side, its soft damage per second or its hard damage per second through the enemies' vehicle armor, is strongest, a tie going to the higher average of the two, then by name, so a building with one slot can hurt both kinds; not weighed by the enemies' mix (A), nor the best average (C), which can pick a weapon that hurts one kind only. At peace through no armor. Amends 3374 (Gilad, 2026-12-20; B of Claude's three). [Amended by 3796: the weaker side of its reference fights.] |
| 3380 | No godsight: an empire counts only the enemy forces its own ground fights have met. When a fight starts, a squad joins one or a combat building is finished during it, and every 5 s while it lasts, each empire there notes every squad of an empire it is at war with, soldiers or a vehicle with its armor, and an invader notes each combat building standing there, each once per fight whether its squads or its buildings fought it; a squad that leaves and lands again is met again. It keeps the last 30 per enemy, saved with the empire; factions are neither noted nor note. The building picks' vehicle armor and the AI's heavy teams read only what it remembers of the empires it is at war with now: before it has met anything of them, 0.75 armor (5 since step 4c part 4, on the new scale), and one heavy team as at peace. Replaces the count of every squad on the enemies' planets and ships (3093, 3114); the share, armor and heavy-team count saved with the empire go, worked out again at load from what it met (Gilad, 2026-12-20; option 2 of Claude's two, with its four parts). |
| 3381 | A unit backs away from its target at half its speed while the target is nearer than where the unit stops, its weapon's effective range if its team closes in and its max range if not, until the target is that far again. Only from a target that can walk in, a unit with a weapon and a speed above 0: one that never moves does not try to come closer, and neither does a building. It fires on the move as it does, losing the moving-fire penalty unless guided or `Stabilized`; it never backs into the staging area or off the field, and stands where it can back no further. Only its first weapon's target counts; a squad's strength does not count it, the reference fight's target standing still (Gilad, 2026-12-20). [Amended by 3383: not while the target is within 10. Amended by 3386: at three quarters of its speed.] [Amended by 3769: the rating's reference fight backs away as the field does.] |
| 3382 | No miss sounds in ground combat: a shot that misses still sounds as it is fired, but makes no sound where it lands, on the field and on the grid. The `sd_troop_attack_miss` sound stays in the audio list for mods (Gilad, 2026-12-20). |
| 3383 | A unit whose target is within 10 of it stops backing away: the two are in melee, and it stands and fights. Amends 3381 (Gilad, 2026-12-20). [Amended by 3486: within 5.] |
| 3384 | While the combat screen shows a planet whose fight goes on, unpaused, distant blasts sound now and then in the background, all three kinds of Claude's samples together: near (the `Explo1` sounds, quiet), muffled with a short echo and far, a low rumble with a long tail. Each kind sounds at random between its own least and most time after the last of its kind, 15 to 30, 9 to 18 and 7 to 14 s, never two within 2 s of each other, the first 2 s or more after the fight starts; the timing is the screen's own, not the game's random numbers (Gilad, 2026-12-20; A, B and C together). [Amended by 3387: louder, and in the Explosions audio category.] |
| 3385 | The combat screen dives between the grid and the field (A of Claude's four, over B a sensor scan, C blast doors and D the tiles folding away): over 0.9 s the grid zooms in toward the ground as it darkens, and the field, taking its place at the darkest, settles in from 82% of its size as it brightens; the panels and the bar stay as they are and change places at the darkest. When a fight is over the field stays 2 s, then dives back to the grid the same way, unless it was closed during the fight; a fight starting again before the field has gone keeps it. Replaces 3310's field staying after a fight until it is closed (Gilad, 2026-12-20). [Amended by 3389: the field appears through the fading grid, with no darkening between them. Amended by 3390: no dive; the map fades away and the field fades in rising into place.] |
| 3386 | A unit backs away at three quarters of its speed, not half. Amends 3381 (Gilad, 2026-12-20). |
| 3387 | The distant blasts are louder, about 1.7 times (cue volumes 0.28, 0.45 and 0.57), and move to the Explosions audio category, so the fight's shot sounds, which fill the Ground category now that every shot sounds (3388), cannot crowd them out. Amends 3384 (Gilad, 2026-12-20). |
| 3388 | Every shot sounds its fire cue as it is fired, on the field and on the grid, however many fire at once: the screen's limit of one fire sound every 0.25 s goes, and only the audio categories' own limits on new sounds a frame and sounds at once remain. A hit on the grid still sounds at most every 0.25 s. Amends 2967 A (Gilad, 2026-12-20). [Amended by 3514: a salvo's shots as its `SalvoSoundInterval` says.] |
| 3389 | The dive morphs into the battlefield: as the grid zooms in and fades, the field appears through it, settling in from 82% of its size, with no darkening between them. Each view is drawn into a picture of its own at the start of the frame and the two are blended. The field opens as the dive starts, so it takes the fight's shots, and closes as the dive back ends; the panels and the bar change places halfway, and closing the field during a dive ends it. Amends 3385 (Gilad, 2026-12-20). [Replaced by 3390: a fade and a rise in place of the dive; the two pictures and the blend stay.] |
| 3390 | No dive: when a fight starts the planet's map and its grid fade away and the field fades in, rising into place from a tenth of its height below, over 0.9 s, the map gone by 60% of it and the field fading in from 30%; when the field goes back after the fight it fades as it sinks while the map fades back in. The two pictures, their blend, the field opening as the switch starts and the panels and the bar changing places halfway stay as in 3389. Replaces 3389's zooms (Gilad, 2026-12-20). [Amended by 3391: the map fades out as the field fades in, at the same time.] |
| 3391 | The map and its grid fade out while the field fades in, at the same time over the whole switch, one as much as the other, in place of 3390's map gone by 60% and field from 30%; the field still rises into place as it fades in. Amends 3390 (Gilad, 2026-12-20). |
| 3392 | The field has no dark box behind it: around the field the universe shows, as it does around the grid (Gilad, 2026-12-20). |
| 3393 | While a planet view is open, the colony screen or the combat screen, the camera stays over the planet as it moves along its orbit, and glides in to where the planet is now rather than where it was when the view opened. It follows the planet the view shows, not the selected planet, which opening the colony screen cleared, so the camera stood still and the planet drifted away (Gilad, 2026-12-20). |
| 3394 | A fight starting during the switch back to the grid turns the switch around from where it is, the field coming back with no jump, in place of stopping it at once. Amends 3385 (Gilad, 2026-12-20; from the review). |
| 3395 | The combat screen's Orbital Assets panel and its In Orbit list become one assets panel at the top left, over the grid and over the field alike, and the field's bar goes; on the grid the squad and building details move under it. It has three tabs, as the Armory's equipment list has and in the same brown: Surface, the player's squads on the planet, Space, those in orbit that can land, and Bombers, each title giving its count. It opens on Space when squads of the player's are in orbit, else on Surface, and then stays on the tab the player picks. Amends 3299 and 3310 (Gilad, 2026-12-20; the counts and the tab it opens on as Claude proposed them). |
| 3396 C | A squad's row gives its picture, its design's name (its body's when it has none) in its empire's color, its level and strength under it in gold, and on the Space tab its ship's name. From a sheet of three, C, a large strength with the level beside it, the level and strength then moved under the name (Gilad, 2026-12-20). |
| 3397 | Each squad's row has a button in place of the double click: Launch on the Surface tab, Land on the Space tab. A button stays in place, grayed out, while its squad cannot: Launch while the squad is in a fight or landed this turn, Land while the planet has no room for another of the player's squads or the war with its owner is less than 5 turns old. Amends 3315 (Gilad, 2026-12-20). |
| 3398 | Land on a squad aboard a lone troop ship, or a ship with no troop bays, sends that ship down to land its squads, as Land All does; the double click launched an assault shuttle only, so it did nothing for them. A ship with troop bays still launches one shuttle with the squad (Claude, 2026-12-20, found building 3397). |
| 3399 | Under each tab's list, inside the tab's border, is its button for all: Launch All on Surface, Land All on Space and Bombard All on Bombers, each shown only on its tab (Gilad, 2026-12-20). |
| 3400 | The Bombers tab lists, when another empire holds the planet, the player's ships with bomb bays in its system within 15,000 of it, as Bombard counted them. A row gives the ship's picture, its name in its empire's color and, in gold, its ordnance and, while it bombs the planet, Bombarding, with a Bombard button that reads Cancel while it bombs the planet and then calls it back to orbit. Bombard All, once Bombard, orders every one to bomb the planet, or calls them all back while any is bombing it (Gilad, 2026-12-20; the row's ordnance and Cancel as Claude proposed them). |
| 3401 | Over the field an arrow at the right end of the assets panel's tab row folds the panel to its tabs, to see the field under it; the other arrow, or a click on another tab, opens it again. On the grid the panel is always open, with no arrow, and over the field again it is folded or open as it was left (Gilad, 2026-12-20; the arrow's place, the tab click and keeping it as Claude proposed them). |
| 3402 | The assets panel's list holds 5 rows on a screen up to 1200 px high and 7 on a taller one, the panel growing to fit, and the panel is 470 px wide, so the tabs keep one row with two-figure counts and the arrow (Gilad, 2026-12-20; the 1200 px and 7 rows as Claude proposed them). |
| 3403 | A barracks or sickbay is set in the ship designer to the Doctrine or to a design by name. The Doctrine replaces Dynamic and a body's current design: a saved ship design with either follows the Doctrine. A design by name is always used, even once obsolete, while the empire can build it; the designer's list leaves obsolete designs out (Gilad, 2026-12-21). |
| 3404 | A troop design named by a barracks of any of the player's saved ship designs, or of a design a ship of the player's is built to, or held in a Doctrine slot, cannot be deleted; the Armory's refusal names the ship designs, or the slots to take it out of first (Gilad, 2026-12-21). |
| 3405 | The Troop Doctrine screen, opened by a Troop Doctrine button in the Armory under Building weapons and made as the Building weapons screen is: the designs on the left with Troops and Vehicles tabs, the three automatic settings first; 5 infantry slots and 5 vehicle slots, each a design or Balanced, Infantry or Vehicle automatic, which take the buildable design, not obsolete, strongest against both, against soldiers by its soft damage, or against vehicles by its hard damage through the armor of the enemy vehicles the empire's own fights met (at peace by its hard damage alone), its strength counting how long it lasts too; both columns start Balanced, Infantry, Vehicle, Infantry, Vehicle, as the building slots do (Gilad, 2026-12-21).[Amended by 3418: a page of the Armory under its Troop Doctrine tab, the button gone.] [Amended by 3768 and 3769: by each design's reference fights, the armor and shields met at war in place of the empire's own.] |
| 3406 | A ship's squads under the Doctrine: as many vehicles as Dynamic gave, those beyond its troop bays up to their number, from vehicle slots 1, 2, 3 and so on, and the others from infantry slots 1, 2, 3 and so on, starting over after slot 5; squads by name come first and their vehicles count against the bays. Lone troop ships, which carry launched squads, have no barracks and are left alone (Gilad, 2026-12-21). |
| 3407 | Changes on the screen are a draft. The Statistics panel gives the production cost of the refits, the ships and squads aboard that differ from the draft, and each ship design with its refits; Execute makes the draft the Doctrine and marks those squads for the squad refit, Cancel drops the draft, and new ships follow the Doctrine executed. Squads on planets are not refit by it (Gilad, 2026-12-21). |
| 3408 | When research changes what an automatic slot picks, new ships take the new pick and every squad aboard that differs is marked for refit at once, with no quarter-stronger rule and no tenth at a time; research that changes no pick marks nothing (Gilad, 2026-12-21). |
| 3409 | AI empires always use their Doctrine, a design named on their ships ignored as on their hangars, its slots kept at the start's settings as their building slots are (Gilad, 2026-12-21). |
| 3410 | A Garrison tab on the Troop Doctrine screen: one infantry slot, one vehicle slot and a slider for the vehicles' share of a planet's squads, and auto garrison trains the kind under that share. Squads on planets are not refit automatically, and the AI does not use auto garrison (Gilad, 2026-12-21). |
| 3411 | Layout A: the infantry and vehicle slots side by side in two columns of five under Ships and Garrison tabs, each slot with its number, its body's picture, its setting (gold while changed, with what ships use now under it), the design an automatic setting picks, and the design's strength against soldiers / vehicles and its cost (Gilad, 2026-12-21, over B's one list of ten; sheet phase5/doctrine). |
| 3412 | The garrison's two slots start Balanced automatic and the slider runs from 0 to 100% in steps of 5%, starting at 25%. A planet trains a vehicle while one more keeps its vehicles at or under the share, else infantry, so at 25% it trains three infantry squads and then a vehicle. On the Garrison tab the Statistics list the planets with auto garrison, each with its garrison size and the infantry and vehicles on it (Claude, with the sheet, 2026-12-21; Gilad took layout A with them). |
| 3413 | The AI's Doctrine picks among its bodies, each in the design the AI builds for it (3188), so a refit comes back in the AI's choice of when it is done and is never paid twice. Squads aboard an AI ship with barracks follow the Doctrine only, no longer 3129 A's quarter-stronger refit or 3158's tenth, which keep the AI's planets and lone troop ships (Claude, 2026-12-21, found by a test while building 3409). |
| 3414 | Execute stays lit while a squad aboard differs from the Doctrine without its refit mark, and orders those refits from either tab, so the refit totals show on both (Claude, 2026-12-21). |
| 3415 | A squad marked for an automatic design is marked by its body, `*` and the troop type in its `RefitTo`, so a refit may change its body, as a design by name could already (Claude, 2026-12-21). |
| 3416 | A ship's squads are matched to what its barracks give it, each squad first to its own design, then by loadout, and a squad left over refits first to the design it is marked for, then to one of its own body, then to any; a squad that matches again loses its mark when the Doctrine is executed or research marks squads, and Execute stays lit while one carries such a mark (Claude, 2026-12-21, from the review: a squad marked for a design the player executed and then went back from would still fly off to refit to it, and two vehicles could swap bodies at a body-change price). |
| 3417 | Auto garrison trains only a design the empire can build, so an empire with no troop body it can train trains none, as before 3410 (Claude, 2026-12-21, from the review). |
| 3418 | The Armory is one screen of three pages, Troop designs, Building weapons and Troop Doctrine, picked by tabs, the side panels changing with the page, and gets a title bar as the Ship List and Empire Management screens have, made longer: from the left edge to the top bar's Main Menu button, ARMORY on its left and the three tabs on its right as the top bar's buttons, the open page's red as the top bar's red buttons and not clickable, the others gold (A of the preview sheet). The Building weapons and Troop Doctrine buttons under the Squad stats go, and the Troop Doctrine page drops its own heading. Amends 3359 and 3405 (Gilad, 2026-12-21). |
| 3419 | Changes not executed on the Building weapons or Troop Doctrine page are kept while another page is open, switching pages asking nothing, and a troop design in the Doctrine's changes cannot be deleted meanwhile, as one in the Doctrine cannot (3404); leaving the Armory from any page, by Escape, the close button, the top bar or a planet in the Statistics, asks once whether to execute them, both pages' changes in one question, after the question about an unsaved troop design, whose Save goes back to the Troop designs page. A Doctrine executed and its page opened again before the sim thread has run it shows it, Execute grayed until then (Claude, 2026-12-21). |
| 3438 | Ground armor piercing works as levels against a resist, as on ship modules: a shot whose weapon's piercing level is above its target's AP resist ignores the target's whole armor, and otherwise the whole armor comes off its damage. A unit's resist is its body's plus that of every piece it wears, added up, as its armor is. Critical hits still ignore armor (3373), a personal shield still takes every hit first and piercing does nothing to it (3176), and a beam meets the same rule each second (3198). Replaces 3170's point-for-point piercing and the "less the weapon's armor piercing" of 3373 (Gilad, 2026-12-21). |
| 3439 | The resist is `UnitAPResist` on a troop type, beside `UnitArmor`, and `APResist` on an armor or gear piece and on a combat building, as on ship modules; left out, 0 (Gilad, 2026-12-21). |
| 3440 | `GroundArmorPiercing` is a whole-number level, as a ship weapon's `ArmorPen` is; the armor piercing technologies still add +1 (Armor Piercing) and +2 (Armor Phasing) to kinetic ground weapons (3174) (Gilad, 2026-12-21). |
| 3441 | Piercing as levels is built in phase 5 step 4c; every vanilla value is set again in the balance pass, step 4 (Gilad, 2026-12-21). |
| 3442 | Ground armor is whole numbers: a piece's `Armor`, a body's `UnitArmor` and a combat building's `GroundArmor` (Gilad, 2026-12-21). |
| 3443 | The balance pass starts from 10 HP a soldier, 100 a ground vehicle and 60 an airborne vehicle. Replaced by 3444 (Gilad, 2026-12-21). |
| 3444 | The balance pass starts from 20 HP a soldier, 200 a ground vehicle and 120 an airborne vehicle, against 10, 50 and 60 today. Replaces 3443 (Gilad, 2026-12-21). |
| 3445 | The vanilla armor pieces' armor, in the order of their technologies (Armor Theory, Advanced Materials, Ceramic Armor, Composite Armor, Crystal Armor): the infantry pieces, Flak Vest, Heavy Plate, Ceramic Vest, Composite Vest and Crystal Weave, 1, 2, 3, 4 and 5; the vehicle pieces, Vehicle Plating, Heavy Reactive Plates, Ceramic, Composite and Crystal Hull Plates, 5, 10, 15, 20 and 25. The infantry values are replaced by 3456 (Gilad, 2026-12-21). |
| 3446 | Body armor: the ground vehicles' `UnitArmor` is 5 and the airborne vehicles' 0 (Gilad, 2026-12-21). |
| 3447 | The armor pieces' `APResist` is 0, 1, 2, 3 and 4 in the same order, the infantry and the vehicle pieces alike (Gilad, 2026-12-21). |
| 3448 | Every body's `UnitAPResist` is 0, so a vehicle's resist is that of its plates, and kinetic piercing 4, vanilla's best with both technologies, pierces every tier below the Crystal pieces (Gilad, 2026-12-21). |
| 3449 | An airborne unit takes every speed penalty twice (Gilad, 2026-12-21). [Replaced by 3487.] |
| 3450 | The penalties it takes twice are its weapons' as well as its pieces', every negative `GroundSpeed`; a bonus counts once (Gilad, 2026-12-21). [Replaced by 3487.] |
| 3451 | The factor is a troop-type field, `SpeedPenaltyFactor`: left out, 2 on an airborne body and 1 on any other (Gilad, 2026-12-21). [Replaced by 3487.] |
| 3452 | Base speeds: the ground vehicles 10 and the airborne vehicles 20, against 3.5 and 4 today; infantry stay at 5 and the creatures as they are (Gilad, 2026-12-21). [The races' airborne vehicles 30 and the drone 40 since 3501, and every airborne vehicle 25 since 4051.] |
| 3453 | A combat building's whole-number `GroundArmor` is 5 when left out, as a tank body's, and 10 on the Outpost, the Ion Cannon and The Underhive Smugglers, which have 1 to 1.25 today (Gilad, 2026-12-21). |
| 3454 | Step 4c commits every vanilla value decided for it together with its code: the pieces' armor and resist, the bodies' armor and resist, the combat buildings' armor, HP and speeds, since 4c also sets each weapon's damage against them; the balance pass changes them after (Gilad, 2026-12-21). |
| 3455 | The creatures: a Skeleton has 10 HP and armor 2, an Antlion 30 HP and no armor and a Wyvern 60 HP, against 7, 33 and 50 today (Gilad, 2026-12-21). [Doubled by 3901: 20, 60 and 120.] |
| 3456 | The infantry armor pieces' armor is 2, 4, 6, 8 and 10, in 3445's order: the Flak Vest, Heavy Plate, Ceramic Vest, Composite Vest and Crystal Weave. Replaces 3445's 1 to 5 for infantry (Gilad, 2026-12-21). |
| 3457 | Each vanilla weapon's soft and hard damage keep today's damage after armor, as a share of HP, against the armor of the weapon's own era, the armor tier whose technology costs no more than the weapon's: new damage = (today's damage - today's era armor) x HP growth + the new era armor, soft against soldiers (HP x 2) and hard against ground vehicles (HP x 4), with no armor added back where the weapon pierces its era's resist (the Plasma Thrower), rounded to whole numbers. Fire rates, hit chances and ranges stay as they are (Gilad, 2026-12-21). |
| 3458 | Infantry weapons keep the formula's hard damage, above their soft: the same small share of a tank's HP per hit as today (Gilad, 2026-12-21). |
| 3459 | Buildings have HP only, as ground units do, with no `Strength` or `CombatStrength`: 40 times today's `Strength`, 4 times the field's 10 HP a point (Gilad, 2026-12-21). |
| 3460 | The field is `GroundHP`, beside `GroundArmor` (Gilad, 2026-12-21). |
| 3461 | A true/false `Attackable` marks a building troops fight, in place of a `CombatStrength` above 0, on the same 18 vanilla buildings. Standing in the fight, having field weapon slots and counting as military follow from it as they followed from `CombatStrength` (Gilad, 2026-12-21). |
| 3462 | Bombs' damage to buildings and buildings' repair are multiplied by 40, so bombing and repair keep today's pace until phase 6 reworks bombing (Gilad, 2026-12-21). [Amended by 3688 and 3691: a bomb takes its hard damage less the building's armor; repair keeps 40 HP a point.] [A point of repair is 80 HP since 3904.] |
| 3463 | A mod's old `Strength` and `CombatStrength` are not read in place of `GroundHP` and `Attackable` (Gilad, 2026-12-21). |
| 3464 | The squad strength rating and the AI's choice of armor and gear count armor against a reference shot of the new scale, one for each kind of target: 12 against soldiers and 60 against vehicles. The squad references scale with the new HP and damage, 200 HP and 10 damage a second, when the vanilla values come in, so a fresh Space Marine squad keeps its rating (Gilad, 2026-12-21). [Amended by 3517: with part 4's values it rates about 26, and that stands.] [The reference squad's HP is 400 since 3904.] |
| 3465 | A hit no stronger than the armor is deflected, and only a critical hit skips armor; so the rating counts what of the reference shot gets past the armor plus its critical hits, 5% of shots, at full damage, in place of letting a tenth of any shot through (Gilad, 2026-12-21). |
| 3467 | The Heavy Disruptor, an infantry gun against vehicles and combat buildings, comes with Massive Disruptors for every race (Gilad, 2026-12-22, from the balance sheet). |
| 3468 | Its numbers are the sheet's: soft 10, hard 70, armor piercing 2, crit 7%, shield pen 5%, hit 55%, every 3.5 s, shots at 200, range 35-65, slowing its carrier by 0.5, cost 9, combat buildings first, with the `heavydisruptor` sound and a green tracer (3505, 3506, 3513) (Gilad, 2026-12-22). [Amended by 3798: it aims at no target first; by 3800: soft 15, range 55-70; by 4053: the `disruptor` sound.] |
| 3469 | The beam rifles are all-rounders: the Fusion Beam Rifle's hard damage 30 and the Phasor Beam Rifle's 40 a second (Gilad, 2026-12-22). |
| 3470 | A: a weapon goes for vehicles first when its hard damage is above 5 times its soft, the strength rating's reference shots, 60 against 12, and for soldiers first when below; right on the line, as before. Amends 3375 (Gilad, 2026-12-22, over hard above soft). |
| 3471 | A squad's size is its troop type's `TeamCount`, in place of `Soldiers` and `UnitCount`: 4 soldiers a team and 1 vehicle a team, 3 teams when left out. Every soldier fires at his weapon's own rate and pays for his gear in full, and a soldier whose type gives no `UnitHP` has 20, a ground vehicle 200 and an airborne one 120, in place of the HP from `Strength` (Gilad, 2026-12-22). [40, 400 and 240 since 3901.] |
| 3472 | Creatures come 4 to a team, as soldiers do: the Skeleton 5 teams, the Antlion 4 and the Wyvern 3 (Gilad, 2026-12-22). |
| 3473 | Every vanilla troop type writes its `TeamCount`, 3 too where it is the default (Gilad, 2026-12-22). |
| 3474 | The armor and equipment values set in the balance sheet: the infantry vests' speed -1, -1, -1.5, -1.5 and -2 and cost 0.5, 0.75, 1, 1.25 and 1.5; the vehicle plates' speed -0.5, -1, -1.5, -2 and -2.5 and cost 3, 4.5, 6, 7.5 and 9; Jump Jets +4; the Scope cost 1; the Personal Shield 10 points and speed -0.5; the Heavy Personal Shield 25 points, recharge 2, speed -1 and cost 3.5; the Vehicle Shield Projector 30 points and speed -1; the Heavy Vehicle Shield 80 points and speed -2; the Medkit 0.5 HP a second and speed -0.5; the Field Surgery Kit 1.25 HP a second, speed -1 and cost 2.5; the Repair Kit 2 HP a second; and the Antlion's speed 6. Part 4 of step 4c writes them into the files (Gilad, 2026-12-22). [The shields' points and recharge doubled by 3902, the kits' healing by 3903.] |
| 3486 | A unit stops backing away once its target is within 5 of it, not 10. Amends 3383 (Gilad, 2026-12-22). |
| 3487 | Weapons and pieces have an `AirborneSpeed`, their speed change on an airborne vehicle, their `GroundSpeed` when left out. Replaces 3449-3451's `SpeedPenaltyFactor`, which was never built (Gilad, 2026-12-22). |
| 3475 | There is no armor slot: armor pieces go in equipment slots like any other piece, and every body gets one more equipment slot for it: a soldier 2, a ground vehicle one more than it had, an airborne vehicle 2 (Gilad, 2026-12-22). |
| 3476 | A soldier's body sets its equipment slots in `GearSlots`, as a vehicle's does, 2 when left out and at most 4; a soldier keeps one weapon (Gilad, 2026-12-22). |
| 3477 | A piece's `Group` names its kind: a unit wears at most one piece of each group, and no piece twice. Vanilla: Armor, Shield and Healing (Gilad, 2026-12-22). |
| 3478 | Step 4i, built after step 4c's parts 2 and 3 and before part 4, brings the slots, and slots per empire with it (Gilad, 2026-12-22). [Amended by 3489: no slot technology yet.] |
| 3479 | In the Armory a card has a weapon row and an equipment row, and the item list two tabs, Weapons and Gear, armor under its own header in Gear (Gilad, 2026-12-22, from a preview of three). |
| 3480 | Equipment slots stand four to a line and weapons three, at most two lines of each: 6 weapons and 8 equipment slots (Gilad, 2026-12-22). |
| 3481 | A soldier has 1 weapon and up to 4 equipment slots, an airborne vehicle up to 3 weapons and 4 equipment slots, and a ground vehicle up to 6 weapons and 8 equipment slots (Gilad, 2026-12-22). |
| 3488 | Technologies could add equipment slots, to soldiers and to vehicles, up to those limits, no vanilla technology using them until the balance pass (Gilad, 2026-12-22). [Replaced by 3489.] |
| 3489 | No slot technology for now: step 4i builds the slots without one (Gilad, 2026-12-22). |
| 3482 | B: a weapon's `GroundMount` and a new `Hits` are letters in any combination: I for soldiers, V for ground vehicles, A for airborne ones and x for all of them; a weapon fires only at what its Hits names, so weapons such as air-to-air missiles can be made (Gilad, 2026-12-22, over words for each pair of shooter and target). |
| 3483 | A: the squad strength rating and the AI's picks count a weapon only against what it hits, and the AI's memory of the enemy vehicles its fights met keeps whether each flies, the share that does weighing a weapon's hits against vehicles (Gilad, 2026-12-22). |
| 3484 | A: armor and gear pieces mount by the same letters (Gilad, 2026-12-22). |
| 3485 | A, amended: no letter for creatures: their weapons mount I and no technology unlocks them, so no empire's design offers them, and a creature, a body no technology unlocks, is hit as I. Combat buildings take weapons that mount on V and are hit as V. Vanilla's infantry items mount I, its vehicle items VA, and every weapon's Hits is x. The old words are not read, Saturn having no mods yet (Gilad, 2026-12-22). |
| 3490 | A target's speed comes off the hit chance of every weapon, whether the target moves or not: it is taking evasive action. Not when the target is within melee range, 5 (Gilad, 2026-12-22). |
| 3491 | A hit chance of 0 or below is 1%, and such a shot cannot be a critical hit (Gilad, 2026-12-22). [Amended by 3495.] |
| 3492 | B: the speed comes off the weapon's own hit chance, before a piece's hit chance bonus, the falloff with distance and the moving-fire penalty (Gilad, 2026-12-22, over A, off the final chance). |
| 3493 | B: airborne units lose their 25% miss, their speed doing that work now; guided weapons ignore the speed penalty. Replaces 3234's miss (Gilad, 2026-12-22). |
| 3494 | A: the strength rating counts a squad's speed as evasion and each weapon's chance against a reference target's speed, 5 for soldiers and 10 for vehicles, and so do the AI's weapon, building and piece picks. The evasion is against a reference shot of 50% (Gilad, 2026-12-22; the 50% Claude's, kept by 3497). |
| 3495 | A: any chance under 1% becomes 1%, not only 0 or below, and a chance raised to 1% cannot be a critical hit. Amends 3491 (Gilad, 2026-12-22). |
| 3496 | The speed rules are step 4j, built after step 4i's mount and hit letters and before step 4c's vanilla values (Gilad, 2026-12-22). |
| 3497 | A: the evasion's reference shot hits 50% of the time, the middle of vanilla's ground weapons, 40 to 65%; one constant, `GroundFight.ReferenceHitChance`, for the balance pass to retune once step 4c sets the weapons' chances (Gilad, 2026-12-22, over the Basic Rifle's 40%, one chance for each kind of squad, or the chances of the enemy weapons met). |
| 3498 | B: a beam that hit and swings onto a new target lands there only at the share of its chance that target's speed leaves, as the airborne miss once rolled on a swing; a guided beam and a target within 5 lose nothing, and the beam ends if it misses. Amends 3199 (Gilad, 2026-12-22, over A, landing for certain). |
| 3499 | B: a fight in which neither side can hit the other, which only a mod's Hits letters can make, is left noted until mods with such weapons exist (Gilad, 2026-12-22, over A, ending such a fight). |
| 3500 | A: the tooltips say "gear", as the Armory's tab and slots do, not "equipment" (Gilad, 2026-12-22, over B, the screen saying Equipment, and C, leaving both). |
| 3501 | From the balance sheet, the bodies: the races' soldiers' premade squads cost 80, their airborne vehicles move at 30 and cost 120, and the Ancient Assault Drone moves at 40 (Gilad, 2026-12-22). [Amended by 4051: every airborne vehicle moves at 25.] |
| 3502 | The vehicle armor pieces slow an airborne vehicle by 2 to 10 by tier, the Vehicle Shield Projector by 4, the Heavy Vehicle Shield by 10 and the Repair Kit and the Stabilizers by 2 (`AirborneSpeed`), and the Ancient Assault Drone has 3 weapon slots (Gilad, 2026-12-22). |
| 3503 | A: a ground hit rolls its weapon's `ShieldPenChance`, with its empire's shield penetration bonuses as for ship weapons, to get past the target unit's shield to its armor and HP, the shield left as it was; a beam rolls once when it starts, for its whole burn. The Armory shows the chance with the bonuses, in gold when they raised it, and the research popup the weapon's own. Amends 3176 (Gilad, 2026-12-22, over shields taking every hit). [Amended by 3873: the research screen gives a description, not numbers.] |
| 3504 | From the balance sheet, the infantry weapons and armor: the eleven rifles, beams and launchers take the sheet's numbers, the infantry armor 1 to 5 by tier, and the Photon Rifle fires 2 shots a salvo (Gilad, 2026-12-22). |
| 3505 | The Heavy Disruptor's sheet numbers as 3468 gives them, the Polaron Cannon's shield pen 100%, and armor piercing 1 on the Antlion Mandibles and the Wyvern Talons (Gilad, 2026-12-22). |
| 3506 | From the balance sheet, the vehicle weapons: their numbers, the Plasma Cannon mounting on ground vehicles and combat buildings only (`V`), the Plasma Thrower's crit 3% and the Heavy Disruptor's cost 9 (Gilad, 2026-12-22). |
| 3507 | The Autocannon comes with Armor, not Colonization, for every race, and every race's ground vehicle carries it in its premade design. A combat building fires its default, the Autocannon, while its owner has unlocked no weapon it can take (2918 A) (Gilad, 2026-12-22). |
| 3508 | The Spider Tank Cannon is deleted: its file, its unlock on Armor and its name (Gilad, 2026-12-22). |
| 3509 | A new Multibarrel Cannon for airborne vehicles (`A`), a kinetic cannon Fighter Theory unlocks for every race, which every race's airborne vehicle but the drone carries in its premade design (Gilad, 2026-12-22). |
| 3510 | Its picture is Gilad's air cannon, its four vented tubes held by four clamp rings, `GroundWeapons/MultibarrelCannon` (Gilad, 2026-12-22). |
| 3511 | Its numbers: soft 8, hard 18, hit 50%, crit 3%, a salvo of 8 every 2.4 s, shots at 150, range 25-50, slowing its carrier by 1 and an airborne one by 2, cost 6, soldiers first (Gilad, 2026-12-22). |
| 3512 | A salvo's `SalvoTimer` is the whole salvo, its shots spread evenly over it: the Photon Rifle's 2 shots over 1 s and the Multibarrel Cannon's 8 over 1.6 s, 0.2 s apart (Gilad, 2026-12-22). |
| 3513 | The fire cues and projectiles picked by ear and eye on a picker page: new fire sounds for the Basic, Laser, Hypervelocity and beam rifles, the Rocket Launcher and the Hypervelocity Cannon, the Heavy Disruptor's and the Multibarrel Cannon's sounds and projectiles, and a green ball for both plasma weapons, which makes them tracers in place of flames (Gilad, 2026-12-22). [Amended by 3889: the Multibarrel Cannon's projectile is `superlong_yellow`.] |
| 3514 | A: a ground weapon's `SalvoSoundInterval` works as on ships: a salvo's first shot sounds the fire cue, then every that many shots, and the salvo's size or more sounds it once a salvo; the Photon Rifle and the Multibarrel Cannon sound once a salvo. Amends 3388 (Gilad, 2026-12-22, over a ground-only flag). [Amended by 3889: the Multibarrel Cannon sounds every shot.] |
| 3515 | C: the Ancient Assault Drone's premade design carries three Remnant Pulse Cannons, one in each slot. Replaces 3329 (Gilad, 2026-12-22, over one or two). |
| 3516 | A new Basic Cannon, a kinetic vehicle weapon (`V`) no technology unlocks, is every vanilla combat building's `DefaultGroundWeapon` in place of the Autocannon, which Armor now brings (3507); its picture is Gilad's turret on a round base, `GroundWeapons/BasicCannon`, and its numbers come from the balance sheet. Amends 2918 A (Gilad, 2026-12-22, over the Autocannon both ways). |
| 3517 | A: with part 4's values a fresh Space Marine squad rates about 26, not about 16, and the reference damage stays 10 a second; nothing compares the rating to a fixed number. Amends 3464 (Gilad, 2026-12-22, over raising the reference damage to about 26 a second). |
| 3518 | The Plasma Cannon's picture is Gilad's new one, dark grey with green lights (Gilad, 2026-12-22). |
| 3519 | A: until an empire has a weapon its combat buildings can take, the Building weapons screen shows the default they fire in its automatic slots and settings, with its numbers: the `DefaultGroundWeapon` most combat buildings name, the Basic Cannon in vanilla (Gilad, 2026-12-22, over leaving them empty). |
| 3520 | From the balance sheet, the Basic Cannon: 8 soft and 16 hard damage, a fire delay of 0.75 s, a range of 25 to 50 and soldiers first (`Units`), so its shells do not burst as a buildings-first weapon's do (Gilad, 2026-12-22). |
| 3521 | From the balance sheet's new Buildings tab, the combat buildings: HP 800 on the Outpost and the Ion Cannon, 1500 on the Bunker, 1000 on the Military Outpost, 400 on the Colony Shield and the Corvette Launch Pad, 900 on the Gun Emplacement, the Heavy Autocannon and Cloud Peak, 600 on the Frigate Launch Pad, 1200 on the Planetary Shield, 800 on the System Defence Torpedo and 2000 on the Capital City; armor 20 and AP resist 2 on the Bunker, armor 10 on the Military Outpost, armor 7 and resist 1 on the Gun Emplacement, armor 10 and resist 1 on Planet Fortification; one weapon slot on each shield building, firing the Basic Cannon by default, and 5 on the Capital City, so there are 5 slots to set (Gilad, 2026-12-22). [Doubled by 3901.] |
| 3522 | A: every shield penetration bonus of an empire reaches its ground weapons as its ship weapons, the bonuses for a weapon's tags too, so Phased Ordnance's 35% reaches the kinetic ground weapons, the Basic Rifle included; the Armory shows the total in gold. Settles how 3503 reads (Gilad, 2026-12-22, over only the empire-wide bonus or none). |
| 3523 | A: a combat building's ground fire delay is its weapon's divided by its planet's level and by its share of HP left, never longer than the weapon's own, as its space weapon's is (Gilad, 2026-12-22, over the level alone or a gentler scale). |
| 3524 | A: the strength rating and the AI's picks keep counting no shield penetration until the AI-only galaxy probe shows whether it matters (Gilad, 2026-12-22). [Settled by 3790: the reference fight rolls it since 4b2a, and the building weapon picks count it.] |
| 3525 | Landing injuries become air defense: assault shuttles and troop shuttles land in the staging area under a barrage of fire, and some may be destroyed, by the level of the air defense. The high-level idea; its design to follow (Gilad, 2026-12-22). |
| 3526 | Health bars show only when they are not full: a unit's once it has lost HP, its shield bar once its shield is not full (Gilad, 2026-12-22). |
| 3527 | In a fight a combat building that has lost HP shows a health bar under it, in its owner's color, as a unit does (Gilad, 2026-12-22). |
| 3528 | After each firing a combat building's slot waits 0 to 0.1 s more at random, each slot rolling its own, so its slots drift out of step (Gilad, 2026-12-22). [Amended by 3531: up to a tenth of the delay it fires at.] |
| 3529 | Air defense (3525) comes in phase 6, as step 4b beside bombing on the field (Gilad, 2026-12-22). |
| 3530 | While a planet is fought over, its colony screen shows the battle's progress in place of the planet's grid; in phase 6, as step 3b (Gilad, 2026-12-23). |
| 3531 | A: a combat building's random wait after each firing is up to a tenth of the delay it fires at, not up to 0.1 s, so a fast weapon keeps its rate; the Plasma Cannon's 0.1 s delay would have averaged 0.15 s. Amends 3528 (Gilad, 2026-12-23). |
| 3532 | The AI-only galaxy probe (2969 A), with the AI's ship-technology check (3335 B) and the shield penetration question of 3524, moves to phase 6 as step 4c, after bombing on the field and air defense, which it needs (Gilad, 2026-12-23). |
| 3533 | 3276 is settled: squads keep 3 teams, 12 soldiers or 3 vehicles, the creatures their own, and the default HP, 20 a soldier, 200 a ground vehicle and 120 an airborne one, with the balance pass's prices (Gilad, 2026-12-23). |
| 3534 | The second buildings paste: the Outpost's armor 5; the Bunker's armor 10 and 2 slots; the Planet Fortification 4 slots; the System Defence Torpedo 1; the Capital City 5000 HP and 4 slots; The Underhive 1 slot and The Underhive Assassins 2, so there are 4 slots to set (Gilad, 2026-12-23). |
| 3535 | The Heavy Disruptor's picture, carried on the shoulder like a big rocket launcher in the Laser Rifle's look but green: the Laser Rifle, its glow turned green, reshaped in ComfyUI into one wide tube, recolored to the Laser Rifle's metals, its ribbed middle repainted as a glowing green core and its front tube repainted smooth; ChatGPT's prompts gave nothing usable (Gilad, 2026-12-23). |
| 3557 | A: of the balance notes under Open, the unit speed check (3229) is built in phase 5. The AI's notes move to phase 6, step 4c, with the AI-only probe: armor piercing counted only in its building weapon picks, the average AP resist it compares with, its troop estimates ignoring armor and gear, and its `LeastTroopStrengthOffEnemyPlanets` of 40 buying three squads. A ship's boarding defense weighing more against a squad moves to phase 6, step 1. The Spider Tank and Space Marines duel of 2026-12-14, measured with 10 HP soldiers, is measured again in the probe. The Hits letters' stalemate (3499) and smarter veterans stay as notes (Gilad, 2026-12-23). |
| 3558 | A: the unit speed check (3229) also loads an endless `UnitSpeed` as 5 with the warning, since an endless speed would leave a squad's strength rating and aim numbers at 0 or not a number (Gilad, 2026-12-23). |
| 3561 | B: from the phase 5 PR review, fixed before the PR: the field's view reads each squad once, as a squad removed between two reads crashed it; an arrival on the owner's side counts every squad on that side in its room, an ally of the owner that is not allied with another ally included; a unit with no target skips its search while no enemy stands on the field, and its search visits each cell of the field once, walking only each ring's edge, where it went over each ring's whole square every tick; a combat building whose template has no HP fires as a building at full HP does, where it hung the sim; the Building weapons page orders and cancels a switch through the sim thread, its buttons grayed until it has run; and the per-frame allocations in the field's building sort, the bombers' rows, the Doctrine page's slots and the Building weapons page's slots go. The review's other performance notes go to phase 6, step 4d (Gilad, 2026-12-23). |
| 3562 | A: the loops of phase 5 that the codebase's helpers do at no cost become those helpers, and the code phase 5 left unused goes, in a commit of their own; members only tests use keep their names (Gilad, 2026-12-23). |
| 3563 | A: the rebellion's chance to turn a planet's squads and buildings (`Empire.cs`, from Jupiter) divides two whole numbers, so it is 0 unless the empire's side on the planet is full; noted under Found along the way, not changed (Gilad, 2026-12-23). |
| 3564 | Only infantry fights aboard ships, so vehicle and airborne squads never board: they are in the hangars and have no room to fight. Assault shuttles, assault transporters and a troop ship touching down take only squads that are not vehicles to an enemy ship, and the AI's boarding estimates count only those (Gilad, 2026-12-23). |
| 3565 | A boarding fight runs as the field's fight does with nobody moving, every tick, all at point-blank: each living soldier aboard fires his weapon at the weapon's full hit chance, with no speed or moving penalty, the boarders at the ship's internal defenses while they stand (3566) and then at a random defending soldier, the crew at a random boarder. Soft and hard damage, armor, armor piercing, shields and critical hits count as on the field, a weapon fires only at what its Hits letters name, healing kits heal, a blast hits only its target, and level counts only by its 5% HP and damage, no longer by lowering the defense's roll or deciding who strikes first. There is no view to watch it in; the Intruders view shows it (3568). Replaces 2981 A's dice on strength (Gilad, 2026-12-23). [Built in part 3: level also adds its critical chance, as on the field, and a beam lands its whole burn at once.] [3583: at the first or the last soldier, not a random one.] |
| 3566 | A: a ship's mechanical boarding defense becomes its internal defenses, one target like a combat building: 10 HP a point, firing at the boarders and slower as they lose HP, and broken first, as the mechanical defense was, while the crew and the defenses both fire at the boarders. Boarders hit them with hard damage, as they hit a combat building, so a team with a hard-hitting weapon is the breaching team. The ship is taken when no defending soldier is left and its defenses are down; they repair between fights as before. B, the defenses as one target among the defenders, and C, bulkheads that do not fire, were the others (Gilad, 2026-12-23). [20 HP a point since 3901.] |
| 3567 | A: each vehicle or airborne squad aboard a defending ship adds half its strength to the ship's internal defenses while aboard, and is lost with the ship if the boarders take it; B added nothing, C let the boarders take the vehicles over (Gilad's idea, 2026-12-23). |
| 3568 | C: while boarders are aboard, the ship info panel shows an Intruders view in place of the ship's module picture, and the grid button switches back to the modules: a tug of war bar with the boarders' strength from one end and the defenders' from the other, the defenders' side split into the internal defenses, shaded and nearest the middle as the boarders break them first, and the crew, each side's total at its end. A was two bars, B the tug of war without the defenses shown (Gilad, 2026-12-23). |
| 3569 | A: the internal defenses follow their modules: when a module giving them dies or loses power, what is left of them falls with their most, so shooting out the bridge or the CIC first weakens them. Their most already counted only the active, powered modules (`ShipStats.UpdateCoreStats`), but what was left did not fall with it (Gilad, 2026-12-23; the old rule corrected after the review). |
| 3570 | A: the internal defenses fire at 40% of their rate while the ship is EMPed, as the old roll fell from 50% to 20% (Gilad, 2026-12-23). |
| 3571 | A: a ship with a boarding fight aboard shows small flashes on its hull, so the player sees the fight without selecting the ship; built with boarding, not left to the Codex step (Gilad, 2026-12-23). |
| 3572 | B: under the tug of war the internal defenses also get their own bar, from 100% down as the boarders break them, and the tug of war keeps its shaded part (Gilad's idea, 2026-12-23). |
| 3573 | The internal defenses keep the old roll's rate, about 1 HP a second a point at full with 5 s turns: soft shots of 20 damage at a 50% hit chance, one a second for every 10 points left, each at a random boarding soldier, his shield first as before and his armor counting, which the old roll ignored; their armor is 10 and their AP resist 2, as the Bunker's. The shot's damage is a `Globals.yaml` setting, 20 by default. Simulated against fresh Space Marines squads, with the Basic Rifle a cockpit (10 points) takes 1 squad, a bridge (30) 2, a CIC (50) 3, a bridge and a CIC (80) 4 and an 800-point ship, as Combined Arms' Ancient Bomber, about 40, as the old dice did (1, 2, 3, 4, 36), losing more soldiers; with the Magrail Rifle, whose AP 3 beats the AP resist, 1, 1, 1, 2 and 14. Combined Arms' Remnant ships run from 30 points to the Remnant Behemoth's 6,180, their regenerating armor adding 10 a piece. Settles the boarding defense note of 3557 (Gilad, 2026-12-23). [3583: at the first or the last soldier, not a random one.] |
| 3574 | A: in a boarding fight a ship's sickbays heal its defending crew as a medkit does, at their out-of-fight rate, 10 HP a turn for each point of `HealPerTurn` (2 HP a second at the default 5 s turn), to the most wounded living soldier; the dead stay dead until the fight is over (3182). B was no healing in the fight (Gilad, 2026-12-23). [20 HP a turn for each point since 3903.] |
| 3575 | A: a sickbay also heals the squads aboard the other ships of its fleet within its sensor range, after its own ship's, so one hospital ship gets an invasion's squads back between waves. B kept it to its own ship (Gilad, 2026-12-23). |
| 3576 | A: a sickbay heals during space combat too, being inside the ship; a colony's healing of the ships in its orbit still waits for the combat to end (Gilad, 2026-12-23). |
| 3577 | A: the internal defenses' other numbers, 10 HP a point, armor 10, AP resist 2 and the 50% hit chance, are `Globals.yaml` settings beside the shot's damage, so a mod can tune them all (Gilad, 2026-12-23). |
| 3578 | A: PR #598's round 4 is reviewed once its author's change for UI Scale off (a smaller back buffer stretched on present) is in, all in one round (Gilad, 2026-12-23). |
| 3579 | B: what is left of the internal defenses only falls with their most: a vehicle leaving, or a module destroyed or without power, takes its points from what is left, never below 0, and a rise in their most, a vehicle arriving or a module back, leaves what is left as it is, repair refilling it between fights. So a vehicle that arrives and leaves during a fight costs the defenses its share. A, keeping what fell below 0 so that a rise gives back only what is not broken, was the other; part 2's first build moved what was left both ways, and a module back mid-fight gave back more than was left (Gilad, 2026-12-23, from the part 2 review). |
| 3580 | A: a troop type's `BoardingStrength`, the number the boarding dice rolled with and the unit fight no longer reads, goes: the field, its Boarding line in a squad's hover info in the colony screen's build list, and its values in the vanilla troop files; a mod's troop file that still has it loads, the line ignored (Gilad, 2026-12-23). |
| 3581 | A: premade troop designs for each race, its bodies at its tech tiers, in vanilla's `GroundUnitsDesigns` folder, are made as their own step of phase 6, 4b2, after air defense and before the AI-only galaxy probe, so the probe measures what the AI will field; B was after the probe (Gilad, 2026-12-23). |
| 3582 | Every hit in a boarding fight wounds at least 1, the boarders', the crew's and the internal defenses': a shot does at least 1 damage, what gets past a soldier's shield wounds him at least 1 HP through his armor, and a hit on the defenses takes at least 1 HP off them; the defenses' shot damage setting goes from 1 up and their hit chance from 1 to 100. So a fight cannot stall on a mod's settings of 0 or on armor, as the old dice never did; unlike on the field, where armor can stop a hit (Gilad, 2026-12-23, over a note for modders, a warning at load, or a rule throwing off boarders who can hurt nothing). |
| 3583 | A: each shot in a boarding fight goes at the first or the last living soldier of the other side, by even chance, in the order the squads came aboard, in place of a random one, which went through every soldier aboard twice a shot. The fire falls on a few at a time, so the winners lose soldiers as the fight goes (36 against 24 with the Basic Rifle costs the winners about 9 in place of 2) and fights run 6 to 37% longer. B was a random squad and a random living soldier in it, keeping the spread (Gilad, 2026-12-23). |
| 3584 | The internal defenses' hits are critical 5% of the time, as a weapon's are, getting past the boarder's armor; `BoardingDefenseCritChance` in `Globals.yaml`, 0 to 100 (Gilad, 2026-12-23). |
| 3585 | The Intruders view colors its sides as the troop count beside it does: the player's side and its allies' green, their foes red; in a fight between two others the boarders are red and the defenders gray. The title is in the boarders' color (Gilad, 2026-12-23, A on the preview sheet; the case of two others confirmed 2026-12-24). |
| 3586 | A: while boarders are aboard, the ship info panel's troop count gives the boarders' squads, then the crew's, in the Intruders view's colors (3585), so the two always agree; it gave the AI's squads in red and then the player's in green, which on a ship the player does not own showed the boarders as the player's. B kept the count and limited the doc's claim to the player's own fights (Gilad, 2026-12-24). |
| 3588 | A: a squad may fall back (3297) only if it entered through the staging area, so not on the planet owner's side, and every one of its units can move; on a planet with no owner every squad came in that way. The owner's side has no staging area and heals at home after the fight, and a boarding fight stays a fight to the end. B let the defenders launch from where they stand (Gilad, 2026-12-24). [Amended by 3601: the defenders fall back too, to their combat buildings, and stand there; by 3598 and 3611: factions never fall back.] |
| 3589 | B: a squad falls back on its own when its living units' HP falls below a share of the squad's full HP, its dead counting as lost. The player sets the share on the Armory's Troop Doctrine page with three sliders, for infantry, vehicle and airborne squads, from 0% (never) to 50% in steps of 5%, 25% by default; the AI's squads fall back at 25% for now. A squad that lands already below its share fights on until it is ordered back. A was one `Globals.yaml` share for every empire, C no falling back on its own (Gilad, 2026-12-24). [Amended by 3602: six sliders, Attacking and Defending, on the Resolve tab (3595, 3600); by 3617: the AI's shares come from its personality; by 3599: a squad below its share does not land as an attacker, so the rule that one landing below it fights on goes.] |
| 3590 | A: during a fight, the Launch button on the row of a player's squad that can fall back reads Retreat and orders it back at once, whatever its HP, even if it landed this turn; while it walks back the button stays in place, grayed, and reads Retreating. No notification. B had no button (Gilad, 2026-12-24). [Reversed by 3614: no Retreat button.] |
| 3591 | A: a squad falling back stops picking targets, its units turn their backs on the enemy and walk straight to the staging area at their full speed, firing at what is in reach with the moving-fire penalty, and can be shot until they are inside it; a unit is safe once there, and the squad launches when its last living unit gets there. B held their fire, C launched the squad at once (Gilad, 2026-12-24; turning their backs, for the full speed, is his). |
| 3592 | A: a squad that fell back flies to the nearest ship of its empire within its sensor range that has a sickbay and room for a squad; with none, the AI's goes to its nearest safe planet with room and the player's waits in orbit for orders. Settles the question of 3575. B left it in orbit for the player or the AI to send on (Gilad, 2026-12-24). [Amended by 3632, 3636.] |
| 3593 | A: the AI's squads fall back by the same rules, going by its own squads' HP only, and the AI sends no squad below its share to land. B had them fight to the end (Gilad, 2026-12-24). [Its landing rule is 3599's, for the player too, at every landing order (3610); the AI's shares are 3617's.] |
| 3594 | A: falling back goes on the Codex step's list, and the Retreat and Retreating button texts and the button's tooltip take new text ids from 7632 (Gilad, 2026-12-24). [No button texts since 3614; the Resolve tab's texts take the ids.] |
| 3595 | A: the shares' sliders go on a third tab of the Troop Doctrine page's slots panel, beside Ships and Garrison, named Resolve (3600). B put them under the Garrison tab, whose squads never fell back then and whose panel they overran at 1080, C in a row under the Ships grid (Gilad, 2026-12-24, from a preview sheet). |
| 3596 | A: a slider at 0% reads Never; the slider's zero text, which only worked for whole numbers, works for a percent slider. B read 0% (Gilad, 2026-12-24). |
| 3597 | A: a squad falling back when its fight ends stops falling back and stays on the planet, nothing being left to fall back from. B launched it anyway. Found by part 1's review: the flag outlived the fight, and at the next invasion the planet's new owner's squad walked into the staging area (Gilad, 2026-12-24). |
| 3598 | A: factions' squads, the event guardians, Remnants and pirates among them, never fall back, and a major empire's squads fall back only if its troop ship design exists. B gave each faction somewhere to go. Found by part 1's review: every empire's troop ship name is filled, so the guardians fell back and scuttled their ship, and Remnant squads launched in a Vulcan Scout (Gilad, 2026-12-24). |
| 3599 | A: no squad below its share lands as an attacker, the player's too; a squad that landing injuries push below its share falls back like any other. Replaces 3589's rule that a squad landing below its share fights on (Gilad, 2026-12-24). [Landing injuries went with air defense, 3709.] |
| 3600 | The Troop Doctrine page's tab for the shares is named Resolve (Gilad, 2026-12-24; over Perseverance, Morale and Fall Back). |
| 3601 | The defenders, the owner's side with its allies, fall back too: backwards, to the rightmost spot of the combat buildings' block, where they stand their ground. Amends 3588 (Gilad, 2026-12-24). |
| 3602 | The Resolve tab has two groups, Attacking and Defending, each with an infantry, a vehicle and an airborne slider, all 25% by default, with pictures of a soldier, a tank and an airborne unit in place of long labels. Amends 3589's three sliders (Gilad, 2026-12-24). [Amended by 3643: a row per kind with an Attacking and a Defending slider.] |
| 3603 | Squads aboard a ship heal without a sickbay: an infantry squad on a ship with no sickbay, and a vehicle squad on any ship, its hangar crews mending it (3608's amounts). Sickbays heal infantry only (Gilad, 2026-12-24). |
| 3604 | A squad on a planet heals 10 HP a turn, not 20 (Gilad, 2026-12-24). [20 HP since 3903, the same share of a soldier.] |
| 3605 | A: defenders back away facing the enemy at three quarters of their speed, firing, as units back away from a near enemy (3386). B turned their backs at full speed (Gilad, 2026-12-24). |
| 3606 | A: they stop at the rightmost spot of the combat buildings' block, whether or not buildings stand there. B was the field's right edge (Gilad, 2026-12-24; the spot with no buildings is his). |
| 3607 | A: there they stand and fire at what comes into reach until the fight ends, the mark then clearing (3597). B had them rejoin the fight once healed above their share (Gilad, 2026-12-24). |
| 3608 | A: the heals stay pools per squad, as today's: 10 HP a turn for a squad on a planet, 2 HP a turn for an infantry squad aboard a ship with no sickbay and 5 HP a turn for a vehicle squad aboard a ship. B was per unit (Gilad, 2026-12-24; 2 HP over 1). [20, 4 and 10 HP since 3903.] |
| 3609 | A: the heals aboard run in space combat too, as sickbays do (3576), and a colony's supply heal adds to them once the ship's combat is over. B healed only out of combat (Gilad, 2026-12-24). |
| 3610 | A: 3599's rule sits at every landing order: the combat screen's Land button is grayed with a tooltip and Land All skips such squads, right-click orders and fleet invasions do not send a ship whose squads are all below their share, a carrier's shuttles leave them aboard, and the landing step keeps a guard last. Landing injuries get no special handling, air defense replacing them (3525). B refused only at the landing step (Gilad, 2026-12-24). |
| 3611 | A: factions' squads defending hold to the end too, as their attackers do (3598). B let them fall back to their buildings (Gilad, 2026-12-24). |
| 3612 | A: a defending squad with a unit that cannot move holds where it is, as an attacking one does (3588). B moved back the units that can walk (Gilad, 2026-12-24). |
| 3613 | A: a wounded squad may land on its own or an ally's planet, 3599 holding only for landing as an attacker; in a fight it joins the defenders, falling back at once when below its Defending share. B refused it while a fight is on (Gilad, 2026-12-24). |
| 3614 | No Retreat button: once an attack is committed, falling back is automatic. Reverses 3590 (Gilad, 2026-12-24). |
| 3615 | A: a colony's supply heal keeps healing the vehicle squads aboard ships too, being its crews' work, not a sickbay's. B healed infantry only (Gilad, 2026-12-24). |
| 3616 | A: a defending squad already behind the line stands where it is, as an attacker already inside the staging area does (Gilad, 2026-12-24). |
| 3617 | A: the AI's shares come from its personality modifiers, `AttackResolve` and `DefendResolve`, for every kind of squad: Aggressive 15% attacking and 25% defending, Ruthless 10% and 15%, Xenophobic 20% and 5%, Cunning 35% and 30%, Honorable 25% and 10%, Pacifist 40% and 20%, any other 25% and 25%. B was 25% for every personality (Gilad, 2026-12-24). |
| 3618 | A: a major empire's creature squads fall back like any other squad; a faction's never do (3598). B kept the first version's rule that creature squads never fall back (Gilad, 2026-12-24). |
| 3622 | A: only a squad in the fight falls back, one at war with an enemy squad on the field or with the owner's combat buildings; a wounded squad at war with nobody there stays. B checked every squad on the field. Found by part 1's review (Gilad, 2026-12-24). |
| 3623 | B: a squad that holds because one of its units cannot move is checked again each turn of the fight and falls back once no living unit of it is stuck, as 3588 and 3612 read. A held it for the rest of the fight. Found by part 1's review (Gilad, 2026-12-24). |
| 3624 | A: a carrier or troop ship landing squads that is left with only squads below their share aboard stops its assault and orbits; the player orders it again, and an AI fleet sends it again once one of them has healed. B kept it assaulting, sending each squad down once healed above its share (Gilad, 2026-12-24). |
| 3625 | A: the AI's gathering of troops for an invasion, from its fleet pool and its idle troop ships, passes over those whose squads are all below their share for the target, as Send Troops does for the player; its troop strength estimates stay as they are. B left it to the landing orders to refuse them (Gilad, 2026-12-24). |
| 3627 | A: the combat screen lists a carrier's squads that may land first, then the others, up to what its bays can launch, so Land All counts them. B listed its first squads aboard, so a carrier with wounded ones first showed only grayed rows. Found by part 2's review (Gilad, 2026-12-24). |
| 3628 | A: a carrier whose squads aboard are all below their share still takes an order to land when one of its shuttles out carries a squad that may land. B refused it. Found by part 2's review (Gilad, 2026-12-24). |
| 3629 | A: the planet list's Send Troops button is grayed out, not hidden, while no troop can be sent to that planet: to your own or an ally's planet any free troop counts, to any other only one above its Attacking share. B left it clickable, sending nothing. Found by part 2's review (Gilad, 2026-12-24). [Amended by 3925: to an ally's planet none is sent, no squad landing there.] |
| 3631 | A: an infantry squad its ship's sickbays do not reach in a turn, their points spent, heals 2 HP as on a ship with no sickbay, so a sickbay never makes a squad heal less. B healed the infantry of a sickbay ship by its sickbays alone; C gave every infantry squad 2 HP with the sickbays' points on top. Amends 3603. Found building part 3 (Gilad, 2026-12-24; one sickbay is 1 point and room for 3 squads). [4 HP since 3903.] |
| 3632 | A: a vehicle squad that falls back flies to the nearest ship of its empire within its sensor range with room and a troop bay free for it, sickbay or not, each vehicle squad aboard, out in its assault shuttles or on its way there taking a bay; with none, 3592's rule. Infantry still flies to a sickbay ship. Amends 3592, which sent a vehicle squad to a sickbay ship too, one with no troop bay included; vehicle squads need a troop bay. B kept vehicle squads in their own troop ship. Found building part 3 (Gilad, 2026-12-24). |
| 3633 | A: no squad aboard a ship fighting boarders gets a turn heal, the hangar crews' mending included, as its sickbays' turn heal stops; the boarding fight's own heal runs. B let the crews mend vehicles during the fight. Found building part 3 (Gilad, 2026-12-24). |
| 3634 | B: a colony loading its troops onto the ships in its orbit and a ship calling troop ships to it take a vehicle squad only into a free troop bay, with 3632's check, in a fix of its own after part 3; both put vehicle squads on any ship with room before. A did it in part 3; C left them. Found building part 3 (Gilad, 2026-12-24). |
| 3635 | A: 3634's fix also covers a vehicle squad arriving at a ship, which refuses it with no troop bay free, as a full ship refuses a squad, two launched in the same tick having counted the same last bay; and the squads that leave a ship, a dying ship's, a dismantled orbital's, a captured ship's extra and a refit's leftovers, whose shuttles rebase to a ship with room and a working troop bay without counting its vehicle squads. B put the arrival check in part 3. Found by part 3's review (Gilad, 2026-12-24). [Amended by 3652.] |
| 3636 | A: only working troop bays take vehicle squads; a destroyed bay takes none until it is repaired. B counted every bay, as the designer does (3109). Found by part 3's review (Gilad, 2026-12-24). |
| 3637 | A: an infantry squad aboard another ship of a hospital's fleet heals its own ship's 2 HP and the 10 of the hospital's leftover point too, as a colony's heal adds, while the hospital's own squads, which take its points first, heal 10. B gave every infantry squad the 2 HP with the sickbays' points on top, 3631's C. Found by part 3's review (Gilad, 2026-12-24). |
| 3638 | A: the AI's squads on a planet with an owner still launch only once fully healed, which the slower planet heal (3604) makes take twice as long; step 4c's probe watches it. B let them launch once above their Attacking share. Found by part 3's review (Gilad, 2026-12-24). |
| 3643 | D: the Resolve tab is a row for each kind of squad, its picture once on the left, with an Attacking and a Defending column of sliders beside it and no boxes; a mix of A (two columns) and B (one picture per kind) from the preview sheet (Gilad, 2026-12-24). |
| 3644 | A: the pictures are the race's own soldier, ground vehicle and airborne unit, the bodies its technologies unlock for it alone; a race with none of a kind gets the Space Marine, the Federation Battle Tank or the Opteris Beetle Gunship. B showed those three for every race, C the Federation Gunship as airborne (Gilad, 2026-12-24). |
| 3645 | A: on the Resolve tab the Statistics list says the shares refit no squad and apply once executed, in place of the ship refits. B left the Ships tab's list (Gilad, 2026-12-24). |
| 3650 | A: the Resolve tab's column titles are texts of their own, Attacking and Defending, English until translated; the texts 154 and 2183 it first reused differ in form in other languages, a ship's status and a noun. B kept them. Found by part 4's review (Gilad, 2026-12-24). |
| 3651 | A: a percent slider shows its value with no leading zero, 5% where it showed 05%, every slider of that style with it. B left it. Found by part 4's review (Gilad, 2026-12-24). |
| 3652 | A: a ship checks again for a working troop bay free when a vehicle squad touches down, as it checks for room, and the squad takes off again and rebases elsewhere; the check at arrival alone let in two squads arriving together, or one arriving while another landed, the case 3635 names. B reworded 3635 to the arrival check alone. Found by 3634's review (Gilad, 2026-12-24). |
| 3653 | A: a refit vehicle squad goes back to its ship, waiting near the colony or its home, only into a working troop bay free for it; with none it stays on the colony and is no longer bound for that ship, as with no room. With 3635's refusal alone it was turned away, landed and sent back each turn, the ship held for it all the while. B kept a refitting vehicle squad's bay for it while it was away, which a destroyed bay still breaks. Found by 3634's review (Gilad, 2026-12-24). |
| 3654 | A ship calling troop ships to it stops at the first search that finds none, each later one asking the same. Found by 3634's review (Gilad, 2026-12-24). |
| 3655 | A colony loading its troops onto a ship counts the ship's free troop bays even with no vehicle squad on the colony, once a turn for each ship in its orbit with room; left as is. Found by 3634's review (Gilad, 2026-12-24). |
| 3656 | A: the colony screen's grid panel gets a Battle tab beside Colony, always there, grayed out with a tooltip while the planet has no fight to show; over B, the tab appearing only once a fight starts (Gilad, 2026-12-24). |
| 3657 | A: the screen opens on the Battle tab when it is opened during a fight and switches to it once when a fight starts while it is open, then stays on the tab the player picks (Gilad, 2026-12-24). |
| 3658 | A: after the fight its graphs stay readable, under a banner saying it is over, until the next fight starts; over B, the tab grayed out at once (Gilad, 2026-12-24). |
| 3659 | C: the graphs show each side's strength, by the rating squads have elsewhere, and its HP, and the combat buildings' strength apart, a building rated as a squad is from its HP left, armor and weapons (Gilad, 2026-12-24; the buildings' graph is his addition). [Amended by 3672 and 3674: each empire on its own.] |
| 3660 | A: a smaller graph of the units alive, and a legend with each side's squads, units and strength now (Gilad, 2026-12-24). [Amended by 3672 and 3674: each empire on its own.] |
| 3661 | A: two sides, the defenders, the owner and its allies with the combat buildings, and the attackers, everyone else (Gilad, 2026-12-24). |
| 3662 | B: the fight's record is not saved, and a fight going on after a load starts a new one; over A, saved with the field (Gilad, 2026-12-24). |
| 3663 | B: a third tab, Troops, lists the squads on the planet in a scroll list, each with a Launch button, so the player can launch them from the colony screen; steps 3 and 3b are built together (Gilad, 2026-12-24). [Amended by 3669: only the player's own squads among the defenders have the button.] |
| 3668 | D: the Battle tab's layout from the preview sheet: the strength graph mirrored, the defenders above the line and the attackers below, the HP and units graphs side by side under it and the legend on top; over A, three graphs stacked (Gilad, 2026-12-24, who first chose A). |
| 3669 | G: the Troops tab lists both sides, the defenders first, their rows with a Launch button grayed out while the squad cannot launch, the attackers' rows without one (Gilad, 2026-12-24). |
| 3670 | B: the record is dropped when the planet changes owner, so a conquered planet shows no fight; over A, the fight won shown under a Taken banner (Gilad, 2026-12-24). |
| 3671 | The Troops tab's rows take each squad's empire color, not green and red (Gilad, 2026-12-24). |
| 3672 | In the strength graph each empire is a band of its own in its color, stacked as the combat buildings are on the defenders (Gilad, 2026-12-24). |
| 3673 | The combat buildings' band is the owner's color at half its brightness (Gilad, 2026-12-24). |
| 3674 | B: the HP and units graphs draw a line for each empire in its color; over A, mirrored bands as in the strength graph (Gilad, 2026-12-24). |
| 3675 | B: a right click on the Battle or Troops tab closes the colony screen, as a right click does on its other panels and on an empty tile; over A, the tabs taking it as the grid takes one on a squad or a building. Found by part 2's review: during a fight the screen opens on the Battle tab, where a right click on the grid's biospheres had been taken (Gilad, 2026-12-24). |
| 3676 | B: the Troops tab gets no Launch All; the governor panel's Defense tab already has Launch All Troops and Launch One Troop. Over A, a second Launch All on the screen, and C, moving the Defense tab's buttons under the list (Gilad, 2026-12-24). |
| 3681 | B: during a fight on the field a bomb aims at a ground unit at war with the bomber on the battlefield, or, with none there, at a combat building, and lands within 5 of it on its bomber's hit chance as before, anywhere on the battlefield otherwise. A burst that covers a combat building strikes that building's tile, any other a random tile without one; with no fight a bomb picks a tile as before. Over A, each tile a part of the field, which left the ground under a combat building's tile to no tile (Gilad, 2026-12-24). |
| 3682 | A: every ground unit at war with the bomber within a burst's radius takes the bomb's whole damage, no longer a share of it split over its squad: a soldier its soft damage, a ground vehicle and a building its hard damage, through shield and armor; airborne units are never hit, the bomber's side is spared (2944 A), and the roll each soldier made (2926 A) is dropped. Over B, keeping the roll (Gilad, 2026-12-24). [A unit dodges the burst by its speed since 3908.] |
| 3683 | Troops are to stand up to bombs better than vehicles, so the soft damage is the lower; the bombs' XMLs take the numbers, chosen from a sheet of how fast a bomber wears down a squad and a building (Gilad, 2026-12-24). |
| 3684 | The rest of a bomb's work stays: population, fertility, biospheres, wrecked tiles, volcanoes, bombing intensity and the building on the tile it strikes, with that building's Defense roll (Gilad, 2026-12-24). |
| 3685 | A: meteors and crashing ships burst on the field and hit every ground unit there, of any side, by their size; over B, leaving them hitting no squad (Gilad, 2026-12-24). [Numbers by 3694.] |
| 3686 | A: a combat building destroyed during a fight leaves rubble in its place on the field, with fire and smoke, until the fight ends, a picture only, giving no cover, while it leaves the colony grid at once; the bursts are drawn on the field, an explosion and a scorch that fades. The rubble comes from a few pictures of our own in the ChatGPT look, one picked for each building and sized to it; over B, the building's own picture darkened and cut down, and C, the crater icons (Gilad, 2026-12-24). |
| 3687 | A: with no fight on the field, a bomb hits one squad at war with the bomber, picked at random as before, each of its ground units at the share of a squad its burst covers, 39% at radius 5; over B, squads hit only in a fight, which would spare a garrison bombed before the landing (Gilad, 2026-12-24). |
| 3688 | The Nuclear Bomb deals 4 to soldiers and 60 to vehicles and buildings; at one bomb a bay every 4 s, a 6-bay bomber deals about two thirds of a Space Marine squad's fire to soldiers in Flak Vests (Gilad, 2026-12-24). [8 to soldiers since 3907.] |
| 3689 | Death Spores deal 6 to soldiers and nothing to vehicles and buildings (Gilad, 2026-12-24). [12 since 3907.] |
| 3690 | A: a new weapon field, `BombPlanetDamage`, keeps the planet's part at its pace: the shield it takes down, the tiles it wrecks, the biospheres it breaks, the volcanoes it raises and the bombing intensity it adds, each point of it as a point of hard damage did before; the Nuclear Bomb's is 1, Death Spores' 0. Over B, all of them growing with the new hard damage, which would take 60 points off a planet's shield a bomb and stop healing and repair on a bombed planet (Gilad, 2026-12-24). |
| 3691 | A: a building's `GroundArmor` counts against a bomb, as it does against shots; over B, not, as before (Gilad, 2026-12-24). |
| 3692 | A bomb's burst radius is its weapon's `ExplosionRadius`, in field units, 5 for vanilla's three bombs (5 too for a bomb that has none, 3696); a bomb bay never fires in space and a bomb's space rating is nil, so space play does not change (Gilad, 2026-12-24). |
| 3693 | A: the ship designer's bomb bay panel shows the bomb's own stats, its damage to soldiers and to vehicles and buildings, its burst radius and the population it kills, in place of a space weapon's, in step 4; over B, waiting for step 5 (Gilad, 2026-12-24). |
| 3694 | A: a meteor or a crashing ship bursts at its crash tile's spot on the field, or its combat building's place, across 5 plus half the square root of its surface area, and kills every ground unit inside, of any side, whatever its shield and armor; buildings as before. Over B, 2 HP a point of its surface area less armor (Gilad, 2026-12-24). |
| 3695 | A bomb neither aims at nor hits a unit in the staging area; bombs fall on the battlefield (Gilad, 2026-12-24). |
| 3696 | A bomb weapon with no `ExplosionRadius` bursts across 5; a mod's bomb that keeps its old space radius of 75 bursts across most of the field, as the mod section warns (Gilad, 2026-12-24). |
| 3697 | B: a meteor or a crashing ship with no fight on the field kills no squad, as before; over A, one squad hit as a bomb hits one with no fight (Gilad, 2026-12-24). |
| 3698 | A: air defense rolls for every craft that lands one squad on a hostile planet: assault shuttles, single troop ships and the tactical view's drop. Transporters are not intercepted, but beam troops down only once the planet's shields are down. Over B, assault shuttles only (Gilad, 2026-12-24). |
| 3699 | A: a planet's intercept chance is at most 75%, so an invasion is never hopeless and bombing its air defense first pays (Gilad, 2026-12-24). |
| 3700 | A: only standing buildings intercept, so one destroyed by bombs or troops stops at once (Gilad, 2026-12-24). |
| 3701 | B: on the field an attacker's shuttle flies 5 s, in from the right and slowing down, pitching so its front turns toward the camera, to land in the staging area, its squad held aboard until it lands; it stays 1 s on the ground and takes 2 s to take off, with no interception on the take-off. In space the shuttle stays down inside the planet meanwhile and comes back up as it takes off. Over A, the field drawn from the space landing's own 2 + 1 + 2 s (Gilad, 2026-12-24). |
| 3702 | A: each race's shuttle is a painted side view in the ChatGPT look, from its assault shuttle hull, with 3 or 4 frames of it turning round to land and smoke from its engines (Gilad, 2026-12-24). |
| 3703 | A shuttle shot down falls sideways onto the field at a random place, explodes, deals some damage to whatever it hits there and stays as a wreck with smoke until the fight ends; three blackened shuttle wrecks from ChatGPT serve every race (Gilad, 2026-12-24). |
| 3704 | A: a defender's shuttle lands at the rightmost column of the combat buildings, behind them; over B, the front line (Gilad, 2026-12-24). |
| 3705 | The planet panel's injury number becomes its intercept chance, and the Land and Land All tooltips and each row of the assets panel's Space tab give a squad's chance after its level (Gilad, 2026-12-24). |
| 3706 | The AI counts its expected losses to air defense when sizing an invasion, from the buildings it has seen only (no godsight); step 4c's probe checks it (Gilad, 2026-12-24). |
| 3707 | Vanilla's intercept chances come from a sheet first, as the bombs' damage did, for the Gun Emplacement, Planetary Shield, Planet Fortification and World Bubble, the buildings with landing injuries today (Gilad, 2026-12-24). |
| 3708 | Only armed buildings intercept, firing flak barrages at the sky while an enemy shuttle comes in, hit or not; an unarmed building with an intercept chance adds nothing, and a mod's gets a warning in the log at load (Gilad, 2026-12-24). |
| 3709 | Air defense replaces landing injuries: a building's intercept chance in percent, a new field, adds to its planet's; each hostile landing craft rolls once against it, less 5% of it for each level of the squad aboard (50% becomes 45% at level 2 and 40% at level 4), and a hit destroys the craft and its squad; `InvadeInjurePoints` goes. An attacker's shuttle lands in the staging area and its squad steps out, a defender's lands at the buildings, and both take off straight up (Gilad's sketch, 2026-12-24, numbered after the questions it raised). |
| 3710 | The rubble of a combat building destroyed in a fight lies on the bare ground: the pad's dark disc and its rim in the owner's color go with the building (Gilad, 2026-12-24). |
| 3711 | C: the three heaps of rubble are burnt dark, at 40% of their brightness and mostly grey, their embers keeping their glow; over A, 70%, and B, 55% (Gilad, 2026-12-24). |
| 3712 | A: only a crash that comes down bursts on the field, one the planet's crash roll lets leave a crater or a crash site; a ship that burns up, a meteor its shield stops and a crash past the planet's crash sites kill no squad. Over B, every crash (Gilad, 2026-12-24). |
| 3713 | A: a crash's burst does not reach airborne units or the staging area, as a bomb's does not (3695); over B, it kills them too (Gilad, 2026-12-24). |
| 3714 | B: a burst's scorch is black, at 75% at first, and 1.4 times as wide as the burst, fading over 20 s; over A, 55% and the burst's own size, and C, dark brown earth (Gilad, 2026-12-24, from the preview sheet). |
| 3715 | A: a hostile craft starting its approach on the field starts the fight at once when the planet has anything that would fight its squad, the combat buildings taking their places and firing flak at it, and a fight lasts while any hostile craft is still coming in; over B, a craft with no fight on landing at once after its dive and rolled there (Gilad, 2026-12-24). |
| 3716 | A: a craft rolls once against air defense, as its approach starts, and a hit brings it down at a random moment 1.5 to 4 s into the approach; over B, the roll at the moment it would be hit, so an interceptor destroyed meanwhile saves it (Gilad, 2026-12-24). [0.5 to 4 s since 3759.] |
| 3717 | A: a shot-down craft falls on a random place of the battlefield and kills every ground unit within 5 plus half the square root of its surface area there, as a crash does (3694, 3713), airborne units and the staging area spared; over B, a bomb-like burst with numbers of its own, and C, no damage (Gilad, 2026-12-24). [Where it falls amended by 3897: a spot picked evenly across the battlefield, the hit timed to it.] |
| 3718 | A: a single troop ship flies the field approach as an assault shuttle does, 5 s in, 1 s down and 2 s up, and in space it is removed as it takes off; over B, rolled at touchdown with its squad appearing at once (Gilad, 2026-12-24). [It is spent in space as its squad lands, a second before its take-off, which the field shows all the same.] |
| 3719 | A: a defender's squad arriving by craft during a fight, on its owner's planet with no spaceport or on an ally's, flies in and lands at the rightmost column of the combat buildings (3704), never intercepted; one landing through its owner's spaceport appears at once, as before; over B, every defender arriving during a fight flying in (Gilad, 2026-12-24). [An ally's craft lands no squad on its ally's planet, as before, so only the owner's crafts fly in.] |
| 3720 | A, with smoke: a ship's wreck that takes a combat building's place on the field during a fight (3302) leaves no rubble over it, while the building's fire and smoke still rise there until the fight ends; over B, the rubble drawn over the wreck (Gilad, 2026-12-24, from part 3's review). |
| 3721 | A: a bomb's explosion on the combat screen's grid is queued to the screen with its burst on the field, no longer added from the sim thread while the screen draws its explosions; over B, left as it was (Gilad, 2026-12-24, from part 3's review). |
| 3722 | The crafts' pictures on the field are rendered from the game's own 3D models in Blender, each race's default assault shuttle and single troop ship from its race file, in place of 3702's ChatGPT paintings (Gilad, 2026-12-24). |
| 3723 | B: the crafts are rendered with the camera 20 degrees above the field, as the units are seen from the side and a little from above; over A, 10 degrees, and C, 30 (Gilad, 2026-12-25, from the preview sheet). |
| 3724 | B: on the field a shuttle is drawn 14 units long and a single troop ship 20, from pictures rendered large enough to be resized in the game without losing quality, with a black outline as the troops have, and the crafts come in from high above and ease down to land; over A, 20 and 28, and C, the models' own ratio, a troop ship 72 (Gilad, 2026-12-25, from the preview sheet). [The pictures are 256x256 since 3743, the field drawing the troops' outline round them; drawn 7 and 10 since 3749.] |
| 3725 | A: a shot-down craft's wreck is its own model rendered tipped onto its side and burnt dark, as the rubble was, in place of 3703's three wrecks for every race; over B, those three (Gilad, 2026-12-25). [Replaced by 3730.] |
| 3726 | Vanilla's intercept chances, from the sheet of 3707: the Gun Emplacement 10%, the Planetary Shield 10% and the Planet Fortification 20%; the World Bubble none, having no weapons (3708), its landing injuries going with the rest. A planet with two Gun Emplacements and a Planetary Shield intercepts 30% of the crafts of level 0 squads, 24% at level 4 (Gilad, 2026-12-25). [Amended by 3804: the Military Outpost 5% and the Capital City 20%.] |
| 3727 | A: the colony screen's building info gives a building's intercept chance, so the player sees which buildings intercept; over B, the planet panel's total only (Gilad, 2026-12-25). |
| 3728 | B: transporters waiting for the shields have no test, vanilla having no troop transporter; over A, a test with a transporter module made for it (Gilad, 2026-12-25). |
| 3729 | The field paints a craft in its empire's hull color when the empire wears its colors, as its model is painted in space: each picture comes with a paint mask rendered from the model's own tint map (`_t`), and the paint is the shader's (Gilad, 2026-12-25). |
| 3730 | Each race's default shuttle and troop ship gets two wrecks made by ChatGPT from its renders, one crashed whole and one half blown apart, one of the two picked at random for each craft shot down, in place of 3725's renders; Gilad's first pair, the Terran shuttle's, set the look (Gilad, 2026-12-25). [Amended by 3735: one wreck a craft.] |
| 3731 | Squads an event spawns and a crash's survivors appear on the planet at once, with no craft and no approach, as before (Gilad, 2026-12-25). |
| 3732 | Pirates and the Remnant list no default assault shuttle or troop ship in their race files and have no such designs, so their crafts take the fallback: the generic Assault Shuttle their carriers already launch, drawn with the Terran pictures, its model being the Terran shuttle's (Gilad, 2026-12-25). |
| 3733 | A quarter of the crafts the roll hits blow up in the sky, their burning debris falling and fading away with no wreck, and kill nothing on the ground; the rest crash as 3717 says (Gilad, 2026-12-25). [Amended by 3734: three quarters blow up, a quarter crash.] |
| 3734 | Three quarters of the crafts the roll hits blow up in the sky and a quarter crash, the other way round from 3733's first numbers (Gilad, 2026-12-25). [Half and half since 3761.] |
| 3735 | One wreck a craft, the most broken: of each earlier pair only the half-blown-apart one is kept, and the other crafts' prompt asks for that one alone, with nothing lying around it; with three quarters of the crafts hit blowing up in the sky (3734), crashes are rare (Gilad, 2026-12-25). [Half the crafts hit crash since 3761.] |
| 3736 | B: a row of the combat screen's Space tab gives its squad's intercept chance after its level, in red, on its details line after the strength, and its Land tooltip the same; a row whose craft would not be rolled, over the player's own or an ally's planet or with no war, and a ship landing its squads by transporter, gives none. Over A, the details line's gold, and C, the note line after the ship's name (Gilad, 2026-12-25). |
| 3737 | A: the Land All tooltip adds the intercept chance of the squads listed that may land, one number when they share it and a range otherwise, such as 24-30%; over B, the planet's chance and the level's cut in words (Gilad, 2026-12-25). |
| 3738 | A: the AI has seen a planet's air defense once it has explored the planet, and reads its live chance then, as the player's planet panel shows the chance of an explored planet with an owner, the old injury number having shown under the same rule; an unexplored planet counts as none. Over B, only the chance its own crafts met there (Gilad, 2026-12-25). |
| 3739 | A: the troops the AI asks for a planet are what it needs times 1 / (1 - the chance it has seen), every squad counted at level 0, at most its difficulty's cap: 1.25 Normal, 1.5 Hard, 2 Brutal and 4 Insane, which a 75% chance reaches, so Insane counts the losses in full; a fleet over the planet goes in only when its troops beat the ground strength times the same; over B, any chance at all taking the cap whole (Gilad, 2026-12-25). |
| 3740 | A, and the bombs: an assault's bombing time grows a minute for each 5% of the chance the AI has seen, at every difficulty; and while the AI plans to invade a planet, one of its tasks there asking troops, its bombs that hit where they aim, with no fight on, go for a standing interceptor first, before squads and other buildings, bombs in a fight aiming at a spot and not at a tile as before (Gilad, 2026-12-25). |
| 3741 | The races' 7 ground vehicles stand still: their idle frames are made again from their masters with no rocking, the lights of the 5 that have them still pulsing, so the Pollop Root Crawler's and the Vulfar War Wagon's frames are all alike; the airborne vehicles keep pitching a degree and bobbing (Gilad, 2026-12-25). |
| 3742 | B: when an assault's bombers fall short, the bombing time they cannot cover is made up with troops as before, at 10 troop strength a minute, all but the minutes asked against air defense (3740), whose losses the troops asked already count (3739); over A, those minutes made up too, counting the losses twice. Found by part 2's review (Gilad, 2026-12-25). |
| 3743 | The crafts' pictures on the field, the shuttles and troop ships flying in, are 256x256 rather than 512x512, with their paint masks, and their wrecks the same, so a wreck matches its craft (Gilad, 2026-12-25, building part 3). |
| 3744 | A defender's craft comes in from the left, crossing the field to land behind the combat buildings, the opposite of an attacker's from the right, as Gilad first described the defenders' crafts doing the opposite (Gilad, 2026-12-24, read so building part 3; confirmed 2026-12-25). |
| 3745 | A: the flak as built, each armed interceptor firing about three shells a second at an attacker's craft coming in, bursting at least 20 above the field in a flash and a dark puff, with the flak cannon's sounds; over B, denser, and C, sparser (Gilad, 2026-12-25, from part 3's preview). [A shell every 0.2 s since 3757.] |
| 3746 | A: a craft blown up in the sky breaks into up to 15 burning pieces of its own picture that fly apart, fall and fade in 1.5 s, as built (Gilad, 2026-12-25, from part 3's preview). [Slowed by 3758 and 3899.] |
| 3747 | A: a craft's picture is its empire's race's, by the race's `ShipType`, whatever design carries the squad, so a captured design flies its new owner's craft; over B, a picture for each hull, which would need one for every hull, the Human troop ship flying a generic one (Gilad, 2026-12-25). [A race with no crafts of its own flies its design's race's since 3896.] |
| 3748 | The crafts' wrecks are 256x256 as the crafts are, confirming 3743 for the wrecks (Gilad, 2026-12-25). |
| 3749 | The crafts are drawn half as big on the field, a shuttle 7 units long and a single troop ship 10, their pictures staying 256x256; their shadows, wrecks, fire, sky blast, engine smoke and dust shrink with them (Gilad, 2026-12-25, after part 3). [Engine smoke and dust made bigger by 3760.] |
| 3750 | A: new flak shells, engine smoke and a falling craft's fire trail follow the game's time, the approaches' own seconds, so a paused game fires and smokes nothing new and game speed is followed, while shells already in the air and a sky blast's pieces finish as troop shots in the air do; over B, skipping them while paused. Found by part 3's review: the field's clock runs in real time, so a paused craft stood frozen under flak (Gilad, 2026-12-25). |
| 3751 | A: closing the field forgets the crafts' shells, pieces and timers, so reopening it bursts no old shells at once; over B, leaving them. Found by part 3's review (Gilad, 2026-12-25). |
| 3752 | B: the debug V key's Remnant shuttle is left as it is when its landing order is refused, its Wyvern staying aboard; over A, taking the Wyvern off and landing it at once. Found by part 3's review (Gilad, 2026-12-25). |
| 3753 | A: a sky blast's piece whose picture was unloaded mid-flight is not drawn, the wreck test checks the field's ruins empty after the fight, and step 4b's plan says what is built, a craft tipping nose down and flak about three shells a second. Found by part 3's review (Gilad, 2026-12-25). |
| 3754 | A: a sky blast's pieces that reach the ground lie there and fade with the rest, in place of vanishing as they touch it; over B, leaving it. Found by part 3's review (Gilad, 2026-12-25). |
| 3755 | A: the first time an empire wearing its colors lands in a session, each of its craft's four pictures is painted as it is first drawn, a hitch of about 10 ms each, left as it is; over B, painting all four when the craft first appears. Found by part 3's review (Gilad, 2026-12-25). |
| 3756 | A: the Codex's "Landing defenses" paragraph (100261), which still speaks of the landing injuries part 1 removed, is rewritten in step 5 with the rest of the Codex, as that step lists; over B, now. Found by part 3's review (Gilad, 2026-12-25). |
| 3757 | Each armed interceptor fires a flak shell every 0.2 s at an attacker's craft coming in, about five a second, in place of 3745's about three (Gilad, 2026-12-25, from the game). |
| 3758 | A sky blast's burning pieces move at half speed: their spread, their kick upward, the craft's speed they carry and their fall are all halved (Gilad, 2026-12-25, from the game). [Their spread, kick, carried speed and spin halved again by 3899.] |
| 3759 | C: a hit comes 0.5 to 4 s into the approach, in place of 3716's 1.5 to 4, so the explosions reach farther across the field: by 1.5 s the easing craft has crossed two thirds of it, and every hit bunched up low over the staging area; over A, a point picked evenly along its way, the time following, and B, the same window with less easing (Gilad, 2026-12-25, from the game). [For the crafts that blow up only since 3897.] |
| 3760 | The crafts trail more engine smoke in flight, 40 puffs a second at a size of 1, in place of 24 at 0.4, and raise a bigger cloud as they land and lift off, 24 puffs of dust at 1.2, in place of 12 at 0.7, with 10 puffs of smoke (Gilad, 2026-12-25, from the game). |
| 3761 | Half the crafts the roll hits crash and half blow up in the sky, in place of 3734's quarter and three quarters (Gilad, 2026-12-25, from the game). |
| 3762 | A: a craft on the field sounds an engine winding down as it starts coming in, the ShipSlow sound (`sd_craft_coming_in`), and an engine roaring up as it lifts off, the first 6 s of the Afterburner sound fading over the last 2, which once stood in for a recovered derelict's sound, back as `Ground/sd_craft_lift_off.m4a` (`sd_craft_lift_off`); only while the field is shown, for a craft first seen as it starts, once a craft, and not again within 1 s, so crafts moving together sound once (Gilad, 2026-12-25, his idea; over B, the successful salvage's sound at lift-off). [Amended by 3805: the Afterburner from 2 s to 6 s, louder.] |
| 3763 | A: each race's designs follow its lore: the Terrans balanced, the best rifle with a rocket team, armor and a medkit; the Kulrathi close assault, plasma, heavy armor and Jump Jets; the Vulfen a fast pack, Jump Jets, light armor and rail rifles; the Draylok long-range precision, Scopes, photon and rail rifles, keeping their distance; the Ralyeh energy weapons and shields; the Opteris a machine hive, kinetic and magnetic weapons, heavy plates, Stabilizers and Repair Kits; the Pollops regrowth, healing kits and armor; the Cordrazine heavy firepower, two heavy teams a squad and the War Orb with two cannons (Gilad, 2026-12-25, over B by weapon family and C the same for every race). [3913: each race's weapons are the ones its research brings, its signature pieces kept.] |
| 3764 | A: three tiers, early up to a tech cost of about 550, mid up to about 1500 and late from 2600 (Gilad, 2026-12-25, over B four and C one for each rifle). [Replaced by 3913: the tiers follow each race's research, cut where it gets its ground vehicle and its Ceramic Vest.] |
| 3765 | A: one mixed design a tier: soldiers with one heavy team, vehicles with a gun for buildings and airborne crafts one weapon of each kind (Gilad, 2026-12-25, over B two versions and C no heavy teams). [Amended by 3914: airborne crafts carry any two guns; and by 3913 and 3917: soldiers carry a heavy team when their race has one that keeps them at half speed, none for the Vulfen, the Cordrazine's Mk I and the Pollops' Mk I and Mk II.] |
| 3766 | A: an automatic design a quarter stronger still replaces a race's design, as 3188 says (Gilad, 2026-12-25, over B never while the race has a design of its latest tier and C half). [Replaced by 3776: the share is a setting, 50% in vanilla.] |
| 3767 | A: the strength rating is fixed first, as step 4b2a before the race designs. Squad duels on an empty field, 20 a pairing with sides swapped, showed it picking the wrong winner in 6 of 13 pairings: Plasma Thrower squads rated 2.4 times rail rifle squads lost every duel, Hypervelocity and Polaron Cannon tanks rated two thirds of an Autocannon tank won every one, and keeping distance rated 29% lower won 19 of 20 (Gilad, 2026-12-25, over B, race designs picked by duels with 3766 becoming B, and C, race designs fitted to the old rating). |
| 3768 | A: the rating's reference enemy is one of the empire's own tech, for each kind of squad, its soldiers, ground vehicles and airborne vehicles: the squad its reference picks, the automatic design's picks before 3771, would build; at war the armor and shields of the enemies it has met replace the reference's own. No godsight, and no rating that rates itself (Gilad, 2026-12-25, over B, fixed reference squads by tech tier). |
| 3769 | A: a squad's strength is a reference fight on a line against each reference enemy, worked out with average damage and no dice: both sides start 100 apart, every team walking to where it stops, backing away at three quarters of its speed and firing with falloff and the moving penalty as on the field, both sides shooting until one falls. Replaces 3381's standing target (Gilad, 2026-12-25, over B, only adding the fire a squad takes walking in). |
| 3770 | A: in the reference fight armor comes off each hit unless the weapon's armor piercing beats the target's resist or the hit is critical, and a shield soaks what the shield-pen chance does not let through, as the field does (Gilad, 2026-12-25, over B, armor only). |
| 3771 | A: the automatic design picks its main weapon, heavy team, extra weapons, gear and whether it closes in or keeps its distance by the new rating (Gilad, 2026-12-25, over B, keeping its picks). |
| 3772 | A: a combat building is rated the same way, its weapons against the reference enemies' armor and shields (Gilad, 2026-12-25, over B, leaving buildings on the formula). |
| 3773 | A: a unit walking into its weapon's range keeps on toward where it stops, its effective range, or its max range when it keeps its distance, at its full speed, and fires in the same step once its target is in reach, where it stopped at its max range for a step before; a target backing away kept such a chaser from ever firing, found tracing the duels, where a squad closing in fired 14 shots to the keeping squad's 112 (Gilad, 2026-12-25, over B, stopping 2 inside the max range, which a fast target backing away in a long step defeats, and C both). |
| 3774 | A: the race designs keep each race's weapon families and its signature pieces, the Kulrathi's and Vulfen's Jump Jets, the Draylok's Scope and keeping their distance, the Opteris's Stabilizers and the Cordrazine's two heavy teams and two-cannon War Orb, the Kulrathi always closing in, while armor, shields, kits and keeping distance are left to the rating; 56 of the 72 stayed within 0.8 of the automatic design in the search. The weapon is what the field shows, so each race still looks like itself (Gilad, 2026-12-25, over B, 3763 to the letter, armor, kits, shields and ranges too, 41 in use, C, A with the required gear of the Terrans, Pollops and Ralyeh, 49, and D, one trait a race, 64 but most mid and late designs the automatic one but for it). [3913 runs the search on each race's research path; 3914 opens the airborne crafts' guns and 3915 gives the Ralyeh a shield.] |
| 3775 | A: the rating's reference enemy for each kind of squad is the automatic design that rates strongest against the squad the reference picks give that body, found in a first round, so that late designs no longer all beat a weak reference untouched and rate alike; and the square law's ratio raises each side's loss by 0.01 (`LossFloor`), so that a scratch against an untouched enemy rates near even, not a quarter. Late tanks, all 120.2 before whatever their gun, now rate apart as their duels go, the Hypervelocity and Polaron tanks 20-0 and 10 times the Autocannon one, and the plasma tank closing in 0-20 and half the Polaron one keeping its distance; same-kind pairings agree with the duels in 9 of 10, the other near even (Gilad, 2026-12-25, over B, keeping the rating and looking again in 4c). |
| 3776 | A: the AI builds the strongest premade design for the AI it can build for a body, a race's or a mod's, and its automatic design only where none can be built or where it rates `AutomaticTroopDesignGain` percent above it, a new `Globals.yaml` setting, 50 in vanilla, in place of 3766's quarter; a squad's refit to the AI's design still asks a quarter. Gilad weighed mods whose numbers differ, where the automatic search can pick odd loadouts no one chose (Gilad, 2026-12-25, over B, premade designs only as for ships, and C, as it was). |
| 3777 | A: a single troop ship, slower than an assault shuttle, faces the planet's intercept chance raised by 5 points (`AirDefense.TroopShipPenalty`), at most 75% and only where the planet has a chance, before its squad's level cuts it; an assault shuttle, a carrier's shuttle and a carrier's row, its squads coming down in its shuttles, face the planet's chance. The Space tab's rows and the Land tooltips give it, and the planet panel's tooltip says so; the AI's expected losses still count the planet's chance (Gilad, 2026-12-25, over B, 3 points, and C, half again). |
| 3778 | Saturn removes the old SunBurn code: the `SynapseGaming-SunBurn-Pro/` folder, the old `SDSunBurn` project of 223 files not in the solution, and the stand-ins for its types the game still carries, `Ship_Game/Data/Mesh/SunBurnStubs.cs` and `SunBurnReaderStubs.cs`, with the game's code that still names SunBurn or SynapseGaming types, 23 files, moved to the game's own (Gilad, 2026-12-25). |
| 3779 | A: an unarmed squad's rating is nothing against every kind, kept with its loadout's rating, so every strength the game shows or the AI adds up gives it none, the Doctrine's included; the check had stood in two of the squad's strengths, worked out at each call, and the Doctrine still showed such a squad at the quarter floor. B kept the check in the strengths and added it to the Doctrine's. Found by the second review of 4b2a (Gilad, 2026-12-25). |
| 3780 | A: the test of the reference soldiers' own rating also checks that an unarmed squad rates and shows nothing; an AI fleet's troops aboard counted to the fraction is covered by the fleet test that found it, and the share of flyers to a tenth and the fallback body for a kind the empire has none of stay untested. B tested all four. Found by the second review of 4b2a (Gilad, 2026-12-25). |
| 3781 | A: a squad's intercept chance is always asked for a craft, the one it rides or lands in; the shortcut that took the squad's ship, used by tests alone since 3777, goes. B kept it. Found checking 3777 after the second review of 4b2a (Gilad, 2026-12-25). |
| 3782 | Saturn's executable is code-signed, so antivirus programs do not flag it (Gilad, 2026-12-25). Replaced by 4015. |
| 3783 | B: the airborne race designs carry one weapon of each kind, as 3765 says: the Multibarrel Cannon, the only airborne gun that aims at units before buildings, beside one anti-armor gun of the race's own, in either slot, the Multibarrel serving every race as the rocket team serves every race's soldiers; the search had given them two of the same gun. Found checking the designs before their commit (Gilad, 2026-12-25, over A, keeping two of the same gun and amending 3765). [Amended by 3892: the Pollops' Mk II and Mk III soldiers carry a Heavy Disruptor team.] [Replaced by 3914: any two guns of the race's own.] |
| 3784 | B: the Pollops' designs wear armor and a healing kit, as their lore says (3763), where 3774's open gear had made all nine the same as the Terrans'; their soldiers now differ, while their ground vehicles and early and mid airborne crafts, the Terrans' already wearing both, stay alike. Found checking the designs before their commit (Gilad, 2026-12-25, over A, leaving them alike). [Since 3913 they wear both once their research has both; their Mk I and Mk II soldiers carry no heavy team (3917).] |
| 3785 | A: the mixed airborne designs are kept though 18 of the 24 rate under two thirds of the automatic design, which the AI then builds in their place (3776): the Multibarrel's small hits lose more to armor, and the reference fight holds no building, so a gun's aim at buildings first, what the mix is for, never counts. 4c weighs a building in the reference fight, which would weigh the soldiers' rocket team too (Gilad, 2026-12-25, over B, back to two of the same gun with 3765 amended, and C, a building in the reference fight first). [Since 3798 no vanilla weapon aims at buildings first, and 3795 keeps the reference fight without a building.] [Moot since 3914.] |
| 3786 | A: step 4c starts with the rating's questions, with 4b2a's duel probe: the Spider Tank against the Space Marines (3557), late tanks tying at the end of the tech tree, and a building in the reference fight (3785), since a building would change which designs the AI builds; then the probe's ground measures, the galaxy runs and the findings, each fix its own decision. B ran the galaxies first (Gilad, 2026-12-25). |
| 3787 | A: the AI-only game probe (`UnitTests/Probes/AiGameProbe.cs`) counts ground combat for each AI empire, committed with 4c so a mod can probe it too: squads landed on enemy planets, landing crafts rolled and shot down with the chance they faced (3706, 3777), ground fights won and lost attacking and defending and how long they last, squads lost and their strength, squads fielded by kind and by design, a race design or the automatic one, wounded squads waiting on their planets to heal before they launch and for how long (3638), and troops asked for an invasion against troops landed. B kept them in a copy outside the repo (Gilad, 2026-12-25). |
| 3788 | A: the galaxy runs play four sides, 20 galaxies of 1,500 turns each: this branch; with 3335 B, the AI's ship-technology check reading every type a technology has; with `AutomaticTroopDesignGain` 0, the AI building whichever design rates stronger, to see whether the race designs that lose their duels cost it planets; and Jupiter's `main` on its own galaxies, Saturn loading only its own save version, for planets, wars and losses. B left out Jupiter, C played this branch and 3335 B only (Gilad, 2026-12-25). |
| 3789 | A: the galaxies are the probe's own, Medium, 5 AIs and Brutal with the player locked out, the locked-out race rotating through the eight galaxy by galaxy, so every race's designs are measured, the Terrans' too. B always locked out the Federation (Gilad, 2026-12-25). |
| 3790 | A: the AI's building weapon picks count shield penetration against the shields of the enemies it has met, which settles 3524: since 4b2a the reference fight rolls it, so the squads' rating, the Doctrine and refits count it already. B left the building picks without it (Gilad, 2026-12-25). |
| 3791 | A: the note that an AI kept fleet's troops aboard are rounded down (`MilitaryTask_KeptFleets.cs`) leaves 4c's list: the troops needed are a whole number, so taking off the troops aboard rounded down asks for what rounding the shortfall up asks, as gathering troops does since 4b2a, whose change only moved its loop's stop by less than a point. The extra squad the pool's troop pick always adds (`FleetShips.GetTroops`) waits for the probe's troops asked against landed (Gilad, 2026-12-25). [3928: the pick gathers by real strength, with no extra squad.] |
| 3792 | A crashed craft's wreck keeps its heavy smoke, 10 puffs a second half as large again, until the fight ends, where a vehicle's wreck thins to a wisp (3283) (Gilad, 2026-12-25). |
| 3793 | Each crashed craft's wreck lies at its own angle, from -45 to 45 degrees about the point where it touches the ground, the same each time it is drawn (Gilad, 2026-12-25). |
| 3794 | After the duels, one galaxy on this branch is played first, to catch problems early, then the 20-galaxy runs (Gilad, 2026-12-25). [Amended by 3918: five galaxies first.] |
| 3795 | A: the reference fight holds no building. On the field one unarmed combat building, a Gun Emplacement with no weapons, decided the race designs' duels against the automatic design for whoever defended: the defender won 155, 194 and 204 of 240 for soldiers, ground and airborne vehicles, the attacker 25, 8 and 13, where an empty field gave the defender 136, 142 and 59 and the attacker 85, 56 and 41, as the attacker's cannons and rockets shot the building first, the airborne designs' Multibarrel bringing no edge of its own; a building in the reference fight would rate every squad as an attacker. B put one on the reference enemy's side (Gilad, 2026-12-25). |
| 3796 | A: the AI's and the automatic settings' building weapon picks compare reference fights in place of damage a second: a building armed with the weapon alone, at full health, with the median health, armor and AP resist of the game's armed combat buildings, against the empire's reference soldiers, ground vehicles and airborne vehicles, with the armor, AP resist and shields of the enemies met at war, so they count shield penetration with its recharge, soldiers' armor, AP against resist and the enemy firing back, as the squads' rating does (3790); a tie goes to the better other side before the name, so where nothing gets through the armor of the vehicles met, Vehicle automatic takes the best against soldiers. B scaled the damage a second by how much of the enemy's shield a weapon gets past (Gilad, 2026-12-25). |
| 3797 | A: late tanks tying against soldiers is settled as a rating question: at the end of the tech tree no tank weapon gets through the reference soldiers' 25-point shields, every one rating 22.6 against them and dying untouched, as late tanks lost all 20 field duels against late shielded soldiers in 4b2a; the tank's weapon is picked against vehicles, the Hypervelocity Cannon, and no weapon and gear pair rates above the automatic design. That late tanks cannot hurt shielded soldiers goes to the balance pass. B looked for a fix in 4c (Gilad, 2026-12-25). |
| 3798 | Gilad's sheet paste of 2026-12-25 (baseline 2026-12-23a): the Rocket Launcher, the Heavy Disruptor, the Heavy Laser, the Plasma, Photon, Hypervelocity and Polaron Cannons, the Autocannon, the Mass Driver and the Remnant Pulse Cannon aim at no target first, their `GroundTarget` left out, so each aims as such a weapon does (2968 A): within its reach a building stands one chance among the units there, and a unit with nothing in reach goes for the nearer of a squad or a building, where they shot combat buildings first; the rifles, the Basic Cannon and the Multibarrel Cannon still aim at troops first. Sheet baseline 2026-12-25a (Gilad, 2026-12-25). |
| 3799 | A ground weapon's shot explodes on the field when its `ExplosionRadius` is above 0, as a ship weapon's does, or when it is a missile, a torpedo or a bomb, where aiming at buildings first made it explode until 3798; the ten weapons of 3798 get 5, as vanilla's bombs have since 3692, so the field looks as before, and the balance sheet gains the field for Gilad to set (Gilad, 2026-12-25, over A, a new field, B, every weapon only vehicles carry, and C, rockets alone). [Amended by 3800: the sheet sets each radius, and the Heavy Laser, the Plasma Cannon and the Polaron Cannon explode no more; by 3803: the explosion's size follows the radius; by 3807: the shot bursts on the units around it.] |
| 3800 | Gilad's sheet paste of 2026-12-26 (baseline 2026-12-25b): the Rocket Launcher reaches 75 at most; the Heavy Disruptor does 15 soft damage at a range of 55-70; the Magrail Rifle's range is 30-60; the Plasma Cannon does 15 hard damage at a range of 20-35; the Remnant Pulse Cannon does 13 soft damage; the Photon Cannon fires every 3 s, the Hypervelocity Cannon every 2 s and the Polaron Cannon every 0.8 s; the Wyvern Talons do 12 soft damage; and the explosion radius is 6 for the Rocket Launcher and the Mass Driver, 7 for the Heavy Disruptor and the Photon Cannon and 8 for the Remnant Pulse Cannon, while the Heavy Laser, the Plasma Cannon and the Polaron Cannon have none, their `ExplosionRadius` left out, so their shots no longer explode on the field (3799). Amends 3468 and 3799. |
| 3801 | A: an infantry squad's main teams carry a weapon that aims at troops first whenever the body can carry one, in the reference picks and in the automatic design, and the heavy team any weapon that does not aim at troops first; since 3798 the Rocket Launcher and the Heavy Disruptor, aiming at anything, could be a main weapon, and every automatic Mk I and Mk II soldier design came out three Rocket Launcher teams, where it had two Plasma Thrower or Photon Rifle teams and a rocket team. A body that can carry no weapon aiming at troops first takes the best that does not aim at buildings first, as before. Amends 3374 (Gilad, 2026-12-26, over B, the all-rocket squads the fights rate strongest, and C, the Rocket Launcher and the Heavy Disruptor aiming at buildings first again; from 4c part 1's review). |
| 3802 | A: the reference picks give a vehicle whose main weapon does not aim at troops first the best weapon that does in its other slots, and one whose main weapon aims at troops first the best that aims at buildings first, either taking a weapon that aims at anything when none fits; since 3798 a main weapon aiming at anything got a second that did not aim at troops first, so the reference airborne vehicles had lost the Multibarrel Cannon. Amends 3374 (Gilad, 2026-12-26, over B, as it was; from 4c part 1's review). |
| 3803 | A: a shot's explosion on the field, its particles, flash, smoke and fire, grows with its weapon's `ExplosionRadius`, its size the radius over 5, so 5 keeps 3799's look and 8 is 1.6 times as big; a missile, a torpedo or a bomb with none, and a critical hit or a kill by a weapon with none, explode at the size of 5. Amends 3799 (Gilad, 2026-12-26, over B, one size whatever the radius; from 4c part 1's review). |
| 3804 | Gilad's sheet paste of 2026-12-26 (baseline 2026-12-26b), the sheet's buildings showing their `InterceptChance` in place of the landing injury that 3698 ended: the Military Outpost intercepts 5% and the Capital City 20%, both armed, so every homeworld starts with 20%. Amends 3726. |
| 3805 | A: a craft's lift-off sound is cut from the Afterburner sound from 2 s to 6 s, fading over the last 1.5 s, at volume 0.4 like its coming in, so its roar comes during the 2 s it takes to climb away; 3762's first 6 s began 14 dB under the roar and reached it 2.75 s in, after the craft had gone, at volume 0.3, and Gilad could not hear it in the game. Amends 3762 (Gilad, 2026-12-26, over B, the old cut at volume 0.5, and C, the medium afterburner's first 4 s). |
| 3806 | C: the race designs' search of 4b2 runs again once Gilad's balance pass on the weapons settles, before the first Saturn galaxy of 3794: since 3800's numbers and 3801-3802 the automatic design rates 50% above 46 of the 72, where it was 23, and in 20 duels each 6 race designs win clearly and 41 lose clearly (Gilad, 2026-12-26, over A, now, and B, left to the AI's choice of 3776). [Done by 3913: the automatic design rates 50% above 6 of the 72.] |
| 3807 | Gilad's rule: a ground weapon with an `ExplosionRadius` hurts the units near where its shot lands, every unit within the radius taking the same damage, with no falloff, less 7% for each level of its squad, while the shot's target takes its full damage, on a field of 200 x 120 (Gilad, 2026-12-26). Amends 3799, under which the radius was a look only. [Amended by 3888: 30% of the shot's damage, 2 points less for each level.] |
| 3808 | B: a burst hits everyone in its radius, the shooter's own side and its allies too (Gilad, 2026-12-26, over A, only the units of empires at war with the shooter, as a bomb's). [Amended by 3820: no friendly fire at all.] |
| 3809 | Gilad: a burst on a hit airborne vehicle hits airborne units only, and on a hit ground unit ground units only, over A, the kinds the weapon can hit, and B, everyone; a shot at a building and a miss burst on the ground, so on ground units, and a unit in the staging area is spared, as from bombs and shots (Gilad, 2026-12-26). |
| 3810 | A: each unit a burst reaches takes the shot's soft damage if a soldier and hard if a vehicle, with the shooter's techs and level, less its squad's level's cut, through its own shield, with a shield-penetration roll of its own, and its armor, never as a critical hit; a burst that finishes off a squad at war with the shooter levels the shooter up as a kill by its shot would (Gilad, 2026-12-26, over B, past shields and armor). |
| 3811 | A: combat buildings take no burst; a shot at one bursts where it lands on the building's edge, on the units there (Gilad, 2026-12-26, over B, the combat buildings in the radius taking hard damage too). |
| 3812 | B: a miss bursts too, on the ground 6 beside its target across the line it came along, the side picked by the fight and saved with a shot in flight, so the field draws its explosion where it burst; a miss by a weapon with no radius still lands as dust (Gilad, 2026-12-26, over A, only hits). [Amended by 3818: a burst's miss lands its radius plus 1 beside its target, beyond its own reach of it, and any other miss 5 beside.] |
| 3813 | A: the reference fight counts bursts: a hit also reaches the share of the other units on the target's ground or in its air that the burst covers, its radius squared over 8 squared, 8 being how far from their spot a squad's units stand as a fight starts, at most all, and a miss that share of every unit on the ground, each at the burst's damage less its level's cut, through armor and shields as a hit, never critical; the shooter's own side is never near enough to count. In 3767's 14 calibration pairings, 20 field duels each, it picks the winner in 11, calls even one the duels give 15 to 5 and misses two, where the same rating blind to bursts picks 10 and misses three: photon rifle squads with a Heavy Disruptor keeping their distance win 17 to 3 against the same closing in, which it rates 14% stronger and the blind rating twice as strong, and Polaron tanks beat Autocannon tanks 20 to 0, the Autocannon's burst lifting it against the reference soldiers in a duel of tank against tank (Gilad, 2026-12-26, over B, the rating blind to bursts until 4c). [Amended by 3818 and 3819: a miss's share leaves out a target on the ground, as a hit's does, and the radius is the one the empire's technologies widen.] |
| 3814 | A: the Armory's Active Item panel lists a bursting weapon's explosion radius after its max range, its rows closing up from 22 px so a weapon with more of them still fits the panel at 1680x1050; the research screen's tooltip for a ground weapon says how far its shots burst; and the Codex's Squads entry gains a sentence on bursts, English only; text ids 7674 and 7675 (Gilad, 2026-12-26, over B, no new text). [Amended by 3819: the Armory's radius is the one the player's technologies widen, in gold when widened, the research screen's the base one.] [Amended by 3873: the research screen gives a description, not numbers.] |
| 3818 | Gilad: a miss by a weapon that bursts lands just beyond its own burst's reach beside its target, its explosion radius plus 1, so its burst never reaches the shot's target, and a miss by any other weapon lands 5 beside it, where both landed 6 beside; the reference fight's miss leaves out its target on the ground as a hit does. Found by the review of 3807-3814: at 6, a miss by a weapon of radius 7 or 8 always hurt its target, as hard as a hit but never critical, and one of radius 6 did as the rounding of its angle fell, while the texts said every other unit (Gilad, 2026-12-26, over A, sparing the target, and B, hurting it with the texts reworded). |
| 3819 | B: the empire's explosion radius technologies widen a ground weapon's burst as they do a ship weapon's, each of its tags adding its bonus share of the radius: the burst's reach, where its misses land, the reference fight's share and its explosion's size on the field; the Armory shows the widened radius in gold and the research screen the base one, and the Codex's Squads entry says so (Gilad, 2026-12-26, over A, leaving them out and saying so). [Amended by 3873: the research screen gives a description, not numbers.] |
| 3820 | Gilad: no friendly fire at all: a burst hurts only the units of empires at war with the shooter, never the shooter, its own side or its allies (Gilad, 2026-12-26). Amends 3808. |
| 3859 | A: with main merged in, the shipyard's bottom bar fits the Armory button at a 1280x720 layout, its name and search boxes shrinking to 90 pixels where room runs out, where they stopped at 100; the chain lightning performance battle turns boarding off, as the troop ships would send boarding parties (Gilad, 2026-12-26). |
| 3860 | Saturn's screens at a UI Scale: the Armory's frame and pages lay out in their own screen's size, a sprite batch begun with its own transform, as the zoomed battlefield's, is drawn at the UI Scale, the switch between the planet grid and the battlefield lays its layers back at the display's size, and the battlefield's particles are projected over the screen's layout (Gilad, 2026-12-26). |
| 3861 | Gilad: the debug V key lands a Remnant squad of a random design among each major race's design for every body it can build, where it always landed a Wyvern; Z still lands a Wyvern for the player (Gilad, 2026-12-26). |
| 3862 | The probe's ground measures of 3787 are their own file, `UnitTests/Probes/AiGameProbe.Ground.cs`, joined to the probe by partial methods, so Jupiter's `main` of 3788 builds and runs the same probe with that file left out, writing no ground files (2026-12-26). |
| 3863 | The probe counts a squad fielded when it stands on a field while a fight is on, once over its life, by kind and by its design: a race design, the automatic design, the body's premade design or none, at its rated strength when first seen; landed, each time a squad lands from a craft on an enemy planet it is not already on; lost on the ground, when it leaves a planet dead, to a fight or to bombs; and lost in the air, aboard a craft shot down (2026-12-26). |
| 3864 | The probe takes a fight's defenders to be the planet's owner when it starts and the empires allied with it when the fight ends, and every other empire with squads on the field or crafts coming in to attack; an attacker wins when the fight ends with the planet its own or an ally's, a defender when it ends with its first owner; fights on a planet with no owner are not counted (2026-12-26). |
| 3865 | The probe counts an invasion for each planet an AI task asks troop strength for, open while the task lives, as its fleet goes on to the next planet before the last one falls: the strength asked is the task's last ask for that planet before its first squad lands there, the strength landed is the rated strength of the squads that land there, each credited to the task that sent its troop ship or its carrier, noted while the ship flies in, as a fleet lets go of a ship once it starts landing, else to the empire's invasion of that planet; it is won once the planet is the empire's while it is open (2026-12-26). |
| 3866 | The probe counts a wounded squad waiting while it stands below full health on its own planet out of a fight, every turn, and records its wait in turns once it heals there; a wait ended by a fight, a launch or its death is not recorded (2026-12-26). |
| 3867 | 3789's rotation: `PROBE_PLAYER=all` takes the major races in the race screen's order, the Federation first, galaxy n locking out the n-th in turn, so 20 galaxies lock out the first four races three times and the other four twice (2026-12-26). |
| 3868 | A: an AI ship's boarding check no longer rates its squads' boarding strength before it has a target in reach that it may board, and rates it once a check, where it rated it twice; in the chain lightning battle of 400 troop ships Saturn's sim step went from 5.8 ms to 3.8, against Jupiter's 2.4 to 2.9, a squad's rated strength costing far more than Jupiter's. The pirates' flee home after a check with no boarding strength never ran, the check returning first, and goes (Gilad, 2026-12-26, over B, also keeping each squad's strength, and C, leaving it). |
| 3869 | A: step 4d's notes from phase 5's review are left as they are, measured on the Debug build: a full field of 35 squads a side costs 0.19 ms a sim step, 35 squads against the combat buildings alone 0.06 to 0.11 ms, an owner and its ally sharing a planet at peace 0.04 ms, the combat screen on the full field 0.02 ms to update and 1.8 ms to draw a frame, and an empire's automatic designs and ground ratings are rebuilt about 135 times in a galaxy of 1,500 turns, at 2.5 to 4 ms each, 47 ms with every ground weapon and piece unlocked. B did them anyway (Gilad, 2026-12-26). [143 ms with everything unlocked, and about 6 to 10 ms a rebuild in a typical game, since 3901's doubled HP: 3910.] |
| 3870 | A: `UnitTests/Troops/GroundFightPerformanceTests.cs` keeps these timings, run by a plain local test run and skipped on AppVeyor, as the chain lightning's are (Gilad, 2026-12-26). |
| 3871 | Gilad: an AI ship checks for boarding once a second of its life, the second its once-a-second update counts, where it checked every sim step in combat; the player's own ordered target is still checked every step. With 3868 the battle of 400 troop ships costs what Jupiter's does, 2.4 ms a step (Gilad, 2026-12-26, over B, twice a second). |
| 3872 | A: while the balance pass and 4c wait, step 5, the Codex and tooltips, goes ahead; over B, Saturn's release prep, and C, the AI's kept fleets (Gilad, 2026-12-26). |
| 3873 | A: on the research screen a ground weapon or piece shows a short description of what it is, a text its XML names (`GroundDescriptionIndex` for a weapon, `DescriptionIndex` for a piece), in place of the sentences of its numbers, which stay in the Armory; one naming none shows only its name. Vanilla's 45 are written plain, without numbers; over B, weapons only (Gilad, 2026-12-26). |
| 3874 | A: step 5's Codex under Ground Combat: Landing and a new Air Defense; Squads, Weapons and Armor and Equipment, split from Squads and Weapons; The Battlefield, Fighting and Combat Buildings, split from The Battle; a new Falling Back; Taking a Planet and Bombardment; a new Armory with Troop Designs, Building Weapons, Troop Doctrine and Resolve under it. Capturing Ships stays under Warfare, rewritten. Over B, fewer splits (Gilad, 2026-12-26). [The Tactical View joins them by 3911.] [Amended by 3927: The Boarding Fight split from Capturing Ships.] [Bursts and Beams joins them by 3939.] |
| 3875 | Step 5 is built in six parts, each shown before its commit: 1 the research screen's descriptions (3873); 2 Squads, Weapons and Armor, Equipment; 3 The Battlefield, Fighting, Combat Buildings, Falling Back; 4 Landing, Air Defense, Taking a Planet, Bombardment and Ground Combat's own text; 5 the Armory and its four; 6 Capturing Ships, the colony screen's, Garrison and Ports', Planetary Qualities' and Scouting's entries, the Armor and Fighter Theory technologies' descriptions, the other tooltips and hook rows, and text 6008 deleted (Gilad, 2026-12-26). |
| 3876 | A: each pirate faction has three troop designs, Basic, Improved and Advanced, named in its race XML and used by its ships; over B, three roles side by side (Gilad, 2026-12-26). [Amended by 3885: the names go in `FactionInfantryDesigns`.] |
| 3877 | A: the pirate designs use existing infantry bodies with pirate loadouts, kept to the pirates; over B, new bodies with their own art (Gilad, 2026-12-26). |
| 3878 | All of a pirate faction's squads come from its designs, on its ships, its boarding shuttles and its bases, at its current tier, and a pirate race XML naming none is reported at load (Gilad, 2026-12-26). |
| 3879 | A: the pirate troop designs are their own step of phase 6, 4e, after step 5's part 1 and before the probe's Saturn runs, since pirates board AI ships in those games; over B, after step 5 (Gilad, 2026-12-26). |
| 3880 | A: the Corsairs' designs are on the Space Marine, after their Terran hulls, and the Draugar's on the Vulfar Grunt; over B, the Draugar on the Ralyeh Cleric, and C, both on the Space Marine (Gilad, 2026-12-26). |
| 3881 | A: a pirate faction's squads take the tier its level gives its ships, a ship the tier of the moment it is built, its squads keeping theirs; over B, by the ship's own tier (Gilad, 2026-12-26). |
| 3882 | A ship design with troop bays whose squads are all vehicles, as naming vehicle designs on every barracks can make it, gets a design issue saying it cannot board ships, vehicles never boarding (Gilad, 2026-12-26). [Its icon since 3909.] |
| 3883 | A: pirate squads are about even aboard a ship with an empire's squad of their tier, weaker on the ground; over B, stronger, and C, weaker (Gilad, 2026-12-26). |
| 3884 | The six pirate designs, from 20 field and 20 boarding duels each against the Space Marine and Vulfar Grunt of their tier: Basic, the Basic Rifle and a Flak Vest for both; Improved, the Corsairs' Laser Rifle with Heavy Plate and a Medkit, the Draugar's two Laser Rifles and a Rail Rifle with a Flak Vest and a Medkit; Advanced, the Corsairs' Hypervelocity Rifle with a Composite Vest and a Personal Shield, the Draugar's two Plasma Throwers and a Heavy Disruptor with a Composite Vest and Jump Jets (Gilad, 2026-12-26). The duels found the Plasma Thrower winning most boardings, as range, speed and bursts do not count aboard, for the balance pass. |
| 3885 | A: one rule for every faction: its race XML names its infantry designs by tier and its vehicle designs if it has any, its ships filling their squads as the Doctrine does; the Remnant names the Wyvern and the Ancient Assault Drone; over B, separate fields for pirates and the Remnant (Gilad, 2026-12-26). |
| 3886 | Gilad: an automatic design never lets a soldier's team lose more than half of its body's speed, where it only kept them from stopping; the reference design its search starts from keeps to it too, and a vehicle may lose more (Gilad, 2026-12-27). [Amended by 4058: an airborne vehicle keeps half too; a ground vehicle may lose more.] |
| 3887 | A: the faction designs stay away from the empires by their own folder, `FactionTroopDesigns`, and a mark that keeps any empire from counting them unlocked; over B, pirate bodies of their own, copies of the Space Marine and the Vulfar Grunt that no technology unlocks (Gilad, 2026-12-27). |
| 3888 | Gilad: a burst deals each unit it reaches 30% of the shot's damage, 2 points less for each level of the unit's squad, 10% at level 10, where it dealt the whole damage less 7% a level; the reference fights count it the same way (Gilad, 2026-12-27). |
| 3889 | Gilad: the Laser Rifle's shots are drawn at scale 1, and the Multibarrel Cannon's as `superlong_yellow` at 1.1, sounding its fire cue every shot (`SalvoSoundInterval` 1); the Heavy Disruptor keeps `heavydisruptor`, `sd_weapon_flakcannon_explode_01` and `projLong_02_green` at 1.4. Amends 3514 (Gilad, 2026-12-27). [Amended by 4053: the Laser Rifle's shots are `projPulse_01_red_1` at 0.75, and the Heavy Disruptor fires `disruptor`, its shots at 1.] |
| 3890 | Gilad's balance sheet (baseline 2026-12-26c): the infantry armor and gear slow their wearer less, the Flak Vest -0.25, the Heavy Plate -0.5, the Ceramic Vest -0.75, the Composite Vest -1, the Crystal Weave -1.25, the Personal Shield -0.25, the Heavy Personal Shield -0.5, the Medkit -0.25 and the Field Surgery Kit -0.5 (Gilad, 2026-12-27). |
| 3891 | B: the premade race designs keep every soldier team at half of its body's speed or more, as 3886 keeps the automatic design: the Space Marine, Owlwok Infantry, Ralyeh Cleric and Opteris Warrior Mk II wear a Scope and a Field Surgery Kit, and the Ralyeh Cleric Mk III a Heavy Personal Shield and a Scope, where the rocket team with their heavier gear kept 1.75 to 2 of 5 (Gilad, 2026-12-27, over A, leaving them as they are, and C, the AI never picking them). [3913's designs replace these and keep the rule, a test checking every vanilla soldier design, and since 4057 every airborne one.] |
| 3892 | B: the Pollop Skroderiders Mk II and Mk III carry a Heavy Disruptor team in place of the rockets and keep their Ceramic Vest and Field Surgery Kit and their Composite Vest and Medkit, the armor and kit 3784 gives the Pollops; with a rocket team only the Flak Vest and the Medkit fit (Gilad, 2026-12-27, over A, the Flak Vest and the Medkit). [Replaced by 3913: the Pollops' Mk III soldiers carry a Heavy Disruptor team in Crystal Weave with a Field Surgery Kit, and their Mk I and Mk II none (3917).] |
| 3893 | A: a unit on the move fires first at what is within its weapon's reach, picking there as a unit that stands does, its weapon's kind first, keeps that target while it is in reach, and trades a target beyond its reach for one in it; only with none in reach does it pick among the 3 nearest of its kind anywhere and walk toward it. A Rocket Launcher team walked past the soldiers in its reach toward a vehicle at the far end of the field without firing, so two Space Marine squads lost to two Vulfar Grunt squads they beat with no vehicle behind them. Amends 3375 (Gilad, 2026-12-27, over B, its kind first only while no more than about 1.5 times as far as the nearest other enemy, and C, keeping 3375). |
| 3894 | A: a unit or a combat building about to fire leaves a target that the hits already on their way will kill, counting each hit's damage through the target's armor, rolled as it is fired, against its HP and shield, for one in reach that they will not, and picks among the doomed only when every enemy in reach is. On a full field of 35 squads a side 63% of the Hypervelocity Rifle's hits landed on a target already dead, most fired at it by other soldiers; 16% do now (Gilad, 2026-12-27, over B, a shot whose target fell hitting an enemy where it stood, C, picking among more than the 3 nearest, and D, leaving it to the balance pass). |
| 3895 | Debug V sends its Remnant squad down in the assault shuttle of the race whose troop design it was picked from, still flown by the Remnant, in place of the Remnant's own, so every race's shuttle can be seen on the field (Gilad, 2026-12-27). |
| 3896 | A craft whose empire's race has no crafts of its own, as the Remnant's, the pirates' and the Revoran's, is drawn as its design's race's before the Terran's, and a craft whose design is any race's default assault shuttle is drawn as a shuttle, so the Remnant squad debug V sends down shows the shuttle of the race it was picked from; a captured design still flies its new owner's craft (3747) (Gilad, 2026-12-27, from 3895). |
| 3897 | B: a craft that crashes is hit over the battlefield, before it reaches the staging area, when its speed will carry it onto a fall spot picked evenly from the staging area's edge to where a craft hit as it comes over the field lands, at a random depth, the hit's time following from the spot; a craft that blows up is still hit 0.5 to 4 s in, over the staging area too. The crafts slow as they near their spot, so a crash timed evenly would fall mostly on the near half; over A, the spot following an evenly picked time. Amends 3717 and, for crashes, 3759 (Gilad, 2026-12-27, B with the depth at random). |
| 3898 | A crashing craft drops from where it was hit onto its fall spot in a straight line over the ground, starting at 30% of the speed it flew at (`AirDefense.FallCarry`) and slowing to a stop as it lands, while it falls ever faster from its height, in place of an arc toward a spot anywhere on the battlefield, which threw it up and back across the field (Gilad, 2026-12-27). |
| 3899 | A: a sky blast's pieces fly apart at half the speed again, their spread, their kick upward, the craft's speed they carry and their spin halved, their fall and their 1.5 s as before; over B, the whole break-up slowed to half, a quarter of the gravity and 3 s. A crash throws no pieces, its fire trail, burst and wreck as before; over B, a few pieces as it lands (Gilad, 2026-12-27). |
| 3900 | The colony build list's Troops tab names each body alone in its header, with no count of its designs; texts 7416 and 7417 are gone (Gilad, 2026-12-27). |
| 3901 | Ground units died too fast: on a full field half of all units fell within 2 s of the first quarter, the battle decided about 8 s after the sides met and the rest spent walking. Every ground HP doubles in vanilla's files and defaults: every body names its `UnitHP`, 40 a soldier, 400 a ground vehicle and 240 an airborne one, the defaults doubled to match, the creatures' doubled, every building's `GroundHP`, 400 when left out, and the internal defenses' `BoardingDefenseHPPerPoint` 20; over a 400 x 240 field with a 100-wide staging area and units at half speed, which lengthen the walk but not the dying (Gilad, 2026-12-27, the real numbers in the files over a scale applied as they load). |
| 3902 | A: shields double with the HP in the gear files, their strength and their recharge, so no piece gains or loses against HP and armor; armor stays a flat cut per hit; over B, keeping them (Gilad, 2026-12-27). |
| 3903 | A: healing doubles with the HP: the kits' `HealPerSecond`, 1, 2.5 and 4, and the strength point of healing, so the sickbays' 20 HP a point, the 4 and 10 HP a turn aboard ships and the 20 a turn on a planet heal the same share; over B, keeping them (Gilad, 2026-12-27). |
| 3904 | A: damage and healing counted in strength points, from hits on a ship that kill troops aboard, the sickbays and the planets, keep their share: a strength point is 20 HP. The reference squad's HP doubles to 400 and a building's strength point to 80 HP, so the strength ratings and the strength the AI and the screens show stay as they were; over B, those doing half as much (Gilad, 2026-12-27). |
| 3905 | The HP scale is a setting, `GroundHPScale` in Globals.yaml, 1 in vanilla and 0.1 or more, with a warning at load under that: as the content loads it multiplies the HP the files give, ground gear's shields and healing and the internal defenses' HP a point, and with them the strength point, the reference squad's HP, a building's strength point and a bomb's hit after shield and armor, so a mod or a player scales ground HP with no new build; vanilla's files hold the real numbers. Squads and buildings in a save keep their HP. The sickbay tooltip quotes vanilla's numbers (Gilad, 2026-12-27). |
| 3906 | A reference fight runs until one side falls or 6 minutes pass, twice the 3 it had, as the HP doubled by 3901 makes a fight at contact last about twice as long, so the reference fights still see their end and the strength ratings stay as they were; the 60 s of fire the aim measure assumes stays, so the automatic designs pick as before (2026-12-27, from 3901's review). |
| 3907 | Bombs' soft damage doubles in their files with the HP, the Nuclear Bomb's 8 and the Death Spores' 12, so a soldier without armor loses the share he did and armor stops half as much of it as it did; their hard damage stays, the Nuclear Bomb's 60, so a vehicle or a building loses about half the share it did. Chosen from a table of each bomb's hit on soldiers, vehicles and buildings by armor, over doubling both and over a rule in code keeping every hit's share (Gilad, 2026-12-27). |
| 3908 | C: a ground unit in a bomb's burst, or one a bomb with no fight on the field hits, dodges it 4% of the time for each point of its speed (`OrbitalDrop.BombDodgePerSpeed`), at most 75% (`MostBombDodge`, so no mod's fast unit is immune), a soldier at 5 one time in five, a ground vehicle at 10 two in five and a unit at speed 0 never, and takes nothing; the bomb's population, fertility, planet, shield and building damage land as before. The ship designer's bomb tooltips say so. Over A, a chance falling from the burst's center to 50% at its edge, B, its speed in points as against a shot, and D, a flat 25% (Gilad, 2026-12-27). |
| 3909 | D: 3882's design issue gets an icon of its own, `NewUI/IssueNoBoardingTroops.png`: the assault shuttle bay with a soldier going in under a green arrow and a vehicle under a red X, from the game's own bay picture and the Space Marine's and Federation Battle Tank's icons, where it had the low-troops-for-bays icon of soldiers going in; over A, two vehicles with a red X in place of each arrow, B, the arrows barred by a no sign, and C, a no sign over the bay (Gilad, 2026-12-27, from a preview sheet). |
| 3910 | A: the strength ratings' cost after 3901 is left as it is. The doubled HP makes a reference fight last twice as long, 150 steps of 0.2 s on average against 74, and 17 of a rebuild's 954 fights run to 3906's 6 minutes against 2, so on the Debug build an empire's automatic designs and ground ratings rebuild in 143 ms with every ground weapon and piece unlocked, where 3869 timed 47 ms and the old HP gives 60 on today's code, and in about 6 to 10 ms in a typical game, against 3869's 2.5 to 4, about once every 11 turns. Keeping each gun's target and hit chance while nothing moves gives the same fights and saves nothing, as a fight stands still for 11% of its steps (Gilad, 2026-12-27, over B, a step of 0.3 s, about 100 ms, the premade designs' fights against each other moving 1% on average and 7% at most, and C, 0.4 s, about 75 ms, 16 of 666 fights moving more than 10% and one 35%; neither changed a winner or an automatic pick). |
| 3911 | A: the screen's part of The Ground Battle becomes a topic of its own, The Tactical View, before The Battlefield: opening the view, the tiles at peace, the switch to the battlefield and back, zooming, the assets panel and the sounds; The Battlefield keeps the field itself, as the two together ran past the 3,900 characters an entry holds. Amends 3874 (Gilad, 2026-12-27, over B, trimming The Battlefield). |
| 3912 | A right click on one of the player's squads on the combat screen's grid launches it and leaves the screen open; it also closed the screen, the right click that leaves a popup screen being taken first, where the colony screen already took the squad's click first. Found by part 3's second fact-check (2026-12-27). |
| 3913 | A: vanilla's race designs follow each race's own research, as its AI researches: each race's AI, on its own, picks the research it wants next and gets it at once, as the research screen's Run AI Planner does, over 8 games, a ground weapon, piece or body counting as on its path when it comes in at least 4 of them, at its median step. `Mk I` is built from what the race has by the time it gets its ground vehicle, `Mk II` by its Ceramic Vest and `Mk III` from later research, each tier's design needing something the tier below did not have, in place of 3764's tech costs, under which a race's designs carried weapons its research brings late or never. Each race keeps the signature pieces of 3763 and 3774 with the weapons its research brings: the Kulrathi's soldiers beam rifles, never reaching plasma, the Draylok plasma, photon and polaron weapons, never the rail line, the Ralyeh lasers and then magnetic and hypervelocity rifles, the Opteris fusion and phasor rifles, never the rail line, the Vulfen no heavy weapon and the Cordrazine no rockets, so the Vulfen's soldiers carry no heavy team and the Cordrazine's none until the Heavy Disruptor. Each design is the strongest by the rating among its race's loadouts, every soldier team at half its body's speed or more (3891); the automatic design rates 50% above 6 of the 72, where it was 46 (Gilad, 2026-12-27, over picking the designs again on 3764's tiers). |
| 3914 | Gilad: the airborne race designs carry any two guns their race has, the same gun twice or two, by the rating, dropping 3783's Multibarrel Cannon beside an anti-armor gun, whose designs lost their duels against the automatic design at Mk II and Mk III (2026-12-27). |
| 3915 | Gilad: the Ralyeh's designs wear a shield once their research has one, from Mk II, a Personal Shield on their soldiers and a vehicle shield on their vehicles; with their gear left to the rating they had come out as the Terrans' in all nine. Their Mk II soldiers and airborne crafts now differ; the rest stay alike, as neither race has a shield at Mk I and the Terrans' rating picks one too elsewhere (2026-12-27). |
| 3916 | A: the race designs that lose their 20 duels against the automatic design of their tier are kept: a duel is one squad against one on an empty field, and duels of the same designs moved by up to 7 wins of 20 between two runs; the AI leaves 6 of the 72 for its automatic design anyway (3776), and the galaxy runs' side with `AutomaticTroopDesignGain` 0 (3788) shows whether those it builds cost it planets (Gilad, 2026-12-27, over B, re-picking each by duels among its race's next strongest loadouts). |
| 3917 | A: the Pollops' Mk I and Mk II soldiers carry three rifle teams and no heavy team, in armor and a healing kit, a Heavy Plate or Ceramic Vest and a Field Surgery Kit, as 3784 asks, until the Heavy Disruptor of their Mk III; the rocket team, their only heavy weapon by then, falls below half of its body's speed in armor and a kit (3891). The Mk I rates a quarter of the automatic design, which the AI builds in its place (3776), and draws its duels 8-11; the Mk II wins all 20 (Gilad, 2026-12-27, over B, the rocket team with a kit and a Scope and no armor, and C, the rocket team in armor and a kit below half speed). |
| 3918 | Gilad: the Saturn galaxy runs start with 5 of this branch's 20 galaxies, to see how the battles go, in place of 3794's one, and the rest follow, the five counting among the 20 (2026-12-27). |
| 3919 | The Armory pages test's `[DataTestMethod]` becomes `[TestMethod]`: MSTest marks it obsolete, and the Release build, as the PR Tests workflow and the patch build run it, stopped on the warning. Found building the galaxy probe (2026-12-27). |
| 3920 | Gilad: the automatic troop designs are off for now, by `Empire.AutomaticTroopDesignsOn` in the code, false: no empire builds one; every AI empire, and the player for a body it set no default design for, builds the strongest premade design for the AI it can build for a body, passing over one it marked obsolete, and the body's premade design while none can be built, the player's queued squads and refits following the same pick; the build list's first row is the body's premade design, and that design, the empire's fallback, cannot be marked obsolete. The galaxy runs of 4c had found race designs in 3.6% of the squads fielded, the automatic design rating above them by the time the wars came. The default design's tooltip and the colony screen's and Landing Troops' Codex texts say so and need their best loadout back if the flag is turned on; the tests of the automatic design turn it on for themselves (2026-12-27). |
| 3921 | Gilad: each race has a `<body> Basic` design for each of its bodies in `GroundUnitsDesigns`: the soldiers with the Basic Rifle alone, the ground vehicle with the Autocannon the Armor technology unlocks with it, and the airborne vehicle with two Multibarrel Cannons, which Fighter Theory unlocks with it, 24 designs, so every race builds a design of its own from the start while the automatic designs are off (3920); the bodies' own premade designs stay as they were (2026-12-27). [Since 4105 each is its body's basic design, in `TroopDesigns`, and the old premade designs are gone.] |
| 3922 | Gilad: 3335 stays A. The galaxy runs' side with 3335 B, the AI's ship-technology check reading every type a technology has, lost 268 more ships a galaxy, give or take 104, in 14 of 19 galaxies, and held 2.5 more planets, give or take 1.8, so B is left out (2026-12-27). |
| 3923 | A: the AI's troop planner trains a vehicle, the Troop Doctrine's garrison vehicle pick, while its vehicles stay at or under the Doctrine's garrison share of the squads on its colonies and in their queues, else its garrison infantry pick, as a player's garrison does; it trained its cheapest body, soldiers, until it had 70% of the troops it wanted, and its dearest after, and the AIs of 4c's galaxies stayed at 35% to 40% all game, so a census of four galaxies found 573 soldier squads on their colonies at turn 1500, 38 ground vehicles and no airborne ones. Its ships, with no troop bays, carry no vehicles of the Doctrine's, and the bodies come late, the ground vehicle from turn 400 to 1200 and the airborne one from 1100, both left as they are (Gilad, 2026-12-27, over B, the body whose design rates the most strength for its cost, and C, troop bays on the AI's troop ships). |
| 3924 | A: on the planet of an empire the player is not at war with, ally or not, the combat screen's Land and Land All are grayed out, their tooltip saying where troops land (text 7727, linked to Landing), Land All's shown while it is grayed out. No squad lands there: a ship ordered to land there turns back, transporters included, so pressing them sent a ship or a shuttle for nothing. Over B, leaving them as they were. Found by Codex part 4's fact-check, which also corrected Landing, where troop transporters beamed squads down onto an ally's planet (Gilad, 2026-12-27, asked for allies' planets; the same rule holds wherever there is no war). |
| 3925 | Gilad: the planet list's Send Troops is grayed out on the planet of an empire the player is not at war with, ally or not, where it sent a troop ship that turned back, and the planet panel, which hides its Send Troops there, no longer sends one when the hidden button's place is clicked; both, and the combat screen's Land, ask `Empire.TroopsMayLandOn`, the owner nobody, the empire itself or one it is at war with. Found by 3924's review (2026-12-27). |
| 3926 | Gilad's sheet paste of 2026-12-27 (baseline 2026-12-26c), written into the weapon XMLs: the Basic Cannon 10 soft, 25 hard and 3% critical hits; the Heavy Laser 25 soft and a fire delay of 2 s; the Plasma Cannon 6 soft and 1%; the Autocannon 12 soft and 4%; the Mass Driver 35 soft and 60 hard; the Remnant Pulse Cannon 15 soft; the Photon Cannon 40 soft and 80 hard; the Hypervelocity Cannon 43 soft, 75 hard and 7%; the Polaron Cannon 20 soft. Its armor and equipment speeds were already in the game files by 3890, the sheet's baseline predating them; the sheet is rebuilt on baseline 2026-12-27a. |
| 3927 | Gilad: Capturing Ships splits in two, as rewritten for boarding by squads it ran to about 5,000 characters: Capturing Ships keeps ordering a boarding, the shuttles, boarding on its own, troops aboard and capture, and a new The Boarding Fight after it under Warfare takes boarding defense, the fight, the Intruders view and crew-killing weapons. Amends 3874 (2026-12-27). |
| 3928 | Gilad: the AI gathers troop ships for an invasion until the strength of their squads, as they are, reaches what it asks, where it took one squad more than the strength asked over its typical squad, its strongest body's rating in that body's standard loadout. With the race designs it sends rating about a fifth under that, the second galaxy run found its invasions landing 67% of what they ask, against 85% in the first, while the share they win was not changed beyond chance (2026-12-27). |
| 3929 | Gilad: an AI colony's combat building pick scores each building whole again, for its cost: its ground strength by the formula at full health, its planetary shield strength, 20 for each point of its intercept chance, 50 if it trains infantry, its defense ships by role (3 a drone, 5 a fighter, 10 a corvette, 20 a frigate, 50 any other) and a tenth of its space weapon's offense, as before phase 3, whose change of 2026-12-12 dropped the ground stats and the landing injuries and left only the space offense, so the AI never built a combat building with no space weapon. The ground part is the formula strength, as the reference-fight rating saturates late; the intercept chance takes the landing injuries' 20. The pick still spends the ground defense budget, the colony's defense money times its habitable share times 0.25, 0.3 for a Core colony or 0.5 for a Military one; orbitals spend the rest (2026-12-28). |
| 3930 | Gilad: the Ion Cannon's upkeep is 0.2 a turn, where it had none, so it fit every ground defense budget and a colony could keep adding them (2026-12-28). |
| 3938 | A: in the tactical view, the Land button's tooltip opens Landing and the Bombard button's Bombardment, as Land All's and Bombard All's do, the reasons Land is grayed out and what a bomb does being there; Launch and the panel's arrows still open The Tactical View. Land's and Land All's tooltips say a squad below its Attacking share lands only on your own planets, where they named an ally's too, on which no squad lands since 3924. Over B, all four opening The Tactical View (2026-12-28). |
| 3939 | A: Weapons and Armor, at 4,431 characters past the 3,900 an entry holds, splits: its Bursts and Beams sections move to a new Bursts and Beams after it, with a lead of its own and the bursts in two, Bursts and Who a burst spares; Weapons and Armor's lead points to it and Ground Combat lists it. Amends 3874. Over B, trimming Weapons and Armor to 3,900 (2026-12-28). |
| 3941 | Gilad: phase 6 goes into `saturn-1.70` by pull request now, its galaxy probe (4c) closed after three runs; what 4c left to weigh, with a count of the combat buildings the AI builds to check 3929, waits until after Saturn's release prep (2026-12-28). |
| 3942 | B: phase 6's review found that 3929's score never reached the AI's pick: a colony ranked the shared building templates, which no score was written to, as only the copy of a building it built was scored, and so took the first combat building it had unlocked whose upkeep fit; and the colony screen's build list wrote a hovered building's score into the shared template. A colony now scores each combat building for itself as it picks one and as it scraps one, and the saved score is gone. Jupiter's `main` has the same flaw and gets the fix later; over A, in fixes_82 now (Gilad, 2026-12-28). |
| 3943 | B: a boarded ship weighs the boarders' strength against its crew's for the Intruders view once a second, and at once when boarding starts, where it did every sim step for every boarded ship; over A, only when the view draws (Gilad, 2026-12-28). |
| 3944 | A: the Space tab's squad rows keep their text for half a second, as the Troops tab's do, and so do the strength labels of the squads on the colony screen's and the combat screen's tiles, where every frame rated every squad again; and one thread at a time rebuilds an empire's ground ratings, the others using those built before. The UI thread may still rebuild them when no other thread has, so a change of heavy teams made in the Armory while the game is paused shows at once. Over B, leaving it (Gilad, 2026-12-28). |
| 3945 | A: the AI's gathering of troop ships for an invasion (3928), an invasion fleet's count of the strength it brings and a task's call for more troops count only the squads aboard that may land on the target, where the gathering passed over a ship only when none of its squads might land and then counted all of them, the wounded too (3625); over B, after the release prep (Gilad, 2026-12-28). |
| 3946 | A: the locks and the concurrent collection phase 6 added stay, each guarding writers on the parallel ship update: the field's `RuinLock`, the `FleetHeals` lock in `UniverseObjectManager` and the ground ratings' `ConcurrentDictionary`; over B, looking for lock-free ways (Gilad, 2026-12-28). |
| 3947 | A: the comments in phase 6's code that explain rules come out, in a commit of their own; over B, keeping them (Gilad, 2026-12-28). |
| 3948 | A: every check of the AI's troops against an invasion's ask counts only the squads that may land on its target, as its gathering does since 3945: the fleet pool's troops when a new or a kept fleet takes an invasion, a kept fleet's own troop ships, the troops a fleet has when it turns to a new planet and those that send a fleet straight in to another planet in the system it took one in; and a new or a kept fleet launches the squads on its colonies the task counted on whenever the pool's squads that may land fall short. All of these counted the wounded squads too, so a pool of troop ships carrying them could send a fleet off short of its ask with no colony's squads launched. Found by the Codex review of phase 6's review fixes; over B, after the release prep (Gilad, 2026-12-28). |
| 3961 | A: squads in the staging area launch one at a time, the fight checked after each launch, so of two last foes that reach it on the same tick the one left with no foe stays and the fight ends; over B, leaving it as a rare case. Found by the Codex review of phase 6's review fixes (Gilad, 2026-12-28). |
| 4015 | Saturn's `StarDrive.exe` is not code-signed, in place of 3782: a signature no longer spares a new publisher the SmartScreen warning, and a certificate dropped after the launch would leave every patch's exe unsigned again (Gilad, 2026-12-29). |
| 4034 | B: Saturn installs into the player's Steam StarDrive folder, in place of 2991's install over Jupiter's own folder; a Steam update or file check there breaks it until its installer runs again, as one already breaks a BlackBox installed in that folder today (Gilad, 2026-12-29). |
| 4035 | A: Saturn starts only when Steam confirms that the logged-in account owns StarDrive, through Valve's `steam_api64.dll`, shipped with Saturn; a copy borrowed through Family Sharing counts (Gilad, 2026-12-29). |
| 4037 | A: Saturn's installer deletes the `steam_appid.txt` in the Steam folder, which holds 220680 rather than StarDrive's 220660, and Saturn calls `SteamAPI_RestartAppIfNecessary(220660)` at start, so a Saturn started outside Steam is started again by Steam; a developer's `game/steam_appid.txt` (220660) turns that off, and the installer leaves it out; over B, writing 220660 into the Steam folder's file (Gilad, 2026-12-29). |
| 4038 | B: the AutoPatcher's elevated copy, started with `--apply-patch`, applies the downloaded patch in `Program.Main` before any game window exists, under a small Windows progress window, and then starts the game again without admin rights, which Steam checks; whatever it finds, a missing or false marker included, it ends by starting the game again, so it never becomes a game that skipped the check; over A, the copy loading the game to its main menu, which ignored input, and applying the patch from there (Gilad, 2026-12-29). |
| 4039 | Saturn's install check (`SteamCopy.cs`, 3426, with 3429's look for Linux Steam folders under Wine) is removed, as the ownership check (4035) covers it: Saturn under plain Wine without a Windows Steam no longer starts, while Proton and the Steam Deck do (Gilad, 2026-12-29). |
| 4040 | The AutoPatcher asks for admin rights only when the game cannot write to the folder it patches, in place of whenever that folder's path holds "Program Files": Steam's game folders let every user write, so a Saturn patch in Steam's default library needs no UAC prompt (Gilad, 2026-12-29). |
| 4041 | Saturn's major installer always installs into Steam's StarDrive folder, found as its Steam check finds StarDrive (Steam's uninstall entry for 220660, then the app manifest in each Steam library), in place of the last BlackBox folder or `C:\Games\StarDrivePlus64`; its folder page shows only under Wine, where the player picks Steam's folder, and its Yes/No prompt becomes an OK/Cancel note that a Steam update or file check puts the original game back until the installer runs again; a patch installer goes where the major recorded, also without the folder page (Gilad, 2026-12-29). |
| 4042 | A: a Jupiter install in another folder is left as it is, and the installer's note says so; Jupiter has no Steam check and still runs there (Gilad, 2026-12-29). |
| 4043 | A: Saturn records its install under its own registry key, `HKLM\Software\BlackBoxSaturn`, in place of Jupiter's `Software\StarDrivePlus64` (2991), so Jupiter's installers keep finding Jupiter's copy; when Jupiter was in Steam's folder, Saturn's installer deletes Jupiter's key, so a Jupiter patch installer cannot land on Saturn (Gilad, 2026-12-29). |
| 4044 | A: Saturn's installer also deletes Mars's key, `HKLM\Software\StarDrive`, when it points at Steam's folder, as Mars's patch installer checks no version and would copy Mars files over Saturn; a Mars install in another folder is left as it is, and the note does not name it (Gilad, 2026-12-29). |
| 4045 | A: a Saturn patch installer also checks the installed `StarDrive.exe`'s file version and refuses one whose major.minor is not the patch's, as Steam's update or file check, or another line's installer, can replace the game in Steam's folder while Saturn's registry key still says 1.70 (Gilad, 2026-12-29). |
| 4046 | The major and patch installers lose their finish page's "Run BlackBox" checkbox: started from the admin installer, the game would hand itself to Steam with admin rights, and players start it from Steam (Gilad, 2026-12-29). |
| 4048 | A: a missile in the zoomed fight shows its weapon's `ModelPath` mesh, the Rocket Launcher's `LRM`, in place of a glow: the mesh is drawn once from above, as the universe's camera sees it, into a picture that `ResourceManager` keeps until the graphics unload, the zoomed view makes it from `Update` when it opens and draws it along the rocket's flight, its old glow at the tail as the engine's flame (Gilad, 2026-12-29; over B, the mesh drawn live in 3D, and C, a painted missile). [Amended by 4050: the Rocket Launcher flies as the space Rocket's `missile`, and its trail effect takes the place of the glow and the smoke.] |
| 4050 | C: the Rocket Launcher looks like the space Rocket Launcher: it flies as the space Rocket's `missile` mesh in place of `LRM`, and a rocket plays its weapon's `WeaponTrailEffect`, the Rocket Launcher's `RocketTrail` with its thrust flare, fire and smoke, from its tail through the zoomed view's particles, at about a third of its size beside a missile in space, in place of the glow and the ground smoke, which a rocket without such an effect keeps (Gilad, 2026-12-30; over A, the space proportions, whose flare and smoke grew wider than a soldier is tall, and B, half of them; from a preview of the three). |
| 4051 | Every airborne vehicle's body moves at 25, the eight races' gunships and the Ancient Assault Drone, in place of 30 and the drone's 40 (Gilad, 2026-12-30). |
| 4052 | The Skeleton Claws' fire cue, and the Skeleton's own attack sound behind it, are `stone_smallimpact11` in place of `sd_ground_skeleton_01` (Gilad, 2026-12-30, from the fire cue page). |
| 4053 | From the fire cue page: the fire cues `heavy_1` for the Antlion Mandibles and the Wyvern Talons, and for the Antlion's and the Wyvern's own attack sound behind them, `disruptor` for the Heavy Disruptor, `weak laser` for the Laser Rifle, `sd_weapon_phasor_01` for the Phasor Beam Rifle, `sd_weapon_photon_flight_01` for the Photon Rifle, `sd_weapon_pulse_alt3_01` for the Polaron Rifle, `sd_weapon_flakcannon_explode_01` for the Basic Cannon, `sd_weapon_bigcannon_01` for the Mass Driver and `sd_weapon_photonmedium_alt1_01` for the Polaron Cannon; the hit cues `autocannon` for the Basic Rifle and `energy_light_1` for the Laser and Polaron Rifles; the Basic Rifle's shots at scale 0.8 and the Heavy Disruptor's at 1; the Autocannon's projectile `projLong_02_orange` in place of its dual; and, Gilad's own edit, the Laser Rifle's shots `projPulse_01_red_1` at 0.75 in place of `projLong_02_red` at 1 (Gilad, 2026-12-30). |
| 4054 | Gilad's sheet paste of 2026-12-30 (baseline 2026-12-27a), written into the weapon XML: the Rocket Launcher's shots fly at 50, in place of 30. The sheet is rebuilt on baseline 2026-12-30a, which also holds the airborne speeds of 4051. |
| 4055 | The shuttle debug V sends down starts on a random side of the planet, 500 past its edge as before, in place of always due east of it, so one enemy volley cannot catch every shuttle sent down (Gilad, 2026-12-30). |
| 4056 | The ground beams are drawn twice as wide: the Fusion Beam Rifle's `BeamThickness` 40 and the Phasor Beam Rifle's 44, in place of 20 and 22 (Gilad, 2026-12-30). |
| 4057 | A: every premade airborne design keeps half of its body's speed, 12.5 since 4051, as the soldiers' do (3891): the Cordrazine War Orb and Pollop Sky Skrode Mk II wear Heavy Reactive Plates in place of Ceramic Hull Plates, with their Vehicle Shield Projector; their Mk III wear only Heavy Reactive Plates, in place of Crystal Hull Plates and a Repair Kit; the Draylok Crescent Skimmer, Federation Gunship, Ralyeh Jellyship and Vulfar Howler Mk III lose their Heavy Vehicle Shield; the Kulrathi Kite Gunship and Opteris Beetle Gunship Mk III wear only Ceramic Hull Plates, in place of Crystal Hull Plates and a Repair Kit or Stabilizers. Each now moves at 13 to 14, where they moved at 3 to 11; the Mk III were below half at 30 too. The test that holds the races' soldier designs to half speed checks the airborne ones too (Gilad, 2026-12-30; over B, fixing only the two Mk II that 4051 took below half). |
| 4058 | Yes: an automatic design keeps an airborne vehicle at half of its body's speed too, as a soldier's team (3886); a ground vehicle may still lose more (Gilad, 2026-12-30). |
| 4059 | The colony build list's troop designs and the Armory's load and save lists show each design's strength for the player, "Str: 12.3" as the ship panel's strength tab writes it, at the start of the row's second line, rated when the row is first drawn and kept while the list lasts (Gilad, 2026-12-30). [Amended by 4061: in orange, as a ship row's strength, the build list's loadout line gone; by 4065: a whole number.] |
| 4060 | The Troop Doctrine screen draws each body as the Armory's troop designs draw it, a still figure from its own frames, a vehicle's large frames where it has them, cropped to its solid pixels and painted in its design's color, in place of its 48-pixel icon, which the Resolve tab's 90-pixel pictures, the slot boxes and the dragged picture stretched; every picture keeps its size, and the Resolve tab's pictures are drawn without paint, as a premade design is (Gilad, 2026-12-30). |
| 4061 | A troop design overlay, as the ship overlay is for ships: hovering a troop design in the colony build list's Troops tab, a squad in the colony's build queue or a design in the Armory's load and save lists opens a panel beside the list with the design's picture as the Armory draws it, its name and body, its strength, DPS and units with icons, its armor, AP resist, shields and healing where it has them, speed, range and production cost, and the weapons and gear of each kind of team or vehicle, identical ones counted together; the build list's rows lose their loadout line, which the overlay shows, and every design row's "Str" is orange, as a ship row's strength; the Troop Doctrine screen's rows keep theirs (Gilad, 2026-12-30). [Amended by 4062: the Troop Doctrine's design list shows it too, its picture has no background and a soldier is drawn at half its box.] |
| 4062 | The troop design overlay opens beside the Troop Doctrine's design list too, to its right as the list is at the screen's left edge, drawn over the slots and hidden while a design is dragged; its picture has no background, a soldier, unlike a vehicle, is drawn in half the picture's box, about the size of the Resolve tab's pictures, and its panel is opaque, so the screen behind does not show through (Gilad, 2026-12-30). |
| 4063 | The Armory's two messages, a changed design about to be replaced (Save or Discard) and changes not executed when leaving (Execute or Discard), have medium buttons in place of small ones, the box widening to hold them; every other message keeps its small buttons (Gilad, 2026-12-30). |
| 4065 | Every troop strength the screens show is a whole number, as `Troop.StrDisplay`, `StrDisplayFor` and `StrDisplayOf` write it: the design lists' "Str", the overlay, the Armory's stats, the Troop Doctrine's strengths against soldiers and vehicles, the colony's squad rows and squad panel, the labels over squads and the ground fight's squad rows; the strengths themselves keep their fractions (Gilad, 2026-12-30). |
| 4069 | One `TroopPicture` serves every screen of a game, `UniverseScreen.TroopPictures`: the Armory, the troop design overlays and the Troop Doctrine share its crops, so a figure's pixels are read once a game rather than once each time a list or popup opens, and a vehicle's large frame names and paint folder are built once a body rather than each frame (2026-12-30). |
| 4070 | The troop design overlay rates, costs and paints a design for the empire whose list it stands beside: the colony screen's for the planet's owner, as its build list's "Str", the Armory's and the Troop Doctrine's for the player (2026-12-30). |
| 4071 | The Armory's Load list rates its designs as it first draws them, left as it is: measured, rating every listed design takes 16 ms early in a game and 29 ms with everything researched, most of it the first design's, once a game, about 0.2 ms each after (2026-12-30). |
| 4088 | B: `UseVanillaGround` in a mod's `Globals.yaml`, true by default, decides whether vanilla's ground content loads beside the mod's: its troop bodies, its premade, AI and faction troop designs, its ground weapons and its armor and gear. Set false, only the mod's own load, and a vanilla technology, building or race the mod keeps that names a missing piece gets a warning at load, while a vanilla event that spawns a missing troop spawns none. The AI designs follow it in place of `UseVanillaShips`, so Combined Arms and Star Trek, which turn vanilla ships off, get vanilla's AI designs (Gilad, 2026-12-31, over A, a flag for the AI designs alone, and C, both). |
| 4105 | Gilad: each troop body names its basic design in its XML, `BasicDesign`, in vanilla and in Combined Arms, where a body's premade design was the one in `TroopDesigns` named after it. The basic design is the premade design in every way: always buildable with its body, its weapons available to designs, carried by factions and squads with no owner, the Armory's starting design, and the body's price less its gear. Each race's `<body> Basic` design moved from `GroundUnitsDesigns` into `TroopDesigns` and the old one-weapon premade designs are gone, the four creatures' renamed `<body> Basic`; a design in `TroopDesigns` no body names is left out at load. An AI empire weighs the basic design with its designs for the AI, so it builds what it built before; a squad of the basic design still shows its body's name in the squad lists; the Remnant's faction designs take the new names. The 8 airborne vehicles' basic designs carry two Multibarrel Cannons where their premade designs carried one: each keeps its `Cost` as the basic squad's price, so the body alone costs 18 less. In Combined Arms, whose basic designs fill every weapon slot, 13 vehicle bodies cost less alone the same way, from 15 less (the Dauntless Enforcer, the Kulrathi Battle Sledge and the Ralyeh Shrine Crawler) to 36 (the Ralyeh Jellyship) (2027-01-01). |
| 4106 | A: a Keep formation box for the whole design, from the tester's ask for a "stay with unit" option and Gilad's keep formation box: its teams walk at the speed of its slowest team that can walk, and no team goes more than 10 farther toward the enemy than its rearmost one, a team already past that waiting rather than pulled back; shots at each team still roll against its own speed, and a squad falling back is no longer held together, each team falling back at its own pace. B was a box per team. The box stands in an Orders box under Squad stats, A of the preview sheet (Gilad, 2027-01-01). |
| 4107 | A: a Back away box on each team's card, checked by default, from the tester's ask for a hold ground option: unchecked, the team never backs away from a nearer enemy and holds its ground, firing standing, without the penalty for firing on the move, until its squad falls back, so a front line keeps the fight off the teams behind it. B backed away only within 30% of the range. The box stands beside Close in, A of the preview sheet, and under it on a card too narrow for both. Automatic designs keep every team backing away, so the reference squads every strength rating measures against stay as they were (Gilad, 2027-01-01). |
| 4108 | A: a design's Resolve, from the tester's ask for resolve per troop: Doctrine by default, or one share of its own, Never to 50%, used attacking and defending alike in place of the Troop Doctrine's or the AI's personality's; a squad keeps the share it was built or refitted with, and factions still never fall back. B had two shares, as the Doctrine does. A slider in the Orders box whose least step is Doctrine, A of the preview sheet; B was a list and C both controls above the cards (Gilad, 2027-01-01). |
| 4109 | Target priority for each team, automatic, buildings, vehicles or soldiers first, from the same feedback, waits until 4106-4108 have been played (Gilad, 2027-01-01). |

## How ground combat worked before Saturn

How Jupiter does it; file references are to the Jupiter code this design started from.

- **Timing.** A turn is `TurnTimer` seconds of sim time: 5 by default, 4-10 on the new-game screen
  (`GamePlayGlobals.cs:19`, `RuleOptionsScreen.cs:121`), so about 5 real seconds at 1x. Ground combat runs only on
  habitable planets (`Planet.cs:639`), only while `TroopManager.InCombatTimer > 0` (`TroopManager.cs:130`), and makes its
  decisions every 0.5 s (`TroopManager.cs:135-138`).
- **Grid.** 7 x 5 tiles (`SolarSystemBody.cs:231-232`). Troops may stand on uninhabitable tiles. A tile takes at most two
  troops, never two of one empire, and none while it holds a combat building (`PlanetGridSquare.cs:23,82-95`). Tiles
  have no owner today.
- **Movement.** A troop moves one 8-way step at a time when its move timer runs out: `max(MoveTimerBase - Level/2, 5)`,
  10 s by default (`Troop.cs:28-29,172-180`). It heads for the nearest hostile within range 10 (`TroopManager.cs:213,
  317-343`). Attacking uses up the move; a range-1 troop steps into its target's tile (`TroopManager.cs:220-241`). The
  player may order a one-step move on the combat screen (`CombatScreen.cs:699`).
- **Landing.** A landing troop takes a random free tile, or with enemies near, the best-scoring free tile around them
  (`Troop.cs:542-582`, `PlanetGridSquare.cs:251-296`). It takes `InvadeInjurePoints` damage from the planet's defenses on
  landing (`Troop.cs:518-536`). With no free tile, the rest of the troops stay aboard (`Ship_Troop.cs:205-207`).
- **Win and loss.** Defending forces are the owner's troops, its allies' troops and every building with
  `CombatStrength > 0`. Invaders win the moment defending forces reach zero (`TroopManager.cs:480`,
  `ChangeOwnerByInvasion`). Defenders win when no invaders are left; allied troops are then sent away
  (`TroopManager.cs:483-488`, `Planet_Colonize.cs:200-218`).
- **Combat buildings.** `Strength`, `CombatStrength`, `SoftAttack`, `HardAttack`, `Defense` (against bombs) and
  `InvadeInjurePoints` (`Building.cs:42-54,74`). Range 1, troops only, one attack per 10 s (`Building.cs:185-197`,
  `TroopManager.cs:195-205`). A building also has a space-defense `Weapon` (`Building.cs:47,88,175-180`).
- **Damage.** One roll per point of the attacker's `Strength`; each hits when `Random(0,100)` is below the attacker's
  `SoftAttack` or `HardAttack`, by the defender's `TargetType`; buildings always defend as hard targets (`Combat.cs:53-68`).
- **Bombing.** Shields absorb first. A hit lands on a random tile with a combat building or enemy troops, a miss on any
  random tile (`GeodeticManager.cs:112-129`). It can kill population, damage the biosphere and fertility, hit each troop on
  the tile (the bomber's own at a quarter of the chance) and damage the building (`SolarSystemBody.cs:54-139`,
  `Planet.cs:599-615`).
- **Display.** 64 px tiles; troops drawn with their idle and attack sprite frames (`CombatScreen.cs:85-140,276-354`,
  `Troop.cs:97-112,321-354`). No tile shows a fight. Shots, sounds and explosions play only while that planet's combat
  screen is open, because the sim calls into the screen (`TroopManager.cs:458-467`, `Combat.cs:70-94`).
- **AI.** Ground strength estimates (`TroopManager.cs:531-585`), troops needed (`MilitaryTask_Requistions.cs:36-39,318,
  556-561,586,646`), and fleet invasion steps (`Fleet.cs:1295-1303,2657-2665,2708,2826-2884`).

## The new rules

The rules as first designed for phase 1. Squads, weapons and starting places have changed since; see
[Current state, for mods](#current-state-for-mods). Tiles, movement and winning are as written here.

### Squads and units
- A troop is a squad. Ships carry, launch and land squads as today, and troop capacity counts squads, so shuttles,
  assault ships and the AI's troop counts stay as they are. A squad holds a tile, moves and gains levels.
- A squad has a list of units: its troop type's count, 10 when the XML leaves it out (2876 A, 3027). No technology
  changes it (3028).
- Units need not be infantry: a unit can be a tank, a mech or another large unit, with a squad of only a few of them
  (the Spider Tank already is one). The zoomed view draws a large unit bigger, so a troop type needs a draw size.
- Each unit has HP, an armor slot, an equipment slot, a weapon slot, a speed and a position on its tile (2919 A). Its
  armor is its body's plus the piece in its armor slot.
- There is no soft or hard attack; weapons work more like ship weapons and are written in the weapon XML with a ground
  tag (2873 A, 2880 A). The ground fight reads damage, fire delay, range, hit chance and critical chance; later, armor
  piercing, an explosion radius that hits several units, and bursts. A personal shield is an equipment piece that
  absorbs and recharges, like a ship's shield.
- Units move on their tile toward their target and fire only when it is within their weapon's range; speed sets how
  fast they get there (2878). Speed against range is a real trade: melee units such as Antlions must cross the tile
  under fire, while long-range units fire from where they stand. Cover can come later.
- Where units start: units of the empires that do not own the planet enter a tile from the left, and the owner's and
  its allies' units from the right. Buildings, and units already on the tile when an enemy enters, start in the middle.
- Units fight only on their own tile (2881). A weapon's range is a distance on the tile; nothing fires into another
  tile.
- Each unit fires at one enemy unit. The hit loses the target's armor from its damage; a hit no stronger than the armor
  does nothing unless it is a critical hit, and a critical hit ignores armor (2871 A, 2879 A). A unit at 0 HP dies; the
  squad dies with its last unit (2868 A).
- `Troop.Strength` becomes the total HP of the living units and `ActualStrengthMax` their total max HP, so the code that
  reads troop strength keeps working: the AI's estimates, the colony screen, ship troop strength, boarding and the
  empire's troop strength bonus (#583).
- Healing heals the wounded units first, then brings dead units back one at a time, free (2872 A).
- Level stays per squad; a unit that rejoins takes the squad's level.
- Combat buildings stay single targets with HP and fire the ground weapons in their slots at units (2903 B, 2904).
- A bomb hits each unit on its tile, and armor counts against it.
- In boarding fights aboard ships, damage kills units one at a time.
- A troop with no unit data (2873 A) gets its count of identical units, each with HP of Strength divided by the count,
  so total HP matches today's. Its units' weapons come from its premade design; a troop type with no premade design is
  left out at load (2917 A).

### Tiles change hands
- A tile is held by the empire whose troop last entered it with no enemy left there. Landing on a tile counts as entering it.
- At the start of an invasion, every tile belongs to the planet's owner.
- A held tile stays held after its troops move on, until an enemy troop enters it (2816 B). A defender walking back
  into a tile retakes it the same way.
- A tile with a combat building is taken once the building is destroyed and no defender is left (2882 A). A tile with
  any other building is taken by walking in; the building is untouched and changes hands with the planet.
- A taken tile has no other effect on the colony: its buildings keep working for the owner (2822 A).

### Movement
- Every troop moves at most one tile per turn (2816 B). This replaces the per-troop move timer, including today's faster
  veterans.
- A troop whose tile has a fight does not move.
- With no fight on its tile, a troop steps into a next tile holding an enemy troop, which starts a fight there (2881).
  With no enemy next to it, it steps toward the nearest tile its side does not hold. The same rule makes the attacker
  sweep forward and the defender retake lost tiles, with no orders from anyone. The player gives no orders on the ground (2935).

### Winning
- The planet changes hands when every one of its 35 tiles is held by the attacking side. That implies no defender troop
  or combat building is left.
- The defender wins when no attacking troop is left on the planet, and every tile the attacker took returns to the
  owner at once (2819 A).
- With two or more invading empires, the planet changes hands when every tile is held by invaders allied with each
  other, and goes to the one holding the most tiles; on a tie, to the one that landed first (2820 A).

### Pacing
Today an invasion ends when the defenders reach zero. Now the attacker must also walk every tile. One troop alone needs
34 moves, about 3 minutes at 1x with 5-second turns. Four troops splitting the grid need about 9-10 turns, under a minute,
plus the fights. Invasions get longer, and the AI must keep enough troops on the ground to finish.

### Combat buildings (2817 B)
- With no soft or hard attack (2873 A), a combat building fires ground weapons from the weapon XML at units (2880 A),
  one from each of its slots (2903 B). Its XML sets the number of slots, one when it sets none (2907 A). The empire
  picks one weapon per slot number for all its buildings, from any ground weapon it has unlocked (2904, 2905 A); a slot
  it has not picked takes its strongest unlocked ground weapon (2906 A). The building keeps its one space weapon.
- While the owner has unlocked no ground weapon, the slots fire the default weapon the building's XML names, the
  Autocannon for every vanilla building (2918 A; the Basic Cannon since 3516).
- Units fight only on their own tile (2881), so a building fights only units on its tile. An attacking squad may enter
  a combat building's tile; the building stands in the middle and fires at units within its weapon's range (2882 A).
  Today troops may not enter its tile and it fires into the tiles around it.

### Bombing
Bombs land only on tiles the bomber and its allies do not hold (2821 A). A hit still prefers tiles with enemy troops or
combat buildings, and a miss lands on any tile the bomber's side does not hold. The bomber's own troops are never hit.
A hit unit loses its share of the bomb's damage as HP, less its armor, as from a shot (2980 A).
Everything else a bomb does (population, biosphere, fertility, buildings) stays as today.
[Replaced in phase 6, step 4, by bombing on the field (3681-3696); see the current state.]

## What the player sees

- **Flashing tiles.** A tile with an active fight flashes on the combat screen.
- **Empire colors.** A tile taken by an attacker is tinted in the attacker's color.
- **The zoomed fight (2818 A, 2868 A, 2878).** Clicking a fighting tile opens a large view of it, at least half the
  screen:
  - Each unit is drawn at its real position with its troop's existing idle and attack sprite frames, large units bigger,
    moving RimWorld-like.
  - Every shot drawn is one the fight fired, at the unit it targeted, as a hit, miss or critical hit, with the weapon's
    projectile art and sound (2880 A) and the small explosions. A unit falls when the fight kills it.
  - A fight ends the same way whether anyone watches it or not, and only the tile on screen costs any drawing time.
- **The sim stops calling into the screen.** The fight reports its shots and hits as events, and the views listen
  (today `TroopManager.cs:458-467` checks whether a combat screen is open). This removes one of the old couplings in this
  code.

## What changes in the code

- **Sim:** units on `Troop` (a new saved `TroopUnit` list) and the unit-by-unit fight in place of `Combat.RollDamage`;
  `Troop.Strength` from the units; healing, bombing and boarding on units; tile owner and takeover in
  `PlanetGridSquare` and `TroopManager`; the turn-based move; the sweep-and-retake
  target rule; the new win check in place of `TroopManager.cs:480`; bombing target choice in `GeodeticManager`.
- **Saving:** a new saved tile owner on `PlanetGridSquare`, and each troop's units with their positions, so a fight
  loads exactly where it was. Saturn bumps `SaveGameVersion` from 21 to 30 (2901 B), so Saturn and
  Jupiter saves stay apart, as Jupiter's did from Mars.
- **UI:** tile flashing and tinting in `CombatScreen`; the zoomed fight view; building weapon effects; the player's
  building weapon picks (2904).
- **AI:** troops needed and ground strength must count the time to sweep 35 tiles and the troops to hold them; the AI keeps
  sending troops until every tile is held; `StillInvasionEffective` and the fleet invasion steps follow the new win rule.
  2948 A-2950 A. e019290bc, 2026-12-12.
  Defending AI needs nothing new: the retake rule moves its troops.
- **Text:** the ground combat Codex entries are rewritten: 100094-100096 (Warfare: Ground Combat), 100259-100261
  (Landing), 100262-100264 (Battle), 100265-100267 (Bombardment). Tooltips 2123, 229 and 231 to check.
- **Mods:** a troop type needs a premade design naming ground weapons, or it is left out at load (2917 A), and a combat
  building its number of ground weapon slots and its default ground weapon (2918 A). Vanilla ground weapons and designs
  load in every mod (2921 A). Combined Arms has 11 troop files and the base game
  15 (13 since 3104).

## Vanilla ground weapons

The phase 1 weapon sheet, kept as the record of how the numbers were first made. The numbers now are those of
"Rebalanced for 2970 A" under the fight sheet, in the XML files; ranges are now an effective and a max range (3101),
and the Kulrathi Grenadier and the Vulfar Alpha with their weapons were deleted (3104). Since 3372 a weapon's damage is
two numbers, soft and hard, each equal to its damage here until the balance pass (3377).

How the numbers were made:
- A troop's own weapon keeps today's expected damage per 10 s: unit damage = today's Strength / units, hit chance =
  today's `SoftAttack`. A Space Marine squad: 5 units x 2 damage x 40% = 4 per 10 s, as today (10 dice at 40%).
- Today's hard targets get armor 0.75 instead: a rifle's 2 damage does 1.25 to them, as `HardAttack` 25 against
  `SoftAttack` 40 does today.
- Two lines of weapons. Light weapons are carried by infantry. Heavy weapons do high damage slowly; they are for tanks
  and buildings. By 2910 A buildings take the heavy line, since its damage per second is higher.
- Heavy weapons waste damage on 2 HP infantry (a 10-damage hit kills one unit), so against infantry a building does
  less than its numbers say. The step 6 probe tunes this.
- Every weapon has a 5% critical chance for now. Damage per second is per unit, against armor 0.
- Projectile art and sounds are borrowed from the matching ship weapon or the troop's own attack sound; ground-scale
  art comes with phase 3.

**Light weapons**

| Weapon | Unlocked by (cost) | Damage | Hit % | Delay s | Range | Dmg/s | Projectile, sound |
|---|---|---|---|---|---|---|---|
| 8 race rifles (Terran, Draylok, Opteris, Ralyeh, Owlwok, Vulfar, Kulrathi, Pollop) [one Basic Rifle since 3190] | Colonization, own race only | 2 | 40 | 10 | 40 | 0.08 | superlong_yellow; each troop's own attack sound (sd_ground_humantrooper_01 ...) |
| Rail Rifle | Kinetic Weapons (160) [Magnetic Artillery (530) since 3356] | 2.2 | 45 | 9 | 40 | 0.11 | superlong_yellow, sd_troop_attack_01 |
| Laser Rifle | Energy Cannons (200) | 2.2 | 50 | 10 | 50 | 0.11 | projLong_02_red, sd_weapon_laser_burst_01 |
| Plasma Thrower | Plasma Throwers (350) | 4 | 45 | 10 | 20 | 0.18 | the Plasma Thrower's flame, sd_weapon_flame_start_01 |
| Magrail Rifle | Magnetic Turrets (1000) | 3 | 50 | 9 | 45 | 0.17 | projTear_03_orange, sd_troop_attack_01 |
| Photon Rifle | Photon Cannons (1200) | 3 | 55 | 10 | 55 | 0.17 | projTear_03_orange, sd_weapon_pulse_alt2_01 |
| Hypervelocity Rifle | HV Turrets (3000) | 4 | 55 | 9 | 50 | 0.24 | projTear_03_orange, sd_troop_attack_01 |
| Polaron Rifle | Polaron Cannons (3500) | 4 | 60 | 10 | 60 | 0.24 | projLong_02_blue, weak laser |

**Heavy weapons**

| Weapon | Unlocked by (cost) | Damage | Hit % | Delay s | Range | Dmg/s | Projectile, sound |
|---|---|---|---|---|---|---|---|
| Autocannon | Colonization, all races | 5 | 50 | 10 | 40 | 0.25 | projLong_02_orange_dual, sd_weapon_flakcannon_01 (the planet autocannon's) |
| Heavy Laser | Energy Cannons (200) | 5 | 60 | 9 | 60 | 0.33 | projLong_02_red, heavylaser1 |
| Plasma Cannon | Plasma Throwers (350) | 8 | 45 | 10 | 25 | 0.36 | the Plasma Thrower's flame, sd_weapon_flame_start_01 |
| Rocket Launcher | Missile Theory (380) | 9 | 40 | 12 | 60 | 0.30 | LRM_d, sd_weapon_missile_heavy_01 |
| Spider Tank Cannon | Armor (450), with the Spider Tank | 5 | 60 | 10 | 40 | 0.30 | projTear_03_orange, sd_ground_spidertank_01 |
| Mass Driver | Magnetic Artillery (530) | 8 | 55 | 10 | 60 | 0.44 | projTear_03_orange, heavy_1 |
| Photon Cannon | Photon Cannons (1200) | 7 | 60 | 9 | 60 | 0.47 | projTear_03_orange, sd_weapon_pulse_alt2_01 |
| Hypervelocity Cannon | HV Turrets (3000) | 10 | 60 | 9 | 70 | 0.67 | projTear_03_orange, sd_weapon_Turretgun_001 |
| Polaron Cannon | Polaron Cannons (3500) | 10 | 65 | 9 | 70 | 0.72 | projLong_02_blue, heavylaser1 |

**Weapons of troops no empire researches** (event troops and creatures; no tech)

| Weapon | Troop | Damage | Hit % | Delay s | Range | Dmg/s | Sound |
|---|---|---|---|---|---|---|---|
| Kulrathi Grenade Launcher | Kulrathi Grenadier | 2.4 | 40 | 10 | 80 | 0.10 | sd_ground_kulrathigunner_01 |
| Vulfar Alpha Rifle | Vulfar Alpha | 3 | 50 | 10 | 40 | 0.15 | sd_ground_wulv_01 |
| Remnant Pulse Cannon | Ancient Assault Drone (Remnant troop tech) | 6 | 40 | 10 | 40 | 0.24 | sd_ground_remenantdefender_01 |
| Antlion Mandibles | Antlion | 3.3 | 45 | 10 | 5 | 0.15 | sd_troop_kulrathi |
| Wyvern Talons | Wyvern | 5 | 50 | 10 | 5 | 0.25 | sd_troop_kulrathi |
| Skeleton Claws | Skeleton | 1.4 | 40 | 10 | 5 | 0.06 | sd_ground_skeleton_01 |

**Troop bodies**

| Troop | Units | Unit HP | Armor | Speed |
|---|---|---|---|---|
| The 8 race infantry | 5 | 2 | 0 | 10 |
| Kulrathi Grenadier | 5 | 2.4 | 0 | 10 |
| Vulfar Alpha | 5 | 3 | 0 | 12 |
| Spider Tank | 3 | 5 | 0.75 | 7 |
| Ancient Assault Drone | 3 | 6 | 0.75 | 8 |
| Antlion | 3 | 3.3 | 0 | 15 |
| Wyvern | 3 | 5 | 0 | 18 |
| Skeleton | 5 | 1.4 | 0 | 8 |

**Building slots** (damage per 10 s; today's = Strength x its best attack chance)

| Building | Today | Slots | With the Autocannon (start) | With the Polaron Cannon (late) |
|---|---|---|---|---|
| Outpost | 4 | 1 | 2.5 | 7.2 |
| Military Outpost | 7.5 | 2 | 5 | 14.4 |
| Bunker | 2 | 1 | 2.5 | 7.2 |
| Gun Emplacement | 8.8 | 2 | 5 | 14.4 |
| Heavy Autocannon | 10.2 | 3 | 7.5 | 21.6 |
| Planet Fortification | 25 | 5 | 12.5 | 36 |
| Capital City | 12.5 | 4 | 10 | 28.8 |
| MegaCity | 9 | 3 | 7.5 | 21.6 |
| Cloud Peak | 10.5 | 3 | 7.5 | 21.6 |
| System Defence Torpedo | 10.5 | 3 | 7.5 | 21.6 |
| Ion Cannon | 3 | 1 | 2.5 | 7.2 |
| Corvette Launch Pad | 0.5 | 1 | 2.5 | 7.2 |
| Frigate Launch Pad | 1.5 | 1 | 2.5 | 7.2 |
| The Underhive | 5 | 2 | 5 | 14.4 |
| The Underhive Assassins | 10.5 | 3 | 7.5 | 21.6 |
| The Underhive Smugglers | 4 | 1 | 2.5 | 7.2 |
| Colony Shield, Planetary Shield | 0 (no attack) | 0 (2913) | 0 | 0 |

Today a building's attack never grows; here it grows with weapon research, as building tiers do today and as troops
will once they carry the new weapons (phase 4).

## Fight sheet (step 6, measured 2026-12-12 on d087be1e3)

Measured on phase 1's squads of 5 and 10 units; the fireteams of phase 4 have not been measured yet.

Throwaway probes, raw output in the scratchpad `fightsheet\` folder. Draylok defender, United attacker, ground combat
traits 0, level 0, no techs unless noted. "Old" is Jupiter `main` cc328667f with the old fight code. A 200-run win
rate varies by about 7 points between runs.

**Duels against one Space Marines squad** (Marines: 5 units of 2 HP, Terran Rifle 2 damage, 40%, every 10 s, range 40)

| Attacker | Mean s (p10-p90) | Attacker wins /200 | Old mean s | Old wins |
|---|---|---|---|---|
| Space Marines | 26.4 (14-40) | 105 | 19.0 | 165 |
| Antlion | 34.9 (22-55) | 107 | 13.7 | 179 |
| Spider Tank | 28.4 (17-39) | 198 | 40.8 | 180 |
| Wyvern | 35.0 (20-52) | 183 | 2.4 | 200 |
| Kulrathi Grenadier | 30.8 (18-48) | 190 | 10.3 | 198 |
| Vulfar Alpha | 22.0 (13-33) | 200 | 2.1 | 200 |
| Ancient Assault Drone | 43.6 (25-65) | 195 | 2.4 | 200 |
| Skeleton | 28.0 (15-46) | 5 | 17.7 | 55 |

The old code mostly gave the win to the side that attacked first.

**Rifles** against Marines with the Terran Rifle, attacker wins /200: Terran 82, Laser 143, Rail 131, Magrail 148,
Hypervelocity 154, Photon 154, Polaron 158. A +30% kinetic damage bonus: 102, no effect, since a rifle's 2 damage
already kills a 2 HP unit in one hit.

**Levels**, attacker wins /200 at +1 / +2 / +3 critical chance per level (old in brackets): level 5 vs level 0
Marines 190 / 194 / 197 (200); level 10 vs level 0 Marines 193 / 193 / 190 (200); level 5 Marines vs a Spider Tank
4 / 7 / 9 (198); level 10 Marines vs a Spider Tank 20 / 22 / 25 (200). One level already turns a one-hit kill into two.

**Space Marines squads a combat building costs**, entering one after another (mean squads, mean total s). All use the
Autocannon by default and have armor 0.75. The late weapon is the Polaron Cannon.

| Building (Strength, slots) | Autocannon | Polaron Cannon | Old |
|---|---|---|---|
| Bunker (40, 1) | 3.4 (257 s) | 4.9 | 2.8 (215 s) |
| Capital City (25, 4) | 7.3 (165 s) | 10.8 | 4.5 (77 s) |
| Cloud Peak (15, 3) | 3.7 | 5.1 | 2.9 |
| CorvetteLaunchPad (5, 1) | 1.0 | 1.1 | 1.0 |
| FrigateLaunchPad (10, 1) | 1.2 | 1.7 | 1.0 |
| Gun Emplacement (16, 2) | 2.7 | 3.8 | 3.0 |
| Heavy Autocannon (17, 3) | 4.1 | 5.6 | 3.2 |
| Ion Cannon (10, 1) | 1.3 | 1.6 | 1.4 |
| MegaCity (30, 3) | 6.9 (198 s) | 10.4 | 4.8 (110 s) |
| Military Outpost (15, 2) | 2.7 | 3.7 | 2.6 |
| Outpost (10, 1) | 1.2 | 1.5 | 1.6 |
| Planet Fortification (50, 5) | 17.3 (330 s) | 26.5 | 9.5 (133 s) |
| System Defence Torpedo (15, 3) | 3.7 | 5.2 | 2.9 |
| The Underhive (25, 2) | 4.0 | 5.8 | 3.3 |
| The Underhive Assassins (35, 3) | 7.7 | 11.4 | 5.8 |
| The Underhive Smugglers (20, 1) | 1.9 | 2.7 | 2.4 |

A Bunker with armor 0.5 costs 3.0 squads.

**Invasion pace** (through the planet update, 5 s turns, 30 runs): an undefended homeworld falls to 1 squad in 198 s,
2 in 100 s, 4 in 49 s, 6 in 31 s. Against 2 Space Marines squads and a Bunker, 4 squads win 9/30 (276 s when they
win, 3.5 squads lost) and 6 squads 25/30 (286 s, 3.8 lost).

**Rebalanced for 2970 A** (2026-12-13, approved as 2972 A; soldiers 20 HP, rates after the x10 of 2967 A)

| Weapon (tech) | Role | Damage | Fire delay s | DPS before -> after |
|---|---|---|---|---|
| Race rifles, Terran (Colonization) [the Basic Rifle since 3190] | rifle, base | 2 | 1 | 0.80, same |
| Rail Rifle (Kinetic Weapons) [Magnetic Artillery since 3356] | rifle | 1.85 | 0.94 | 1.10 -> 0.89 |
| Laser Rifle (Energy Cannons) | rifle | 2.2 | 1.1 | 1.10 -> 1.00 |
| Magrail Rifle (Magnetic Turrets) | rifle | 2.6 | 1.24 | 1.67 -> 1.05 |
| Photon Rifle | rifle | 2.6 | 1.29 | 1.65 -> 1.11 |
| Hypervelocity Rifle | rifle | 3 | 1.35 | 2.44 -> 1.22 |
| Polaron Rifle | rifle | 3.4 | 1.55 | 2.40 -> 1.32 |
| Plasma Thrower | short range, units | 2.5 | 1 | 1.80 -> 1.12 |
| Autocannon (building default) | cannon | 5 | 2.6 | 2.50 -> 0.96 |
| Heavy Laser | cannon | 10 | 6 | 3.33 -> 1.00 |
| Plasma Cannon | cannon | 14 | 4.3 | 3.60 -> 1.47 |
| Rocket Launcher | rocket | 15 | 3.8 | 3.00 -> 1.58 |
| Spider Tank Cannon | cannon | 12 | 5.5 | 3.00 -> 1.31 |
| Mass Driver | cannon | 12 | 4.9 | 4.40 -> 1.35 |
| Photon Cannon | cannon | 14 | 5 | 4.67 -> 1.68 |
| Hypervelocity Cannon | cannon | 16 | 4.8 | 6.67 -> 2.00 |
| Polaron Cannon | cannon | 19 | 4.9 | 7.22 -> 2.52 |
| Kulrathi Grenade Launcher | heavy | 8 | 3 | 0.96 -> 1.07 |
| Remnant Pulse Cannon (drones) | heavy | 10 | 2.5 | 2.40 -> 1.60 |

Vulfar Alpha Rifle and the melee weapons are unchanged. Buildings: slots Capital City 4 -> 3, Planet Fortification
5 -> 3, MegaCity 3 -> 2, Gun Emplacement 2 -> 3; ground armor Underhive Smugglers 1.0, Ion Cannon 1.1, Outpost 1.25.

Measured (raw output in the scratchpad `fightsheet\v3\`): Marines vs Marines 32 s, even (94/200). Each rifle tier
against the one before: 71, 78 (69-73 in other runs), 68, 69, 70, 72%. Duel order kept. Marines squads per building
with the Autocannon (today): Bunker 3.1 (2.8), Capital City 5.0 (4.5), MegaCity 4.1 (4.8), Planet Fortification 9.1
(9.5), Underhive Assassins 6.7 (5.8), Heavy Autocannon 3.5 (3.2), Cloud Peak 3.2 (2.9), System Defence Torpedo 3.1
(2.9), Gun Emplacement 3.3 (3.0), Military Outpost 2.2 (2.6), The Underhive 3.7 (3.3), Smugglers 2.1 (2.4), Ion Cannon
1.3 (1.4), Outpost 1.6 (1.6), launch pads 1.0 (1.0). With the Polaron Cannon 1.25-1.5 times that. A Bunker costs 1.2
Spider Tank squads, 1.0 of Grenadiers, Drones or Marines with rockets, a Mass Driver or a Polaron Cannon. Against a
Spider Tank, rifles win 0-8 of 60, rockets 41, Plasma Cannon 40, Mass Driver 29. Undefended planet, 4 squads: 49.5 s;
against 2 Marines squads and a Bunker, 4 squads win 8/30 and 6 squads 30/30.

## Release plan

- [x] Branches (Gilad, 2026-12-12): each phase is built on its own branch, `features/saturn-1.70-groundcombat/phaseN`,
  and merges into the release branch `saturn-1.70` when the phase is done. The first `saturn-1.70` (cut from `main`
  cc328667f) was renamed to `features/saturn-1.70-groundcombat/phase1`, and `saturn-1.70` was cut again from `main`
  cc328667f. `main` is merged into `saturn-1.70` after every Jupiter patch. No branch may be named
  `features/saturn-1.70-groundcombat` itself: git cannot hold it beside the phase branches.
- Phases 1 to 3 ended with the Codex and tooltips rewritten for what they changed; those of phases 4, 5 and 6 are
  written as phase 6's last step (3292, 3339).
- Combined Arms and Star Trek get Saturn branches when they are ready to add their data; what they need is listed
  under [Current state, for mods](#current-state-for-mods). Combined Arms' own `Spider Tank.xml` needs `UnitArmor`
  0.75 (its soldier counts now come from the vehicle defaults) and no longer needs `MoveTimerBase`. Without designs,
  Combined Arms' Chukk and Dauntless and every Star Trek race have no troops at all.
- The old SunBurn code is gone from Saturn (3778): the decompiled `SynapseGaming-SunBurn-Pro/` folder, which the
  solution no longer built; the SunBurn parts nothing used, such as the empty light system manager and preferences,
  the lights' shadow and fill settings and the materials' Fresnel, parallax and address mode values; and the reader of
  SunBurn's materials in XNB models, as an XNB model no longer loads and none the game loads is one (3989). The
  renderer that carried SunBurn's names, `SunBurnStubs.cs`, is the game's own in `Ship_Game/Graphics/Scene/`, under
  `Ship_Game.Graphics.Scene` (3988), and the graphics settings are still logged when they change (3990). The Options
  screen's Texture Quality, Texture Filtering, Shadow Quality and Effects Quality, which changed nothing (3991), are
  gone on Saturn with their saved settings and texts (4028, 4029). Enable Asteroids, checked by default in place of
  Disable Asteroids, and Enable engine trails sit under Bloom in their place (4030), with Sound Device under them and
  Language at the top of the right column, so the two columns' sliders line up (4031).
- Saturn's `StarDrive.exe` is not code-signed (4015, in place of 3782), as Jupiter's is not: signing would not end the
  SmartScreen warning for a new publisher, and it would have to go on for every patch.
- Saturn installs into the player's Steam StarDrive folder (4034) and starts only when Steam confirms that the
  logged-in account owns StarDrive, through Valve's `steam_api64.dll` (4035). The installer deletes that folder's
  `steam_appid.txt`, so a Saturn started outside Steam is started again by Steam (4037); `game/steam_appid.txt` keeps
  developer runs from it and is left out of the installer. The AutoPatcher's admin copy applies a patch before any
  game starts and then starts the game again, which Steam checks (4038), and admin rights are asked for only where
  the game cannot write, so a patch in Steam's folder asks for none (4040). The install check is gone (4039). The
  installer always installs into Steam's folder, which it finds as its Steam check does, and shows its folder page
  only under Wine (4041); a Jupiter copy in another folder is left as it is (4042), and Saturn records its install
  under its own registry key, `HKLM\Software\BlackBoxSaturn`, deleting Jupiter's or Mars's key when it points at
  Steam's folder (4043, 4044).
- Saturn's delete list: the full installer empties `Content` before it installs, as Jupiter's did, so a Saturn install
  over Jupiter leaves none of the Content files Saturn deleted, such as the troop attack frames (194 pictures; 3330),
  the Kulrathi Grenadier's and Vulfar Alpha's troop files (phase 4) and the gunboat and destroyer role files (3975).
  Outside Content it deletes the files Jupiter's major shipped that Saturn's no longer does, from the last major's
  `Deploy/Release/Release.txt`, which the major build reads before it writes Saturn's (3983); Jupiter's lists 19 such
  files, old .NET Framework DLLs, `SDSunBurn.dll` and `StarDrive.exe.config` among them. A Saturn patch installer
  reads Saturn's own registry key (4043) and refuses an install whose recorded version is of another line (3982), or
  whose `StarDrive.exe` is, as after Steam's file check (4045); it has no folder page, and neither installer offers to
  run the game, which players start from Steam (4046). The major is built from a clean `game` folder, since one with
  leftover files ships them, as Jupiter's did.

### Phase 1, the rules

Tested with the AI-only probe for invasion pace and AI success rates before any visuals are built.

- [x] **1. Units.** A troop is a squad of units, each with its own saved HP; damage goes to the weakest unit first,
  healing tops up the wounded and then brings the dead back, and each level adds 5% (2868 A, 2872 A, 2876 A, 2894 A,
  2899-2901). The old fight still runs, and its damage lands on units. d47c654d1, 2026-12-12.
- [x] **2. Ground weapons and troop designs.** The `GroundWeapons` folder (2880 A, 2896 B), troop design files
  (2895, 2897 A), premade designs for the vanilla troops (2874 A), unit armor and speed in the troop XML, each ground
  weapon's tech link (2902, 2906 A), combat buildings' ground weapon slots filled with the empire's strongest unlocked
  weapons (2903 B, 2906 A, 2907 A), each building's default weapon and each unit's armor, equipment and weapon slots
  (2917 A-2919 A, 2921 A), and the vanilla ground weapons from the sheet (2912). 69842647f and 139144da2, 2026-12-12.
- [x] **3. The tile fight.** Units placed on the tile's 100 x 60 field (2898 A; 200 x 120 since 3031 B), moving into range and firing at one
  enemy unit each, with armor and critical hits (2871 A, 2878, 2879 A), in place of `Combat.RollDamage`. Buildings
  fight the units on their tile (2882 A). Bombs and boarding hit units. The fight reports shots and hits as events
  instead of calling into the combat screen. Ground combat is automatic (2935); a squad in a fight neither moves nor
  launches (2933 A), and a planet with one cannot be given away except in a peace deal (2938 B, 2939 A).
  a82e122b1, 2026-12-12.
- [x] **4. Tiles change hands.** The saved tile owner, one move per turn in place of the move timer (2940 A, 2945 A), sweep and
  retake (2816 B, 2881, 2941 A), taking a combat building's tile (2882 A), the new win rule (2819 A, 2820 A, 2942 A,
  2943 A), and bombs only on tiles the bomber's side does not hold, sparing its side's troops (2821 A, 2944 A).
  9a1308f8f, 2026-12-12.
- [x] **5. AI.** Troops needed and ground strength count the time and troops to sweep 35 tiles (2946 A), landing
  takes ground (2947 A); the AI keeps sending
  troops until every tile is held; `StillInvasionEffective` and the fleet invasion steps follow the new win rule.
  2948 A-2950 A. e019290bc, 2026-12-12.
- [x] **6. Tuning and Codex.** The fight sheet and the tuning from it (2963-2968), then the ground combat Codex
  entries and tooltips. The AI-only galaxy probe moved to after phase 4 (2969 A).
  Done so far: 6.1, the leftover fixes (2952 A-2954 A, 2956-2962 A): shots fly, ground weapon names, squads take
  turns acting first, unused texts deleted. d087be1e3, 2026-12-12. The fight sheet was measured (see Fight
  sheet). 6.2, the rescale (2963-2977): 20 HP soldiers, 10x fire rates, strength as a rating, weapon target
  priority, whole-tile building reach, accuracy falling with range, closing in, the rebalanced weapons, a4000f7a8,
  2026-12-13. 6.3, the Codex and tooltips: new topics Squads and Weapons and Taking a Planet, d97a5e254, 2026-12-13.
  Phase 1 done; main merged in (232757654); the PR into `saturn-1.70` is for Gilad to read the diff.
  Step 3 left for here:
  - Fight times measured at step 3 (200 runs each, a Draylok defender whose buildings fire the Autocannon): Space
    Marines against Space Marines take 27 s on average, as today; Space Marines against a Bunker take 92 s against
    today's 53 s, and the Bunker wins every time, as today. Tune with the probe.
  - Codex 100264 (its "Strength and attacks", "Moving and fighting" and "Experience" paragraphs) and 100267 (bombs
    now roll per unit, and armor counts).
  - Texts that call troops hard targets: 584, 2141, and the Kulrathi Grenadier's and Spider Tank's XML descriptions.
    The colony screen's troop class line (Soft or Hard) no longer affects combat.
  - Texts no code uses any more: 231, 232, 233, 1965, 2218, 2219.
  - Ground weapons have no display names: the panels show their ids, which cannot be translated.
  - On a combat building's tile with troops, the troop panel shows only the troop, never the building.
  - Within a tick, the first squad on a tile acts before the second, so it wins exact ties.
  - For step 5: the landing score's -1 for tiles next to armed buildings is stale, since buildings fire only on their
    own tile now.
  Step 4 left for here:
  - Taking an undefended enemy homeworld with 5-second turns: one Space Marines squad about 200 s (40 turns), four
    squads about 47 s.
  - Codex 100264: its "Winning" paragraph, "Every second level it acts quicker" and "spot enemies up to ten tiles
    away". Codex 100267: "your own troops far less often" (2944 A spares them).
  - Codex 100261 could say where Land All puts troops: tiles it takes at once first, beside your own troops.
  - A stalemate nothing clears: two troops of the owner's allies that are at peace with the invaders, sharing an
    owner-held tile, never move and fill it, so the invaders can never take it. Rare.
  - Combined Arms' own `Spider Tank.xml` still sets `MoveTimerBase`, which is now ignored; remove it on its Saturn
    branch.
  - For step 5: the AI's `ClearEmptyPlanetsOfTroops` force-launches troops from planets with no recent combat.
  - Tooltip 1952's RUS, UKR and PTB lines still describe the old launch rule (troops that can move).
  - A troop launched and put back on a planet in the same turn by `PlaceNewTroop` (refits) can move twice that turn.
    Very rare.
  - Found in 6.1's review, older than Saturn: when the last invader is removed by a bomb or a launch rather than in a
    tile fight, the defenders' win (allied troops launched, landing fleets turned back, ally trust) never runs.
  The PR review's leftovers (2982 A, 2026-12-13), for phase 2 or later:
  - Troop choices for ships still use the old Soft and Hard attack stats: a new ship picks infantry or tanks by them
    (`Ship_Troop.cs`), and a troop ship's cost reads them (`SBProduction.cs`).
  - Per-frame waste on the combat screen: `HasFight` is looked up per tile every frame, and the weapon names are
    built every frame.
  - `Empire.StrongestGroundWeapon` is rescanned for every building slot every tick; cache it per empire when its
    ground weapons change.
  - The Send Troops buttons do not refresh straight after the last free troop ship is sent.
  - Ground weapons from mods are barely checked on load: a NaN hit chance or fire delay, or a negative range, gets
    through, and two weaponless squads sharing a tile hold it forever.
  - The Bunker's XML has a CombatStrength of 50 but a Strength of 40.
  - The RUS, UKR and PTB lines of the texts reworded in phase 1 still have the old wording.
  - 2980 and 2981: the whole bombing process, and boarding, are reviewed once the feature is complete (boarding in
    phase 6, 3186, 3271).

### Phase 2, the display

- [x] **0. Leftovers.** Phase 1's leftovers (2990 A). Commit 2f9f2fe6a.
- [x] **1. Empire colors.** Commit 410e621b7. Once a ground battle starts, every tile on the combat screen is tinted in its holder's color
  (2985 A, 2986 B).
- [x] **2. Flashing tiles.** Commit fa72019df. A tile with an active fight keeps an owner-colored frame and pulses the invader's color inside it (2998, 2997 A).
- [x] **3. Research screen.** Commit b9cacdbf5. A tech shows the ground weapons it unlocks beside its other unlocks, with its race's
  soldier icon (2988), and the popup gives its numbers (2989 A).
- [x] **4. Codex and tooltips.** Commit 525f4fc61. Review fixes fa9acd62c; PR #590 into saturn-1.70 (2026-12-13).

Combat buildings' shots, effects and sounds (2817 B) moved to phase 3's tile view (2987).

Step 1 notes: there is no tint on a planet with no owner, where no one holds tiles, nor when the only fight is between
the owner's ally and an empire at peace with the owner (every tile stays the owner's, so step 2's pulse will not show
there either). Step 2 reads the cells from the grid picture itself (pixels under alpha 64 between its lines), so the
tint never covers a line; the troop and building icons still sit by the old row arrays, up to 5 px off the lines.

Left for later from step 0's review: a combat building's `DefaultGroundWeapon` that does no damage gets only the
generic load warning and the building never hurts anyone (mods only; every vanilla default deals damage).

### Phase 3, the zoomed fight

- [x] **1. The view.** (3001 A, 3002 B, 3003 B, 3004 A, 3005, 3006 B; done, 4ea0d5b14.) Clicking a fighting tile opens it, at least half the screen, on the tile's piece of the planet
  picture blown up, with a small grid showing which tile is open (2884 B). A combat building is drawn from its larger
  picture, or its icon on a dark pad (2885 C).
  The field is drawn at the view's size (2898 A): half of a 1680 x 1050 screen is about 8.4 px per field unit, half
  of 1920 x 1080 9.6 px (half that since the field doubled to 200 x 120, 3031 B). The field is 5:3, but a tile's piece of the planet picture is about 137 x 108 px, near 5:4: blown
  up to the view's width it is taller than the field, so the background is cropped or squashed (the 2.5D squash of
  depth helps).
  Step 1 notes: the ground is the planet's flat picture (PlanetTiles), so past the planet's edge the view is dark.
  A building's XML names its larger picture in `ZoomedPicture`, a path under Textures; no vanilla building has one.
  The small grid (168 x 95 px) reaches about 16 px below the head room at 1680 x 1050, over the field's back-left
  corner where invaders enter; to be looked at in step 2, with units drawn.
- [x] **2. Units.** Each unit at its real position, 2.5D side-on and back to front, large units bigger, with its
  troop's idle and attack frames (2883 A). (3007 B, 3008 A, 3009 B, 3010 B, 3011 A, 3012 B, 3013 B, 3014 A, 3015; done, 45b374c52.)
  Step 2 notes: each unit plays its attack frames for 0.75 s each time it fires; the fight counts each unit's shots
  (`TroopUnit.ShotsFired`, not saved). Idle frames run out of step between units. A unit faces its target, or the
  enemy's side without one. On a tile without a fight a squad stands in a column in the middle, where a fight would
  place it (column until 3015, now a scatter near the middle). A dead unit is not drawn; falling comes with step 3. Gilad's rule: a tile holds one defender and one
  attacker, never two allied squads, but `PlanetGridSquare.CanEnter` only refuses a squad of the same empire (asked as 3012).
  Melee units (range 5) attacking a combat building close to 2.5 units of the field's middle and stand on its
  pad, about 16 units across, as the fight measures to the building's center (asked as 3013).
  After 3012 B a squad on the owner's side at peace with an invader blocks that invader from its tile for good, so
  the invasion cannot end; no normal path leads there (landing on a planet of an empire you are not at war with is
  refused, and peace launches such squads), only a federation or an old save. A building's ZoomedPicture is drawn at
  the pad's size, 16 units, so units stop at its edge.
- [x] **3. Shots.** Every shot the fight reports, combat buildings' included (2817 B, 2987), with the weapon's projectile art and sound, hits, misses, critical
  hits, small explosions and falling units (2880 A). It also carries 3021-3025 and 3027-3030: smaller units drawn,
  half speed, impact sounds, 10-unit infantry squads, an open tile that plays only its own fight, and the 200 x 120
  field (3031-3033). (3016 B-3033; done, 07802626a, 2026-12-14.)
  Step 3 notes: the shots in flight are saved with the unit that fired them, where they left and how long they fly, so
  a fight loaded mid-way draws them (from the last review; before, a loaded shot drew from the field's corner). A
  squad that joins a fight enters at the field's edge, 100 from the middle since 3031 B (was 50): Space Marines
  arriving beside a combat building walk about 10 s under its fire before they can shoot back; left as it is for now.
  A bomb on the open tile is heard but not drawn in the view. Particle effects draw at half their old size with the
  field (`WorldPerUnit` 4 would bring them back). Bomb effects on the combat screen still run on the sim thread, as
  they did before phase 3. Combined Arms' `Spider Tank.xml` still lacks `UnitCount` 3 and `UnitArmor` 0.75, so it
  fields 10 unarmored tanks there.
- [x] **3b. Salvos.** (3026 B, 3035; done, a887faf15, 2026-12-14.) The ground fight fires `SalvoCount` shots over `SalvoDuration` and `ProjectileCount` projectiles a
  shot, and the damage ratings count them (3026 B). Built as ship weapons fire: the first shot when the weapon is
  ready, the rest evenly over the salvo's time, and ready again its fire delay plus the salvo's time after the salvo
  began. Each projectile is a shot of its own at the same target with its own hit roll. The rest of a salvo goes at
  whatever the unit fights by then and waits while nothing is in range, without firing what it missed in one go; a
  salvo cut short by a new weapon does not go on with it. Buildings fire salvos the same way. Left as they are: no cap
  on `SalvoCount` or `ProjectileCount` (ship weapons have none either), and the projectiles of a shot fired after an
  instant shot killed the target are wasted, as on ships (the view draws no wasted shot without a flight). The research popup gives a salvo weapon's shots, for example "3 shots every
  1.5 s". The salvo's progress is saved. Load checks: `SalvoCount` and `ProjectileCount` of at least 1, `SalvoTimer`
  0 or more.
- [x] **4. Codex and tooltips.** (Aimed weapons moved to phase 4, step 3b, by 3034.) (3036 A; done, a3be2634a; review fixes 31709ee45.) The
  Ground Battle entry gains "Watching a fight" (what the view shows, only the open tile heard, watching changes
  nothing) and "Moving the view" (the small grid, W, A, S, D and the arrow keys, closing); the small grid's tooltip
  (3036 A). The review found nothing else stale in the Codex or the troop tooltips after phase 3.

### Phase 4, troop design

Ships in Saturn (2892). On `features/saturn-1.70-groundcombat/phase4`, cut from `saturn-1.70` after PR #591. Order by
3053; the old steps 1 (equipment), 2 (troop techs), 3 (designer), 3b (aimed weapons) and 4 (building weapons) are
folded in below.

- [x] **1. The designer.** One screen for every buildable body (3038 A), the Armory (3067), opened from its own top
  bar button and from the ship designer (3037 C). Each fireteam's weapon, armor, gear and Close in box are set on
  their own card, with Copy to all and Clear (3089-3092, 3099); the armor and gear slots stay empty until step 5
  (3043 A). Gear adds production cost per soldier carrying it (3042 A). Designs save as troop design files in a Saved Troop Designs folder shared by every game
  (2897 A, 3041 A), load from a Load screen with delete (3048 A), and can be marked obsolete (3052 A). The colony build
  lists offer designs; the player marks one design per body as the default for automatic builds, and bodies without
  one and every AI empire build an automatic design from the best unlocked gear (3044 B). In parts:
  - [x] 1a. Design data and file format (db60e1fa0): version 2 files, gear costs (3054 A, 3057 A, 3059 A), the Saved
    Troop Designs folder.
  - [x] 1a2. Multi-mount fighting (0c593709c, 3056 A); review fixes cfa40893a (free file names, read-back check, an
    extra mount picking again within its range, 3063 A).
  - [x] 1b. The screen (c4dc1d4d5, named the Armory by 3067): the top bar button (3060 A) and the ship designer's, the
    body list, the gear list with weapon classes (3061, 3062 A), the squad with its slots, stats, color swatches and
    Default box, Save and Load. A weapon a body comes with is available for designs once the empire has the body. The
    building weapons panel comes with step 3, the Obsolete box with 1c.
  - [x] 1d. Loadouts by share (dd6366c53) and the zoomed view in perspective (09825d932, 3084 C). The shares and the
    averaged squad fight tried after them (1e-1) were dropped by 3088.
  - [x] 1e. Fireteams (f53a91f2a, 3089 B-3092 B): the per-soldier fight with 20 / 4 / 6 soldiers keeping the squad totals, the
    building on the owner's side, design files version 4 with a weapon, armor and gear per fireteam, and the Armory
    cards. Gilad looked in game on 2026-12-14: fine for now, the Armory UI gets improved later. After the review:
    overkill stays lost (3097 B), soldiers keep their old unit's HP (3098), a Close in box per team (3099).
  - [x] 1c. Building troops from designs, in parts:
    - [x] 1c-0. Effective and max ranges for ground weapons (8b3e76979, 3101).
    - [x] 1c-1. Every squad from its empire's design: the player's default or the automatic design, heavy teams by
      the enemies, the queue by design (156bc85cd; 3044 B, 3093, 3100 A, 3102 A).
    - [x] 1c-2. The colony build list grouped under each body, with a "best loadout" entry and obsolete marks
      (6f3a97da9; 3058, 3095, 3096, 3103 B); the Kulrathi Grenadier and the Vulfar Alpha deleted (3104).
    - [x] 1c-3. Ship troop modules dynamic, a body's current design or a design by name; vehicles up to the troop
      bays; refits keep levels with new loadouts (24cbc4701; 3094, 3106-3109).
- [x] **2. Squad colors.** A design's color (3040 A), picked from the empire's color and about 11 swatches (3049 C),
  recolors each troop type's paint, named by a hue or a mask in its XML (3045 A), in the zoomed fight, on the combat
  screen's grid and in the troop panels (3046); each body's paint (3110), squads following their design's color
  (3111), Original as the first swatch and the default (3112) (69e79c08b).
  - [x] 2b. Colors per fireteam, a swatch dragged onto a team's card, team 1's color for squad pictures, Copy to all
    and Clear carrying the color (3119-3122) (037cf187e). [One color per squad again with phase 5's 3347.]
- [x] **3. Building weapons.** The panel on the design screen where the player picks a ground weapon for each slot
  number (2904), vehicle weapons only, dragged from a Buildings tab onto a slot list and applied by Execute (3113,
  3116, 3117); Automatic takes the AI's pick (3115). The picks are an array saved per empire, and the AI fills its own
  with a mix weighted by its enemies (3051 C, 3114). A fighting building keeps its weapons until its fight is over
  (3118) (02f4978a2).
- [x] **4. Refit.** A squad on its empire's colony refits to another design of its body for the cost difference
  (3050 B), in three parts (3143):
  - [x] 4a. Squads on colonies: the Armory's Refit button and popup, the mark, the refit in the colony's queue
    (3126-3128, 3131, 3134, 3136-3142, 3144) (9ec8a017b).
  - [x] 4b. Ships taking their marked squads to a colony that trains squads and waiting for them, stations refitting
    them at their colony or sending them in shuttles (3130, 3132 A, 3133 C, 3145 A-3147 A, 3153-3156) (3be59fa35).
  - [x] 4p. Gear pictures at ship module scale on the team cards and shrunk in the gear list, picked as the
    shipyard picks modules, each named by an XML field; every ground weapon with a class (3148-3152) (6bf5c12c2).
  - [x] 4c. The AI refitting its squads on colonies and aboard idle ships (3129 A, 3135 B, 3157-3162) (9f0c73228).
- [x] **5. Armor and equipment.** The armor and equipment lists, personal shields included, each piece its own XML file
  unlocked by techs as the ground weapons are, with vehicle-only pieces (2919 A, 3039); the rest of the troop gear in
  the current tech tree (2902); no squad-size techs (3028). In parts (3166):
  - [x] 5a. The GroundGear data, eleven armor pieces (ten since 3207) on the armor techs, the Armory's Armor tab,
    costs, the research screen's unlocks and the AI wearing armor (3163, 3165, 3167, 3168); armor piercing on ground
    weapons and the Armory's effective and max range rows (3170-3172) (2ac781b23); the armor piercing technologies on
    kinetic ground weapons (3174); the armor pieces' pictures, Powered Armor removed, the heavy pieces moved to
    Advanced Materials and Vehicle Plating to Armor Theory, and (Infantry) or (Vehicles) in the research popup
    (3205-3210).
  - [x] 5b. Equipment, one kind at a time (3164): personal shields built, any stat on any piece, with their look in
    the zoomed fight and the troop panel (3175-3181) (8c727fa15), then cut to four with a steady bubble and
    pictures (3212-3214); medkits and repair kits built, with plus signs on a healed unit (3182-3185)
    (23766d05d), then cut to three (3215); then in three parts (3247): speed in points, every weapon and piece with a
    `GroundSpeed` (3231, 3237, 3243, 3244) (347363b30); firing on the move (3230) (75cee95bc); the Scope, Jump Jets
    and Stabilizers, with every squad's strength counting the damage that lands in a reference fight and teams walking
    at full speed (3245, 3246, 3251-3258) (3115b519f); the AI wearing and arming only what adds strength (3259).
  - [x] 5c. Pictures for the Scope, Jump Jets, Stabilizers and the three kits, designed in ComfyUI and repainted by
    ChatGPT (3260, 3266).
- [ ] **6. Aimed weapons, parked (3270).** For troops with the new art, the weapon drawn at the hand and aimed, with a
  muzzle flash and a kick; its idle frames otherwise (2887 A, 3034, 3326).
- [x] **AI.** The AI picks troop designs and its building weapons from the gear its research has unlocked, and values
  the troop-only techs in its research (2902, 2904). (Done in phase 1; step 1's automatic designs and step 3's AI slot
  picks build on it.)
- [ ] **7. Codex and tooltips: moved to phase 5, step 3 (3292), then to phase 6, step 5 (3339).**
- [x] **8. Designs and mods.** Saved troop designs record the mod they were saved in and load only where they fit
  (3187); a `GroundUnitsDesigns` folder of premade designs the AI builds while they are not outdated, and the player
  can build too (3188, 3189) (8ae4408dd).
- [x] **9. Beams.** Ground weapons that are beams (3197-3201):
  - [x] 9a. The rules, the fight, saves, the zoomed fight's beam, the Armory, the research popup and the Codex
    (7bb18da28).
  - [x] 9b. Two vanilla beam weapons with their pictures (3200): the Fusion Beam Rifle and the Phasor Beam Rifle
    (3203, 3204).
- [x] **10. Airborne vehicles.** A vehicle body marked airborne, with at most 3 weapons and 2 gear pieces, unguided
  weapons hitting it at 25% less of their chance, taking tiles as any squad does, and a vanilla airborne vehicle with
  its own frames (3233-3236), drawn raised over a shadow with two jets and its bars above it (3238-3241). When it
  dies it crashes (3279).
  - [x] 10a. The rules: the `Airborne` field, the slot limits, the 25% miss for unguided weapons, the Armory's
    list, header and tooltip (3233-3235). [The header went in phase 5, 3358.]
  - [x] 10b. The look in the zoomed fight: raised over its shadow, bobbing, its jets and its bars (3238-3241).
  - [x] 10c. The crash: nose-down, trailing smoke, keeping its speed, bursting into its wreck (3279, 3291).
  - [x] 10d. The Ancient Assault Drone becomes airborne (3286); the races' own vehicles come in phase 5 (3290).
- [x] **11. Fallen units' pictures.** Bodies for infantry and wreckage for vehicles, painted by ChatGPT from each
  unit's frames (3242, 3281), one or more a body, one picked at random for each unit that falls (3280); a vehicle
  shows its wreck the moment it dies (3279). Done: two for every vanilla body, three for the Spider Tank and the
  Ancient Assault Drone (6658444f7). A vehicle's wreck burns, then smokes, from the particle system (3282, 3283).
- [x] **12. Stats per team in the Armory.** Each team's speed and the other stats its loadout gives it, beside the
  squad's (3250), in a table under the cards that shows five rows and scrolls the rest (3277). [In phase 5 the
  stats moved onto each card and the table went, 3345.]

### Phase 5, the whole planet's field

The tiles go for troops: every squad on a planet fights on one field, the whole planet's (3271). Built on
`features/saturn-1.70-groundcombat/phase5`, cut from `saturn-1.70` once phase 4 is merged. Merged into `saturn-1.70`
by PR #603 (2026-12-23).

- [x] **1. The field.** One field per planet, in the zoomed fight's perspective, with the whole planet picture as
  its ground; no tile view, and no tiles for troops (3271). A 200 x 120 battlefield with a 50-wide staging area on
  its left: the attackers enter through it, and nobody stops in it, fires from it or fires into it; the defenders
  never go into it (3296). The owner's and its allies' squads enter from the right, and the garrison starts in the
  right half near the buildings (3272). At most 35 squads a side, the owner's side 35 less its combat buildings,
  allies counting in their side's (3301). The planet falls when no defending squad or combat building is left and
  holds when no attacker is left; invaders hostile to each other fight on until one side is left (3274), and
  allied invaders left alone give it to the one with the most squads (3305). The combat buildings stand in a block
  at the battlefield's right end, 12 across, the shields at the back; the other buildings are not drawn, but an
  event's building stays at its tile's spot (3300, 3303). A crash on a combat building leaves its wreck in that
  building's place (3302). Events and crash sites wait until the fight is over (3304). In three parts:
  - [x] 1a. The rules: the troops leave the tiles for the planet's field, one fight per planet in place of one a
    tile, the room of 3301, the win rules, the buildings' block, events and crash sites. Held tiles, the sweep and
    the fight a tile go.
  - [x] 1b. The view: the combat screen switching to the field over the whole screen when a fight starts, with the
    panels folded into a bar (3299, 3310), opening only by itself (3314), the field fitted to the screen (3311),
    squads landing by a double click on the In Orbit list (3315), the units' black outline (3306), and events' buildings and wrecks on the field (3302,
    3312).
  - [x] 1c. The squads drawn on the colony and combat screens' tiles while the planet has no fight, a click
    selecting one and a right click launching it (3313), none on a combat building's tile (3316), and the owner's
    squads over its room launching when a combat building is finished (3317). The troops tab and bombing on the
    field move to phase 6 (3318).
  - [x] 1d. Zooming the field: the mouse wheel zooms it toward the pointer, up to twice, and a zoomed field moves by
    dragging or with WASD or the arrow keys (3334).
- [x] **2. Squad size.** Infantry squads of 12 soldiers in 3 teams of 4, vehicle squads of 3 vehicles (3276), the
  Spider Tank and the Ancient Assault Drone 3 in their XML, the larger creatures staying 8; at most one heavy team
  (3320); a design with more teams than its body left out (3321). The squads' total firepower stays, each soldier
  firing as often as his share of the 10 units allows; their HP falls to 60% for infantry and 75% for vehicles until
  the balance pass (3276).
- [x] **2b. Race vehicles.** An airborne vehicle and a ground vehicle of its own for each race, the Spider Tank becoming
  the Opteris one (3286, 3289, 3322); ground vehicles unlocked by Armor and airborne ones by Fighter Theory, each for
  its own race (3323); each new vehicle with its idle frames and a picture, attack frames to be removed from the
  combat (3324, 3326), and 2 wreck pictures (3327); their numbers copied from the Spider Tank, with 2 gear slots, and
  the Ancient Assault Drone, with 2 weapon slots, until the balance pass (3325, 3328). 15 new bodies: 8 airborne, 7
  ground. In parts:
  - [x] 2b-1. No art: attack frames out of the combat (3326), the Spider Tank the Opteris' with 2 gear slots, unlocked
    by Armor for them only (3322, 3325), the Ancient Assault Drone with 2 weapon slots (3328). Units show their idle
    frames while they fire, in the zoomed fight, on the grid and in the panels; the fight no longer counts each
    unit's shots, which only the attack frames read; vanilla's troop XML loses `num_attack_frames`, `attack_path`
    and `attack_width`, and a mod's that keeps them loads as before. The Spider Tank Cannon stays unlocked by Armor
    for every race, for the races' ground vehicles of 2b-3. Until then a race other than the Opteris has no ground
    vehicle, and the research screen shows a vehicle weapon without a picture of its own under its soldier (3064).
    The attack frames' art, 194 pictures, is deleted from the game and kept outside the repository (3330). On the grid a squad whose frames start at 0, as
    the Space Marine's, no longer steps one past its last frame. A mod with its own `Armor.xml`, as Star Trek, still
    unlocks the Spider Tank for every race, and one without its own `Spider Tank.xml` gets vanilla's, with 2 gear
    slots.
  - [x] 2b-2. The vehicles' names and looks, race by race, from a preview sheet (3331).
  - [x] 2b-3. Their art, one race first: idle frames, icon, 2 wrecks (3327); then their XML, premade designs and
    unlocks (3323). The Terrans first (3332), each vehicle from a ChatGPT master picture (3333). Built for the
    Terrans: the Federation Gunship and the Federation Battle Tank, 4 idle frames each, made from the master by
    pitching it a little and pulsing its lights, a 48 px icon and 2 wrecks; the gunship's jets start under its two
    thrust pods. Built for the Cordrazine: the Cordrazine War Orb, made the same way with its eye and vents
    pulsing, whose one jet, cyan as its eye, starts under its middle, and the Owlwok Stomper. Built for the Draylok:
    the Draylok Crescent Skimmer, its glowing edges pulsing, whose two jets start under the lower curve of its
    crescent, and the Draylok Skitter. Built for the Kulrathi: the Kulrathi Kite Gunship, flying its clan's banner,
    without lights to pulse, its two jets under its body, and the Kulrathi Battle Sledge, its amber vents pulsing.
    Built for the Opteris: the Opteris Beetle Gunship, the ground showing through its wings, its jets under its belly;
    and for the Pollops: the Pollop Sky Skrode, its cyan lights pulsing and its jets lime as its seed bulb, and the
    Pollop Root Crawler. Built for the Ralyeh: the Ralyeh Jellyship, its cyan core and lights pulsing, its one cyan jet
    under its bell, and the Ralyeh Shrine Crawler, its obelisk's crystal and runes pulsing. Built for the Vulfen:
    the Vulfar Howler, its orange lights pulsing, its jets under its jet pods, and the Vulfar War Wagon. Every race
    has its own vehicles.
- [x] **3. UI improvements** (3340). The Codex and tooltips moved to phase 6, step 5 (3339).
  - [x] 3a. The Armory: a card's team number at its top, above its pictures (3341); an empty slot naming its kind in
    its picture box (3342), the box lighting up when a held item fits it (3343), and no wider frame around it, the
    box alone taking clicks and drops (3344); each team's stats on its card under its slots in place of the table
    under the cards (3345); the color panel above the Squad stats (3346).
  - [x] 3b. One color per squad again, set by a click on a swatch, which is framed (3347), and not linked to the hull
    color boxes (3348); an empty box naming just its kind, Weapon, Armor or Gear, in larger print (3349); each
    team's stats in two columns (3350); a vehicle's card drawing it larger, from copies of its idle frames at
    twice their size, made for the 15 race vehicles from their master pictures (3351); the empty boxes' names in bold
    (3352); each team's hit chance at the top of its stats and its armor at the top of the second column (3353); no hint
    text under the cards (3354).
  - [x] 3c. Lines on a card between its pictures and its slots, its slots and its stats, its stats and its Close in
    box, and down between its two stat columns (3355).
  - [x] 3d. A card framed as the side panels are, its number in the frame's tab (3357).
  - [x] 3e. No line above the cards naming the body and its squad (3358).
  - [x] 3f. The Building weapons screen, out of the Armory: three automatic settings, up to five slots, the switch
    25 turns after Execute with a flashing count, and the planets' combat buildings (3359-3368); no dragging out of
    the lists and a white frame on the slot under a picked-up item, in the Armory too (3369, 3370).
- [x] **4. The balance pass**, with the squad sizes' `TeamCount`, HP and prices (3276, settled by 3533), the Ancient
  Assault Drone premade's weapons (3329, 3515), and the balance notes under Open: the unit speed check is built here,
  and the AI's notes move to phase 6 (3557). The AI-only galaxy probe and the AI's ship-technology check (2969 A,
  3335 B) moved to phase 6, step 4c (3532).
  - [x] 4a. Soft and hard damage: two damages per ground weapon, soft against soldiers and hard against vehicles and
    combat buildings, armor after, shown as soft / hard, the picks and targets by them and strength by their
    average, vanilla's equal for now (3371-3377); the buildings' slots 4 and 5 starting Infantry and Vehicle (3378);
    Balanced automatic the best all-rounder (3379).
  - [x] 4b. No godsight: the enemies' vehicles and buildings the AI and the automatic slots count come from the last
    30 per enemy its own ground fights met, not from every enemy squad in the galaxy (3380).
  - [x] 4c. Armor piercing as levels against the unit's added-up AP resist and whole-number armor (3438-3442, part
    1), buildings' HP in place of their strengths (3459-3463, part 2), squads of `TeamCount` teams firing at full
    rate, each item's `AirborneSpeed` and backing away stopping within 5 (3471-3473, 3486, 3487, part 3), and part 4:
    the balance pass's numbers in every vanilla weapon, piece and body (3457, 3458, 3474, 3501-3506, 3511, 3512), a
    hit's shield penetration roll with the empire's bonuses (3503), vehicles first above 5 times the soft damage
    (3470), the reference squad's 10 damage a second (3464), the Heavy Disruptor on Massive Disruptors (3467, 3468),
    the Autocannon on Armor with the ground vehicles (3507), no Spider Tank Cannon (3508), the Multibarrel Cannon for
    the airborne vehicles (3509-3511), the fire cues and projectiles picked (3513), a salvo's fire cue every so many
    shots (3514), the drone's three cannons (3515), the Basic Cannon as every combat building's default with its numbers (3516,
    3520), shown on the Building weapons screen until a weapon comes (3519), and the Plasma Cannon's new picture (3518);
    then the combat buildings' numbers from the sheet (3521, 3534), their ground fire rate by planet level (3523)
    with a random wait of up to a tenth of their delay (3528, 3531), their health bar in a fight (3527), and health
    bars only on the hurt (3526), and the Heavy Disruptor's picture (3535). The numbers below the steps (3443-3463) are
    where the balance pass started (3441);
    the balance sheet's are in the files.
  - [x] 4d. A unit backs away at three quarters of its speed from a target that can walk and is nearer than where it
    stops (3381, 3386),
    until it is within 10, in melee (3383; 5 since 3486); no miss sounds (3382).
  - [x] 4e. Distant blasts while the combat screen shows a fight (3384, 3387); every shot sounding its fire cue (3388; amended by 3514);
    the switch between the grid and the field, the map fading out as the field fades in rising into place, and
    the field going back to the grid 2 s after a fight (3385, 3390, 3391); the universe around the field (3392); the
    camera staying over the viewed planet (3393).
  - [x] 4f. The combat screen's assets panel: Surface, Space and Bombers tabs, a row's Launch, Land or Bombard
    button and each tab's button for all, with no bar over the field, and its fold (3395-3402).
  - [x] 4g. The Troop Doctrine: barracks set to the Doctrine or a design by name, the Troop Doctrine screen with its
    infantry, vehicle and garrison slots, refits on Execute and on research, the AI's Doctrine, auto garrison by the
    vehicles' share, and no deleting a troop design in use (3403-3417).
  - [x] 4i. Equipment slots in place of the armor slot, on every body, with piece groups (3475-3481, 3489), and
    where a weapon or piece mounts and what a weapon hits, as letters, a creature being a body no technology unlocks
    (3482-3485).
  - [x] 4j. A target's speed off every shot's hit chance, from the weapon's own chance, but for guided weapons and in
    melee; a chance under 1% is 1% and never critical; no airborne miss, a beam's swing rolling its new target's speed;
    the strength rating, the building picks and the AI's picks counting speed as evasion and each weapon's chance
    against reference speeds (3490-3498).
  - [x] 4h. The Armory as one screen: a title bar with ARMORY and a tab for each page, Troop designs, Building weapons
    and Troop Doctrine, drafts kept across the pages and one question about them on leaving (3418, 3419).

The numbers 4c commits (3443-3463), where the balance pass starts (3441, 3454):

| Body | HP a unit | Armor | AP resist | Base speed |
|---|---|---|---|---|
| Soldiers, every infantry body | 20 | 0 | 0 | 5 |
| Ground vehicles | 200 | 5 | 0 | 10 |
| Airborne vehicles | 120 | 0 | 0 | 20 |
| Skeleton | 10 | 2 | 0 | 4 |
| Antlion | 30 | 0 | 0 | 7.5 |
| Wyvern | 60 | 0 | 0 | 9 |

| Technology | Infantry piece | Armor | Vehicle piece | Armor | AP resist |
|---|---|---|---|---|---|
| Armor Theory | Flak Vest | 2 | Vehicle Plating | 5 | 0 |
| Advanced Materials | Heavy Plate | 4 | Heavy Reactive Plates | 10 | 1 |
| Ceramic Armor | Ceramic Vest | 6 | Ceramic Hull Plates | 15 | 2 |
| Composite Armor | Composite Vest | 8 | Composite Hull Plates | 20 | 3 |
| Crystal Armor | Crystal Weave | 10 | Crystal Hull Plates | 25 | 4 |

| Weapon | Era | Damage today, soft and hard | Soft | Hard |
|---|---|---|---|---|
| Basic Rifle | 1 | 2 | 5 | 13 |
| Laser Rifle | 1 | 2.2 | 6 | 14 |
| Plasma Thrower | 1 | 2.5 | 5 | 9 |
| Rocket Launcher | 1 | 15 | 31 | 65 |
| Fusion Beam Rifle | 2 | 3 | 9 | 20 |
| Rail Rifle | 2 | 1.85 | 8 | 19 |
| Magrail Rifle | 2 | 2.6 | 9 | 22 |
| Photon Rifle | 3 | 2.6 | 10 | 23 |
| Phasor Beam Rifle | 3 | 4 | 13 | 29 |
| Hypervelocity Rifle | 4 | 3 | 14 | 32 |
| Polaron Rifle | 4 | 3.4 | 13 | 30 |
| Autocannon | 1 | 5 | 11 | 25 |
| Heavy Laser | 1 | 10 | 21 | 45 |
| Plasma Cannon | 1 | 14 | 29 | 61 |
| Spider Tank Cannon | 2 | 12 | 27 | 56 |
| Mass Driver | 2 | 12 | 27 | 56 |
| Photon Cannon | 3 | 14 | 33 | 69 |
| Hypervelocity Cannon | 4 | 16 | 38 | 80 |
| Polaron Cannon | 4 | 19 | 44 | 92 |
| Remnant Pulse Cannon (no technology; era 3 taken) | 3 | 10 | 25 | 53 |
| Skeleton Claws | 1 | 1.4 | 4 | 11 |
| Antlion Mandibles | 1 | 3.3 | 8 | 18 |
| Wyvern Talons | 1 | 5 | 11 | 25 |

| Building troops fight (`Attackable`) | `GroundHP` | `GroundArmor` |
|---|---|---|
| Planet Fortification | 2000 | 5 |
| Bunker | 1600 | 5 |
| The Underhive Assassins | 1400 | 5 |
| MegaCity | 1200 | 5 |
| Capital City | 1000 | 5 |
| The Underhive | 1000 | 5 |
| Planetary Shield | 800 | 5 |
| The Underhive Smugglers | 800 | 10 |
| Heavy Autocannon | 680 | 5 |
| Gun Emplacement | 640 | 5 |
| Cloud Peak | 600 | 5 |
| Military Outpost | 600 | 5 |
| System Defence Torpedo | 600 | 5 |
| Frigate Launch Pad | 400 | 5 |
| Ion Cannon | 400 | 10 |
| Outpost | 400 | 10 |
| Colony Shield | 200 | 5 |
| Corvette Launch Pad | 200 | 5 |

Every other building has `GroundHP` 40 times its `Strength` today, 200 when its file names none, and `GroundArmor` 5;
bombs' damage to buildings and buildings' repair are 40 times today's (3462).

Open (2026-12-18):
- 3467-3470 were settled in the balance pass (2026-12-22) and built in step 4c part 4.
- Bombing on the field (phase 6, 3318): designed by 3681-3697, 3710-3714, 3720 and 3721 and built in phase 6's step 4,
  in place of 3308's stand-in rule.
- Built in 1b, to check in play: the combat screen switching to the field when a fight starts (3310), the field
  fitted to the screen (3311), the assets panel over it (3395), the units' outline (3306), and events' buildings
  and wrecks on the field (3302, 3312). A squad does not walk to an event yet (3304): the event goes off at
  a ground turn with no fight, from any squad on the planet.
- Built in 1c, to check in play: the squads on the colony and combat screens' tiles while the planet has no
  fight, where a squad that arrives takes a free spot at random, and a right click on one on the combat screen's
  grid, which launches it there too (3313); none on a combat building's tile (3316); the owner's squads over its
  room launching at the next ground turn when a combat building is finished or repaired (3317). On the combat
  screen's grid a squad drawn over a building hides it from the pointer, so the building is selected only on a
  tile with no squad, as in Jupiter.
- Built in 1a, to check in play: a unit picks at random among the 3 enemies nearest to it; a combat building
  reaches its weapons' max range instead of its whole tile (2974 A); a target's squad is found through a grid of
  10-unit cells rebuilt each update. Still to settle (health bars show only on wounded units since 3526):
  whether units are drawn larger.
- What else 1a changes, to know when playing it:
  - A squad dropped on the planet from the combat screen's In Orbit list takes the damage of the planet's landing
    defenses (`InvadeInjurePoints`), as every other landing does; dropped on a chosen tile it skipped it before. A
    crash's survivors and an event's troops still take none.
  - Events: at a ground turn with no fight, a squad anywhere on the planet sets off its event tiles; no squad has
    to stand on the tile, and landing on one no longer sets it off at once.
  - On a planet with no owner every squad enters from the left, and when a fight starts there the squads
    already on it all take the invaders' spots: there is no owner's side. Two empires invading an empty world meet
    that way.
  - The combat screen shows no tinted tiles, and a dropped squad lands on the field. The colony screen and the
    combat screen's grid draw the squads on the tiles only while the planet has no fight (3313).
- What it replaces: tiles changing hands and the sweep (2816 B, 2819 A, 2820 A), bombing by held tiles (2821 A),
  one squad a side on a tile (3012 B), fights only on their own tile (2881), a building reaching its whole tile
  (2974 A), the flashing and tinted tiles (phase 2), the zoomed tile with its small grid (phase 3), and buildings
  on their tile's spot (3275).

### Phase 6, boarding, the troops tab, bombing and the Codex

Built on `features/saturn-1.70-groundcombat/phase6`, cut from `saturn-1.70` after PR #603. Merged into `saturn-1.70` by
PR #616 (2026-12-28).

- [x] **1. Boarding.** How squads of units fight aboard ships, and what kits, shields and armor do there (3186), with
  the boarding half of the 2980 and 2981 review in phase 1's notes, and a ship's mechanical boarding defense of 10,
  30 or 50 weighing more against a squad since a fresh Space Marines squad rates about 16 in place of 20 (3276, 3557).
  Designed 2026-12-23 (3564-3577):
  - Only infantry boards and fights aboard; vehicle and airborne squads never board (3564). Built in part 1.
  - The fight: every tick, all at point-blank, nobody moving; each soldier fires at full hit chance, with the field's
    damage, armor, piercing, shields, crits and healing kits (3565). Built in part 3, with the defenses' fire, their
    `Globals.yaml` settings and the sickbays healing the crew in the fight; after its review, every hit wounding at
    least 1 (3582), each shot at the first or the last soldier of the other side (3583), and the defenses' 5% critical
    hits (3584).
  - The mechanical boarding defense becomes the ship's internal defenses: 10 HP a point, falling with their modules
    (3569), armor 10 and AP resist 2, broken first with hard damage, firing 20-damage soft shots at 50%, one a second
    for every 10 points left, at 40% while EMPed (3566, 3570, 3573). Vehicle and airborne squads aboard add half their
    strength to them and are lost with the ship (3567). Their shot damage, HP a point, armor, AP resist and hit chance
    are `Globals.yaml` settings (3573, 3577). Built in part 2: their size with the vehicles' share, their fall with
    their modules and vehicles, a rise left to repair (3579), no repair while boarders are aboard, and the vehicles lost
    with the ship.
  - Sickbays heal the crew in a boarding fight, heal in space combat, and heal the squads aboard their fleet's ships
    within sensor range (3574-3576). Built in part 3 (the fight) and part 4: what a sickbay has left after its own
    ship's squads goes to its fleet's ships in the fleet's order, handed over once the ships' parallel update is done,
    as touchdowns are; a sickbay ship with no squads aboard keeps its turns, and one fighting boarders heals none of
    its fleet.
  - The ship info panel's Intruders view: the tug of war with the defenses shaded, and the defenses' own bar (3568,
    3572); flashes on the hull of a ship with a fight aboard (3571). Built in part 5, in the look of the preview's A:
    the player's side green and its foes red, the title in the boarders' color.
- [x] **2. Retreat.** A badly wounded squad may fall back into the staging area and launch to space from there (3297).
  Designed 2026-12-24 (3588-3625, 3627-3629, 3631-3638, 3643-3645, 3650-3655):
  - A squad in the fight falls back on its own once its living units' HP is below its share of the squad's full HP,
    its dead counting as lost (3589, 3622). Falling back is automatic; there is no button (3614).
  - The shares: the player sets them on the Troop Doctrine page's Resolve tab, a third beside Ships and Garrison: a
    row for each kind, infantry, vehicle and airborne, its picture once in place of a long label, the race's own, with
    an Attacking and a Defending slider beside it and no boxes, 0% (Never) to 50% in steps of 5%, 25% by default
    (3595, 3596, 3600, 3602, 3643, 3644). The AI's come from its personality, `AttackResolve` and `DefendResolve` for
    every kind of squad, 10% to 40% attacking and 5% to 30% defending (3617).
  - Attackers, the squads that came in through the staging area: their units turn their backs, walk straight to the
    staging area at full speed, firing at what is in reach on the move, shot at until inside; the squad launches when
    its last living unit is in (3588, 3591), and flies to the nearest ship of its empire within its sensor range with a
    sickbay and room, a vehicle squad to the nearest with room and a working troop bay free for it (3632, 3636); with
    none, the AI's goes to its nearest safe planet with room and the player's waits in orbit (3592).
  - Defenders, the owner's side with its allies: they back away facing the enemy at three quarters of their speed,
    firing, to the rightmost spot of the combat buildings' block, buildings standing there or not, and stand their
    ground there until the fight ends; one already behind that line stands where it is (3601, 3605-3607, 3616).
  - Neither side falls back while a living unit of the squad cannot move, and it is checked again each turn (3588,
    3612, 3623); factions never fall back, attacking or defending, nor does an attacker of a major empire without its
    troop ship design, while a major empire's creature squads do (3598, 3611, 3618). A squad falling back when its
    fight ends stops and stays (3597). Boarders fight to the end (3588).
  - Landing (3599, 3610, 3613): no squad below its Attacking share lands as an attacker, at every landing order, the
    combat screen's Land button grayed with a tooltip, Land All, right-click orders, fleet invasions and carriers'
    shuttles leaving it out, a guard in the landing step last; on its own or an ally's planet it may land. A carrier
    or troop ship left with only such squads aboard stops its assault and orbits (3624); Send Troops and the AI's
    gathering of troops for an invasion pass over them (3625).
  - Healing (3603, 3604, 3608, 3609, 3615, 3631, 3633, 3637), pools per squad: 10 HP a turn on a planet, not 20;
    aboard a ship 2 HP a turn for an infantry squad its sickbays do not reach, on a ship with none or past their
    points, and 5 HP for a vehicle squad, in space combat too and none while boarders are aboard, sickbays healing
    infantry only, a hospital's leftover points adding to the fleet's own heals, and a colony's supply heal still
    healing both. The AI's squads on a planet still launch only once fully healed, now taking twice as long (3638).
  - Vehicle squads ride in working troop bays: one that falls back flies to a ship with a bay free for it (3632,
    3636); a colony loading its troops onto ships, a ship calling troop ships to it, the squads that leave a ship and
    refit squads going back to their ship get the same check, and a ship refuses a vehicle squad arriving or touching
    down with no bay free (3634, 3635, 3652, 3653).
  - The plan: part 1, falling back on the field for both sides with the six shares and the AI's values, 3597, 3598 and
    part 1's review fixes, built; part 2, the landing rule with 3624 and 3625, built; part 3, healing with 3631-3633,
    3636 and 3637, built; then 3634's fix on its own, with 3635 and 3652-3655, built; part 4, the Resolve tab, built from the preview
    sheet's D (3643-3645, 3650, 3651).
- [x] **3. The troops tab and battle progress on the colony screen** (3298, 3530; 3b merged into 3 by 3663).
  Designed 2026-12-24 (3656-3663, 3668-3674):
  - The colony screen's grid panel gets a Battle tab and a Troops tab beside Colony (3656, 3663).
  - Battle: grayed out with a tooltip while there is no fight to show, opened during a fight and switched to once
    when one starts (3657), the last fight kept after it until the next (3658). The legend and the graphs, from the
    preview sheet's D: strength mirrored, each empire a band in its color, the defenders above the line with the
    combat buildings on them in the owner's color at half brightness, the attackers below; HP and units alive, a line
    per empire (3659-3661, 3668, 3672-3674).
  - The record: once a second each empire's strength, HP, units alive and squads, and the combat buildings' strength,
    300 samples at most, not saved (3662), dropped when the planet changes owner (3670).
  - Troops: a scroll list of both sides' squads, the defenders first, each defender with a Launch button grayed out
    while it cannot launch, the attackers without one, each row in its squad's empire color (3663, 3669, 3671).
  - The plan: part 1, the record, built; part 2, the Battle tab, built; part 3, the Troops tab, built.
- [x] **4. Bombing on the field.** How a bomb, a meteor and a crashing ship hit the squads on the field. From phase 5,
  step 1c (3318); designed 2026-12-24 (3681-3697, 3710-3714, 3720, 3721):
  - In a fight a bomb aims at an enemy ground unit on the battlefield, or a combat building when none is there, and
    lands within 5 of it, a miss anywhere on the battlefield; it bursts across its `ExplosionRadius`, 5 for vanilla's
    bombs, every enemy ground unit within taking its whole damage, soft for soldiers and hard for vehicles, airborne
    units never; a burst on a combat building strikes its tile, any other a tile without one (3681, 3682, 3692).
    Measured in a fight on a homeworld (a throwaway probe): a burst of 5 takes in about 4 soldiers, squads standing
    close, and up to 1.3 vehicles when half the squads are vehicles, 0.1 to 0.5 in mixed fights.
  - With no fight, a bomb hits one squad at war with the bomber, each ground unit at the burst's share, 39% (3687).
  - Buildings take the hard damage less their armor, after their Defense roll (3684, 3691); a new `BombPlanetDamage`
    keeps the shield, tiles, biospheres, volcanoes and bombing intensity at their pace (3690).
  - Vanilla: the Nuclear Bomb 4 soft, 60 hard, planet damage 1; Death Spores 6 soft, no hard (3683, 3688, 3689). A
    vanilla bomber carries 4 to 8 bays, one bomb a bay every 4 s.
  - Meteors and crashing ships burst at their tile's spot on the field, or their combat building's place, across 5
    plus half the square root of their surface area, killing every ground unit there of any side (3685, 3694); with
    no fight they kill no squad (3697).
  - A combat building destroyed in a fight leaves rubble on the field, with fire and smoke, until the fight ends (3686),
    a ship's wreck taking its place burning there with no rubble (3720); the bursts are drawn, an explosion and a fading
    scorch; the ship designer's bomb bay panel shows the bomb's own stats (3693). Gilad's three ChatGPT heaps are in
    `sd_textures\groundcombat\chatgpt\Rubble`.
  - The plan: part 1, the bombs' rules, built; part 2, meteors and crashing ships, built; part 3, what the player sees,
    built: the ruins kept by the field (not saved, cleared when the fight ends) and drawn as rubble with their fire, the
    bursts sent to the field in view and their scorches, and the bomb bay panel with ten texts, 7663-7672. The rubble
    pictures are Gilad's three ChatGPT heaps, cut at `--halo 110` (150 left ChatGPT's pale shadow, and
    `clear_shadows.py` took dark pixels) and burnt by `rubble_textures.py` into `Textures/GroundCombat/rubble1-3`.
- [x] **4b. Air defense** in place of landing injuries (3525, 3529), designed 2026-12-24 and 25 (3698-3709, 3715-3719,
  3722-3740, 3742-3761):
  - A building's intercept chance in percent, a new field, adds to its planet's, only armed standing buildings counting,
    at most 75% (3699, 3700, 3708, 3709); vanilla's Military Outpost 5%, Gun Emplacement 10%, Planetary Shield 10%,
    Planet Fortification 20% and Capital City 20% (3707, 3726, 3804). Every hostile landing craft, an assault shuttle or
    a single troop ship, rolls once against it as its approach starts, less 5% of it a level of its squad, and a hit
    destroys the craft and its squad 0.5 to 4 s into the approach (3698, 3709, 3716, 3759). Transporters are not
    intercepted but beam troops down only once the planet's shields are down (3698). `InvadeInjurePoints` goes.
  - On the field an attacker's craft comes in from the right and from high above for 5 s, easing down and turning its
    front toward the camera, lands in the staging area with its squad held aboard, waits 1 s and takes 2 s to take off
    straight up, with no interception then; a single troop ship flies the same, spent in space as its squad lands (3701,
    3718, 3724). A defender's squad arriving by craft during a fight comes in from the left and lands at the rightmost
    column of buildings, one through its owner's spaceport appearing at once (3704, 3719, 3744). Meanwhile the craft
    stays down inside the planet in space. A hostile approach starts the fight when the planet has anything to fight its
    squad, and the fight lasts while hostile crafts are coming in (3715). The armed interceptors fire flak shells at an
    attacker's craft coming in, one every 0.2 s each, bursting at least 20 above the field (3708, 3745, 3757). A craft
    shot down tips nose down and falls in an arc onto a random place of the battlefield [since 3897 and 3898 hit over
    the battlefield, dropping along its way onto its spot], killing every ground unit there as a crash does (3717), and
    stays as a burning, then smoking wreck until the fight ends (3703); half of them blow up
    in the sky instead, their burning pieces falling at half speed and fading in 1.5 s with no wreck, and kill nothing
    on the ground (3733, 3734, 3746, 3758, 3761). The crafts trail engine smoke in flight and raise a cloud of dust and
    smoke as they land and lift off (3760). The flak and the crafts' smoke follow the game's time, so a paused game
    fires and smokes nothing new (3750). A craft with no room left on its side, counting the crafts of its side coming
    in, takes off again with its squad.
  - Art, rendered in Blender from each race's default assault shuttle and single troop ship (3722): the camera 20
    degrees above, frames from flight to landed turning toward the camera, 256x256 pictures (3743) drawn 7 and 10 units
    long (3749) with the troops' black outline round them, each with a paint mask from the model's tint map so the
    field paints the craft in its empire's hull color with the shader's paint, as space does (3729), and the engine
    smoke from the game's particles (3702, 3723, 3724, 3760); pirates and the Remnant, with no crafts of their own, get
    the Terran pictures (3732). Each craft has one ChatGPT wreck, half blown apart (3730, 3735). Squads from events and
    a crash's survivors appear at once, with no craft (3731). The scripts and all races' pictures are in
    `BlackBoxPlus-references\previews\phase6-airdefense`; `game_art.py` there writes the game's pictures from the
    renders and Gilad's wrecks.
  - The planet panel, the Land and Land All tooltips and the Space tab's rows give the chance (3705), a row's in red
    after its strength and Land All's as a range over the squads listed (3736, 3737), and the troop level's tooltip
    (`IndicatesThisTroopsExperienceLevel`) its cut for each level; the AI counts its expected losses (3706) from the
    chance of a planet it has explored (3738), asking troops for 1 / (1 - the chance) up to its difficulty's cap (3739),
    a minute of bombing for each 5%, which troops do not make up when its bombers fall short (3742), and sending its
    bombs at the interceptors first while it plans to invade (3740).
  - The plan: part 1, the rule, built: the field, the planet's chance and vanilla's, the mod warning, landing injuries
    gone with the planet panel's number now the chance and a building's chance in the colony screen's building info
    (3727), transporters waiting for the shields, and the approach in the simulation, the craft held, the roll, the
    shot-down craft's crash or its blast in the sky (3733, 3734), the fight it starts and holds, the room it counts and
    the defenders by craft, saved with the planet; four texts rewritten (425, 426, 1980, 17416, their old translations
    dropped) and one new, 7673; part 2, the tooltips, the level's among them (2138 rewritten), and the AI's expected
    losses, its bombing time and its bombs' targets, built; part 3, what the player sees: every race's renders and
    wrecks, the approach drawn, the flak, the fall, the wreck and its smoke, built.
- [x] **4b2a. The strength rating by reference fights** (3767), before the race designs, which the rating judges: squad
  duels on an empty field picked other winners than the rating in 6 of 13 pairings, and a unit walking into range
  against a target backing away never fired (3773). Built: the reference fight on a line (3769, 3770,
  `Ship_Game/Troops/ReferenceFight.cs`), each empire's reference enemies and its rated loadouts
  (`Empire_GroundRating.cs`, 3768), squads' and combat buildings' strength from it (3772), the formula kept under it,
  the automatic design picked by it from the reference picks (3771), and a unit walking into range firing in the same
  step (3773). The reference fight picks the duels' winner in 12 of the 13 pairings; it calls keeping distance about
  even with closing in, where the duels give it 15 of 20 since 3773, as on the field a soldier's random target is often
  not the one backing away. Against the reference picks, late loadouts that all won untouched rated alike, so the
  reference became the empire's automatic design, found in a first round, with a loss floor in the ratio (3775), and the
  AI builds premade designs first, its automatic one only 50% stronger (3776). At the end of the tech tree the automatic
  soldiers drop their shields and late tanks tie again against them, for 4c to weigh. The review fixes rate a building
  at full health, leave an empty extra weapon slot empty unless a weapon rates above none, round the share of flyers met
  to a tenth, count an AI fleet's troops aboard to the fraction and rate an unarmed squad nothing (3779). The duel and
  rating probes, their results and the review sheet are in `BlackBoxPlus-references\previews\phase6-rating`.
- [x] **4b2. Race troop designs** (3581), before the probe so it measures what the AI will field: premade designs for
  each race's bodies at its tech tiers, in vanilla's `GroundUnitsDesigns` folder, which loads them and builds each once
  every piece in it is unlocked (3188, 3189). Decided: each race's lore (3763), three tiers (3764), one mixed design a
  tier (3765), each race's weapons and signature pieces with its gear and range left to the rating (3774), the AI's
  automatic design taking over only 50% stronger (3776), airborne crafts with one weapon of each kind (3783), the
  Pollops in armor and a healing kit (3784), and the mixed airborne designs kept though most rate under the automatic
  one (3785). Built: 72 designs, `<body> Mk I` to `Mk III`, written by a script from the rating's search of each race's
  loadouts and shown on a review sheet with each design's rating and its duels against the automatic design of its tier,
  and a test that each loads for the AI. The search, its results and the sheet are in
  `BlackBoxPlus-references\previews\phase6-rating\final`. The probe then reports, by race, how often the automatic
  design wins. Redone after the weapon balance pass (3806) on each race's own research path, as its AI researches
  (3913), with the airborne crafts' guns open (3914), the Ralyeh's shield (3915) and the Pollops' early soldiers
  without a heavy team (3917), the designs that lose their duels kept for 4c (3916); the research paths, the search,
  the duels and the sheet are in `BlackBoxPlus-references\previews\phase6-rating\paths`.
- [x] **4c. The AI-only galaxy probe** (2969 A, 3532), once bombing and air defense are in, in this order (3786): first
  the rating's questions with 4b2a's duel probe, done: the Spider Tank now wins all 60 duels against Space Marines with
  phase 5's numbers, rated 31.6 against 17.7 (3557); late tanks tie against the reference soldiers because no tank
  weapon gets through their shields, as on the field, left to the balance pass (3797); and the reference fight holds no
  building (3795), as a building on the field decided a duel for its defender, the attacker's cannons and rockets
  shooting it first, which 3798 ends. With them the AI's building weapon picks compare reference fights, counting shield
  penetration (3790, 3796). Then the probe's ground measures (3787), built in `AiGameProbe.Ground.cs` (3862-3866), the
  galaxies locking out each race in turn (3867), five galaxies on this branch first to see how the battles go (3794,
  3918), before them the race designs' search of 4b2 run again, done on each race's research path (3806, 3913), and 20
  galaxies of 1,500 turns on four sides: this branch, with 3335 B, with `AutomaticTroopDesignGain` 0 and Jupiter's
  `main`, already played (3788), the locked-out race rotating through the eight (3789). Then the findings, each fix its
  own decision. 4b2a settled 3524 and most of the AI's balance notes from phase 5 under Open (3557): the rating counts
  shield penetration, armor piercing against AP resist, armor, gear and shields. The second run of this branch's side,
  after 3920-3926 on the same galaxies, found the AI's invasions landing 67% of the strength they ask, against 85%: its
  troop pick counted squads of its typical strength while the race designs it sends rate a fifth lower, so it gathers by
  their real strength now (3928). Its landing craft were shot down 2.2% of the time: since phase 3 the AI scored its
  combat buildings by their space weapons alone, so it never built the Planet Fortification, the Planetary Shield or the
  Military Outpost, which have none, and took the Ion Cannon, free to keep, over the Gun Emplacement; it scores them
  whole again (3929, 3930). The third run, after 3928-3930 on the same galaxies, found the invasions landing 92% of what
  they ask, against 67%, higher in 16 galaxies of 20, and winning as often as before, 83% of those that land; its
  landing craft were shot down 1.9% of the time, against the second run's 2.3% over all 20 galaxies, its planets held
  27% of their defenses, against 33%, and its empires went to war as often, all within chance, so whether it now builds
  those buildings is left to a count of them. The review of phase 6 then found that the score had not reached the AI's
  pick at all, which ranked the shared building templates that no score was written to, so the run could not show it
  (3942). Against Jupiter's `main` nothing differs beyond chance. What 4c left to weigh waits until after the release
  prep (3941), under [After the release prep](#after-the-release-prep).
- [x] **4d. Performance** (3561), the phase 5 PR review's notes, on a full field of 35 squads a side, timed by
  `GroundFightPerformanceTests` (3870) and left as they are, none costing enough to change (3869):
  - Ground weapons and pieces looked up by name for every unit every tick (`Troop.SpeedOf`, `UnitWeapon`,
    `HealInFight` for every wounded squad, a beam's weapon each tick): resolve them once per unit, or keep the stats
    they give.
  - `GroundFight.SquadOf` goes through the planet's squads for every target check, every shot and every beam.
  - A unit holding a building target checks every squad on the planet each tick once only buildings are left
    (`AnyHittableUnit`).
  - The view's heal marks go over every mark for every figure each frame (`ZoomedTileView.DrawHealMarks`).
  - Each shot allocates its flight or beam, and a closure while its planet is shown.
  - The automatic designs, the Doctrine's picks and the building picks are keyed on averages of the enemy forces met,
    which change most turns in a ground war, so they are rebuilt most turns: round the averages in the keys.
  - `GroundFight.HasFight` compares every pair of squads each tick on a planet holding foreign squads at peace.
  - `TileSquads.Update` runs every frame while the field is shown; the assets panel formats each row's strength
    every frame; the Doctrine page rates a slot's design afresh every frame when the cached picks lack it.
  - 3893's look for an enemy in reach on the move, every 4 sim steps a unit and skipping the grid's cells that hold
    no enemy, and 3894's count of the hits on their way keep the full field near its time: 0.41 ms a step over the
    first 10 s against 0.39, and the fight's mean 0.32 against 0.25, more squads lasting to its end.
  - 3901's doubled HP makes a reference fight last twice as long, 150 steps against 74, so an empire's automatic
    designs and ground ratings rebuild in 143 ms with every ground weapon and piece unlocked, against 47, and in about
    6 to 10 ms in a typical game, against 2.5 to 4; left as they are (3910).

  Found by the timings instead: an AI ship's boarding check rated its squads' boarding strength twice every sim step
  in combat, before looking for a target it may board, which made the chain lightning battle of 400 troop ships cost
  twice what Jupiter's does; it now checks once a second and rates the strength once it has such a target (3868,
  3871), and the battle costs what Jupiter's does.
- [x] **4e. Faction troop designs** (3876-3885): pirates and the Remnant carried only Wyverns, as no faction
  unlocks a body and every faction ship fell back on them. Built: the race XML's `FactionInfantryDesigns` and
  `FactionVehicleDesigns`, the six pirate designs in `FactionTroopDesigns`, a faction's ships filling their squads
  from them by its tier and refilling them from its infantry, the load warning, and the design issue for a ship
  with troop bays and no infantry. The duels' three rounds and their sheets are in
  `BlackBoxPlus-references\previews\phase6-pirates`.
- [x] **5. Codex and tooltips**, for phases 4, 5 and 6, written last (3292, 3339). The Battle (five topics since part
  3), Landing and Bombardment entries, whatever phase 4's text says about tiles, and what steps 1 to 4 here change; the
  colony screen's entry (`CodexEconomyTheColonyScreenText`) gets the Battle and Troops tabs of step 3.

  Built in six parts (3875), to the Codex tree of 3874. Part 1 is built: the research screen gives each ground
  weapon's and piece's description (3873), and Squads and Weapons says so and sends the reader to the Armory for
  what a weapon aims at. Part 2 is built: Squads and Weapons became Squads, Weapons and Armor and Equipment
  (3874), and the points below about it are settled or moved to the topic they belong to. Part 3 is built: The
  Ground Battle became The Tactical View (3911), The Battlefield, Fighting, Combat Buildings and Falling Back, and
  the points below about them are settled or moved likewise; which race's craft is drawn (3896) is left out. Part 4
  is built: Ground Combat, Landing, Taking a Planet and Bombardment are rewritten for the one field, Air Defense is a
  new topic after Landing, the planet panel's intercept chance links to it and the bomb bay panel's five tooltips to
  Bombardment, and the points below about them are settled; the fact-check found the combat screen's Land open on
  an ally's planet, where no squad lands, so it is grayed out there (3924). Part 5 is built: The Armory, with Troop
  Designs, Building Weapons, Troop Doctrine and Resolve under it, its pages' tooltips linking to them, the slots'
  and Delete's through their entry in the code, as the tooltip text is formatted, and the building settings' and
  the resolve sliders' moved to Building Weapons and Resolve; Falling Back's resolve paragraph points to Resolve,
  and the points below about the Armory are settled. The automatic design is left out while it is off (3920).

  Part 6 is built: Capturing Ships is rewritten for boarding by squads, its fight moved to a new The Boarding Fight
  after it (3927), with the Intruders view and crew-killing weapons; the colony screen's entry gets the Battle and
  Troops tabs, squads on the tiles only at peace and the Capital City as a combat building, Garrison and Ports the
  garrison by the Troop Doctrine, Combat Buildings the squads launched when a building takes their room (3317), and
  Planetary Qualities and Scouting a sentence each; the boarding, ship panel, hangar bay and crew-killing weapon
  texts, the damage per second, default design, colony strength, refit note and airborne tooltips, the Armor and
  Fighter Theory descriptions and the other languages' Remnant drone are rewritten, and texts 6008 and 234, unused,
  are deleted. Weapons and Armor and Ship Design point to The Boarding Fight, and Landing's healing stops during a
  boarding fight.

  After part 6, the Land and Bombard buttons' tooltips open Landing and Bombardment (3938), and Weapons and
  Armor's bursts and beams move to a topic of their own, Bursts and Beams (3939).

  Left for later:
  - The Armory: the automatic design is the loadout that rates strongest (3771), for when the automatic designs
    come back (3920).
  - Combined Arms and Star Trek carry their own copies of the assault bay's, the sickbay's and the Thalaron
    weapon's texts in their `GameText.yaml`, to update in their Saturn branches.

### After the release prep

What phase 6's galaxy probe (4c) left to weigh, after Saturn's release prep (3941), each fix its own decision:

- [ ] A count of the combat buildings each AI empire builds, by building, in the probe's census, to see whether it now
  builds the Planet Fortification, the Planetary Shield, the Military Outpost and the Bunker (3929, 3942), which the
  third run, before 3942, could not show.
- [ ] The average AP resist of the enemies met, which the building picks and the reference enemies compare with: the
  share of the vehicles met whose resist is below a weapon's level would be closer (3438).
- [ ] The AI's `LeastTroopStrengthOffEnemyPlanets` of 40, now buying three squads (3276).
- [ ] How long the AI's wounded squads on its planets wait to heal fully before they launch, twice as long since the
  planet heal was slowed (3604, 3638).
- [ ] The race designs that lose their duels against the automatic design while the rating calls them even (3916), and
  by race how often the automatic design wins.
- [ ] The AI's expected losses counting the planet's intercept chance, where a troop ship faces 5 points more (3777).

## Open

How the zoomed tile is drawn. The art there is: troop sprites of 128 x 128 px, side-on, with idle and attack frames
and a facing flag; one surface picture per planet type (960 x 540 flat, and the 1278 x 437 tilted one the combat screen
draws), of which one tile is about 137 x 108 px; building icons of 48 and 64 px only; the explosion animations; and,
with 2880 A, the weapons' projectile art and sounds.

Nothing open. Notes for later:
- Shield penetration (3524): settled by 3790. The reference fight rolls it since 4b2a, so the strength rating, the
  automatic designs and refits count the Polarons' 100%, and step 4c of phase 6 has the AI's building weapon picks count
  it against the shields of the enemies met.
- Balance pass, late tanks (3797): at the end of the tech tree no tank weapon gets through the 25-point shields of the
  soldiers a tank meets, the rating giving every one the same 22.6 against them, and late tanks lost all 20 field duels
  against late shielded soldiers in phase 6's 4b2a, with an Autocannon or a Hypervelocity Cannon.
- Balance pass, armor (5a, 3167-3174), for phase 6, step 4c (3557): the AI values armor piercing only in its
  building weapon picks, where the technologies raise the kinetic vehicle weapons'; its squad weapon pick, its refit
  rating and squad strength ignore it, and a piercing weapon's cost does not count it. With both secret armor piercing
  technologies (+3) every kinetic rifle ignores all vanilla armor, the Crystal Weave and a tank's Crystal Hull Plates
  included. The AI's troop estimates from troop templates ignore armor and gear pieces, shields included, so it sends
  more troops than it needs, and its anti-armor picks look at enemy vehicles, not armored infantry. Against the
  reference cannon shot of 60 a tank's armor of 30 lifts its squad's strength rating about 1.4 times (3464). Piercing
  as levels (3438-3448) answers the rifles' part: the Crystal pieces' resist of 4 holds against kinetic piercing 4.
- Balance pass, armor piercing (3438), for phase 6, step 4c (3557): the AI's picks compare a weapon's level with the
  average AP resist of the enemy vehicles it met, so a level just above the average counts as piercing all of them;
  the share of the vehicles met whose resist is below the level would be closer. The strength rating and the AI's
  choice of armor and gear rate a reference shot with no piercing, so AP resist adds nothing there, and the AI never
  wears a piece that adds only AP resist. AP resist shows in the Armory only; the troop and building info panels and
  the colony screen show armor. [The average left by 4c for after the release prep, 3941.]
- Balance pass (3097 B, 3098): with 10-HP soldiers the Spider Tank rates 17.7 against fresh Marines' 20.0 but wins 36 of 60
  duels (probe 2026-12-14). The rating counts the tank's 0.75 armor against rifles, but not that Marines lose a rifle
  with every soldier a cannon hit kills while rifle fire spreads over all four tanks. Heavy teams (3093) answer it in play.
  To be measured again in phase 6's probe with the numbers of phase 5's balance pass (3557).
- Balance pass, squad size (3276): with 12 soldiers a fresh Space Marines squad rated about 15.5 in place of 20, its
  HP 120 in place of 200, its firepower the same; with 20 HP a soldier, every soldier firing at full rate and the
  reference squad's 200 HP, its speed as evasion and its rifle's chance against reference speeds it rates about 16
  (3464, 3471, 3494). Flat strength numbers outside the field now buy more squads: the
  AI's `LeastTroopStrengthOffEnemyPlanets` of 40 was two fresh squads and is now three, and a ship's mechanical boarding
  defense (10, 30 or 50) weighs more against a squad, as with 3033 A. The AI's threshold goes to phase 6, step 4c, and
  the boarding defense to step 1 (3557). [The boarding defense settled by 3573; the threshold left
  by 4c for after the release prep, 3941.]
- Hits letters (3482) let a mod make two squads that cannot hit each other on one tile: their fight never ends and
  holds both, as only bombs break it, and a vehicle whose first weapon hits nothing there stands still. Vanilla
  cannot, every vanilla weapon hitting all. Left until mods with such weapons exist (3499).
- Units might act smarter as they level up (Gilad, 2026-12-13): for example closing in or choosing targets better.
  Not in phase 1; to be decided with the zoomed fight (phase 3) or the troop designer (phase 4).
- 2884 was chosen from a sheet of four backgrounds: the whole picture, the tile's piece blown up, ground built from
  sharp patches of the tile and its neighbors, and ground at soldier scale per planet type. The planet pictures are
  satellite photos, so a tile on a river shows water under the troops; a ground texture per planet type may replace
  the blown-up piece later.

## Found along the way

- Text 2207 `AutoGroundCombat` has no code using it.
- Troop XML files carry `Movement` and `MaintenanceCost`, which have no matching troop field and so are
  ignored. `sound_attack` is read: a ground weapon with no `FireCueName` plays its shooter body's `sound_attack`.
- A ship that crashed on a tile with a building lost its crash site: destroying the building cleared the tile's
  site, so the wreck set off the Default event and never gave back the ship or its crew. Jupiter has it too. Fixed in
  phase 5 step 1b, and to be fixed in Jupiter as well (Gilad, 2026-12-19).
- A rebellion's chance to turn a planet's squads and buildings to the rebels (`Empire.cs`, where the rebels are made)
  divides two whole numbers, `(TileArea - RoomForSquads) / TileArea`, so it is 0 unless the side is full. Jupiter has
  it too, with `GetFreeTiles`. Left as it is (3563).
