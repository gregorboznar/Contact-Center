using System.Collections.Concurrent;
using System.Net.Sockets;
using System.Text;
using ContactCenter.Configuration;
using Microsoft.Extensions.Options;

namespace ContactCenter.Services;

public sealed class AsteriskAmiEventListenerService(
    IOptions<PbxOptions> options,
    IServiceScopeFactory scopeFactory,
    ILogger<AsteriskAmiEventListenerService> logger) : BackgroundService
{
    private static readonly TimeSpan ReconnectDelay = TimeSpan.FromSeconds(5);
    private static readonly TimeSpan RetryDelay = TimeSpan.FromSeconds(1);
    private static readonly TimeSpan PendingLifetime = TimeSpan.FromSeconds(45);

    private readonly PbxOptions _options = options.Value;
    private readonly ConcurrentDictionary<string, PendingEvent> _pendingEvents = new();

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        if (string.IsNullOrWhiteSpace(_options.AmiUsername) ||
            string.IsNullOrWhiteSpace(_options.AmiPassword))
        {
            logger.LogWarning("Asterisk AMI event listener is disabled because AMI credentials are not configured.");
            return;
        }

        var retryTask = RetryPendingEventsAsync(stoppingToken);

        while (!stoppingToken.IsCancellationRequested)
        {
            try
            {
                await ListenAsync(stoppingToken);
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
            {
                break;
            }
            catch (Exception ex)
            {
                logger.LogWarning(
                    ex,
                    "Asterisk AMI event listener disconnected. Reconnecting in {ReconnectSeconds} seconds.",
                    ReconnectDelay.TotalSeconds);
            }

            await Task.Delay(ReconnectDelay, stoppingToken);
        }

        await retryTask;
    }

    private async Task ListenAsync(CancellationToken cancellationToken)
    {
        using var client = new TcpClient();
        await client.ConnectAsync(_options.AmiHost, _options.AmiPort, cancellationToken);

        await using var stream = client.GetStream();
        using var reader = new StreamReader(
            stream,
            Encoding.ASCII,
            detectEncodingFromByteOrderMarks: false,
            bufferSize: 4096,
            leaveOpen: true);
        await using var writer = new StreamWriter(
            stream,
            Encoding.ASCII,
            bufferSize: 1024,
            leaveOpen: true)
        {
            NewLine = "\r\n",
            AutoFlush = true
        };

        var banner = await reader.ReadLineAsync(cancellationToken);

        if (banner is null || !banner.StartsWith("Asterisk Call Manager/", StringComparison.OrdinalIgnoreCase))
        {
            throw new IOException("Asterisk AMI did not return a valid banner.");
        }

        await SendLoginAsync(writer, cancellationToken);
        var loginResponse = await AmiMessage.ReadAsync(reader, cancellationToken);

        if (!string.Equals(loginResponse?["Response"], "Success", StringComparison.OrdinalIgnoreCase))
        {
            throw new InvalidOperationException("Asterisk AMI rejected the event-listener login.");
        }

        logger.LogInformation(
            "Asterisk AMI event listener connected. Host: {AmiHost}, Port: {AmiPort}",
            _options.AmiHost,
            _options.AmiPort);

        while (!cancellationToken.IsCancellationRequested)
        {
            var message = await AmiMessage.ReadAsync(reader, cancellationToken)
                ?? throw new IOException("Asterisk AMI closed the event stream.");

            await ProcessEventAsync(message, DateTime.UtcNow, cancellationToken);
        }
    }

    private async Task ProcessEventAsync(
        AmiMessage message,
        DateTime observedAt,
        CancellationToken cancellationToken)
    {
        await using var scope = scopeFactory.CreateAsyncScope();
        var correlationService = scope.ServiceProvider
            .GetRequiredService<AsteriskCallCorrelationService>();
        var result = await correlationService.ProcessAsync(message, observedAt, cancellationToken);

        if (result != AmiCorrelationResult.Pending)
        {
            return;
        }

        var asteriskId = AsteriskCallCorrelationService.GetPreferredAsteriskId(message);

        if (asteriskId is null || message.EventName is null)
        {
            return;
        }

        _pendingEvents[$"{message.EventName}:{asteriskId}"] =
            new PendingEvent(message, observedAt, DateTime.UtcNow + PendingLifetime);
    }

    private async Task RetryPendingEventsAsync(CancellationToken cancellationToken)
    {
        using var timer = new PeriodicTimer(RetryDelay);

        while (await timer.WaitForNextTickAsync(cancellationToken))
        {
            foreach (var item in _pendingEvents.ToArray())
            {
                if (item.Value.ExpiresAt <= DateTime.UtcNow)
                {
                    if (_pendingEvents.TryRemove(item.Key, out _))
                    {
                        logger.LogWarning(
                            "AMI call correlation expired without a matching active call. Event: {EventName}, AsteriskId: {AsteriskId}",
                            item.Value.Message.EventName,
                            AsteriskCallCorrelationService.GetPreferredAsteriskId(item.Value.Message));
                    }

                    continue;
                }

                await using var scope = scopeFactory.CreateAsyncScope();
                var correlationService = scope.ServiceProvider
                    .GetRequiredService<AsteriskCallCorrelationService>();
                try
                {
                    var result = await correlationService.ProcessAsync(
                        item.Value.Message,
                        item.Value.ObservedAt,
                        cancellationToken,
                        logPending: false);

                    if (result != AmiCorrelationResult.Pending)
                    {
                        _pendingEvents.TryRemove(item.Key, out _);
                    }
                }
                catch (Exception ex) when (ex is not OperationCanceledException)
                {
                    logger.LogWarning(
                        ex,
                        "Failed to retry an AMI correlation event; it will remain pending. Event: {EventName}, AsteriskId: {AsteriskId}",
                        item.Value.Message.EventName,
                        AsteriskCallCorrelationService.GetPreferredAsteriskId(item.Value.Message));
                }
            }
        }
    }

    private async Task SendLoginAsync(StreamWriter writer, CancellationToken cancellationToken)
    {
        await writer.WriteLineAsync("Action: Login");
        await writer.WriteLineAsync($"Username: {_options.AmiUsername}");
        await writer.WriteLineAsync($"Secret: {_options.AmiPassword}");
        await writer.WriteLineAsync("Events: on");
        await writer.WriteLineAsync();
        await writer.FlushAsync(cancellationToken);
    }

    private sealed record PendingEvent(
        AmiMessage Message,
        DateTime ObservedAt,
        DateTime ExpiresAt);
}
