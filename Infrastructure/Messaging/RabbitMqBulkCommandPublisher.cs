using System.Text.Json;
using MDMS_PRoject_Backend.Application.BulkCommands;
using RabbitMQ.Client;

namespace MDMS_PRoject_Backend.Infrastructure.Messaging;

public sealed class RabbitMqBulkCommandPublisher : IBulkCommandPublisher, IAsyncDisposable
{
    private static readonly JsonSerializerOptions MessageJsonOptions = new(JsonSerializerDefaults.Web);

    private readonly IConfiguration _configuration;
    private readonly SemaphoreSlim _connectionLock = new(1, 1);
    private IConnection? _connection;

    public RabbitMqBulkCommandPublisher(IConfiguration configuration)
    {
        _configuration = configuration;
    }

    public async Task PublishAsync(BulkMeterCommandMessage message, CancellationToken cancellationToken)
    {
        var settings = ReadSettings();
        var connection = await GetConnectionAsync(settings, cancellationToken);
        await using var channel = await connection.CreateChannelAsync(
            new CreateChannelOptions(
                publisherConfirmationsEnabled: true,
                publisherConfirmationTrackingEnabled: true),
            cancellationToken);

        await channel.ExchangeDeclareAsync(
            exchange: settings.Exchange,
            type: ExchangeType.Direct,
            durable: true,
            autoDelete: false,
            cancellationToken: cancellationToken);
        await channel.QueueDeclareAsync(
            queue: settings.Queue,
            durable: true,
            exclusive: false,
            autoDelete: false,
            cancellationToken: cancellationToken);
        await channel.QueueBindAsync(
            queue: settings.Queue,
            exchange: settings.Exchange,
            routingKey: settings.RoutingKey,
            cancellationToken: cancellationToken);

        var body = JsonSerializer.SerializeToUtf8Bytes(message, MessageJsonOptions);
        var properties = new BasicProperties
        {
            ContentType = "application/json",
            DeliveryMode = DeliveryModes.Persistent
        };

        await channel.BasicPublishAsync(
            exchange: settings.Exchange,
            routingKey: settings.RoutingKey,
            mandatory: true,
            basicProperties: properties,
            body: body,
            cancellationToken: cancellationToken);
    }

    private async Task<IConnection> GetConnectionAsync(RabbitMqSettings settings, CancellationToken cancellationToken)
    {
        if (_connection is { IsOpen: true } openConnection)
            return openConnection;

        await _connectionLock.WaitAsync(cancellationToken);
        try
        {
            if (_connection is { IsOpen: true } currentConnection)
                return currentConnection;

            if (_connection is not null)
            {
                await _connection.DisposeAsync();
                _connection = null;
            }

            var factory = new ConnectionFactory
            {
                HostName = settings.Host,
                Port = settings.Port,
                UserName = settings.UserName,
                Password = settings.Password,
                VirtualHost = settings.VirtualHost
            };
            _connection = await factory.CreateConnectionAsync("MDMS.BulkCommandPublisher", cancellationToken);
            return _connection;
        }
        finally
        {
            _connectionLock.Release();
        }
    }

    private RabbitMqSettings ReadSettings()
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

        var portValue = _configuration["RABBITMQ_PORT"];
        if (!int.TryParse(portValue ?? "5672", out var port) || port is < 1 or > 65535)
            throw new InvalidOperationException("RABBITMQ_PORT must be a valid TCP port.");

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

    public async ValueTask DisposeAsync()
    {
        if (_connection is not null)
            await _connection.DisposeAsync();
        _connectionLock.Dispose();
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
