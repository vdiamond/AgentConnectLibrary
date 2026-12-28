using System.Text.Json;
using AgentConnectLibrary.Rest;
using EasyJsonSchema;
using Table;

namespace AgentConnectLibrary;

/// <summary>
/// The REST surface. Each method calls one Approved AgentConnect v13 REST endpoint, or one batch of one entity type.
/// Call failures are returned in <see cref="ServiceResult{T}"/>. Caller misuse still throws.
/// </summary>
public sealed class Services
{
    internal Services(AgentConnectClient client)
    {
        _client = client;
        _rest = new AgentConnectRest(client);
        _schemas = new EasyJsonSchemaService();
    }

    /// <summary>Lists every Tenant. The library reads every page and can filter on every Tenant field.</summary>
    public Task<ServiceResult<IReadOnlyList<TenantRecord>>> ListTenantsAsync<T>(QueryOptionsBuilder<T>? qob = null, TimeSpan? timeout = null, CancellationToken cancellationToken = default)
    {
        return RunAsync(true, timeout, async () =>
        {
            var plan = ClientQuery.Plan(qob, CatalogKind.Tenant, requireEntity: true);
            var error = ClientQuery.Validate(plan);
            if (error is not null)
            {
                return FailList<TenantRecord>(error);
            }

            var rows = new List<TenantRecord>();
            string? continuation = null;
            do
            {
                var page = await _rest.ListTenantsAsync(null, continuation, timeout, cancellationToken).ConfigureAwait(false);
                foreach (var tenant in page.Tenants)
                {
                    rows.Add(MapTenant(tenant, token: null));
                }

                continuation = page.Continuation;
            }
            while (continuation is not null);

            var filtered = ClientQuery.Apply(rows, plan, ClientQuery.TenantCell, row => row.Id, emailTieBreak: false);
            return Ok<IReadOnlyList<TenantRecord>>(filtered);
        }, cancellationToken);
    }

    /// <summary>Calls <c>POST /tenants</c>. An optional id or description is left out when the caller does not supply it.</summary>
    public Task<ServiceResult<TenantRecord?>> CreateTenantAsync(string name, string email, string? id = null, string? description = null, TimeSpan? timeout = null, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(name);
        ArgumentNullException.ThrowIfNull(email);
        return RunAsync(true, timeout, async () =>
        {
            var created = await _rest.CreateTenantAsync(name, email, id, description, timeout, cancellationToken).ConfigureAwait(false);
            return Ok<TenantRecord?>(new TenantRecord(created.Id, created.FirstMemberId, created.Name, created.Description, created.Status, created.PageSizeDefault, created.PageSizeMax, created.Token));
        }, cancellationToken);
    }

    /// <summary>Calls <c>DELETE /tenants/{id}</c>.</summary>
    public Task<ServiceResult<bool>> DeleteTenantAsync(string id, TimeSpan? timeout = null, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(id);
        return RunAsync(true, timeout, async () => Ok((await _rest.DeleteTenantAsync(id, timeout, cancellationToken).ConfigureAwait(false)).Deleted), cancellationToken);
    }

    /// <summary>Calls <c>POST /tenants/{id}/send-invitation</c>.</summary>
    public Task<ServiceResult<bool>> SendTenantInvitationAsync(string id, TimeSpan? timeout = null, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(id);
        return RunAsync(true, timeout, async () => Ok((await _rest.SendTenantInvitationAsync(id, timeout, cancellationToken).ConfigureAwait(false)).EmailSent), cancellationToken);
    }

    /// <summary>Calls <c>POST /tenants/{id}/suspend</c>.</summary>
    public Task<ServiceResult<bool>> SuspendTenantAsync(string id, TimeSpan? timeout = null, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(id);
        return RunAsync(true, timeout, async () =>
        {
            await _rest.SuspendTenantAsync(id, timeout, cancellationToken).ConfigureAwait(false);
            return Ok(true);
        }, cancellationToken);
    }

    /// <summary>Calls <c>POST /tenants/{id}/resume</c>.</summary>
    public Task<ServiceResult<bool>> ResumeTenantAsync(string id, TimeSpan? timeout = null, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(id);
        return RunAsync(true, timeout, async () =>
        {
            await _rest.ResumeTenantAsync(id, timeout, cancellationToken).ConfigureAwait(false);
            return Ok(true);
        }, cancellationToken);
    }

    /// <summary>Calls <c>PATCH /tenant</c> with the page sizes and description. A non-null <paramref name="name"/> or <paramref name="status"/> is not supported.</summary>
    public Task<ServiceResult<TenantRecord?>> UpdateTenantAsync(string? name = null, string? status = null, int? pageSizeDefault = null, int? pageSizeMax = null, string? description = null, bool clearDescription = false, TimeSpan? timeout = null, CancellationToken cancellationToken = default)
    {
        return RunAsync(false, timeout, async () =>
        {
            if (description is not null && clearDescription)
            {
                throw new ArgumentException("description and clearDescription cannot both be set.");
            }

            if (name is not null)
            {
                return Fail<TenantRecord?>("name: not supported");
            }

            if (status is not null)
            {
                return Fail<TenantRecord?>("status: not supported");
            }

            Optional<string> descriptionValue = default;
            if (clearDescription)
            {
                descriptionValue = new Optional<string>(true, null);
            }
            else if (description is not null)
            {
                descriptionValue = description;
            }

            var tenant = await _rest.UpdateTenantAsync(pageSizeDefault, pageSizeMax, descriptionValue, timeout, cancellationToken).ConfigureAwait(false);
            return Ok<TenantRecord?>(MapTenant(tenant, token: null));
        }, cancellationToken);
    }

