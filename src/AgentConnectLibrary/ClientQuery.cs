using System.Globalization;
using System.Text.Json;
using AgentConnectLibrary.Rest;

namespace AgentConnectLibrary;

/// <summary>Applies REST List filters and sorts that AgentConnect does not apply.</summary>
internal static class ClientQuery
{
    public static QueryPlan Plan<TRecord>(QueryOptionsBuilder<TRecord>? qob, CatalogKind kind, bool requireEntity)
    {
        if (qob is null)
        {
            return QueryPlan.Empty;
        }

        if (requireEntity && typeof(TRecord) != EntityType(kind))
        {
            throw new ArgumentException("QueryOptionsBuilder<T> must use the List method's entity type.");
        }

        var options = qob.Build();
        foreach (var filter in options.Filters)
        {
            if (!Enum.IsDefined(filter.Op))
            {
                throw new ArgumentException("The filter operator is not one of the nine AgentConnect operators.");
            }
        }

        var fields = Fields(kind);
        var client = kind != CatalogKind.Item && (kind == CatalogKind.Tenant || NeedsClient(options, fields));
        return new QueryPlan(options, fields, client);
    }

    public static string? Validate(QueryPlan plan)
    {
        if (!plan.ClientSide)
        {
            return null;
        }

        for (var index = 0; index < plan.Options.Filters.Count; index++)
        {
            var filter = plan.Options.Filters[index];
            if (!plan.Fields.TryGetValue(filter.Path, out var field))
            {
                return "where[" + index.ToString(CultureInfo.InvariantCulture) + "].path: unknown property";
            }

            if (!OperatorAllowed(field.TypeName, OperatorName(filter.Op)))
            {
                return "where[" + index.ToString(CultureInfo.InvariantCulture) + "].op: not allowed for " + field.TypeName;
            }
        }

        if (plan.Options.OrderBy is { } order)
        {
            if (!plan.Fields.TryGetValue(order.Path, out var field))
            {
                return "orderBy.path: unknown property";
            }

            if (!field.Sortable)
            {
                return field.Required ? "orderBy.path: not sortable" : "orderBy.path: must be a required property";
            }
        }

        return null;
    }

    public static IReadOnlyList<T> Apply<T>(IReadOnlyList<T> rows, QueryPlan plan, Func<T, string, QueryCell?> read, Func<T, string> tieBreak, bool emailTieBreak)
    {
        if (!plan.ClientSide)
        {
            return rows;
        }

        var matched = new List<T>();
        foreach (var row in rows)
        {
            if (Matches(row, plan, read))
            {
                matched.Add(row);
            }
        }

        if (plan.Options.OrderBy is not { } order)
        {
            return matched;
        }

        var descending = order.Desc == true;
        matched.Sort((left, right) =>
        {
            var leftValue = read(left, order.Path);
            var rightValue = read(right, order.Path);
            var comparison = CompareCells(leftValue, rightValue);
            if (descending)
            {
                comparison = -comparison;
            }

            if (comparison != 0)
            {
                return comparison;
            }

            var tie = emailTieBreak
                ? string.Compare(tieBreak(left), tieBreak(right), StringComparison.OrdinalIgnoreCase)
                : string.CompareOrdinal(tieBreak(left), tieBreak(right));
            return descending ? -tie : tie;
        });
        return matched;
    }

    public static QueryCell? TenantCell(TenantRecord row, string path)
    {
        return path switch
        {
            "id" => Text(row.Id, email: false),
            "firstMemberId" => Text(row.FirstMemberId, email: false),
            "name" => Text(row.Name, email: false),
            "description" => row.Description is null ? null : Text(row.Description, email: false),
            "status" => row.Status is null ? null : Text(row.Status, email: false),
            "pageSizeDefault" => row.PageSizeDefault is int size ? Number(size) : null,
            "pageSizeMax" => row.PageSizeMax is int max ? Number(max) : null,
            "token" => row.Token is null ? null : Text(row.Token, email: false),
            _ => null,
        };
    }

    public static QueryCell? MemberCell(MemberRecord row, string path)
    {
        return path switch
        {
            "email" => Text(row.Email, email: true),
            "isTenantOwner" => Flag(row.IsTenantOwner),
            "invitationSent" => Flag(row.InvitationSent),
            "token" => row.Token is null ? null : Text(row.Token, email: false),
            _ => null,
        };
    }

    public static QueryCell? WorkspaceCell(WorkspaceRecord row, string path)
    {
        return path switch
        {
            "id" => Text(row.Id, email: false),
            "name" => Text(row.Name, email: false),
            "description" => row.Description is null ? null : Text(row.Description, email: false),
            _ => null,
        };
    }

    public static QueryCell? WorkspaceMemberCell(WorkspaceMemberRecord row, string path)
    {
        return path switch
        {
            "email" => Text(row.Email, email: true),
            "role" => Text(row.Role.ToString(), email: false),
            _ => null,
        };
    }

