<!--
SPDX-FileCopyrightText: 2026 PuroSlavKing <103608145+PuroSlavKing@users.noreply.github.com>
SPDX-FileCopyrightText: 2026 PuroSlavKing <puroslavking@yahoo.com>

SPDX-License-Identifier: AGPL-3.0-or-later
-->

# Arcane module guidance

This directory documents the inherited Arcane layer: four root `Content.Arcane.*` projects and `Resources/**/_Arcane/**`. Open-Space syncs them from `ArcaneSS14/arcane-new`; these are not destinations for new Open-Space-only features.

## Inherited ownership and edit markers

For changes to an existing Arcane file, first look for a local extension. If an integration is necessary, mark only the actual local change with [Open-Space markers](../../.agents/rules/open-space-edit-markers.md); do not retag untouched Arcane, Trauma, or other upstream lines or pairs. New files are never wrapped whole-file. The same rules apply to other inherited paths. See the [placement table](../../.agents/rules/architecture-and-ownership.md#owner-local-paths) for local resources and same-assembly exceptions.

## Dependency direction

- Common may depend on root `Content.Common`, but not Arcane Shared, Server, or Client.
- Shared may depend on Arcane Common and root `Content.Shared`.
- Server may depend on Arcane Common, Arcane Shared, and root `Content.Server`.
- Client may depend on Arcane Common, Arcane Shared, and root `Content.Client`.
- Arcane resources belong in the existing `_Arcane` directories under root `Resources`.

Do not add root-to-Arcane dependencies or Arcane-to-foreign-module references for convenience.

## Core access

Arcane projects are separate assemblies from root Content. Verify declarations, modifiers, assemblies, and project references before using root symbols.

A matching namespace, extension method, or partial declaration does not make Arcane code part of core. If Arcane requires inaccessible core state, STOP and identify the smallest reusable core hook.

## Localization structure

New player-visible text requires `en-US`. Add or update `ru-RU` only when the user explicitly requests Russian localization.

Keep `en-US` as the structural source of truth. Do not mirror English additions, removals, renames, moves, or reordering into Russian automatically.

When Russian localization is requested, place entries consistently with the existing English structure.

Before selecting a file, inspect only the affected English owner file and search exact and competing keys. Inspect Russian files only when Russian localization is explicitly requested or the reported issue is Russian-specific.

Inherited locale lives in `Resources/Locale/en-US/_Arcane/` and `Resources/Locale/ru-RU/_Arcane/`. For a new local resource, use the corresponding `_OpenSpace` leaf; preserve exact casing.

Preserve exact paths, underscores, casing, attributes, variables, selectors, and ordering. When Russian is requested, use natural wording and do not use `THE(...)` wrappers.

## Existing infrastructure

Use existing upstream APIs rather than duplicating systems. Keep new Open-Space features on the local side of the owner boundary. Use `Content.Tests` or `Content.IntegrationTests` when the existing test ownership covers the behavior.

Do not create a separate Arcane integration-test project or duplicate test fixtures, PoolManager setup, or CI steps without a demonstrated need.

## Current source map

The linked project guides show representative source areas of the inherited runtime projects; [the catalog](../CATALOG.md) lists their dependencies. Check the current tree rather than inferring an assembly is empty from a short example list.

## Verification

Use the existing Arcane project build and integration-test commands from current workflows. When prototypes, locale, maps, or structured resources change, also run the Release build and YAML linter from root guidance.
