---
name: module-architecture
description: Prove repository ownership, module ownership, assembly boundaries, edit-marker rules, extension points, and test placement.
---

# module-architecture

## Когда применять

Use when a change crosses ownership, inherited paths, assemblies, project references, resource roots, modules, tests, or engine boundaries.

## До изменения

Verify repository identity/remotes/branch only for ownership, inherited-path, synchronization, automation, project-reference, or module-boundary changes. Determine the owner from the target project/resource path, `Modules/CATALOG.md`, applicable owner guide, and actual declarations. Identify caller/target assemblies, accessibility, reference direction, existing infrastructure, and applicable marker boundary.

## Правила и границы

- Choose the destination through the [owner-local placement table](../../rules/architecture-and-ownership.md#owner-local-paths), including same-assembly partials and infrastructure exceptions; choose markers afterwards.
- The direct sync trajectory is Arcane Station. Existing Arcane, Trauma and vanilla files take minimal Open-Space edits; untouched upstream markers survive. Local resources use `_OpenSpace`. Do not invent an assembly or a comment format.
- Classify inherited paths with `.agents/rules/fork-trajectory-priority.md` and use `CONTRIBUTING.md` for Open-Space ownership/contributor conventions before selecting a sync-sensitive destination.
- Choose Common for contracts below gameplay Shared, Shared for replicated/prediction-safe contracts, Server for authority/hidden state, Client for presentation/UI, and Resources for data. Do not choose a layer to bypass access.
- Verify target/caller assemblies, access modifiers, and reference direction. Never add base-to-module or Shared-to-Client/Server references, or a module-to-module reference merely to compile.
- When a member is inaccessible, find the smallest public extension point or stop with the boundary. Do not use reflection or copy private implementation.
- Reuse existing projects, owner tests, fixtures, CI steps, manifests where applicable, managers, systems, events, services, and resource roots before creating infrastructure.

### Source ledger

Claim: The four existing root `Content.Arcane.*` assemblies and `_Arcane` resource directories are upstream. `Modules/Arcane/` provides guidance; `Content.Tests` and `Content.IntegrationTests` are existing test infrastructure. No local runtime assembly is registered.
Source: Root `AGENTS.md`, `Modules/CATALOG.md`, current project/resource tree, and current test project files.
Source type: Open-Space checkout and policy
Checked against branch: `32d403e564`
Volatility: branch-bound
Recheck trigger: Changing project layout, module catalog, resource roots, or test project ownership.

### Minimal examples

Correct: choose Server for hidden authority and Client for presentation. Prohibited: add a reference to bypass access. Stop: report an inaccessible member and required public extension point.

## Выбор подхода

Prefer an local Open-Space path for Open-Space-only behavior. For a sync-trajectory change, use the smallest inherited path and marker-correct block. Build/test only the existing owner project (`Content.Tests` or `Content.IntegrationTests` when it owns coverage), never assume a separate Open-Space integration project exists.

## Антипаттерны

- Do not inspect repository identity for a routine owner-local edit, or create a reference solely to reach inaccessible code.
- Do not add redundant markers to owner-local paths, foreign markers to Open-Space work, or broad formatting cleanup to inherited files.
- Do not create a parallel project/service/test fixture when the owner already covers it.

## Проверка

Confirm owner path, marker placement where applicable, assembly direction/access, existing test owner, and final changed paths. Use the [testing matrix](../testing/references/testing-matrix.md) for changed assembly/load boundaries; a successful compile alone does not establish sandbox compatibility.

## References

- [Dependency direction](references/dependency-direction.md): Read this when selecting an assembly, adding a project reference, or evaluating a cross-layer dependency.
- [Repository map](references/repository-map.md): Read this when locating an owner, runtime project, resource root, test project, or engine boundary.
