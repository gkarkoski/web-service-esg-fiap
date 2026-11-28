using EsgTrainingManagement.Api.DTOs;
using EsgTrainingManagement.Api.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace EsgTrainingManagement.Api.Controllers;

[ApiController, Authorize, Route("api/job-roles")]
public class TrainingRequirementsController(RequirementService service) : ControllerBase
{
    [HttpGet]
    [EndpointDescription("Lists job roles with separate mandatory and optional training associations.")]
    public Task<PagedResponse<JobRoleResponse>> List([FromQuery] JobRoleQuery query, CancellationToken ct) =>
        service.ListAsync(query, ct);

    [HttpPost("{jobRoleId:int}/trainings/{trainingId:int}"), Authorize(Roles = "Admin,RH")]
    [EndpointDescription("Admin or RH. Links a mandatory training to a job role.")]
    [ProducesResponseType(204)]
    [ProducesResponseType<ValidationProblemDetails>(StatusCodes.Status400BadRequest)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status403Forbidden)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status422UnprocessableEntity)]
    public async Task<IActionResult> Create(int jobRoleId, int trainingId, CreateRequirementRequest request,
        CancellationToken ct)
    {
        await service.CreateAsync(jobRoleId, trainingId, request, ct);
        return NoContent();
    }

    [HttpPatch("{jobRoleId:int}/trainings/{trainingId:int}"), Authorize(Roles = "Admin,RH")]
    [EndpointDescription("Admin or RH. Updates the deadline or mandatory status of a linked training.")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType<ValidationProblemDetails>(StatusCodes.Status400BadRequest)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status403Forbidden)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    public async Task<IActionResult> Update(int jobRoleId, int trainingId, UpdateRequirementRequest request,
        CancellationToken ct)
    {
        await service.UpdateAsync(jobRoleId, trainingId, request, ct);
        return NoContent();
    }

    [HttpDelete("{jobRoleId:int}/trainings/{trainingId:int}"), Authorize(Roles = "Admin,RH")]
    [EndpointDescription("Admin or RH. Removes the association and preserves training history.")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status403Forbidden)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status409Conflict)]
    public async Task<IActionResult> Delete(int jobRoleId, int trainingId, CancellationToken ct)
    {
        await service.DeleteAsync(jobRoleId, trainingId, ct);
        return NoContent();
    }
}
