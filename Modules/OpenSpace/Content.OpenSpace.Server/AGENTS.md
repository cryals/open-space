# Open-Space Server guidance

Runtime code lives in `Content.OpenSpace.Server` at the repository root. It references `Content.Server` and `Content.OpenSpace.Shared`.

Validate player requests on the server and keep private state here. This assembly is included in the Trauma server executable's dependencies for loading and packaging.

Build with `dotnet build Content.OpenSpace.Server/Content.OpenSpace.Server.csproj --no-restore`. Use the existing `Content.IntegrationTests/Tests/_OpenSpace` infrastructure for integration coverage.
