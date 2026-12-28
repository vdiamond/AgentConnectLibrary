using System.Net;
using System.Net.Sockets;
using System.Reflection;
using System.Text;
using System.Text.Json;

namespace AgentConnectLibrary.Tests;

public sealed class V08Tests
{
    private const string DataText = """{"amount":1.2300,"when":"2026-11-25T10:00:00"}""";

    private const string SchemaA = """{"type":"object","n":1.2300}""";

    private const string SchemaB = """{"type":"object","when":"2026-11-25T10:00:00"}""";

    [Fact]
    [Trait("Spec", "T-37")]
    public async Task T_37_McpToolError_IsServerWithNoStatus()
    {
        var handler = new StandInHandler
        {
            OnRequest = (request, _) => Task.FromResult(McpStub.ToolText(request.Body, "$: not allowed", isError: true)),
        };
        using var client = Clients.Create(handler);
        var exception = await Assert.ThrowsAsync<AgentConnectException>(() => client.Mcp.ListWorkspacesAsync());
        Assert.Equal(AgentConnectErrorKind.Server, exception.Kind);
        Assert.Null(exception.StatusCode);
        Assert.Equal("$: not allowed", exception.Message);
    }

    [Fact]
    [Trait("Spec", "T-38")]
    public async Task T_38_UnreadableSuccessAndNonJsonErrors_UseLibraryText()
    {
        var unreadable = new StandInHandler
        {
            OnRequest = (_, _) => Task.FromResult(Text(HttpStatusCode.Created, "not-json", "text/plain", retryAfter: null)),
        };
        using (var client = Clients.Create(unreadable))
        {
            var result = await client.Rest.GetTenantAsync();
            Assert.False(result.IsSuccess);
            Assert.Equal(LibraryMessages.Unreadable, result.Error);
            Assert.Single(unreadable.Requests);
        }

        await AssertNonJsonAsync(HttpStatusCode.BadGateway, "<html>bad gateway</html>", "8");
        await AssertNonJsonAsync(HttpStatusCode.BadGateway, "<html>bad gateway</html>", null);
        await AssertNonJsonAsync(HttpStatusCode.ServiceUnavailable, "<html>unavailable</html>", "120");
        await AssertNonJsonAsync(HttpStatusCode.ServiceUnavailable, "<html>unavailable</html>", null);
    }

    [Fact(Timeout = 15000)]
    [Trait("Spec", "T-39")]
    public async Task T_39_LibraryHandler_RedirectIsNotFollowed()
    {
        using var origin = new TcpListener(IPAddress.Loopback, 0);
        using var location = new TcpListener(IPAddress.Loopback, 0);
        origin.Start();
        location.Start();
        var originPort = ((IPEndPoint)origin.LocalEndpoint).Port;
        var locationPort = ((IPEndPoint)location.LocalEndpoint).Port;
        var locationUrl = "http://127.0.0.1:" + locationPort + "/stolen";
        var originRequests = new List<string>();
        var locationRequests = new List<string>();
        using var stop = new CancellationTokenSource();
        var originTask = AcceptLoopAsync(origin, originRequests, locationUrl, stop.Token);
        var locationTask = AcceptLoopAsync(location, locationRequests, redirectTo: null, stop.Token);

        using var client = new AgentConnectClient(
            "http://127.0.0.1:" + originPort + "/mcp",
            "http://127.0.0.1:" + originPort,
            "member-token",
            "admin-key");
        var result = await client.Rest.GetTenantAsync();
        await Task.Delay(500);
        await stop.CancelAsync();
        await SettleAsync(originTask);
        await SettleAsync(locationTask);

        Assert.False(result.IsSuccess);
        Assert.Equal(LibraryMessages.Redirect, result.Error);
        var request = Assert.Single(originRequests);
        Assert.Contains("GET /tenant HTTP/1.1", request, StringComparison.Ordinal);
        Assert.Contains("Authorization: Bearer member-token", request, StringComparison.Ordinal);
        Assert.Empty(locationRequests);
        Assert.DoesNotContain("member-token", string.Join('\n', locationRequests), StringComparison.Ordinal);
        Assert.DoesNotContain("admin-key", string.Join('\n', locationRequests), StringComparison.Ordinal);
    }

