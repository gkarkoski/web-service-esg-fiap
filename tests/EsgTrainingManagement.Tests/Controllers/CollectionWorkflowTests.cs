using System.Net;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using Microsoft.AspNetCore.Hosting;
using Xunit;

namespace EsgTrainingManagement.Tests.Controllers;

public class CollectionWorkflowTests
{
    [Fact]
    public async Task CollectionRequestsExecuteInOrderAgainstTheApi()
    {
        var root = new DirectoryInfo(AppContext.BaseDirectory);
        while (root is not null && !File.Exists(Path.Combine(root.FullName, "web-service-esg-fiap.sln"))) root = root.Parent;
        Assert.NotNull(root);
        using var document = JsonDocument.Parse(await File.ReadAllTextAsync(Path.Combine(root!.FullName, "collections", "EsgTrainingManagement.postman_collection.json")));
        var variables = document.RootElement.GetProperty("variable").EnumerateArray().ToDictionary(x => x.GetProperty("key").GetString()!, x => x.GetProperty("value").GetString()!);
        variables["base_url"] = "";
        Assert.Empty(variables["employee_delete_id"]);
        Assert.Empty(variables["record_id"]);
        Assert.Empty(variables["training_delete_id"]);
        Assert.Empty(variables["requirement_delete_training_id"]);
        await using var factory = new CustomWebApplicationFactory();
        using var client = await factory.CreateSeededClientAsync(null);
        foreach (var folder in document.RootElement.GetProperty("item").EnumerateArray())
        foreach (var item in folder.GetProperty("item").EnumerateArray())
        {
            string Substitute(string text)
            {
                foreach (var variable in variables) text = text.Replace("{{" + variable.Key + "}}", variable.Value);
                return text;
            }
            var request = item.GetProperty("request");
            var method = request.GetProperty("method").GetString()!;
            var url = Substitute(request.GetProperty("url").GetString()!);
            using var message = new HttpRequestMessage(new HttpMethod(method), url);
            if (request.TryGetProperty("body", out var body)) message.Content = new StringContent(Substitute(body.GetProperty("raw").GetString()!), Encoding.UTF8, "application/json");
            var response = await client.SendAsync(message);
            var expected = method switch
            {
                "GET" => HttpStatusCode.OK,
                "PATCH" when url.StartsWith("/api/job-roles/") => HttpStatusCode.NoContent,
                "PATCH" => HttpStatusCode.OK,
                "DELETE" => HttpStatusCode.NoContent,
                "POST" when url == "/api/auth/login" => HttpStatusCode.OK,
                "POST" when url.StartsWith("/api/job-roles/") => HttpStatusCode.NoContent,
                "POST" => HttpStatusCode.Created,
                _ => throw new InvalidOperationException($"Unsupported collection method {method}.")
            };
            Assert.True(expected == response.StatusCode, $"{item.GetProperty("name").GetString()}: expected {expected}, got {response.StatusCode}: {await response.Content.ReadAsStringAsync()}");
            if (method == "POST" && url == $"/api/job-roles/2/trainings/{variables["training_id"]}")
                variables["requirement_delete_training_id"] = variables["training_id"];
            if (method != "POST" || expected == HttpStatusCode.NoContent) continue;
            var json = await response.Content.ReadFromJsonAsync<JsonElement>();
            if (url == "/api/auth/login") client.DefaultRequestHeaders.Authorization = new("Bearer", json.GetProperty("token").GetString());
            else if (url == "/api/employees")
            {
                var variable = item.GetProperty("name").GetString() == "Register disposable employee"
                    ? "employee_delete_id"
                    : "employee_id";
                variables[variable] = json.GetProperty("id").GetString()!;
            }
            else if (url == "/api/trainings")
            {
                var variable = item.GetProperty("name").GetString() == "Create disposable training"
                    ? "training_delete_id"
                    : "training_id";
                variables[variable] = json.GetProperty("id").ToString();
            }
            else if (url == "/api/training-records") variables["record_id"] = json.GetProperty("id").ToString();
        }
    }

