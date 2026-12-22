# Repository Agent Guidance

## Default scope

Work only within the smallest scope required by the current task.

Use paths, symbols, projects, modules, prototypes, locale keys, resources, and errors explicitly named by the user as the initial scope.

Do not inspect, inventory, summarize, or recursively enumerate the whole repository before starting work.

Do not read every `AGENTS.md`, `.agents/rules` file, skill, catalog, or scenario file for routine work. If the user explicitly requests an audit of agent instructions, inspect the instruction set needed to complete that audit.

Do not read every entry in `.agents/CATALOG.md` or `.agents/SCENARIOS.md` for routine work. Consult relevant entries for task routing; inspect the wider index only when the user explicitly requests an audit of agent instructions.

Do not inspect unrelated modules, forks, upstream repositories, projects, resources, localization trees, tests, or workflows.

## Instruction selection

Use instructions in this order:

1. System and developer instructions, then the user's current request.
2. This root `AGENTS.md` and the nearest `AGENTS.md` files applying to the paths being changed.
3. The applicable repository rules in `.agents/rules` and `CONTRIBUTING.md`.
4. Only the skills routed by `.agents/CATALOG.md` for the changed surfaces.

More specific instructions add detail to general instructions. Keep explicit task exclusions and access boundaries. Start with targeted discovery and the smallest meaningful verification; expand only for a concrete missing dependency, uncovered risk, or required gate, and explain why the additional scope is necessary. For equal-priority instructions, apply the one specific to the requested paths and task. If equally applicable instructions remain incompatible, report the conflict and ask for a decision before the affected action; continue independent authorized work rather than silently overriding a boundary.

Read the matching scenario when a task crosses layers, changes ownership or build structure, or needs a workflow beyond a routine owner-local change. For routine work, select the smallest set of directly applicable rules and skills. Cross-layer work can require several skills; do not omit a required one just to meet a fixed count.

When expanding the instruction scope, state which concrete changed surface requires it.

## Skill routing

Select skills from the actual requested change, not from hypothetical side effects. `.agents/CATALOG.md` is the canonical skill-routing index; consult only the entries relevant to changed surfaces, then read only those skills. A task spanning layers may require multiple skills.

For work in any root `Content.*` project, use `Modules/CATALOG.md` to find its owner and project guide, then read that linked guide when its source area is relevant. Those guides are stored under `Modules/` for organization and are not discovered automatically as the nearest `AGENTS.md` for root project files. Runtime projects remain at the repository root; use their project references and existing owner guidance rather than expecting a `module.yml` under `Modules/`.

