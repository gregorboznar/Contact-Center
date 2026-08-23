using ContactCenter.Configuration;
using ContactCenter.Data;
using ContactCenter.Models;
using ContactCenter.Services;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using Xunit;

namespace ContactCenter.Tests.Services;

public sealed class CallTranscriptionWorkerTests : IDisposable
{
    private readonly ServiceProvider _serviceProvider;
    private readonly CallTranscriptionWorker _worker;

    public CallTranscriptionWorkerTests()
    {
        var services = new ServiceCollection();
        var databaseName = Guid.NewGuid().ToString();
        services.AddDbContext<AppDbContext>(options =>
            options.UseInMemoryDatabase(databaseName));
        _serviceProvider = services.BuildServiceProvider();
        _worker = new CallTranscriptionWorker(
            Options.Create(new TranscriptionOptions
            {
                Enabled = true,
                TimeoutMinutes = 1
            }),
            _serviceProvider.GetRequiredService<IServiceScopeFactory>(),
            new StubTranscriptionService(),
            NullLogger<CallTranscriptionWorker>.Instance);
    }

    [Fact]
    public async Task QueueOldestMissingAsync_QueuesOldestEligibleCallOnly()
    {
        var older = CreateCall(DateTime.UtcNow.AddMinutes(-10));
        var newer = CreateCall(DateTime.UtcNow.AddMinutes(-5));

        await using (var scope = _serviceProvider.CreateAsyncScope())
        {
            var dbContext = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            dbContext.Calls.AddRange(newer, older);
            await dbContext.SaveChangesAsync();
        }

        await _worker.QueueOldestMissingAsync(CancellationToken.None);

        await using var verificationScope = _serviceProvider.CreateAsyncScope();
        var verificationContext = verificationScope.ServiceProvider.GetRequiredService<AppDbContext>();
        var transcription = Assert.Single(await verificationContext.CallTranscriptions.ToListAsync());
        Assert.Equal(older.Id, transcription.CallId);
        Assert.Equal(CallTranscriptionStatuses.Pending, transcription.Status);
    }

    [Fact]
    public async Task TryClaimNextAsync_ClaimsOldestAndIncrementsAttempt()
    {
        var older = CreateCall(DateTime.UtcNow.AddMinutes(-10));
        var newer = CreateCall(DateTime.UtcNow.AddMinutes(-5));
        older.Transcription = PendingTranscription(older.Id);
        newer.Transcription = PendingTranscription(newer.Id);

        await using (var scope = _serviceProvider.CreateAsyncScope())
        {
            var dbContext = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            dbContext.Calls.AddRange(newer, older);
            await dbContext.SaveChangesAsync();
        }

        var claimed = await _worker.TryClaimNextAsync(CancellationToken.None);

        Assert.NotNull(claimed);
        Assert.Equal(older.Id, claimed.CallId);
        Assert.Equal(1, claimed.AttemptCount);

        await using var verificationScope = _serviceProvider.CreateAsyncScope();
        var verificationContext = verificationScope.ServiceProvider.GetRequiredService<AppDbContext>();
        var entity = await verificationContext.CallTranscriptions.SingleAsync(
            candidate => candidate.CallId == older.Id);
        Assert.Equal(CallTranscriptionStatuses.Processing, entity.Status);
        Assert.Equal(1, entity.AttemptCount);
        Assert.NotNull(entity.StartedAt);
    }

    [Fact]
    public async Task MarkStaleProcessingFailedAsync_FailsOnlyExpiredWork()
    {
        var staleCall = CreateCall(DateTime.UtcNow.AddMinutes(-10));
        var activeCall = CreateCall(DateTime.UtcNow.AddMinutes(-5));
        staleCall.Transcription = ProcessingTranscription(
            staleCall.Id,
            DateTime.UtcNow.AddMinutes(-2));
        activeCall.Transcription = ProcessingTranscription(
            activeCall.Id,
            DateTime.UtcNow);

        await using (var scope = _serviceProvider.CreateAsyncScope())
        {
            var dbContext = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            dbContext.Calls.AddRange(staleCall, activeCall);
            await dbContext.SaveChangesAsync();
        }

        await _worker.MarkStaleProcessingFailedAsync(CancellationToken.None);

        await using var verificationScope = _serviceProvider.CreateAsyncScope();
        var verificationContext = verificationScope.ServiceProvider.GetRequiredService<AppDbContext>();
        var stale = await verificationContext.CallTranscriptions.SingleAsync(
            candidate => candidate.CallId == staleCall.Id);
        var active = await verificationContext.CallTranscriptions.SingleAsync(
            candidate => candidate.CallId == activeCall.Id);
        Assert.Equal(CallTranscriptionStatuses.Failed, stale.Status);
        Assert.NotNull(stale.CompletedAt);
        Assert.Equal(CallTranscriptionStatuses.Processing, active.Status);
    }

    private static Call CreateCall(DateTime recordingEndedAt) => new()
    {
        AgentExtension = "2001",
        PhoneNumber = "069693194",
        DialedNumber = "9069693194",
        Direction = "Outbound",
        Status = "Completed",
        CreatedAt = recordingEndedAt.AddMinutes(-1),
        RecordingFileName = $"{Guid.NewGuid():N}.wav",
        RecordingEndedAt = recordingEndedAt
    };

    private static CallTranscription PendingTranscription(Guid callId) => new()
    {
        CallId = callId,
        Status = CallTranscriptionStatuses.Pending,
        Provider = ParakeetTranscriptionProvider.Name
    };

    private static CallTranscription ProcessingTranscription(
        Guid callId,
        DateTime startedAt) => new()
    {
        CallId = callId,
        Status = CallTranscriptionStatuses.Processing,
        Provider = ParakeetTranscriptionProvider.Name,
        AttemptCount = 1,
        StartedAt = startedAt
    };

    public void Dispose()
    {
        _serviceProvider.Dispose();
        GC.SuppressFinalize(this);
    }

    private sealed class StubTranscriptionService : IParakeetTranscriptionService
    {
        public Task<ParakeetTranscriptionResult> TranscribeAsync(
            string recordingFileName,
            CancellationToken cancellationToken) =>
            Task.FromResult(new ParakeetTranscriptionResult(
                ParakeetTranscriptionOutcome.Completed,
                "Transcript"));
    }
}
