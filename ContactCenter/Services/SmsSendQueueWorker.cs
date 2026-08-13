using ContactCenter.Configuration;
using ContactCenter.Data;
using ContactCenter.Models;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

namespace ContactCenter.Services;

public sealed class SmsSendQueueWorker(
    IOptions<YeastarOptions> options,
    IServiceScopeFactory scopeFactory,
    IYeastarSmsCommandSender commandSender,
    ILogger<SmsSendQueueWorker> logger) : BackgroundService
{
    private static readonly TimeSpan PollInterval = TimeSpan.FromSeconds(1);
    private static readonly TimeSpan CleanupInterval = TimeSpan.FromSeconds(30);
    private static readonly TimeSpan HealthLogInterval = TimeSpan.FromSeconds(10);
    private static readonly TimeSpan DisconnectedLogInterval = TimeSpan.FromSeconds(60);
    private static readonly TimeSpan StaleSendingTimeout = TimeSpan.FromMinutes(2);
    private readonly YeastarOptions _options = options.Value;
    private DateTime _nextCleanupAt = DateTime.MinValue;
    private DateTime _nextActiveLogAt = DateTime.MinValue;
    private DateTime _nextDisconnectedLogAt = DateTime.MinValue;
    private bool? _wasCommandSenderConnected;

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        logger.LogInformation(
            "SmsSendQueueWorker started. QueueEnabled={QueueEnabled}, SendMode={SendMode}, SmsPort={SmsPort}, IntervalSeconds={IntervalSeconds}, FinalTimeoutSeconds={FinalTimeoutSeconds}",
            _options.SmsQueueEnabled,
            _options.SmsSendMode,
            _options.SmsPort,
            _options.SmsSendIntervalSeconds,
            _options.SmsFinalStatusTimeoutSeconds);

        if (!_options.SmsQueueEnabled)
        {
            logger.LogInformation("TG100 SMS send queue is disabled.");
            return;
        }

        if (!_options.SmsSendMode.Equals("TcpWithStatus", StringComparison.OrdinalIgnoreCase))
        {
            logger.LogError(
                "Unsupported TG100 SMS send mode {SmsSendMode}; the queue will not start.",
                _options.SmsSendMode);
            return;
        }

        while (!stoppingToken.IsCancellationRequested)
        {
            try
            {
                var now = DateTime.UtcNow;

                if (now >= _nextCleanupAt)
                {
                    await MarkTimedOutMessagesUnknownAsync(now, stoppingToken);
                    _nextCleanupAt = now.Add(CleanupInterval);
                }

                if (!commandSender.IsConnected)
                {
                    var justDisconnected = _wasCommandSenderConnected is not false;

                    if (justDisconnected || now >= _nextDisconnectedLogAt)
                    {
                        logger.LogWarning(
                            "SMS queue waiting because TG100 command sender is disconnected. If running locally, make sure VPN is connected because TG100 host 10.9.0.10 is private.");
                        _nextDisconnectedLogAt = now.Add(DisconnectedLogInterval);
                    }

                    _wasCommandSenderConnected = false;
                }
                else
                {
                    if (_wasCommandSenderConnected is false)
                    {
                        logger.LogInformation(
                            "TG100 command sender connected again. SMS queue processing will resume.");
                    }

                    _wasCommandSenderConnected = true;
                    var logQueueHealth = now >= _nextActiveLogAt;

                    if (logQueueHealth)
                    {
                        logger.LogDebug(
                            "SMS queue active. CommandSenderConnected=true.");
                        _nextActiveLogAt = now.Add(HealthLogInterval);
                    }

                    var claimedMessage = await TryClaimNextAsync(
                        now,
                        logQueueHealth,
                        stoppingToken);

                    if (claimedMessage is not null)
                    {
                        await SendClaimedMessageAsync(claimedMessage, stoppingToken);
                    }
                }
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
            {
                break;
            }
            catch (Exception exception)
            {
                logger.LogError(
                    exception,
                    "Unexpected error in the TG100 SMS send queue. Exception: {ExceptionType}, Message: {ExceptionMessage}",
                    exception.GetType().Name,
                    exception.Message);
            }

            await Task.Delay(PollInterval, stoppingToken);
        }
    }

    private async Task<ClaimedSms?> TryClaimNextAsync(
        DateTime now,
        bool logQueueHealth,
        CancellationToken cancellationToken)
    {
        using var scope = scopeFactory.CreateScope();
        var dbContext = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        await using var transaction = await dbContext.Database.BeginTransactionAsync(cancellationToken);

        if (logQueueHealth)
        {
            var pendingCountAllPorts = await dbContext.SmsMessages.CountAsync(
                message => message.Status == "Pending",
                cancellationToken);
            var pendingCountConfiguredPort = await dbContext.SmsMessages.CountAsync(
                message =>
                    message.Status == "Pending" &&
                    message.GsmPort == _options.SmsPort,
                cancellationToken);

            logger.LogDebug(
                "SMS queue diagnostics. ConfiguredSmsPort={ConfiguredSmsPort}, PendingCountAllPorts={PendingCountAllPorts}, PendingCountConfiguredPort={PendingCountConfiguredPort}",
                _options.SmsPort,
                pendingCountAllPorts,
                pendingCountConfiguredPort);
        }

        var sms = await dbContext.SmsMessages
            .FromSqlInterpolated($$"""
                SELECT *
                FROM "SmsMessages"
                WHERE "Status" = 'Pending'
                  AND "GsmPort" = {{_options.SmsPort}}
                ORDER BY "CreatedAt"
                FOR UPDATE SKIP LOCKED
                LIMIT 1
                """)
            .SingleOrDefaultAsync(cancellationToken);

        if (sms is null)
        {
            if (logQueueHealth)
            {
                logger.LogDebug(
                    "No Pending SMS exists for configured GsmPort={ConfiguredSmsPort}.",
                    _options.SmsPort);
            }

            await transaction.RollbackAsync(cancellationToken);
            return null;
        }

        var lastAttemptAt = await dbContext.SmsMessages
            .Where(candidate =>
                candidate.GsmPort == sms.GsmPort &&
                candidate.SendingStartedAt != null)
            .MaxAsync(candidate => candidate.SendingStartedAt, cancellationToken);

        var sendInterval = TimeSpan.FromSeconds(Math.Max(1, _options.SmsSendIntervalSeconds));

        if (lastAttemptAt is not null && lastAttemptAt.Value.Add(sendInterval) > now)
        {
            await transaction.RollbackAsync(cancellationToken);
            return null;
        }

        sms.Status = "Sending";
        sms.ProviderMessageId = $"sms-{sms.Id:N}";
        sms.SendingStartedAt = now;
        sms.ErrorMessage = null;

        await dbContext.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);

        logger.LogInformation(
            "Queued SMS claimed. SmsMessageId: {SmsMessageId}, ProviderMessageId: {ProviderMessageId}, PhoneNumber: {PhoneNumber}, GsmPort: {GsmPort}",
            sms.Id,
            sms.ProviderMessageId,
            sms.PhoneNumber,
            sms.GsmPort);

        return new ClaimedSms(
            sms.Id,
            sms.ProviderMessageId,
            sms.GsmPort,
            sms.PhoneNumber,
            sms.Message);
    }

    private async Task SendClaimedMessageAsync(
        ClaimedSms sms,
        CancellationToken cancellationToken)
    {
        try
        {
            var result = await commandSender.SendAsync(
                sms.GsmPort,
                sms.PhoneNumber,
                sms.Message,
                sms.ProviderMessageId,
                cancellationToken);
            var sentToGatewayAt = DateTime.UtcNow;

            using var scope = scopeFactory.CreateScope();
            var dbContext = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            var rowsUpdated = await dbContext.SmsMessages
                .Where(message => message.Id == sms.Id && message.Status == "Sending")
                .ExecuteUpdateAsync(
                    setters => setters
                        .SetProperty(message => message.Status, "Queued")
                        .SetProperty(message => message.SentToGatewayAt, sentToGatewayAt)
                        .SetProperty(message => message.ProviderResponse, result.ProviderResponse)
                        .SetProperty(message => message.ErrorMessage, (string?)null),
                    cancellationToken);

            if (rowsUpdated > 0)
            {
                logger.LogInformation(
                    "SMS sent to TG100 and queued waiting final status. SmsMessageId: {SmsMessageId}, ProviderMessageId: {ProviderMessageId}, PhoneNumber: {PhoneNumber}, GsmPort: {GsmPort}",
                    sms.Id,
                    sms.ProviderMessageId,
                    sms.PhoneNumber,
                    sms.GsmPort);
            }
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            throw;
        }
        catch (Exception exception)
        {
            var finalStatusAt = DateTime.UtcNow;
            var safeError = $"{exception.GetType().Name}: {exception.Message}";

            using var scope = scopeFactory.CreateScope();
            var dbContext = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            await dbContext.SmsMessages
                .Where(message => message.Id == sms.Id && message.Status == "Sending")
                .ExecuteUpdateAsync(
                    setters => setters
                        .SetProperty(message => message.Status, "Failed")
                        .SetProperty(message => message.FinalStatusAt, finalStatusAt)
                        .SetProperty(message => message.ErrorMessage, safeError),
                    CancellationToken.None);

            logger.LogError(
                exception,
                "TG100 SMS send failed. SmsMessageId: {SmsMessageId}, ProviderMessageId: {ProviderMessageId}, PhoneNumber: {PhoneNumber}, GsmPort: {GsmPort}, Exception: {ExceptionType}, Message: {ExceptionMessage}",
                sms.Id,
                sms.ProviderMessageId,
                sms.PhoneNumber,
                sms.GsmPort,
                exception.GetType().Name,
                exception.Message);
        }
    }

    private async Task MarkTimedOutMessagesUnknownAsync(
        DateTime now,
        CancellationToken cancellationToken)
    {
        using var scope = scopeFactory.CreateScope();
        var dbContext = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var finalStatusCutoff = now.AddSeconds(-Math.Max(1, _options.SmsFinalStatusTimeoutSeconds));
        var staleSendingCutoff = now.Subtract(StaleSendingTimeout);

        var queuedCount = await dbContext.SmsMessages
            .Where(message =>
                message.Status == "Queued" &&
                message.FinalStatusAt == null &&
                message.SentToGatewayAt != null &&
                message.SentToGatewayAt < finalStatusCutoff)
            .ExecuteUpdateAsync(
                setters => setters
                    .SetProperty(message => message.Status, "Unknown")
                    .SetProperty(
                        message => message.ErrorMessage,
                        "No final TG100 UpdateSMSSend event received within the configured timeout."),
                cancellationToken);

        var sendingCount = await dbContext.SmsMessages
            .Where(message =>
                message.Status == "Sending" &&
                message.FinalStatusAt == null &&
                message.SendingStartedAt != null &&
                message.SendingStartedAt < staleSendingCutoff)
            .ExecuteUpdateAsync(
                setters => setters
                    .SetProperty(message => message.Status, "Unknown")
                    .SetProperty(
                        message => message.ErrorMessage,
                        "SMS worker was interrupted while sending; delivery status is unknown to avoid a duplicate retry."),
                cancellationToken);

        if (queuedCount > 0 || sendingCount > 0)
        {
            logger.LogWarning(
                "SMS timed out to Unknown. QueuedTimedOut: {QueuedTimedOut}, StaleSending: {StaleSending}",
                queuedCount,
                sendingCount);
        }
    }

    private sealed record ClaimedSms(
        Guid Id,
        string ProviderMessageId,
        int GsmPort,
        string PhoneNumber,
        string Message);
}
