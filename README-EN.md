# Open-Space

<div align="center">

[![Steam](https://img.shields.io/badge/Steam-Store-blue?style=for-the-badge)](https://store.steampowered.com/app/1255460/Space_Station_14/)
[![Download the client](https://img.shields.io/badge/Client-Download-purple?style=for-the-badge)](https://spacestation14.com/about/download/)
[![RU: Читать по-русски](https://img.shields.io/badge/%D0%AF%D0%97%D0%AB%D0%9A-RU-1a7f37?style=for-the-badge&labelColor=555555)](./README.md)

[Repository](https://github.com/Russian-Colonial-Marines/open-space) · [License](./LICENSE-AGPLv3.TXT)

</div>

## About

**Open-Space** is a fork of [Arcane Station](https://github.com/ArcaneSS14/arcane-new). That direct upstream is based on [Trauma Station](https://github.com/Trauma-Station/Trauma-Station) and runs on [QuietToolbox](https://github.com/Trauma-Station/QuietToolbox). It builds on [Space Station 14](https://github.com/space-wizards/space-station-14) and [Goob Station](https://github.com/Goob-Station/Goob-Station). Arcane grew out of the Russian-language [Orion Station 14](https://github.com/AtaraxiaSpaceFoundation/Orion-Station-14) and takes inspiration from [/tg/station](https://github.com/tgstation/tgstation) and [Shiptest](https://github.com/shiptest-ss13/Shiptest).

<div align="center">

## Build and run

</div>

### Requirements

- [Git](https://git-scm.com/downloads).
- [.NET 10 SDK](https://dotnet.microsoft.com/download/dotnet/10.0) version 10.0.100 or later in the 10.0 series, as specified in [`global.json`](./global.json).

After installation, check that Git and the SDK are available in your terminal: `git --version` and `dotnet --list-sdks`.

> [!TIP]
> Use the `Tools` configuration for local development, as shown below. `Debug` is useful for debugging, and `Release` enables optimizations. If you switch configurations, use the same one for the build and for both run commands.

### Windows

Open PowerShell. If you just installed Git or the SDK, open a new window so it picks up the updated `PATH`.

> **1. Clone Open-Space.** Run this from the directory where you want to keep the source.

```powershell
git clone https://github.com/Russian-Colonial-Marines/open-space.git
```

> **2. Download the engine.** Enter the project directory and initialize its submodules, including QuietToolbox.

```powershell
cd open-space
git submodule update --init --recursive
```

> **3. Build the project.** The first build also downloads the NuGet dependencies.

```powershell
dotnet build SpaceStation14.slnx -c Tools
```

> **4. Start the server.** Leave this terminal open and wait for the server to finish starting.

```powershell
dotnet run --project Content.Trauma.Server/Content.Trauma.Server.csproj -c Tools
```

> **5. Start the client.** Open a second terminal in the `open-space` directory. This starts the client and connects it to the local server.

```powershell
dotnet run --project Content.Trauma.Client/Content.Trauma.Client.csproj -c Tools -- --connect --connect-address localhost:1212
```

### Linux / macOS

**Linux:** install the SDK using the [instructions for your distribution](https://learn.microsoft.com/en-us/dotnet/core/install/linux). To run the client, open a terminal in a graphical desktop session.

**macOS:** install the [macOS SDK](https://learn.microsoft.com/en-us/dotnet/core/install/macos): Arm64 for Apple Silicon or x64 for Intel. If running `git` prompts you to install Apple’s Command Line Tools, install them and reopen Terminal.

> **1. Clone Open-Space.** Run this from the directory where you want to keep the source.

```bash
git clone https://github.com/Russian-Colonial-Marines/open-space.git
```

> **2. Download the engine.** Enter the project directory and initialize its submodules, including QuietToolbox.

```bash
cd open-space
git submodule update --init --recursive
```

> **3. Build the project.** The first build also downloads the NuGet dependencies.

```bash
dotnet build SpaceStation14.slnx -c Tools
```

> **4. Start the server.** Leave this terminal open and wait for the server to finish starting.

```bash
dotnet run --project Content.Trauma.Server/Content.Trauma.Server.csproj -c Tools
```

> **5. Start the client.** Open a second terminal in the `open-space` directory. This starts the client and connects it to the local server.

```bash
dotnet run --project Content.Trauma.Client/Content.Trauma.Client.csproj -c Tools -- --connect --connect-address localhost:1212
```

If the client opens but doesn’t connect, wait for the server and connect manually to `localhost:1212`. If you already have the source, skip cloning and start at step 2.

## Contributing

Find open issues on [GitHub](https://github.com/Russian-Colonial-Marines/open-space/issues). Before opening a PR, read [CONTRIBUTING.md](./CONTRIBUTING.md) and [the PR template](./.github/PULL_REQUEST_TEMPLATE.md).

<div align="center">

## License

</div>

All code in this codebase is released under the [AGPL-3.0](LICENSE-AGPLv3.TXT)-or-later license. Each file includes REUSE Specification headers or separate .license files that specify a dual license option. This dual licensing is provided to simplify the process for projects that are not using AGPL, allowing them to adopt the relevant portions of the code under an alternative license.

Most media assets are licensed under [CC-BY-SA 3.0](https://creativecommons.org/licenses/by-sa/3.0/) unless stated otherwise. Assets have their license and the copyright in the metadata file. [Example](https://github.com/space-wizards/space-station-14/blob/master/Resources/Textures/Objects/Tools/crowbar.rsi/meta.json).

Before contributing to Open-Space, read the [CLA inherited from upstream](./LICENSE-CLA.TXT). The current text names Arcane SS14 Organization. This README does not change the parties or the terms.

> [!NOTE]
> Some assets are licensed under the non-commercial [CC-BY-NC-SA 3.0](https://creativecommons.org/licenses/by-nc-sa/3.0/) or similar non-commercial licenses and will need to be removed if you wish to use this project commercially.
