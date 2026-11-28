using EsgTrainingManagement.Api.Data;
using Microsoft.EntityFrameworkCore;
using Xunit;

namespace EsgTrainingManagement.Tests.Data;

public class SeederTests
{
    [Fact]
    public async Task FreshDatabaseGetsOnlyReferenceDataByDefault()
    {
        await using var db = new AppDbContext(CreateOptions());
        await DbSeeder.SeedAsync(db, TimeProvider.System);

        Assert.Equal(3, await db.JobRoles.CountAsync());
        Assert.Equal(0, await db.Trainings.CountAsync());
        Assert.Equal(0, await db.TrainingRequirements.CountAsync());
        Assert.Equal(0, await db.Employees.CountAsync());
        Assert.Equal(0, await db.TrainingRecords.CountAsync());
    }

    [Fact]
    public async Task SeedCompletesPartialCatalogWithoutOverwritingOperationalData()
    {
        await using var db = new AppDbContext(CreateOptions());
        db.JobRoles.Add(new EsgTrainingManagement.Api.Models.JobRole { Id = 1, Name = "Old role" });
        await db.SaveChangesAsync();
        await DbSeeder.SeedAsync(db, TimeProvider.System, includeDemo: true);
        var employee = await db.Employees.FindAsync(DbSeeder.EmployeeId(1));
        employee!.Name = "Updated Employee";
        await db.SaveChangesAsync();
        await DbSeeder.SeedAsync(db, TimeProvider.System, includeDemo: true);
        Assert.Equal(3, await db.JobRoles.CountAsync());
        Assert.Equal(4, await db.Trainings.CountAsync());
        Assert.Equal(5, await db.Employees.CountAsync());
        Assert.Equal(12, await db.TrainingRequirements.CountAsync());
        Assert.Equal(12, await db.TrainingRecords.CountAsync());
        Assert.Equal("Updated Employee", employee.Name);
    }

    [Fact]
    public async Task NormalInitializationPreservesDemoEditsAndDeletionsAcrossContexts()
    {
        var options = CreateOptions();
        int trainingId;
        int recordId;
        await using (var db = new AppDbContext(options))
        {
            await DbSeeder.SeedAsync(db, TimeProvider.System, includeDemo: true);
            var training = await db.Trainings.OrderBy(x => x.Id).FirstAsync();
            trainingId = training.Id;
            training.Title = "Renamed training";
            var employee = await db.Employees.SingleAsync(x => x.Id == DbSeeder.EmployeeId(1));
            employee.IsActive = false;
            var record = await db.TrainingRecords.OrderBy(x => x.Id).FirstAsync();
            recordId = record.Id;
            db.TrainingRecords.Remove(record);
            db.TrainingRequirements.Remove(await db.TrainingRequirements
                .SingleAsync(x => x.JobRoleId == 1 && x.TrainingId == trainingId));
            db.Employees.Remove(await db.Employees.SingleAsync(x => x.Id == DbSeeder.EmployeeId(5)));
            await db.SaveChangesAsync();
        }

        await using var restarted = new AppDbContext(options);
        await DbSeeder.SeedAsync(restarted, TimeProvider.System);

        Assert.Equal(3, await restarted.JobRoles.CountAsync());
        Assert.Equal(4, await restarted.Trainings.CountAsync());
        Assert.Equal("Renamed training", (await restarted.Trainings.FindAsync(trainingId))!.Title);
        Assert.Equal(4, await restarted.Employees.CountAsync());
        Assert.False((await restarted.Employees.FindAsync(DbSeeder.EmployeeId(1)))!.IsActive);
        Assert.Null(await restarted.Employees.FindAsync(DbSeeder.EmployeeId(5)));
        Assert.Equal(11, await restarted.TrainingRequirements.CountAsync());
        Assert.Null(await restarted.TrainingRequirements.FindAsync(1, trainingId));
        Assert.Equal(11, await restarted.TrainingRecords.CountAsync());
        Assert.Null(await restarted.TrainingRecords.FindAsync(recordId));
    }

    private static DbContextOptions<AppDbContext> CreateOptions() => new DbContextOptionsBuilder<AppDbContext>()
        .UseInMemoryDatabase(Guid.NewGuid().ToString()).Options;
}
