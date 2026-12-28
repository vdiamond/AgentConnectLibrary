using System.Reflection;
using System.Text.Json;

namespace AgentConnectLibrary.Tests;

public sealed class V12Tests
{
    [Fact]
    [Trait("Spec", "T-89")]
    public async Task T_89_MemberModels_HaveNoId_AndUseEmail()
    {
        Assert.Null(typeof(Member).GetProperty("Id"));
        Assert.Null(typeof(MemberRecord).GetProperty("Id"));
        Assert.Equal(["Email", "InvitationSent", "IsTenantOwner", "Token"], Names(typeof(Member)));
        Assert.Equal(["Email", "InvitationSent", "IsTenantOwner", "Token"], Names(typeof(MemberRecord)));

        var handler = new StandInHandler
        {
            OnRequest = (request, _) => Task.FromResult(
                request.Uri.AbsolutePath.Contains("/mcp", StringComparison.Ordinal)
                    ? McpStub.Respond(request.Body, name => name switch
                    {
                        "query_members" => Payloads.McpMemberPage,
                        "batch" => """{"results":[{"index":0,"status":200,"result":{"email":"ann@example.com","isTenantOwner":false,"invitationSent":false,"token":"plain-token"}}]}""",
                        _ => throw new InvalidOperationException(name),
                    })
                    : Payloads.Rest(request)),
        };
        using var client = Clients.Create(handler);
        var added = await client.Rest.AddMemberAsync("ann@example.com");
        Assert.Equal("ann@example.com", added.Result!.Email);
        Assert.False(added.Result.IsTenantOwner);
        Assert.False(added.Result.InvitationSent);
        Assert.Equal("plain-token", added.Result.Token);

        var listed = await client.Rest.ListMembersAsync<MemberRecord>();
        Assert.Equal("ann@example.com", Assert.Single(listed.Result!).Email);

        var regenerated = await client.Rest.RegenerateTokenAsync("ann@example.com");
        Assert.Equal("ann@example.com", regenerated.Result!.Email);
        Assert.Equal("new-token", regenerated.Result.Token);

        var batch = await client.Rest.BatchMembersAsync([new MemberRecord("ann@example.com", false, false, null)], [BatchOperationKind.Upsert]);
        Assert.Equal("ann@example.com", batch[0].Result!.Email);
        Assert.Equal("plain-token", batch[0].Result!.Token);

        var mcp = await client.Mcp.QueryMembersAsync();
        Assert.Equal("ann@example.com", Assert.Single(mcp.Members).Entity.Email);

        var mcpBatch = await client.Mcp.BatchAsync([new BatchOperation { Op = "upsert", Type = "member", Email = "ann@example.com" }]);
        Assert.Equal("ann@example.com", mcpBatch.Results[0].Result!.Value.GetProperty("email").GetString());
        Assert.False(mcpBatch.Results[0].Result!.Value.TryGetProperty("id", out _));

        var tenant = await client.Rest.GetTenantAsync();
        Assert.Equal("ann@example.com", tenant.Result!.FirstMemberId);
    }

