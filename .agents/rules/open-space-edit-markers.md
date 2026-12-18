# Open-Space edit markers

Mark Open-Space changes to existing inherited files so the next upstream sync can distinguish local intent from an incoming change.

First choose the [owner-local destination](architecture-and-ownership.md#owner-local-paths). Edit markers apply only to changed runs inside existing inherited files; never wrap any new file whole-file (even when an assembly boundary requires it outside the local owner layer) or imitate legacy whole-file wrappers in the tree.

## Which form to use

The form depends on whether the lines are new or changed, counted per contiguous run of one change kind and one semantic change, not per file or prototype. Unchanged intervening code/data or an unrelated section boundary ends the run: two separated single-line edits need two inline markers. Never widen a block to include YAML parent context or an unchanged method body.

| Change | Form | Location |
|---|---|---|
| exactly one line added | inline `Open-Space` | trailing on the added line, no `-Start` / `-End` |
| two or more lines added | `Open-Space-Start` / `Open-Space-End` | wraps the added lines |
| exactly one line changed | inline `Open-Space-Edit` | trailing on the changed line |
| two or more lines changed, up to 5 | `Open-Space-Edit-Start` / `Open-Space-Edit-End` | wraps the changed lines |
| more than 5 lines changed | `Open-Space-Edit-Start` / `Open-Space-Edit-End` | wraps the changed lines; keep active code and data active |
| inherited C# block removed | [Deleted C# blocks](#deleted-c-blocks) | retain disabled only when there is no replacement at that site |

The single-line case is the common one, because most changes touch one line. A single added line gets a bare trailing `Open-Space`, never `Open-Space-Start`:

```yaml
# one added line
  - SpeedLeftLeg # Open-Space
```

```csharp
// one added line
private readonly int[] _cache = new int[16]; // Open-Space
```

For two or more lines in one run, the block form is required. Do not use inline markers for each line of a multi-line change, and do not open a `-Start` / `-End` pair around one line.

`-Start` / `-End` are never trailing markers. A single added line is marked `Open-Space`; `Open-Space-Start` only appears as the opening half of a pair.

Added and modified never share a marker. A block that contains both a new line and a changed line is two blocks.

## Marker syntax as it exists

```
C#:    // Open-Space
C#:    // Open-Space-Edit: <old> > <new>
YAML:  # Open-Space
YAML:  # Open-Space-Edit: <old> > <new>
YAML:  # Open-Space-Start
YAML:  # Open-Space-Start: <reason>
YAML:  # Open-Space-End
YAML:  # Open-Space-Edit-Start
YAML:  # Open-Space-Edit-Start: <reason>
YAML:  # Open-Space-Edit-End
```

Inline `Open-Space` and inline `Open-Space-Edit` mark exactly one line, trailing on that line. Two or more lines in one run require a `-Start` / `-End` pair. A bare `-Start` never appears as a trailing marker.

Either `-Start` takes an optional `<reason>` suffix, and it means the same thing in both: why this block exists, for a reader who cannot tell from the lines alone. `# Open-Space-Start: Syndicate` marks a list as Open-Space's. Neither `-End` ever takes a colon. Start natural-language marker explanations with a capital letter; preserve the case of literal values, types and paths such as `true > false` or `void > bool`.

Use the marker form above consistently in C# and YAML: one added line gets a trailing `Open-Space`, multiple added lines get a paired block, one changed line gets a trailing `Open-Space-Edit`, and multiple changed lines get a paired edit block. Inside an existing inherited C# `///` XML-doc block, never append `// Open-Space...` to a `///` line (it leaks into doc text) and never insert `//` markers mid-block (it splits the XML doc): mark only the changed `///` line(s) with XML comments (`<!-- Open-Space -->` or `<!-- Open-Space-Edit: <old> > <new> -->` for one line; `/// <!-- Open-Space-Start -->` / `/// <!-- Open-Space-End -->` or `/// <!-- Open-Space-Edit-Start -->` / `/// <!-- Open-Space-Edit-End -->` for two or more lines; if a line splits an open XML tag such as `<see`, place the XML comment at the nearest valid XML boundary outside that tag without widening the marked span; never put `--` anywhere inside `<!-- ... -->` or end its text with `-`: if `<old>` or `<new>` contains `--`, paraphrase without `--` or use a paired `/// <!-- Open-Space-Edit-Start -->` / `/// <!-- Open-Space-Edit-End -->` block), or wrap the `///` block with `// Open-Space-Edit-Start` / `// Open-Space-Edit-End` only when replacing the entire doc block (never pulling in an unchanged member).

Apply line-count rules only after establishing that the edit is in an existing inherited file; owner-local and new files need no edit markers or whole-file wrappers.

```csharp
// two or more changed lines
// Open-Space-Edit-Start: Preserve map-load ordering
LoadOwnerState();
SubscribeOwnerEvents();
// Open-Space-Edit-End
```

A bare `# Open-Space` is the single-line addition form in YAML.

`# Open-Space-Edit: <old> > <new>` records what Open-Space replaced. During a conflict, use it as provenance and compare base, current, and incoming behavior; it never replaces the semantic resolution process in `.agents/rules/merge-conflict-resolution.md`.

A self-explanatory single-line sound-path replacement may use a bare `# Open-Space-Edit`. Other value changes retain `<old> > <new>`.

Use `// Open-Space: <reason>` for a standalone explanation only when it adds non-obvious context; it does not mark adjacent code.

## Added usings

Keep `global using` directives before all non-global usings. Within each category, collect Open-Space imports into one contiguous group after all inherited imports (including Trauma and Arcane), without blank lines between adjacent directives. Sort our group System-first, then alphabetically; preserve inherited order within each category. One Open-Space import uses trailing `// Open-Space`; two or more share one pair. In owner-local files, sort each category the same way, without markers.

```csharp
// one added using
using System.Collections.Generic; // Open-Space
```

```csharp
using Content.Shared.Atmos;
using Robust.Shared.Map;

// Open-Space-Start
using System.Collections.Generic;
using System.Linq;
// Open-Space-End
```

“Last” means after inherited groups, not unsorted after existing Open-Space imports. Preserve untouched foreign markers. Keep the header/namespace spacing from [C# layout](csharp-writing-conventions.md#file-layout).

## More than five modified lines

The line count changes the marker form, not whether the new behavior is enabled. Wrap changed lines in an `Open-Space-Edit-Start` / `Open-Space-Edit-End` block and leave working code or data active. Add a reason suffix when it helps a future sync understand the change.

For removed C# blocks, follow [Deleted C# blocks](#deleted-c-blocks). For data entries, retain commented text only when disabling those entries is intended, comments are supported, and the old text remains useful. Do not comment out a working replacement to satisfy the marker rule.

```yaml
# Open-Space-Edit-Start
# FloorTileItemGrayConcrete: FloorTileItemConcrete
# FloorTileItemOldConcrete: FloorTileItemConcrete
# FloorTileItemIronsandConcrete: FloorTileItemConcrete
# AsteroidRockBananium: AsteroidRock
# AsteroidRockBananiumCrab: AsteroidRock
# WallSpawnAsteroidBananium: null
# WallSpawnAsteroidBananiumCrab: null
# Open-Space-Edit-End
```

This removal pattern is appropriate only when the commented entries are intentionally disabled. For a live replacement, keep the replacement active inside the marker block and preserve old values in a reason suffix when needed.

## Deleted C# blocks

Keep a removed inherited C# block disabled in place between `/* // Open-Space-Edit-Start` and `*/ // Open-Space-Edit-End` when there is no replacement at that site. If an active replacement occupies that site, use its normal `Open-Space-Edit` form instead of retaining the old block beside it. When the old text contains `*/`, use line comments inside a normal edit pair. Keep replacement code active.

## Merge adjacent markers

Merge markers only within the run defined above. Keep adjacent markers for separate semantic changes or different change kinds separate.

Contiguous merging keeps one hunk instead of several, which means one place for a rebase to conflict rather than several. State it in the report when it materially changes the marker boundary.

### Merge two pairs

```yaml
# Open-Space-Start
itemOne: 1
itemTwo: 2
# Open-Space-End

# Open-Space-Start
itemThree: 3
itemFour: 4
# Open-Space-End
```

becomes

```yaml
# Open-Space-Start
itemOne: 1
itemTwo: 2
itemThree: 3
itemFour: 4
# Open-Space-End
```

Changed lines merge the same way.

```yaml
# Open-Space-Edit-Start
cost: 3000
cooldown: 5
# Open-Space-Edit-End

# Open-Space-Edit-Start
delay: 2
delayPerUnit: 0.5
# Open-Space-Edit-End
```

becomes

```yaml
# Open-Space-Edit-Start
cost: 3000
cooldown: 5
delay: 2
delayPerUnit: 0.5
# Open-Space-Edit-End
```

### Merge contiguous inline markers into one pair

Two adjacent inline markers within one run belong in a single pair rather than marking each line separately.

```yaml
itemOne: 1 # Open-Space
itemTwo: 2 # Open-Space
```

becomes

```yaml
# Open-Space-Start
itemOne: 1
itemTwo: 2
# Open-Space-End
```

```yaml
cost: 3000 # Open-Space-Edit: 1800 > 3000
cooldown: 5 # Open-Space-Edit: 10 > 5
```

becomes

```yaml
# Open-Space-Edit-Start
cost: 3000
cooldown: 5
# Open-Space-Edit-End
```

Note what the merge costs in a rewrite. The inline form records `1800 > 3000` per line, and the block form has nowhere to put those values. When a future sync needs that history, keep an accurate reason suffix; do not invent values.

```yaml
# Open-Space-Edit-Start: Preserve balance rationale from prior single-line edits
cost: 3000
cooldown: 5
# Open-Space-Edit-End
```

### What does not merge

A lone added line wrapped in its own pair.

```yaml example="wrong"
# Open-Space-Start
itemOne: 1
# Open-Space-End
```

One added line is a bare trailing marker, not a block.

```yaml
itemOne: 1 # Open-Space
```

A block and a lone line beside it stay separate when they belong to different semantic changes. If both belong to one run, combine them into one block.

```yaml
# Open-Space-Start
itemOne: 1
itemTwo: 2
# Open-Space-End

itemThree: 3 # Open-Space
```

## Never merge across change kinds

Two pairs of the same kind merge only within one run. Pairs of different kinds never merge.

Merge `Open-Space-Start` into `Open-Space-Start` and `Open-Space-Edit-Start` into `Open-Space-Edit-Start`. Never merge an `Open-Space-Start` block into an `Open-Space-Edit-Start` block, even when they are adjacent. The `-End` marker says which kind of change a reader is looking at, and a merged block cannot say that.

```yaml example="wrong"
# Open-Space-Edit-Start
oldName: oldValue
# Open-Space-Edit-End

# Open-Space-Start
newName: newValue
# Open-Space-End
```

stays two blocks. The rewrite and the addition are separate facts, and the next sync has to resolve them independently.

When reviewing a file, inspect its actual marker boundaries; do not rely on a remembered repository-wide inventory.

## Verification

```powershell
git grep -n "Open-Space-Start\|Open-Space-End\|Open-Space-Edit" -- <path>
```

Check the before/after diff, not only the resulting file. For a replacement that removes entries as well as adds them, anchor the edit block at the replacement site, including the removed portion; do not mark only its surviving additions. Balanced markers alone do not prove correct scope.

Check, per file:

- each block covers only the corresponding contiguous change, including its deletion boundary
- `-Start` and `-End` counts match
- no nested `-Start` inside an open `-Start`
- no `Open-Space-Edit` in `Open-Space-Start` blocks, or the reverse
- no adjacent blocks left unmerged when they belong to one run
- added `using` lines are last in the file's `using` block and marked

An `-Edit-Start` with no matching `-End` is a real defect, not a style question. It means the block runs to end of file and the next sync has no boundary to work with.

Do not repair an unrelated inherited marker defect as a side effect of another task. If a defect is in a file being changed, inspect its current context and fix only what is necessary for the requested change; report unrelated defects separately.

## Foreign markers are upstream markers

`Arcane`, `Trauma`, `Goobstation`, `Goob`, `DeltaV`, `Shitmed`, and `EinsteinEngines` markers are not ours. They record upstream authorship; interpret them from the affected line and its history rather than assuming the marker identifies who authored a later change.

**When an inherited edit needs a marker, use Open-Space, never Arcane, `Trauma - `, `<Trauma>`, or another upstream marker.** Owner-local work and whole new files remain exempt.

A Trauma marker records upstream provenance. When we change that line, the line becomes ours and the marker becomes `Open-Space-Edit`, recording what we replaced:

```yaml
# before, upstream
cost: 3000 # Trauma - was 1800, its useless for mining
# after, ours
cost: 6000 # Open-Space-Edit: 3000 > 6000
```

That is a legitimate rewrite of an upstream marker, and it is required rather than forbidden: leaving `Trauma - ` on a line we authored claims someone else's authorship for our change and hides our divergence from the next sync.

So the asymmetry runs the other way from the usual ownership reflex:

- a line we did not touch keeps its upstream marker, untouched
- a line we touched carries an Open-Space marker, replacing whatever was there
- one added line carries a trailing bare `Open-Space`, never `Open-Space-Start`
- several added lines are wrapped in `Open-Space-Start` / `Open-Space-End`
- one changed line follows [Marker syntax](#marker-syntax-as-it-exists), including its sound-path exception
- several changed lines are wrapped in `Open-Space-Edit-Start` / `Open-Space-Edit-End`
- never put a bare `-Start` or `-End` on a line rather than wrapping a pair
- do not rewrite upstream markers on lines we are not changing, and do not convert them in bulk as a side effect of unrelated work

Trauma uses a different vocabulary: `// Trauma - reason` for a single line, `// <Trauma>` / `// </Trauma>` for a block, `/* Trauma` ... `*/` for removing a section. Reproducing any of them on our own change is wrong even though the syntax is valid and appears thousands of times in the tree.

Placement differs by owner and file. Preserve upstream placement on untouched content; place Open-Space additions according to the file structure and the rules in this document. Do not copy another fork's ordering convention as an Open-Space requirement.

## Marking inside upstream files

Existing `Content.Arcane.*` files and `Resources/**/_Arcane/**` come from our direct upstream, Arcane Station. Keep existing Arcane inline markers and pairs on untouched lines. An inherited line changed by Open-Space uses the appropriate Open-Space edit form; never retag the rest of the upstream block.

`Content.Trauma.*`, `Resources/**/_Trauma/**`, and `*.Trauma.cs` partials are not exempt. They are Trauma-owned upstream surface, so an unmarked Open-Space change in them is indistinguishable from a Trauma change and gets reverted.

Mark Open-Space changes in inherited Trauma files with Open-Space markers:

```csharp
// Content.Trauma.Server/Heretic/Systems/PathSpecific/AristocratSystem.cs
private static readonly EntProtoId IceWallPrototype = "WallRockSnow"; // Open-Space-Edit: WallIce > WallRockSnow
```

```yaml
# Resources/Prototypes/_Trauma/Catalog/selectable_sets.yml
# Open-Space-Start: Syndicate
```

```yaml
# Resources/Prototypes/_Trauma/Research/robotics.yml
# Open-Space-Start
  - SpeedLeftLeg
  - SpeedRightLeg
# Open-Space-End
```

Open-Space-owned paths from the [placement table](architecture-and-ownership.md#owner-local-paths) need no ownership markers, including runtime and infrastructure `_OpenSpace` directories.

An `Open-Space-Start` block inside a `_Trauma` file means these entries are Open-Space's, not Trauma's. That is exactly the information a sync needs.

## Never do this

- add ownership markers inside an owner-local path, wrap any new file whole-file, or imitate legacy whole-file wrappers from neighboring files
- mark our own change with `Trauma - `, `<Trauma>`, or `/* Trauma`, whatever the surrounding file uses
- leave an Open-Space-authored edit to an existing inherited Arcane, Trauma, or vanilla file unmarked
- keep an upstream marker on a line we changed. Replacing `Trauma - ` with `Open-Space-Edit: <upstream value> > <our value>` is the correct result, not an unauthorized conversion
- rewrite upstream markers on lines we are not changing, and never convert them in bulk as a side effect of unrelated work
- mark a line that is not actually changed
- silently repair or normalize a marker in an inherited file as part of unrelated work
- change an `SPDX` line as incidental marker cleanup; the exact-request exception is defined in root `AGENTS.md`
- leave an unbalanced `-Start` / `-End`
- use an Open-Space marker to claim a change authored by another fork

Marking a divergence is not an excuse to edit a file. Before marking, check whether the change belongs in an Open-Space-owned path at all: `.agents/rules/fork-trajectory-priority.md`.
