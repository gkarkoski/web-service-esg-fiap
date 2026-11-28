using EsgTrainingManagement.Api.DTOs;
using EsgTrainingManagement.Api.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace EsgTrainingManagement.Api.Controllers;

[ApiController, Authorize, Route("api/employees")]
public class EmployeesController(EmployeeService service) : ControllerBase
{
    [HttpGet]
    public Task<PagedResponse<EmployeeResponse>> List([FromQuery] EmployeeQuery query, CancellationToken ct) =>
        service.ListAsync(query, ct);

    [HttpGet("{employeeId:guid}")]
    public Task<EmployeeResponse> Get(Guid employeeId, CancellationToken ct) => service.GetAsync(employeeId, ct);

    [HttpPost, Authorize(Roles = "Admin")]
    [ProducesResponseType<EmployeeResponse>(201)]
    public async Task<ActionResult<EmployeeResponse>> Create(CreateEmployeeRequest request, CancellationToken ct)
    {
        var employee = await service.CreateAsync(request, ct);
        return CreatedAtAction(nameof(Get), new { employeeId = employee.Id }, employee);
    }

    [HttpPatch("{employeeId:guid}"), Authorize(Roles = "Admin,RH")]
    [EndpointDescription("Admin or RH. Send one or more editable properties. Omitted properties retain their values. " +
                         "Explicit null and unknown properties are rejected. Department follows the selected job role.")]
    [ProducesResponseType<EmployeeResponse>(StatusCodes.Status200OK)]
    [ProducesResponseType<ValidationProblemDetails>(StatusCodes.Status400BadRequest)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status403Forbidden)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status409Conflict)]
    public Task<EmployeeResponse> Update(Guid employeeId, UpdateEmployeeRequest request, CancellationToken ct) =>
        service.UpdateAsync(employeeId, request, ct);

    [HttpDelete("{employeeId:guid}"), Authorize(Roles = "Admin")]
    [EndpointDescription("Admin only. Deletes an employee without training records. Deactivate employees with history.")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status403Forbidden)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status409Conflict)]
    public async Task<IActionResult> Delete(Guid employeeId, CancellationToken ct)
    {
        await service.DeleteAsync(employeeId, ct);
        return NoContent();
    }
}
