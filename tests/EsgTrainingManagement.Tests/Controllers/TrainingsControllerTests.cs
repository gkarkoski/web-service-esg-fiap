using System.Net;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using EsgTrainingManagement.Api.Data;
using EsgTrainingManagement.Api.DTOs;
using Xunit;

namespace EsgTrainingManagement.Tests.Controllers;

public class TrainingsControllerTests
{
    [Fact]
    public async Task ListReturnsHttp200()
    {
        await using var factory = new CustomWebApplicationFactory();
        using var client = await factory.CreateSeededClientAsync();
        Assert.Equal(HttpStatusCode.OK, (await client.GetAsync("/api/trainings?esgPillar=Social&pageSize=2")).StatusCode);
    }

    [Fact]
    public async Task CreateReturns201AndUnknownEnumReturns400()
    {
        await using var factory = new CustomWebApplicationFactory();
        using var client = await factory.CreateSeededClientAsync();
        var response = await client.PostAsJsonAsync("/api/trainings", new { title = "New Training", description = "Description", esgPillar = "Environmental", durationHours = 2, validityMonths = 0 });
        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await client.GetAsync(response.Headers.Location)).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await client.GetAsync("/api/trainings?esgPillar=999")).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await client.PostAsJsonAsync("/api/trainings", new { title = "Invalid", esgPillar = "Unknown", durationHours = 0, validityMonths = -1 })).StatusCode);
    }

    [Theory]
    [InlineData("Admin")]
    [InlineData("RH")]
    public async Task AuthorizedRolesCanCreatePatchAndDeleteAnUnusedTraining(string role)
    {
        await using var factory = new CustomWebApplicationFactory();
        using var client = await factory.CreateSeededClientAsync(role);
        var id = await CreateTrainingAsync(client);
        var duplicateTitleId = await CreateTrainingAsync(client);
        Assert.NotEqual(id, duplicateTitleId);
        var path = $"/api/trainings/{id}";

        var patch = await client.PatchAsJsonAsync(path, new
        {
            title = " Corrected Training ", description = " Updated Description ",
            esgPillar = "Governance", durationHours = 4
        });
        Assert.Equal(HttpStatusCode.OK, patch.StatusCode);
        var updated = await patch.Content.ReadFromJsonAsync<JsonElement>();
        Assert.Equal(id, updated.GetProperty("id").GetInt32());
        Assert.Equal("Corrected Training", updated.GetProperty("title").GetString());
        Assert.Equal("Updated Description", updated.GetProperty("description").GetString());
        Assert.Equal("Governance", updated.GetProperty("esgPillar").GetString());
        Assert.Equal(4, updated.GetProperty("durationHours").GetInt32());
        Assert.Equal(12, updated.GetProperty("validityMonths").GetInt32());

        Assert.Equal(HttpStatusCode.NoContent, (await client.DeleteAsync(path)).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await client.GetAsync(path)).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await client.DeleteAsync(path)).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await client.PatchAsJsonAsync(path, new { durationHours = 3 })).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await client.GetAsync($"/api/trainings/{duplicateTitleId}")).StatusCode);
    }

    [Theory]
    [InlineData("{}")]
    [InlineData("{\"id\":1,\"title\":\"Wrong\"}")]
    [InlineData("{\"unknown\":\"value\"}")]
    [InlineData("{\"title\":null}")]
    [InlineData("{\"title\":\" \"}")]
    [InlineData("{\"description\":\"\"}")]
    [InlineData("{\"esgPillar\":\"Unknown\"}")]
    [InlineData("{\"durationHours\":0}")]
    [InlineData("{\"validityMonths\":null}")]
    [InlineData("{\"validityMonths\":-1}")]
    [InlineData("{\"validityMonths\":1201}")]
    public async Task PatchRejectsInvalidFields(string json)
    {
        await using var factory = new CustomWebApplicationFactory();
        using var client = await factory.CreateSeededClientAsync();
        using var content = new StringContent(json, Encoding.UTF8, "application/json");
        Assert.Equal(HttpStatusCode.BadRequest, (await client.PatchAsync("/api/trainings/1", content)).StatusCode);
    }

    [Fact]
    public async Task ValidityChangesApplyOnlyToNewCompletions()
    {
        await using var factory = new CustomWebApplicationFactory();
        using var admin = await factory.CreateSeededClientAsync();
        using var rh = await factory.CreateSeededClientAsync("RH");
        var id = await CreateTrainingAsync(rh);
        var trainingPath = $"/api/trainings/{id}";
        var completed = DateTime.UtcNow.Date.AddDays(-3);
        var first = await RecordCompletionAsync(admin, id, completed, "OLD-VALIDITY");
        Assert.Equal(completed.AddMonths(12), first.ExpiresAt);

        var lifetimePatch = await rh.PatchAsJsonAsync(trainingPath, new { validityMonths = 0 });
        Assert.Equal(HttpStatusCode.OK, lifetimePatch.StatusCode);
        var lifetime = await RecordCompletionAsync(admin, id, completed.AddDays(1), "LIFETIME");
        Assert.Null(lifetime.ExpiresAt);

        Assert.Equal(HttpStatusCode.OK, (await rh.PatchAsJsonAsync(trainingPath, new { validityMonths = 6 })).StatusCode);
        var last = await RecordCompletionAsync(admin, id, completed.AddDays(2), "NEW-VALIDITY");
        Assert.Equal(completed.AddDays(2).AddMonths(6), last.ExpiresAt);
        Assert.Equal(first, await admin.GetFromJsonAsync<TrainingRecordResponse>($"/api/training-records/{first.Id}"));
        Assert.Equal(lifetime, await admin.GetFromJsonAsync<TrainingRecordResponse>($"/api/training-records/{lifetime.Id}"));
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task DeleteReturnsConflictForEachTypeOfDependency(bool hasCompletion)
    {
        await using var factory = new CustomWebApplicationFactory();
        using var admin = await factory.CreateSeededClientAsync();
        using var rh = await factory.CreateSeededClientAsync("RH");
        var id = await CreateTrainingAsync(rh);
        var path = $"/api/trainings/{id}";
        if (hasCompletion)
            await RecordCompletionAsync(admin, id, DateTime.UtcNow.AddDays(-1), "KEEP-THIS");
        else
            Assert.Equal(HttpStatusCode.NoContent, (await admin.PostAsJsonAsync($"/api/job-roles/1/trainings/{id}",
                new { daysAfterHire = 0 })).StatusCode);

        var response = await rh.DeleteAsync(path);
        Assert.Equal(HttpStatusCode.Conflict, response.StatusCode);
        Assert.Equal("application/problem+json", response.Content.Headers.ContentType?.MediaType);
        Assert.Equal(HttpStatusCode.OK, (await rh.GetAsync(path)).StatusCode);
        if (hasCompletion)
        {
            var history = await rh.GetFromJsonAsync<PagedResponse<TrainingRecordResponse>>($"/api/training-records?trainingId={id}");
            Assert.Single(history!.Items);
        }
        else
        {
            var roles = await rh.GetFromJsonAsync<JsonElement>("/api/job-roles");
            var role = roles.GetProperty("items").EnumerateArray().First(x => x.GetProperty("id").GetInt32() == 1);
            Assert.Contains(role.GetProperty("mandatoryTrainings").EnumerateArray(),
                x => x.GetProperty("trainingId").GetInt32() == id);
        }
    }

    [Theory]
    [InlineData(null, HttpStatusCode.Unauthorized)]
    [InlineData("Auditor", HttpStatusCode.Forbidden)]
    public async Task UnprivilegedClientsCannotModifyTraining(string? role, HttpStatusCode expected)
    {
        await using var factory = new CustomWebApplicationFactory();
        using var client = await factory.CreateSeededClientAsync(role);
        Assert.Equal(expected, (await client.PostAsJsonAsync("/api/trainings", new { })).StatusCode);
        Assert.Equal(expected, (await client.PatchAsJsonAsync("/api/trainings/1", new { durationHours = 10 })).StatusCode);
        Assert.Equal(expected, (await client.DeleteAsync("/api/trainings/1")).StatusCode);
    }

    private static async Task<int> CreateTrainingAsync(HttpClient client)
    {
        var response = await client.PostAsJsonAsync("/api/trainings", new
        {
            title = "Example Training", description = "Example Description", esgPillar = "Social",
            durationHours = 2, validityMonths = 12
        });
        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        return (await response.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("id").GetInt32();
    }

    private static async Task<TrainingRecordResponse> RecordCompletionAsync(HttpClient client, int trainingId,
        DateTime completedAt, string certificateCode)
    {
        var response = await client.PostAsJsonAsync("/api/training-records",
            new { employeeId = DbSeeder.EmployeeId(1), trainingId, completedAt, certificateCode });
        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        return (await response.Content.ReadFromJsonAsync<TrainingRecordResponse>())!;
    }
}