    /// <summary>Calls <c>GET /tenant</c>.</summary>
    public Task<ServiceResult<TenantRecord?>> GetTenantAsync(TimeSpan? timeout = null, CancellationToken cancellationToken = default)
    {
        return RunAsync(false, timeout, async () =>
        {
            var tenant = await _rest.GetTenantAsync(timeout, cancellationToken).ConfigureAwait(false);
            return Ok<TenantRecord?>(MapTenant(tenant, token: null));
        }, cancellationToken);
    }

    /// <summary>Calls <c>POST /members</c>.</summary>
    public Task<ServiceResult<MemberRecord>> AddMemberAsync(string email, TimeSpan? timeout = null, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(email);
        return RunAsync(false, timeout, async () => Ok(MapMember(await _rest.AddMemberAsync(email, timeout, cancellationToken).ConfigureAwait(false))), cancellationToken);
    }

    /// <summary>Calls <c>POST /members/{email}/send-invitation</c>.</summary>
    public Task<ServiceResult<bool>> SendMemberInvitationAsync(string email, TimeSpan? timeout = null, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(email);
        return RunAsync(false, timeout, async () => Ok((await _rest.SendMemberInvitationAsync(email, timeout, cancellationToken).ConfigureAwait(false)).EmailSent), cancellationToken);
    }

    /// <summary>Calls <c>DELETE /members/{email}</c>.</summary>
    public Task<ServiceResult<bool>> DeleteMemberAsync(string email, TimeSpan? timeout = null, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(email);
        return RunAsync(false, timeout, async () => Ok((await _rest.DeleteMemberAsync(email, timeout, cancellationToken).ConfigureAwait(false)).Deleted), cancellationToken);
    }

    /// <summary>Calls <c>PUT /members/{email}/tenant-owner</c>.</summary>
    public Task<ServiceResult<bool>> SetTenantOwnerAsync(string email, bool isTenantOwner, TimeSpan? timeout = null, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(email);
        return RunAsync(false, timeout, async () =>
        {
            var member = await _rest.SetTenantOwnerAsync(email, isTenantOwner, timeout, cancellationToken).ConfigureAwait(false);
            return Ok(member.IsTenantOwner);
        }, cancellationToken);
    }

    /// <summary>Calls <c>POST /members/{email}/token/regenerate</c>.</summary>
    public Task<ServiceResult<MemberRecord>> RegenerateTokenAsync(string email, TimeSpan? timeout = null, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(email);
        return RunAsync(false, timeout, async () =>
        {
            var regenerated = await _rest.RegenerateTokenAsync(email, timeout, cancellationToken).ConfigureAwait(false);
            return Ok(new MemberRecord(email, false, false, regenerated.Token));
        }, cancellationToken);
    }

    /// <summary>Calls <c>POST /members/{email}/token/send</c>.</summary>
    public Task<ServiceResult<bool>> SendTokenAsync(string email, TimeSpan? timeout = null, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(email);
        return RunAsync(false, timeout, async () => Ok((await _rest.SendTokenAsync(email, timeout, cancellationToken).ConfigureAwait(false)).EmailSent), cancellationToken);
    }

    /// <summary>Lists every Member. The library reads every page.</summary>
    public Task<ServiceResult<IReadOnlyList<MemberRecord>>> ListMembersAsync<T>(QueryOptionsBuilder<T>? qob = null, TimeSpan? timeout = null, CancellationToken cancellationToken = default)
    {
        return RunAsync(false, timeout, async () =>
        {
            var plan = ClientQuery.Plan(qob, CatalogKind.Member, requireEntity: true);
            var error = ClientQuery.Validate(plan);
            if (error is not null)
            {
                return FailList<MemberRecord>(error);
            }

            var rows = new List<MemberRecord>();
            string? continuation = null;
            do
            {
                var page = await _rest.ListMembersAsync(plan.ServerWhere, plan.ServerOrder, null, continuation, timeout, cancellationToken).ConfigureAwait(false);
                foreach (var member in page.Members)
                {
                    rows.Add(MapMember(member));
                }

                continuation = page.Continuation;
            }
            while (continuation is not null);

            return Ok<IReadOnlyList<MemberRecord>>(ClientQuery.Apply(rows, plan, ClientQuery.MemberCell, row => row.Email, emailTieBreak: true));
        }, cancellationToken);
    }

