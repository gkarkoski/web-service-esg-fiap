using System.Net;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using EsgTrainingManagement.Api.Data;
using EsgTrainingManagement.Api.DTOs;
using Xunit;

namespace EsgTrainingManagement.Tests.Controllers;

public class EmployeesControllerTests
{
    [Fact]
    public async Task ListReturnsHttp200()
    {
        await using var factory = new CustomWebApplicationFactory();
        using var client = await factory.CreateSeededClientAsync();
        Assert.Equal(HttpStatusCode.OK, (await client.GetAsync("/api/employees")).StatusCode);
    }

    [Fact]
    public async Task CreateGeneratesGuidAndLocationAndRejectsDuplicates()
    {
        await using var factory = new CustomWebApplicationFactory();
        using var client = await factory.CreateSeededClientAsync();
        var request = new { name = "New Employee", employeeNumber = "NEW-001", email = "new@example.com", hireDate = DateTime.UtcNow.AddDays(-1), isActive = true, jobRole = "Operator" };
        var response = await client.PostAsJsonAsync("/api/employees", request);
        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        var employee = await response.Content.ReadFromJsonAsync<EmployeeResponse>();
        Assert.NotEqual(Guid.Empty, employee!.Id);
        Assert.Equal(HttpStatusCode.OK, (await client.GetAsync(response.Headers.Location)).StatusCode);
        Assert.Equal(HttpStatusCode.UnprocessableEntity, (await client.PostAsJsonAsync("/api/employees", request)).StatusCode);
    }

    [Theory]
    [InlineData("/api/employees?pageSize=51", HttpStatusCode.BadRequest)]
    [InlineData("/api/employees?pageNumber=0", HttpStatusCode.BadRequest)]
    [InlineData("/api/employees/99999999-9999-9999-9999-999999999999", HttpStatusCode.NotFound)]
    public async Task InvalidRequestsReturnExpectedStatus(string path, HttpStatusCode status)
    {
        await using var factory = new CustomWebApplicationFactory();
        using var client = await factory.CreateSeededClientAsync();
        Assert.Equal(status, (await client.GetAsync(path)).StatusCode);
    }

    [Fact]
    public async Task AnonymousCannotReadAndAuditorCannotWrite()
    {
        await using var factory = new CustomWebApplicationFactory();
        using var anonymous = await factory.CreateSeededClientAsync(null);
        Assert.Equal(HttpStatusCode.Unauthorized, (await anonymous.GetAsync("/api/employees")).StatusCode);
        using var auditor = await factory.CreateSeededClientAsync("Auditor");
        Assert.Equal(HttpStatusCode.Forbidden, (await auditor.PostAsJsonAsync("/api/employees", new { })).StatusCode);
    }

    [Theory]
    [InlineData("Admin")]
    [InlineData("RH")]
    public async Task PatchUpdatesEditableFieldsAndPreservesOmittedValues(string role)
    {
        await using var factory = new CustomWebApplicationFactory();
        using var client = await factory.CreateSeededClientAsync(role);
        var path = $"/api/employees/{DbSeeder.EmployeeId(1)}";
        var original = await client.GetFromJsonAsync<EmployeeResponse>(path);
        Assert.NotNull(original);
        var hireDate = DateTime.UtcNow.Date.AddDays(-5);

        var response = await client.PatchAsJsonAsync(path, new
        {
            name = "  Corrected Name  ", employeeNumber = " demo-001 ", email = "Corrected@Example.com",
            hireDate, jobRole = "FinanceAnalyst"
        });

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var updated = await response.Content.ReadFromJsonAsync<EmployeeResponse>();
        Assert.Equal(original with
        {
            Name = "Corrected Name", Email = "corrected@example.com", HireDate = hireDate,
            JobRoleId = 3, JobRoleName = "Finance Analyst"
        }, updated);

        var registration = await client.PatchAsJsonAsync(path, new { employeeNumber = "  corrected-001  " });
        Assert.Equal(HttpStatusCode.OK, registration.StatusCode);
        Assert.Equal(updated! with { EmployeeNumber = "CORRECTED-001" },
            await registration.Content.ReadFromJsonAsync<EmployeeResponse>());
    }

