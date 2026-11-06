using ContactCenter.Configuration;
using ContactCenter.Data;
using ContactCenter.Models;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

namespace ContactCenter.Services;

public sealed class CallTranscriptionWorker(
    IOptions<TranscriptionOptions> options,
    IServiceScopeFactory scopeFactory,
    IParakeetTranscriptionService transcriptionService,
    ILogger<CallTranscriptionWorker> logger) : BackgroundService
{
    private readonly TranscriptionOptions _options = options.Value;

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        if (!ContactCenterSettingsService.IsTranscriptionInfrastructureConfigured(_options))
        {
            logger.LogInformation(
                "Call transcription worker is disabled because transcription paths are not configured.");
            return;
        }

        logger.LogInformation(
            "Call transcription worker started. PollIntervalSeconds: {PollIntervalSeconds}, TimeoutMinutes: {TimeoutMinutes}, Provider: {Provider}",
            _options.PollIntervalSeconds,
            _options.TimeoutMinutes,
            ParakeetTranscriptionProvider.Name);

        while (!stoppingToken.IsCancellationRequested)
        {
            try
            {
                var settingsEnabled = await IsTranscriptionEnabledAsync(stoppingToken);

                if (settingsEnabled)
                {
                    await MarkStaleProcessingFailedAsync(stoppingToken);
                    await QueueOldestMissingAsync(stoppingToken);

                    var claimed = await TryClaimNextAsync(stoppingToken);

                    if (claimed is not null)
                    {
                        await ProcessClaimedAsync(claimed, stoppingToken);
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
                    "Unexpected error in the call transcription worker. ExceptionType: {ExceptionType}, Message: {ExceptionMessage}",
                    exception.GetType().Name,
                    exception.Message);
            }

            await Task.Delay(
                TimeSpan.FromSeconds(Math.Max(1, _options.PollIntervalSeconds)),
                stoppingToken);
        }
    }

    private async Task<bool> IsTranscriptionEnabledAsync(CancellationToken cancellationToken)
    {
        using var scope = scopeFactory.CreateScope();
        var settingsService = scope.ServiceProvider
            .GetRequiredService<IContactCenterSettingsService>();
        var settings = await settingsService.GetAsync(cancellationToken);
        return settings.TranscriptionEnabled;
    }

    internal async Task QueueOldestMissingAsync(CancellationToken cancellationToken)
    {
        using var scope = scopeFactory.CreateScope();
        var dbContext = scope.ServiceProvider.GetRequiredService<AppDbContext>();

        var call = await dbContext.Calls
            .Where(candidate =>
                candidate.RecordingFileName != null &&
                candidate.RecordingEndedAt != null &&
                candidate.Transcription == null)
            .OrderBy(candidate => candidate.RecordingEndedAt)
            .ThenBy(candidate => candidate.CreatedAt)
            .FirstOrDefaultAsync(cancellationToken);

        if (call is null)
        {
            return;
        }

        dbContext.CallTranscriptions.Add(new CallTranscription
        {
            CallId = call.Id,
            Status = CallTranscriptionStatuses.Pending,
            Provider = ParakeetTranscriptionProvider.Name,
            CreatedAt = DateTime.UtcNow
        });

        try
        {
            await dbContext.SaveChangesAsync(cancellationToken);
            logger.LogInformation(
                "Queued call recording for transcription. CallId: {CallId}, RecordingEndedAt: {RecordingEndedAt}",
                call.Id,
                call.RecordingEndedAt);
        }
        catch (DbUpdateException exception)
        {
            logger.LogDebug(
                exception,
                "Call transcription was queued concurrently. CallId: {CallId}",
                call.Id);
        }
    }

    internal async Task<ClaimedTranscription?> TryClaimNextAsync(
        CancellationToken cancellationToken)
    {
        using var scope = scopeFactory.CreateScope();
        var dbContext = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        await using var transaction = dbContext.Database.IsRelational()
            ? await dbContext.Database.BeginTransactionAsync(cancellationToken)
            : null;

        var transcription = dbContext.Database.IsRelational()
            ? await dbContext.CallTranscriptions
                .FromSqlRaw("""
                    SELECT t.*
                    FROM "CallTranscriptions" AS t
                    INNER JOIN "Calls" AS c ON c."Id" = t."CallId"
                    WHERE t."Status" = 'Pending'
                    ORDER BY c."RecordingEndedAt", c."CreatedAt"
                    FOR UPDATE OF t SKIP LOCKED
                    LIMIT 1
                    """)
                .SingleOrDefaultAsync(cancellationToken)
            : await dbContext.CallTranscriptions
                .Include(candidate => candidate.Call)
                .Where(candidate => candidate.Status == CallTranscriptionStatuses.Pending)
                .OrderBy(candidate => candidate.Call.RecordingEndedAt)
                .ThenBy(candidate => candidate.Call.CreatedAt)
                .FirstOrDefaultAsync(cancellationToken);

        if (transcription is null)
        {
            if (transaction is not null)
            {
                await transaction.RollbackAsync(cancellationToken);
            }

            return null;
        }

        var recordingFileName = await dbContext.Calls
            .Where(call => call.Id == transcription.CallId)
            .Select(call => call.RecordingFileName)
            .SingleAsync(cancellationToken);

        var now = DateTime.UtcNow;
        transcription.Status = CallTranscriptionStatuses.Processing;
        transcription.AttemptCount++;
        transcription.StartedAt = now;
        transcription.CompletedAt = null;
        transcription.Text = null;
        transcription.ErrorMessage = null;

        await dbContext.SaveChangesAsync(cancellationToken);
        if (transaction is not null)
        {
            await transaction.CommitAsync(cancellationToken);
        }

        logger.LogInformation(
            "Claimed call transcription. TranscriptionId: {TranscriptionId}, CallId: {CallId}, Attempt: {Attempt}",
            transcription.Id,
            transcription.CallId,
            transcription.AttemptCount);

        return new ClaimedTranscription(
            transcription.Id,
            transcription.CallId,
            recordingFileName!,
            transcription.AttemptCount);
    }

    private async Task ProcessClaimedAsync(
        ClaimedTranscription claimed,
        CancellationToken cancellationToken)
    {
        ParakeetTranscriptionResult result;

        try
        {
            result = await transcriptionService.TranscribeAsync(
                claimed.RecordingFileName,
                cancellationToken);
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            await MarkInterruptedAsync(claimed);
            throw;
        }
        catch (Exception exception)
        {
            logger.LogError(
                exception,
                "Unhandled transcription failure. TranscriptionId: {TranscriptionId}, CallId: {CallId}, Attempt: {Attempt}",
                claimed.Id,
                claimed.CallId,
                claimed.AttemptCount);
            result = new ParakeetTranscriptionResult(
                ParakeetTranscriptionOutcome.Failed,
                ErrorMessage: "An unexpected transcription error occurred.");
        }

        using var scope = scopeFactory.CreateScope();
        var dbContext = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var transcription = await dbContext.CallTranscriptions
            .SingleOrDefaultAsync(candidate => candidate.Id == claimed.Id, cancellationToken);

        if (transcription is null ||
            transcription.Status != CallTranscriptionStatuses.Processing)
        {
            logger.LogWarning(
                "Claimed transcription no longer has Processing status. TranscriptionId: {TranscriptionId}, CallId: {CallId}",
                claimed.Id,
                claimed.CallId);
            return;
        }

        transcription.CompletedAt = DateTime.UtcNow;

        switch (result.Outcome)
        {
            case ParakeetTranscriptionOutcome.Completed:
                transcription.Status = CallTranscriptionStatuses.Completed;
                transcription.Text = result.Text;
                transcription.ErrorMessage = null;
                break;
            case ParakeetTranscriptionOutcome.NoAudio:
                transcription.Status = CallTranscriptionStatuses.NoAudio;
                transcription.Text = null;
                transcription.ErrorMessage = null;
                break;
            default:
                transcription.Status = CallTranscriptionStatuses.Failed;
                transcription.Text = null;
                transcription.ErrorMessage = result.ErrorMessage ?? "Transcription failed.";
                break;
        }

        await dbContext.SaveChangesAsync(cancellationToken);

        logger.LogInformation(
            "Call transcription finished. TranscriptionId: {TranscriptionId}, CallId: {CallId}, Attempt: {Attempt}, Status: {Status}",
            claimed.Id,
            claimed.CallId,
            claimed.AttemptCount,
            transcription.Status);
    }

    internal async Task MarkStaleProcessingFailedAsync(CancellationToken cancellationToken)
    {
        using var scope = scopeFactory.CreateScope();
        var dbContext = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var now = DateTime.UtcNow;
        var cutoff = now.AddMinutes(-Math.Max(1, _options.TimeoutMinutes));

        var staleQuery = dbContext.CallTranscriptions
            .Where(transcription =>
                transcription.Status == CallTranscriptionStatuses.Processing &&
                (transcription.StartedAt == null || transcription.StartedAt < cutoff));

        int count;

        if (dbContext.Database.IsRelational())
        {
            count = await staleQuery.ExecuteUpdateAsync(
                setters => setters
                    .SetProperty(
                        transcription => transcription.Status,
                        CallTranscriptionStatuses.Failed)
                    .SetProperty(
                        transcription => transcription.ErrorMessage,
                        "Transcription was interrupted or exceeded its processing timeout.")
                    .SetProperty(transcription => transcription.CompletedAt, now),
                cancellationToken);
        }
        else
        {
            var stale = await staleQuery.ToListAsync(cancellationToken);

            foreach (var transcription in stale)
            {
                transcription.Status = CallTranscriptionStatuses.Failed;
                transcription.ErrorMessage =
                    "Transcription was interrupted or exceeded its processing timeout.";
                transcription.CompletedAt = now;
            }

            count = stale.Count;
            await dbContext.SaveChangesAsync(cancellationToken);
        }

        if (count > 0)
        {
            logger.LogWarning(
                "Marked {Count} stale call transcription(s) as Failed.",
                count);
        }
    }

    private async Task MarkInterruptedAsync(ClaimedTranscription claimed)
    {
        try
        {
            using var scope = scopeFactory.CreateScope();
            var dbContext = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            using var saveTimeout = new CancellationTokenSource(TimeSpan.FromSeconds(5));

            await dbContext.CallTranscriptions
                .Where(transcription =>
                    transcription.Id == claimed.Id &&
                    transcription.Status == CallTranscriptionStatuses.Processing)
                .ExecuteUpdateAsync(
                    setters => setters
                        .SetProperty(
                            transcription => transcription.Status,
                            CallTranscriptionStatuses.Failed)
                        .SetProperty(
                            transcription => transcription.ErrorMessage,
                            "Transcription was interrupted while the application was stopping.")
                        .SetProperty(transcription => transcription.CompletedAt, DateTime.UtcNow),
                    saveTimeout.Token);
        }
        catch (Exception exception)
        {
            logger.LogWarning(
                exception,
                "Could not mark interrupted transcription as Failed. TranscriptionId: {TranscriptionId}, CallId: {CallId}",
                claimed.Id,
                claimed.CallId);
        }
    }

    internal sealed record ClaimedTranscription(
        Guid Id,
        Guid CallId,
        string RecordingFileName,
        int AttemptCount);
}
