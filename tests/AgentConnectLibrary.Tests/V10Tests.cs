using System.Reflection;
using System.Text.Json;

namespace AgentConnectLibrary.Tests;

public sealed class V10Tests
{
    [Fact]
    [Trait("Spec", "T-53")]
    public void T_53_RestSurface_IsServices()
    {
        Assert.Equal("AgentConnectLibrary", typeof(Services).Namespace);
        Assert.Equal(typeof(Services), typeof(AgentConnectClient).GetProperty("Rest")!.PropertyType);
        string[] names =
        [
            "AddMemberAsync", "AddWorkspaceMemberAsync", "ChangeWorkspaceRoleAsync", "CreateListAsync",
            "CreateTenantAsync", "CreateWorkspaceAsync", "DeleteItemAsync", "DeleteListAsync", "DeleteMemberAsync",
            "DeleteTenantAsync", "DeleteWorkspaceAsync", "GetItemAsync", "GetListAsync", "GetTenantAsync",
            "ListListsAsync", "ListMembersAsync", "ListTenantsAsync", "ListWorkspaceMembersAsync", "ListWorkspacesAsync",
            "QueryItemsAsync", "RegenerateTokenAsync", "RemoveWorkspaceMemberAsync", "ResumeTenantAsync",
            "SendMemberInvitationAsync", "SendTenantInvitationAsync", "SendTokenAsync", "SetTenantOwnerAsync",
            "SuspendTenantAsync", "UpdateListAsync", "UpdateTenantAsync", "UpdateWorkspaceAsync",
            "UpsertItemAsync",
        ];
        var actual = typeof(Services).GetMethods(BindingFlags.Instance | BindingFlags.Public | BindingFlags.DeclaredOnly)
            .Where(method => method.Name.EndsWith("Async", StringComparison.Ordinal) && !method.Name.StartsWith("Batch", StringComparison.Ordinal))
            .Select(method => method.Name)
            .Order(StringComparer.Ordinal)
            .ToArray();
        Assert.Equal(names.Order(StringComparer.Ordinal), actual);
        var deleteItem = typeof(Services).GetMethod("DeleteItemAsync")!;
        Assert.Equal("workplaceId", deleteItem.GetParameters()[0].Name);
        var query = typeof(Services).GetMethod("QueryItemsAsync")!;
        Assert.Equal("id", query.GetParameters()[1].Name);
    }

    [Fact]
    [Trait("Spec", "T-54")]
    public void T_54_Rest_IsClientProperty()
    {
        using var client = Clients.Create(new StandInHandler());
        Assert.IsType<Services>(client.Rest);
    }

    [Fact]
    [Trait("Spec", "T-55")]
    public void T_55_McpSurface_Unchanged()
    {
        Assert.Equal(18, typeof(AgentConnectMcp).GetMethods(BindingFlags.Instance | BindingFlags.Public | BindingFlags.DeclaredOnly)
            .Count(method => typeof(Task).IsAssignableFrom(method.ReturnType)));
        Assert.Equal("AgentConnectLibrary", typeof(AgentConnectLibrary.ListRecord).Namespace);
    }

    [Fact]
    [Trait("Spec", "T-56")]
    public void T_56_Dependencies_ArePinnedSubmodules()
    {
        var root = FindRoot();
        var modules = File.ReadAllText(Path.Combine(root, ".gitmodules"));
        Assert.Contains("external/EasyJsonSchema", modules, StringComparison.Ordinal);
        Assert.Contains("external/DynamicTable", modules, StringComparison.Ordinal);
        Assert.True(File.Exists(Path.Combine(root, "external", "EasyJsonSchema", "src", "EasyJsonSchema", "EasyJsonSchema.csproj")));
        Assert.True(File.Exists(Path.Combine(root, "external", "DynamicTable", "Table", "Table", "Table.csproj")));
    }

    [Fact]
    [Trait("Spec", "T-57")]
    public async Task T_57_EntityMethods_FillModelRecords()
    {
        var handler = new StandInHandler { OnRequest = (request, _) => Task.FromResult(Payloads.Rest(request)) };
        using var client = Clients.Create(handler);
        var tenant = await client.Rest.GetTenantAsync();
        Assert.Equal("t1", tenant.Result!.Id);
        Assert.Equal("ann@example.com", tenant.Result.FirstMemberId);
        Assert.Equal("Main", tenant.Result.Description);
        var created = await client.Rest.CreateTenantAsync("Acme", "ann@example.com");
        Assert.Equal("once", created.Result!.Token);
        var member = await client.Rest.AddMemberAsync("ann@example.com");
        Assert.Equal("plain-token", member.Result!.Token);
        var workspace = await client.Rest.CreateWorkspaceAsync("Ops", "Desk");
        Assert.Equal("w1", workspace.Result!.Id);
        var members = await client.Rest.ListWorkspaceMembersAsync<WorkspaceMemberRecord>("w1");
        Assert.Equal(WorkspaceRole.WorkspaceRead, members.Result![0].Role);
    }

    [Fact]
    [Trait("Spec", "T-58")]
    public void T_58_RestRecords_AreInRestNamespace()
    {
        Assert.Equal("AgentConnectLibrary.Rest", typeof(TenantRecord).Namespace);
        Assert.Equal("AgentConnectLibrary.Rest", typeof(MemberRecord).Namespace);
        Assert.Equal("AgentConnectLibrary.Rest", typeof(WorkspaceRecord).Namespace);
        Assert.Equal("AgentConnectLibrary.Rest", typeof(WorkspaceMemberRecord).Namespace);
        Assert.Equal("AgentConnectLibrary.Rest", typeof(AgentConnectLibrary.Rest.ListRecord).Namespace);
        Assert.Equal("AgentConnectLibrary", typeof(AgentConnectLibrary.ListRecord).Namespace);
        Assert.Equal("AgentConnectLibrary.Rest", typeof(ItemRecord).Namespace);
        Assert.Equal("AgentConnectLibrary", typeof(AgentConnectLibrary.ListRecord).Namespace);
        Assert.NotNull(typeof(TenantRecord).GetProperty("Token"));
        Assert.NotNull(typeof(TenantRecord).GetProperty("Description"));
        Assert.Null(typeof(MemberRecord).GetProperty("Id"));
        Assert.Null(typeof(Member).GetProperty("Id"));
        Assert.Equal("ejs", typeof(AgentConnectLibrary.Rest.ListRecord).GetProperties().Single(property => property.Name == "ejs").Name);
    }

