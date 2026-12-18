# Port and cherry-pick destination

Open-Space syncs from `ArcaneSS14/arcane-new`; Trauma is upstream of Arcane. Before a port, inspect the pinned source commit, the owning project and the destination API. Follow [change history](change-history-analysis.md) for reverts and restorations.

## Where a port lands

- For independent local runtime behavior, select Common for low-level contracts, Shared for shared contracts/prediction, Server for hidden state and authority, Client for presentation. No `Content.OpenSpace.*` projects exist in the solution yet. Establish the required local assembly before using it. A same-assembly partial or minimal inherited hook is an exception, not the default; see the [placement table](architecture-and-ownership.md#owner-local-paths).
- Put local prototypes, maps, textures, audio and locale in the appropriate `Resources/**/_OpenSpace/**` leaf (for example `Resources/Locale/en-US/_OpenSpace/`). `Modules/Arcane/` contains guidance only. Do not put an Open-Space-only port in `Content.Arcane.*` or `_Arcane`.
- A verified incoming addition from the direct Arcane upstream may stay in its corresponding inherited path. Apply this to Trauma-derived changes only if their place in the Arcane sync is verified. For a local restoration of behavior removed upstream, keep the restored implementation local; do not reinsert the deleted upstream block by default.
- In an existing inherited file mark the smallest actual local adaptation using [Open-Space markers](open-space-edit-markers.md). Preserve upstream attribution elsewhere. Common must not depend on gameplay Shared, Server or Client; do not add a convenience reference to make a port compile.

## What not to port

Before excluding or restoring behavior that appears in a revert, deletion, or follow-up commit, follow `.agents/rules/change-history-analysis.md` and verify the final source state.

Do not port a feature that already exists here in equivalent form. Search first:

```powershell
git grep -n "FeatureName" -- '*.cs' '*.yml'
git grep -n "feature-locale-key" -- Resources/Locale
```

Port intended behavior within the requested source revision. If a later revision fixes a defect, flag the follow-up rather than silently expanding the requested scope. When the source relies on an API that has since changed, adapt to the current API rather than reproducing the old call.

Do not port another fork's ownership into the tree. Preserve attribution and upstream markers on untouched inherited lines. New local edits in inherited files use Open-Space markers, never Arcane, Trauma, or Goob markers. Owner-local files need no wrappers.

## Localization

`en-US` is the structural source of truth and is the required locale by default. Do not add or synchronize Russian as an automatic part of a port. If Russian is explicitly requested, preserve matching keys, attributes, variables, selectors, and ordering.

## Assets and third-party material

Sprites and audio use the existing resource roots and Open-Space owner directories where present. Verify attribution before adding anything with a license attached, and check whether an equivalent RSI already exists in `_OpenSpace` before creating a new one.

For an upstream asset resprite, follow the established owner and attribution convention for that asset. A port of a third-party asset is not an upstream resprite; place it in the appropriate Open-Space-owned resource directory and resolve licensing before it lands.

## Records

The delivery note for a port states:

- source repository, source commit, root PR, follow-up PRs
- what was excluded and why
- licensing evidence for every imported asset
- the destination path list
- the count of base-path files edited, which should be as close to zero as the port allows
- checks that were not run

## Verification

```powershell
dotnet build Content.Shared/Content.Shared.csproj --no-restore  # if this base project changed
git diff --check
git status --short
```

Build the smallest affected project first. For a port that touched a base file, also build that base project. Run the existing owner test project if one covers the destination; do not create new test infrastructure for a port.

Confirm no local change claims upstream authorship and every inherited integration is necessary and marked.
