using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging.Abstractions;
using MDMS.Worker.Commands;
using MDMS_PRoject_Backend.Application.BulkCommands;
using MDMS_PRoject_Backend.Models;

namespace MDMS.Tests;

public sealed class WorkerDuplicateMessageTests
{
    [Theory]
    [InlineData(MeterCommandStatuses.Succeeded)]
    [InlineData(MeterCommandStatuses.Failed)]
    public async Task CompletedMessageIsAcknowledgedWithoutAnotherAttempt(string completedStatus)
    {
        await using var database = await TestDatabase.CreateAsync();
        await using var context = database.CreateContext();
        context.BulkCommandRequests.Add(new BulkCommandRequest
        {
            Id = "REQ-1",
            Type = MeterCommandTypes.Ping,
            RequestedByUserId = "USR-001"
        });
        context.MeterCommands.Add(new MeterCommand
        {
            Id = "CMD-1",
            RequestId = "REQ-1",
            MeterId = "MTR-1001",
            Type = MeterCommandTypes.Ping,
            Status = completedStatus,
            AttemptCount = 2,
            Result = completedStatus == MeterCommandStatuses.Succeeded ? "reachable" : null,
            Error = completedStatus == MeterCommandStatuses.Failed ? "offline" : null
        });
        await context.SaveChangesAsync();
        var processor = new MeterCommandProcessor(
            context,
            new ConfigurationBuilder().Build(),
            NullLogger<MeterCommandProcessor>.Instance);

        var disposition = await processor.ProcessAsync(
            new BulkMeterCommandMessage("CMD-1", "REQ-1", "MTR-1001", MeterCommandTypes.Ping),
            CancellationToken.None);

        Assert.Equal(MeterCommandDisposition.Acknowledge, disposition);
        var command = await context.MeterCommands.FindAsync("CMD-1");
        Assert.NotNull(command);
        Assert.Equal(completedStatus, command.Status);
        Assert.Equal(2, command.AttemptCount);
    }
}
