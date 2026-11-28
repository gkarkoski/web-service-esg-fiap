using System.Text.Json;
using System.Text.Json.Serialization;
using EsgTrainingManagement.Api.Enums;

namespace EsgTrainingManagement.Api.DTOs;

public record CreateEmployeeRequest(
    string Name,
    string EmployeeNumber,
    string Email,
    DateTime HireDate,
    bool IsActive,
    JobRoleType JobRole);

[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed class UpdateEmployeeRequest
{
    private string? name;
    private string? employeeNumber;
    private string? email;
    private DateTime? hireDate;
    private bool? isActive;
    private JobRoleType? jobRole;

    public string? Name
    {
        get => name;
        init => name = value ?? throw new JsonException("name cannot be null.");
    }

    public string? EmployeeNumber
    {
        get => employeeNumber;
        init => employeeNumber = value ?? throw new JsonException("employeeNumber cannot be null.");
    }

    public string? Email
    {
        get => email;
        init => email = value ?? throw new JsonException("email cannot be null.");
    }

    public DateTime? HireDate
    {
        get => hireDate;
        init => hireDate = value ?? throw new JsonException("hireDate cannot be null.");
    }

    public bool? IsActive
    {
        get => isActive;
        init => isActive = value ?? throw new JsonException("isActive cannot be null.");
    }

    public JobRoleType? JobRole
    {
        get => jobRole;
        init => jobRole = value ?? throw new JsonException("jobRole cannot be null.");
    }
}

public record EmployeeResponse(
    Guid Id,
    string Name,
    string EmployeeNumber,
    string Email,
    DateTime HireDate,
    bool IsActive,
    int JobRoleId,
    string JobRoleName);

public class EmployeeQuery : PaginationParams
{
    public int? JobRoleId { get; set; }
    public bool? IsActive { get; set; }
}
