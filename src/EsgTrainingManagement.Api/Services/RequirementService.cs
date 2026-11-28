using EsgTrainingManagement.Api.Data;
using EsgTrainingManagement.Api.DTOs;
using EsgTrainingManagement.Api.Exceptions;
using EsgTrainingManagement.Api.Models;
using Microsoft.EntityFrameworkCore;
using Oracle.ManagedDataAccess.Client;

namespace EsgTrainingManagement.Api.Services;

public class RequirementService(AppDbContext db)
{
    private const string MissingRequirement = "Training requirement not found.";

    public async Task<PagedResponse<JobRoleResponse>> ListAsync(JobRoleQuery query, CancellationToken ct)
    {
        var page = await db.JobRoles.AsNoTracking().OrderBy(x => x.Id)
            .Select(x => new
            {
                x.Id, x.Name, x.Department, x.Description,
                Requirements = x.TrainingRequirements.OrderBy(r => r.TrainingId)
                    .Select(r => new
                    {
                        r.IsMandatory, Training = new RequirementResponse(r.TrainingId, r.Training.Title, r.DaysAfterHire)
                    }).ToList()
            })
            .ToPageAsync(query, ct);
        var items = page.Items.Select(x => new JobRoleResponse(x.Id, x.Name, x.Department, x.Description,
            x.Requirements.Where(r => r.IsMandatory).Select(r => r.Training).ToList(),
            x.Requirements.Where(r => !r.IsMandatory).Select(r => r.Training).ToList())).ToList();
        return new(items, page.PageNumber, page.PageSize, page.TotalCount);
    }

    public async Task CreateAsync(int jobRoleId, int trainingId, CreateRequirementRequest request, CancellationToken ct)
    {
        if (!await db.JobRoles.AnyAsync(x => x.Id == jobRoleId, ct)) throw new NotFoundException("Job role not found.");
        if (!await db.Trainings.AnyAsync(x => x.Id == trainingId, ct))
            throw new NotFoundException("Training not found.");
        if (await db.TrainingRequirements.AnyAsync(x => x.JobRoleId == jobRoleId && x.TrainingId == trainingId, ct))
            throw new BusinessRuleException("Training requirement already exists.");
        db.TrainingRequirements.Add(new TrainingRequirement
            { JobRoleId = jobRoleId, TrainingId = trainingId, DaysAfterHire = request.DaysAfterHire });
        await db.SaveChangesAsync(ct);
    }

    public async Task UpdateAsync(int jobRoleId, int trainingId, UpdateRequirementRequest request, CancellationToken ct)
    {
        var requirement = await FindForWriteAsync(jobRoleId, trainingId, ct);
        requirement.DaysAfterHire = request.DaysAfterHire ?? requirement.DaysAfterHire;
        requirement.IsMandatory = request.IsMandatory ?? requirement.IsMandatory;
        try
        {
            await db.SaveChangesAsync(ct);
        }
        catch (DbUpdateConcurrencyException)
        {
            throw new NotFoundException(MissingRequirement);
        }
    }

    public async Task DeleteAsync(int jobRoleId, int trainingId, CancellationToken ct)
    {
        var requirement = await FindForWriteAsync(jobRoleId, trainingId, ct);
        db.TrainingRequirements.Remove(requirement);
        try
        {
            await db.SaveChangesAsync(ct);
        }
        catch (DbUpdateConcurrencyException)
        {
            throw new NotFoundException(MissingRequirement);
        }
        catch (DbUpdateException error) when (error.InnerException is OracleException { Number: 2292 })
        {
            throw new ConflictException("The training requirement is referenced by another resource.");
        }
    }

    private async Task<TrainingRequirement> FindForWriteAsync(int jobRoleId, int trainingId, CancellationToken ct) =>
        await db.TrainingRequirements.FindAsync([jobRoleId, trainingId], ct) ??
        throw new NotFoundException(MissingRequirement);
}
