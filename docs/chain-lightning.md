# Chain Lightning

A beam weapon whose bolt locks on one enemy ship and pulses. Each pulse strikes that ship and sends chains
jumping from it to the nearest enemy ships not yet hit in that pulse. It is off unless a weapon sets
`ChainLightning`; no vanilla weapon does, so the base game plays as before.

## A minimal weapon

Any beam weapon fitted to ships can become one; a building can't fire beams. The only new tag needed is
`ChainLightning`; every other chain tag has a default.

```xml
<?xml version="1.0"?>
<Weapon xmlns:xsi="http://www.w3.org/2001/XMLSchema-instance" xmlns:xsd="http://www.w3.org/2001/XMLSchema">
  <UID>MyChainLightning</UID>
  <Name>Chain Lightning</Name>
  <Tag_Beam>true</Tag_Beam>
  <Tag_Energy>true</Tag_Energy>
  <WeaponType>Energy Beam</WeaponType>
  <Range>4000</Range>
  <FireDelay>3</FireDelay>
  <DamageAmount>60</DamageAmount>
  <BeamThickness>15</BeamThickness>
  <BeamTexture>beam_blue</BeamTexture>
  <BeamPowerCostPerSecond>100</BeamPowerCostPerSecond>
  <ToggleSoundName>sd_weapon_beam_02</ToggleSoundName>
  <WeaponHitEffect>Beam_Hit_Armor</WeaponHitEffect>
  <WeaponShieldHitEffect>Beam_Hit_Shield</WeaponShieldHitEffect>

  <ChainLightning>true</ChainLightning>
  <ChainPulses>4</ChainPulses>
  <ChainsPerPulse>2</ChainsPerPulse>
  <ChainJumps>3</ChainJumps>
  <ChainFalloff>25</ChainFalloff>
  <ChainJumpRange>800</ChainJumpRange>
  <ChainColor>150,190,255</ChainColor>
</Weapon>
```

## Damage

`D` is the weapon's `DamageAmount` with the usual bonuses a beam gets. `F` is `ChainFalloff` in percent.

- **Each pulse**, the locked-on ship takes `D`.
- **Each chain** then jumps up to `ChainJumps` times. Jump number `j` (1, 2, 3...) deals `D x (1 - F/100)^j`.
  With `F = 0` (the default) every ship struck takes the full `D`.
- **Each chain starts again at full damage**: with `ChainsPerPulse = 2` both chains' first jumps deal
  `D x (1 - F/100)`.
- **Each ship is struck at most once per pulse**, by the bolt or by one jump. A jump goes to the nearest enemy
  within `ChainJumpRange` of the ship it leaves, chosen among the first 32 ships the search finds (in a crowd
  of more than 32 it may skip a slightly nearer one); with none in reach that chain stops early.
- A strike never misses: accuracy, ECM and ships in the way do not apply, and the ship designer shows no
  Accuracy row for it. It lands on the first shield or module on the line it comes in on, through the normal
  damage rules, and the damage left over carries on into the modules behind, as a projectile's does; past a shield it
  breaks, it carries on from where the line meets the bubble, so the armor in the way takes it first.
- **Each shot** is `ChainPulses` pulses.

Worked example, the weapon above: `D = 60`, `F = 25`, 2 chains of 3 jumps, 4 pulses.

| | Damage |
|---|---|
| locked-on ship, each pulse | 60 |
| jump 1, 2, 3 of each chain | 45, 33.75, 25.3 |
| one pulse, every jump finding a target | 60 + 2 x 104.06 = 268.1 |
| one shot (4 pulses) | 1072.5 |

**How the AI and the ship designer rate it.** There will not always be enemies close enough for every jump,
so jumps count at half (`ChainJumpRatingShare`): per pulse `D + ChainsPerPulse x (sum of the jumps) x 0.5`,
times `ChainPulses`, divided by the time between shots (`FireDelay` plus the shot's own time) for damage per
second.

**Timing.** A shot's time is `ChainGrowTime + ChainPulses x ChainPulseInterval + ChainJumps x ChainJumpGrowTime`
seconds, the first pulse when the tip arrives and the last one interval before the pulses' share ends. As for
any beam, the game adds the shot's time to `FireDelay` for the time between shots. A shot cut short (its shooter starts
dying, runs out of power, goes to warp or comes apart, its target dies, goes to warp, takes off, lands, goes out of
reach or becomes a ship it may not strike, or its emitter is destroyed or unpowered) fires no more pulses and draws
only its jumps, which still land. A shooter destroyed outright, rather than tumbling or crashing into a planet, takes
the jumps on their way with it. So does a shooter that changes hands, and a peace or non-aggression treaty between the
shooter's empire and its target's: either ends the shot at once. The bolt holds on to its target anywhere within
reach, even outside the weapon's firing arc.

