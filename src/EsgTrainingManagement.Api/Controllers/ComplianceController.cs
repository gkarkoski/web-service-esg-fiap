using EsgTrainingManagement.Api.DTOs;
using EsgTrainingManagement.Api.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace EsgTrainingManagement.Api.Controllers;

[ApiController, Authorize, Route("api/compliance")]
public class ComplianceController(ComplianceService service) : ControllerBase
{
    [HttpGet("employees/{employeeId:guid}")]
    [EndpointDescription("Returns employee details, including department, and compliance for mandatory trainings.")]
    [ProducesResponseType<EmployeeComplianceResponse>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    public Task<EmployeeComplianceResponse> Get(Guid employeeId, CancellationToken ct) =>
        service.GetAsync(employeeId, ct);

    [HttpGet("issues")]
    public Task<PagedResponse<ComplianceRow>> ListIssues([FromQuery] ComplianceQuery query, CancellationToken ct) =>
        service.ListIssuesAsync(query, ct);

    [HttpGet("esg-indicators")]
    [EndpointDescription("Returns one organizational summary object in place of the previous array by ESG pillar. " +
                         "Compliance uses active employees and expirationWindowDays defaults to 30. " +
                         "The window must be a positive integer within the supported UTC date range.")]
    [ProducesResponseType<EsgIndicatorResponse>(StatusCodes.Status200OK)]
    [ProducesResponseType<ValidationProblemDetails>(StatusCodes.Status400BadRequest)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status401Unauthorized)]
    public Task<EsgIndicatorResponse> Indicators([FromQuery] EsgIndicatorQuery query, CancellationToken ct) =>
        service.IndicatorsAsync(query.ExpirationWindowDays, ct);
}
