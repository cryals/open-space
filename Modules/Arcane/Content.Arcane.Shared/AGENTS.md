<!--
SPDX-FileCopyrightText: 2026 PuroSlavKing <103608145+PuroSlavKing@users.noreply.github.com>

SPDX-License-Identifier: AGPL-3.0-or-later
-->

# Arcane Shared guidance

This project is inherited from Arcane Station. For a necessary Open-Space change to an existing file, keep the diff minimal and follow the [Open-Space marker rules](../../../.agents/rules/open-space-edit-markers.md). Preserve upstream markers on untouched lines.

Shared contains Arcane components, shared systems, network contracts, BUI messages and states, and prediction-compatible behavior.

Assume shared logic may run on both client and server and may run repeatedly during prediction. Keep hidden state and protected decisions on the server. Use networked fields only for information the client genuinely needs, and dirty authoritative mutations.

Do not reference Arcane Server or Client. Prefer reusable shared APIs over duplicated side-specific logic.

## Project and build impact

Runtime project: `Content.Arcane.Shared/Content.Arcane.Shared.csproj` (in `SpaceStation14.slnx`). Its direct content project references are `Content.Shared`, `Content.Arcane.Common`, `Content.Medical.Shared`, `Content.Trauma.Shared`.

Build this project for Shared changes:

```sh
dotnet build Content.Arcane.Shared/Content.Arcane.Shared.csproj --no-restore
```

Arcane Server and Client both reference Shared. When a component, event, message, or other shared API changes, build the affected consumers too; a direct Shared build does not build reverse dependents.

## Source area map

In this revision, `Content.Arcane.Shared` contains 473 tracked C# files. Largest first-level source areas (including their subdirectories):

| Source area | C# files | Example |
| --- | ---: | --- |
| [Surgery](../../../Content.Arcane.Shared/Surgery) | 56 | [AnalgesiaStatusEffectComponent.cs](../../../Content.Arcane.Shared/Surgery/AnalgesiaStatusEffectComponent.cs) |
| [Medical](../../../Content.Arcane.Shared/Medical) | 24 | [ConcussionState.cs](../../../Content.Arcane.Shared/Medical/Concussion/ConcussionState.cs) |
| [ErpPanel](../../../Content.Arcane.Shared/ErpPanel) | 19 | [ErpPanelComponent.cs](../../../Content.Arcane.Shared/ErpPanel/ErpPanelComponent.cs) |
| [Bitrunning](../../../Content.Arcane.Shared/Bitrunning) | 18 | [BitrunningDiskActionEvents.cs](../../../Content.Arcane.Shared/Bitrunning/BitrunningDiskActionEvents.cs) |