    /// <summary>Calls <c>POST /workspaces</c>. An optional id is left out when the caller does not supply it.</summary>
    public Task<ServiceResult<WorkspaceRecord?>> CreateWorkspaceAsync(string name, string? description = null, IReadOnlyDictionary<string, WorkspaceMemberRecord>? members = null, string? id = null, TimeSpan? timeout = null, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(name);
        return RunAsync(false, timeout, async () =>
        {
            IReadOnlyList<WorkspaceMemberInput>? inputs = null;
            if (members is not null)
            {
                inputs = members.Values.Select(member => new WorkspaceMemberInput { Email = member.Email, Role = member.Role }).ToArray();
            }

            var created = await _rest.CreateWorkspaceAsync(name, description, inputs, id, timeout, cancellationToken).ConfigureAwait(false);
            return Ok<WorkspaceRecord?>(new WorkspaceRecord(created.Id, created.Name, created.Description));
        }, cancellationToken);
    }

    /// <summary>Calls <c>DELETE /workspaces/{id}</c>.</summary>
    public Task<ServiceResult<bool>> DeleteWorkspaceAsync(string id, TimeSpan? timeout = null, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(id);
        return RunAsync(false, timeout, async () => Ok((await _rest.DeleteWorkspaceAsync(id, timeout, cancellationToken).ConfigureAwait(false)).Deleted), cancellationToken);
    }

    /// <summary>Lists every Workspace the caller can see. The library reads every page.</summary>
    public Task<ServiceResult<IReadOnlyList<WorkspaceRecord>>> ListWorkspacesAsync<T>(QueryOptionsBuilder<T>? qob = null, TimeSpan? timeout = null, CancellationToken cancellationToken = default)
    {
        return RunAsync(false, timeout, async () =>
        {
            var plan = ClientQuery.Plan(qob, CatalogKind.Workspace, requireEntity: true);
            var error = ClientQuery.Validate(plan);
            if (error is not null)
            {
                return FailList<WorkspaceRecord>(error);
            }

            var rows = new List<WorkspaceRecord>();
            string? continuation = null;
            do
            {
                var page = await _rest.ListWorkspacesAsync(plan.ServerWhere, plan.ServerOrder, null, continuation, timeout, cancellationToken).ConfigureAwait(false);
                foreach (var workspace in page.Workspaces)
                {
                    rows.Add(new WorkspaceRecord(workspace.Id, workspace.Name, workspace.Description));
                }

                continuation = page.Continuation;
            }
            while (continuation is not null);

            return Ok<IReadOnlyList<WorkspaceRecord>>(ClientQuery.Apply(rows, plan, ClientQuery.WorkspaceCell, row => row.Id, emailTieBreak: false));
        }, cancellationToken);
    }

    /// <summary>Calls <c>PATCH /workspaces/{id}</c>. A null description is sent as JSON null.</summary>
    public Task<ServiceResult<WorkspaceRecord?>> UpdateWorkspaceAsync(string id, string name, string? description, TimeSpan? timeout = null, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(id);
        ArgumentNullException.ThrowIfNull(name);
        return RunAsync(false, timeout, async () =>
        {
            var workspace = await _rest.UpdateWorkspaceAsync(id, name, description, timeout, cancellationToken).ConfigureAwait(false);
            return Ok<WorkspaceRecord?>(new WorkspaceRecord(workspace.Id, workspace.Name, workspace.Description));
        }, cancellationToken);
    }

    /// <summary>Lists every member of a Workspace. The library reads every page.</summary>
    public Task<ServiceResult<IReadOnlyList<WorkspaceMemberRecord>>> ListWorkspaceMembersAsync<T>(string id, QueryOptionsBuilder<T>? qob = null, TimeSpan? timeout = null, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(id);
        return RunAsync(false, timeout, async () =>
        {
            var plan = ClientQuery.Plan(qob, CatalogKind.WorkspaceMember, requireEntity: true);
            var error = ClientQuery.Validate(plan);
            if (error is not null)
            {
                return FailList<WorkspaceMemberRecord>(error);
            }

            var rows = new List<WorkspaceMemberRecord>();
            string? continuation = null;
            do
            {
                var page = await _rest.ListWorkspaceMembersAsync(id, plan.ServerWhere, plan.ServerOrder, null, continuation, timeout, cancellationToken).ConfigureAwait(false);
                foreach (var member in page.Members)
                {
                    rows.Add(new WorkspaceMemberRecord(member.Email, ParseRole(member.Role)));
                }

                continuation = page.Continuation;
            }
            while (continuation is not null);

            return Ok<IReadOnlyList<WorkspaceMemberRecord>>(ClientQuery.Apply(rows, plan, ClientQuery.WorkspaceMemberCell, row => row.Email, emailTieBreak: true));
        }, cancellationToken);
    }

