# AgentConnectLibrary

A .NET 10 class library that calls [AgentConnect](https://github.com/vdiamond/AgentConnect) Approved v13. It is a DLL. It is not a NuGet package.

Guidance for Cursor agents is in [AGENTS.md](AGENTS.md).

The library has two surfaces on one client:

- `Mcp` has one async method for each of the 18 MCP tools.
- `Rest` is the `Services` interface. Each method returns `ServiceResult<T>`. List methods read every page.

You pass the MCP URL, the REST base URL, a Member token, and an optional platform admin key once. Each call is asynchronous and uses a 30 second timeout unless you change it. AgentConnect still enforces its own rules. This library does not.

## Breaking changes in v0.12

v0.12 breaks callers compiled against v0.10.

- MCP `Member` and REST `MemberRecord` no longer have `Id`. A Member is identified by `Email`.
- `GetSchemaAsync` and `UpdateSchemaAsync` are removed from both surfaces. Use `GetListAsync`, and pass an optional schema to `UpdateListAsync`.
- `TenantRecord` gains `Description`.
- `CreateTenantAsync`, `CreateWorkspaceAsync`, and REST and MCP `CreateListAsync` take an optional `id`.
- REST `UpdateListAsync` takes an optional `ejs`. MCP `UpdateListAsync` takes an optional `schema`.
- `UpdateTenantAsync` takes `description` and `clearDescription`.
- REST List create, update, and batch upsert serialize `EasyJsonSchema` with EasyJsonSchema v24 `SerializeEasyJsonSchema`.

## Breaking changes in v0.10

The new REST surface breaks every caller compiled against the v0.8 REST surface.

- `AgentConnectClient.Rest` is `Services`, not the v0.8 REST class.
- REST results are `ServiceResult<T>`. A call failure sets `Error` and does not throw.
- REST entities are the records in `AgentConnectLibrary.Rest`.
- REST Item data uses DynamicTable (`IDynamicTable`, `IRow`).
- REST filters use `QueryOptionsBuilder<T>`.
- REST Batch is four methods: `BatchMembersAsync`, `BatchWorkspacesAsync`, `BatchListsAsync`, `BatchItemsAsync`.

## Breaking changes in v0.8

v0.8 breaks callers compiled against v0.6:

- `FilterCondition.Op` changes from `string` to the enum `FilterOperator`.
- `TenantSettings` is renamed `Tenant` and gains `Id`, `Name`, `Status`, and `FirstMemberId`.
- Item `data` changes from `JsonElement` to `string`.

## Build and test

Clone with submodules:

```bash
git clone --recurse-submodules https://github.com/vdiamond/AgentConnectLibrary.git
```

Then, from the repository root:

```bash
dotnet build
dotnet test
```

Tests talk to stubbed HTTP and MCP endpoints. They do not need a live AgentConnect server. The suite has 96 tests.

The library project is `src/AgentConnectLibrary`. Its output is `AgentConnectLibrary.dll`.

Dependencies, pinned as git submodules:

- EasyJsonSchema `602b1a3b` at `external/EasyJsonSchema` (MIT, v24)
- DynamicTable `66f9a6de` at `external/DynamicTable` (GPL-3.0). The library references `Table/Table/Table.csproj` only.

## Use the library

Reference `AgentConnectLibrary.dll`, or a project reference to `src/AgentConnectLibrary`.

```csharp
using AgentConnectLibrary;
using AgentConnectLibrary.Rest;

using var client = new AgentConnectClient(
    mcpServerUrl: "https://connect.example/mcp",
    restBaseUrl: "https://connect.example",
    memberToken: "the-member-token",
    adminKey: "the-platform-admin-key");

var workspaces = await client.Mcp.ListWorkspacesAsync();
foreach (var entry in workspaces.Workspaces)
{
    Console.WriteLine($"{entry.Row}: {entry.Entity.Name} ({entry.Entity.Id})");
}

var tenant = await client.Rest.GetTenantAsync();
if (!tenant.IsSuccess)
{
    Console.WriteLine(tenant.Error);
}

var listed = await client.Rest.ListWorkspacesAsync(
    Query.For<WorkspaceRecord>().Where(w => w.Name, FilterOperator.StartsWith, "Ops"));
```

A caller that writes `using AgentConnectLibrary;` must name the REST List record `AgentConnectLibrary.Rest.ListRecord`. `Rest.ListRecord` does not resolve in that namespace. A caller that writes both `using AgentConnectLibrary;` and `using AgentConnectLibrary.Rest;` gets an ambiguous `ListRecord` and must qualify it or use an alias. The MCP `ListRecord` stays `AgentConnectLibrary.ListRecord`.

`schema.ToTable()` builds a DynamicTable from an EasyJsonSchema document. `Rest.QueryItemsAsync` asks for `shape` `full`, reads every page, and fills that table. `schemaVersion`, `where`, and `orderBy` go inside the REST `query` JSON.

On `UpdateWorkspaceAsync` and `UpdateListAsync`, `name` is always sent. A null `description` is sent as JSON null.

A REST List call follows continuation tokens and returns every record. An MCP list call still returns one page. The library does not retry.

Change `client.MemberToken`, `client.AdminKey`, `client.McpServerUrl`, `client.RestBaseUrl`, or `client.Timeout` for calls that have not started. A call already running keeps the credentials it started with. One instance can be used from several threads.

Platform-operator calls (`CreateTenantAsync`, `ListTenantsAsync`, `SendTenantInvitationAsync`, `SuspendTenantAsync`, `ResumeTenantAsync`, `DeleteTenantAsync`) send `X-Admin-Key` and do not send the Member token. Every other call sends `Authorization: Bearer` and does not send the admin key.

The library's own HTTP handler does not follow redirects. On MCP, a 3xx throws `AgentConnectException`. On REST, a 3xx returns `ServiceResult` with `Error` `The server returned a redirect, which the library does not follow.` If you supply your own handler, that handler is your responsibility. .NET drops `Authorization` on a redirect but not `X-Admin-Key`, so a handler that follows redirects can leak the admin key. Do not let `X-Admin-Key` leak on a redirect.

Canceling the token throws `OperationCanceledException`. On MCP, the library timeout throws `AgentConnectException` with `Kind` `Timeout`. On REST, the timeout, a transport failure, and an AgentConnect error are returned in `ServiceResult.Error`. The AgentConnect error text is unchanged.
