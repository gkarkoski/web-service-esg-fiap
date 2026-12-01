using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using EsgTrainingManagement.Api.Data;
using Xunit;

namespace EsgTrainingManagement.Tests.Controllers;

public class ComplianceControllerTests
{
    [Theory]
    [InlineData("/api/compliance/employees/00000000-0000-0000-0000-000000000001")]
    [InlineData("/api/compliance/issues")]
    [InlineData("/api/compliance/esg-indicators")]
    public async Task GetReturnsHttp200(string path)
    {
        await using var factory = new CustomWebApplicationFactory();
        using var client = await factory.CreateSeededClientAsync();
        Assert.Equal(HttpStatusCode.OK, (await client.GetAsync(path)).StatusCode);
    }

    [Fact]
    public async Task DossierIncludesDepartmentAndKeepsEmployeeDataOutOfTrainingItems()
    {
        await using var factory = new CustomWebApplicationFactory();
        using var client = await factory.CreateSeededClientAsync("Auditor");
        var response = await client.GetAsync($"/api/compliance/employees/{DbSeeder.EmployeeId(1)}");
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var dossier = await response.Content.ReadFromJsonAsync<JsonElement>();
        var employee = dossier.GetProperty("employee");
        Assert.Equal(DbSeeder.EmployeeId(1), employee.GetProperty("id").GetGuid());
        Assert.Equal("Operations", employee.GetProperty("department").GetString());
        Assert.Equal("Operator", employee.GetProperty("jobRoleName").GetString());
        Assert.Equal(100m, dossier.GetProperty("summary").GetProperty("adherencePercentage").GetDecimal());

        string[] trainingFields =
            ["completedAt", "deadline", "esgPillar", "expiresAt", "status", "trainingId", "trainingTitle"];
        foreach (var training in dossier.GetProperty("mandatoryTrainings").EnumerateArray())
            Assert.Equal(trainingFields, training.EnumerateObject().Select(property => property.Name).Order());
        Assert.Equal(7, dossier.GetProperty("mandatoryTrainings").GetArrayLength());

        var issues = await client.GetFromJsonAsync<JsonElement>("/api/compliance/issues");
        var issue = issues.GetProperty("items")[0];
        foreach (var field in new[] { "employeeId", "employeeName", "jobRoleId", "department" })
            Assert.True(issue.TryGetProperty(field, out _));
    }

    [Theory]
    [InlineData("", 30)]
    [InlineData("?expirationWindowDays=60", 60)]
    [InlineData("?expirationWindowDays=10000", 10000)]
    public async Task IndicatorsReturnOneOrganizationalSummary(string query, int expectedWindow)
    {
        await using var factory = new CustomWebApplicationFactory();
        using var client = await factory.CreateSeededClientAsync("Auditor");
        var response = await client.GetAsync("/api/compliance/esg-indicators" + query);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var indicators = await response.Content.ReadFromJsonAsync<JsonElement>();
        Assert.Equal(JsonValueKind.Object, indicators.ValueKind);
        Assert.Equal(5, indicators.GetProperty("totalEmployees").GetInt32());
        Assert.Equal(5, indicators.GetProperty("activeEmployees").GetInt32());
        Assert.Equal(0, indicators.GetProperty("inactiveEmployees").GetInt32());
        Assert.Equal(3, indicators.GetProperty("compliantEmployees").GetInt32());
        Assert.Equal(2, indicators.GetProperty("nonCompliantEmployees").GetInt32());
        Assert.Equal(60m, indicators.GetProperty("compliancePercentage").GetDecimal());
        Assert.Equal(40m, indicators.GetProperty("nonCompliancePercentage").GetDecimal());
        Assert.Equal(1, indicators.GetProperty("employeesWithPendingTrainings").GetInt32());
        Assert.Equal(1, indicators.GetProperty("employeesWithExpiredTrainings").GetInt32());
        Assert.True(indicators.GetProperty("employeesWithExpiringTrainings").GetInt32() >= 1);
        Assert.Equal(expectedWindow, indicators.GetProperty("expirationWindowDays").GetInt32());
        Assert.False(indicators.TryGetProperty("esgPillar", out _));
    }

    [Theory]
    [InlineData("0")]
    [InlineData("-1")]
    [InlineData("abc")]
    [InlineData("1.5")]
    [InlineData("")]
    [InlineData("2147483647")]
    [InlineData("2147483648")]
    public async Task IndicatorsRejectInvalidExpirationWindows(string value)
    {
        await using var factory = new CustomWebApplicationFactory();
        using var client = await factory.CreateSeededClientAsync();
        var response = await client.GetAsync($"/api/compliance/esg-indicators?expirationWindowDays={value}");
        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        var error = await response.Content.ReadFromJsonAsync<JsonElement>();
        Assert.Contains(error.GetProperty("errors").EnumerateObject(),
            item => string.Equals(item.Name, "expirationWindowDays", StringComparison.OrdinalIgnoreCase));
    }
}
