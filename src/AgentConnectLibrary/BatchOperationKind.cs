namespace AgentConnectLibrary;

/// <summary>
/// One Batch operation. It is sent as <c>upsert</c>, <c>delete</c>, or <c>get</c>.
/// </summary>
public enum BatchOperationKind
{
    /// <summary>Sent as <c>upsert</c>.</summary>
    Upsert,

    /// <summary>Sent as <c>delete</c>.</summary>
    Delete,

    /// <summary>Sent as <c>get</c>.</summary>
    Get,
}
