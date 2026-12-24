# StarDrive review checklist

Rules every change to this codebase is held to, collected from past reviews. Both review skills
(`self-review-before-commit`, `full-pr-review`) hand this file to their review agents: check each
item that applies to the diff and report a broken one as a finding.

## Threads

The UI thread draws and handles input; the sim thread runs the universe. They run at the same
time.

- UI code (`Draw`, `HandleInput`, screen and UI element `Update`) that reads a list the sim thread
  changes in place - `fleet.Ships`, a planet's buildings - must survive the list changing
  mid-read. Read it once per frame. Never walk it twice and assume both passes saw the same
  ships, and never look up a key from one pass in a map built by another.
- UI code that changes game state goes through `UniverseScreen.RunOnSimThread`.
- While a screen that is not a popup (`IsPopup` false) covers the universe, the universe stops
  drawing and the sim thread waits, so work queued with `RunOnSimThread` does not run until that
  screen closes. A fix that relies on queued work running while a screen is open must say which
  kind of screen it is.
- Sim-thread code does not touch UI objects (`ScrollList` entries, UI elements). Set a flag and
  let the UI thread act on it in its own `Update`, or queue the work with the screen's
  `RunOnNextFrame` (it runs only while that screen is visible).
- An object the draw thread may be iterating over is not removed from the sim thread mid-frame:
  mark it dead and let the owning thread remove it in its own tick. No locks or concurrent
  collections without asking the maintainers first.

## Before the fix

- Confirm the bug's premise in the code before changing anything: trace the path that produces
  the symptom. A fix for a cause that isn't there adds risk and fixes nothing.
- Read every caller of every method whose behaviour changes.
- Look for the same bug next door. A component rebuilt on load usually sits next to another one
  rebuilt the same way.

## Code

- No comments that explain the change, the review or a fork's history. The reasoning goes in the
  commit message and the PR. Match the sparse comment style of the surrounding code.
- Loops and LINQ follow "LINQ and loops" below; per-frame cost follows "Performance".
- `Range` is aliased to `SDGraphics.Range` in the project files, so `System.Range` slice syntax
  (`x[..n]`) is off-convention.
- Every project (`StarDrive.csproj`, `SDUtils`, `SDGraphics`, `UnitTests/SDUnitTests.csproj`)
  lists its files explicitly: a new `.cs` file needs a `<Compile Include="..." />` entry in its
  project.
- No line-ending churn: `git diff --stat` counts only the lines actually changed.

## LINQ and loops

The codebase has its own collection helpers, indexed loops with no enumerator:
`SDUtils/CollectionExt.cs`, `SDUtils/CollectionFilter.cs` and the
`Ship_Game/ExtensionMethods/Collection*.cs` files (`Any`, `Count`, `Sum`, `Min`, `Max`, `FindMin`,
`FindMax`, `FindMinFiltered`, `FindMaxFiltered`, `Filter`, `Select`, `Find`, `IndexOf`,
`ContainsRef`, `FindClosestTo`), and `Array<T>`'s own methods (`Any`, `Find`, `Filter`,
`FirstIndexOf`, `RemoveAll`).

- Game code does not use `System.Linq`: `Where`, `First`/`FirstOrDefault`, `OrderBy`, `ToList`,
  `ToArray`, or `Any`, `Sum` and `Select` on a plain `IEnumerable<T>`. Each call allocates an
  enumerator and calls a delegate per item. Use a helper above or a `for` loop. LINQ is fine in
  tests, tools and code that runs once at load.
- A call that reads like LINQ may already be a helper. On a `T[]`, an `Array<T>` or an
  `IReadOnlyList<T>`, C# picks the helper's more specific overload over `System.Linq`, even in a
  file with `using System.Linq`. Check which method a call binds to before calling it LINQ:
  `.Sum(x => ...)` on an array is already an indexed loop.
- `foreach` over an `Array<T>` or a `T[]` allocates nothing. `foreach` over an interface
  (`IEnumerable<T>`, `IReadOnlyList<T>`, `ICollection<T>`) boxes its enumerator, so per-frame code
  loops over those with `for`.
- A `for` loop that does exactly what a helper does (any match, a count, a sum, the item with the
  highest or lowest value, a filtered copy) should become the helper, as long as that costs
  nothing:
  - the lambda captures nothing: no local, parameter or `this`. The compiler then keeps one
    delegate for good, while a capturing lambda allocates a closure and a delegate on every call.
    A capturing lambda is fine where the code runs at most once per click, per turn or at load;
  - and the loop is not an inner loop over many objects (ships, modules, projectiles, troops)
    that runs every frame or tick. There, the helper's delegate call per item costs more than
    the loop's own test, so the `for` loop stays.
  Leave a loop that does more than the helper: two results in one pass, side effects, use of the
  index, or an early exit the helper lacks. Report such a change as a nit, never a blocker.

## Performance

Code that runs every frame or every sim tick is a suspect in any change. A small cost there is paid
sixty times a second, and once per ship, module or projectile in a battle of thousands.