    [Fact]
    public async Task UpdatedHireDateAndJobRoleChangeComplianceDeadlinesAndDepartment()
    {
        await using var factory = new CustomWebApplicationFactory();
        using var admin = await factory.CreateSeededClientAsync();
        using var rh = await factory.CreateSeededClientAsync("RH");
        var employeeId = DbSeeder.EmployeeId(4);
        var dossierPath = $"/api/compliance/employees/{employeeId}";
        var trainingResponse = await admin.PostAsJsonAsync("/api/trainings", new
        {
            title = "HR-only training", description = "Applies to people analysts",
            esgPillar = "Social", durationHours = 1, validityMonths = 0
        });
        Assert.Equal(HttpStatusCode.Created, trainingResponse.StatusCode);
        var training = await trainingResponse.Content.ReadFromJsonAsync<JsonElement>();
        var trainingId = training.GetProperty("id").GetInt32();
        var requirement = await admin.PostAsJsonAsync($"/api/job-roles/2/trainings/{trainingId}", new { daysAfterHire = 30 });
        Assert.Equal(HttpStatusCode.NoContent, requirement.StatusCode);

        var original = await rh.GetFromJsonAsync<JsonElement>(dossierPath);
        Assert.Equal("Operations", original.GetProperty("employee").GetProperty("department").GetString());
        Assert.All(original.GetProperty("mandatoryTrainings").EnumerateArray(),
            row => Assert.Equal("Pending", row.GetProperty("status").GetString()));
        Assert.DoesNotContain(original.GetProperty("mandatoryTrainings").EnumerateArray(),
            row => row.GetProperty("trainingId").GetInt32() == trainingId);

        var hireDate = DateTime.UtcNow.Date.AddDays(-1);
        var response = await rh.PatchAsJsonAsync($"/api/employees/{employeeId}", new { hireDate, jobRole = "PeopleAnalyst" });
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);