    [Fact]
    [Trait("Spec", "T-59")]
    public async Task T_59_ListRecord_ReturnsWhatTheServerReturns()
    {
        var page = "{\"lists\":[{\"id\":\"l1\",\"name\":\"Tasks\",\"schemaVersion\":2,\"description\":\"Work\",\"schema\":" + Payloads.EasySchema + "}]}";
        var handler = new StandInHandler
        {
            OnRequest = (request, _) =>
            {
                if (request.Method == HttpMethod.Get && request.Uri.AbsolutePath.EndsWith("/lists", StringComparison.Ordinal))
                {
                    return Task.FromResult(StandInHandler.Json(page));
                }

                if (request.Method == HttpMethod.Get && request.Uri.AbsolutePath.EndsWith("/lists/l1", StringComparison.Ordinal))
                {
                    return Task.FromResult(StandInHandler.Json(Payloads.ListWithSchema));
                }

                if (request.Method == HttpMethod.Post && request.Uri.AbsolutePath.EndsWith("/batch", StringComparison.Ordinal))
                {
                    using var document = JsonDocument.Parse(request.Body!);
                    var operation = document.RootElement.GetProperty("operations")[0];
                    if (operation.GetProperty("op").GetString() == "get")
                    {
                        return Task.FromResult(StandInHandler.Json("{\"results\":[{\"index\":0,\"status\":200,\"result\":" + Payloads.ListWithSchema + "}]}"));
                    }

                    return Task.FromResult(StandInHandler.Json("{\"results\":[{\"index\":0,\"status\":200,\"result\":" + Payloads.SchemaOnlyUpsert + "}]}"));
                }

                return Task.FromResult(StandInHandler.Json(Payloads.List));
            },
        };
        using var client = Clients.Create(handler);
        var listed = await client.Rest.ListListsAsync<ListRecord>("w1");
        Assert.Equal("Tasks", listed.Result![0].Name);
        Assert.NotNull(listed.Result[0].ejs);
        var got = await client.Rest.GetListAsync("w1", "l1");
        Assert.Equal("Tasks", got.Result!.Name);
        Assert.NotNull(got.Result.ejs);
        var created = await client.Rest.CreateListAsync("w1", "Tasks", Schemas.Amount(), "Work");
        Assert.Null(created.Result!.ejs);
        var updated = await client.Rest.UpdateListAsync("w1", "l1", "Tasks");
        Assert.Equal("Tasks", updated.Result!.Name);
        Assert.Null(updated.Result.ejs);
        var batchGet = await client.Rest.BatchListsAsync([new AgentConnectLibrary.Rest.ListRecord("w1", "l1", "Tasks", "Work", null, 1)], [BatchOperationKind.Get]);
        Assert.NotNull(batchGet[0].Result!.ejs);
        var schemaOnly = await client.Rest.BatchListsAsync(
            [new AgentConnectLibrary.Rest.ListRecord("w1", "l1", "", null, Schemas.Amount())],
            [BatchOperationKind.Upsert]);
        using var upsertBody = JsonDocument.Parse(handler.Requests[^1].Body!);
        var upsert = upsertBody.RootElement.GetProperty("operations")[0];
        Assert.Equal("l1", upsert.GetProperty("listId").GetString());
        Assert.Equal(Schemas.Compact(Schemas.Amount()), upsert.GetProperty("schema").GetRawText());
        Assert.False(upsert.TryGetProperty("name", out _));
        Assert.False(upsert.TryGetProperty("description", out _));
        Assert.Equal("", schemaOnly[0].Result!.Id);
        Assert.Equal("", schemaOnly[0].Result!.Name);
        Assert.NotNull(schemaOnly[0].Result!.ejs);
        Assert.Equal(3, schemaOnly[0].Result!.SchemaVersion);

        var named = await client.Rest.BatchListsAsync(
            [new AgentConnectLibrary.Rest.ListRecord("w1", "", "Tasks", "Work", Schemas.Amount())],
            [BatchOperationKind.Upsert]);
        using var namedBody = JsonDocument.Parse(handler.Requests[^1].Body!);
        var namedOp = namedBody.RootElement.GetProperty("operations")[0];
        Assert.Equal("Tasks", namedOp.GetProperty("name").GetString());
        Assert.Equal("Work", namedOp.GetProperty("description").GetString());
        Assert.False(namedOp.TryGetProperty("listId", out _));
        Assert.True(named[0].IsSuccess);
    }

    [Fact]
    [Trait("Spec", "T-60")]
    public void T_60_QueryBuilder_BuildsFilterAndSort()
    {
        var options = Query.For<MemberRecord>().Where(m => m.Email, FilterOperator.StartsWith, "ann").OrderBy(m => m.Email, SortDirection.Descending).Build();
        var filter = Assert.Single(options.Filters);
        Assert.Equal("email", filter.Path);
        Assert.Equal(FilterOperator.StartsWith, filter.Op);
        Assert.Equal("ann", filter.Value.GetString());
        Assert.True(options.OrderBy!.Desc);
        Assert.Throws<ArgumentException>(() => Query.For<MemberRecord>().Where(" ", FilterOperator.Eq, "x"));
        Assert.Throws<ArgumentException>(() => Query.For<MemberRecord>().Where(m => m.Email + "x", FilterOperator.Eq, "x"));
    }