    [Fact]
    [Trait("Spec", "T-41")]
    public async Task T_41_FilterOperators_AreSentByAgentConnectName()
    {
        var value = JsonValues.Parse("1.50");
        FilterCondition[] where =
        [
            Condition(FilterOperator.Eq, value),
            Condition(FilterOperator.Ne, value),
            Condition(FilterOperator.Lt, value),
            Condition(FilterOperator.Le, value),
            Condition(FilterOperator.Gt, value),
            Condition(FilterOperator.Ge, value),
            Condition(FilterOperator.In, value),
            Condition(FilterOperator.StartsWith, value),
            Condition(FilterOperator.Contains, value),
        ];
        var handler = new StandInHandler
        {
            OnRequest = (request, _) => Task.FromResult(
                request.Uri.AbsolutePath.Contains("/mcp", StringComparison.Ordinal)
                    ? Payloads.Mcp(request.Body)
                    : StandInHandler.Json(Payloads.WorkspacePage)),
        };
        using var client = Clients.Create(handler);
        await client.Rest.ListWorkspacesAsync<WorkspaceRecord>(
            Query.For<WorkspaceRecord>()
                .Where(w => w.Name, FilterOperator.Eq, "Ops")
                .Where(w => w.Name, FilterOperator.Ne, "Ops")
                .Where(w => w.Name, FilterOperator.Lt, "Ops")
                .Where(w => w.Name, FilterOperator.Le, "Ops")
                .Where(w => w.Name, FilterOperator.Gt, "Ops")
                .Where(w => w.Name, FilterOperator.Ge, "Ops")
                .Where(w => w.Name, FilterOperator.In, "Ops")
                .Where(w => w.Name, FilterOperator.StartsWith, "O")
                .Where(w => w.Name, FilterOperator.Contains, "p"));
        await client.Mcp.ListWorkspacesAsync(where);

        string[] wires = ["eq", "ne", "lt", "le", "gt", "ge", "in", "startsWith", "contains"];
        var rest = Clients.Query(handler.Requests[0].Uri);
        using (var document = JsonDocument.Parse(rest["query"]))
        {
            var sent = document.RootElement.GetProperty("where");
            Assert.Equal(9, sent.GetArrayLength());
            Assert.Equal("eq", sent[0].GetProperty("op").GetString());
            Assert.Equal("in", sent[6].GetProperty("op").GetString());
            Assert.Equal("contains", sent[8].GetProperty("op").GetString());
        }

        var toolCalls = handler.Requests.Where(request => request.Body?.Contains("\"tools/call\"", StringComparison.Ordinal) == true).ToArray();
        var arguments = ToolArguments(Assert.Single(toolCalls).Body!);
        AssertOperators(arguments.GetProperty("where"), wires);

        var bad = new FilterCondition
        {
            Path = "amount",
            Op = (FilterOperator)42,
            Value = value,
        };
        var badHandler = new StandInHandler();
        using var badClient = Clients.Create(badHandler, token: "member-token-sentinel", admin: "admin-key-sentinel");
        var restException = await Assert.ThrowsAsync<ArgumentException>(() => badClient.Rest.ListWorkspacesAsync(Query.For<WorkspaceRecord>().Where("name", (FilterOperator)42, "Ops")));
        var mcpException = await Assert.ThrowsAsync<ArgumentException>(() => badClient.Mcp.ListWorkspacesAsync(where: [bad]));
        Assert.Empty(badHandler.Requests);
        Assert.IsType<ArgumentException>(restException);
        Assert.IsType<ArgumentException>(mcpException);
        Assert.DoesNotContain("member-token-sentinel", restException.ToString(), StringComparison.Ordinal);
        Assert.DoesNotContain("admin-key-sentinel", mcpException.ToString(), StringComparison.Ordinal);
    }

