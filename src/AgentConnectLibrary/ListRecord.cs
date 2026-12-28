namespace AgentConnectLibrary;

/// <summary>
/// A List: id, name, current schema version, description when one is set,
/// and the current schema as JSON text on <c>list_lists</c> and <c>get_list</c>.
/// </summary>
public sealed record ListRecord
{
    /// <summary>Gets the List id.</summary>
    public required string Id { get; init; }

    /// <summary>Gets the name.</summary>
    public required string Name { get; init; }

    /// <summary>Gets the current schema version.</summary>
    public required int SchemaVersion { get; init; }

    /// <summary>Gets the description, when the List has one.</summary>
    public string? Description { get; init; }

    /// <summary>
    /// Gets the current schema as JSON text when this List came from <c>list_lists</c> or <c>get_list</c> and the body included <c>schema</c>.
    /// Null when the body has no <c>schema</c>, and null on create and update.
    /// </summary>
    public string? Schema { get; init; }
}

/// <summary>One REST page of Lists. There is no row number.</summary>
internal sealed record ListPage
{
    /// <summary>Gets the Lists on this page.</summary>
    public required IReadOnlyList<ListRecord> Lists { get; init; }

    /// <summary>Gets the continuation token when another page exists.</summary>
    public string? Continuation { get; init; }
}

/// <summary>One MCP page of Lists. Each entry has a row number.</summary>
public sealed record McpListPage
{
    /// <summary>Gets the Lists on this page.</summary>
    public required IReadOnlyList<McpRow<ListRecord>> Lists { get; init; }

    /// <summary>Gets the continuation token when another page exists.</summary>
    public string? Continuation { get; init; }
}
