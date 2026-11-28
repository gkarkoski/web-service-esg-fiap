using EsgTrainingManagement.Api.Data;
using EsgTrainingManagement.Api.DTOs;
using EsgTrainingManagement.Api.Enums;
using EsgTrainingManagement.Api.Exceptions;
using Microsoft.EntityFrameworkCore;

namespace EsgTrainingManagement.Api.Services;

public class ComplianceService(AppDbContext db, TimeProvider clock)
{
    public static ComplianceStatus Classify(DateTime now, DateTime hireDate, int daysAfterHire, bool hasRecord,
        DateTime? expiresAt)
    {
        if (!hasRecord)
            return now < hireDate.AddDays(daysAfterHire) ? ComplianceStatus.WithinDeadline : ComplianceStatus.Pending;
        if (expiresAt is null) return ComplianceStatus.Compliant;
        if (expiresAt <= now) return ComplianceStatus.Expired;
        return expiresAt <= ExpirationThreshold(now, EsgIndicatorQuery.DefaultExpirationWindowDays)
            ? ComplianceStatus.ExpiringSoon
            : ComplianceStatus.Compliant;
    }

    public static AdherenceSummary Summarize(IEnumerable<ComplianceStatus> statuses)
    {
        var list = statuses.ToList();
        var compliant = list.Count(x => x is ComplianceStatus.Compliant or ComplianceStatus.ExpiringSoon);
        var due = list.Count(x => x != ComplianceStatus.WithinDeadline);
        return new(compliant, due, due == 0 ? 100m : Percentage(compliant, due));
    }

    private static decimal Percentage(int count, int total) =>
        total == 0 ? 0m : Math.Round(100m * count / total, 2, MidpointRounding.AwayFromZero);

    private static DateTime ExpirationThreshold(DateTime now, int expirationWindowDays) =>
        expirationWindowDays > (DateTime.MaxValue.Date - now.Date).Days
            ? DateTime.SpecifyKind(DateTime.MaxValue, DateTimeKind.Utc)
            : now.AddDays(expirationWindowDays);

    public IQueryable<ComplianceRow> Query(Guid? employeeId = null, bool activeOnly = false) =>
        Query(employeeId, activeOnly, EsgIndicatorQuery.DefaultExpirationWindowDays);

    private IQueryable<ComplianceRow> Query(Guid? employeeId, bool activeOnly, int expirationWindowDays)
    {
        var now = clock.GetUtcNow().UtcDateTime;
        var threshold = ExpirationThreshold(now, expirationWindowDays);
        return from employee in db.Employees.AsNoTracking()
            where (!employeeId.HasValue || employee.Id == employeeId) && (!activeOnly || employee.IsActive)
            from requirement in db.TrainingRequirements.AsNoTracking()
            where requirement.JobRoleId == employee.JobRoleId && requirement.IsMandatory
            let latest = db.TrainingRecords.AsNoTracking()
                .Where(r => r.EmployeeId == employee.Id && r.TrainingId == requirement.TrainingId)
                .OrderByDescending(r => r.CompletedAt).ThenByDescending(r => r.Id).FirstOrDefault()
            select new ComplianceRow
            {
                EmployeeId = employee.Id, EmployeeName = employee.Name, JobRoleId = employee.JobRoleId,
                Department = employee.JobRole.Department,
                TrainingId = requirement.TrainingId, TrainingTitle = requirement.Training.Title,
                EsgPillar = requirement.Training.EsgPillar,
                Deadline = employee.HireDate.AddDays(requirement.DaysAfterHire),
                CompletedAt = latest == null ? null : latest.CompletedAt,
                ExpiresAt = latest == null ? null : latest.ExpiresAt,
                Status = latest == null
                    ? (now < employee.HireDate.AddDays(requirement.DaysAfterHire)
                        ? ComplianceStatus.WithinDeadline
                        : ComplianceStatus.Pending)
                    : latest.ExpiresAt == null
                        ? ComplianceStatus.Compliant
                        : latest.ExpiresAt <= now
                            ? ComplianceStatus.Expired
                            : latest.ExpiresAt <= threshold
                                ? ComplianceStatus.ExpiringSoon
                                : ComplianceStatus.Compliant
            };
    }

