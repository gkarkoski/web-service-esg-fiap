using EsgTrainingManagement.Api.Data;
using EsgTrainingManagement.Api.DTOs;
using EsgTrainingManagement.Api.Enums;
using EsgTrainingManagement.Api.Models;
using EsgTrainingManagement.Api.Services;
using Microsoft.EntityFrameworkCore;
using Xunit;

namespace EsgTrainingManagement.Tests.Services;

public class ComplianceQueryTests
{
    private static readonly DateTime Now = new(2026, 6, 15, 12, 0, 0, DateTimeKind.Utc);

    [Fact]
    public async Task QueryMatchesClockBoundariesAndIgnoresOptionalRequirements()
    {
        await using var db = CreateDatabase();
        var clock = new FixedTimeProvider(Now);
        await DbSeeder.SeedAsync(db, clock, includeDemo: true);
        var service = new ComplianceService(db, clock);
        var pending = await service.GetAsync(DbSeeder.EmployeeId(4), default);
        Assert.All(pending.MandatoryTrainings, x => Assert.Equal(ComplianceStatus.Pending, x.Status));
        var within = await service.GetAsync(DbSeeder.EmployeeId(5), default);
        Assert.All(within.MandatoryTrainings, x => Assert.Equal(ComplianceStatus.WithinDeadline, x.Status));
        Assert.Equal(0, within.Summary.DueObligations);
        Assert.Equal(100m, within.Summary.AdherencePercentage);
        var record = await db.TrainingRecords.SingleAsync(x => x.EmployeeId == DbSeeder.EmployeeId(1) && x.TrainingId == 1);
        foreach (var (expiry, expected) in new[] { (Now, ComplianceStatus.Expired), (Now.AddTicks(1), ComplianceStatus.ExpiringSoon), (Now.AddDays(30), ComplianceStatus.ExpiringSoon), (Now.AddDays(30).AddTicks(1), ComplianceStatus.Compliant) })
        {
            record.ExpiresAt = expiry;
            await db.SaveChangesAsync();
            Assert.Equal(expected, (await service.Query(DbSeeder.EmployeeId(1)).SingleAsync(x => x.TrainingId == 1)).Status);
        }
        var requirement = await db.TrainingRequirements.FindAsync(1, 1);
        requirement!.IsMandatory = false;
        await db.SaveChangesAsync();
        Assert.DoesNotContain((await service.GetAsync(DbSeeder.EmployeeId(1), default)).MandatoryTrainings, x => x.TrainingId == 1);
    }

    [Fact]
    public async Task IssuesExcludeInactiveEmployeesAndKeepTheirDefaultWindow()
    {
        var clock = new FixedTimeProvider(Now);
        await using var db = CreateDatabase();
        await DbSeeder.SeedAsync(db, clock, includeDemo: true);
        var service = new ComplianceService(db, clock);
        var issues = await service.ListIssuesAsync(new() { PageSize = 50 }, default);
        Assert.Equal(19, issues.TotalCount);
        Assert.DoesNotContain(issues.Items, x => x.Status == ComplianceStatus.WithinDeadline);
        var record = await db.TrainingRecords.SingleAsync(x => x.EmployeeId == DbSeeder.EmployeeId(3) && x.TrainingId == 1);
        record.ExpiresAt = Now.AddDays(31);
        var employee = await db.Employees.FindAsync(DbSeeder.EmployeeId(4));
        employee!.IsActive = false;
        await db.SaveChangesAsync();
        await service.IndicatorsAsync(60, default);
        Assert.Equal(11, (await service.ListIssuesAsync(new() { PageSize = 50 }, default)).TotalCount);
        Assert.Equal(ComplianceStatus.Compliant, (await service.GetAsync(DbSeeder.EmployeeId(3), default))
            .MandatoryTrainings.Single(x => x.TrainingId == 1).Status);
    }