    /// <summary>Calls <c>POST /workspaces/{id}/members</c>. <c>emailSent</c> is not returned.</summary>
    public Task<ServiceResult<bool>> AddWorkspaceMemberAsync(string workspaceId, string email, WorkspaceRole role, TimeSpan? timeout = null, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(workspaceId);
        ArgumentNullException.ThrowIfNull(email);
        return RunAsync(false, timeout, async () =>
        {
            await _rest.AddWorkspaceMemberAsync(workspaceId, email, role, timeout, cancellationToken).ConfigureAwait(false);
            return Ok(true);
        }, cancellationToken);
    }

    /// <summary>Calls <c>DELETE /workspaces/{id}/members/{email}</c>.</summary>
    public Task<ServiceResult<bool>> RemoveWorkspaceMemberAsync(string workspaceId, string email, TimeSpan? timeout = null, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(workspaceId);
        ArgumentNullException.ThrowIfNull(email);
        return RunAsync(false, timeout, async () => Ok((await _rest.RemoveWorkspaceMemberAsync(workspaceId, email, timeout, cancellationToken).ConfigureAwait(false)).Deleted), cancellationToken);
    }

    /// <summary>Calls <c>PATCH /workspaces/{id}/members/{email}</c>.</summary>
    public Task<ServiceResult<bool>> ChangeWorkspaceRoleAsync(string workspaceId, string email, WorkspaceRole role, TimeSpan? timeout = null, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(workspaceId);
        ArgumentNullException.ThrowIfNull(email);
        return RunAsync(false, timeout, async () =>
        {
            await _rest.ChangeWorkspaceRoleAsync(workspaceId, email, role, timeout, cancellationToken).ConfigureAwait(false);
            return Ok(true);
        }, cancellationToken);
    }

    /// <summary>Calls <c>POST /workspaces/{id}/lists</c>. The schema is serialized with EasyJsonSchema and nested as JSON. An optional id is left out when the caller does not supply it.</summary>
    public Task<ServiceResult<Rest.ListRecord?>> CreateListAsync(string workspaceId, string name, EasyJsonSchema.EasyJsonSchema ejs, string? description = null, string? id = null, TimeSpan? timeout = null, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(workspaceId);
        ArgumentNullException.ThrowIfNull(name);
        ArgumentNullException.ThrowIfNull(ejs);
        return RunAsync(false, timeout, async () =>
        {
            JsonWire.RequirePathSegment(workspaceId);
            if (!SchemaJson.TrySerialize(_schemas, ejs, out var schemaJson))
            {
                return Fail<Rest.ListRecord?>(schemaJson);
            }

            var created = await _rest.CreateListAsync(workspaceId, name, JsonValues.Parse(schemaJson), description, id, timeout, cancellationToken).ConfigureAwait(false);
            return Ok<Rest.ListRecord?>(MapList(workspaceId, created, ejs: null));
        }, cancellationToken);
    }

    /// <summary>Calls <c>PATCH /workspaces/{id}/lists/{listId}</c>. A null description is sent as JSON null. A non-null schema is serialized with EasyJsonSchema and nested as JSON.</summary>
    public Task<ServiceResult<Rest.ListRecord?>> UpdateListAsync(string workspaceId, string id, string name, string? description = null, EasyJsonSchema.EasyJsonSchema? ejs = null, TimeSpan? timeout = null, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(workspaceId);
        ArgumentNullException.ThrowIfNull(id);
        ArgumentNullException.ThrowIfNull(name);
        return RunAsync(false, timeout, async () =>
        {
            JsonWire.RequirePathSegment(workspaceId);
            JsonWire.RequirePathSegment(id);
            System.Text.Json.JsonElement? schema = null;
            if (ejs is not null)
            {
                if (!SchemaJson.TrySerialize(_schemas, ejs, out var schemaJson))
                {
                    return Fail<Rest.ListRecord?>(schemaJson);
                }

                schema = JsonValues.Parse(schemaJson);
            }

            var updated = await _rest.UpdateListAsync(workspaceId, id, name, description, schema, timeout, cancellationToken).ConfigureAwait(false);
            return Ok<Rest.ListRecord?>(MapList(workspaceId, updated, ejs: null));
        }, cancellationToken);
    }

    /// <summary>Calls <c>DELETE /workspaces/{id}/lists/{listId}</c>.</summary>
    public Task<ServiceResult<bool>> DeleteListAsync(string workspaceId, string id, TimeSpan? timeout = null, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(workspaceId);
        ArgumentNullException.ThrowIfNull(id);
        return RunAsync(false, timeout, async () => Ok((await _rest.DeleteListAsync(workspaceId, id, timeout, cancellationToken).ConfigureAwait(false)).Deleted), cancellationToken);
    }

