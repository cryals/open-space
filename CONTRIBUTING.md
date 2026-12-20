# Open-Space contribution guidelines

[Open-Space](https://github.com/Russian-Colonial-Marines/open-space) syncs from [Arcane Station](https://github.com/ArcaneSS14/arcane-new), which inherits from TraumaStation and SS14. Read [AGENTS.md](AGENTS.md), the relevant scoped guide and the matching workflow in `.agents/SCENARIOS.md`. `.agents/CATALOG.md` routes task-specific skills.

## Contribution basics

- Keep changes focused and explain the player-visible or maintenance reason for them.
- For behavior fixes, add or extend a focused test that captures the expected result when the owning test project can cover it.
- Before opening or updating a pull request, review the diff and run checks that cover the changed behavior. Record exact commands and results in the work/review record; include them in the PR description only when its template requires them.
- Include screenshots or a short video for meaningful visual or UI changes when they help reviewers.
- Address review feedback, then rerun the relevant checks before requesting review again.
- Add a changelog only for changes players or server operators should notice. See the format below.

## Pull requests

Use a short English title identifying the change, with the applicable type prefix, and a concise Russian description of the resulting behavior. Follow the [PR template](.github/PULL_REQUEST_TEMPLATE.md): retain all eight type choices and the license section. Remove instructional placeholders; comment out an empty media section.

For ports, include source PR links under `### Taken from:` and verified authors after `:cl:`. Write Russian player-facing changelog entries for this PR's own difference from its immediate parent. Do not list inherited features or fixes to temporary mistakes inside the PR as new changes.

Revise the description when addressing feedback instead of appending a review diary or future plans. Preserve required credits, notices and meaningful limitations; omit assurances about unchanged code or preserved licensing. Use ordinary hyphens and `емаг` in Russian prose; preserve literal identifiers.

## Where changes belong

Inherited Arcane runtime code is organized into root-level projects:

- `Content.Arcane.Common`: low-level types needed below gameplay Shared.
- `Content.Arcane.Shared`: shared components, systems, network contracts, and prediction-compatible behavior.
- `Content.Arcane.Server`: authoritative outcomes, server-only simulation, validation, and persistence coordination.
- `Content.Arcane.Client`: presentation, client-only systems, controls, and UI.

Follow the existing project references and dependency direction. A project name or matching namespace does not grant access across assemblies. Verify the declaration, accessibility, and project reference before using a type. Do not add references merely to make a misplaced type compile.

Existing Arcane prototypes, textures and locale live in `Resources/**/_Arcane/**`; they are upstream assets. Base `Content.*` and `Content.Trauma.*` projects are present as well. There are no `Content.OpenSpace.*` assemblies in this solution. For an independent runtime feature, agree on the appropriate local assembly rather than adding new features to an inherited project by default.

Use `Content.Tests` or `Content.IntegrationTests` when their existing test ownership fits the behavior. Do not create a parallel Open-Space test project or duplicate fixtures and CI setup without a demonstrated need.

## Choosing an owner and editing inherited code

Put new Open-Space prototypes, textures, locale, audio and maps under `_OpenSpace` in the relevant resource root. An `_OpenSpace` partial, test or migration inside an existing base/test project is appropriate only where the assembly or infrastructure requires it; see the [placement table](.agents/rules/architecture-and-ownership.md#owner-local-paths).

The immediate Arcane sync may touch Arcane, Trauma, other fork and vanilla files. Use an existing supported extension first. For unavoidable inherited changes, consult `.agents/rules/fork-trajectory-priority.md` and `.agents/rules/open-space-edit-markers.md`; use `.agents/rules/merge-conflict-resolution.md` for actual conflicts.

In existing inherited files mark only the local change, using Open-Space syntax. Do not add wrappers in Open-Space-owned paths or rewrite untouched upstream markers, including Arcane. Report formats that cannot represent a valid marker rather than inserting an invalid comment.

## C# and gameplay behavior

Choose the narrowest project that owns the behavior. Keep client presentation out of Server, authority and hidden state out of Client, and Shared logic safe for both client and server execution. Validate client-originated requests on the server. Keep components focused on state and put behavior in systems, following the existing APIs and nearby patterns.

Keep XAML for UI layout and styling, and `.xaml.cs` code-behind for view state and translating control input into intent. A BUI/EUI adapter owns window lifecycle and state/message binding; Shared contains only the minimal serializable contract, while Server validates and applies authoritative changes. Follow `.agents/skills/xaml-ui/SKILL.md` and `.agents/skills/bound-user-interface/SKILL.md` for the specific UI type.

Prefer the owning system's public API over direct manager access. Do not use reflection, copied private logic, or cross-assembly partial classes to reach inaccessible state. If the required extension point is missing, identify the declaration and assembly boundary and stop before introducing a workaround.

For entity queries, lifecycle, timing, networking, prediction, and hot paths, use the corresponding skills from `.agents/skills` as routed by `.agents/CATALOG.md`. Verify behavior at the layer that owns it; a successful build alone does not prove runtime behavior.

The repository targets `net10.0` with C# 14. Use newer language features when they make intent clearer or support the API being added; do not rewrite working code only to adopt new syntax. Check `.agents/skills/csharp-style/SKILL.md` for C# 14 behavior that can affect overload resolution or property and extension declarations.

## Resources and localization

Use localized strings for player-visible text. English (`en-US`) defines localization keys and structure. By default, add and update localization only in English (`en-US`). Add or change Russian (`ru-RU`) entries only when explicitly requested; do not create counterparts or mirror structural changes automatically. When Russian is requested, preserve the existing key contract, variables, selectors, attributes, and paths; write natural Russian and do not use `THE(...)` wrappers.

Reuse existing prototypes, assets, sprite states, audio, maps, and locale files before adding new ones. Check attribution and license terms before importing third-party material. Follow the owner-specific resource and localization rules for validation.

## Formatting conventions

### YML style

For entity prototypes, keep everything consistent and sort the top level fields by `type > abstract > parent > id > name > suffix > description > placement > categories`.
For any other prototypes at least keep `type > abstract > parent > id` in order.

Unindent lists so they are in-line with whatever declared them
```yml
# Good
- type: entity
  components:
  - type: Sprite
    layers:
    - state: icon

# Bad
- type: entity
  components:
    - type: Sprite
      layers:
        - state: icon
```

Instead of copy pasting something in the same file 20 times, use anchors using `&` to define and `*` to reference blocks of data
```yml
- type: entity
  components:
  - type: EmitSoundOnUse
    sound: &sound
      path: /Audio/Items/honk.ogg
  - type: EmitSoundOnLand
    sound: *sound
  - type: EmitSoundOnTrigger
    sound: *sound
  - type: MeleeWeapon
    sound: *sound
```


## Markers and upstream sync

The marker rules are intentionally maintained in `.agents/rules/open-space-edit-markers.md`; consult that file instead of copying marker syntax into this guide. In short, Open-Space markers record our edits to inherited files, while the owner path identifies Open-Space-owned code and resources. Never author a change under another fork's marker.

For changes to inherited prototypes, prefer supported partial prototypes when they express the change cleanly. Verify the current resource path and schema before using or creating a partial. Do not reorder unrelated upstream entries or reformat neighboring content.

## Changelogs

Write changelog entries for changes players or server operators should notice. Select exactly one of **Feature**, **Fix**, or **Tweak** under **Тип PR**. The prefix on each entry sets that entry's category.

Start the block with `:cl:`. Add the verified author on the same line when crediting a port. Use the following format.

```
:cl:
- add: Added something.
- remove: Removed something.
- fix: Fixed something.
- tweak: Changed something.
```

After merge, `os-changelog` publishes the entries to the **Open Space Changes** tab and Discord. The Discord message includes up to ten images and GIFs from **Медиа**. Longer messages are shortened in Discord, with the full entries kept in the game and PR. Empty changelogs are skipped.

For cutover, disable **PR Changelogs** before setting the Actions variable `OS_CHANGELOG_ENABLED` to `true`. Set `OS_CHANGELOG_DISCORD_WEBHOOK` in Actions secrets. If Discord does not confirm delivery, check the channel for the original PR before retrying. Delete the pending delivery comment only after confirming that the message is absent.

If GitHub blocks direct writes, `os-changelog` collects entries in one open PR per target branch. The repository must allow GitHub Actions to create pull requests, or provide an `OS_CHANGELOG_GITHUB_TOKEN` with write access to contents and pull requests.

`os-pr-check` reports missing CLA confirmation on the PR. Review the current description before merging. Commit statuses are shared by PRs with the same head commit, so the workflow does not use a commit status to grant merge permission. A generated changelog PR carries the original PR link for maintainer review.
