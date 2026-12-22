
Determine the canonical repository, owner tag, real owner, assembly, and dependency direction before choosing a path.

## Repository ownership evidence

VERIFY:

1. repository remotes and branch when changing inherited files, ownership, project references, synchronization, or automation
2. current target branch when that branch affects the requested change
3. existing repository edit markers
4. owner module and owner underscore directories
5. nearest implementation in the narrowest relevant project or resource root
6. owning project files and resource roots; read `module.yml` only when the owner actually has one
7. caller and target assemblies
8. existing tests and extension points

Do not infer ownership from a filename or namespace alone.

## Owner-local paths

Choose ownership before marker syntax:

| Material | Destination |
| --- | --- |
| Independent Open-Space runtime feature | Use a registered local assembly for its Common/Shared/Server/Client layer. Use the registered `Content.OpenSpace.Shared`, `Content.OpenSpace.Server` and `Content.OpenSpace.Client` projects; agree on the boundary before introducing another local assembly. Do not silently use an Arcane assembly instead. |
| Open-Space resource | Use a leaf named `_OpenSpace` in the established resource tree (for example prototypes, textures, audio, maps, or under the locale's culture). Create that leaf when first needed. |
| Partial or contract constrained by assembly/private access | `_OpenSpace` in the existing owning base project, preserving the namespace and typed API. Show why the code cannot cross the boundary. |
| Local test or database migration | `_OpenSpace` in existing test or migration infrastructure; preserve migration IDs/provider. |
| Necessary integration with existing code/data | Make a minimal marked change in the inherited file, including shared `Resources/migration.yml`. |

Local files need no ownership markers; do not wrap an entirely new file, even when an assembly boundary requires a small integration hook. A generated partial alone is not evidence that an independent feature belongs in a base or foreign assembly.

The four `Content.Arcane.*` projects and `Resources/**/_Arcane/**` are inherited from the direct upstream, Arcane Station. `Modules/Arcane/` is documentation for that layer, not a runtime destination. Keep upstream attribution and unchanged markers intact. Treat Trauma, Goobstation, Lavaland, Medical, Factory and vanilla paths as inherited as well.

Existing files inherited from an upstream repository and located outside owner-local paths receive the current repository marker around the smallest changed block under `.agents/rules/open-space-edit-markers.md` when the format supports safe comments. Otherwise, stop before editing and report the format limitation; do not corrupt the file or silently leave an unmarked change. An intention to upstream a change does not exempt it from the current destination's marker policy.

## Dependency rules

Base content MUST NOT depend on a feature module. Module-to-module coupling MUST NOT be added for convenience. Runtime discovery is not a compile-time reference.

Moving a contract to Shared solely to bypass access is forbidden. Shared receives only state and contracts genuinely required by both sides.

## Layer ownership

| Layer | Owns | Keep out |
|---|---|---|
| `Content.Shared` | Replicated state and contracts, shared events, and deterministic behavior required by both sides or prediction | Client controls, persistence, server-only services, hidden or privileged state |
| `Content.Server` | Authoritative validation and mutation, protected outcomes, persistence coordination, and server-only simulation | Window/control code and decisions delegated to client input |
| `Content.Client` | Presentation, XAML controls, local rendering, client input, and prediction-safe feedback | Security decisions, hidden-state calculation, authoritative outcomes |

Put code in the narrowest layer that owns its dependencies, following the placement table above for coupled partials. Base projects own reusable base behavior; a namespace or project reference does not change these responsibilities.

For UI, keep XAML focused on layout and code-behind focused on view state and translating control events into intent. A BUI or EUI adapter owns the UI lifecycle, state binding, and message transport. Shared owns only the serializable contract needed across the boundary; it does not own the window or the authority decision.

## Access rules

A module is a separate assembly even when namespaces match.

- `partial` cannot join declarations across assemblies
- extension methods cannot read private state
- inheritance cannot bypass `private`
- `internal` requires the same assembly or explicit friendship
- runtime patching is not a normal extension point

If required behavior depends on inaccessible state, STOP and report the exact declaration, modifier, involved assemblies, and smallest reusable hook.

## Infrastructure ownership

Before creating a project, manager, fixture, loader, CI step, event bus, or MSBuild target, search for the existing owner.

A feature test belongs in the existing owner test project. Integration-test projects are test infrastructure, not runtime projects; do not add them to a runtime manifest when a repository uses one.