    /// <summary>Lists every List in a Workspace. The library reads every page.</summary>
    public Task<ServiceResult<IReadOnlyList<Rest.ListRecord>>> ListListsAsync<T>(string workspaceId, QueryOptionsBuilder<T>? qob = null, TimeSpan? timeout = null, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(workspaceId);
        return RunAsync(false, timeout, async () =>
        {
            var plan = ClientQuery.Plan(qob, CatalogKind.List, requireEntity: true);
            var error = ClientQuery.Validate(plan);
            if (error is not null)
            {
                return FailList<Rest.ListRecord>(error);
            }

            var rows = new List<Rest.ListRecord>();
            string? continuation = null;
            do
            {
                var page = await _rest.ListListsAsync(workspaceId, plan.ServerWhere, plan.ServerOrder, null, continuation, timeout, cancellationToken).ConfigureAwait(false);
                foreach (var list in page.Lists)
                {
                    rows.Add(MapList(workspaceId, list, SchemaJson.Read(list.Schema, _schemas)));
                }

                continuation = page.Continuation;
            }
            while (continuation is not null);

            return Ok<IReadOnlyList<Rest.ListRecord>>(ClientQuery.Apply(rows, plan, ClientQuery.ListCell, row => row.Id, emailTieBreak: false));
        }, cancellationToken);
    }

    /// <summary>Calls <c>GET /workspaces/{id}/lists/{listId}</c>.</summary>
    public Task<ServiceResult<Rest.ListRecord?>> GetListAsync(string workspaceId, string id, TimeSpan? timeout = null, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(workspaceId);
        ArgumentNullException.ThrowIfNull(id);
        return RunAsync(false, timeout, async () =>
        {
            var list = await _rest.GetListAsync(workspaceId, id, timeout, cancellationToken).ConfigureAwait(false);
            return Ok<Rest.ListRecord?>(MapList(workspaceId, list, SchemaJson.Read(list.Schema, _schemas)));
        }, cancellationToken);
    }

    /// <summary>Queries Items with <c>shape</c> <c>full</c>, reads every page, and fills <paramref name="queryResult"/>.</summary>
    public Task<ServiceResult<IDynamicTable?>> QueryItemsAsync<T>(string workspaceId, string id, IDynamicTable queryResult, SchemaVersionFilter? schemaFilter = null, QueryOptionsBuilder<T>? qob = null, TimeSpan? timeout = null, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(workspaceId);
        ArgumentNullException.ThrowIfNull(id);
        ArgumentNullException.ThrowIfNull(queryResult);
        return RunAsync(false, timeout, async () =>
        {
            var plan = ClientQuery.Plan(qob, CatalogKind.Item, requireEntity: false);
            string? continuation = null;
            do
            {
                var page = await _rest.QueryItemsAsync(workspaceId, id, "full", schemaFilter, plan.Options.Filters.Count == 0 ? null : plan.Options.Filters, plan.Options.OrderBy, null, continuation, timeout, cancellationToken).ConfigureAwait(false);
                foreach (var item in page.Items)
                {
                    var row = queryResult.rows.NewRow();
                    ItemRows.Fill(row, item.Id, item.SchemaVersion, item.Data);
                }

                continuation = page.Continuation;
            }
            while (continuation is not null);

            return Ok<IDynamicTable?>(queryResult);
        }, cancellationToken);
    }

    /// <summary>Calls <c>GET /workspaces/{id}/lists/{listId}/items/{itemId}</c> and fills <paramref name="itemRow"/>.</summary>
    public Task<ServiceResult<IRow>> GetItemAsync(string workspaceId, string listId, string id, IRow itemRow, TimeSpan? timeout = null, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(workspaceId);
        ArgumentNullException.ThrowIfNull(listId);
        ArgumentNullException.ThrowIfNull(id);
        ArgumentNullException.ThrowIfNull(itemRow);
        return RunAsync(false, timeout, async () =>
        {
            var item = await _rest.GetItemAsync(workspaceId, listId, id, timeout, cancellationToken).ConfigureAwait(false);
            ItemRows.Fill(itemRow, item.Id, item.SchemaVersion, item.Data);
            return Ok(itemRow);
        }, cancellationToken);
    }

    /// <summary>Calls <c>PUT /workspaces/{id}/lists/{listId}/items/{itemId}</c> with the row as the JSON body.</summary>
    public Task<ServiceResult<int?>> UpsertItemAsync(string workspaceId, string listId, string id, IRow row, TimeSpan? timeout = null, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(workspaceId);
        ArgumentNullException.ThrowIfNull(listId);
        ArgumentNullException.ThrowIfNull(id);
        ArgumentNullException.ThrowIfNull(row);
        return RunAsync(false, timeout, async () =>
        {
            var upserted = await _rest.UpsertItemAsync(workspaceId, listId, id, ItemRows.ToJson(row), timeout, cancellationToken).ConfigureAwait(false);
            return Ok<int?>(upserted.SchemaVersion);
        }, cancellationToken);
    }

    /// <summary>Calls <c>DELETE /workspaces/{id}/lists/{listId}/items/{itemId}</c>.</summary>
    public Task<ServiceResult<bool?>> DeleteItemAsync(string workplaceId, string listId, string id, TimeSpan? timeout = null, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(workplaceId);
        ArgumentNullException.ThrowIfNull(listId);
        ArgumentNullException.ThrowIfNull(id);
        return RunAsync(false, timeout, async () => Ok<bool?>((await _rest.DeleteItemAsync(workplaceId, listId, id, timeout, cancellationToken).ConfigureAwait(false)).Deleted), cancellationToken);
    }