    [Fact]
    [Trait("Spec", "T-90")]
    public async Task T_90_CreateTenant_SendsOptionalIdAndDescription()
    {
        var handler = new StandInHandler
        {
            OnRequest = (request, _) =>
            {
                if (request.Method == HttpMethod.Post && request.Uri.AbsolutePath.EndsWith("/tenants", StringComparison.Ordinal))
                {
                    return Task.FromResult(StandInHandler.Json(handlerFlag
                        ? """{"id":"t1","name":"Acme","status":"Active","pageSizeDefault":100,"pageSizeMax":1000,"firstMemberId":"ann@example.com","token":"once","emailSent":true}"""
                        : Payloads.TenantCreated));
                }

                if (request.Method == HttpMethod.Get && request.Uri.AbsolutePath.EndsWith("/tenants", StringComparison.Ordinal))
                {
                    return Task.FromResult(StandInHandler.Json(handlerFlag
                        ? """{"tenants":[{"id":"t1","name":"Acme","status":"Active","pageSizeDefault":100,"pageSizeMax":1000,"firstMemberId":"ann@example.com"}]}"""
                        : Payloads.TenantPage));
                }

                if (request.Uri.AbsolutePath.EndsWith("/tenant", StringComparison.Ordinal))
                {
                    return Task.FromResult(StandInHandler.Json(handlerFlag ? Payloads.TenantWithoutDescription : Payloads.Tenant));
                }

                return Task.FromResult(Payloads.Rest(request));
            },
        };
        using var client = Clients.Create(handler);
        await client.Rest.CreateTenantAsync("Acme", "ann@example.com", id: "t1", description: "Main");
        using var with = JsonDocument.Parse(handler.Requests[0].Body!);
        Assert.Equal(["id", "name", "description", "email"], with.RootElement.EnumerateObject().Select(property => property.Name));
        Assert.Equal("t1", with.RootElement.GetProperty("id").GetString());
        Assert.Equal("Main", with.RootElement.GetProperty("description").GetString());

        await client.Rest.CreateTenantAsync("Acme", "ann@example.com");
        using var without = JsonDocument.Parse(handler.Requests[1].Body!);
        Assert.Equal(["name", "email"], without.RootElement.EnumerateObject().Select(property => property.Name));

        var listed = await client.Rest.ListTenantsAsync<TenantRecord>();
        Assert.Equal("Main", listed.Result![0].Description);
        var got = await client.Rest.GetTenantAsync();
        Assert.Equal("Main", got.Result!.Description);
        var updated = await client.Rest.UpdateTenantAsync(description: "Main");
        Assert.Equal("Main", updated.Result!.Description);

        handlerFlag = true;
        var listedOut = await client.Rest.ListTenantsAsync<TenantRecord>();
        Assert.Null(listedOut.Result![0].Description);
        var gotOut = await client.Rest.GetTenantAsync();
        Assert.Null(gotOut.Result!.Description);
        var updatedOut = await client.Rest.UpdateTenantAsync(pageSizeDefault: 50);
        Assert.Null(updatedOut.Result!.Description);
    }

