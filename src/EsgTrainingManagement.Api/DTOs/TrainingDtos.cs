using System.Text.Json;
using System.Text.Json.Serialization;
using EsgTrainingManagement.Api.Enums;

namespace EsgTrainingManagement.Api.DTOs;

public record CreateTrainingRequest(
    string Title,
    string Description,
    EsgPillar EsgPillar,
    int DurationHours,
    int ValidityMonths);

[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed class UpdateTrainingRequest
{
    private string? title;
    private string? description;
    private EsgPillar? esgPillar;
    private int? durationHours;
    private int? validityMonths;

    public string? Title
    {
        get => title;
        init => title = value ?? throw new JsonException("title cannot be null.");
    }

    public string? Description
    {
        get => description;
        init => description = value ?? throw new JsonException("description cannot be null.");
    }

    public EsgPillar? EsgPillar
    {
        get => esgPillar;
        init => esgPillar = value ?? throw new JsonException("esgPillar cannot be null.");
    }

    public int? DurationHours
    {
        get => durationHours;
        init => durationHours = value ?? throw new JsonException("durationHours cannot be null.");
    }

    public int? ValidityMonths
    {
        get => validityMonths;
        init => validityMonths = value ?? throw new JsonException("validityMonths cannot be null.");
    }
}

public record TrainingResponse(
    int Id,
    string Title,
    string Description,
    EsgPillar EsgPillar,
    int DurationHours,
    int ValidityMonths);

public class TrainingQuery : PaginationParams
{
    public EsgPillar? EsgPillar { get; set; }
    public string? Title { get; set; }
}