    [Fact]
    [Trait("Spec", "T-61")]
    public async Task T_61_ListTenants_FiltersAndSortsInTheLibrary()
    {
        const string Page = """{"tenants":[{"id":"t2","name":"Other","status":"Active","pageSizeDefault":50,"pageSizeMax":500,"firstMemberId":"bob@example.com"},{"id":"t1","name":"Acme","status":"Active","pageSizeDefault":100,"pageSizeMax":1000,"firstMemberId":"ann@example.com"}]}""";
        var handler = new StandInHandler { OnRequest = (_, _) => Task.FromResult(StandInHandler.Json(Page)) };
        using var client = Clients.Create(handler);
        var filtered = await client.Rest.ListTenantsAsync(Query.For<TenantRecord>().Where(t => t.Name, FilterOperator.Eq, "Acme"));
        Assert.Equal("Acme", Assert.Single(filtered.Result!).Name);
        var sorted = await client.Rest.ListTenantsAsync(Query.For<TenantRecord>().OrderBy(t => t.Name));
        Assert.Equal(["Acme", "Other"], sorted.Result!.Select(tenant => tenant.Name));
        Assert.All(handler.Requests, request => Assert.False(Clients.Query(request.Uri).ContainsKey("query")));
    }

    [Fact]
    [Trait("Spec", "T-62")]
    public async Task T_62_ServerSupportedFilters_AreSentInQuery()
    {
        var handler = new StandInHandler { OnRequest = (request, _) => Task.FromResult(Payloads.Rest(request)) };
        using var client = Clients.Create(handler);
        await client.Rest.ListMembersAsync(Query.For<MemberRecord>().Where(m => m.Email, FilterOperator.StartsWith, "ann").OrderBy(m => m.Email));
        await client.Rest.ListWorkspacesAsync(Query.For<WorkspaceRecord>().Where(w => w.Name, FilterOperator.Eq, "Ops").OrderBy(w => w.Name));
        await client.Rest.ListWorkspaceMembersAsync("w1", Query.For<WorkspaceMemberRecord>().Where(m => m.Email, FilterOperator.Eq, "ann@example.com").OrderBy(m => m.Email));
        await client.Rest.ListListsAsync("w1", Query.For<AgentConnectLibrary.Rest.ListRecord>().Where(l => l.Name, FilterOperator.Eq, "Tasks").OrderBy(l => l.Name));
        await client.Rest.QueryItemsAsync("w1", "l1", new DynamicTable(), qob: Query.For<ItemRecord>().Where("DueDate", FilterOperator.Eq, "x"));
        foreach (var request in handler.Requests)
        {
            var query = Clients.Query(request.Uri);
            Assert.True(query.ContainsKey("query"));
            using var document = JsonDocument.Parse(query["query"]);
            Assert.True(document.RootElement.TryGetProperty("where", out _));
        }
    }

    [Fact]
    [Trait("Spec", "T-63")]
    public async Task T_63_ListWorkspaces_ReadsEveryPage()
    {
        var calls = 0;
        var handler = new StandInHandler
        {
            OnRequest = (_, _) =>
            {
                var n = Interlocked.Increment(ref calls);
                var body = n switch
                {
                    1 => """{"workspaces":[{"id":"w1","name":"A"}],"continuation":"c1"}""",
                    2 => """{"workspaces":[{"id":"w2","name":"B"}],"continuation":"c2"}""",
                    _ => """{"workspaces":[{"id":"w3","name":"C"}]}""",
                };
                return Task.FromResult(StandInHandler.Json(body));
            },
        };
        using var client = Clients.Create(handler);
        var result = await client.Rest.ListWorkspacesAsync<WorkspaceRecord>();
        Assert.Equal(["w1", "w2", "w3"], result.Result!.Select(workspace => workspace.Id));
        Assert.Equal(3, handler.Requests.Count);
    }

    [Fact]
    [Trait("Spec", "T-64")]
    public async Task T_64_UnsupportedFields_AreFilteredByTheLibrary()
    {
        var handler = new StandInHandler
        {
            OnRequest = (request, _) =>
            {
                if (request.Uri.AbsolutePath.EndsWith("/members", StringComparison.Ordinal))
                {
                    return Task.FromResult(StandInHandler.Json("""{"members":[{"email":"ann@example.com","isTenantOwner":true,"invitationSent":true,"token":"keep"},{"email":"bob@example.com","isTenantOwner":false,"invitationSent":false}]}"""));
                }

                if (request.Uri.AbsolutePath.EndsWith("/tenants", StringComparison.Ordinal))
                {
                    return Task.FromResult(StandInHandler.Json("""{"tenants":[{"id":"t1","name":"Acme","description":"Main","status":"Active","pageSizeDefault":100,"pageSizeMax":1000,"firstMemberId":"ann@example.com"},{"id":"t2","name":"Other","status":"Active","pageSizeDefault":50,"pageSizeMax":500,"firstMemberId":"bob@example.com"}]}"""));
                }

                return Task.FromResult(Payloads.Rest(request));
            },
        };
        using var client = Clients.Create(handler);
        var result = await client.Rest.ListMembersAsync(Query.For<MemberRecord>().Where(m => m.Token, FilterOperator.Eq, "keep"));
        Assert.Equal("ann@example.com", Assert.Single(result.Result!).Email);
        Assert.False(Clients.Query(handler.Requests[0].Uri).ContainsKey("query"));
        var tenants = await client.Rest.ListTenantsAsync(Query.For<TenantRecord>().Where(t => t.Description, FilterOperator.Eq, "Main"));
        Assert.Equal("Acme", Assert.Single(tenants.Result!).Name);
    }

