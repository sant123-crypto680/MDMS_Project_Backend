using System.Text.Json;
using MDMS_PRoject_Backend.Application.BulkCommands;
using MDMS_PRoject_Backend.Models;
using MDMS.Worker.Commands;
using RabbitMQ.Client;
using RabbitMQ.Client.Events;

namespace MDMS.Worker;

public sealed class Worker : BackgroundService
{
    private static readonly JsonSerializerOptions MessageJsonOptions = new(JsonSerializerDefaults.Web);
    private static readonly TimeSpan ReconnectDelay = TimeSpan.FromSeconds(5);
    private static readonly TimeSpan PersistenceRetryDelay = TimeSpan.FromSeconds(2);
    private static readonly TimeSpan CommandRetryDelay = TimeSpan.FromSeconds(1);
    private const ushort PrefetchCount = 3;

    private readonly IConfiguration _configuration;
    private readonly IServiceScopeFactory _scopeFactory;
    private readonly ILogger<Worker> _logger;

    public Worker(
        IConfiguration configuration,
        IServiceScopeFactory scopeFactory,
        ILogger<Worker> logger)
    {
        _configuration = configuration;
        _scopeFactory = scopeFactory;
        _logger = logger;
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        while (!stoppingToken.IsCancellationRequested)
        {
            try
            {
                await ConnectAndConsumeAsync(stoppingToken);
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
            {
                break;
            }
            catch (Exception exception)
            {
                _logger.LogError(exception, "Meter command Worker connection failed; retrying shortly.");
            }

            if (!stoppingToken.IsCancellationRequested)
            {
                try
                {
                    await Task.Delay(ReconnectDelay, stoppingToken);
                }
                catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
                {
                    break;
                }
            }
        }
    }

    private async Task ConnectAndConsumeAsync(CancellationToken stoppingToken)
    {
        var settings = ReadRabbitMqSettings();
        var factory = new ConnectionFactory
        {
            HostName = settings.Host,
            Port = settings.Port,
            UserName = settings.UserName,
            Password = settings.Password,
            VirtualHost = settings.VirtualHost,
            ConsumerDispatchConcurrency = 1
        };

        await using var connection = await factory.CreateConnectionAsync(
            "MDMS.MeterCommandWorker",
            stoppingToken);
        await using var channel = await connection.CreateChannelAsync(cancellationToken: stoppingToken);

        await channel.ExchangeDeclareAsync(
            exchange: settings.Exchange,
            type: ExchangeType.Direct,
            durable: true,
            autoDelete: false,
            cancellationToken: stoppingToken);
        await channel.QueueDeclareAsync(
            queue: settings.Queue,
            durable: true,
            exclusive: false,
            autoDelete: false,
            cancellationToken: stoppingToken);
        await channel.QueueBindAsync(
            queue: settings.Queue,
            exchange: settings.Exchange,
            routingKey: settings.RoutingKey,
            cancellationToken: stoppingToken);
        await channel.BasicQosAsync(
            prefetchSize: 0,
            prefetchCount: PrefetchCount,
            global: false,
            cancellationToken: stoppingToken);

        var shutdownSignal = new TaskCompletionSource<bool>(
            TaskCreationOptions.RunContinuationsAsynchronously);
        var consumer = new AsyncEventingBasicConsumer(channel);
        consumer.ReceivedAsync += (_, delivery) =>
            HandleDeliverySafelyAsync(channel, delivery, stoppingToken);
        consumer.ShutdownAsync += (_, _) =>
        {
            shutdownSignal.TrySetResult(true);
            return Task.CompletedTask;
        };

        var consumerTag = await channel.BasicConsumeAsync(
            queue: settings.Queue,
            autoAck: false,
            consumer: consumer,
            cancellationToken: stoppingToken);

        _logger.LogInformation(
            "Consuming meter commands from queue {Queue} as {ConsumerTag}.",
            settings.Queue,
            consumerTag);

        await shutdownSignal.Task.WaitAsync(stoppingToken);
        _logger.LogWarning("Meter command consumer channel closed; reconnecting.");
    }

    private async Task HandleDeliveryAsync(
        IChannel channel,
        BasicDeliverEventArgs delivery,
        CancellationToken stoppingToken)
    {
        BulkMeterCommandMessage? message;
        try
        {
            message = JsonSerializer.Deserialize<BulkMeterCommandMessage>(
                delivery.Body.Span,
                MessageJsonOptions);
        }
        catch (JsonException exception)
        {
            _logger.LogWarning(
                exception,
                "Rejecting malformed meter command message {DeliveryTag}.",
                delivery.DeliveryTag);
            await TryRejectAsync(channel, delivery.DeliveryTag);
            return;
        }

        if (!IsValidMessage(message))
        {
            _logger.LogWarning(
                "Rejecting meter command message with missing or unsupported fields {DeliveryTag}.",
                delivery.DeliveryTag);
            await TryRejectAsync(channel, delivery.DeliveryTag);
            return;
        }

        MeterCommandDisposition disposition;
        try
        {
            await using var scope = _scopeFactory.CreateAsyncScope();
            var processor = scope.ServiceProvider.GetRequiredService<MeterCommandProcessor>();
            disposition = await processor.ProcessAsync(message!, stoppingToken);
        }
        catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
        {
            _logger.LogInformation(
                "Stopping while processing delivery {DeliveryTag}; it will be requeued when the channel closes.",
                delivery.DeliveryTag);
            return;
        }
        catch (Exception exception)
        {
            _logger.LogError(
                exception,
                "Could not complete delivery {DeliveryTag}; the message will be requeued.",
                delivery.DeliveryTag);
            await DelayBeforeRequeueAsync(stoppingToken, PersistenceRetryDelay);
            await TryRequeueAsync(channel, delivery.DeliveryTag, stoppingToken);
            return;
        }

        if (stoppingToken.IsCancellationRequested)
            return;

        if (disposition == MeterCommandDisposition.Retry)
        {
            await DelayBeforeRequeueAsync(stoppingToken, CommandRetryDelay);
            await TryRequeueAsync(channel, delivery.DeliveryTag, stoppingToken);
            return;
        }

        if (disposition == MeterCommandDisposition.Reject)
        {
            await TryRejectAsync(channel, delivery.DeliveryTag);
            return;
        }

        try
        {
            await channel.BasicAckAsync(delivery.DeliveryTag, multiple: false, stoppingToken);
        }
        catch (Exception exception)
        {
            _logger.LogError(
                exception,
                "Could not acknowledge delivery {DeliveryTag}; the message will be requeued.",
                delivery.DeliveryTag);
            await DelayBeforeRequeueAsync(stoppingToken, PersistenceRetryDelay);
            await TryRequeueAsync(channel, delivery.DeliveryTag, stoppingToken);
        }
    }

    private async Task HandleDeliverySafelyAsync(
        IChannel channel,
        BasicDeliverEventArgs delivery,
        CancellationToken stoppingToken)
    {
        try
        {
            await HandleDeliveryAsync(channel, delivery, stoppingToken);
        }
        catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
        {
            _logger.LogInformation(
                "Stopping while handling delivery {DeliveryTag}; it will be requeued when the channel closes.",
                delivery.DeliveryTag);
        }
        catch (Exception exception)
        {
            _logger.LogError(
                exception,
                "Unexpected error handling delivery {DeliveryTag}; it will be requeued.",
                delivery.DeliveryTag);
            await DelayBeforeRequeueAsync(stoppingToken, PersistenceRetryDelay);
            await TryRequeueAsync(channel, delivery.DeliveryTag, stoppingToken);
        }
    }

    private async Task TryRejectAsync(IChannel channel, ulong deliveryTag)
    {
        try
        {
            await channel.BasicRejectAsync(deliveryTag, requeue: false);
        }
        catch (Exception exception)
        {
            _logger.LogError(exception, "Could not reject malformed delivery {DeliveryTag}.", deliveryTag);
        }
    }

    private async Task TryRequeueAsync(
        IChannel channel,
        ulong deliveryTag,
        CancellationToken stoppingToken)
    {
        if (stoppingToken.IsCancellationRequested)
            return;

        try
        {
            await channel.BasicNackAsync(
                deliveryTag,
                multiple: false,
                requeue: true,
                cancellationToken: stoppingToken);
        }
        catch (Exception exception)
        {
            _logger.LogError(
                exception,
                "Could not requeue delivery {DeliveryTag}; it will remain unacknowledged until reconnect.",
                deliveryTag);
        }
    }

    private static async Task DelayBeforeRequeueAsync(
        CancellationToken stoppingToken,
        TimeSpan delay)
    {
        try
        {
            await Task.Delay(delay, stoppingToken);
        }
        catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
        {
        }
    }

    private static bool IsValidMessage(BulkMeterCommandMessage? message) =>
        message is not null &&
        !string.IsNullOrWhiteSpace(message.CommandId) &&
        !string.IsNullOrWhiteSpace(message.RequestId) &&
        !string.IsNullOrWhiteSpace(message.MeterId) &&
        (message.Type == MeterCommandTypes.Ping ||
         message.Type == MeterCommandTypes.LatestReading);

    private RabbitMqSettings ReadRabbitMqSettings()
    {
        var host = _configuration["RABBITMQ_HOST"];
        var userName = _configuration["RABBITMQ_USERNAME"];
        var password = _configuration["RABBITMQ_PASSWORD"];
        if (string.IsNullOrWhiteSpace(host) ||
            string.IsNullOrWhiteSpace(userName) ||
            string.IsNullOrWhiteSpace(password))
        {
            throw new InvalidOperationException(
                "RABBITMQ_HOST, RABBITMQ_USERNAME, and RABBITMQ_PASSWORD must be configured.");
        }

        if (!int.TryParse(_configuration["RABBITMQ_PORT"] ?? "5672", out var port) ||
            port is < 1 or > 65535)
        {
            throw new InvalidOperationException("RABBITMQ_PORT must be a valid TCP port.");
        }

        var exchange = _configuration["RABBITMQ_EXCHANGE"] ?? "mdms.meter-commands";
        var queue = _configuration["RABBITMQ_QUEUE"] ?? "mdms.meter-commands";
        var routingKey = _configuration["RABBITMQ_ROUTING_KEY"] ?? "meter.command";
        if (string.IsNullOrWhiteSpace(exchange) ||
            string.IsNullOrWhiteSpace(queue) ||
            string.IsNullOrWhiteSpace(routingKey))
        {
            throw new InvalidOperationException(
                "RABBITMQ_EXCHANGE, RABBITMQ_QUEUE, and RABBITMQ_ROUTING_KEY cannot be empty.");
        }

        return new RabbitMqSettings(
            host,
            port,
            userName,
            password,
            _configuration["RABBITMQ_VIRTUAL_HOST"] ?? "/",
            exchange,
            queue,
            routingKey);
    }

    private sealed record RabbitMqSettings(
        string Host,
        int Port,
        string UserName,
        string Password,
        string VirtualHost,
        string Exchange,
        string Queue,
        string RoutingKey);
}
