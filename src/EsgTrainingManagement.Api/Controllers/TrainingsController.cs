using EsgTrainingManagement.Api.DTOs;
using EsgTrainingManagement.Api.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace EsgTrainingManagement.Api.Controllers;

[ApiController, Authorize, Route("api/trainings")]
public class TrainingsController(TrainingService service) : ControllerBase
{
    [HttpGet]
    public Task<PagedResponse<TrainingResponse>> List([FromQuery] TrainingQuery query, CancellationToken ct) =>
        service.ListAsync(query, ct);

    [HttpGet("{trainingId:int}")]
    public Task<TrainingResponse> Get(int trainingId, CancellationToken ct) => service.GetAsync(trainingId, ct);

    [HttpPost, Authorize(Roles = "Admin,RH")]
    [EndpointDescription("Admin or RH. Creates a training definition.")]
    [ProducesResponseType<TrainingResponse>(201)]
    [ProducesResponseType<ValidationProblemDetails>(StatusCodes.Status400BadRequest)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status403Forbidden)]
    public async Task<ActionResult<TrainingResponse>> Create(CreateTrainingRequest request, CancellationToken ct)
    {
        var result = await service.CreateAsync(request, ct);
        return CreatedAtAction(nameof(Get), new { trainingId = result.Id }, result);
    }

    [HttpPatch("{trainingId:int}"), Authorize(Roles = "Admin,RH")]
    [EndpointDescription("Admin or RH. Send one or more editable properties. Omitted properties retain their values. " +
                         "Validity changes apply to new completions.")]
    [ProducesResponseType<TrainingResponse>(StatusCodes.Status200OK)]
    [ProducesResponseType<ValidationProblemDetails>(StatusCodes.Status400BadRequest)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status403Forbidden)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    public Task<TrainingResponse> Update(int trainingId, UpdateTrainingRequest request, CancellationToken ct) =>
        service.UpdateAsync(trainingId, request, ct);

    [HttpDelete("{trainingId:int}"), Authorize(Roles = "Admin,RH")]
    [EndpointDescription("Admin or RH. Deletes a training with no completion records or linked requirements.")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status403Forbidden)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status409Conflict)]
    public async Task<IActionResult> Delete(int trainingId, CancellationToken ct)
    {
        await service.DeleteAsync(trainingId, ct);
        return NoContent();
    }
}
