using System.Collections;
using Microsoft.AspNetCore.OpenApi;
using Microsoft.OpenApi;

namespace Plumbum.WebApi.OpenApi;

public static class OpenApiExtensions
{
    public static OpenApiOptions AddLogicResultTransformer(this OpenApiOptions options)
    {
        options.AddSchemaTransformer(TransformLogicResultSchemas);
        options.CreateSchemaReferenceId = new LogicResultSchemaReferenceIdTransformer(options.CreateSchemaReferenceId)
            .CreateSchemaReferenceId;

        return options;
    }

    private static async Task TransformLogicResultSchemas(OpenApiSchema schema, OpenApiSchemaTransformerContext context, CancellationToken cancellationToken)
    {
        var resultType = context.JsonTypeInfo.Type;
        var genericResultType = resultType.IsGenericType && resultType.GetGenericTypeDefinition() == typeof(ILogicResult<>)
            ? resultType
            : resultType.GetInterfaces()
                .FirstOrDefault(type => type.IsGenericType && type.GetGenericTypeDefinition() == typeof(ILogicResult<>));
        if (genericResultType is null)
            return;

        var valueType = genericResultType.GenericTypeArguments[0];
        var ienumerable = valueType.GetInterfaces()
            .FirstOrDefault(i => i.IsGenericType && i.GetGenericTypeDefinition() == typeof(IEnumerable<>));
        if (valueType.IsGenericType && ienumerable is not null)
        {
            valueType = ienumerable.GetGenericArguments()[0];
            var valueSchema = await context.GetOrCreateSchemaAsync(valueType, null, cancellationToken);
            schema.Type = JsonSchemaType.Array;
            schema.Items = valueSchema;
            schema.AllOf = null;
        }
        else
        {
            var valueSchema = await context.GetOrCreateSchemaAsync(valueType, null, cancellationToken);
            schema.Type = null;
            schema.Items = null;
            schema.AllOf = [valueSchema];
        }
        schema.Properties?.Clear();
        schema.Required?.Clear();
        schema.AdditionalProperties = null;
        schema.AdditionalPropertiesAllowed = true;
    }

    private class LogicResultSchemaReferenceIdTransformer(
        Func<System.Text.Json.Serialization.Metadata.JsonTypeInfo, string?> _defaultCreator)
    {
        public string? CreateSchemaReferenceId(System.Text.Json.Serialization.Metadata.JsonTypeInfo jsonType)
        {
            var type = jsonType.Type;
            if (!type.IsGenericType || type.GetGenericTypeDefinition() != typeof(ILogicResult<>))
                return CreateSchemaReferenceIdForIEnumerableType(type)
                    ?? _defaultCreator(jsonType);

            return null;
        }
    }

    private static Type? AsIEnumerable(this Type type)
        => type.IsGenericType && type.GetGenericTypeDefinition() == typeof(IEnumerable<>)
            ? type
            : type.GetInterfaces()
                .FirstOrDefault(i => i.IsGenericType && i.GetGenericTypeDefinition() == typeof(IEnumerable<>));

    private static string? CreateSchemaReferenceIdForIEnumerableType(Type? type)
    {
        if (type is null || !type.IsGenericType || type.GetInterfaces().Any(i => i.IsGenericType && i.GetGenericTypeDefinition() == typeof(IDictionary)))
            return null;

        var ienumerable = type.AsIEnumerable();
        if (ienumerable is null)
            return null;

        var arrayItemType = ienumerable.GetGenericArguments()[0];

        return $"ArrayOf{CreateSchemaReferenceIdForIEnumerableType(arrayItemType) ?? arrayItemType.Name}";
    }
}