    public async Task<EmployeeComplianceResponse> GetAsync(Guid employeeId, CancellationToken ct)
    {
        var employee = await db.Employees.AsNoTracking().Where(x => x.Id == employeeId)
            .Select(x => new ComplianceEmployeeResponse(x.Id, x.Name, x.EmployeeNumber, x.Email, x.HireDate,
                x.IsActive, x.JobRoleId, x.JobRole.Name, x.JobRole.Department))
            .SingleOrDefaultAsync(ct) ?? throw new NotFoundException("Employee not found.");
        var trainings = await Query(employeeId).OrderBy(x => x.TrainingId)
            .Select(x => new MandatoryTrainingComplianceResponse(x.TrainingId, x.TrainingTitle, x.EsgPillar,
                x.Deadline, x.CompletedAt, x.ExpiresAt, x.Status))
            .ToListAsync(ct);
        return new(employee, trainings, Summarize(trainings.Select(x => x.Status)));
    }

    public Task<PagedResponse<ComplianceRow>> ListIssuesAsync(ComplianceQuery query, CancellationToken ct) =>
        Query(activeOnly: true)
            .Where(x => (x.Status == ComplianceStatus.Expired || x.Status == ComplianceStatus.Pending ||
                         x.Status == ComplianceStatus.ExpiringSoon)
                        && (!query.Status.HasValue || x.Status == query.Status) &&
                        (!query.Department.HasValue || x.Department == query.Department))
            .OrderBy(x => x.EmployeeName).ThenBy(x => x.EmployeeId).ThenBy(x => x.TrainingId).ToPageAsync(query, ct);

    public async Task<EsgIndicatorResponse> IndicatorsAsync(int expirationWindowDays, CancellationToken ct)
    {
        var counts = await QueryIndicatorCounts(expirationWindowDays).SingleOrDefaultAsync(ct);
        if (counts is null) return new(0, 0, 0, 0, 0, 0m, 0m, 0, 0, 0, expirationWindowDays);

        var compliant = counts.Active - counts.NonCompliant;
        return new(counts.Total, counts.Active, counts.Total - counts.Active, compliant, counts.NonCompliant,
            Percentage(compliant, counts.Active), Percentage(counts.NonCompliant, counts.Active),
            counts.WithPending, counts.WithExpired, counts.WithExpiring, expirationWindowDays);
    }

    internal IQueryable<IndicatorCounts> QueryIndicatorCounts(int expirationWindowDays)
    {
        var issuesByEmployee = Query(null, activeOnly: true, expirationWindowDays)
            .GroupBy(x => x.EmployeeId)
            .Select(g => new
            {
                EmployeeId = g.Key,
                Pending = (int?)g.Count(x => x.Status == ComplianceStatus.Pending),
                Expired = (int?)g.Count(x => x.Status == ComplianceStatus.Expired),
                Expiring = (int?)g.Count(x => x.Status == ComplianceStatus.ExpiringSoon)
            });

        var employeesWithIssues =
            from employee in db.Employees.AsNoTracking()
            join issues in issuesByEmployee on employee.Id equals issues.EmployeeId into employeeIssues
            from issues in employeeIssues.DefaultIfEmpty()
            select new
            {
                employee.IsActive,
                Pending = issues.Pending ?? 0,
                Expired = issues.Expired ?? 0,
                Expiring = issues.Expiring ?? 0
            };

        return employeesWithIssues.GroupBy(_ => 1).Select(g => new IndicatorCounts(
            g.Count(),
            g.Count(x => x.IsActive),
            g.Count(x => x.Pending > 0 || x.Expired > 0),
            g.Count(x => x.Pending > 0),
            g.Count(x => x.Expired > 0),
            g.Count(x => x.Expiring > 0)));
    }

    internal record IndicatorCounts(int Total, int Active, int NonCompliant, int WithPending, int WithExpired,
        int WithExpiring);
}