## Gameplay tags

| Tag | Default | Range | What it does |
|---|---|---|---|
| `ChainLightning` | false | | turns the weapon into chain lightning (it becomes a beam) |
| `ChainPulses` | 4 | 1-100 | pulses per shot |
| `ChainPulseInterval` | 0.25 | 0.05-10 | seconds between pulses |
| `ChainsPerPulse` | 1 | 0-16 | chains sent out from the locked-on ship each pulse |
| `ChainJumps` | 2 | 0-16 | jumps per chain |
| `ChainFalloff` | 0 | 0-100 | % of damage lost on each jump |
| `ChainJumpRange` | 500 | 0-3000 | the farthest one jump reaches |
| `ChainGrowTime` | 0.5 | 0-3 | seconds for the bolt to crawl to the target before the first pulse |
| `ChainJumpGrowTime` | 0.15 | 0-1 | seconds for each jump to crawl to its target; it strikes on arrival |

`ChainsPerPulse x ChainJumps` is at most 16; past that the jumps are cut, with a warning in the log. A value
outside its range is clamped. A `ChainJumpRange` over 3000 is cut, with a warning: a longer jump reads as a
long straight line, not lightning between ships. The bolt to the locked-on ship is as long as the weapon's
`Range`.

## Look tags (drawing only, never damage)

| Tag | Default | Range | What it does |
|---|---|---|---|
| `ChainColor` | 140,180,255 | R,G,B 0-255 | bolt color |
| `ChainStrandColor` | ChainColor | R,G,B 0-255 | color of the braided strands and forks |
| `ChainTexture` | none | | a soft glow strip texture in `Textures/Beams/` (bright middle, fading to black at the edges, as additive beam textures are: only its colors count, its alpha is ignored, so a white texture with an alpha mask draws as a solid strip), laid along the bolt; unset, a built-in soft glow. `BeamTexture` is not used: it is a picture of a straight beam |
| `ChainRoughness` | 0.5 | 0-1 | how jagged the bolt is |
| `ChainCurve` | 0.15 | 0-1 | how far the whole bolt bows, as a share of its length |
| `ChainStrands` | 2 | 0-3 | braided strands it splits into near the target (0-1 = none) |
| `ChainStrandThickness` | 1 | 0.1-2 | the strands' thickness as a share of the bolt's |
| `ChainForks` | 2 | 0-3 | short dead-end forks off the bolt |
| `ChainRestrikes` | 8 | 1-30 | new strikes (a new shape) per second |
| `ChainAfterglow` | 0.08 | 0 to 1/ChainRestrikes | seconds each strike fades before the next |
| `ChainImpact` | 1 | 0-3 | size of the flare and sparks where it strikes; 0 = none |

`BeamThickness` sets how wide the bolt is: a chain bolt is about `BeamThickness` wide, half as wide as a normal beam of the same thickness. `ChainStrandThickness` sets the strands against it. Where bolts overlap, the brighter glow shows rather than adding up, so large fights stay readable.

## Globals.yaml

| Setting | Default | What it does |
|---|---|---|
| `MaxChainHitsPerSecond` | 400 | the chain jumps each empire's weapons may strike per second, refilling as game time passes and holding at most one second's worth; the locked-on ship is always hit; 0 = no cap |
| `MaxChainVerticesDrawn` | 125000 | the most vertices of bolts drawn in one frame, which is what drawing them costs; drawing only, the bolts past it still strike; 0 = no cap |

## Saves, old mods and other weapons

- Every tag is new and defaults to off, so existing weapons and mods load and play as before.
- A shot in progress is saved and keeps pulsing after loading (a shot cut short ends on loading); jumps still on their way when the game was saved
  are lost. Games saved before this load normally.
- A mod's Globals.yaml without the two settings gets the defaults.
- Chain lightning only locks on ships, never on missiles or a point in space: `Tag_PD` and `TruePD` are cleared
  when the weapon loads, with a warning in the log.
- It deals plain damage only: `TractorDamage`, `SiphonDamage`, `PowerDamage`, `TroopDamageChance`,
  `RepulsionDamage` and `EMPDamage` are cleared when it loads, with a warning, as a strike would apply them once
  rather than every moment as a normal beam does (and beams never apply EMP). A `BeamDuration` in the file is
  replaced by the shot's time, with a warning. A negative `DamageAmount` (repair) does nothing: the bolt locks on
  enemies only, and its strikes neither harm nor heal them.
