using System.Security.Claims;
using Microsoft.EntityFrameworkCore;
using MDMS_PRoject_Backend.Application.BulkCommands;
using MDMS_PRoject_Backend.Authorization;
using MDMS_PRoject_Backend.Data;
using MDMS_PRoject_Backend.Middleware;
using MDMS_PRoject_Backend.Models;
using MDMS_PRoject_Backend.Models.DTOs;

namespace MDMS_PRoject_Backend.Services;

public interface IBulkCommandService
{
    Task<BulkCommandRequestSummaryDto> CreateAsync(
        ClaimsPrincipal caller,
        CreateBulkCommandRequest request,
        CancellationToken cancellationToken);

    Task<BulkCommandRequestSummaryDto> GetRequestAsync(
        ClaimsPrincipal caller,
        string requestId,
        CancellationToken cancellationToken);

    Task<List<MeterCommandDto>> GetCommandsAsync(
        ClaimsPrincipal caller,
        string requestId,
        CancellationToken cancellationToken);
}

public sealed class BulkCommandService : IBulkCommandService
{
    private const int MaxStoredErrorLength = 2000;

    private readonly ApplicationDbContext _context;
    private readonly IBulkCommandPublisher _publisher;
    private readonly ILogger<BulkCommandService> _logger;

    public BulkCommandService(
        ApplicationDbContext context,
        IBulkCommandPublisher publisher,
        ILogger<BulkCommandService> logger)
    {
        _context = context;
        _publisher = publisher;
        _logger = logger;
    }

    public async Task<BulkCommandRequestSummaryDto> CreateAsync(
        ClaimsPrincipal caller,
        CreateBulkCommandRequest request,
        CancellationToken cancellationToken)
    {
        var type = NormalizeType(request.Type);
        var meterIds = NormalizeMeterIds(request.MeterIds);
        var meters = await _context.Meters
            .Where(meter => meterIds.Contains(meter.Id))
            .ToListAsync(cancellationToken);

        if (caller.IsZoneAdmin())
        {
            var callerZoneId = caller.GetZoneId();
            if (string.IsNullOrWhiteSpace(callerZoneId))
                throw new ForbiddenException("The caller token does not contain a zone.");

            if (meters.Any(meter => meter.ZoneId != callerZoneId))
                throw new ForbiddenException("All meters must belong to your assigned zone.");
        }
        else if (!caller.IsEnterprise())
        {
            throw new ForbiddenException("Only administrators can create meter commands.");
        }

        if (meters.Count != meterIds.Count)
        {
            var foundIds = meters.Select(meter => meter.Id).ToHashSet(StringComparer.Ordinal);
            var missingIds = meterIds.Where(id => !foundIds.Contains(id));
            throw new BusinessRuleException($"Meter IDs not found: {string.Join(", ", missingIds)}.");
        }

        var userId = caller.GetUserId()
            ?? throw new ForbiddenException("The caller token does not contain a user ID.");
        var requestId = Guid.NewGuid().ToString("N");
        var createdAt = DateTime.UtcNow;
        var requestRecord = new BulkCommandRequest
        {
            Id = requestId,
            Type = type,
            RequestedByUserId = userId,
            ZoneId = caller.IsZoneAdmin() ? caller.GetZoneId() : null,
            CreatedAt = createdAt
        };
        var commands = meterIds.Select(meterId => new MeterCommand
        {
            Id = Guid.NewGuid().ToString("N"),
            RequestId = requestId,
            MeterId = meterId,
            Type = type,
            Status = MeterCommandStatuses.Pending,
            CreatedAt = createdAt
        }).ToList();

        _context.BulkCommandRequests.Add(requestRecord);
        _context.MeterCommands.AddRange(commands);
        await _context.SaveChangesAsync(cancellationToken);

        foreach (var command in commands)
        {
            var message = new BulkMeterCommandMessage(
                command.Id,
                command.RequestId,
                command.MeterId,
                command.Type);

            try
            {
                await _publisher.PublishAsync(message, cancellationToken);
            }
            catch (Exception exception)
            {
                _logger.LogError(
                    exception,
                    "Failed to publish meter command {CommandId} for request {RequestId}.",
                    command.Id,
                    requestId);
                var error = exception.Message.Length > MaxStoredErrorLength
                    ? exception.Message[..MaxStoredErrorLength]
                    : exception.Message;
                var failedAt = DateTime.UtcNow;
                await _context.MeterCommands
                    .Where(item => item.Id == command.Id && item.Status == MeterCommandStatuses.Pending)
                    .ExecuteUpdateAsync(
                        setters => setters
                            .SetProperty(item => item.Status, MeterCommandStatuses.Failed)
                            .SetProperty(item => item.Error, error)
                            .SetProperty(item => item.CompletedAt, failedAt)
                            .SetProperty(item => item.UpdatedAt, failedAt),
                        CancellationToken.None);
                continue;
            }

            var queuedAt = DateTime.UtcNow;
            await _context.MeterCommands
                .Where(item => item.Id == command.Id && item.Status == MeterCommandStatuses.Pending)
                .ExecuteUpdateAsync(
                    setters => setters
                        .SetProperty(item => item.Status, MeterCommandStatuses.Queued)
                        .SetProperty(item => item.QueuedAt, queuedAt)
                        .SetProperty(item => item.UpdatedAt, queuedAt),
                    cancellationToken);
        }

        return await GetSummaryAsync(requestRecord, cancellationToken);
    }