    [Fact]
    [Trait("Spec", "T-91")]
    public async Task T_91_OptionalCreateId_AndTrueBatchUpsert()
    {
        var handler = new StandInHandler
        {
            OnRequest = (request, _) =>
            {
                if (request.Uri.AbsolutePath.Contains("/mcp", StringComparison.Ordinal))
                {
                    return Task.FromResult(McpStub.Respond(request.Body, _ => Payloads.List));
                }

                if (request.Method == HttpMethod.Post && request.Uri.AbsolutePath.EndsWith("/workspaces", StringComparison.Ordinal))
                {
                    using var document = JsonDocument.Parse(request.Body!);
                    var id = document.RootElement.TryGetProperty("id", out var value) ? value.GetString() : "generated-workspace";
                    return Task.FromResult(StandInHandler.Json("{\"id\":\"" + id + "\",\"name\":\"Ops\",\"description\":\"Desk\",\"members\":[]}"));
                }

                if (request.Method == HttpMethod.Post && request.Uri.AbsolutePath.EndsWith("/lists", StringComparison.Ordinal))
                {
                    using var document = JsonDocument.Parse(request.Body!);
                    var id = document.RootElement.TryGetProperty("id", out var value) ? value.GetString() : "generated-list";
                    return Task.FromResult(StandInHandler.Json("{\"id\":\"" + id + "\",\"name\":\"Tasks\",\"schemaVersion\":1}"));
                }

                if (request.Method == HttpMethod.Post && request.Uri.AbsolutePath.EndsWith("/batch", StringComparison.Ordinal))
                {
                    using var document = JsonDocument.Parse(request.Body!);
                    var operation = document.RootElement.GetProperty("operations")[0];
                    var type = operation.GetProperty("type").GetString();
                    var idName = type == "workspace" ? "workspaceId" : "listId";
                    if (operation.TryGetProperty(idName, out var idValue) && idValue.GetString() == "deleted")
                    {
                        return Task.FromResult(StandInHandler.Json("""{"results":[{"index":0,"status":409,"error":"id: already exists"}]}"""));
                    }

                    var id = operation.TryGetProperty(idName, out var supplied) ? supplied.GetString() : "generated-" + type;
                    var body = type == "workspace"
                        ? "{\"id\":\"" + id + "\",\"name\":\"Ops\"}"
                        : "{\"id\":\"" + id + "\",\"name\":\"Tasks\",\"schemaVersion\":1}";
                    return Task.FromResult(StandInHandler.Json("{\"results\":[{\"index\":0,\"status\":200,\"result\":" + body + "}]}"));
                }

                return Task.FromResult(Payloads.Rest(request));
            },
        };
        using var client = Clients.Create(handler);
        var workspace = await client.Rest.CreateWorkspaceAsync("Ops", "Desk", id: "w9");
        using var workspaceBody = JsonDocument.Parse(handler.Requests[0].Body!);
        Assert.Equal("w9", workspaceBody.RootElement.GetProperty("id").GetString());
        Assert.Equal("w9", workspace.Result!.Id);

        var workspaceGenerated = await client.Rest.CreateWorkspaceAsync("Ops");
        using var workspacePlain = JsonDocument.Parse(handler.Requests[1].Body!);
        Assert.False(workspacePlain.RootElement.TryGetProperty("id", out _));
        Assert.Equal("generated-workspace", workspaceGenerated.Result!.Id);

        var list = await client.Rest.CreateListAsync("w1", "Tasks", Schemas.Amount(), id: "l9");
        using var listBody = JsonDocument.Parse(handler.Requests[2].Body!);
        Assert.Equal("l9", listBody.RootElement.GetProperty("id").GetString());
        Assert.Equal("l9", list.Result!.Id);

        var listGenerated = await client.Rest.CreateListAsync("w1", "Tasks", Schemas.Amount());
        using var listPlain = JsonDocument.Parse(handler.Requests[3].Body!);
        Assert.False(listPlain.RootElement.TryGetProperty("id", out _));
        Assert.Equal("generated-list", listGenerated.Result!.Id);

        var schema = JsonValues.Parse("""{"type":"object"}""");
        await client.Mcp.CreateListAsync("w1", "Tasks", schema, id: "l8");
        var mcpWith = ToolArguments(handler.Requests.Last(request => request.Body?.Contains("\"tools/call\"", StringComparison.Ordinal) == true).Body!);
        Assert.Equal("l8", mcpWith.GetProperty("id").GetString());
        await client.Mcp.CreateListAsync("w1", "Tasks", schema);
        var mcpWithout = ToolArguments(handler.Requests.Last(request => request.Body?.Contains("\"tools/call\"", StringComparison.Ordinal) == true).Body!);
        Assert.False(mcpWithout.TryGetProperty("id", out _));

        var emptyWorkspace = await client.Rest.BatchWorkspacesAsync([new WorkspaceRecord("", "Ops", null)], [BatchOperationKind.Upsert]);
        using var emptyWorkspaceBody = JsonDocument.Parse(handler.Requests.Last(request => request.Uri.AbsolutePath.EndsWith("/batch", StringComparison.Ordinal)).Body!);
        Assert.False(emptyWorkspaceBody.RootElement.GetProperty("operations")[0].TryGetProperty("workspaceId", out _));
        Assert.Equal("generated-workspace", emptyWorkspace[0].Result!.Id);

        var existingWorkspace = await client.Rest.BatchWorkspacesAsync([new WorkspaceRecord("w1", "Ops", null)], [BatchOperationKind.Upsert]);
        using var existingWorkspaceBody = JsonDocument.Parse(handler.Requests.Last(request => request.Uri.AbsolutePath.EndsWith("/batch", StringComparison.Ordinal)).Body!);
        Assert.Equal("w1", existingWorkspaceBody.RootElement.GetProperty("operations")[0].GetProperty("workspaceId").GetString());
        Assert.Equal("w1", existingWorkspace[0].Result!.Id);

        var newWorkspace = await client.Rest.BatchWorkspacesAsync([new WorkspaceRecord("w2", "Sales", null)], [BatchOperationKind.Upsert]);
        Assert.Equal("w2", newWorkspace[0].Result!.Id);

        var deletedWorkspace = await client.Rest.BatchWorkspacesAsync([new WorkspaceRecord("deleted", "Ops", null)], [BatchOperationKind.Upsert]);
        Assert.Equal("id: already exists", deletedWorkspace[0].Error);

        var emptyList = await client.Rest.BatchListsAsync([new AgentConnectLibrary.Rest.ListRecord("w1", "", "Tasks", null, Schemas.Amount())], [BatchOperationKind.Upsert]);
        using var emptyListBody = JsonDocument.Parse(handler.Requests.Last(request => request.Uri.AbsolutePath.EndsWith("/batch", StringComparison.Ordinal)).Body!);
        Assert.False(emptyListBody.RootElement.GetProperty("operations")[0].TryGetProperty("listId", out _));
        Assert.Equal("generated-list", emptyList[0].Result!.Id);

        var existingList = await client.Rest.BatchListsAsync([new AgentConnectLibrary.Rest.ListRecord("w1", "l1", "Tasks", null, Schemas.Amount())], [BatchOperationKind.Upsert]);
        using var existingListBody = JsonDocument.Parse(handler.Requests.Last(request => request.Uri.AbsolutePath.EndsWith("/batch", StringComparison.Ordinal)).Body!);
        Assert.Equal("l1", existingListBody.RootElement.GetProperty("operations")[0].GetProperty("listId").GetString());
        Assert.Equal("l1", existingList[0].Result!.Id);

        var newList = await client.Rest.BatchListsAsync([new AgentConnectLibrary.Rest.ListRecord("w1", "l2", "Notes", null, Schemas.Amount())], [BatchOperationKind.Upsert]);
        Assert.Equal("l2", newList[0].Result!.Id);

        var deletedList = await client.Rest.BatchListsAsync([new AgentConnectLibrary.Rest.ListRecord("w1", "deleted", "Tasks", null, Schemas.Amount())], [BatchOperationKind.Upsert]);
        Assert.Equal("id: already exists", deletedList[0].Error);
    }

