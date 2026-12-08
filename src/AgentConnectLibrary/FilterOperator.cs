namespace AgentConnectLibrary;

/// <summary>
/// A <c>where</c> operator. Each member is sent as the AgentConnect operator name.
/// </summary>
public enum FilterOperator
{
    /// <summary>Sent as <c>eq</c>.</summary>
    Eq,

    /// <summary>Sent as <c>ne</c>.</summary>
    Ne,

    /// <summary>Sent as <c>lt</c>.</summary>
    Lt,

    /// <summary>Sent as <c>le</c>.</summary>
    Le,

    /// <summary>Sent as <c>gt</c>.</summary>
    Gt,

    /// <summary>Sent as <c>ge</c>.</summary>
    Ge,

    /// <summary>Sent as <c>in</c>.</summary>
    In,

    /// <summary>Sent as <c>startsWith</c>.</summary>
    StartsWith,

    /// <summary>Sent as <c>contains</c>.</summary>
    Contains,
}
