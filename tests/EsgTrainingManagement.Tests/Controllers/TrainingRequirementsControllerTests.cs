using System.Net;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using EsgTrainingManagement.Api.Data;
using EsgTrainingManagement.Api.DTOs;
using Xunit;

namespace EsgTrainingManagement.Tests.Controllers;

public class TrainingRequirementsControllerTests
{
    [Fact]
    public async Task ListReturnsHttp200()
    {
        await using var factory = new CustomWebApplicationFactory();
        using var client = await factory.CreateSeededClientAsync();
        Assert.Equal(HttpStatusCode.OK, (await client.GetAsync("/api/job-roles")).StatusCode);
    }

    [Fact]
    public async Task LinkReturns204AndDuplicateReturns422()
    {
        await using var factory = new CustomWebApplicationFactory();
        using var client = await factory.CreateSeededClientAsync();
        var path = $"/api/job-roles/1/trainings/{await CreateTrainingAsync(client)}";
        Assert.Equal(HttpStatusCode.NoContent, (await client.PostAsJsonAsync(path, new { daysAfterHire = 30 })).StatusCode);
        Assert.Equal(HttpStatusCode.UnprocessableEntity, (await client.PostAsJsonAsync(path, new { daysAfterHire = 30 })).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await client.PostAsJsonAsync("/api/job-roles/99/trainings/1", new { daysAfterHire = 30 })).StatusCode);
    }

    [Theory]
    [InlineData("Admin")]
    [InlineData("RH")]
    public async Task ManagementAndComplianceReflectPartialChangesAndOptionalRequirements(string role)
    {
        await using var factory = new CustomWebApplicationFactory();
        using var client = await factory.CreateSeededClientAsync(role);
        var id = await CreateTrainingAsync(client);
        var path = $"/api/job-roles/1/trainings/{id}";
        const string indicatorsPath = "/api/compliance/esg-indicators";
        var initial = await client.GetFromJsonAsync<EsgIndicatorResponse>(indicatorsPath);
        Assert.NotNull(initial);
        Assert.Equal(HttpStatusCode.NoContent, (await client.PostAsJsonAsync(path, new { daysAfterHire = 500 })).StatusCode);
        Assert.Equal(HttpStatusCode.UnprocessableEntity,
            (await client.PostAsJsonAsync(path, new { daysAfterHire = 500 })).StatusCode);
        Assert.Equal("WithinDeadline", (await GetComplianceTrainingAsync(client, id))?.GetProperty("status").GetString());

        Assert.Equal(HttpStatusCode.NoContent, (await client.PatchAsJsonAsync(path, new { daysAfterHire = 0 })).StatusCode);
        Assert.Equal("Pending", (await GetComplianceTrainingAsync(client, id))?.GetProperty("status").GetString());
        var withNewObligation = await client.GetFromJsonAsync<EsgIndicatorResponse>(indicatorsPath);
        Assert.Equal(initial.NonCompliantEmployees + 1, withNewObligation!.NonCompliantEmployees);

        Assert.Equal(HttpStatusCode.NoContent, (await client.PatchAsJsonAsync(path, new { isMandatory = false })).StatusCode);
        var optional = await GetRequirementsAsync(client);
        Assert.DoesNotContain(optional.GetProperty("mandatoryTrainings").EnumerateArray(), item => HasId(item, id));
        var optionalTraining = Assert.Single(optional.GetProperty("optionalTrainings").EnumerateArray(),
            item => HasId(item, id));
        Assert.Equal(0, optionalTraining.GetProperty("daysAfterHire").GetInt32());
        Assert.Null(await GetComplianceTrainingAsync(client, id));
        var withOptional = await client.GetFromJsonAsync<EsgIndicatorResponse>(indicatorsPath);
        Assert.Equal(initial.NonCompliantEmployees, withOptional!.NonCompliantEmployees);
        Assert.Equal(HttpStatusCode.Conflict, (await client.DeleteAsync($"/api/trainings/{id}")).StatusCode);

        Assert.Equal(HttpStatusCode.NoContent, (await client.PatchAsJsonAsync(path, new { isMandatory = true })).StatusCode);
        Assert.Equal("Pending", (await GetComplianceTrainingAsync(client, id))?.GetProperty("status").GetString());
        Assert.DoesNotContain((await GetRequirementsAsync(client)).GetProperty("optionalTrainings").EnumerateArray(),
            item => HasId(item, id));

        Assert.Equal(HttpStatusCode.NoContent, (await client.DeleteAsync(path)).StatusCode);
        Assert.Null(await GetComplianceTrainingAsync(client, id));
        Assert.Equal(HttpStatusCode.OK, (await client.GetAsync($"/api/trainings/{id}")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await client.PatchAsJsonAsync(path, new { daysAfterHire = 1 })).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await client.DeleteAsync(path)).StatusCode);
    }

    [Fact]
    public async Task DeletingAnAssociationPreservesCompletionHistory()
    {
        await using var factory = new CustomWebApplicationFactory();
        using var admin = await factory.CreateSeededClientAsync();
        using var rh = await factory.CreateSeededClientAsync("RH");
        const int trainingId = 1;
        var id = DbSeeder.EmployeeId(1);
        var historyPath = $"/api/training-records?employeeId={id}&trainingId={trainingId}";
        var before = await rh.GetFromJsonAsync<PagedResponse<TrainingRecordResponse>>(historyPath);
        Assert.NotNull(before);
        Assert.Single(before.Items);
        Assert.NotNull(await GetComplianceTrainingAsync(rh, trainingId, seedEmployee: 1));
        var path = $"/api/job-roles/1/trainings/{trainingId}";

        Assert.Equal(HttpStatusCode.NoContent, (await rh.DeleteAsync(path)).StatusCode);
        Assert.Null(await GetComplianceTrainingAsync(rh, trainingId, seedEmployee: 1));
        Assert.Equal(HttpStatusCode.OK, (await rh.GetAsync($"/api/trainings/{trainingId}")).StatusCode);
        var after = await rh.GetFromJsonAsync<PagedResponse<TrainingRecordResponse>>(historyPath);
        Assert.NotNull(after);
        Assert.Equal(before.Items, after.Items);
        var roles = await admin.GetFromJsonAsync<JsonElement>("/api/job-roles");
        var otherRole = Assert.Single(roles.GetProperty("items").EnumerateArray(), item => item.GetProperty("id").GetInt32() == 2);
        Assert.Contains(otherRole.GetProperty("mandatoryTrainings").EnumerateArray(), item => HasId(item, trainingId));
    }

    [Theory]
    [InlineData("{}")]
    [InlineData("{\"daysAfterHire\":-1}")]
    [InlineData("{\"daysAfterHire\":36501}")]
    [InlineData("{\"daysAfterHire\":null}")]
    [InlineData("{\"isMandatory\":null}")]
    [InlineData("{\"isMandatory\":0}")]
    [InlineData("{\"jobRoleId\":2,\"daysAfterHire\":20}")]
    [InlineData("{\"trainingId\":2,\"isMandatory\":false}")]
    public async Task PatchRejectsInvalidOrImmutableFields(string json)
    {
        await using var factory = new CustomWebApplicationFactory();
        using var client = await factory.CreateSeededClientAsync("RH");
        using var content = new StringContent(json, Encoding.UTF8, "application/json");
        var response = await client.PatchAsync("/api/job-roles/1/trainings/1", content);
        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        var before = (await GetRequirementsAsync(client)).GetProperty("mandatoryTrainings").EnumerateArray();
        Assert.Equal(30, Assert.Single(before, item => HasId(item, 1)).GetProperty("daysAfterHire").GetInt32());
    }

    [Fact]
    public async Task RequirementOperationsRejectMissingReferences()
    {
        await using var factory = new CustomWebApplicationFactory();
        using var rh = await factory.CreateSeededClientAsync("RH");
        foreach (var path in new[] { "/api/job-roles/99/trainings/1", "/api/job-roles/1/trainings/99999" })
        {
            Assert.Equal(HttpStatusCode.NotFound, (await rh.PostAsJsonAsync(path, new { daysAfterHire = 30 })).StatusCode);
            Assert.Equal(HttpStatusCode.NotFound, (await rh.PatchAsJsonAsync(path, new { isMandatory = false })).StatusCode);
            Assert.Equal(HttpStatusCode.NotFound, (await rh.DeleteAsync(path)).StatusCode);
        }
    }

    [Theory]
    [InlineData(null, HttpStatusCode.Unauthorized)]
    [InlineData("Auditor", HttpStatusCode.Forbidden)]
    public async Task UnprivilegedClientsCannotWriteRequirements(string? role, HttpStatusCode expected)
    {
        await using var factory = new CustomWebApplicationFactory();
        using var client = await factory.CreateSeededClientAsync(role);
        const string path = "/api/job-roles/1/trainings/1";
        Assert.Equal(expected, (await client.PostAsJsonAsync(path, new { daysAfterHire = 30 })).StatusCode);
        Assert.Equal(expected, (await client.PatchAsJsonAsync(path, new { isMandatory = false })).StatusCode);
        Assert.Equal(expected, (await client.DeleteAsync(path)).StatusCode);
        if (role is not null) Assert.Equal(HttpStatusCode.OK, (await client.GetAsync("/api/job-roles")).StatusCode);
    }

    private static async Task<int> CreateTrainingAsync(HttpClient client)
    {
        var response = await client.PostAsJsonAsync("/api/trainings", new
        {
            title = "Requirement Training", description = "Description", esgPillar = "Social",
            durationHours = 4, validityMonths = 12
        });
        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        return (await response.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("id").GetInt32();
    }

    private static async Task<JsonElement> GetRequirementsAsync(HttpClient client)
    {
        var page = await client.GetFromJsonAsync<JsonElement>("/api/job-roles?pageSize=1");
        return Assert.Single(page.GetProperty("items").EnumerateArray());
    }

    private static async Task<JsonElement?> GetComplianceTrainingAsync(HttpClient client, int id, int seedEmployee = 4)
    {
        var dossier = await client.GetFromJsonAsync<JsonElement>(
            $"/api/compliance/employees/{DbSeeder.EmployeeId(seedEmployee)}");
        foreach (var item in dossier.GetProperty("mandatoryTrainings").EnumerateArray())
            if (HasId(item, id)) return item;
        return null;
    }

    private static bool HasId(JsonElement item, int id) => item.GetProperty("trainingId").GetInt32() == id;
}
