namespace AgentConnectLibrary.Rest;

/// <summary>
/// A Tenant. <see cref="Token"/> is the first Member's token when <c>POST /tenants</c> returns it, and null otherwise.
/// <see cref="Description"/> is null when the response leaves it out.
/// </summary>
/// <param name="Id">The Tenant id.</param>
/// <param name="FirstMemberId">The first Member's trimmed, lower-case email.</param>
/// <param name="Name">The Tenant name.</param>
/// <param name="Description">The Tenant description, when the response includes it.</param>
/// <param name="Status">The status, when the response includes it.</param>
/// <param name="PageSizeDefault">The default page size, when the response includes it.</param>
/// <param name="PageSizeMax">The maximum page size, when the response includes it.</param>
/// <param name="Token">The first Member's token, when <c>POST /tenants</c> returns it.</param>
public sealed record TenantRecord(
    string Id,
    string FirstMemberId,
    string Name,
    string? Description,
    string? Status,
    int? PageSizeDefault,
    int? PageSizeMax,
    string? Token = null);

/// <summary>
/// A Member. <see cref="Token"/> is set only when AgentConnect returns the plaintext token.
/// A Member is identified by <see cref="Email"/>.
/// </summary>
/// <param name="Email">The email, trimmed and in lower case as AgentConnect returns it.</param>
/// <param name="IsTenantOwner">Whether the Member is a TenantOwner.</param>
/// <param name="InvitationSent">Whether an invitation email has been sent.</param>
/// <param name="Token">The plaintext token, when this response returns it.</param>
public sealed record MemberRecord(string Email, bool IsTenantOwner, bool InvitationSent, string? Token);

/// <summary>A Workspace.</summary>
/// <param name="Id">The Workspace id.</param>
/// <param name="Name">The name.</param>
/// <param name="Description">The description, when the Workspace has one.</param>
public sealed record WorkspaceRecord(string Id, string Name, string? Description);

/// <summary>A Member who holds a role on a Workspace.</summary>
/// <param name="Email">The email.</param>
/// <param name="Role">The Workspace role.</param>
public sealed record WorkspaceMemberRecord(string Email, WorkspaceRole Role);

/// <summary>
/// A List on the REST surface. <see cref="ejs"/> is filled only when the server sends the schema.
/// </summary>
/// <param name="workspaceId">The Workspace id the caller passed.</param>
/// <param name="Id">The List id.</param>
/// <param name="Name">The List name. Empty when the server returns no name.</param>
/// <param name="Description">The description, when the List has one.</param>
/// <param name="ejs">The schema, when the server sends it.</param>
/// <param name="SchemaVersion">The schema version, when the response includes it.</param>
public sealed record ListRecord(
    string workspaceId,
    string Id,
    string Name,
    string? Description,
    EasyJsonSchema.EasyJsonSchema? ejs,
    int? SchemaVersion = null);

/// <summary>An empty Item record. Item data is passed through DynamicTable.</summary>
public sealed record ItemRecord();
