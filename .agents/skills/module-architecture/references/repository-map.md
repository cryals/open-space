
Base content lives in root `Content.Common`, `Content.Shared`, `Content.Server`, `Content.Client`, and `Resources`.

Open-Space syncs directly from [Arcane Station](https://github.com/ArcaneSS14/arcane-new). Its four root `Content.Arcane.*` assemblies and `Resources/**/_Arcane/**` are inherited, not local destinations. Base `Content.*` and `Content.Trauma.*` are inherited too. No `Content.OpenSpace.*` project is registered in `SpaceStation14.slnx` yet. Use `Resources/**/_OpenSpace/**` for new local assets; for code, follow the [placement table](../../../rules/architecture-and-ownership.md#owner-local-paths).

The solution also contains root-level Goobstation, Lavaland, Factory, Medical, and Trauma project families. Do not infer that a directory under `Modules/` is the runtime root; in this checkout those directories hold scoped guidance. Confirm the project and resource owner from the current solution and project files.

Verification projects include `Content.Tests`, `Content.IntegrationTests`, `Content.YAMLLinter`, and `Content.Packaging`.

`RobustToolbox/` is the engine boundary.

Old `Content.* /_Orion` and `Resources/**/_Orion` paths from `Orion-Station-14` are migration source evidence only.
