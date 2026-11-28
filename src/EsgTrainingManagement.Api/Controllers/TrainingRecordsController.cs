using EsgTrainingManagement.Api.DTOs;
using EsgTrainingManagement.Api.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace EsgTrainingManagement.Api.Controllers;

[ApiController, Authorize, Route("api/training-records")]
public class TrainingRecordsController(TrainingRecordService service) : ControllerBase
{
    [HttpGet]
    public Task<PagedResponse<TrainingRecordResponse>>
        List([FromQuery] TrainingRecordQuery query, CancellationToken ct) => service.ListAsync(query, ct);

    [HttpGet("{recordId:int}")]
    public Task<TrainingRecordResponse> Get(int recordId, CancellationToken ct) => service.GetAsync(recordId, ct);

    [HttpPost, Authorize(Roles = "Admin")]
    [ProducesResponseType<TrainingRecordResponse>(201)]
    public async Task<ActionResult<TrainingRecordResponse>> Create(CreateTrainingRecordRequest request,
        CancellationToken ct)
    {
        var result = await service.CreateAsync(request, ct);
        return CreatedAtAction(nameof(Get), new { recordId = result.Id }, result);
    }

    [HttpDelete("{recordId:int}"), Authorize(Roles = "Admin")]
    [EndpointDescription("Admin only. Deletes a completion record. Compliance is evaluated using the remaining history.")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status403Forbidden)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status409Conflict)]
    public async Task<IActionResult> Delete(int recordId, CancellationToken ct)
    {
        await service.DeleteAsync(recordId, ct);
        return NoContent();
    }
}