    [Fact]
    [Trait("Spec", "T-42")]
    public async Task T_42_ItemData_IsJsonText_AndNullForIds()
    {
        var item = "{\"id\":\"i1\",\"schemaVersion\":4,\"data\":" + DataText + "}";
        var full = "{\"items\":[{\"id\":\"i1\",\"schemaVersion\":4,\"data\":" + DataText + "}]}";
        var fullMcp = "{\"items\":[{\"id\":\"i1\",\"schemaVersion\":4,\"data\":" + DataText + ",\"row\":1}]}";
        const string Ids = """{"items":[{"id":"i1","schemaVersion":4}]}""";
        const string IdsMcp = """{"items":[{"id":"i1","schemaVersion":4,"row":1}]}""";
        var handler = new StandInHandler
        {
            OnRequest = (request, _) =>
            {
                if (request.Uri.AbsolutePath.Contains("/mcp", StringComparison.Ordinal))
                {
                    return Task.FromResult(McpStub.Respond(request.Body, name => name switch
                    {
                        "get_item" => item,
                        "query_items" => Shape(request.Body) == "ids" ? IdsMcp : fullMcp,
                        _ => throw new InvalidOperationException(name),
                    }));
                }

                if (request.Uri.AbsolutePath.EndsWith("/i1", StringComparison.Ordinal))
                {
                    return Task.FromResult(StandInHandler.Json(item));
                }

                var query = Clients.Query(request.Uri);
                var page = query.TryGetValue("shape", out var shape) && shape == "ids" ? Ids : full;
                return Task.FromResult(StandInHandler.Json(page));
            },
        };
        using var client = Clients.Create(handler);
        var restTable = new DynamicTable();
        restTable.columns.NewColumn("id");
        restTable.columns.NewColumn("data");
        restTable.columns.NewColumn("amount", TypeCode.Decimal);
        restTable.columns.NewColumn("when");
        var restRow = restTable.rows.NewRow();
        var restItem = await client.Rest.GetItemAsync("w1", "l1", "i1", restRow);
        var mcpItem = await client.Mcp.GetItemAsync("w1", "l1", "i1");
        var restFull = await client.Rest.QueryItemsAsync<ItemRecord>("w1", "l1", restTable);
        var mcpFull = await client.Mcp.QueryItemsAsync("w1", "l1", "full");
        var mcpIds = await client.Mcp.QueryItemsAsync("w1", "l1", "ids");

        Assert.True(restItem.IsSuccess);
        Assert.Equal(DataText, restItem.Result!.GetField<string>("data"));
        Assert.Equal(DataText, mcpItem.Data);
        Assert.True(restFull.IsSuccess);
        Assert.Equal(DataText, restTable.rows[0].GetField<string>("data"));
        Assert.Equal(DataText, Assert.Single(mcpFull.Items).Entity.Data);
        Assert.Null(Assert.Single(mcpIds.Items).Entity.Data);
        Assert.Equal("i1", mcpIds.Items[0].Entity.Id);
    }

