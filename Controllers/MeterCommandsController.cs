using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using MDMS_PRoject_Backend.Models.DTOs;
using MDMS_PRoject_Backend.Services;

namespace MDMS_PRoject_Backend.Controllers;

[ApiController]
[Route("api/meter-commands")]
[Authorize(Roles = "zone_admin,enterprise")]
public class MeterCommandsController : ControllerBase
{
    private readonly IBulkCommandService _commands;

    public MeterCommandsController(IBulkCommandService commands)
    {
        _commands = commands;
    }

    [HttpPost("bulk")]
    public async Task<ActionResult<BulkCommandRequestSummaryDto>> CreateBulk(
        [FromBody] CreateBulkCommandRequest request,
        CancellationToken cancellationToken)
    {
        var created = await _commands.CreateAsync(User, request, cancellationToken);
        return CreatedAtAction(
            nameof(GetRequest),
            new { requestId = created.RequestId },
            created);
    }

    [HttpGet("{requestId}")]
    public async Task<ActionResult<BulkCommandRequestSummaryDto>> GetRequest(
        string requestId,
        CancellationToken cancellationToken)
    {
        return Ok(await _commands.GetRequestAsync(User, requestId, cancellationToken));
    }

    [HttpGet("{requestId}/commands")]
    public async Task<ActionResult<List<MeterCommandDto>>> GetCommands(
        string requestId,
        CancellationToken cancellationToken)
    {
        return Ok(await _commands.GetCommandsAsync(User, requestId, cancellationToken));
    }
}
