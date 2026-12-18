<!--
SPDX-FileCopyrightText: 2026 PuroSlavKing <103608145+PuroSlavKing@users.noreply.github.com>

SPDX-License-Identifier: AGPL-3.0-or-later
-->

# Arcane Common guidance

This project is inherited from Arcane Station. For a necessary Open-Space change to an existing file, keep the diff minimal and follow the [Open-Space marker rules](../../../.agents/rules/open-space-edit-markers.md). Preserve upstream markers on untouched lines.

Keep this project limited to types that do not require gameplay Shared, Server, or Client assemblies.

Suitable contents include low-level identifiers, pure data shapes, and contracts required below Shared. Do not place entity systems, networked components, BUI logic, client visuals, or server authority here.

Before adding a type, confirm Arcane Shared cannot own it without creating an invalid dependency.

## Project and build impact

Runtime project: `Content.Arcane.Common/Content.Arcane.Common.csproj` (in `SpaceStation14.slnx`). Its direct content project references are `Content.Common`.

Build this project for Common changes:

```sh
dotnet build Content.Arcane.Common/Content.Arcane.Common.csproj --no-restore
```

Arcane Shared references Common; Server and Client consume Shared. A Common API change used downstream may therefore require building those consumer projects to catch compile-time breakage. A direct Common project build does not build its reverse dependents.

## Source area map

In this revision, `Content.Arcane.Common` contains 95 tracked C# files. Largest first-level source areas (including their subdirectories):

| Source area | C# files | Example |
| --- | ---: | --- |
| [CCVar](../../../Content.Arcane.Common/CCVar) | 25 | [ArcaneCCVars.Light.cs](../../../Content.Arcane.Common/CCVar/ArcaneCCVars.Light.cs) |
| [Medical](../../../Content.Arcane.Common/Medical) | 15 | [FlashbangConcussionEvent.cs](../../../Content.Arcane.Common/Medical/Concussion/FlashbangConcussionEvent.cs) |
| [Thunderdome](../../../Content.Arcane.Common/Thunderdome) | 5 | [ThunderdomeCVars.cs](../../../Content.Arcane.Common/Thunderdome/ThunderdomeCVars.cs) |
| [Preferences](../../../Content.Arcane.Common/Preferences) | 4 | [CharacterCustomization.cs](../../../Content.Arcane.Common/Preferences/CharacterCustomization.cs) |
