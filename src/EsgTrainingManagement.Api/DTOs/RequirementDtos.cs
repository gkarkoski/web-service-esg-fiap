using System.Text.Json;
using System.Text.Json.Serialization;
using EsgTrainingManagement.Api.Enums;

namespace EsgTrainingManagement.Api.DTOs;

public record CreateRequirementRequest(int DaysAfterHire);

[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed class UpdateRequirementRequest
{
    private int? daysAfterHire;
    private bool? isMandatory;

    public int? DaysAfterHire
    {
        get => daysAfterHire;
        init => daysAfterHire = value ?? throw new JsonException("daysAfterHire cannot be null.");
    }

    public bool? IsMandatory
    {
        get => isMandatory;
        init => isMandatory = value ?? throw new JsonException("isMandatory cannot be null.");
    }
}

public record RequirementResponse(int TrainingId, string TrainingTitle, int DaysAfterHire);

public record JobRoleResponse(
    int Id,
    string Name,
    Department Department,
    string Description,
    IReadOnlyList<RequirementResponse> MandatoryTrainings,
    IReadOnlyList<RequirementResponse> OptionalTrainings);

public class JobRoleQuery : PaginationParams;
