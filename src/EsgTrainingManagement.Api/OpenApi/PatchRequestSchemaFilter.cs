using EsgTrainingManagement.Api.DTOs;
using Microsoft.OpenApi.Any;
using Microsoft.OpenApi.Models;
using Swashbuckle.AspNetCore.SwaggerGen;

namespace EsgTrainingManagement.Api.OpenApi;

public sealed class PatchRequestSchemaFilter : ISchemaFilter
{
    public void Apply(OpenApiSchema schema, SchemaFilterContext context)
    {
        OpenApiObject? example = context.Type switch
        {
            var type when type == typeof(UpdateEmployeeRequest) => new() { ["isActive"] = new OpenApiBoolean(false) },
            var type when type == typeof(UpdateTrainingRequest) => new() { ["validityMonths"] = new OpenApiInteger(0) },
            var type when type == typeof(UpdateRequirementRequest) => new() { ["isMandatory"] = new OpenApiBoolean(false) },
            _ => null
        };
        if (example is null) return;

        schema.MinProperties = 1;
        schema.AdditionalPropertiesAllowed = false;
        schema.Example = example;
        foreach (var property in schema.Properties.Values) property.Nullable = false;
    }
}
