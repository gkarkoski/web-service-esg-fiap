using System.Linq.Expressions;
using EsgTrainingManagement.Api.Data;
using EsgTrainingManagement.Api.DTOs;
using EsgTrainingManagement.Api.Exceptions;
using EsgTrainingManagement.Api.Models;
using Microsoft.EntityFrameworkCore;
using Oracle.ManagedDataAccess.Client;

namespace EsgTrainingManagement.Api.Services;

public class TrainingService(AppDbContext db)
{
    private const string MissingTraining = "Training not found.";
    private const string TrainingHasDependencies = "The training has associated records or requirements.";

    private static readonly Expression<Func<Training, TrainingResponse>> Projection = x =>
        new(x.Id, x.Title, x.Description, x.EsgPillar, x.DurationHours, x.ValidityMonths);

    public Task<PagedResponse<TrainingResponse>> ListAsync(TrainingQuery query, CancellationToken ct) => db.Trainings
        .AsNoTracking()
        .Where(x => (!query.EsgPillar.HasValue || x.EsgPillar == query.EsgPillar) &&
                    (query.Title == null || x.Title.ToUpper().Contains(query.Title.ToUpper())))
        .OrderBy(x => x.Title).ThenBy(x => x.Id).Select(Projection).ToPageAsync(query, ct);

    public async Task<TrainingResponse> GetAsync(int id, CancellationToken ct) =>
        await db.Trainings.AsNoTracking().Where(x => x.Id == id).Select(Projection).SingleOrDefaultAsync(ct) ??
        throw new NotFoundException(MissingTraining);

    public async Task<TrainingResponse> CreateAsync(CreateTrainingRequest request, CancellationToken ct)
    {
        var training = new Training
        {
            Title = request.Title.Trim(), Description = request.Description.Trim(), EsgPillar = request.EsgPillar,
            DurationHours = request.DurationHours, ValidityMonths = request.ValidityMonths
        };
        db.Trainings.Add(training);
        await db.SaveChangesAsync(ct);
        return await GetAsync(training.Id, ct);
    }

    public async Task<TrainingResponse> UpdateAsync(int id, UpdateTrainingRequest request, CancellationToken ct)
    {
        var training = await FindForWriteAsync(id, ct);
        training.Title = request.Title?.Trim() ?? training.Title;
        training.Description = request.Description?.Trim() ?? training.Description;
        training.EsgPillar = request.EsgPillar ?? training.EsgPillar;
        training.DurationHours = request.DurationHours ?? training.DurationHours;
        training.ValidityMonths = request.ValidityMonths ?? training.ValidityMonths;
        try
        {
            await db.SaveChangesAsync(ct);
        }
        catch (DbUpdateConcurrencyException)
        {
            throw new NotFoundException(MissingTraining);
        }

        return await GetAsync(id, ct);
    }

    public async Task DeleteAsync(int id, CancellationToken ct)
    {
        var training = await FindForWriteAsync(id, ct);
        if (await db.TrainingRecords.AnyAsync(x => x.TrainingId == id, ct) ||
            await db.TrainingRequirements.AnyAsync(x => x.TrainingId == id, ct))
            throw new ConflictException(TrainingHasDependencies);

        db.Trainings.Remove(training);
        try
        {
            await db.SaveChangesAsync(ct);
        }
        catch (DbUpdateConcurrencyException)
        {
            throw new NotFoundException(MissingTraining);
        }
        catch (DbUpdateException error) when (error.InnerException is OracleException { Number: 2292 })
        {
            throw new ConflictException(TrainingHasDependencies);
        }
    }

    private async Task<Training> FindForWriteAsync(int id, CancellationToken ct) =>
        await db.Trainings.SingleOrDefaultAsync(x => x.Id == id, ct) ??
        throw new NotFoundException(MissingTraining);
}
