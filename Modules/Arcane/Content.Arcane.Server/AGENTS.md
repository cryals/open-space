<!--
SPDX-FileCopyrightText: 2026 PuroSlavKing <103608145+PuroSlavKing@users.noreply.github.com>

SPDX-License-Identifier: AGPL-3.0-or-later
-->

# Arcane Server guidance

This project is inherited from Arcane Station. For a necessary Open-Space change to an existing file, keep the diff minimal and follow the [Open-Space marker rules](../../../.agents/rules/open-space-edit-markers.md). Preserve upstream markers on untouched lines.

Server owns authoritative Arcane outcomes, validation, persistence coordination, hidden information, anti-abuse checks, and server-only simulation.

Validate all client messages. Re-resolve network entities and re-check state at execution time. Do not trust UI validation, displayed prices, access cached on the client, or client-selected results.

Keep presentation and XAML out of this project. Send limited BUI state or events rather than exposing complete server components.

## Project and build impact

Runtime project: `Content.Arcane.Server/Content.Arcane.Server.csproj` (in `SpaceStation14.slnx`). Its direct content project references are `Content.Arcane.Shared`, `Content.Server`, `Content.Goobstation.Server`, `Content.Lavaland.Shared`.

Build this project for server changes:

```sh
dotnet build Content.Arcane.Server/Content.Arcane.Server.csproj --no-restore
```

This compiles the server-side dependencies but does not build Arcane Client. Changes to a shared contract used by both sides also require the affected Client build.

## Source area map

In this revision, `Content.Arcane.Server` contains 359 tracked C# files. Largest first-level source areas (including their subdirectories):

| Source area | C# files | Example |
| --- | ---: | --- |
| [Achievements](../../../Content.Arcane.Server/Achievements) | 48 | [AchievementConditionSystem.cs](../../../Content.Arcane.Server/Achievements/AchievementConditionSystem.cs) |
| [Medical](../../../Content.Arcane.Server/Medical) | 18 | [ConcussionSystem.cs](../../../Content.Arcane.Server/Medical/Concussion/ConcussionSystem.cs) |
| [Research](../../../Content.Arcane.Server/Research) | 13 | [ResearchDataDiskComponent.cs](../../../Content.Arcane.Server/Research/Components/ResearchDataDiskComponent.cs) |
| [Bitrunning](../../../Content.Arcane.Server/Bitrunning) | 11 | [BitrunningAvatarAbilityHolderComponent.cs](../../../Content.Arcane.Server/Bitrunning/Components/BitrunningAvatarAbilityHolderComponent.cs) |

Configured output path: `../bin/Content.Server/`.
