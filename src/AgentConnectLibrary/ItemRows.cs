using System.Globalization;
using System.Text;
using System.Text.Json;
using Table;

namespace AgentConnectLibrary;

internal static class ItemRows
{
    public const string IdColumn = "id";

    public const string SchemaVersionColumn = "schemaversion";

    public const string DataColumn = "data";

    public static void Fill(IRow row, string id, int schemaVersion, string? dataJson)
    {
        ArgumentNullException.ThrowIfNull(row);
        JsonDocument? document = null;
        try
        {
            JsonElement data = default;
            var hasData = false;
            if (dataJson is not null)
            {
                document = JsonDocument.Parse(dataJson);
                data = document.RootElement;
                hasData = true;
            }

            foreach (IColumn column in row.columns)
            {
                if (column.Name == IdColumn)
                {
                    Set(row, column, id);
                    continue;
                }

                if (column.Name == SchemaVersionColumn)
                {
                    Set(row, column, schemaVersion);
                    continue;
                }

                if (column.Name == DataColumn)
                {
                    Set(row, column, dataJson ?? "");
                    continue;
                }

                if (hasData && data.ValueKind == JsonValueKind.Object && data.TryGetProperty(column.Name, out var property))
                {
                    SetFromJson(row, column, property);
                }
                else
                {
                    SetDefault(row, column);
                }
            }
        }
        finally
        {
            document?.Dispose();
        }
    }

    public static string ToJson(IRow row)
    {
        ArgumentNullException.ThrowIfNull(row);
        using var stream = new MemoryStream();
        using (var writer = new Utf8JsonWriter(stream))
        {
            writer.WriteStartObject();
            foreach (IColumn column in row.columns)
            {
                if (column.Name is IdColumn or SchemaVersionColumn or DataColumn)
                {
                    continue;
                }

                writer.WritePropertyName(column.Name);
                WriteValue(writer, row, column);
            }

            writer.WriteEndObject();
        }

        return Encoding.UTF8.GetString(stream.ToArray());
    }

    public static void WriteSchemaVersion(IRow row, int schemaVersion)
    {
        if (row.columns.ColumnExists(SchemaVersionColumn))
        {
            Set(row, row.columns[SchemaVersionColumn], schemaVersion);
        }
    }

    public static string ItemId(IRow row)
    {
        if (!row.columns.ColumnExists(IdColumn))
        {
            throw new ArgumentException("The Item table must have an id column.");
        }

        return row.GetFieldAsString(IdColumn) ?? "";
    }

    #region private

    private static void SetFromJson(IRow row, IColumn column, JsonElement property)
    {
        if (property.ValueKind is JsonValueKind.Null or JsonValueKind.Undefined)
        {
            SetDefault(row, column);
            return;
        }

        if (property.ValueKind is JsonValueKind.Object or JsonValueKind.Array)
        {
            if (column.TypeCode == TypeCode.String)
            {
                row.SetField(column.Name, property.GetRawText());
            }
            else
            {
                SetDefault(row, column);
            }

            return;
        }

        switch (column.TypeCode)
        {
            case TypeCode.Boolean:
                row.SetField(column.Name, property.ValueKind == JsonValueKind.True);
                break;
            case TypeCode.Byte:
                row.SetField(column.Name, property.GetByte());
                break;
            case TypeCode.Int16:
                row.SetField(column.Name, property.GetInt16());
                break;
            case TypeCode.Int32:
                row.SetField(column.Name, property.GetInt32());
                break;
            case TypeCode.Int64:
                row.SetField(column.Name, property.GetInt64());
                break;
            case TypeCode.Single:
                row.SetField(column.Name, property.GetSingle());
                break;
            case TypeCode.Double:
                row.SetField(column.Name, property.GetDouble());
                break;
            case TypeCode.Decimal:
                row.SetField(column.Name, decimal.Parse(property.GetRawText(), CultureInfo.InvariantCulture));
                break;
            case TypeCode.DateTime:
                row.SetField(column.Name, DateTime.Parse(property.GetString() ?? property.GetRawText(), CultureInfo.InvariantCulture, DateTimeStyles.RoundtripKind));
                break;
            default:
                row.SetField(column.Name, property.ValueKind == JsonValueKind.String ? property.GetString() ?? "" : property.GetRawText());
                break;
        }
    }

