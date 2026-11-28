using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using EsgTrainingManagement.Api.Data;
using EsgTrainingManagement.Api.DTOs;
using Xunit;

namespace EsgTrainingManagement.Tests.Controllers;

public class TrainingRecordsControllerTests
{
    [Fact]
    public async Task ListReturnsHttp200()
    {
        await using var factory = new CustomWebApplicationFactory();
        using var client = await factory.CreateSeededClientAsync();
        Assert.Equal(HttpStatusCode.OK, (await client.GetAsync($"/api/training-records?employeeId={DbSeeder.EmployeeId(1)}")).StatusCode);
    }

    [Fact]
    public async Task CreateCalculatesExpiryAndRejectsFutureCompletion()
    {
        await using var factory = new CustomWebApplicationFactory();
        using var client = await factory.CreateSeededClientAsync();
        var completed = DateTime.UtcNow.AddDays(-1);
        var response = await client.PostAsJsonAsync("/api/training-records", new { employeeId = DbSeeder.EmployeeId(1), trainingId = 1, completedAt = completed, score = 9.5m, certificateCode = "TEST-001" });
        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        var record = await response.Content.ReadFromJsonAsync<TrainingRecordResponse>();
        Assert.Equal(completed.AddMonths(12), record!.ExpiresAt);
        Assert.Equal(HttpStatusCode.BadRequest, (await client.PostAsJsonAsync("/api/training-records", new { employeeId = DbSeeder.EmployeeId(1), trainingId = 1, completedAt = DateTime.UtcNow.AddDays(1), score = 9, certificateCode = "FUTURE" })).StatusCode);
    }

    [Theory]
    [InlineData(2, "Expired")]
    [InlineData(4, "Pending")]
    public async Task DeletePreservesRelatedDataAndReevaluatesCompliance(int seedEmployee, string restoredStatus)
    {
        await using var factory = new CustomWebApplicationFactory();
        using var admin = await factory.CreateSeededClientAsync();
        var employeeId = DbSeeder.EmployeeId(seedEmployee);
        const int trainingId = 1;
        var historyPath = $"/api/training-records?employeeId={employeeId}&trainingId={trainingId}";
        var originalHistory = await admin.GetFromJsonAsync<PagedResponse<TrainingRecordResponse>>(historyPath);
        Assert.NotNull(originalHistory);
        var created = await admin.PostAsJsonAsync("/api/training-records", new
        {
            employeeId, trainingId, completedAt = DateTime.UtcNow.AddDays(-1), certificateCode = "DELETE-ME"
        });
        Assert.Equal(HttpStatusCode.Created, created.StatusCode);
        var path = created.Headers.Location;
        Assert.NotNull(path);
        Assert.Equal("Compliant", await TrainingStatusAsync(admin, employeeId, trainingId));

        Assert.Equal(HttpStatusCode.NoContent, (await admin.DeleteAsync(path)).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await admin.GetAsync(path)).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await admin.DeleteAsync(path)).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await admin.GetAsync($"/api/employees/{employeeId}")).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await admin.GetAsync($"/api/trainings/{trainingId}")).StatusCode);
        var remainingHistory = await admin.GetFromJsonAsync<PagedResponse<TrainingRecordResponse>>(historyPath);
        Assert.NotNull(remainingHistory);
        Assert.Equal(originalHistory.Items, remainingHistory.Items);
        Assert.Equal(restoredStatus, await TrainingStatusAsync(admin, employeeId, trainingId));
    }

    [Theory]
    [InlineData(null, HttpStatusCode.Unauthorized)]
    [InlineData("Auditor", HttpStatusCode.Forbidden)]
    [InlineData("RH", HttpStatusCode.Forbidden)]
    public async Task DeleteRequiresAdmin(string? role, HttpStatusCode expected)
    {
        await using var factory = new CustomWebApplicationFactory();
        using var client = await factory.CreateSeededClientAsync(role);
        const string path = "/api/training-records/1";
        Assert.Equal(expected, (await client.DeleteAsync(path)).StatusCode);
        Assert.Equal(expected, (await client.PostAsJsonAsync("/api/training-records", new { })).StatusCode);
        if (role is not null) Assert.Equal(HttpStatusCode.OK, (await client.GetAsync(path)).StatusCode);
    }

    private static async Task<string?> TrainingStatusAsync(HttpClient client, Guid employeeId, int trainingId)
    {
        var dossier = await client.GetFromJsonAsync<JsonElement>($"/api/compliance/employees/{employeeId}");
        var training = Assert.Single(dossier.GetProperty("mandatoryTrainings").EnumerateArray(),
            item => item.GetProperty("trainingId").GetInt32() == trainingId);
        return training.GetProperty("status").GetString();
    }
}
