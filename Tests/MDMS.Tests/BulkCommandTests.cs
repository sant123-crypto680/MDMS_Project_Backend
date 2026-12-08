using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using MDMS_PRoject_Backend.Application.BulkCommands;
using MDMS_PRoject_Backend.Middleware;
using MDMS_PRoject_Backend.Models.DTOs;
using MDMS_PRoject_Backend.Services;

namespace MDMS.Tests;

public sealed class BulkCommandTests
{
    [Fact]
    public async Task ValidRequestCreatesAndPublishesOneCommandPerMeter()
    {
        await using var database = await TestDatabase.CreateAsync();
        await using var context = database.CreateContext();
        var publisher = new RecordingPublisher();
        var service = new BulkCommandService(context, publisher, NullLogger<BulkCommandService>.Instance);

        var summary = await service.CreateAsync(
            TestDatabase.Principal("enterprise", "USR-001"),
            new CreateBulkCommandRequest
            {
                Type = "ping",
                MeterIds = ["MTR-1001", "MTR-1002"]
            },
            CancellationToken.None);

        var commands = await service.GetCommandsAsync(
            TestDatabase.Principal("enterprise", "USR-001"),
            summary.RequestId,
            CancellationToken.None);
        Assert.Equal(2, summary.TotalCommands);
        Assert.Equal(2, summary.StatusCounts["Queued"]);
        Assert.Equal(2, publisher.Messages.Count);
        Assert.Equal(2, commands.Count);
        Assert.All(commands, command => Assert.Equal("Queued", command.Status));
        Assert.All(publisher.Messages, message => Assert.Equal("Ping", message.Type));
    }

    [Fact]
    public async Task BulkValidationRejectsDuplicateMissingAndOutOfZoneMeters()
    {
        await using var database = await TestDatabase.CreateAsync();
        await using var context = database.CreateContext();
        var service = new BulkCommandService(
            context,
            new RecordingPublisher(),
            NullLogger<BulkCommandService>.Instance);
        var request = new CreateBulkCommandRequest
        {
            Type = "Ping",
            MeterIds = ["MTR-1001", "MTR-1001"]
        };

        await Assert.ThrowsAsync<BusinessRuleException>(() =>
            service.CreateAsync(
                TestDatabase.Principal("enterprise", "USR-001"),
                request,
                CancellationToken.None));
        await Assert.ThrowsAsync<BusinessRuleException>(() =>
            service.CreateAsync(
                TestDatabase.Principal("enterprise", "USR-001"),
                new CreateBulkCommandRequest { Type = "Unknown", MeterIds = ["MTR-1001"] },
                CancellationToken.None));
        await Assert.ThrowsAsync<BusinessRuleException>(() =>
            service.CreateAsync(
                TestDatabase.Principal("enterprise", "USR-001"),
                new CreateBulkCommandRequest { Type = "Ping", MeterIds = [] },
                CancellationToken.None));
        await Assert.ThrowsAsync<BusinessRuleException>(() =>
            service.CreateAsync(
                TestDatabase.Principal("enterprise", "USR-001"),
                new CreateBulkCommandRequest { Type = "Ping", MeterIds = ["MTR-MISSING"] },
                CancellationToken.None));
        await Assert.ThrowsAsync<ForbiddenException>(() =>
            service.CreateAsync(
                TestDatabase.Principal("zone_admin", "USR-ZONE", "ZN-001"),
                new CreateBulkCommandRequest { Type = "Ping", MeterIds = ["MTR-1001", "MTR-2001"] },
                CancellationToken.None));

        Assert.Equal(0, await context.BulkCommandRequests.CountAsync());
        Assert.Equal(0, await context.MeterCommands.CountAsync());
    }

    private sealed class RecordingPublisher : IBulkCommandPublisher
    {
        public List<BulkMeterCommandMessage> Messages { get; } = new();

        public Task PublishAsync(BulkMeterCommandMessage message, CancellationToken cancellationToken)
        {
            Messages.Add(message);
            return Task.CompletedTask;
        }
    }
}