    [Fact]
    [Trait("Spec", "T-43")]
    public async Task T_43_ItemDataInput_IsSentAsJsonItself()
    {
        var handler = new StandInHandler
        {
            OnRequest = (request, _) =>
            {
                if (request.Uri.AbsolutePath.Contains("/mcp", StringComparison.Ordinal))
                {
                    return Task.FromResult(McpStub.Respond(request.Body, name => name == "batch" ? Payloads.Batch : Payloads.ItemUpserted));
                }

                if (request.Uri.AbsolutePath.EndsWith("/batch", StringComparison.Ordinal))
                {
                    return Task.FromResult(StandInHandler.Json(Payloads.Batch));
                }

                return Task.FromResult(StandInHandler.Json(Payloads.ItemUpserted));
            },
        };
        using var client = Clients.Create(handler);
        var upsertTable = new DynamicTable();
        upsertTable.columns.NewColumn("amount", TypeCode.Decimal);
        upsertTable.columns.NewColumn("when");
        var upsertRow = upsertTable.rows.NewRow();
        upsertRow.SetField("amount", 1.2300m);
        upsertRow.SetField("when", "2026-11-25T10:00:00");
        await client.Rest.UpsertItemAsync("w1", "l1", "i1", upsertRow);
        await client.Mcp.UpsertItemAsync("w1", "l1", DataText, "i1");
        var operation = new BatchOperation
        {
            Op = "upsert",
            Type = "item",
            WorkspaceId = "w1",
            ListId = "l1",
            ItemId = "i1",
            Data = DataText,
        };
        var batchTable = new DynamicTable();
        batchTable.columns.NewColumn("id");
        batchTable.columns.NewColumn("amount", TypeCode.Decimal);
        batchTable.columns.NewColumn("when");
        var batchRow = batchTable.rows.NewRow();
        batchRow.SetField("id", "i1");
        batchRow.SetField("amount", 1.2300m);
        batchRow.SetField("when", "2026-11-25T10:00:00");
        await client.Rest.BatchItemsAsync("w1", "l1", batchTable, [BatchOperationKind.Upsert]);
        await client.Mcp.BatchAsync([operation]);

        Assert.Contains("1.2300", handler.Requests[0].Body, StringComparison.Ordinal);
        Assert.DoesNotContain("\"data\"", handler.Requests[0].Body, StringComparison.Ordinal);

        var mcpUpsert = ToolArguments(ToolCall(handler.Requests, "upsert_item"));
        Assert.Equal(JsonValueKind.Object, mcpUpsert.GetProperty("data").ValueKind);
        Assert.Equal(DataText, mcpUpsert.GetProperty("data").GetRawText());

        using var restBatch = JsonDocument.Parse(handler.Requests.Single(request => request.Uri.AbsolutePath.EndsWith("/batch", StringComparison.Ordinal)).Body!);
        Assert.Contains("1.2300", restBatch.RootElement.GetProperty("operations")[0].GetProperty("data").GetRawText(), StringComparison.Ordinal);

        var mcpBatch = ToolArguments(ToolCall(handler.Requests, "batch"));
        Assert.Equal(DataText, mcpBatch.GetProperty("operations")[0].GetProperty("data").GetRawText());
    }

    [Fact]
    [Trait("Spec", "T-44")]
    public async Task T_44_ListTenants_ReturnsOnePage()
    {
        const string Page = """
            {"tenants":[
              {"id":"t1","name":"Acme","status":"Active","pageSizeDefault":100,"pageSizeMax":1000,"firstMemberId":"ann@example.com"},
              {"id":"t2","name":"Other","status":"Suspended","pageSizeDefault":50,"pageSizeMax":500,"firstMemberId":"bob@example.com"}
            ],"continuation":"next-tenant"}
            """;
        var calls = 0;
        var handler = new StandInHandler
        {
            OnRequest = (_, _) =>
            {
                var body = Interlocked.Increment(ref calls) == 1 ? Page : """{"tenants":[]}""";
                return Task.FromResult(StandInHandler.Json(body));
            },
        };
        using var client = Clients.Create(handler, token: "member-token", admin: "admin-key");
        var page = await client.Rest.ListTenantsAsync<TenantRecord>();

        var first = handler.Requests[0];
        Assert.Equal("GET", first.Method.Method);
        Assert.Equal("tenants", Clients.EscapedPath(first.Uri));
        Assert.Equal("admin-key", first.AdminKey);
        Assert.Null(first.Authorization);
        Assert.Equal(2, handler.Requests.Count);
        Assert.True(page.IsSuccess);
        Assert.Equal(2, page.Result!.Count);
        Assert.Equal("t1", page.Result[0].Id);
        Assert.Equal("Acme", page.Result[0].Name);
        Assert.Equal("t2", page.Result[1].Id);
    }

    [Fact]
    [Trait("Spec", "T-45")]
    public async Task T_45_ListTenants_MissingKeyAndInvalidKey()
    {
        var silent = new StandInHandler();
        using (var client = Clients.Create(silent, token: "member-token-sentinel", admin: null))
        {
            var exception = await Assert.ThrowsAsync<ArgumentException>(() => client.Rest.ListTenantsAsync<TenantRecord>());
            Assert.Empty(silent.Requests);
            Assert.IsType<ArgumentException>(exception);
            Assert.DoesNotContain("member-token-sentinel", exception.ToString(), StringComparison.Ordinal);
        }

        var handler = new StandInHandler
        {
            OnRequest = (_, _) => Task.FromResult(StandInHandler.Error(401, "$: invalid admin key")),
        };
        using var admin = Clients.Create(handler, admin: "admin-key");
        var rejected = await admin.Rest.ListTenantsAsync<TenantRecord>();
        Assert.False(rejected.IsSuccess);
        Assert.Equal("$: invalid admin key", rejected.Error);
        Assert.Single(handler.Requests);
    }