    [Fact]
    [Trait("Spec", "T-92")]
    public async Task T_92_GetList_ReturnsSchema_AndUnchanged404()
    {
        var handler = new StandInHandler
        {
            OnRequest = (request, _) =>
            {
                if (request.Uri.AbsolutePath.Contains("/mcp", StringComparison.Ordinal))
                {
                    if (request.Body?.Contains("missing", StringComparison.Ordinal) == true)
                    {
                        return Task.FromResult(McpStub.ToolText(request.Body, "$: not found", isError: true));
                    }

                    return Task.FromResult(McpStub.Respond(request.Body, _ => Payloads.ListWithSchema));
                }

                if (request.Uri.AbsolutePath.EndsWith("/missing", StringComparison.Ordinal))
                {
                    return Task.FromResult(StandInHandler.Error(404, "$: not found"));
                }

                return Task.FromResult(StandInHandler.Json(Payloads.ListWithSchema));
            },
        };
        using var client = Clients.Create(handler);
        var rest = await client.Rest.GetListAsync("w1", "l1");
        Assert.True(rest.IsSuccess);
        Assert.Equal("l1", rest.Result!.Id);
        Assert.Equal("Tasks", rest.Result.Name);
        Assert.Equal("Work", rest.Result.Description);
        Assert.Equal(1, rest.Result.SchemaVersion);
        Assert.NotNull(rest.Result.ejs);
        Assert.Equal("GET", handler.Requests[0].Method.Method);
        Assert.Equal("workspaces/w1/lists/l1", Clients.EscapedPath(handler.Requests[0].Uri));

        var mcp = await client.Mcp.GetListAsync("w1", "l1");
        Assert.Equal(Payloads.EasySchema, mcp.Schema);
        var arguments = ToolArguments(handler.Requests.Last(request => request.Body?.Contains("\"tools/call\"", StringComparison.Ordinal) == true).Body!);
        Assert.Equal("w1", arguments.GetProperty("workspaceId").GetString());
        Assert.Equal("l1", arguments.GetProperty("listId").GetString());

        var missing = await client.Rest.GetListAsync("w1", "missing");
        Assert.False(missing.IsSuccess);
        Assert.Equal("$: not found", missing.Error);
        var mcpMissing = await Assert.ThrowsAsync<AgentConnectException>(() => client.Mcp.GetListAsync("w1", "missing"));
        Assert.Equal("$: not found", mcpMissing.Message);
    }