        var updated = await rh.GetFromJsonAsync<JsonElement>(dossierPath);
        Assert.Equal("HumanResources", updated.GetProperty("employee").GetProperty("department").GetString());
        var updatedTrainings = updated.GetProperty("mandatoryTrainings").EnumerateArray().ToArray();
        Assert.Contains(updatedTrainings, row => row.GetProperty("trainingId").GetInt32() == trainingId);
        Assert.All(updatedTrainings, row =>
        {
            Assert.Equal("WithinDeadline", row.GetProperty("status").GetString());
            Assert.Equal(hireDate.AddDays(30), row.GetProperty("deadline").GetDateTime());
        });
    }

    [Fact]
    public async Task DeactivationAndReactivationPreserveHistoryAndChangeActiveEmployeeCount()
    {
        await using var factory = new CustomWebApplicationFactory();
        using var rh = await factory.CreateSeededClientAsync("RH");
        var id = DbSeeder.EmployeeId(1);
        var employeePath = $"/api/employees/{id}";
        var historyPath = $"/api/training-records?employeeId={id}";
        var original = await rh.GetFromJsonAsync<EmployeeResponse>(employeePath);
        Assert.NotNull(original);
        var before = await rh.GetFromJsonAsync<PagedResponse<TrainingRecordResponse>>(historyPath);
        Assert.NotNull(before);
        Assert.NotEmpty(before.Items);

        var deactivate = await rh.PatchAsJsonAsync(employeePath, new { isActive = false });
        Assert.Equal(HttpStatusCode.OK, deactivate.StatusCode);
        Assert.Equal(original with { IsActive = false }, await deactivate.Content.ReadFromJsonAsync<EmployeeResponse>());
        var indicators = await rh.GetFromJsonAsync<EsgIndicatorResponse>("/api/compliance/esg-indicators");
        Assert.NotNull(indicators);
        Assert.Equal(5, indicators.TotalEmployees);
        Assert.Equal(4, indicators.ActiveEmployees);
        var after = await rh.GetFromJsonAsync<PagedResponse<TrainingRecordResponse>>(historyPath);
        Assert.NotNull(after);
        Assert.Equal(before.Items, after.Items);

        var reactivate = await rh.PatchAsJsonAsync(employeePath, new { isActive = true });
        Assert.Equal(HttpStatusCode.OK, reactivate.StatusCode);
        Assert.Equal(original, await reactivate.Content.ReadFromJsonAsync<EmployeeResponse>());
    }

    [Theory]
    [InlineData("{}")]
    [InlineData("{\"name\":null}")]
    [InlineData("{\"employeeNumber\":null}")]
    [InlineData("{\"email\":null}")]
    [InlineData("{\"hireDate\":null}")]
    [InlineData("{\"isActive\":null}")]
    [InlineData("{\"jobRole\":null}")]
    [InlineData("{\"name\":\" \"}")]
    [InlineData("{\"email\":\"invalid\"}")]
    [InlineData("{\"hireDate\":\"2020-01-01T12:00:00\"}")]
    [InlineData("{\"hireDate\":\"9999-12-31T12:00:00Z\"}")]
    [InlineData("{\"jobRole\":0}")]
    [InlineData("{\"jobRole\":\"Other\"}")]
    [InlineData("{\"isActive\":0}")]
    [InlineData("{\"id\":\"aaaaaaaa-aaaa-aaaa-aaaa-aaaaaaaaaaaa\",\"name\":\"New Name\"}")]
    [InlineData("{\"department\":\"Finance\"}")]
    [InlineData("{\"unknown\":\"value\"}")]
    public async Task PatchRejectsInvalidOrUnsupportedProperties(string json)
    {
        await using var factory = new CustomWebApplicationFactory();
        using var client = await factory.CreateSeededClientAsync();
        var path = $"/api/employees/{DbSeeder.EmployeeId(1)}";
        using var content = new StringContent(json, Encoding.UTF8, "application/json");
        var response = await client.PatchAsync(path, content);
        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        var employee = await client.GetFromJsonAsync<EmployeeResponse>(path);
        Assert.Equal("Demo Employee 1", employee!.Name);
    }

    [Theory]
    [InlineData("employeeNumber", " demo-002 ")]
    [InlineData("email", "EMPLOYEE2@EXAMPLE.COM")]
    public async Task PatchRejectsDuplicateIdentifiersWithoutApplyingOtherChanges(string field, string value)
    {
        await using var factory = new CustomWebApplicationFactory();
        using var client = await factory.CreateSeededClientAsync();
        var path = $"/api/employees/{DbSeeder.EmployeeId(1)}";
        var response = await client.PatchAsJsonAsync(path, new Dictionary<string, string>
        {
            ["name"] = "Changed name", [field] = value
        });
        await AssertConflictAsync(response);
        var employee = await client.GetFromJsonAsync<EmployeeResponse>(path);
        Assert.Equal("Demo Employee 1", employee!.Name);
    }

    [Fact]
    public async Task AdminCanDeleteAnEmployeeWithoutHistory()
    {
        await using var factory = new CustomWebApplicationFactory();
        using var admin = await factory.CreateSeededClientAsync();
        var created = await admin.PostAsJsonAsync("/api/employees", new
        {
            name = "Disposable employee", employeeNumber = "DELETE-001", email = "delete@example.com",
            hireDate = DateTime.UtcNow.AddDays(-1), isActive = false, jobRole = "Operator"
        });
        Assert.Equal(HttpStatusCode.Created, created.StatusCode);
        var path = created.Headers.Location;
        Assert.NotNull(path);

        var removed = await admin.DeleteAsync(path);
        Assert.Equal(HttpStatusCode.NoContent, removed.StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await admin.GetAsync(path)).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await admin.DeleteAsync(path)).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await admin.PatchAsJsonAsync(path, new { isActive = true })).StatusCode);
    }

    [Fact]
    public async Task DeleteIsBlockedForAnEmployeeWithHistory()
    {
        await using var factory = new CustomWebApplicationFactory();
        using var admin = await factory.CreateSeededClientAsync();
        var id = DbSeeder.EmployeeId(1);
        var path = $"/api/employees/{id}";
        await AssertConflictAsync(await admin.DeleteAsync(path));
        Assert.Equal(HttpStatusCode.OK, (await admin.GetAsync(path)).StatusCode);
        var history = await admin.GetFromJsonAsync<PagedResponse<TrainingRecordResponse>>(
            $"/api/training-records?employeeId={id}");
        Assert.Equal(4, history!.TotalCount);
    }

    [Theory]
    [InlineData(null, HttpStatusCode.Unauthorized, HttpStatusCode.Unauthorized)]
    [InlineData("Auditor", HttpStatusCode.Forbidden, HttpStatusCode.Forbidden)]
    [InlineData("RH", HttpStatusCode.OK, HttpStatusCode.Forbidden)]
    public async Task EmployeeWritePermissionsFollowRoleMatrix(string? role, HttpStatusCode patch, HttpStatusCode delete)
    {
        await using var factory = new CustomWebApplicationFactory();
        using var client = await factory.CreateSeededClientAsync(role);
        var path = $"/api/employees/{DbSeeder.EmployeeId(4)}";
        Assert.Equal(patch, (await client.PatchAsJsonAsync(path, new { name = "Updated by RH" })).StatusCode);
        Assert.Equal(delete, (await client.DeleteAsync(path)).StatusCode);
        if (role is not null)
        {
            Assert.Equal(HttpStatusCode.OK, (await client.GetAsync(path)).StatusCode);
            Assert.Equal(HttpStatusCode.Forbidden, (await client.PostAsJsonAsync("/api/employees", new { })).StatusCode);
        }
    }

    private static async Task AssertConflictAsync(HttpResponseMessage response)
    {
        Assert.Equal(HttpStatusCode.Conflict, response.StatusCode);
        Assert.Equal("application/problem+json", response.Content.Headers.ContentType?.MediaType);
        var problem = await response.Content.ReadFromJsonAsync<JsonElement>();
        Assert.Equal(409, problem.GetProperty("status").GetInt32());
        Assert.False(problem.TryGetProperty("stackTrace", out _));
    }
}