    [Fact]
    [Trait("Spec", "T-46")]
    public async Task T_46_GetAndUpdateTenant_UseTheSixFieldModel()
    {
        var handler = new StandInHandler
        {
            OnRequest = (_, _) => Task.FromResult(StandInHandler.Json(Payloads.Tenant)),
        };
        using var client = Clients.Create(handler);
        var read = await client.Rest.GetTenantAsync();
        var updated = await client.Rest.UpdateTenantAsync(pageSizeDefault: 100, pageSizeMax: 1000);
        Assert.True(read.IsSuccess);
        Assert.True(updated.IsSuccess);
        Assert.Equal("t1", read.Result!.Id);
        Assert.Equal("Acme", read.Result.Name);
        Assert.Equal("Active", read.Result.Status);
        Assert.Equal(100, read.Result.PageSizeDefault);
        Assert.Equal(1000, read.Result.PageSizeMax);
        Assert.Equal("ann@example.com", read.Result.FirstMemberId);
        Assert.Equal("Main", read.Result.Description);
        Assert.Equal("t1", updated.Result!.Id);
        Assert.Equal("GET", handler.Requests[0].Method.Method);
        Assert.Equal("PATCH", handler.Requests[1].Method.Method);
    }

    [Fact]
    [Trait("Spec", "T-47")]
    public async Task T_47_ListLists_FillsSchema_CreateAndUpdateDoNot()
    {
        var restPage = "{\"lists\":["
            + "{\"id\":\"l1\",\"name\":\"Tasks\",\"schemaVersion\":2,\"description\":\"Work\",\"schema\":" + Payloads.EasySchema + "},"
            + "{\"id\":\"l2\",\"name\":\"Notes\",\"schemaVersion\":1,\"schema\":" + Payloads.EasySchema + "}"
            + "]}";
        var mcpPage = "{\"lists\":["
            + "{\"id\":\"l1\",\"name\":\"Tasks\",\"schemaVersion\":2,\"description\":\"Work\",\"schema\":" + SchemaA + ",\"row\":1},"
            + "{\"id\":\"l2\",\"name\":\"Notes\",\"schemaVersion\":1,\"schema\":" + SchemaB + ",\"row\":2}"
            + "]}";
        var schema = JsonValues.Parse("""{"type":"object"}""");
        var rest = new StandInHandler
        {
            OnRequest = (request, _) => Task.FromResult(StandInHandler.Json(
                request.Method == HttpMethod.Get && request.Uri.AbsolutePath.EndsWith("/lists", StringComparison.Ordinal) ? restPage
                : request.Method == HttpMethod.Get ? Payloads.ListWithSchema
                : Payloads.List)),
        };
        using (var client = Clients.Create(rest))
        {
            var listed = await client.Rest.ListListsAsync<ListRecord>("w1");
            Assert.NotNull(listed.Result![0].ejs);
            Assert.NotNull(listed.Result[1].ejs);
            Assert.Single(rest.Requests);

            var got = await client.Rest.GetListAsync("w1", "l1");
            Assert.NotNull(got.Result!.ejs);
            var created = await client.Rest.CreateListAsync("w1", "Tasks", Schemas.Amount(), "Work");
            var updated = await client.Rest.UpdateListAsync("w1", "l1", "Tasks");
            Assert.Null(created.Result!.ejs);
            Assert.Null(updated.Result!.ejs);
            Assert.Equal(4, rest.Requests.Count);
            Assert.DoesNotContain(rest.Requests, request => request.Uri.AbsolutePath.Contains("/schema", StringComparison.Ordinal));
        }

        var mcp = new StandInHandler
        {
            OnRequest = (request, _) => Task.FromResult(McpStub.Respond(request.Body, name => name switch
            {
                "list_lists" => mcpPage,
                "get_list" => "{\"id\":\"l1\",\"name\":\"Tasks\",\"schemaVersion\":2,\"description\":\"Work\",\"schema\":" + SchemaA + "}",
                "create_list" => Payloads.List,
                "update_list" => Payloads.List,
                _ => throw new InvalidOperationException(name),
            })),
        };
        using (var client = Clients.Create(mcp))
        {
            var listed = await client.Mcp.ListListsAsync("w1");
            Assert.Equal(SchemaA, listed.Lists[0].Entity.Schema);
            Assert.Equal(SchemaB, listed.Lists[1].Entity.Schema);
            Assert.Equal(["list_lists"], McpStub.ToolNames(mcp.Requests));

            var got = await client.Mcp.GetListAsync("w1", "l1");
            Assert.Equal(SchemaA, got.Schema);
            var created = await client.Mcp.CreateListAsync("w1", "Tasks", schema);
            var updated = await client.Mcp.UpdateListAsync("w1", "l1", name: "Tasks");
            Assert.Null(created.Schema);
            Assert.Null(updated.Schema);
            Assert.Equal(["list_lists", "get_list", "create_list", "update_list"], McpStub.ToolNames(mcp.Requests));
        }

        var restV10 = new StandInHandler
        {
            OnRequest = (_, _) => Task.FromResult(StandInHandler.Json("""{"lists":[{"id":"l9","name":"Old","schemaVersion":1}]}""")),
        };
        using (var client = Clients.Create(restV10))
        {
            var listed = await client.Rest.ListListsAsync<ListRecord>("w1");
            Assert.Null(Assert.Single(listed.Result!).ejs);
            Assert.Single(restV10.Requests);
        }

        var mcpV10 = new StandInHandler
        {
            OnRequest = (request, _) => Task.FromResult(McpStub.Respond(
                request.Body,
                _ => """{"lists":[{"id":"l9","name":"Old","schemaVersion":1,"row":1}]}""")),
        };
        using (var client = Clients.Create(mcpV10))
        {
            var listed = await client.Mcp.ListListsAsync("w1");
            Assert.Null(Assert.Single(listed.Lists).Entity.Schema);
            Assert.Equal(["list_lists"], McpStub.ToolNames(mcpV10.Requests));
        }
    }