    [Fact]
    [Trait("Spec", "T-65")]
    public async Task T_65_WrongBuilderType_Throws_QueryItemsAcceptsAnyT()
    {
        var handler = new StandInHandler { OnRequest = (request, _) => Task.FromResult(Payloads.Rest(request)) };
        using var client = Clients.Create(handler);
        await Assert.ThrowsAsync<ArgumentException>(() => client.Rest.ListMembersAsync(Query.For<TenantRecord>()));
        Assert.Empty(handler.Requests);
        var table = new DynamicTable();
        table.columns.NewColumn("amount", TypeCode.Decimal);
        var queried = await client.Rest.QueryItemsAsync("w1", "l1", table, qob: Query.For<ItemShape>().Where(x => x.DueDate, FilterOperator.Eq, "soon"));
        Assert.True(queried.IsSuccess);
        Assert.Contains("DueDate", Clients.Query(handler.Requests[0].Uri)["query"], StringComparison.Ordinal);
    }

    [Fact]
    [Trait("Spec", "T-66")]
    public async Task T_66_OrderBy_OrdersTheReturnedList()
    {
        var handler = new StandInHandler
        {
            OnRequest = (_, _) => Task.FromResult(StandInHandler.Json("""{"workspaces":[{"id":"w2","name":"B"},{"id":"w1","name":"A"}]}""")),
        };
        using var client = Clients.Create(handler);
        var result = await client.Rest.ListWorkspacesAsync(Query.For<WorkspaceRecord>().OrderBy(w => w.Id));
        Assert.Equal(["w1", "w2"], result.Result!.Select(workspace => workspace.Id));
    }

    [Fact]
    [Trait("Spec", "T-67")]
    public async Task T_67_ItemPaths_KeepCase_EntityPathsAreLowercased()
    {
        var handler = new StandInHandler { OnRequest = (request, _) => Task.FromResult(Payloads.Rest(request)) };
        using var client = Clients.Create(handler);
        await client.Rest.QueryItemsAsync("w1", "l1", new DynamicTable(), qob: Query.For<ItemShape>().Where(x => x.DueDate, FilterOperator.Lt, "x"));
        await client.Rest.QueryItemsAsync("w1", "l1", new DynamicTable(), qob: Query.For<ItemShape>().Where("DueDate", FilterOperator.Eq, "x"));
        await client.Rest.ListMembersAsync(Query.For<MemberRecord>().Where(m => m.Email, FilterOperator.Eq, "ann@example.com"));
        Assert.Contains("DueDate", Clients.Query(handler.Requests[0].Uri)["query"], StringComparison.Ordinal);
        Assert.Contains("DueDate", Clients.Query(handler.Requests[1].Uri)["query"], StringComparison.Ordinal);
        Assert.Contains("\"path\":\"email\"", Clients.Query(handler.Requests[2].Uri)["query"], StringComparison.Ordinal);
    }

    [Fact]
    [Trait("Spec", "T-68")]
    public async Task T_68_QueryItems_FillsTableFromSchema()
    {
        var schema = Schemas.Amount();
        var table = schema.ToTable();
        table.columns.NewColumn("id");
        table.columns.NewColumn("schemaversion", TypeCode.Int32);
        table.columns.NewColumn("data");
        const string Page = """{"items":[{"id":"i1","schemaVersion":3,"data":{"amount":1.2300,"when":"2026-11-25T10:00:00","tags":["a"],"note":"n"}}]}""";
        var handler = new StandInHandler { OnRequest = (_, _) => Task.FromResult(StandInHandler.Json(Page)) };
        using var client = Clients.Create(handler);
        var result = await client.Rest.QueryItemsAsync<ItemRecord>("w1", "l1", table);
        Assert.True(result.IsSuccess);
        var row = Assert.Single(table.rows);
        Assert.Equal("i1", row.GetField<string>("id"));
        Assert.Equal(3, row.GetField<int>("schemaversion"));
        Assert.Contains("1.2300", row.GetField<string>("data"), StringComparison.Ordinal);
        Assert.Equal(1.2300m, row.GetField<decimal>("amount"));
        Assert.Contains("2026-11-25T10:00:00", row.GetField<string>("data"), StringComparison.Ordinal);
        Assert.Contains("[\"a\"]", row.GetField<string>("tags"), StringComparison.Ordinal);
    }

    [Fact]
    [Trait("Spec", "T-69")]
    public async Task T_69_GetItem_FillsCallerRow()
    {
        var table = Schemas.Amount().ToTable();
        table.columns.NewColumn("id");
        var row = table.rows.NewRow();
        var handler = new StandInHandler { OnRequest = (_, _) => Task.FromResult(StandInHandler.Json("""{"id":"i1","schemaVersion":1,"data":{"amount":2.5,"note":"n"}}""")) };
        using var client = Clients.Create(handler);
        var result = await client.Rest.GetItemAsync("w1", "l1", "i1", row);
        Assert.Equal(row.RowNo, result.Result!.RowNo);
        Assert.Equal("i1", row.GetField<string>("id"));
        Assert.Equal(2.5m, row.GetField<decimal>("amount"));
    }

    [Fact]
    [Trait("Spec", "T-70")]
    public async Task T_70_UpsertItem_OmitsSystemColumns()
    {
        var table = new DynamicTable();
        table.columns.NewColumn("id");
        table.columns.NewColumn("schemaversion", TypeCode.Int32);
        table.columns.NewColumn("data");
        table.columns.NewColumn("note");
        var row = table.rows.NewRow();
        row.SetField("id", "i1");
        row.SetField("schemaversion", 1);
        row.SetField("data", "{}");
        row.SetField("note", "hello");
        var handler = new StandInHandler { OnRequest = (_, _) => Task.FromResult(StandInHandler.Json(Payloads.ItemUpserted)) };
        using var client = Clients.Create(handler);
        var result = await client.Rest.UpsertItemAsync("w1", "l1", "i1", row);
        Assert.Equal(1, result.Result);
        Assert.Equal("""{"note":"hello"}""", handler.Requests[0].Body);
    }

