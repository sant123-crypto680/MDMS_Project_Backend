namespace MDMS_PRoject_Backend.Application.BulkCommands;

public interface IBulkCommandPublisher
{
    Task PublishAsync(BulkMeterCommandMessage message, CancellationToken cancellationToken);
}

public sealed record BulkMeterCommandMessage(
    string CommandId,
    string RequestId,
    string MeterId,
    string Type);
