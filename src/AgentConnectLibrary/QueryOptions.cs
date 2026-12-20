using System.Linq.Expressions;
using System.Text.Json;

namespace AgentConnectLibrary;

/// <summary>A sort direction for <see cref="QueryOptionsBuilder{T}.OrderBy"/>.</summary>
public enum SortDirection
{
    /// <summary>Sort ascending.</summary>
    Ascending,

    /// <summary>Sort descending.</summary>
    Descending,
}

/// <summary>The filters and sort built by <see cref="QueryOptionsBuilder{T}"/>.</summary>
public sealed record QueryOptions
{
    /// <summary>Gets the <c>where</c> conditions, in the order they were added.</summary>
    public List<FilterCondition> Filters { get; init; } = [];

    /// <summary>Gets or sets the sort. Only the last <c>OrderBy</c> is kept.</summary>
    public OrderBy? OrderBy { get; set; }
}

/// <summary>Builds a <see cref="QueryOptions"/> for one List method.</summary>
/// <typeparam name="T">The entity type, or a caller type for <c>QueryItemsAsync</c>.</typeparam>
public sealed class QueryOptionsBuilder<T>
{
    /// <summary>
    /// Adds a condition from a property expression such as <c>p =&gt; p.Name</c> or <c>p =&gt; p.Address.City</c>.
    /// </summary>
    /// <typeparam name="TProperty">The property type.</typeparam>
    /// <param name="property">The property access.</param>
    /// <param name="op">The operator.</param>
    /// <param name="value">The comparison value. Null becomes JSON null.</param>
    /// <returns>This builder.</returns>
    public QueryOptionsBuilder<T> Where<TProperty>(Expression<Func<T, TProperty>> property, FilterOperator op, TProperty value)
    {
        ArgumentNullException.ThrowIfNull(property);
        _options.Filters.Add(new FilterCondition
        {
            Path = PathOf(property, lowerCase: LowerCasePaths()),
            Op = op,
            Value = ToJson(value),
        });
        return this;
    }

    /// <summary>Adds a condition whose property name is used as given.</summary>
    /// <param name="propertyName">The property name.</param>
    /// <param name="op">The operator.</param>
    /// <param name="value">The comparison value. Null becomes JSON null.</param>
    /// <returns>This builder.</returns>
    public QueryOptionsBuilder<T> Where(string propertyName, FilterOperator op, object? value)
    {
        if (string.IsNullOrWhiteSpace(propertyName))
        {
            throw new ArgumentException("The property name is required.", nameof(propertyName));
        }

        _options.Filters.Add(new FilterCondition
        {
            Path = propertyName,
            Op = op,
            Value = ToJson(value),
        });
        return this;
    }

    /// <summary>Sets the sort. Only the last call counts. The default direction is ascending.</summary>
    /// <typeparam name="TProperty">The property type.</typeparam>
    /// <param name="property">The property access.</param>
    /// <param name="direction">The direction.</param>
    /// <returns>This builder.</returns>
    public QueryOptionsBuilder<T> OrderBy<TProperty>(Expression<Func<T, TProperty>> property, SortDirection direction = SortDirection.Ascending)
    {
        ArgumentNullException.ThrowIfNull(property);
        _options.OrderBy = new OrderBy
        {
            Path = PathOf(property, lowerCase: LowerCasePaths()),
            Desc = direction == SortDirection.Descending,
        };
        return this;
    }

    /// <summary>Returns the filters and the last sort.</summary>
    /// <returns>The built options.</returns>
    public QueryOptions Build()
    {
        return _options;
    }

    #region private

    private readonly QueryOptions _options = new();

    private static bool LowerCasePaths()
    {
        var type = typeof(T);
        return type == typeof(Rest.TenantRecord)
            || type == typeof(Rest.MemberRecord)
            || type == typeof(Rest.WorkspaceRecord)
            || type == typeof(Rest.WorkspaceMemberRecord)
            || type == typeof(Rest.ListRecord);
    }

    private static string PathOf(LambdaExpression expression, bool lowerCase)
    {
        var names = new List<string>();
        Expression? current = expression.Body;
        while (current is not null)
        {
            if (current is UnaryExpression unary
                && (unary.NodeType == ExpressionType.Convert || unary.NodeType == ExpressionType.ConvertChecked))
            {
                current = unary.Operand;
                continue;
            }

            if (current is MemberExpression member && member.Member is System.Reflection.PropertyInfo)
            {
                names.Add(member.Member.Name);
                current = member.Expression;
                continue;
            }

            if (current is ParameterExpression)
            {
                break;
            }

            throw new ArgumentException("Expression must be a property access");
        }

        if (names.Count == 0)
        {
            throw new ArgumentException("Expression must be a property access");
        }

        names.Reverse();
        if (lowerCase)
        {
            for (var index = 0; index < names.Count; index++)
            {
                names[index] = ToCamel(names[index]);
            }
        }

        return string.Join('.', names);
    }

    private static string ToCamel(string name)
    {
        if (name.Length == 0 || char.IsLower(name[0]))
        {
            return name;
        }

        return char.ToLowerInvariant(name[0]) + name[1..];
    }

    private static JsonElement ToJson(object? value)
    {
        return JsonSerializer.SerializeToElement(value);
    }

    #endregion
}

/// <summary>Starts a <see cref="QueryOptionsBuilder{T}"/>.</summary>
public static class Query
{
    /// <summary>Creates a builder for <typeparamref name="T"/>.</summary>
    /// <typeparam name="T">The entity type, or a caller type for <c>QueryItemsAsync</c>.</typeparam>
    /// <returns>A new builder.</returns>
    public static QueryOptionsBuilder<T> For<T>()
    {
        return new QueryOptionsBuilder<T>();
    }
}
