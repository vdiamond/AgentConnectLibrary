namespace AgentConnectLibrary;

/// <summary>The Tenant created by <c>POST /tenants</c>, including the first Member's token once.</summary>
internal sealed record TenantCreated
{
    /// <summary>Gets the Tenant id.</summary>
    public required string Id { get; init; }

    /// <summary>Gets the name.</summary>
    public required string Name { get; init; }

    /// <summary>Gets the description, when the response includes it.</summary>
    public string? Description { get; init; }

    /// <summary>Gets the status, <c>Active</c> or <c>Suspended</c>.</summary>
    public required string Status { get; init; }

    /// <summary>Gets the default page size.</summary>
    public required int PageSizeDefault { get; init; }

    /// <summary>Gets the maximum page size.</summary>
    public required int PageSizeMax { get; init; }

    /// <summary>Gets the first Member's trimmed, lower-case email.</summary>
    public required string FirstMemberId { get; init; }

    /// <summary>Gets the first Member's plaintext token. It is returned once.</summary>
    public required string Token { get; init; }

    /// <summary>Gets whether the invitation email was sent.</summary>
    public required bool EmailSent { get; init; }
}

/// <summary>
/// A Tenant returned by <c>GET /tenant</c>, <c>PATCH /tenant</c>, and each entry of <c>GET /tenants</c>.
/// The first Member's token and <c>emailSent</c> are not on this model; they are only on <see cref="TenantCreated"/>.
/// </summary>
internal sealed record Tenant
{
    /// <summary>Gets the Tenant id.</summary>
    public required string Id { get; init; }

    /// <summary>Gets the name.</summary>
    public required string Name { get; init; }

    /// <summary>Gets the description, when the response includes it.</summary>
    public string? Description { get; init; }

    /// <summary>Gets the status, <c>Active</c> or <c>Suspended</c>.</summary>
    public required string Status { get; init; }

    /// <summary>Gets the default page size.</summary>
    public required int PageSizeDefault { get; init; }

    /// <summary>Gets the maximum page size.</summary>
    public required int PageSizeMax { get; init; }

    /// <summary>Gets the first Member's trimmed, lower-case email.</summary>
    public required string FirstMemberId { get; init; }
}

/// <summary>One page of Tenants from <c>GET /tenants</c>. The library does not follow the continuation token.</summary>
internal sealed record TenantPage
{
    /// <summary>Gets the Tenants on this page.</summary>
    public required IReadOnlyList<Tenant> Tenants { get; init; }

    /// <summary>Gets the continuation token when another page exists.</summary>
    public string? Continuation { get; init; }
}

/// <summary>A Tenant status after suspend or resume.</summary>
internal sealed record TenantStatus
{
    /// <summary>Gets the status, <c>Active</c> or <c>Suspended</c>.</summary>
    public required string Status { get; init; }
}

/// <summary>Whether an email was sent. <c>false</c> is a successful result, not an exception.</summary>
internal sealed record EmailResult
{
    /// <summary>Gets whether the email was sent.</summary>
    public required bool EmailSent { get; init; }
}

/// <summary>A successful delete.</summary>
public sealed record DeletedResult
{
    /// <summary>Gets whether the resource was deleted. AgentConnect returns true.</summary>
    public required bool Deleted { get; init; }
}

/// <summary>A regenerated Member token. The plaintext token is returned once.</summary>
internal sealed record TokenRegenerated
{
    /// <summary>Gets when the new token was issued.</summary>
    public required DateTimeOffset LastTokenIssued { get; init; }

    /// <summary>Gets the new plaintext token.</summary>
    public required string Token { get; init; }
}