    public async Task<BulkCommandRequestSummaryDto> GetRequestAsync(
        ClaimsPrincipal caller,
        string requestId,
        CancellationToken cancellationToken)
    {
        var request = await GetAccessibleRequestAsync(caller, requestId, cancellationToken);
        return await GetSummaryAsync(request, cancellationToken);
    }

    public async Task<List<MeterCommandDto>> GetCommandsAsync(
        ClaimsPrincipal caller,
        string requestId,
        CancellationToken cancellationToken)
    {
        await GetAccessibleRequestAsync(caller, requestId, cancellationToken);

        return await _context.MeterCommands
            .AsNoTracking()
            .Where(command => command.RequestId == requestId)
            .OrderBy(command => command.CreatedAt)
            .ThenBy(command => command.Id)
            .Select(command => new MeterCommandDto
            {
                Id = command.Id,
                RequestId = command.RequestId,
                MeterId = command.MeterId,
                Type = command.Type,
                Status = command.Status,
                Result = command.Result,
                Error = command.Error,
                AttemptCount = command.AttemptCount,
                CreatedAt = command.CreatedAt,
                QueuedAt = command.QueuedAt,
                ProcessingAt = command.ProcessingAt,
                CompletedAt = command.CompletedAt,
                UpdatedAt = command.UpdatedAt
            })
            .ToListAsync(cancellationToken);
    }

    private async Task<BulkCommandRequest> GetAccessibleRequestAsync(
        ClaimsPrincipal caller,
        string requestId,
        CancellationToken cancellationToken)
    {
        var request = await _context.BulkCommandRequests
            .AsNoTracking()
            .FirstOrDefaultAsync(item => item.Id == requestId, cancellationToken)
            ?? throw new NotFoundException($"Bulk command request '{requestId}' not found.");

        if (caller.IsEnterprise())
            return request;

        if (caller.IsZoneAdmin() &&
            !string.IsNullOrWhiteSpace(caller.GetZoneId()) &&
            request.ZoneId == caller.GetZoneId())
        {
            return request;
        }

        throw new ForbiddenException("You do not have access to this bulk command request.");
    }

    private async Task<BulkCommandRequestSummaryDto> GetSummaryAsync(
        BulkCommandRequest request,
        CancellationToken cancellationToken)
    {
        var groupedCounts = await _context.MeterCommands
            .AsNoTracking()
            .Where(command => command.RequestId == request.Id)
            .GroupBy(command => command.Status)
            .Select(group => new { Status = group.Key, Count = group.Count() })
            .ToDictionaryAsync(item => item.Status, item => item.Count, cancellationToken);

        return new BulkCommandRequestSummaryDto
        {
            RequestId = request.Id,
            Type = request.Type,
            RequestedByUserId = request.RequestedByUserId,
            ZoneId = request.ZoneId,
            CreatedAt = request.CreatedAt,
            TotalCommands = groupedCounts.Values.Sum(),
            StatusCounts = MeterCommandStatuses.All.ToDictionary(
                status => status,
                status => groupedCounts.GetValueOrDefault(status))
        };
    }

    private static string NormalizeType(string? type)
    {
        if (string.Equals(type?.Trim(), MeterCommandTypes.Ping, StringComparison.OrdinalIgnoreCase))
            return MeterCommandTypes.Ping;
        if (string.Equals(type?.Trim(), MeterCommandTypes.LatestReading, StringComparison.OrdinalIgnoreCase))
            return MeterCommandTypes.LatestReading;

        throw new BusinessRuleException("Type must be 'Ping' or 'LatestReading'.");
    }

    private static List<string> NormalizeMeterIds(List<string?>? values)
    {
        if (values is null || values.Count == 0)
            throw new BusinessRuleException("At least one meter ID is required.");

        var meterIds = new List<string>(values.Count);
        foreach (var value in values)
        {
            if (string.IsNullOrWhiteSpace(value))
                throw new BusinessRuleException("Meter IDs must not be empty.");
            meterIds.Add(value.Trim());
        }

        if (meterIds.Distinct(StringComparer.OrdinalIgnoreCase).Count() != meterIds.Count)
            throw new BusinessRuleException("Meter IDs must be distinct.");

        return meterIds;
    }
}