    public static QueryCell? ListCell(Rest.ListRecord row, string path)
    {
        return path switch
        {
            "workspaceId" => Text(row.workspaceId, email: false),
            "id" => Text(row.Id, email: false),
            "name" => Text(row.Name, email: false),
            "description" => row.Description is null ? null : Text(row.Description, email: false),
            "ejs" => row.ejs is null ? null : Text(SchemaJson.Write(row.ejs), email: false),
            "schemaVersion" => row.SchemaVersion is int version ? Number(version) : null,
            _ => null,
        };
    }

    #region private

    private static bool NeedsClient(QueryOptions options, IReadOnlyDictionary<string, CatalogField> fields)
    {
        foreach (var filter in options.Filters)
        {
            if (!fields.TryGetValue(filter.Path, out var field) || !field.ServerFilter)
            {
                return true;
            }
        }

        if (options.OrderBy is { } order)
        {
            if (!fields.TryGetValue(order.Path, out var field) || !field.ServerSort)
            {
                return true;
            }
        }

        return false;
    }

    private static bool Matches<T>(T row, QueryPlan plan, Func<T, string, QueryCell?> read)
    {
        foreach (var filter in plan.Options.Filters)
        {
            var stored = read(row, filter.Path);
            if (stored is null || !plan.Fields.TryGetValue(filter.Path, out var field) || !ConditionMatches(stored.Value, filter, field))
            {
                return false;
            }
        }

        return true;
    }

    private static bool ConditionMatches(QueryCell stored, FilterCondition filter, CatalogField field)
    {
        if (filter.Op == FilterOperator.In)
        {
            if (filter.Value.ValueKind != JsonValueKind.Array)
            {
                return false;
            }

            foreach (var item in filter.Value.EnumerateArray())
            {
                if (TryLiteral(item, field, out var candidate) && CompareCells(stored, candidate) == 0)
                {
                    return true;
                }
            }

            return false;
        }

        if (!TryLiteral(filter.Value, field, out var literal))
        {
            return false;
        }

        var comparison = CompareCells(stored, literal);
        return filter.Op switch
        {
            FilterOperator.Eq => comparison == 0,
            FilterOperator.Ne => comparison != 0,
            FilterOperator.Lt => comparison < 0,
            FilterOperator.Le => comparison <= 0,
            FilterOperator.Gt => comparison > 0,
            FilterOperator.Ge => comparison >= 0,
            FilterOperator.StartsWith => stored.Text is not null && literal.Text is not null && stored.Text.StartsWith(literal.Text, StringComparison.Ordinal),
            FilterOperator.Contains => stored.Text is not null && literal.Text is not null && stored.Text.Contains(literal.Text, StringComparison.Ordinal),
            _ => false,
        };
    }

    private static bool TryLiteral(JsonElement element, CatalogField field, out QueryCell cell)
    {
        cell = default;
        switch (field.TypeName)
        {
            case "String":
            {
                if (element.ValueKind != JsonValueKind.String)
                {
                    return false;
                }

                cell = Text(element.GetString() ?? "", field.Email);
                return true;
            }
            case "Boolean":
            {
                if (element.ValueKind is not JsonValueKind.True and not JsonValueKind.False)
                {
                    return false;
                }

                cell = Flag(element.GetBoolean());
                return true;
            }
            case "Int32":
            {
                if (element.ValueKind != JsonValueKind.Number || !element.TryGetInt32(out var number))
                {
                    return false;
                }

                cell = Number(number);
                return true;
            }
            default:
            {
                return false;
            }
        }
    }

    private static int CompareCells(QueryCell? left, QueryCell? right)
    {
        if (left is null && right is null)
        {
            return 0;
        }

        if (left is null)
        {
            return -1;
        }

        if (right is null)
        {
            return 1;
        }

        if (left.Value.Kind == CellKind.Number && right.Value.Kind == CellKind.Number)
        {
            return left.Value.Number.CompareTo(right.Value.Number);
        }

        if (left.Value.Kind == CellKind.Boolean && right.Value.Kind == CellKind.Boolean)
        {
            return left.Value.Flag.CompareTo(right.Value.Flag);
        }

        return string.CompareOrdinal(left.Value.Text, right.Value.Text);
    }

    private static bool OperatorAllowed(string typeName, string op)
    {
        return typeName switch
        {
            "String" => op is "eq" or "ne" or "lt" or "le" or "gt" or "ge" or "in" or "startsWith" or "contains",
            "Boolean" => op is "eq" or "ne",
            "Int32" => op is "eq" or "ne" or "lt" or "le" or "gt" or "ge" or "in",
            _ => false,
        };
    }

    private static string OperatorName(FilterOperator op)
    {
        return op switch
        {
            FilterOperator.Eq => "eq",
            FilterOperator.Ne => "ne",
            FilterOperator.Lt => "lt",
            FilterOperator.Le => "le",
            FilterOperator.Gt => "gt",
            FilterOperator.Ge => "ge",
            FilterOperator.In => "in",
            FilterOperator.StartsWith => "startsWith",
            FilterOperator.Contains => "contains",
            _ => "",
        };
    }

