# Trauma module guide

Trauma is inherited through Arcane Station, the direct Open-Space upstream. Do not put new independent local behavior in Trauma or Arcane assemblies. Use the [placement table](../../.agents/rules/architecture-and-ownership.md#owner-local-paths) and mark necessary local edits to existing inherited files with Open-Space markers. Runtime projects remain at the repository root.

## Mechanics present

- Heretic and Wizard gameplay, including abilities, rituals, spells, and related UI.
- Cosmic Cult, Blood Cult, vampires, xenomorphs, zombies, and other antagonist or role content.
- Genetics and mutations, knowledge progression, martial arts, ranching, and language.
- Nuclear reactor/turbine, fire control, phones, salvage, station events, and gameplay extensions spanning shared/server/client layers.
- Common contains cross-layer events, configuration variables, and contracts; Shared contains most components and reusable behavior; Server owns authoritative rules and outcomes; Client owns visuals, UI, and input presentation.

The project-specific guides under this directory map actual source directories and example files by layer. Consult [`CATALOG.md`](../CATALOG.md) for project references and build impact. Resource and prototype coverage lives under root `Resources` and is not inferred from C# folders.