    [Fact]
    [Trait("Spec", "T-71")]
    public async Task T_71_SchemaFilter_IsInsideQuery()
    {
        var handler = new StandInHandler { OnRequest = (_, _) => Task.FromResult(StandInHandler.Json("""{"items":[]}""")) };
        using var client = Clients.Create(handler);
        await client.Rest.QueryItemsAsync<ItemRecord>("w1", "l1", new DynamicTable(), SchemaVersionFilter.Eq(2));
        await client.Rest.QueryItemsAsync<ItemRecord>("w1", "l1", new DynamicTable(), SchemaVersionFilter.BelowCurrent);
        var first = Clients.Query(handler.Requests[0].Uri);
        Assert.False(first.ContainsKey("schemaVersion"));
        using var document = JsonDocument.Parse(first["query"]);
        Assert.Equal(2, document.RootElement.GetProperty("schemaVersion").GetProperty("eq").GetInt32());
        using var below = JsonDocument.Parse(Clients.Query(handler.Requests[1].Uri)["query"]);
        Assert.True(below.RootElement.GetProperty("schemaVersion").GetProperty("belowCurrent").GetBoolean());
    }

    [Fact]
    [Trait("Spec", "T-72")]
    public async Task T_72_Batch_SendsOneCallWithMixedOps()
    {
        var handler = new StandInHandler { OnRequest = (request, _) => Task.FromResult(Payloads.Rest(request)) };
        using var client = Clients.Create(handler);
        var result = await client.Rest.BatchWorkspacesAsync(
            [new WorkspaceRecord("", "Ops", null), new WorkspaceRecord("w1", "Ops", null), new WorkspaceRecord("w1", "Ops", null)],
            [BatchOperationKind.Upsert, BatchOperationKind.Get, BatchOperationKind.Delete]);
        Assert.Equal(3, result.Count);
        var request = Assert.Single(handler.Requests);
        using var document = JsonDocument.Parse(request.Body!);
        var operations = document.RootElement.GetProperty("operations");
        Assert.Equal("upsert", operations[0].GetProperty("op").GetString());
        Assert.Equal("get", operations[1].GetProperty("op").GetString());
        Assert.Equal("delete", operations[2].GetProperty("op").GetString());
        Assert.Equal("workspace", operations[0].GetProperty("type").GetString());
    }

    [Fact]
    public async Task BatchGetAndDelete_OmitNameDescriptionAndSchema()
    {
        var handler = new StandInHandler { OnRequest = (request, _) => Task.FromResult(Payloads.Rest(request)) };
        using var client = Clients.Create(handler);
        await client.Rest.BatchWorkspacesAsync(
            [
                new WorkspaceRecord("", "Ops", "Desk"),
                new WorkspaceRecord("w1", "Ops", "Desk"),
                new WorkspaceRecord("w1", "Ops", "Desk"),
            ],
            [BatchOperationKind.Upsert, BatchOperationKind.Get, BatchOperationKind.Delete]);
        await client.Rest.BatchListsAsync(
            [
                new AgentConnectLibrary.Rest.ListRecord("w1", "", "Tasks", "Work", null, 1),
                new AgentConnectLibrary.Rest.ListRecord("w1", "l1", "Tasks", "Work", null, 1),
                new AgentConnectLibrary.Rest.ListRecord("w1", "l1", "Tasks", "Work", null, 1),
            ],
            [BatchOperationKind.Upsert, BatchOperationKind.Get, BatchOperationKind.Delete]);

        using var workspaces = JsonDocument.Parse(handler.Requests[0].Body!);
        var workspaceOps = workspaces.RootElement.GetProperty("operations");
        Assert.Equal("Ops", workspaceOps[0].GetProperty("name").GetString());
        Assert.Equal("Desk", workspaceOps[0].GetProperty("description").GetString());
        AssertNoNameDescriptionOrSchema(workspaceOps[1]);
        AssertNoNameDescriptionOrSchema(workspaceOps[2]);

        using var lists = JsonDocument.Parse(handler.Requests[1].Body!);
        var listOps = lists.RootElement.GetProperty("operations");
        Assert.Equal("Tasks", listOps[0].GetProperty("name").GetString());
        Assert.Equal("Work", listOps[0].GetProperty("description").GetString());
        Assert.False(listOps[0].TryGetProperty("schema", out _));
        AssertNoNameDescriptionOrSchema(listOps[1]);
        AssertNoNameDescriptionOrSchema(listOps[2]);
    }

    [Fact]
    [Trait("Spec", "T-73")]
    public async Task T_73_BatchResults_UseRecordsAndToken()
    {
        var handler = new StandInHandler { OnRequest = (request, _) => Task.FromResult(Payloads.Rest(request)) };
        using var client = Clients.Create(handler);
        var members = await client.Rest.BatchMembersAsync([new MemberRecord("ann@example.com", true, false, null)], [BatchOperationKind.Upsert]);
        Assert.Equal("plain-token", members[0].Result!.Token);
        using var document = JsonDocument.Parse(handler.Requests[0].Body!);
        Assert.False(document.RootElement.GetProperty("operations")[0].TryGetProperty("isTenantOwner", out _));
        var failed = new StandInHandler
        {
            OnRequest = (_, _) => Task.FromResult(StandInHandler.Json("""{"results":[{"index":0,"status":400,"error":"email: required"}]}""")),
        };
        using var bad = Clients.Create(failed);
        var error = await bad.Rest.BatchMembersAsync([new MemberRecord("ann@example.com", false, false, null)], [BatchOperationKind.Upsert]);
        Assert.Equal("email: required", error[0].Error);
    }

