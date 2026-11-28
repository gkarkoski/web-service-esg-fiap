using System.ComponentModel;
using EsgTrainingManagement.Api.Enums;
using Microsoft.AspNetCore.Mvc;

namespace EsgTrainingManagement.Api.DTOs;

public class ComplianceRow
{
    public Guid EmployeeId { get; init; }
    public string EmployeeName { get; init; } = "";
    public int JobRoleId { get; init; }
    public Department Department { get; init; }
    public int TrainingId { get; init; }
    public string TrainingTitle { get; init; } = "";
    public EsgPillar EsgPillar { get; init; }
    public DateTime Deadline { get; init; }
    public DateTime? CompletedAt { get; init; }
    public DateTime? ExpiresAt { get; init; }
    public ComplianceStatus Status { get; init; }
}

public record AdherenceSummary(int CompliantObligations, int DueObligations, decimal AdherencePercentage);

public record ComplianceEmployeeResponse(
    Guid Id,
    string Name,
    string EmployeeNumber,
    string Email,
    DateTime HireDate,
    bool IsActive,
    int JobRoleId,
    string JobRoleName,
    Department Department);

public record MandatoryTrainingComplianceResponse(
    int TrainingId,
    string TrainingTitle,
    EsgPillar EsgPillar,
    DateTime Deadline,
    DateTime? CompletedAt,
    DateTime? ExpiresAt,
    ComplianceStatus Status);

public record EmployeeComplianceResponse(
    ComplianceEmployeeResponse Employee,
    IReadOnlyList<MandatoryTrainingComplianceResponse> MandatoryTrainings,
    AdherenceSummary Summary);

public record EsgIndicatorResponse(
    int TotalEmployees,
    int ActiveEmployees,
    int InactiveEmployees,
    int CompliantEmployees,
    int NonCompliantEmployees,
    decimal CompliancePercentage,
    decimal NonCompliancePercentage,
    int EmployeesWithPendingTrainings,
    int EmployeesWithExpiredTrainings,
    int EmployeesWithExpiringTrainings,
    int ExpirationWindowDays);

public class EsgIndicatorQuery
{
    public const int DefaultExpirationWindowDays = 30;

    [DefaultValue(DefaultExpirationWindowDays)]
    [FromQuery(Name = "expirationWindowDays")]
    public int ExpirationWindowDays { get; set; } = DefaultExpirationWindowDays;
}

public class ComplianceQuery : PaginationParams
{
    public ComplianceStatus? Status { get; set; }
    public Department? Department { get; set; }
}
