# AgentConnectLibrary

A .NET 10 class library that calls [AgentConnect](https://github.com/vdiamond/AgentConnect) Approved v11. It is a DLL. It is not a NuGet package.

Guidance for Cursor agents is in [AGENTS.md](AGENTS.md).

The library has two surfaces on one client:

- `Mcp` has one async method for each of the 19 MCP tools.
- `Rest` has one async method for each of the 34 REST endpoints.

You pass the MCP URL, the REST base URL, a Member token, and an optional platform admin key once. Each call is asynchronous, uses a 30 second timeout unless you change it, and returns a typed model. AgentConnect still enforces its own rules. This library does not.

## Breaking changes in v0.8

v0.8 breaks callers compiled against v0.6:

- `FilterCondition.Op` changes from `string` to the enum `FilterOperator`.
- `TenantSettings` is renamed `Tenant` and gains `Id`, `Name`, `Status`, and `FirstMemberId`.
- Item `data` changes from `JsonElement` to `string`.

## Build and test

```bash
dotnet build
dotnet test
```

Both commands use the repo root. Tests talk to stubbed HTTP and MCP endpoints. They do not need a live AgentConnect server.

The library project is `src/AgentConnectLibrary`. Its output is `AgentConnectLibrary.dll`.

## Use the library

Reference `AgentConnectLibrary.dll`, or a project reference to `src/AgentConnectLibrary`.

```csharp
using AgentConnectLibrary;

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

var settings = await client.Rest.GetTenantAsync();

var items = await client.Rest.QueryItemsAsync(
    "workspace-id",
    "list-id",
    shape: "full",
    schemaVersion: SchemaVersionFilter.BelowCurrent,
    where:
    [
        new FilterCondition
        {
            Path = "status",
            Op = FilterOperator.Eq,
            Value = JsonValues.String("open"),
        },
    ],
    pageSize: 50);
```

`schemaVersion`, `where`, and `orderBy` on `Rest.QueryItemsAsync` are sent together as one URL-encoded JSON `query` parameter. `shape`, `pageSize`, and `continuation` are plain query parameters.

Leave `description` unset to omit it. Pass null to clear it:

```csharp
await client.Rest.UpdateWorkspaceAsync("workspace-id", description: null);
```

A list call returns one page. When `Continuation` is set, pass it on the next call. The library does not walk pages and does not retry.

Change `client.MemberToken`, `client.AdminKey`, `client.McpServerUrl`, `client.RestBaseUrl`, or `client.Timeout` for calls that have not started. A call already running keeps the credentials it started with. One instance can be used from several threads.

Platform-operator calls (`CreateTenantAsync`, `ListTenantsAsync`, `SendTenantInvitationAsync`, `SuspendTenantAsync`, `ResumeTenantAsync`, `DeleteTenantAsync`) send `X-Admin-Key` and do not send the Member token. Every other call sends `Authorization: Bearer` and does not send the admin key.

The library's own HTTP handler does not follow redirects. A 3xx response throws `AgentConnectException` with `Kind` `Server`, that status, and the message `The server returned a redirect, which the library does not follow.` If you supply your own handler, that handler is your responsibility. .NET drops `Authorization` on a redirect but not `X-Admin-Key`, so a handler that follows redirects can leak the admin key. Do not let `X-Admin-Key` leak on a redirect.

```csharp
client.Timeout = TimeSpan.FromSeconds(60);
await client.Mcp.ListWorkspacesAsync(timeout: TimeSpan.FromSeconds(10), cancellationToken: CancellationToken.None);
```

Canceling the token throws `OperationCanceledException`. The library timeout throws `AgentConnectException` with `Kind` `Timeout`. A connection failure uses `Kind` `Transport`. An AgentConnect error uses `Kind` `Server`, with the HTTP status when there is one and the server's error text unchanged. `RetryAfter` is the raw `Retry-After` header when the server sends one.

Schema documents and batch `result` values are `JsonElement`. They are sent and returned as JSON, not mapped to other C# types. Item `data` is JSON text (`string`), sent and returned unchanged. `JsonValues.Parse` keeps the text you wrote for a schema or a filter value. A non-JSON error body uses the message `The server returned an error response that is not JSON.` An unreadable success body uses `The response could not be read.`