    [Fact]
    [Trait("Spec", "T-48")]
    public void T_48_EntityModels_MatchApprovedShapes()
    {
        Assert.Null(typeof(AgentConnectClient).Assembly.GetType("AgentConnectLibrary.TenantSettings"));
        Assert.Equal(["Description", "Id", "Name", "Role"], Names(typeof(Workspace)));
        Assert.Equal(["Description", "Id", "Name", "Schema", "SchemaVersion"], Names(typeof(AgentConnectLibrary.ListRecord)));
        Assert.Equal(typeof(string), typeof(AgentConnectLibrary.ListRecord).GetProperty("Schema")!.PropertyType);
        Assert.Equal(["Email", "InvitationSent", "IsTenantOwner", "Token"], Names(typeof(Member)));
        Assert.Equal(["Data", "Id", "SchemaVersion"], Names(typeof(Item)));
        Assert.Equal(typeof(string), typeof(Item).GetProperty("Data")!.PropertyType);
        Assert.Equal(typeof(string), typeof(FilterCondition).GetProperty("Path")!.PropertyType);
        Assert.Equal(typeof(FilterOperator), typeof(FilterCondition).GetProperty("Op")!.PropertyType);
    }

    [Fact]
    [Trait("Spec", "T-49")]
    public async Task T_49_RestUpsert_SendsInvalidItemDataAsGiven()
    {
        string[] bodies = ["{", "", "   "];
        foreach (var body in bodies)
        {
            var handler = new StandInHandler
            {
                OnRequest = (_, _) => Task.FromResult(StandInHandler.Error(400, "$: malformed JSON")),
            };
            using var client = Clients.Create(handler);
            var table = new DynamicTable();
            table.columns.NewColumn("note");
            var row = table.rows.NewRow();
            row.SetField("note", body);
            var result = await client.Rest.UpsertItemAsync("w1", "l1", "i1", row);
            var request = Assert.Single(handler.Requests);
            Assert.Equal("PUT", request.Method.Method);
            Assert.Equal("workspaces/w1/lists/l1/items/i1", Clients.EscapedPath(request.Uri));
            Assert.False(result.IsSuccess);
            Assert.Equal("$: malformed JSON", result.Error);
        }
    }

