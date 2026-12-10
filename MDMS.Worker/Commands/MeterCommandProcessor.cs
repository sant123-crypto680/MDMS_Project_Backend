using System.Data.Common;
using System.Net.Http;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using MDMS_PRoject_Backend.Application.BulkCommands;
using MDMS_PRoject_Backend.Data;
using MDMS_PRoject_Backend.Models;

namespace MDMS.Worker.Commands;

public enum MeterCommandDisposition
{
    Acknowledge,
    Retry,
    Reject
}

public sealed class MeterCommandProcessor
{
    private const int MaxAttempts = 3;
    private const int MaxErrorLength = 2000;

    private readonly ApplicationDbContext _context;
    private readonly IConfiguration _configuration;
    private readonly ILogger<MeterCommandProcessor> _logger;

    public MeterCommandProcessor(
        ApplicationDbContext context,
        IConfiguration configuration,
        ILogger<MeterCommandProcessor> logger)
    {
        _context = context;
        _configuration = configuration;
        _logger = logger;
    }

    public async Task<MeterCommandDisposition> ProcessAsync(
        BulkMeterCommandMessage message,
        CancellationToken cancellationToken)
    {
        var command = await _context.MeterCommands
            .FirstOrDefaultAsync(item => item.Id == message.CommandId, cancellationToken);

        if (command is null)
        {
            _logger.LogWarning(
                "Rejecting meter command message for unknown command {CommandId}.",
                message.CommandId);
            return MeterCommandDisposition.Reject;
        }

        if (command.Status is MeterCommandStatuses.Succeeded or MeterCommandStatuses.Failed)
            return MeterCommandDisposition.Acknowledge;

        if (command.RequestId != message.RequestId ||
            command.MeterId != message.MeterId ||
            command.Type != message.Type)
        {
            _logger.LogWarning(
                "Rejecting meter command message whose payload does not match stored command {CommandId}.",
                command.Id);
            return MeterCommandDisposition.Reject;
        }

        if (command.AttemptCount >= MaxAttempts)
        {
            command.Status = MeterCommandStatuses.Failed;
            command.Error ??= "Maximum command attempts reached.";
            command.CompletedAt = DateTime.UtcNow;
            command.UpdatedAt = command.CompletedAt;
            await _context.SaveChangesAsync(cancellationToken);
            return MeterCommandDisposition.Acknowledge;
        }

        command.Status = MeterCommandStatuses.Processing;
        command.AttemptCount++;
        command.ProcessingAt = DateTime.UtcNow;
        command.UpdatedAt = command.ProcessingAt;
        await _context.SaveChangesAsync(cancellationToken);

        string result;
        try
        {
            result = await ExecuteAsync(command, cancellationToken);
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            throw;
        }
        catch (Exception exception) when (IsTransient(exception))
        {
            command.Error = TruncateError(exception.Message);
            command.UpdatedAt = DateTime.UtcNow;

            if (command.AttemptCount >= MaxAttempts)
            {
                command.Status = MeterCommandStatuses.Failed;
                command.CompletedAt = command.UpdatedAt;
                await _context.SaveChangesAsync(cancellationToken);
                _logger.LogError(
                    exception,
                    "Meter command {CommandId} failed after {AttemptCount} attempts.",
                    command.Id,
                    command.AttemptCount);
                return MeterCommandDisposition.Acknowledge;
            }

            command.Status = MeterCommandStatuses.Queued;
            await _context.SaveChangesAsync(cancellationToken);
            _logger.LogWarning(
                exception,
                "Transient failure on attempt {AttemptCount} for meter command {CommandId}; it will be retried.",
                command.AttemptCount,
                command.Id);
            return MeterCommandDisposition.Retry;
        }
        catch (Exception exception)
        {
            command.Status = MeterCommandStatuses.Failed;
            command.Error = TruncateError(exception.Message);
            command.CompletedAt = DateTime.UtcNow;
            command.UpdatedAt = command.CompletedAt;
            await _context.SaveChangesAsync(cancellationToken);
            _logger.LogError(
                exception,
                "Meter command {CommandId} failed with a non-transient error.",
                command.Id);
            return MeterCommandDisposition.Acknowledge;
        }

        command.Result = result;
        command.Error = null;
        command.Status = MeterCommandStatuses.Succeeded;
        command.CompletedAt = DateTime.UtcNow;
        command.UpdatedAt = command.CompletedAt;
        await _context.SaveChangesAsync(cancellationToken);
        _logger.LogInformation(
            "Meter command {CommandId} for meter {MeterId} succeeded on attempt {AttemptCount}.",
            command.Id,
            command.MeterId,
            command.AttemptCount);
        return MeterCommandDisposition.Acknowledge;
    }

    private async Task<string> ExecuteAsync(MeterCommand command, CancellationToken cancellationToken)
    {
        if (command.Type == MeterCommandTypes.Ping)
        {
            if (ShouldForcePingFailure(command.MeterId))
                throw new SimulatedPingFailureException(command.MeterId);

            return JsonSerializer.Serialize(new
            {
                meterId = command.MeterId,
                reachable = true,
                checkedAt = DateTime.UtcNow
            });
        }

        if (command.Type == MeterCommandTypes.LatestReading)
        {
            var reading = await _context.MeterReadings
                .AsNoTracking()
                .Where(item => item.MeterId == command.MeterId)
                .OrderByDescending(item => item.Timestamp)
                .ThenByDescending(item => item.Id)
                .Select(item => new
                {
                    item.MeterId,
                    item.Timestamp,
                    item.Reading,
                    item.Consumption,
                    item.Granularity
                })
                .FirstOrDefaultAsync(cancellationToken);

            return JsonSerializer.Serialize(new
            {
                meterId = command.MeterId,
                reading
            });
        }

        throw new InvalidOperationException($"Unsupported meter command type '{command.Type}'.");
    }

    private bool ShouldForcePingFailure(string meterId)
    {
        if (bool.TryParse(_configuration["MDMS_WORKER_PING_ALWAYS_FAIL"], out var alwaysFail) &&
            alwaysFail)
        {
            return true;
        }

        var failingMeterIds = _configuration["MDMS_WORKER_PING_FAIL_METER_IDS"];
        return !string.IsNullOrWhiteSpace(failingMeterIds) &&
               failingMeterIds.Split(',', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries)
                   .Contains(meterId, StringComparer.OrdinalIgnoreCase);
    }

    private static bool IsTransient(Exception exception)
    {
        for (Exception? current = exception; current is not null; current = current.InnerException)
        {
            if (current is TimeoutException or IOException or HttpRequestException)
                return true;
            if (current is DbException { IsTransient: true })
                return true;
        }

        return false;
    }

    private static string TruncateError(string error) =>
        error.Length <= MaxErrorLength ? error : error[..MaxErrorLength];

    private sealed class SimulatedPingFailureException(string meterId)
        : IOException($"Simulated ping failure for meter '{meterId}'.");
}
