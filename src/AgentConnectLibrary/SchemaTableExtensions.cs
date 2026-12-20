using Table;

namespace EasyJsonSchema;

/// <summary>Builds a DynamicTable whose columns match an EasyJsonSchema document.</summary>
public static class SchemaTableExtensions
{
    /// <summary>
    /// Makes a table with one column per schema property.
    /// Boolean, Byte, Int16, Int32, Int64, Single, Double, Decimal, and DateTime keep that type.
    /// Every other type, including arrays and objects, becomes String.
    /// </summary>
    /// <param name="schema">The schema.</param>
    /// <returns>An empty table.</returns>
    public static IDynamicTable ToTable(this EasyJsonSchema schema)
    {
        ArgumentNullException.ThrowIfNull(schema);
        var table = new DynamicTable();
        foreach (var property in schema.Properties)
        {
            table.columns.NewColumn(property.Name, ColumnType(property.Type));
        }

        return table;
    }

    #region private

    private static TypeCode ColumnType(string type)
    {
        return type switch
        {
            "Boolean" => TypeCode.Boolean,
            "Byte" => TypeCode.Byte,
            "Int16" => TypeCode.Int16,
            "Int32" => TypeCode.Int32,
            "Int64" => TypeCode.Int64,
            "Single" => TypeCode.Single,
            "Double" => TypeCode.Double,
            "Decimal" => TypeCode.Decimal,
            "DateTime" => TypeCode.DateTime,
            _ => TypeCode.String,
        };
    }

    #endregion
}