    [Fact]
    [Trait("Spec", "T-93")]
    public async Task T_93_UpdateListSchema_AndBatchSerializeFailure()
    {
        const string SchemaError = "age/type: unknown type (types are case-sensitive, e.g. Int32)";
        var handler = new StandInHandler
        {
            OnRequest = (request, _) =>
            {
                if (request.Uri.AbsolutePath.Contains("/mcp", StringComparison.Ordinal))
                {
                    if (request.Body?.Contains("\"Bad\"", StringComparison.Ordinal) == true)
                    {
                        return Task.FromResult(McpStub.ToolText(request.Body, SchemaError, isError: true));
                    }

                    return Task.FromResult(McpStub.Respond(request.Body, _ => """{"id":"l1","name":"Archive","schemaVersion":4}"""));
                }

                if (request.Body?.Contains("\"name\":\"Bad\"", StringComparison.Ordinal) == true)
                {
                    return Task.FromResult(StandInHandler.Error(400, SchemaError));
                }

                return Task.FromResult(StandInHandler.Json("""{"id":"l1","name":"Archive","schemaVersion":4}"""));
            },
        };
        using var client = Clients.Create(handler);
        var schema = Schemas.Amount();
        var compact = Schemas.Compact(schema);
        var updated = await client.Rest.UpdateListAsync("w1", "l1", "Archive", ejs: schema);
        Assert.True(updated.IsSuccess);
        Assert.Equal(4, updated.Result!.SchemaVersion);
        Assert.Null(updated.Result.ejs);
        using var restBody = JsonDocument.Parse(handler.Requests[0].Body!);
        Assert.Equal("Archive", restBody.RootElement.GetProperty("name").GetString());
        Assert.Equal(compact, restBody.RootElement.GetProperty("schema").GetRawText());

        var mcp = await client.Mcp.UpdateListAsync("w1", "l1", name: "Archive", schema: JsonValues.Parse(compact));
        Assert.Equal(4, mcp.SchemaVersion);
        Assert.Null(mcp.Schema);
        var mcpArgs = ToolArguments(handler.Requests.Last(request => request.Body?.Contains("\"tools/call\"", StringComparison.Ordinal) == true).Body!);
        Assert.Equal("Archive", mcpArgs.GetProperty("name").GetString());
        Assert.Equal(JsonValueKind.Object, mcpArgs.GetProperty("schema").ValueKind);

        var restInvalid = await client.Rest.UpdateListAsync("w1", "l1", "Bad", ejs: schema);
        Assert.False(restInvalid.IsSuccess);
        Assert.Equal(SchemaError, restInvalid.Error);
        var mcpInvalid = await Assert.ThrowsAsync<AgentConnectException>(() => client.Mcp.UpdateListAsync("w1", "l1", name: "Bad", schema: JsonValues.Parse(compact)));
        Assert.Equal(SchemaError, mcpInvalid.Message);

        var before = handler.Requests.Count;
        var service = new EasyJsonSchemaService();
        Assert.False(service.SerializeEasyJsonSchema(Schemas.Invalid(), out var serializeError, writeIndented: false));
        var batch = await client.Rest.BatchListsAsync(
            [
                new AgentConnectLibrary.Rest.ListRecord("w1", "l1", "Tasks", null, schema),
                new AgentConnectLibrary.Rest.ListRecord("w1", "l2", "Notes", null, Schemas.Invalid()),
            ],
            [BatchOperationKind.Upsert, BatchOperationKind.Upsert]);
        Assert.Equal(2, batch.Count);
        Assert.All(batch, entry =>
        {
            Assert.False(entry.IsSuccess);
            Assert.Null(entry.Result);
            Assert.Equal("operations[1].schema: " + serializeError, entry.Error);
        });
        Assert.Equal(before, handler.Requests.Count);
    }

    #region private

    private bool handlerFlag;

    private static JsonElement ToolArguments(string body)
    {
        using var document = JsonDocument.Parse(body);
        return document.RootElement.GetProperty("params").GetProperty("arguments").Clone();
    }

    private static string[] Names(Type type)
    {
        return type.GetProperties(BindingFlags.Instance | BindingFlags.Public)
            .Select(property => property.Name)
            .Order(StringComparer.Ordinal)
            .ToArray();
    }

    #endregion
}
