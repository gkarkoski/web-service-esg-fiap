using System.Linq.Expressions;
using EsgTrainingManagement.Api.Data;
using EsgTrainingManagement.Api.DTOs;
using EsgTrainingManagement.Api.Exceptions;
using EsgTrainingManagement.Api.Models;
using Microsoft.EntityFrameworkCore;
using Oracle.ManagedDataAccess.Client;

namespace EsgTrainingManagement.Api.Services;

public class EmployeeService(AppDbContext db)
{
    private const string MissingEmployee = "Employee not found.";
    private const string MissingJobRole = "Job role is not available in the reference catalog.";
    private const string DuplicateIdentifiers = "Employee number and email must be unique.";
    private const string EmployeeHasHistory = "The employee has training records. Deactivate the employee to preserve their history.";

    private static readonly Expression<Func<Employee, EmployeeResponse>> Projection = x =>
        new(x.Id, x.Name, x.EmployeeNumber, x.Email, x.HireDate, x.IsActive, x.JobRoleId, x.JobRole.Name);

    public Task<PagedResponse<EmployeeResponse>> ListAsync(EmployeeQuery query, CancellationToken ct) => db.Employees
        .AsNoTracking()
        .Where(x => (!query.JobRoleId.HasValue || x.JobRoleId == query.JobRoleId) &&
                    (!query.IsActive.HasValue || x.IsActive == query.IsActive))
        .OrderBy(x => x.Name).ThenBy(x => x.Id).Select(Projection).ToPageAsync(query, ct);

    public async Task<EmployeeResponse> GetAsync(Guid id, CancellationToken ct) =>
        await db.Employees.AsNoTracking().Where(x => x.Id == id).Select(Projection).SingleOrDefaultAsync(ct) ??
        throw new NotFoundException(MissingEmployee);

    public async Task<EmployeeResponse> CreateAsync(CreateEmployeeRequest request, CancellationToken ct)
    {
        var number = NormalizeNumber(request.EmployeeNumber);
        var email = NormalizeEmail(request.Email);
        if (await IdentifiersExistAsync(number, email, exceptEmployeeId: null, ct))
            throw new BusinessRuleException(DuplicateIdentifiers);
        if (!await db.JobRoles.AnyAsync(x => x.Id == (int)request.JobRole, ct))
            throw new BusinessRuleException(MissingJobRole);
        var employee = new Employee
        {
            Id = Guid.NewGuid(), Name = request.Name.Trim(), EmployeeNumber = number, Email = email,
            HireDate = request.HireDate, IsActive = request.IsActive, JobRoleId = (int)request.JobRole
        };
        db.Employees.Add(employee);
        await db.SaveChangesAsync(ct);
        return await GetAsync(employee.Id, ct);
    }

    public async Task<EmployeeResponse> UpdateAsync(Guid employeeId, UpdateEmployeeRequest request, CancellationToken ct)
    {
        var employee = await FindForWriteAsync(employeeId, ct);
        var number = request.EmployeeNumber is null ? null : NormalizeNumber(request.EmployeeNumber);
        var email = request.Email is null ? null : NormalizeEmail(request.Email);
        if ((number is not null || email is not null) && await IdentifiersExistAsync(number, email, employeeId, ct))
            throw new ConflictException(DuplicateIdentifiers);
        if (request.JobRole is { } jobRole && !await db.JobRoles.AnyAsync(x => x.Id == (int)jobRole, ct))
            throw new NotFoundException(MissingJobRole);

        employee.Name = request.Name?.Trim() ?? employee.Name;
        employee.EmployeeNumber = number ?? employee.EmployeeNumber;
        employee.Email = email ?? employee.Email;
        employee.HireDate = request.HireDate ?? employee.HireDate;
        employee.IsActive = request.IsActive ?? employee.IsActive;
        employee.JobRoleId = (int?)request.JobRole ?? employee.JobRoleId;
        try
        {
            await db.SaveChangesAsync(ct);
        }
        catch (DbUpdateConcurrencyException)
        {
            throw new NotFoundException(MissingEmployee);
        }
        catch (DbUpdateException error) when (error.InnerException is OracleException { Number: 1 })
        {
            throw new ConflictException(DuplicateIdentifiers);
        }

        return await GetAsync(employeeId, ct);
    }

    public async Task DeleteAsync(Guid employeeId, CancellationToken ct)
    {
        var employee = await FindForWriteAsync(employeeId, ct);
        if (await db.TrainingRecords.AnyAsync(x => x.EmployeeId == employeeId, ct))
            throw new ConflictException(EmployeeHasHistory);

        db.Employees.Remove(employee);
        try
        {
            await db.SaveChangesAsync(ct);
        }
        catch (DbUpdateConcurrencyException)
        {
            throw new NotFoundException(MissingEmployee);
        }
        catch (DbUpdateException error) when (error.InnerException is OracleException { Number: 2292 })
        {
            throw new ConflictException(EmployeeHasHistory);
        }
    }

    private async Task<Employee> FindForWriteAsync(Guid employeeId, CancellationToken ct) =>
        await db.Employees.SingleOrDefaultAsync(x => x.Id == employeeId, ct) ??
        throw new NotFoundException(MissingEmployee);

    private Task<bool> IdentifiersExistAsync(string? number, string? email, Guid? exceptEmployeeId,
        CancellationToken ct) =>
        db.Employees.AnyAsync(x => (!exceptEmployeeId.HasValue || x.Id != exceptEmployeeId) &&
            ((number != null && x.EmployeeNumber == number) || (email != null && x.Email == email)), ct);

    private static string NormalizeNumber(string value) => value.Trim().ToUpperInvariant();

    private static string NormalizeEmail(string value) => value.Trim().ToLowerInvariant();
}
