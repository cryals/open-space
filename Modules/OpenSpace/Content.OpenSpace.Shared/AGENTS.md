# Open-Space Shared guidance

Runtime code lives in `Content.OpenSpace.Shared` at the repository root. It owns contracts required by both server and client and references `Content.Shared`.

Keep authority and hidden state on Server and presentation on Client. Keep prototype and locale identifiers stable when moving contracts.

Build with `dotnet build Content.OpenSpace.Shared/Content.OpenSpace.Shared.csproj --no-restore`. Also build affected Server and Client consumers when shared contracts change.