    /// <summary>Sends one <c>POST /batch</c> of Member operations.</summary>
    public Task<IReadOnlyList<ServiceResult<MemberRecord>>> BatchMembersAsync(IReadOnlyList<MemberRecord> members, IReadOnlyList<BatchOperationKind> operations, TimeSpan? timeout = null, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(members);
        return BatchAsync(members.Count, operations, timeout, cancellationToken, index =>
        {
            var member = members[index];
            ArgumentNullException.ThrowIfNull(member);
            return new BatchOperation
            {
                Op = OpName(operations[index]),
                Type = "member",
                Email = member.Email,
            };
        }, (kind, result, _) => MapMemberResult(result));
    }

    /// <summary>Sends one <c>POST /batch</c> of Workspace operations.</summary>
    public Task<IReadOnlyList<ServiceResult<WorkspaceRecord>>> BatchWorkspacesAsync(IReadOnlyList<WorkspaceRecord> workspaces, IReadOnlyList<BatchOperationKind> operations, TimeSpan? timeout = null, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(workspaces);
        return BatchAsync(workspaces.Count, operations, timeout, cancellationToken, index =>
        {
            var workspace = workspaces[index];
            ArgumentNullException.ThrowIfNull(workspace);
            return new BatchOperation
            {
                Op = OpName(operations[index]),
                Type = "workspace",
                WorkspaceId = string.IsNullOrEmpty(workspace.Id) ? null : workspace.Id,
                Name = operations[index] == BatchOperationKind.Upsert ? new Optional<string>(true, workspace.Name) : Optional<string>.Unspecified,
                Description = operations[index] == BatchOperationKind.Upsert ? new Optional<string>(true, workspace.Description) : Optional<string>.Unspecified,
            };
        }, (_, result, _) => MapWorkspaceResult(result));
    }

    /// <summary>Sends one <c>POST /batch</c> of List operations.</summary>
    public async Task<IReadOnlyList<ServiceResult<Rest.ListRecord>>> BatchListsAsync(IReadOnlyList<Rest.ListRecord> lists, IReadOnlyList<BatchOperationKind> operations, TimeSpan? timeout = null, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(lists);
        ArgumentNullException.ThrowIfNull(operations);
        if (lists.Count == 0)
        {
            throw new ArgumentException("A batch must have at least one operation.");
        }

        if (operations.Count != lists.Count)
        {
            throw new ArgumentException("The operations list must have one entry per record.");
        }

        try
        {
            _client.Transport.ValidateRest(_client.Snapshot(), admin: false, timeout);
            for (var index = 0; index < lists.Count; index++)
            {
                RequireKind(operations[index]);
                ArgumentNullException.ThrowIfNull(lists[index]);
            }

            var schemas = new string?[lists.Count];
            for (var index = 0; index < lists.Count; index++)
            {
                var list = lists[index];
                if (operations[index] != BatchOperationKind.Upsert || list.ejs is null)
                {
                    continue;
                }

                if (!SchemaJson.TrySerialize(_schemas, list.ejs, out var schemaJson))
                {
                    return RepeatFailure<Rest.ListRecord>(lists.Count, "operations[" + index.ToString(System.Globalization.CultureInfo.InvariantCulture) + "].schema: " + schemaJson);
                }

                schemas[index] = schemaJson;
            }

            var batch = new List<BatchOperation>(lists.Count);
            for (var index = 0; index < lists.Count; index++)
            {
                var list = lists[index];
                JsonElement? schema = schemas[index] is { } json ? JsonValues.Parse(json) : null;
                batch.Add(new BatchOperation
                {
                    Op = OpName(operations[index]),
                    Type = "list",
                    WorkspaceId = list.workspaceId,
                    ListId = string.IsNullOrEmpty(list.Id) ? null : list.Id,
                    Name = operations[index] == BatchOperationKind.Upsert && !string.IsNullOrEmpty(list.Name) ? new Optional<string>(true, list.Name) : Optional<string>.Unspecified,
                    Description = operations[index] == BatchOperationKind.Upsert && list.Description is not null ? new Optional<string>(true, list.Description) : Optional<string>.Unspecified,
                    Schema = schema,
                });
            }

            var result = await _rest.BatchAsync(batch, timeout, cancellationToken).ConfigureAwait(false);
            var mapped = new List<ServiceResult<Rest.ListRecord>>(lists.Count);
            for (var index = 0; index < lists.Count; index++)
            {
                var entry = result.Results[index];
                if (entry.Status != 200 || entry.Error is not null)
                {
                    mapped.Add(new ServiceResult<Rest.ListRecord>(default, entry.Error ?? LibraryMessages.Unreadable));
                    continue;
                }

                mapped.Add(new ServiceResult<Rest.ListRecord>(MapListResult(lists[index].workspaceId, entry.Result)));
            }

            return mapped;
        }
        catch (OperationCanceledException)
        {
            throw;
        }
        catch (AgentConnectException exception)
        {
            return RepeatFailure<Rest.ListRecord>(lists.Count, exception.Message);
        }
    }