    [Fact]
    [Trait("Spec", "T-50")]
    public async Task T_50_McpUpsert_RejectsInvalidItemData()
    {
        var handler = new StandInHandler();
        using var client = Clients.Create(handler);
        foreach (var body in new[] { "{", "", "   " })
        {
            var exception = await Assert.ThrowsAsync<ArgumentException>(() => client.Mcp.UpsertItemAsync("w1", "l1", body, "i1"));
            Assert.IsType<ArgumentException>(exception);
        }

        Assert.Empty(handler.Requests);
    }

    [Fact]
    [Trait("Spec", "T-51")]
    public async Task T_51_Batch_RejectsInvalidItemData()
    {
        var handler = new StandInHandler();
        using var client = Clients.Create(handler);
        foreach (var body in new[] { "{", "", "   " })
        {
            var operation = ItemUpsert(body);
            var mcp = await Assert.ThrowsAsync<ArgumentException>(() => client.Mcp.BatchAsync([operation]));
            var rest = await Assert.ThrowsAsync<ArgumentException>(() => client.Rest.BatchItemsAsync("w1", "l1", new DynamicTable(), [BatchOperationKind.Upsert]));
            Assert.IsType<ArgumentException>(mcp);
            Assert.IsType<ArgumentException>(rest);
        }

        Assert.Empty(handler.Requests);
    }

    [Fact]
    [Trait("Spec", "T-52")]
    public async Task T_52_NullItemData_ThrowsArgumentNullException()
    {
        var handler = new StandInHandler();
        using var client = Clients.Create(handler, token: "member-token-sentinel", admin: "admin-key-sentinel");
        var rest = await Assert.ThrowsAsync<ArgumentNullException>(() => client.Rest.UpsertItemAsync("w1", "l1", "i1", null!));
        var mcp = await Assert.ThrowsAsync<ArgumentNullException>(() => client.Mcp.UpsertItemAsync("w1", "l1", null!, "i1"));
        var mcpBatch = await Assert.ThrowsAsync<ArgumentNullException>(() => client.Mcp.BatchAsync([ItemUpsert(null)]));
        var restBatch = await Assert.ThrowsAsync<ArgumentNullException>(() => client.Rest.BatchItemsAsync("w1", "l1", null!, [BatchOperationKind.Upsert]));
        Assert.Empty(handler.Requests);
        Assert.DoesNotContain("member-token-sentinel", rest.ToString(), StringComparison.Ordinal);
        Assert.DoesNotContain("admin-key-sentinel", mcp.ToString(), StringComparison.Ordinal);
        Assert.DoesNotContain("member-token-sentinel", mcpBatch.ToString(), StringComparison.Ordinal);
        Assert.DoesNotContain("admin-key-sentinel", restBatch.ToString(), StringComparison.Ordinal);
    }

    #region private

    private static FilterCondition Condition(FilterOperator op, JsonElement value)
    {
        return new FilterCondition
        {
            Path = "amount",
            Op = op,
            Value = value,
        };
    }

    private static void AssertOperators(JsonElement where, IReadOnlyList<string> wires)
    {
        Assert.Equal(wires.Count, where.GetArrayLength());
        for (var index = 0; index < wires.Count; index++)
        {
            var condition = where[index];
            Assert.Equal("amount", condition.GetProperty("path").GetString());
            Assert.Equal(wires[index], condition.GetProperty("op").GetString());
            Assert.Equal("1.50", condition.GetProperty("value").GetRawText());
        }
    }

    private static void AssertTenant(Tenant tenant, string id, string name, string status, int pageSizeDefault, int pageSizeMax, string firstMemberId)
    {
        Assert.Equal(id, tenant.Id);
        Assert.Equal(name, tenant.Name);
        Assert.Equal(status, tenant.Status);
        Assert.Equal(pageSizeDefault, tenant.PageSizeDefault);
        Assert.Equal(pageSizeMax, tenant.PageSizeMax);
        Assert.Equal(firstMemberId, tenant.FirstMemberId);
    }

