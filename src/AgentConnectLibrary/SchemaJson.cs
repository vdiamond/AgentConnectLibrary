using System.Text.Json;
using EasyJsonSchema;

namespace AgentConnectLibrary;

internal static class SchemaJson
{
    private static readonly JsonSerializerOptions Options = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        DefaultIgnoreCondition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull,
    };

    public static string Write(EasyJsonSchema.EasyJsonSchema schema)
    {
        ArgumentNullException.ThrowIfNull(schema);
        return JsonSerializer.Serialize(schema, Options);
    }

    public static bool TrySerialize(EasyJsonSchemaService service, EasyJsonSchema.EasyJsonSchema schema, out string errorOrSchema)
    {
        ArgumentNullException.ThrowIfNull(service);
        ArgumentNullException.ThrowIfNull(schema);
        return service.SerializeEasyJsonSchema(schema, out errorOrSchema, writeIndented: false);
    }

    public static EasyJsonSchema.EasyJsonSchema? Read(string? json, EasyJsonSchemaService service)
    {
        if (string.IsNullOrWhiteSpace(json))
        {
            return null;
        }

        if (!service.DeserializeEasyJsonSchema(json, out var schema, out _) || schema is null)
        {
            throw new AgentConnectException(AgentConnectErrorKind.Server, LibraryMessages.Unreadable);
        }

        return schema;
    }
}