    [Fact]
    public async Task DevelopmentSwaggerIncludesAllSixControllers()
    {
        await using var factory = new CustomWebApplicationFactory();
        using var development = factory.WithWebHostBuilder(b => b.UseEnvironment("Development"));
        using var client = development.CreateClient();
        var response = await client.GetAsync("/swagger/v1/swagger.json");
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var json = await response.Content.ReadFromJsonAsync<JsonElement>();
        Assert.Matches(@"^3\.\d+\.\d+$", json.GetProperty("openapi").GetString()!);
        var ui = await client.GetStringAsync("/swagger/index.js");
        Assert.Contains("v1/swagger.json", ui);
        var bundle = await client.GetStringAsync("/swagger/swagger-ui-bundle.js");
        Assert.DoesNotContain(@"^3\.0\.([0123])", bundle);
        var paths = json.GetProperty("paths");
        var login = paths.GetProperty("/api/auth/login").GetProperty("post");
        Assert.False(json.TryGetProperty("security", out _));
        Assert.False(login.TryGetProperty("security", out _));
        foreach (var path in new[] { "/api/employees", "/api/trainings", "/api/job-roles", "/api/training-records", "/api/compliance/issues" })
        {
            var security = paths.GetProperty(path).GetProperty("get").GetProperty("security");
            Assert.True(security[0].TryGetProperty("Bearer", out _));
        }

        var indicators = paths.GetProperty("/api/compliance/esg-indicators").GetProperty("get");
        Assert.True(indicators.GetProperty("security")[0].TryGetProperty("Bearer", out _));
        Assert.Contains("previous array", indicators.GetProperty("description").GetString());
        var window = Assert.Single(indicators.GetProperty("parameters").EnumerateArray());
        Assert.Equal("expirationWindowDays", window.GetProperty("name").GetString());
        Assert.Equal(30, window.GetProperty("schema").GetProperty("default").GetInt32());
        var responses = indicators.GetProperty("responses");
        Assert.True(responses.TryGetProperty("400", out _));
        var responseSchema = responses.GetProperty("200").GetProperty("content").GetProperty("application/json")
            .GetProperty("schema");
        Assert.EndsWith("/EsgIndicatorResponse", responseSchema.GetProperty("$ref").GetString());
        var schemas = json.GetProperty("components").GetProperty("schemas");
        var employee = schemas.GetProperty("ComplianceEmployeeResponse").GetProperty("properties");
        Assert.True(employee.TryGetProperty("department", out _));
        var trainings = schemas.GetProperty("MandatoryTrainingComplianceResponse").GetProperty("properties");
        Assert.False(trainings.TryGetProperty("employeeId", out _));

        var employeeActions = paths.GetProperty("/api/employees/{employeeId}");
        var patch = employeeActions.GetProperty("patch");
        Assert.Contains("Admin or RH", patch.GetProperty("description").GetString());
        Assert.True(patch.GetProperty("security")[0].TryGetProperty("Bearer", out _));
        Assert.True(patch.GetProperty("responses").TryGetProperty("409", out _));
        var patchSchema = schemas.GetProperty("UpdateEmployeeRequest");
        Assert.True(!patchSchema.TryGetProperty("required", out var required) || required.GetArrayLength() == 0);
        string[] editable = ["email", "employeeNumber", "hireDate", "isActive", "jobRole", "name"];
        Assert.Equal(editable, patchSchema.GetProperty("properties").EnumerateObject().Select(item => item.Name).Order());
        var delete = employeeActions.GetProperty("delete");
        Assert.Contains("Admin only", delete.GetProperty("description").GetString());
        var deleteResponses = delete.GetProperty("responses");
        Assert.True(deleteResponses.TryGetProperty("204", out _));
        Assert.True(deleteResponses.TryGetProperty("409", out _));

        var recordDelete = paths.GetProperty("/api/training-records/{recordId}").GetProperty("delete");
        Assert.Contains("Admin only", recordDelete.GetProperty("description").GetString());
        Assert.True(recordDelete.GetProperty("security")[0].TryGetProperty("Bearer", out _));
        Assert.True(recordDelete.GetProperty("responses").TryGetProperty("204", out _));

        Assert.Contains("Admin or RH", paths.GetProperty("/api/trainings").GetProperty("post")
            .GetProperty("description").GetString());
        var trainingActions = paths.GetProperty("/api/trainings/{trainingId}");
        var trainingPatch = trainingActions.GetProperty("patch");
        Assert.Contains("new completions", trainingPatch.GetProperty("description").GetString());
        var trainingSchema = schemas.GetProperty("UpdateTrainingRequest");
        Assert.True(!trainingSchema.TryGetProperty("required", out required) || required.GetArrayLength() == 0);
        Assert.True(trainingActions.GetProperty("delete").GetProperty("responses").TryGetProperty("409", out _));

        var requirements = paths.GetProperty("/api/job-roles/{jobRoleId}/trainings/{trainingId}");
        foreach (var method in new[] { "post", "patch", "delete" })
        {
            var operation = requirements.GetProperty(method);
            Assert.Contains("Admin or RH", operation.GetProperty("description").GetString());
            Assert.True(operation.GetProperty("security")[0].TryGetProperty("Bearer", out _));
            Assert.True(operation.GetProperty("responses").TryGetProperty("204", out _));
        }
        var requirementSchema = schemas.GetProperty("UpdateRequirementRequest");
        Assert.True(!requirementSchema.TryGetProperty("required", out required) || required.GetArrayLength() == 0);
        Assert.True(schemas.GetProperty("JobRoleResponse").GetProperty("properties").TryGetProperty("optionalTrainings", out _));

        foreach (var schema in new[] { patchSchema, trainingSchema, requirementSchema })
        {
            Assert.Equal(1, schema.GetProperty("minProperties").GetInt32());
            Assert.False(schema.GetProperty("additionalProperties").GetBoolean());
            Assert.DoesNotContain(schema.GetProperty("properties").EnumerateObject(), property =>
                property.Value.TryGetProperty("nullable", out var nullable) && nullable.GetBoolean());
        }
        Assert.False(patchSchema.GetProperty("example").GetProperty("isActive").GetBoolean());
        Assert.Equal(0, trainingSchema.GetProperty("example").GetProperty("validityMonths").GetInt32());
        Assert.False(requirementSchema.GetProperty("example").GetProperty("isMandatory").GetBoolean());
    }
}