    private static BatchOperation ItemUpsert(string? data)
    {
        return new BatchOperation
        {
            Op = "upsert",
            Type = "item",
            WorkspaceId = "w1",
            ListId = "l1",
            ItemId = "i1",
            Data = data,
        };
    }

    private static async Task AssertNonJsonAsync(HttpStatusCode status, string body, string? retryAfter)
    {
        var handler = new StandInHandler
        {
            OnRequest = (_, _) => Task.FromResult(Text(status, body, "text/html", retryAfter)),
        };
        using var client = Clients.Create(handler);
        var result = await client.Rest.ListWorkspacesAsync<WorkspaceRecord>();
        Assert.False(result.IsSuccess);
        Assert.Equal(LibraryMessages.NonJsonError, result.Error);
        Assert.DoesNotContain("html", result.Error, StringComparison.Ordinal);
        Assert.Single(handler.Requests);
    }

    private static HttpResponseMessage Text(HttpStatusCode status, string body, string mediaType, string? retryAfter)
    {
        var response = new HttpResponseMessage(status)
        {
            Content = new StringContent(body, Encoding.UTF8, mediaType),
        };
        if (retryAfter is not null)
        {
            response.Headers.TryAddWithoutValidation("Retry-After", retryAfter);
        }

        return response;
    }

    private static async Task AcceptLoopAsync(TcpListener listener, List<string> requests, string? redirectTo, CancellationToken cancellationToken)
    {
        while (!cancellationToken.IsCancellationRequested)
        {
            TcpClient tcp;
            try
            {
                tcp = await listener.AcceptTcpClientAsync(cancellationToken);
            }
            catch (OperationCanceledException)
            {
                break;
            }

            using (tcp)
            using (var stream = tcp.GetStream())
            {
                var text = await ReadHeadersAsync(stream, cancellationToken);
                lock (requests)
                {
                    requests.Add(text);
                }

                var response = redirectTo is null
                    ? "HTTP/1.1 500 Internal Server Error\r\nContent-Length: 0\r\nConnection: close\r\n\r\n"
                    : "HTTP/1.1 302 Found\r\nLocation: " + redirectTo + "\r\nContent-Length: 0\r\nConnection: close\r\n\r\n";
                var bytes = Encoding.ASCII.GetBytes(response);
                await stream.WriteAsync(bytes, cancellationToken);
            }
        }
    }

    private static async Task<string> ReadHeadersAsync(NetworkStream stream, CancellationToken cancellationToken)
    {
        using var buffer = new MemoryStream();
        var chunk = new byte[1024];
        while (buffer.Length < 8192)
        {
            var read = await stream.ReadAsync(chunk, cancellationToken);
            if (read == 0)
            {
                break;
            }

            buffer.Write(chunk, 0, read);
            var text = Encoding.ASCII.GetString(buffer.GetBuffer(), 0, (int)buffer.Length);
            if (text.Contains("\r\n\r\n", StringComparison.Ordinal))
            {
                return text;
            }
        }

        return Encoding.ASCII.GetString(buffer.ToArray());
    }

    private static async Task SettleAsync(Task task)
    {
        try
        {
            await task;
        }
        catch (OperationCanceledException)
        {
        }
    }

    private static string Shape(string? body)
    {
        if (body is null || !body.Contains("\"tools/call\"", StringComparison.Ordinal))
        {
            return "";
        }

        using var document = JsonDocument.Parse(body);
        var arguments = document.RootElement.GetProperty("params").GetProperty("arguments");
        return arguments.TryGetProperty("shape", out var shape) ? shape.GetString() ?? "" : "";
    }

    private static string ToolCall(IEnumerable<StandInRequest> requests, string name)
    {
        foreach (var request in requests)
        {
            if (request.Body is null || !request.Body.Contains("\"tools/call\"", StringComparison.Ordinal))
            {
                continue;
            }

            using var document = JsonDocument.Parse(request.Body);
            if (document.RootElement.GetProperty("params").GetProperty("name").GetString() == name)
            {
                return request.Body;
            }
        }

        throw new InvalidOperationException("No tool call for " + name);
    }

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
