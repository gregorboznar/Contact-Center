using System.Net.Sockets;
using System.Text;
using ContactCenter.Configuration;
using ContactCenter.Data;
using ContactCenter.Models;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

namespace ContactCenter.Services;

public sealed class YeastarSmsListenerService(
    IOptions<YeastarOptions> options,
    IServiceScopeFactory scopeFactory,
    ILogger<YeastarSmsListenerService> logger)
    : BackgroundService, IYeastarSmsCommandSender
{
    private const string EndEventMarker = "--END SMS EVENT--";
    private static readonly TimeSpan ReconnectDelay = TimeSpan.FromSeconds(5);
    private readonly YeastarOptions _options = options.Value;
    private readonly SemaphoreSlim _writerLock = new(1, 1);
    private StreamWriter? _writer;
    private volatile bool _isConnected;

    public bool IsConnected => _isConnected;

    public async Task<YeastarSmsCommandResult> SendAsync(
        int gsmPort,
        string phoneNumber,
        string message,
        string providerMessageId,
        CancellationToken cancellationToken)
    {
        var command = YeastarSmsCommandFormatter.Build(
            gsmPort,
            phoneNumber,
            message,
            providerMessageId);

        await _writerLock.WaitAsync(cancellationToken);

        try
        {
            if (!_isConnected || _writer is null)
            {
                throw new IOException("TG100 SMS TCP API is not connected and authenticated.");
            }

            await _writer.WriteAsync(command.AsMemory(), cancellationToken);
            await _writer.FlushAsync(cancellationToken);
        }
        finally
        {
            _writerLock.Release();
        }

        logger.LogInformation(
            "Submitted SMS command to TG100. ProviderMessageId: {ProviderMessageId}, PhoneNumber: {PhoneNumber}, GsmPort: {GsmPort}, MessageLength: {MessageLength}",
            providerMessageId,
            phoneNumber,
            gsmPort,
            message.Length);

        return new YeastarSmsCommandResult("TG100 TCP smscommand submitted; awaiting UpdateSMSSend event.");
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        while (!stoppingToken.IsCancellationRequested)
        {
            try
            {
                ValidateConfiguration();
                await ListenAsync(stoppingToken);
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
            {
                break;
            }
            catch (Exception exception)
            {
                logger.LogError(
                    "TG100 SMS TCP listener disconnected. Exception: {ExceptionType}, Message: {ExceptionMessage}",
                    exception.GetType().Name,
                    RedactSensitiveValues(exception.Message));
            }

            if (!stoppingToken.IsCancellationRequested)
            {
                logger.LogInformation(
                    "TG100 SMS TCP listener will reconnect in {ReconnectSeconds} seconds.",
                    ReconnectDelay.TotalSeconds);
                await Task.Delay(ReconnectDelay, stoppingToken);
            }
        }
    }

    private async Task ListenAsync(CancellationToken stoppingToken)
    {
        using var client = new TcpClient();

        logger.LogInformation(
            "Connecting to TG100 SMS TCP API. Host: {Host}, Port: {Port}",
            _options.Host,
            _options.SmsTcpApiPort);

        await client.ConnectAsync(
            _options.Host.Trim(),
            _options.SmsTcpApiPort,
            stoppingToken);

        await using var stream = client.GetStream();
        using var reader = new StreamReader(
            stream,
            new UTF8Encoding(encoderShouldEmitUTF8Identifier: false),
            detectEncodingFromByteOrderMarks: true,
            leaveOpen: true);
        await using var writer = new StreamWriter(
            stream,
            new UTF8Encoding(encoderShouldEmitUTF8Identifier: false),
            leaveOpen: true)
        {
            AutoFlush = true,
            NewLine = "\r\n"
        };

        await SetWriterAsync(writer, stoppingToken);

        try
        {
            var loginRequest =
                $"Action: Login\r\nUsername: {_options.SmsApiUsername}\r\n" +
                $"Secret: {_options.SmsApiPassword}\r\n\r\n";

            await writer.WriteAsync(loginRequest.AsMemory(), stoppingToken);
            await writer.FlushAsync(stoppingToken);

            logger.LogInformation("TG100 SMS TCP connection established and login sent.");

            var eventLines = new List<string>();
            string? eventName = null;

            while (!stoppingToken.IsCancellationRequested)
            {
                var line = await reader.ReadLineAsync(stoppingToken);

                if (line is null)
                {
                    throw new IOException("TG100 closed the SMS TCP connection.");
                }

                if (line.StartsWith("Response: Error", StringComparison.OrdinalIgnoreCase))
                {
                    throw new InvalidOperationException("TG100 rejected the SMS TCP API login or command.");
                }

                if (line.StartsWith("Response: Success", StringComparison.OrdinalIgnoreCase))
                {
                    _isConnected = true;
                    logger.LogInformation("TG100 accepted the SMS TCP API login.");
                    continue;
                }

                if (line.StartsWith("Event:", StringComparison.OrdinalIgnoreCase))
                {
                    eventLines.Clear();
                    eventName = line[(line.IndexOf(':') + 1)..].Trim();

                    if (IsSupportedEvent(eventName))
                    {
                        eventLines.Add(line);
                    }

                    continue;
                }

                if (!IsSupportedEvent(eventName))
                {
                    continue;
                }

                eventLines.Add(line);

                if (!line.Equals(EndEventMarker, StringComparison.Ordinal))
                {
                    continue;
                }

                var rawProviderEvent = string.Join("\r\n", eventLines);

                if (eventName!.Equals("ReceivedSMS", StringComparison.OrdinalIgnoreCase))
                {
                    await SaveReceivedSmsAsync(rawProviderEvent, stoppingToken);
                }
                else
                {
                    await ApplySmsStatusEventAsync(rawProviderEvent, stoppingToken);
                }

                eventLines.Clear();
                eventName = null;
            }
        }
        finally
        {
            await ClearWriterAsync(writer);
        }
    }

    private static bool IsSupportedEvent(string? eventName) =>
        eventName is not null &&
        (eventName.Equals("ReceivedSMS", StringComparison.OrdinalIgnoreCase) ||
         eventName.Equals("UpdateSMSSend", StringComparison.OrdinalIgnoreCase));

    private async Task SaveReceivedSmsAsync(
        string rawProviderEvent,
        CancellationToken cancellationToken)
    {
        if (!YeastarReceivedSmsParser.TryParse(
                rawProviderEvent,
                out var parsedMessage,
                out var missingField) ||
            parsedMessage is null)
        {
            logger.LogWarning(
                "Ignoring TG100 ReceivedSMS event because {MissingField} is missing.",
                missingField ?? "a required field");
            return;
        }

        using var scope = scopeFactory.CreateScope();
        var dbContext = scope.ServiceProvider.GetRequiredService<AppDbContext>();

        var alreadySaved = await dbContext.InboundSmsMessages.AnyAsync(
            sms => sms.ExternalMessageId == parsedMessage.ExternalMessageId &&
                   sms.Sender == parsedMessage.Sender &&
                   sms.ReceivedAt == parsedMessage.ReceivedAt &&
                   sms.Index == parsedMessage.Index,
            cancellationToken);

        if (alreadySaved)
        {
            logger.LogInformation(
                "Skipping duplicate TG100 inbound SMS. External ID: {ExternalMessageId}, Part: {Index}/{Total}",
                parsedMessage.ExternalMessageId,
                parsedMessage.Index,
                parsedMessage.Total);
            return;
        }

        var inboundSms = new InboundSmsMessage
        {
            ExternalMessageId = parsedMessage.ExternalMessageId,
            GsmPort = parsedMessage.GsmPort,
            Sender = parsedMessage.Sender,
            Content = parsedMessage.Content,
            RawContent = parsedMessage.RawContent,
            SmsCenter = parsedMessage.SmsCenter,
            ReceivedAt = parsedMessage.ReceivedAt,
            Index = parsedMessage.Index,
            Total = parsedMessage.Total,
            RawProviderEvent = parsedMessage.RawProviderEvent,
            CreatedAt = DateTime.UtcNow,
            IsRead = false
        };

        dbContext.InboundSmsMessages.Add(inboundSms);
        await dbContext.SaveChangesAsync(cancellationToken);

        logger.LogInformation(
            "Saved inbound SMS. Sender: {Sender}, Port: {Port}, ExternalId: {ExternalId}",
            parsedMessage.Sender,
            parsedMessage.GsmPort,
            parsedMessage.ExternalMessageId);

        if (parsedMessage.Total > 1)
        {
            // TODO: Merge multipart SMS parts by ExternalMessageId + Sender +
            // ReceivedAt in Index order after all Total parts have arrived.
        }
    }

    private async Task ApplySmsStatusEventAsync(
        string rawProviderEvent,
        CancellationToken cancellationToken)
    {
        if (!YeastarSmsStatusEventParser.TryParse(
                rawProviderEvent,
                out var statusEvent,
                out var invalidField) ||
            statusEvent is null)
        {
            logger.LogWarning(
                "Ignoring malformed TG100 UpdateSMSSend event. Invalid or missing field: {InvalidField}",
                invalidField ?? "unknown");
            return;
        }

        using var scope = scopeFactory.CreateScope();
        var dbContext = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var sms = await dbContext.SmsMessages.SingleOrDefaultAsync(
            message => message.ProviderMessageId == statusEvent.ProviderMessageId,
            cancellationToken);

        if (sms is null)
        {
            logger.LogWarning(
                "TG100 UpdateSMSSend did not match an SMS. ProviderMessageId: {ProviderMessageId}, Status: {Status}",
                statusEvent.ProviderMessageId,
                statusEvent.WasSent ? 1 : 0);
            return;
        }

        var finalStatus = statusEvent.WasSent ? "Sent" : "Failed";

        if (sms.FinalStatusAt is not null)
        {
            if (sms.Status.Equals(finalStatus, StringComparison.OrdinalIgnoreCase))
            {
                logger.LogInformation(
                    "Ignoring duplicate TG100 final SMS status. SmsMessageId: {SmsMessageId}, ProviderMessageId: {ProviderMessageId}, Status: {Status}",
                    sms.Id,
                    statusEvent.ProviderMessageId,
                    finalStatus);
            }
            else
            {
                logger.LogWarning(
                    "Ignoring conflicting TG100 final SMS status. SmsMessageId: {SmsMessageId}, ProviderMessageId: {ProviderMessageId}, CurrentStatus: {CurrentStatus}, ReceivedStatus: {ReceivedStatus}",
                    sms.Id,
                    statusEvent.ProviderMessageId,
                    sms.Status,
                    finalStatus);
            }

            return;
        }

        var finalStatusAt = DateTime.UtcNow;
        sms.Status = finalStatus;
        sms.SentToGatewayAt ??= finalStatusAt;
        sms.FinalStatusAt = finalStatusAt;
        sms.SentAt = statusEvent.WasSent ? finalStatusAt : null;
        sms.ErrorMessage = statusEvent.WasSent
            ? null
            : "TG100 reported SMS send failure";
        sms.ProviderResponse = AppendProviderResponse(
            sms.ProviderResponse,
            statusEvent.RawProviderEvent);

        await dbContext.SaveChangesAsync(cancellationToken);

        logger.LogInformation(
            "TG100 UpdateSMSSend matched and final status updated. SmsMessageId: {SmsMessageId}, ProviderMessageId: {ProviderMessageId}, PhoneNumber: {PhoneNumber}, GsmPort: {GsmPort}, Status: {Status}",
            sms.Id,
            statusEvent.ProviderMessageId,
            sms.PhoneNumber,
            sms.GsmPort,
            finalStatus);
    }

    private async Task SetWriterAsync(
        StreamWriter writer,
        CancellationToken cancellationToken)
    {
        await _writerLock.WaitAsync(cancellationToken);

        try
        {
            _writer = writer;
            _isConnected = false;
        }
        finally
        {
            _writerLock.Release();
        }
    }

    private async Task ClearWriterAsync(StreamWriter writer)
    {
        await _writerLock.WaitAsync();

        try
        {
            if (ReferenceEquals(_writer, writer))
            {
                _isConnected = false;
                _writer = null;
            }
        }
        finally
        {
            _writerLock.Release();
        }
    }

    private static string AppendProviderResponse(string? current, string rawEvent) =>
        string.IsNullOrWhiteSpace(current)
            ? rawEvent
            : $"{current}\r\n\r\n{rawEvent}";

    private void ValidateConfiguration()
    {
        if (string.IsNullOrWhiteSpace(_options.Host) ||
            string.IsNullOrWhiteSpace(_options.SmsApiUsername) ||
            string.IsNullOrWhiteSpace(_options.SmsApiPassword) ||
            _options.SmsTcpApiPort <= 0)
        {
            throw new InvalidOperationException(
                "Yeastar SMS TCP API configuration is incomplete.");
        }

        if (_options.SmsApiUsername.IndexOfAny(['\r', '\n']) >= 0 ||
            _options.SmsApiPassword.IndexOfAny(['\r', '\n']) >= 0)
        {
            throw new InvalidOperationException(
                "Yeastar SMS TCP API credentials contain invalid characters.");
        }
    }

    private string RedactSensitiveValues(string message)
    {
        if (string.IsNullOrEmpty(_options.SmsApiPassword))
        {
            return message;
        }

        return message.Replace(
            _options.SmsApiPassword,
            "[redacted]",
            StringComparison.Ordinal);
    }
}
