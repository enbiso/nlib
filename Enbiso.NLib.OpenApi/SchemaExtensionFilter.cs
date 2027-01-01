using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.Json.Serialization;
using Enbiso.NLib.OpenApi.Attributes;
using Enbiso.NLib.OpenApi.Attributes.Actions;
using Microsoft.OpenApi;
using Swashbuckle.AspNetCore.SwaggerGen;

namespace Enbiso.NLib.OpenApi
{
    /// <summary>
    /// Writes the <see cref="ExtAttribute"/>s of a type and its properties to the schema
    /// </summary>
    public class SchemaExtensionFilter : ISchemaFilter
    {
        public void Apply(IOpenApiSchema schema, SchemaFilterContext context)
        {
            AddExtensions(schema, context.Type);

            foreach (var property in context.Type.GetProperties())
            {
                var name = property.GetCustomAttribute<JsonPropertyNameAttribute>()?.Name ??
                           JsonNamingPolicy.CamelCase.ConvertName(property.Name);
                if (schema.Properties != null && schema.Properties.TryGetValue(name, out var propertySchema))
                    AddExtensions(propertySchema, property);
            }
        }

        private static void AddExtensions(IOpenApiSchema schema, MemberInfo member)
        {
            // OpenAPI ignores anything next to a reference
            if (schema is not OpenApiSchema target) return;

            foreach (var attribute in member.GetCustomAttributes(false).OfType<ExtAttribute>())
            {
                target.Extensions ??= new Dictionary<string, IOpenApiExtension>();
                if (attribute is not ExtActionAttribute)
                    target.Extensions[attribute.Name] = new JsonNodeExtension(attribute.Value);
                else if (target.Extensions.TryGetValue(attribute.Name, out var existing) &&
                         existing is JsonNodeExtension { Node: JsonArray actions })
                    actions.Add(attribute.Value);
                else
                    target.Extensions[attribute.Name] = new JsonNodeExtension(new JsonArray(attribute.Value));
            }
        }
    }
}