- What runs that often:
  - UI thread, every frame: `Draw`, `HandleInput` and `Update` of each open screen (`GameScreen`)
    and of its UI elements (`UIElementV2`), and everything they call.
  - Sim thread, every tick: `UniverseScreen.SingleSimulationStep` and everything under it:
    `UniverseObjectManager.Update` (every ship, projectile and beam), `Ship.Update`,
    `ShipAI.Update`, `Weapon.Update`, `Fleet.Update`, and `Planet.Update` with its
    `TroopManager.Update`. Turn-level work (`ProcessTurnEmpires`, `EndOfTurnUpdate`) runs less
    often, but once per empire, planet or ship.
- Trace every added or changed method up to one of those entry points. Say how often it runs and
  about how many times in a large late game. Code that runs once (at load, on a click, when a
  screen opens) is not a finding.
- On those paths, look for:
  - allocations: `new` arrays and lists, building strings (`+`, `$"..."`, `string.Format`,
    `ToString()`), LINQ and capturing lambdas (see "LINQ and loops"), boxing a struct, `params`
    arrays;
  - work that grows with the square of a count, such as a loop over ships inside a loop over
    ships. Use the spatial `FindNearby` queries or a map;
  - the same answer worked out again every frame: text measured or wrapped
    (`Font.MeasureString`, `Font.ParseText`), layout redone (`PerformLayout`), resources looked
    up by name, lists sorted, textures loaded. Work it out when its inputs change and keep it;
    keep a value that depends on the empire per empire;
  - draw cost: an extra `SpriteBatch` Begin/End pair or render target switch per object, or one
    draw call per item where one call would do;
  - locks, waits, file IO or logging.
- Check that the change didn't move work from a rare path to a frequent one, such as a lookup
  that ran once at load and now runs in `Draw`.
- A blocker is a new allocation or square-of-count loop on a per-tick or per-object path, or
  noticeable work added to every frame. A fixed small cost on one screen's frame is a nit. When
  unsure of the size, say what to measure rather than guess.

## Saves

- A new `[StarData]` field whose "unset" value is not the type's zero needs
  `[StarData(DefaultValue = X)]` as well as the initializer. The writer skips values equal to the
  declared default, never the initializer.
- An existing field that loses a 0 needs `[StarData(NoDefaults = true)]`, not `DefaultValue`. The
  reader fills a skipped field from the current `DefaultValue`, so adding one changes how old
  saves load.
- Anything rebuilt on load (`OnDeserialized`, `Ship.InitializeStatus` with `fromSave`) must carry
  over the state the save just loaded into the object it replaces.
- Adding or removing a `[StarData]` field does not need a `SaveGameVersion` bump. A change that
  stops older saves loading does: each patch publishes the number it writes, and the game warns
  players before they take a patch that raises it. Ask before bumping it.
- Fields are matched by name, so renaming one loads old saves with the initializer instead of
  the saved value. Deleting a `[StarDataType]` type that old saves still hold in a collection
  makes those saves fail to load. Ask before doing either.

## Player-facing text and the in-game Codex

- Player-facing text lives in `game/Content/GameText.yaml`, never as a hardcoded English string.
  `LocalizedText` converts from `string` implicitly, so a hardcoded string compiles and then
  never gets translated.
- New UI tokens take free ids in 4000-8000, never 18000-20000. Check `GameText.yaml`, the
  `GameText` enum and every `game/Mods/*/GameText.yaml` for ids in use. Put the yaml block and
  its enum member next to their id neighbours; `GameText.cs` says it is generated, but add the
  member by hand rather than regenerating the file.
- In-game Codex text is different: its tokens use ids 100000 and up and are named from the
  entry's UID, with no enum member (see the header of `game/Content/Codex.yaml`).
- The in-game Codex describes the rules the code uses. Grep `GameText.yaml` for the
  changed mechanic's words and numbers: Codex entries are the `Codex*` tokens there, and
  tooltips are ordinary tokens there too (`game/Content/CodexHooks.yaml` only maps tooltips to
  entries). An entry or tooltip that now describes the old rule is a blocker and is fixed in the
  same change.
- The Codex describes what the player's own buttons and actions do. It does not reveal the AI's
  decision rules, such as which offers it turns down and what a refused offer costs you: that
  spoils the game, so a change like that needs no Codex text.
- Codex entries are written for a player, not as a spec. Keep paragraphs short under more gold
  `<color=Caption>` headings, and give a subject that grows large its own entry. A number stays
  where it helps the player decide, such as the repair priorities; exact formulas, such as how
  a missile's lock-on chance is worked out, are left out.

## Mods

- Content changes and "nothing uses this" claims cover the mods too: every folder under
  `game/Mods`. Only `ExampleMod` is in this repo; Combined Arms and Star Trek each have their own
  repository, so check them if you have them installed and say so in the PR if you don't.

## Tests

- The change builds and the unit tests pass: `dotnet build UnitTests/SDUnitTests.csproj`, then
  `dotnet test UnitTests/SDUnitTests.csproj --no-build`. Build the branch as it will merge, on
  top of the current fixes branch, not only on the tree you forked from.
- A new test must fail without the fix: revert the fix, watch the test fail, restore it. A test
  that passes both ways is not coverage.
- The float `AssertEqual` overload takes the tolerance first:
  `AssertEqual(tolerance, expected, actual, message)`.

## Commit message and PR

- The commit message and PR body describe what the code does now and how it was tested. Nothing
  left over from an earlier draft ("not built yet").
- Community PRs target the current `jupiter-1.60/fixes_NN` branch, not `main`, and the PR body
  links the issue ("Fixes #N").
