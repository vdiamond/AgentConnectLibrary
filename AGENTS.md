# AGENTS.md

Development happens only through Victor and Cursor agents.

## What this repo is

AgentConnectLibrary is a .NET 10 class library that calls [AgentConnect](https://github.com/vdiamond/AgentConnect) Approved v13. It is a DLL. It is not a NuGet package.

`AgentConnectClient` is this library's client. `Mcp` has one async method for each of the 18 MCP tools. `Rest` is class `Services` in namespace `AgentConnectLibrary`. Each Services method returns `ServiceResult<T>` (Batch methods return a list of them). REST entities are the records in `AgentConnectLibrary.Rest`. A caller passes the MCP URL, the REST base URL, a Member token, and an optional platform admin key once. Each call is asynchronous, uses a 30 second timeout unless the caller changes it, and returns a typed model. A call does not retry. An MCP list call returns one page. A REST List call reads every page.

Status: the library is in the tree at version `0.12.0` (`Version` in the project file, and the MCP client info). `IsPackable` and `GeneratePackageOnBuild` are false.

## Build, run, and test

`global.json` pins SDK `10.0.404` with `rollForward` set to `latestFeature`.

Clone with submodules: `git clone --recurse-submodules`.

From the repository root:

```bash
dotnet build
dotnet test
```

Tests use the in-process stand-in in `tests/AgentConnectLibrary.Tests/TestSupport.cs`. They do not call a live AgentConnect server. `T-39` opens a loopback listener so the library's own HTTP handler receives the redirect. `TimeoutTests` waits out the 30 second default timeout.

There is no host to run. A Debug build writes `src/AgentConnectLibrary/bin/Debug/net10.0/AgentConnectLibrary.dll`.

This repository has no CI workflow.

## Layout

| Path | What it is |
|---|---|
| `AgentConnectLibrary.slnx` | Solution. Build and test from the repository root. |
| `Directory.Build.props` | Shared `Nullable`, `ImplicitUsings`, `LangVersion` `latest`, `TreatWarningsAsErrors`. |
| `external/Directory.Build.props` | Empty project file so submodule projects do not inherit the repository warnings-as-errors and nullable settings. |
| `external/EasyJsonSchema` | Submodule pinned to `602b1a3b` (v24). |
| `external/DynamicTable` | Submodule pinned to `66f9a6de`. The library references `Table/Table/Table.csproj` only. |
| `global.json` | SDK pin. |
| `.editorconfig` | Shared formatting. |
| `src/AgentConnectLibrary` | `net10.0` library. Root namespace `AgentConnectLibrary`. Public entry is `AgentConnectClient` (`Mcp`, `Rest`). MCP models stay in `AgentConnectLibrary`. REST Model.cs records are in `AgentConnectLibrary.Rest`. `AgentConnectTransport`, `JsonWire`, `LibraryMessages`, and the internal REST caller are internal. |
| `tests/AgentConnectLibrary.Tests` | xUnit. Project-references the library. `CatalogTests`, `BehaviorTests`, `TimeoutTests`, `PathSegmentTests`, `V08Tests`, `V10Tests`, `V12Tests`. The suite has 96 tests. |

## Dependencies on other vdiamond repos

**[AgentConnect](https://github.com/vdiamond/AgentConnect)** is the server this library calls.

- Called at runtime over MCP Streamable HTTP (`ModelContextProtocol`, `HttpTransportMode.StreamableHttp`, `OwnsSession` false) and over REST (`HttpClient`). There is no `ProjectReference` to AgentConnect.
- No clone of AgentConnect is required to build or test. The tests stand in for the server.
- Package on the library: `ModelContextProtocol` 2.4.0. The test project references `src/AgentConnectLibrary/AgentConnectLibrary.csproj` and the packages `Microsoft.NET.Test.Sdk` 17.14.1, `xunit` 2.9.3, and `xunit.runner.visualstudio` 3.1.4.
- EasyJsonSchema is a project reference to the submodule at `external/EasyJsonSchema`, commit `602b1a3b` (v24).
- DynamicTable is a project reference to `external/DynamicTable/Table/Table/Table.csproj`, commit `66f9a6de`.
- `CatalogTests` locks the MCP method list (`T-3`) and the Services method list (`T-4`).

No vdiamond consumer is named in this repository. Whether [AgentConnectClient](https://github.com/vdiamond/AgentConnectClient) consumes this library is to be confirmed.

## Conventions

`.cursor/rules/coding-standards.mdc` is the governing standard. Existing code may not yet comply. Bring it into compliance when you touch it.

What the code does today:

- `net10.0`, nullable reference types, implicit usings, and the latest C# language version, from `Directory.Build.props`. Warnings are errors in every configuration.
- File-scoped namespaces, braces on every block, and 4-space indentation (`.editorconfig`; 2 spaces for project and markdown files).
- `sealed` classes and `sealed record` types. `Optional<T>` is a `readonly record struct`. Private members sit in `#region private`.
- XML documentation on the public API (`GenerateDocumentationFile` is true on the library).
- `ConfigureAwait(false)` on library awaits. `ArgumentNullException.ThrowIfNull` on the options constructor.
- xUnit. Spec cases are marked with a `Spec` trait (`T-1` … `T-93`). `PathSegmentTests` carries `T-36`. `MissingUrl_ThrowsArgumentException_SendsNothing` has no spec trait.
- Assembly and MCP client version `0.12.0`. Redirects are off. A call does not retry.

## What not to touch

- Secrets. Do not commit Member tokens or platform admin keys. Test fixtures use stand-in values such as `member-token` and `admin-key`.
- Generated output: `bin/`, `obj/`, `TestResults/`, `*.nupkg`, `*.snupkg`.
- The public API. Ask Victor before changing method names, the 18 tool names, the 36 REST `Services` methods, model shapes, or the strings in `LibraryMessages`.
- EasyJsonSchema and DynamicTable source. Do not change either submodule.
- `IsPackable`, `GeneratePackageOnBuild`, package versions, and the `global.json` pin, unless Victor asks. `T-20` requires a `net10.0` DLL and forbids a package.
- `.grok/` and other agent instruction formats. Agent instructions are this file and `.cursor/rules/`.