    /// <summary>Sends one <c>POST /batch</c> of Item operations. Each successful result is the input row.</summary>
    public async Task<IReadOnlyList<ServiceResult<IRow>>> BatchItemsAsync(string workspaceId, string listId, IDynamicTable items, IReadOnlyList<BatchOperationKind> operations, TimeSpan? timeout = null, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(workspaceId);
        ArgumentNullException.ThrowIfNull(listId);
        ArgumentNullException.ThrowIfNull(items);
        ArgumentNullException.ThrowIfNull(operations);
        if (items.rows.Count == 0)
        {
            throw new ArgumentException("A batch must have at least one operation.");
        }

        if (operations.Count != items.rows.Count)
        {
            throw new ArgumentException("The operations list must have one entry per row.");
        }

        var rows = new IRow[items.rows.Count];
        for (var index = 0; index < items.rows.Count; index++)
        {
            rows[index] = items.rows[index];
        }

        try
        {
            _client.Transport.ValidateRest(_client.Snapshot(), admin: false, timeout);
            var batch = new List<BatchOperation>(rows.Length);
            for (var index = 0; index < rows.Length; index++)
            {
                RequireKind(operations[index]);
                var row = rows[index];
                batch.Add(new BatchOperation
                {
                    Op = OpName(operations[index]),
                    Type = "item",
                    WorkspaceId = workspaceId,
                    ListId = listId,
                    ItemId = ItemRows.ItemId(row),
                    Data = operations[index] == BatchOperationKind.Upsert ? ItemRows.ToJson(row) : null,
                });
            }

            var result = await _rest.BatchAsync(batch, timeout, cancellationToken).ConfigureAwait(false);
            var mapped = new List<ServiceResult<IRow>>(rows.Length);
            for (var index = 0; index < rows.Length; index++)
            {
                var entry = result.Results[index];
                if (entry.Status != 200 || entry.Error is not null)
                {
                    mapped.Add(new ServiceResult<IRow>(null, entry.Error ?? LibraryMessages.Unreadable));
                    continue;
                }

                ApplyItemResult(rows[index], operations[index], entry.Result);
                mapped.Add(new ServiceResult<IRow>(rows[index]));
            }

            return mapped;
        }
        catch (OperationCanceledException)
        {
            throw;
        }
        catch (AgentConnectException exception)
        {
            return RepeatFailure<IRow>(rows.Length, exception.Message);
        }
    }

    #region private

    private readonly AgentConnectClient _client;
    private readonly AgentConnectRest _rest;
    private readonly EasyJsonSchemaService _schemas;

    private async Task<ServiceResult<T>> RunAsync<T>(bool admin, TimeSpan? timeout, Func<Task<ServiceResult<T>>> call, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        _client.Transport.ValidateRest(_client.Snapshot(), admin, timeout);
        try
        {
            return await call().ConfigureAwait(false);
        }
        catch (OperationCanceledException)
        {
            throw;
        }
        catch (AgentConnectException exception)
        {
            return new ServiceResult<T>(default, exception.Message);
        }
    }

    private async Task<IReadOnlyList<ServiceResult<T>>> BatchAsync<T>(
        int count,
        IReadOnlyList<BatchOperationKind> operations,
        TimeSpan? timeout,
        CancellationToken cancellationToken,
        Func<int, BatchOperation> build,
        Func<BatchOperationKind, JsonElement?, int, T?> map)
    {
        ArgumentNullException.ThrowIfNull(operations);
        if (count == 0)
        {
            throw new ArgumentException("A batch must have at least one operation.");
        }

        if (operations.Count != count)
        {
            throw new ArgumentException("The operations list must have one entry per record.");
        }

        try
        {
            _client.Transport.ValidateRest(_client.Snapshot(), admin: false, timeout);
            var batch = new List<BatchOperation>(count);
            for (var index = 0; index < count; index++)
            {
                RequireKind(operations[index]);
                batch.Add(build(index));
            }

            var result = await _rest.BatchAsync(batch, timeout, cancellationToken).ConfigureAwait(false);
            var mapped = new List<ServiceResult<T>>(count);
            for (var index = 0; index < count; index++)
            {
                var entry = result.Results[index];
                if (entry.Status != 200 || entry.Error is not null)
                {
                    mapped.Add(new ServiceResult<T>(default, entry.Error ?? LibraryMessages.Unreadable));
                    continue;
                }

                mapped.Add(new ServiceResult<T>(map(operations[index], entry.Result, index)));
            }

            return mapped;
        }
        catch (OperationCanceledException)
        {
            throw;
        }
        catch (AgentConnectException exception)
        {
            return RepeatFailure<T>(count, exception.Message);
        }
    }