    [Fact]
    [Trait("Spec", "T-74")]
    public async Task T_74_ItemBatch_UsesIdColumnAndReturnsRows()
    {
        var table = new DynamicTable();
        table.columns.NewColumn("id");
        table.columns.NewColumn("note");
        var row = table.rows.NewRow();
        row.SetField("id", "i1");
        row.SetField("note", "n");
        var handler = new StandInHandler { OnRequest = (request, _) => Task.FromResult(Payloads.Rest(request)) };
        using var client = Clients.Create(handler);
        var result = await client.Rest.BatchItemsAsync("w1", "l1", table, [BatchOperationKind.Upsert]);
        Assert.Equal(row.RowNo, result[0].Result!.RowNo);
        using var document = JsonDocument.Parse(handler.Requests[0].Body!);
        Assert.Equal("i1", document.RootElement.GetProperty("operations")[0].GetProperty("itemId").GetString());
        Assert.Equal("n", document.RootElement.GetProperty("operations")[0].GetProperty("data").GetProperty("note").GetString());
    }

    [Fact]
    [Trait("Spec", "T-75")]
    public async Task T_75_PlatformOperator_SendsAdminKey()
    {
        var handler = new StandInHandler { OnRequest = (request, _) => Task.FromResult(Payloads.Rest(request)) };
        using var client = Clients.Create(handler);
        await client.Rest.ListTenantsAsync<TenantRecord>();
        await client.Rest.CreateTenantAsync("Acme", "ann@example.com");
        await client.Rest.DeleteTenantAsync("t1");
        await client.Rest.SendTenantInvitationAsync("t1");
        await client.Rest.SuspendTenantAsync("t1");
        await client.Rest.ResumeTenantAsync("t1");
        Assert.All(handler.Requests, request =>
        {
            Assert.Equal("admin-key", request.AdminKey);
            Assert.Null(request.Authorization);
        });
    }