    [Fact]
    public async Task IndicatorsCountEachActiveEmployeeOncePerCategoryAndAllowOverlaps()
    {
        await using var db = CreateDatabase();
        var clock = new FixedTimeProvider(Now);
        await DbSeeder.SeedAsync(db, clock, includeDemo: true);
        var service = new ComplianceService(db, clock);

        Assert.Equal(new EsgIndicatorResponse(5, 5, 0, 3, 2, 60m, 40m, 1, 1, 1, 30),
            await service.IndicatorsAsync(30, default));

        var employeeId = DbSeeder.EmployeeId(2);
        var employee = await db.Employees.SingleAsync(x => x.Id == employeeId);
        var records = await db.TrainingRecords.Where(x => x.EmployeeId == employeeId).ToListAsync();
        records.Single(x => x.TrainingId == 1).ExpiresAt = Now.AddDays(30);
        records.Single(x => x.TrainingId == 2).ExpiresAt = Now;
        db.TrainingRecords.Remove(records.Single(x => x.TrainingId == 3));
        var other = await db.Employees.FindAsync(DbSeeder.EmployeeId(4));
        other!.IsActive = false;
        var extra = new Training
        {
            Title = "Extra training", Description = "Only assigned to one role", DurationHours = 1,
            EsgPillar = EsgPillar.Social
        };
        db.Trainings.Add(extra);
        await db.SaveChangesAsync();
        db.TrainingRequirements.Add(new() { JobRoleId = employee.JobRoleId, TrainingId = extra.Id, DaysAfterHire = 30 });
        await db.SaveChangesAsync();

        Assert.Equal(new EsgIndicatorResponse(5, 4, 1, 3, 1, 75m, 25m, 1, 1, 2, 30),
            await service.IndicatorsAsync(30, default));

        employee.IsActive = false;
        await db.SaveChangesAsync();
        Assert.Equal(new EsgIndicatorResponse(5, 3, 2, 3, 0, 100m, 0m, 0, 0, 1, 30),
            await service.IndicatorsAsync(30, default));
    }

    [Theory]
    [InlineData(30, 0)]
    [InlineData(60, 1)]
    [InlineData(90, 2)]
    public async Task IndicatorsUseAnInclusiveWindowAndKeepExpiredRecordsSeparate(int window, int expectedExpiring)
    {
        await using var db = CreateDatabase();
        var clock = new FixedTimeProvider(Now);
        await DbSeeder.SeedAsync(db, clock, includeDemo: true);
        var service = new ComplianceService(db, clock);
        var rows = await db.TrainingRecords.ToListAsync();
        foreach (var row in rows) row.ExpiresAt = null;
        rows.Single(x => x.EmployeeId == DbSeeder.EmployeeId(1) && x.TrainingId == 1).ExpiresAt = Now.AddDays(60);
        rows.Single(x => x.EmployeeId == DbSeeder.EmployeeId(2) && x.TrainingId == 1).ExpiresAt = Now.AddDays(60).AddTicks(1);
        rows.Single(x => x.EmployeeId == DbSeeder.EmployeeId(3) && x.TrainingId == 1).ExpiresAt = Now;
        await db.SaveChangesAsync();

        var result = await service.IndicatorsAsync(window, default);
        Assert.Equal(window, result.ExpirationWindowDays);
        Assert.Equal(expectedExpiring, result.EmployeesWithExpiringTrainings);
        Assert.Equal(1, result.EmployeesWithExpiredTrainings);
        Assert.Equal(3, result.CompliantEmployees);
    }

    [Fact]
    public async Task IndicatorsHandleEmptyDatabasesAndEmployeesWithoutMandatoryObligations()
    {
        await using var db = CreateDatabase();
        var service = new ComplianceService(db, new FixedTimeProvider(Now));
        Assert.Equal(new EsgIndicatorResponse(0, 0, 0, 0, 0, 0m, 0m, 0, 0, 0, 30),
            await service.IndicatorsAsync(30, default));

        db.JobRoles.Add(new() { Id = 1 });
        db.Employees.Add(new() { Id = DbSeeder.EmployeeId(1), JobRoleId = 1 });
        await db.SaveChangesAsync();
        Assert.Equal(new EsgIndicatorResponse(1, 0, 1, 0, 0, 0m, 0m, 0, 0, 0, 30),
            await service.IndicatorsAsync(30, default));

        var employee = await db.Employees.SingleAsync();
        employee.IsActive = true;
        await db.SaveChangesAsync();
        Assert.Equal(new EsgIndicatorResponse(1, 1, 0, 1, 0, 100m, 0m, 0, 0, 0, 30),
            await service.IndicatorsAsync(30, default));
    }

    [Fact]
    public async Task IndicatorPercentagesRoundToTwoPlaces()
    {
        await using var db = CreateDatabase();
        var clock = new FixedTimeProvider(Now);
        await DbSeeder.SeedAsync(db, clock, includeDemo: true);
        var service = new ComplianceService(db, clock);
        foreach (var employee in await db.Employees.Where(x => x.Id == DbSeeder.EmployeeId(4) ||
                     x.Id == DbSeeder.EmployeeId(5)).ToListAsync())
            employee.IsActive = false;
        await db.SaveChangesAsync();

        var result = await service.IndicatorsAsync(30, default);
        Assert.Equal(66.67m, result.CompliancePercentage);
        Assert.Equal(33.33m, result.NonCompliancePercentage);
    }

    private static AppDbContext CreateDatabase() => new(new DbContextOptionsBuilder<AppDbContext>()
        .UseInMemoryDatabase(Guid.NewGuid().ToString()).Options);
}
