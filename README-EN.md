<div align="center">

<picture>
  <source media="(prefers-color-scheme: light)" srcset="./.github/assets/readme-logo-light.png">
  <img alt="Open-Space" width="600" src="./.github/assets/readme-logo.png">
</picture>

**A Russian-language Space Station 14 fork based on Trauma Station**

[![GitHub](https://img.shields.io/badge/GitHub-Open--Space-24292f?style=for-the-badge&logo=github&logoColor=white)](https://github.com/Russian-Colonial-Marines/open-space)
[![.NET SDK](https://img.shields.io/badge/.NET%20SDK-10-512bd4?style=for-the-badge&logo=dotnet&logoColor=white)](./global.json)
[![Steam](https://img.shields.io/badge/Steam-SS14-1b2838?style=for-the-badge&logo=steam&logoColor=white)](https://store.steampowered.com/app/1255460/Space_Station_14/)

[About](#about) · [Quick start](#quick-start) · [Contributing](#contributing) · [Development resources](#development-resources) · [License](#license) · [Русский](./README.md)

</div>

---

## About

**Open-Space** forks [Arcane Station](https://github.com/ArcaneSS14/arcane-new). Arcane is itself a fork of [Trauma Station](https://github.com/Trauma-Station/Trauma-Station) and runs on [QuietToolbox](https://github.com/Trauma-Station/QuietToolbox).

The project builds on [Space Station 14](https://github.com/space-wizards/space-station-14) and [Goob Station](https://github.com/Goob-Station/Goob-Station). Through Arcane it draws on the Russian-language [Orion Station 14](https://github.com/AtaraxiaSpaceFoundation/Orion-Station-14) and ideas from [/tg/station](https://github.com/tgstation/tgstation) and [Shiptest](https://github.com/shiptest-ss13/Shiptest).

## Quick start

Install [Git](https://git-scm.com/downloads) and [.NET 10 SDK](https://dotnet.microsoft.com/download/dotnet/10.0) **10.0.100 or later in the 10.0 series**. See [`global.json`](./global.json) for the SDK requirement.

**Windows:** use PowerShell. **Linux:** [install the SDK](https://learn.microsoft.com/en-us/dotnet/core/install/linux) and run the client in a graphical desktop session. **macOS:** [install the SDK](https://learn.microsoft.com/en-us/dotnet/core/install/macos), Arm64 for Apple Silicon or x64 for Intel.

### 1. Clone and build

```sh
git clone https://github.com/Russian-Colonial-Marines/open-space.git
cd open-space
git submodule update --init --recursive
dotnet build SpaceStation14.slnx -c Tools
```

### 2. Start the server

```sh
dotnet run --project Content.Trauma.Server/Content.Trauma.Server.csproj -c Tools
```

### 3. Start the client

After the server starts, open a second terminal in the `open-space` directory.

```sh
dotnet run --project Content.Trauma.Client/Content.Trauma.Client.csproj -c Tools -- --connect --connect-address localhost:1212
```

If the client does not connect automatically, wait for the server to start and connect to `localhost:1212` manually.

> [!TIP]
> Use the `Tools` configuration for local development. If you choose `Debug` or `Release`, use the same configuration for the build and both run commands.

## Contributing

Found a bug or have an idea? [Open an issue](https://github.com/Russian-Colonial-Marines/open-space/issues/new/choose). Before your first PR, read the [contribution guide](./CONTRIBUTING.md) and [PR template](./.github/PULL_REQUEST_TEMPLATE.md).

[Download the SS14 client](https://spacestation14.com/about/download/) · [SS14 documentation](https://docs.spacestation14.io/)

## Development resources

| Resource | Description |
| --- | --- |
| [GitHub](https://github.com/Russian-Colonial-Marines/open-space) | Source code, issues and pull requests. |
| [Contribution guide](./CONTRIBUTING.md) | Guidelines for contributors. |

## License

All code in this codebase is released under the [AGPL-3.0](LICENSE-AGPLv3.TXT)-or-later license. Each file includes REUSE Specification headers or separate .license files that specify a dual license option. This dual licensing is provided to simplify the process for projects that are not using AGPL, allowing them to adopt the relevant portions of the code under an alternative license.

Most media assets are licensed under [CC-BY-SA 3.0](https://creativecommons.org/licenses/by-sa/3.0/) unless stated otherwise. Assets have their license and the copyright in the metadata file. [Example](https://github.com/space-wizards/space-station-14/blob/master/Resources/Textures/Objects/Tools/crowbar.rsi/meta.json).

The [Contributor License Agreement (CLA)](LICENSE-CLA.TXT) names Open-Space as the party to the agreement. For licensing inquiries, contact [als@stopco.ru](mailto:als@stopco.ru).

> [!NOTE]
> Some assets are licensed under the non-commercial [CC-BY-NC-SA 3.0](https://creativecommons.org/licenses/by-nc-sa/3.0/) or similar non-commercial licenses and will need to be removed if you wish to use this project commercially.