    [Fact]
    [Trait("Spec", "T-76")]
    public async Task T_76_CallFailures_ReturnServiceResult()
    {
        var handler = new StandInHandler { OnRequest = (_, _) => Task.FromResult(StandInHandler.Error(403, "$: not allowed")) };
        using var client = Clients.Create(handler);
        var forbidden = await client.Rest.GetTenantAsync();
        Assert.False(forbidden.IsSuccess);
        Assert.Equal("$: not allowed", forbidden.Error);

        using var cancel = new CancellationTokenSource();
        await cancel.CancelAsync();
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => client.Rest.GetTenantAsync(cancellationToken: cancel.Token));
        await Assert.ThrowsAsync<ArgumentException>(() => Clients.Create(new StandInHandler(), token: null).Rest.GetTenantAsync());
    }

    [Fact]
    [Trait("Spec", "T-77")]
    public async Task T_77_UpdateTenant_RejectsNameAndStatus()
    {
        var handler = new StandInHandler { OnRequest = (request, _) => Task.FromResult(Payloads.Rest(request)) };
        using var client = Clients.Create(handler);
        Assert.Equal("name: not supported", (await client.Rest.UpdateTenantAsync(name: "Acme")).Error);
        Assert.Equal("status: not supported", (await client.Rest.UpdateTenantAsync(status: "Active")).Error);
        Assert.Equal("name: not supported", (await client.Rest.UpdateTenantAsync(name: "Acme", status: "Active")).Error);
        Assert.Empty(handler.Requests);
        var updated = await client.Rest.UpdateTenantAsync(pageSizeDefault: 50);
        Assert.True(updated.IsSuccess);
        Assert.Single(handler.Requests);
        using var omitted = JsonDocument.Parse(handler.Requests[0].Body!);
        Assert.False(omitted.RootElement.TryGetProperty("description", out _));
        var described = await client.Rest.UpdateTenantAsync(description: "Main");
        Assert.True(described.IsSuccess);
        using var set = JsonDocument.Parse(handler.Requests[1].Body!);
        Assert.Equal("Main", set.RootElement.GetProperty("description").GetString());
        var cleared = await client.Rest.UpdateTenantAsync(clearDescription: true);
        Assert.True(cleared.IsSuccess);
        using var clearBody = JsonDocument.Parse(handler.Requests[2].Body!);
        Assert.Equal(JsonValueKind.Null, clearBody.RootElement.GetProperty("description").ValueKind);
        await Assert.ThrowsAsync<ArgumentException>(() => client.Rest.UpdateTenantAsync(description: "Main", clearDescription: true));
        Assert.Equal(3, handler.Requests.Count);
        using var missing = Clients.Create(new StandInHandler(), token: null);
        await Assert.ThrowsAsync<ArgumentException>(() => missing.Rest.UpdateTenantAsync(name: "Acme"));
        client.Timeout = TimeSpan.Zero;
        await Assert.ThrowsAsync<ArgumentOutOfRangeException>(() => client.Rest.UpdateTenantAsync(name: "Acme"));
        client.Timeout = TimeSpan.FromSeconds(30);
        await Assert.ThrowsAsync<ArgumentException>(() => client.Rest.UpdateTenantAsync(name: "Acme", description: "Main", clearDescription: true));
        Assert.Equal(3, handler.Requests.Count);
    }

    [Fact]
    [Trait("Spec", "T-78")]
    public void T_78_OldRestInterface_IsNotPublic()
    {
        Assert.False(typeof(AgentConnectClient).Assembly.GetType("AgentConnectLibrary.AgentConnectRest")!.IsPublic);
        var readme = File.ReadAllText(Path.Combine(FindRoot(), "README.md"));
        Assert.DoesNotContain("AgentConnectRest", readme, StringComparison.Ordinal);
    }

    [Fact]
    [Trait("Spec", "T-79")]
    public void T_79_LibraryVersion_Is012()
    {
        Assert.Contains("0.12.0", File.ReadAllText(Path.Combine(FindRoot(), "src", "AgentConnectLibrary", "AgentConnectLibrary.csproj")), StringComparison.Ordinal);
    }

    [Fact]
    [Trait("Spec", "T-80")]
    public async Task T_80_RestTests_UseServices()
    {
        var handler = new StandInHandler { OnRequest = (request, _) => Task.FromResult(Payloads.Rest(request)) };
        using var client = Clients.Create(handler);
        Assert.True((await client.Rest.GetTenantAsync()).IsSuccess);
    }

    [Fact]
    [Trait("Spec", "T-81")]
    public async Task T_81_Tokens_AreReturnedOnRecords()
    {
        var handler = new StandInHandler { OnRequest = (request, _) => Task.FromResult(Payloads.Rest(request)) };
        using var client = Clients.Create(handler);
        Assert.Equal("once", (await client.Rest.CreateTenantAsync("Acme", "ann@example.com")).Result!.Token);
        Assert.Equal("plain-token", (await client.Rest.AddMemberAsync("ann@example.com")).Result!.Token);
        var regenerated = await client.Rest.RegenerateTokenAsync("ann@example.com");
        Assert.Equal("new-token", regenerated.Result!.Token);
        Assert.Equal("ann@example.com", regenerated.Result.Email);
    }

    [Fact]
    [Trait("Spec", "T-82")]
    public async Task T_82_BatchWholeCallFailure_RepeatsError()
    {
        var handler = new StandInHandler { OnRequest = (_, _) => Task.FromResult(StandInHandler.Error(403, "$: tenant suspended")) };
        using var client = Clients.Create(handler);
        var members = await client.Rest.BatchMembersAsync(
            [new MemberRecord("ann@example.com", false, false, null), new MemberRecord("bob@example.com", false, false, null)],
            [BatchOperationKind.Get, BatchOperationKind.Get]);
        Assert.Equal(2, members.Count);
        Assert.All(members, entry => Assert.Equal("$: tenant suspended", entry.Error));
        var table = new DynamicTable();
        table.columns.NewColumn("id");
        table.rows.NewRow().SetField("id", "i1");
        table.rows.NewRow().SetField("id", "i2");
        var items = await client.Rest.BatchItemsAsync("w1", "l1", table, [BatchOperationKind.Get, BatchOperationKind.Get]);
        Assert.All(items, entry =>
        {
            Assert.False(entry.IsSuccess);
            Assert.Null(entry.Result);
            Assert.Equal("$: tenant suspended", entry.Error);
        });
        await Assert.ThrowsAsync<ArgumentException>(() => client.Rest.BatchMembersAsync([], []));
    }

    [Fact]
    [Trait("Spec", "T-83")]
    public async Task T_83_MemberBatch_DoesNotSendIsTenantOwner()
    {
        var handler = new StandInHandler { OnRequest = (request, _) => Task.FromResult(Payloads.Rest(request)) };
        using var client = Clients.Create(handler);
        await client.Rest.BatchMembersAsync(
            [new MemberRecord("ann@example.com", true, false, null), new MemberRecord("new@example.com", true, false, null)],
            [BatchOperationKind.Upsert, BatchOperationKind.Upsert]);
        Assert.DoesNotContain("isTenantOwner", handler.Requests[0].Body, StringComparison.Ordinal);
    }

    [Fact]
    [Trait("Spec", "T-84")]
    public async Task T_84_WorkspaceMemberSortAndInvalidClientFilter()
    {
        var handler = new StandInHandler
        {
            OnRequest = (_, _) => Task.FromResult(StandInHandler.Json("""{"members":[{"email":"bob@example.com","role":"WorkspaceRead"},{"email":"Ann@example.com","role":"WorkspaceRead"},{"email":"cara@example.com","role":"WorkspaceOwner"}]}""")),
        };
        using var client = Clients.Create(handler);
        var sorted = await client.Rest.ListWorkspaceMembersAsync("w1", Query.For<WorkspaceMemberRecord>().OrderBy(m => m.Role));
        var reads = sorted.Result!.Where(member => member.Role == WorkspaceRole.WorkspaceRead).Select(member => member.Email).ToArray();
        Assert.Equal(["Ann@example.com", "bob@example.com"], reads);
        var membersHandler = new StandInHandler
        {
            OnRequest = (_, _) => Task.FromResult(StandInHandler.Json("""{"members":[{"email":"bob@example.com","isTenantOwner":true,"invitationSent":true,"token":"same"},{"email":"Ann@example.com","isTenantOwner":true,"invitationSent":false,"token":"same"},{"email":"cara@example.com","isTenantOwner":false,"invitationSent":true,"token":"same"}]}""")),
        };
        using var membersClient = Clients.Create(membersHandler);
        var membersSorted = await membersClient.Rest.ListMembersAsync(Query.For<MemberRecord>().Where(m => m.Token, FilterOperator.Eq, "same").OrderBy(m => m.IsTenantOwner));
        var owners = membersSorted.Result!.Where(member => member.IsTenantOwner).Select(member => member.Email).ToArray();
        Assert.Equal(["Ann@example.com", "bob@example.com"], owners);
        var unknown = await client.Rest.ListMembersAsync(Query.For<MemberRecord>().Where("nope", FilterOperator.Eq, "x"));
        Assert.Equal("where[0].path: unknown property", unknown.Error);
        var rejecting = new StandInHandler
        {
            OnRequest = (_, _) => Task.FromResult(StandInHandler.Error(400, "where[0].op: not allowed for Boolean")),
        };
        using var rejectClient = Clients.Create(rejecting);
        var badOp = await rejectClient.Rest.ListMembersAsync(Query.For<MemberRecord>().Where(m => m.IsTenantOwner, FilterOperator.Contains, true));
        Assert.Equal("where[0].op: not allowed for Boolean", badOp.Error);
    }

    [Fact]
    [Trait("Spec", "T-85")]
    public async Task T_85_BatchOperations_NullUndefinedOrLength()
    {
        var handler = new StandInHandler();
        using var client = Clients.Create(handler);
        var members = new[] { new MemberRecord("ann@example.com", false, false, null) };
        await Assert.ThrowsAsync<ArgumentNullException>(() => client.Rest.BatchMembersAsync(members, null!));
        await Assert.ThrowsAsync<ArgumentException>(() => client.Rest.BatchMembersAsync(members, [(BatchOperationKind)99]));
        await Assert.ThrowsAsync<ArgumentException>(() => client.Rest.BatchMembersAsync(members, [BatchOperationKind.Get, BatchOperationKind.Get]));
        Assert.Empty(handler.Requests);
    }

    [Fact]
    [Trait("Spec", "T-86")]
    public void T_86_BatchMethods_HaveTheSpecSignatures()
    {
        Assert.NotNull(typeof(Services).GetMethod("BatchMembersAsync"));
        Assert.NotNull(typeof(Services).GetMethod("BatchWorkspacesAsync"));
        Assert.NotNull(typeof(Services).GetMethod("BatchListsAsync"));
        Assert.NotNull(typeof(Services).GetMethod("BatchItemsAsync"));
        Assert.Equal("members", typeof(Services).GetMethod("BatchMembersAsync")!.GetParameters()[0].Name);
        Assert.Equal("operations", typeof(Services).GetMethod("BatchMembersAsync")!.GetParameters()[1].Name);
    }

    [Fact]
    [Trait("Spec", "T-87")]
    public async Task T_87_NullBatchInputs_Throw()
    {
        var handler = new StandInHandler();
        using var client = Clients.Create(handler);
        await Assert.ThrowsAsync<ArgumentNullException>(() => client.Rest.BatchMembersAsync(null!, [BatchOperationKind.Get]));
        await Assert.ThrowsAsync<ArgumentNullException>(() => client.Rest.BatchWorkspacesAsync(null!, [BatchOperationKind.Get]));
        await Assert.ThrowsAsync<ArgumentNullException>(() => client.Rest.BatchListsAsync(null!, [BatchOperationKind.Get]));
        await Assert.ThrowsAsync<ArgumentNullException>(() => client.Rest.BatchItemsAsync("w1", "l1", null!, [BatchOperationKind.Get]));
        Assert.Empty(handler.Requests);
    }

    [Fact]
    [Trait("Spec", "T-88")]
    public async Task T_88_ItemBatch_ReturnsTheInputRows()
    {
        var table = new DynamicTable();
        table.columns.NewColumn("id");
        table.columns.NewColumn("schemaversion", TypeCode.Int32);
        table.columns.NewColumn("note");
        var get = table.rows.NewRow();
        get.SetField("id", "i1");
        var upsertWith = table.rows.NewRow();
        upsertWith.SetField("id", "i2");
        upsertWith.SetField("schemaversion", 1);
        var plain = new DynamicTable();
        plain.columns.NewColumn("id");
        plain.columns.NewColumn("note");
        var upsertWithout = plain.rows.NewRow();
        upsertWithout.SetField("id", "i3");
        var delete = table.rows.NewRow();
        delete.SetField("id", "i4");
        delete.SetField("note", "keep");
        var fail = table.rows.NewRow();
        fail.SetField("id", "missing");

        var mixed = new DynamicTable();
        mixed.columns.NewColumn("id");
        mixed.columns.NewColumn("schemaversion", TypeCode.Int32);
        mixed.columns.NewColumn("note");
        Copy(get, mixed.rows.NewRow());
        Copy(upsertWith, mixed.rows.NewRow());
        var noVersion = mixed.rows.NewRow();
        noVersion.SetField("id", "i3");
        Copy(delete, mixed.rows.NewRow());
        Copy(fail, mixed.rows.NewRow());

        var handler = new StandInHandler
        {
            OnRequest = (_, _) => Task.FromResult(StandInHandler.Json(
                """{"results":[{"index":0,"status":200,"result":{"id":"i1","schemaVersion":2,"data":{"note":"got"}}},{"index":1,"status":200,"result":{"id":"i2","schemaVersion":4}},{"index":2,"status":200,"result":{"id":"i3","schemaVersion":5}},{"index":3,"status":200,"result":{"deleted":true}},{"index":4,"status":404,"error":"item: not found"}]}""")),
        };
        using var client = Clients.Create(handler);
        var result = await client.Rest.BatchItemsAsync(
            "w1",
            "l1",
            mixed,
            [BatchOperationKind.Get, BatchOperationKind.Upsert, BatchOperationKind.Upsert, BatchOperationKind.Delete, BatchOperationKind.Get]);
        Assert.Equal(mixed.rows[0].RowNo, result[0].Result!.RowNo);
        Assert.Equal("got", mixed.rows[0].GetField<string>("note"));
        Assert.Equal(mixed.rows[1].RowNo, result[1].Result!.RowNo);
        Assert.Equal(4, mixed.rows[1].GetField<int>("schemaversion"));
        Assert.Equal(mixed.rows[2].RowNo, result[2].Result!.RowNo);
        Assert.False(mixed.rows[2].columns.ColumnExists("missing"));
        Assert.Equal(mixed.rows[3].RowNo, result[3].Result!.RowNo);
        Assert.Equal("keep", mixed.rows[3].GetField<string>("note"));
        Assert.False(result[4].IsSuccess);
        Assert.Null(result[4].Result);
    }

    #region private

    private static void AssertNoNameDescriptionOrSchema(JsonElement operation)
    {
        Assert.False(operation.TryGetProperty("name", out _));
        Assert.False(operation.TryGetProperty("description", out _));
        Assert.False(operation.TryGetProperty("schema", out _));
    }

    private static void Copy(IRow source, IRow target)
    {
        foreach (IColumn column in source.columns)
        {
            if (target.columns.ColumnExists(column.Name))
            {
                target.SetFieldAsObject(column.Name, source.GetFieldAsObject(column.Name));
            }
        }
    }

    private static string FindRoot()
    {
        var directory = new DirectoryInfo(AppContext.BaseDirectory);
        while (directory is not null)
        {
            if (File.Exists(Path.Combine(directory.FullName, "global.json")))
            {
                return directory.FullName;
            }

            directory = directory.Parent;
        }

        throw new InvalidOperationException("The repository root was not found.");
    }

    #endregion
}

internal sealed class ItemShape
{
    public string DueDate { get; set; } = "";
}