    private static void Set(IRow row, IColumn column, object value)
    {
        switch (column.TypeCode)
        {
            case TypeCode.Int32 when value is int number:
                row.SetField(column.Name, number);
                break;
            case TypeCode.String:
                row.SetField(column.Name, Convert.ToString(value, CultureInfo.InvariantCulture) ?? "");
                break;
            default:
                row.SetFieldAsObject(column.Name, ConvertTo(column.TypeCode, value));
                break;
        }
    }

    private static object ConvertTo(TypeCode typeCode, object value)
    {
        var text = Convert.ToString(value, CultureInfo.InvariantCulture) ?? "";
        return typeCode switch
        {
            TypeCode.Boolean => bool.Parse(text),
            TypeCode.Byte => byte.Parse(text, CultureInfo.InvariantCulture),
            TypeCode.Int16 => short.Parse(text, CultureInfo.InvariantCulture),
            TypeCode.Int32 => int.Parse(text, CultureInfo.InvariantCulture),
            TypeCode.Int64 => long.Parse(text, CultureInfo.InvariantCulture),
            TypeCode.Single => float.Parse(text, CultureInfo.InvariantCulture),
            TypeCode.Double => double.Parse(text, CultureInfo.InvariantCulture),
            TypeCode.Decimal => decimal.Parse(text, CultureInfo.InvariantCulture),
            TypeCode.DateTime => DateTime.Parse(text, CultureInfo.InvariantCulture, DateTimeStyles.RoundtripKind),
            _ => text,
        };
    }

    private static void SetDefault(IRow row, IColumn column)
    {
        switch (column.TypeCode)
        {
            case TypeCode.Boolean:
                row.SetField(column.Name, false);
                break;
            case TypeCode.Byte:
                row.SetField(column.Name, (byte)0);
                break;
            case TypeCode.Int16:
                row.SetField(column.Name, (short)0);
                break;
            case TypeCode.Int32:
                row.SetField(column.Name, 0);
                break;
            case TypeCode.Int64:
                row.SetField(column.Name, 0L);
                break;
            case TypeCode.Single:
                row.SetField(column.Name, 0f);
                break;
            case TypeCode.Double:
                row.SetField(column.Name, 0d);
                break;
            case TypeCode.Decimal:
                row.SetField(column.Name, 0m);
                break;
            case TypeCode.DateTime:
                row.SetField(column.Name, DateTime.MinValue);
                break;
            default:
                row.SetField(column.Name, "");
                break;
        }
    }

    private static void WriteValue(Utf8JsonWriter writer, IRow row, IColumn column)
    {
        switch (column.TypeCode)
        {
            case TypeCode.Boolean:
                writer.WriteBooleanValue(row.GetField<bool>(column.Name));
                break;
            case TypeCode.Byte:
                writer.WriteNumberValue(row.GetField<byte>(column.Name));
                break;
            case TypeCode.Int16:
                writer.WriteNumberValue(row.GetField<short>(column.Name));
                break;
            case TypeCode.Int32:
                writer.WriteNumberValue(row.GetField<int>(column.Name));
                break;
            case TypeCode.Int64:
                writer.WriteNumberValue(row.GetField<long>(column.Name));
                break;
            case TypeCode.Single:
                writer.WriteNumberValue(row.GetField<float>(column.Name));
                break;
            case TypeCode.Double:
                writer.WriteNumberValue(row.GetField<double>(column.Name));
                break;
            case TypeCode.Decimal:
                writer.WriteRawValue(row.GetField<decimal>(column.Name).ToString(CultureInfo.InvariantCulture));
                break;
            case TypeCode.DateTime:
                writer.WriteStringValue(FormatDateTime(row.GetField<DateTime>(column.Name)));
                break;
            default:
                WriteStringOrRaw(writer, row.GetField<string>(column.Name) ?? "");
                break;
        }
    }

    private static void WriteStringOrRaw(Utf8JsonWriter writer, string text)
    {
        var trimmed = text.TrimStart();
        if (trimmed.StartsWith('{') || trimmed.StartsWith('['))
        {
            try
            {
                using var document = JsonDocument.Parse(text);
                document.RootElement.WriteTo(writer);
                return;
            }
            catch (JsonException)
            {
            }
        }

        writer.WriteStringValue(text);
    }

    private static string FormatDateTime(DateTime value)
    {
        if (value.Kind == DateTimeKind.Utc)
        {
            return value.ToString("yyyy-MM-dd'T'HH:mm:ss.FFFFFFF'Z'", CultureInfo.InvariantCulture);
        }

        return value.ToString("yyyy-MM-dd'T'HH:mm:ss.FFFFFFF", CultureInfo.InvariantCulture);
    }

    #endregion
}