    private static Type EntityType(CatalogKind kind)
    {
        return kind switch
        {
            CatalogKind.Tenant => typeof(TenantRecord),
            CatalogKind.Member => typeof(MemberRecord),
            CatalogKind.Workspace => typeof(WorkspaceRecord),
            CatalogKind.WorkspaceMember => typeof(WorkspaceMemberRecord),
            CatalogKind.List => typeof(Rest.ListRecord),
            _ => typeof(ItemRecord),
        };
    }

    private static IReadOnlyDictionary<string, CatalogField> Fields(CatalogKind kind)
    {
        return kind switch
        {
            CatalogKind.Tenant => TenantFields,
            CatalogKind.Member => MemberFields,
            CatalogKind.Workspace => WorkspaceFields,
            CatalogKind.WorkspaceMember => WorkspaceMemberFields,
            CatalogKind.List => ListFields,
            _ => ItemFields,
        };
    }

    private static QueryCell Text(string text, bool email)
    {
        var stored = email ? text.Trim().ToLowerInvariant() : text;
        return new QueryCell(CellKind.String, stored, 0, false);
    }

    private static QueryCell Flag(bool flag)
    {
        return new QueryCell(CellKind.Boolean, null, 0, flag);
    }

    private static QueryCell Number(int number)
    {
        return new QueryCell(CellKind.Number, null, number, false);
    }

    private static readonly Dictionary<string, CatalogField> TenantFields = new(StringComparer.Ordinal)
    {
        ["id"] = new("String", true, true, false, false, false),
        ["firstMemberId"] = new("String", true, true, false, false, false),
        ["name"] = new("String", true, true, false, false, false),
        ["description"] = new("String", false, true, false, false, false),
        ["status"] = new("String", false, true, false, false, false),
        ["pageSizeDefault"] = new("Int32", false, true, false, false, false),
        ["pageSizeMax"] = new("Int32", false, true, false, false, false),
        ["token"] = new("String", false, true, false, false, false),
    };

    private static readonly Dictionary<string, CatalogField> MemberFields = new(StringComparer.Ordinal)
    {
        ["email"] = new("String", true, true, true, true, true),
        ["isTenantOwner"] = new("Boolean", true, true, true, true, false),
        ["invitationSent"] = new("Boolean", true, true, true, true, false),
        ["token"] = new("String", false, true, false, false, false),
    };

    private static readonly Dictionary<string, CatalogField> WorkspaceFields = new(StringComparer.Ordinal)
    {
        ["id"] = new("String", true, true, false, false, false),
        ["name"] = new("String", true, true, true, true, false),
        ["description"] = new("String", false, true, true, false, false),
    };

    private static readonly Dictionary<string, CatalogField> WorkspaceMemberFields = new(StringComparer.Ordinal)
    {
        ["email"] = new("String", true, true, true, true, true),
        ["role"] = new("String", true, true, true, false, false),
    };

    private static readonly Dictionary<string, CatalogField> ListFields = new(StringComparer.Ordinal)
    {
        ["workspaceId"] = new("String", true, true, false, false, false),
        ["id"] = new("String", true, true, false, false, false),
        ["name"] = new("String", true, true, true, true, false),
        ["description"] = new("String", false, true, true, false, false),
        ["ejs"] = new("String", false, true, false, false, false),
        ["schemaVersion"] = new("Int32", false, true, true, true, false),
    };

    private static readonly Dictionary<string, CatalogField> ItemFields = new(StringComparer.Ordinal);

    #endregion
}

internal enum CatalogKind
{
    Tenant,
    Member,
    Workspace,
    WorkspaceMember,
    List,
    Item,
}

internal readonly record struct CatalogField(string TypeName, bool Required, bool Sortable, bool ServerFilter, bool ServerSort, bool Email);

internal enum CellKind
{
    String,
    Number,
    Boolean,
}

internal readonly record struct QueryCell(CellKind Kind, string? Text, int Number, bool Flag);

internal sealed class QueryPlan
{
    public QueryPlan(QueryOptions options, IReadOnlyDictionary<string, CatalogField> fields, bool clientSide)
    {
        Options = options;
        Fields = fields;
        ClientSide = clientSide;
    }

    public static QueryPlan Empty { get; } = new(new QueryOptions(), new Dictionary<string, CatalogField>(), clientSide: false);

    public QueryOptions Options { get; }

    public IReadOnlyDictionary<string, CatalogField> Fields { get; }

    public bool ClientSide { get; }

    public IReadOnlyList<FilterCondition>? ServerWhere
    {
        get { return ClientSide || Options.Filters.Count == 0 ? null : Options.Filters; }
    }

    public OrderBy? ServerOrder
    {
        get { return ClientSide ? null : Options.OrderBy; }
    }
}
