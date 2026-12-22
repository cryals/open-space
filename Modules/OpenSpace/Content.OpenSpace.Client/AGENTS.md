# Open-Space Client guidance

Runtime code lives in `Content.OpenSpace.Client` at the repository root. It references `Content.Client` and `Content.OpenSpace.Shared` and imports the existing XAML build targets.

Keep XAML layout and presentation here and validate protected actions on Server. This assembly is included in the Trauma client executable's dependencies for loading and packaging.

Build with `dotnet build Content.OpenSpace.Client/Content.OpenSpace.Client.csproj --no-restore`. After moving client types or adding API calls, run the existing SandboxTest and verify that this assembly is included.
