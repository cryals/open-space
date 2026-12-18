<!--
SPDX-FileCopyrightText: 2026 PuroSlavKing <103608145+PuroSlavKing@users.noreply.github.com>

SPDX-License-Identifier: AGPL-3.0-or-later
-->

# Arcane Client guidance

This project is inherited from Arcane Station. For a necessary Open-Space change to an existing file, keep the diff minimal and follow the [Open-Space marker rules](../../../.agents/rules/open-space-edit-markers.md). Preserve upstream markers on untouched lines.

Client owns Arcane presentation, visual systems, controls, XAML, code-behind, local input presentation, and client BUI/EUI classes.

Do not make protected decisions or persist authoritative state on the client. Treat replicated data and server messages as inputs to presentation. Avoid duplicate predicted effects and clean up subscriptions, overlays, and UI lifetimes.

Keep client-only dependencies out of Shared.

## Project and build impact

Runtime project: `Content.Arcane.Client/Content.Arcane.Client.csproj` (in `SpaceStation14.slnx`). Its direct content project references are `Content.Client`, `Content.Goobstation.Client`, `Content.Arcane.Shared`.

Build this project for client or XAML changes:

```sh
dotnet build Content.Arcane.Client/Content.Arcane.Client.csproj --no-restore
```

This compiles the client-side dependencies but does not build Arcane Server. Changes to a shared contract used by both sides also require the affected Server build.

## Source area map

In this revision, `Content.Arcane.Client` contains 289 tracked C# files. Largest first-level source areas (including their subdirectories):

| Source area | C# files | Example |
| --- | ---: | --- |
| [Chat](../../../Content.Arcane.Client/Chat) | 24 | [DirectionalEmoteSystem.cs](../../../Content.Arcane.Client/Chat/DirectionalEmote/DirectionalEmoteSystem.cs) |
| [JoinQueue](../../../Content.Arcane.Client/JoinQueue) | 18 | [GoGoShitcurityControl.cs](../../../Content.Arcane.Client/JoinQueue/GoGoShitcurity/GoGoShitcurityControl.cs) |
| [Chemistry](../../../Content.Arcane.Client/Chemistry) | 14 | [NanoChemBeakerPreview.cs](../../../Content.Arcane.Client/Chemistry/NanoChemBeakerPreview.cs) |
| [Administration](../../../Content.Arcane.Client/Administration) | 11 | [OutfitAvatar.cs](../../../Content.Arcane.Client/Administration/Outfits/OutfitAvatar.cs) |

Configured output path: `../bin/Content.Client/`.