    private static void ApplyItemResult(IRow row, BatchOperationKind kind, JsonElement? result)
    {
        if (kind == BatchOperationKind.Get && result is { } body)
        {
            var id = body.TryGetProperty("id", out var idValue) ? idValue.GetString() ?? "" : "";
            var version = body.TryGetProperty("schemaVersion", out var versionValue) && versionValue.TryGetInt32(out var schemaVersion) ? schemaVersion : 0;
            string? data = null;
            if (body.TryGetProperty("data", out var dataValue))
            {
                data = dataValue.GetRawText();
            }

            ItemRows.Fill(row, id, version, data);
            return;
        }

        if (kind == BatchOperationKind.Upsert && result is { } upsert && upsert.TryGetProperty("schemaVersion", out var written) && written.TryGetInt32(out var next))
        {
            ItemRows.WriteSchemaVersion(row, next);
        }
    }

    private MemberRecord? MapMemberResult(JsonElement? result)
    {
        if (result is not { } body)
        {
            return null;
        }

        return new MemberRecord(
            ReadString(body, "email"),
            body.TryGetProperty("isTenantOwner", out var owner) && owner.ValueKind == JsonValueKind.True,
            body.TryGetProperty("invitationSent", out var invited) && invited.ValueKind == JsonValueKind.True,
            body.TryGetProperty("token", out var token) && token.ValueKind == JsonValueKind.String ? token.GetString() : null);
    }

    private static WorkspaceRecord? MapWorkspaceResult(JsonElement? result)
    {
        if (result is not { } body)
        {
            return null;
        }

        return new WorkspaceRecord(
            ReadString(body, "id"),
            ReadString(body, "name"),
            body.TryGetProperty("description", out var description) && description.ValueKind == JsonValueKind.String ? description.GetString() : null);
    }

    private Rest.ListRecord? MapListResult(string workspaceId, JsonElement? result)
    {
        if (result is not { } body)
        {
            return null;
        }

        EasyJsonSchema.EasyJsonSchema? ejs = null;
        if (body.TryGetProperty("schema", out var schema))
        {
            ejs = SchemaJson.Read(schema.GetRawText(), _schemas);
        }

        int? version = body.TryGetProperty("schemaVersion", out var schemaVersion) && schemaVersion.TryGetInt32(out var number) ? number : null;
        return new Rest.ListRecord(
            workspaceId,
            ReadString(body, "id"),
            body.TryGetProperty("name", out var name) && name.ValueKind == JsonValueKind.String ? name.GetString() ?? "" : "",
            body.TryGetProperty("description", out var description) && description.ValueKind == JsonValueKind.String ? description.GetString() : null,
            ejs,
            version);
    }

    private static string ReadString(JsonElement body, string name)
    {
        return body.TryGetProperty(name, out var value) && value.ValueKind == JsonValueKind.String ? value.GetString() ?? "" : "";
    }

    private static IReadOnlyList<ServiceResult<T>> RepeatFailure<T>(int count, string error)
    {
        var results = new ServiceResult<T>[count];
        for (var index = 0; index < count; index++)
        {
            results[index] = new ServiceResult<T>(default, error);
        }

        return results;
    }

    private static void RequireKind(BatchOperationKind kind)
    {
        if (kind is not BatchOperationKind.Upsert and not BatchOperationKind.Delete and not BatchOperationKind.Get)
        {
            throw new ArgumentException("The batch operation is not Upsert, Delete, or Get.");
        }
    }

    private static string OpName(BatchOperationKind kind)
    {
        return kind switch
        {
            BatchOperationKind.Upsert => "upsert",
            BatchOperationKind.Delete => "delete",
            BatchOperationKind.Get => "get",
            _ => throw new ArgumentException("The batch operation is not Upsert, Delete, or Get."),
        };
    }

    private static TenantRecord MapTenant(Tenant tenant, string? token)
    {
        return new TenantRecord(tenant.Id, tenant.FirstMemberId, tenant.Name, tenant.Description, tenant.Status, tenant.PageSizeDefault, tenant.PageSizeMax, token);
    }

    private static MemberRecord MapMember(Member member)
    {
        return new MemberRecord(member.Email, member.IsTenantOwner, member.InvitationSent, member.Token);
    }

    private Rest.ListRecord MapList(string workspaceId, AgentConnectLibrary.ListRecord list, EasyJsonSchema.EasyJsonSchema? ejs)
    {
        return new Rest.ListRecord(workspaceId, list.Id, list.Name, list.Description, ejs, list.SchemaVersion);
    }

    private static WorkspaceRole ParseRole(string role)
    {
        return role switch
        {
            "WorkspaceOwner" => WorkspaceRole.WorkspaceOwner,
            "WorkspaceWrite" => WorkspaceRole.WorkspaceWrite,
            _ => WorkspaceRole.WorkspaceRead,
        };
    }

    private static ServiceResult<T> Ok<T>(T value)
    {
        return new ServiceResult<T>(value);
    }

    private static ServiceResult<T> Fail<T>(string error)
    {
        return new ServiceResult<T>(default, error);
    }

    private static ServiceResult<IReadOnlyList<T>> FailList<T>(string error)
    {
        return new ServiceResult<IReadOnlyList<T>>(null, error);
    }

    #endregion
}