This is [Open-Space](https://github.com/Russian-Colonial-Marines/open-space). The working fork is `cryals/open-space`; our immediate sync source is `ArcaneSS14/arcane-new`. TraumaStation, QuietToolbox, Goobstation and vanilla SS14 are upstream of that layer. Verify the actual remotes before a sync. See `CONTRIBUTING.md` and `.agents/rules/fork-trajectory-priority.md`.

## Targeted discovery

Search for exact symbols, paths, prototype IDs, locale keys, resource paths, errors, or directly related types.

Search commands must use the narrowest practical directory or pathspec.

Preferred examples:

```sh
git grep -n "TileVariantNormalizationSystem" -- Content.Arcane.Server/Maps
git grep -n "exact-locale-key" -- Resources/Locale
git grep -n "PrototypeId" -- Resources/Prototypes
find Content.Arcane.Server/Maps -maxdepth 1 -type f
dotnet build Content.Arcane.Server/Content.Arcane.Server.csproj --no-restore
```

Do not begin with unrestricted commands such as:

```sh
find . -type f
git grep -n "generic-term"
rg "generic-term" .
dotnet build SpaceStation14.slnx
dotnet test
```

An unrestricted repository-wide search is allowed only when:

* the user explicitly requests repository-wide analysis
* the exact owner cannot be found through targeted searches
* a public compatibility surface is being renamed
* the task explicitly requires finding every reference

Stop expanding once enough evidence exists to implement the requested change.

## Repository identity

Do not perform a full repository identity audit for every task.

Open-Space syncs directly from [Arcane Station](https://github.com/ArcaneSS14/arcane-new). Its four root `Content.Arcane.*` assemblies and `Resources/**/_Arcane/**` are inherited, not local destinations. Base `Content.*` and `Content.Trauma.*` are inherited too. Local runtime projects `Content.OpenSpace.Shared`, `Content.OpenSpace.Server` and `Content.OpenSpace.Client` are registered in `SpaceStation14.slnx`. Use `Resources/**/_OpenSpace/**` for new local assets; for code, follow the [placement table](.agents/rules/architecture-and-ownership.md#owner-local-paths).

Run repository, remote, upstream, owner-tag, and edit-marker discovery only when the task changes:

* an inherited file outside owner-local paths
* module or project ownership
* project references
* upstream synchronization
* edit markers
* repository automation

When required, use targeted identity checks:

```powershell
git rev-parse --show-toplevel
git branch --show-current
git remote -v
git log -1 --oneline
```

Do not scan every source file for edit markers unless an inherited file is actually being changed.

## Evidence before changes

Do not invent APIs, symbols, events, types, paths, prototype IDs, locale keys, resources, projects, or framework behavior.

Verify declarations only for symbols that the implementation will actually call or modify.

For a non-local symbol, verify the declaration, accessibility, namespace, owning project, caller project, and required project reference.

Do not inspect unrelated assemblies or dependency graphs after the required access has already been proven.

If required state is inaccessible and no supported extension point exists, stop and report the concrete declaration and access boundary. Do not use reflection or copy private implementation logic.

## Engine access

Do not modify anything inside `RobustToolbox/`, run commands inside the engine, move the submodule pointer, or treat engine internals as an implementation option unless the user explicitly asked for an engine change in their current request.

When content cannot reach something the engine owns, implement the smallest legitimate content-side extension point, or STOP and report the declaration, its access modifier, the involved assemblies, and the engine boundary that would need crossing. Then wait for the user. Propose the engine change; do not begin it.

Reading the engine to verify a signature is allowed and is not an engine change. Read-only validators that CI runs against content are allowed as well. Full rules: `.agents/rules/engine-boundaries.md`.

## Ownership and edit markers

This section is always in context for Codex and OpenCode. The canonical text is `.agents/rules/open-space-edit-markers.md`, `.agents/rules/fork-trajectory-priority.md`, and `.agents/rules/merge-conflict-resolution.md`.

The direct upstream is Arcane Station. A local change to an existing Arcane, Trauma, other fork or vanilla file is an inherited edit.

Our changes to existing inherited files carry Open-Space markers only:

* one added line: trailing `// Open-Space` or `# Open-Space`, no `-Start` / `-End`
* two or more added lines: `// Open-Space-Start` / `// Open-Space-End`, `# Open-Space-Start` / `# Open-Space-End`
* one changed line: trailing `// Open-Space-Edit: <old> > <new>` or `# Open-Space-Edit: <old> > <new>`; see the [sound-path and C# `///` XML-doc rules](.agents/rules/open-space-edit-markers.md#marker-syntax-as-it-exists)
* two or more changed lines: `// Open-Space-Edit-Start` / `// Open-Space-Edit-End`, `# Open-Space-Edit-Start` / `# Open-Space-Edit-End`
* inherited C# `///` XML-doc lines: never append `// Open-Space...` or split `///` with `//`; use XML comments under [Marker syntax](.agents/rules/open-space-edit-markers.md#marker-syntax-as-it-exists)
* over 5 changed lines: keep the active change inside an `Open-Space-Edit` block; handle removals under [the marker rule](.agents/rules/open-space-edit-markers.md#more-than-five-modified-lines)
* removed inherited C# blocks: follow [deletion handling](.agents/rules/open-space-edit-markers.md#deleted-c-blocks)
* merge only contiguous Open-Space blocks of the same kind into one pair; never bridge unchanged or unrelated content, or merge an `Open-Space-Start` block into an `Open-Space-Edit-Start` block
* in inherited files, Open-Space imports form one sorted final group under [Added usings](.agents/rules/open-space-edit-markers.md#added-usings); preserve inherited groups
* never put a bare `-Start` or `-End` on a line instead of a pair

Never write `Arcane`, `Trauma - `, `<Trauma>`, `Goobstation-`, `/* Trauma`, or any other fork's marker on our own change, whatever the surrounding file uses.

Choose ownership before markers using the [placement table](.agents/rules/architecture-and-ownership.md#owner-local-paths). Owner-local paths (including `_OpenSpace` code, test, migration, and resource directories) take no markers; never wrap any new file whole-file in `Open-Space-Start` / `Open-Space-End` or copy legacy whole-file wrappers.

Open-Space edits to existing inherited files inside `Content.Arcane.*`, `Resources/**/_Arcane/**`, `Content.Trauma.*`, `Resources/**/_Trauma/**`, `*.Trauma.cs`, `Content.Medical.*`, `Resources/**/_Shitmed/**`, and vanilla root paths (outside `_OpenSpace`) require an Open-Space marker when the file format supports comments. If a valid marker cannot be represented, stop before editing and report the limitation rather than corrupting the file or silently leaving an unmarked change.

Editing an inherited file is allowed and often correct. Keep it cheap to reconcile:

1. append to the end of a list rather than inserting into sorted position
2. gather contiguous additions in one file into a single block where practical; never bridge unchanged or unrelated content to do so
3. prefer additive over destructive; achieve removals through a partial or `!Remove`
4. do not reformat, reorder, re-alphabetize, or tidy neighbouring lines
5. keep the hunk contiguous
6. record changed values using the [marker syntax](.agents/rules/open-space-edit-markers.md#marker-syntax-as-it-exists)

Changing a line that carries an upstream marker makes that line ours, so the marker becomes `Open-Space-Edit`. Leave upstream markers on lines we did not touch alone, and never convert them in bulk.

For independent local behavior, select an Open-Space-owned destination under the placement table. Do not treat upstream Arcane assemblies or resource roots as a shortcut. Keep unavoidable integrations minimal, marked, and consistent with inherited contracts.

When a sync conflict must be resolved, compare base, current, incoming, and both sides' confirmed intent before merging semantically. An Open-Space marker records provenance, not an automatic winner: place it only on a line Open-Space wrote in the resolution, and preserve an unchanged incoming line's own marker. Escalate an ambiguous map, sprite, or other owner-sensitive conflict. Never blanket-resolve with `git checkout --ours/--theirs`, `-X ours`, or `-X theirs`, and never `git add -u` a path you did not read.

Never add, edit, remove, reorder, normalize, copy, or generate a line containing `SPDX-` in game code, resources, or configuration unless the user's current request provides the exact SPDX change. Agent instruction files under `.agents/`, `.claude/`, `.cursor/`, and `.codex/` carry no SPDX headers.

Determine marker requirements only for files that will actually be modified.

Do not scan or classify unrelated files.

## Localization

For changed localization entries, `en-US` is the structural source of truth.

By default, make localization changes in `en-US` only. Add, edit, move, reorder, or remove `ru-RU` entries only when the user explicitly requests Russian localization. Do not create or update Russian counterparts as an automatic consequence of an English structural change.

When Russian localization is explicitly requested, use natural wording and do not use `THE(...)` or equivalent English grammar wrappers. Preserve existing Russian entries during English-only work.

Compare only the affected locale files and directly referenced keys. Do not enumerate the complete locale tree for a local correction.

## Implementation

Inspect the current implementation and nearby files before introducing a new abstraction.

Prefer the existing owner, system, component, prototype file, resource directory, locale file, test project, and extension point.

Do not create parallel managers, helpers, projects, fixtures, CI steps, resource hierarchies, or locale files when an existing owner already covers the requested behavior.

Validate client-originated requests on the server when the task crosses a trust boundary.

Keep compatibility-sensitive identifiers stable unless the user explicitly requests their migration.

## Verification

Use the smallest verification set covering the files actually changed.

Do not automatically run:

* `git submodule update --init --recursive`
* `dotnet restore`
* a full solution build
* all unit tests
* all integration tests
* both Debug and Release builds
* every linter
* every packaging check

For a local C# change, build the directly affected project.

For a test change, run the directly affected test project or filtered test.

For localization or prototype changes, run only the relevant validation when such a targeted command exists.

For documentation or agent-instruction changes, use `git diff --check`, `git diff --stat`, and final diff only unless executable behavior changed. When routing, links, or paths change, also validate the affected links and paths.

Always run:

```powershell
git diff --check
git diff --stat
```

Inspect the final diff for the files changed by the task.

Run full repository verification when explicitly requested, required by the applicable delivery gate, or needed to cover a concrete risk that targeted checks cannot address. Explain that risk before broadening; full verification is not the default for a local change and must not override an explicit task exclusion.

Do not include large successful build or test logs in model context. Preserve the command result and inspect only relevant warnings or failures.

When a command fails, narrow the output to the first actionable errors before further analysis.

## Delivery

Before reporting completion, verify only the surfaces touched by the task:

* changed files belong to the requested scope
* used symbols exist and are accessible
* requested localization files were updated
* no unrelated files were modified
* claimed verification commands actually ran
* the final diff matches the requested outcome

Do not claim checks that were not run.

Do not rewrite published history, discard user changes, remove untracked files, or perform destructive cleanup without explicit approval.
