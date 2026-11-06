using ContactCenter.Contracts.Calls;
using ContactCenter.Configuration;
using ContactCenter.Controllers;
using ContactCenter.Data;
using ContactCenter.Models;
using ContactCenter.Services;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using Xunit;

namespace ContactCenter.Tests.Controllers;

public sealed class CallsControllerTests
{
    [Fact]
    public async Task StartLog_ValidOutboundNumber_CreatesCallingRecord()
    {
        await using var dbContext = CreateDbContext();
        var controller = CreateController(dbContext);

        var result = await controller.StartLog(
            new StartCallLogRequestDto("069 693-194"),
            CancellationToken.None);

        var created = Assert.IsType<CreatedResult>(result.Result);
        var dto = Assert.IsType<CallDto>(created.Value);
        Assert.Equal("Outbound", dto.Direction);
        Assert.Equal("Calling", dto.Status);
        Assert.Equal("069693194", dto.PhoneNumber);
        Assert.Equal("9069693194", dto.DialedNumber);
        Assert.NotNull(dto.StartedAt);
    }

    [Fact]
    public async Task StartIncomingLog_ValidCaller_CreatesRingingRecord()
    {
        await using var dbContext = CreateDbContext();
        var controller = CreateController(dbContext);

        var result = await controller.StartIncomingLog(
            new StartIncomingCallLogRequestDto("+38669693194"),
            CancellationToken.None);

        var created = Assert.IsType<CreatedResult>(result.Result);
        var dto = Assert.IsType<CallDto>(created.Value);
        Assert.Equal("Inbound", dto.Direction);
        Assert.Equal("Ringing", dto.Status);
        Assert.Equal("+38669693194", dto.PhoneNumber);
        Assert.Equal("2001", dto.DialedNumber);
        Assert.NotNull(dto.RingingAt);
    }

    [Fact]
    public async Task UpdateStatus_ConnectedHoldResumeCompleted_SetsTimestampsOnce()
    {
        await using var dbContext = CreateDbContext();
        var call = AddCall(dbContext, "Ringing");
        var controller = CreateController(dbContext);

        var connected = GetOkDto(await controller.UpdateStatus(
            call.Id,
            new UpdateCallStatusRequestDto("Connected", null),
            CancellationToken.None));
        Assert.NotNull(connected.AnsweredAt);

        var onHold = GetOkDto(await controller.UpdateStatus(
            call.Id,
            new UpdateCallStatusRequestDto("OnHold", null),
            CancellationToken.None));
        Assert.Equal("OnHold", onHold.Status);

        var resumed = GetOkDto(await controller.UpdateStatus(
            call.Id,
            new UpdateCallStatusRequestDto("Connected", null),
            CancellationToken.None));
        Assert.Equal(connected.AnsweredAt, resumed.AnsweredAt);

        var completed = GetOkDto(await controller.UpdateStatus(
            call.Id,
            new UpdateCallStatusRequestDto("Completed", null),
            CancellationToken.None));
        Assert.NotNull(completed.EndedAt);

        var repeated = GetOkDto(await controller.UpdateStatus(
            call.Id,
            new UpdateCallStatusRequestDto("Completed", null),
            CancellationToken.None));
        Assert.Equal(completed.EndedAt, repeated.EndedAt);
    }

    [Theory]
    [InlineData("Busy")]
    [InlineData("Declined")]
    [InlineData("Failed")]
    public async Task UpdateStatus_Calling_AllowsExpectedTerminalStatus(string status)
    {
        await using var dbContext = CreateDbContext();
        var call = AddCall(dbContext, "Calling");
        var controller = CreateController(dbContext);

        var dto = GetOkDto(await controller.UpdateStatus(
            call.Id,
            new UpdateCallStatusRequestDto(status, "provider cause"),
            CancellationToken.None));

        Assert.Equal(status, dto.Status);
        Assert.NotNull(dto.EndedAt);
    }

    [Fact]
    public async Task UpdateStatus_InvalidTransition_ReturnsConflict()
    {
        await using var dbContext = CreateDbContext();
        var call = AddCall(dbContext, "Completed");
        var controller = CreateController(dbContext);

        var result = await controller.UpdateStatus(
            call.Id,
            new UpdateCallStatusRequestDto("Connected", null),
            CancellationToken.None);

        Assert.IsType<ConflictObjectResult>(result.Result);
    }

    [Fact]
    public async Task SaveWrapUp_ConnectedCall_RequiresDispositionAndPersistsNotes()
    {
        await using var dbContext = CreateDbContext();
        var call = AddCall(dbContext, "Connected", answeredAt: DateTime.UtcNow.AddSeconds(-12));
        var controller = CreateController(dbContext);

        var result = await controller.SaveWrapUp(
            call.Id,
            new SaveCallWrapUpRequestDto("Callback requested", " Call tomorrow "),
            CancellationToken.None);

        var dto = GetOkDto(result);
        Assert.Equal("Completed", dto.Status);
        Assert.Equal("Callback requested", dto.Disposition);
        Assert.Equal("Call tomorrow", dto.Notes);
        Assert.NotNull(dto.EndedAt);
        Assert.True(dto.TalkDurationSeconds >= 12);
    }

    [Fact]
    public async Task SaveWrapUp_InvalidDispositionAndLongNotes_ReturnsValidationProblem()
    {
        await using var dbContext = CreateDbContext();
        var call = AddCall(dbContext, "Connected", answeredAt: DateTime.UtcNow);
        var controller = CreateController(dbContext);

        var result = await controller.SaveWrapUp(
            call.Id,
            new SaveCallWrapUpRequestDto("Unknown disposition", new string('x', 4001)),
            CancellationToken.None);

        Assert.IsType<ObjectResult>(result.Result);
        Assert.False(controller.ModelState.IsValid);
    }

    [Fact]
    public async Task GetCalls_ReturnsCalculatedTalkDuration()
    {
        await using var dbContext = CreateDbContext();
        var answeredAt = DateTime.UtcNow.AddSeconds(-65);
        AddCall(dbContext, "Completed", answeredAt, answeredAt.AddSeconds(65));
        var controller = CreateController(dbContext);

        var result = await controller.GetCalls(CancellationToken.None);
        var ok = Assert.IsType<OkObjectResult>(result.Result);
        var calls = Assert.IsAssignableFrom<IReadOnlyList<CallDto>>(ok.Value);

        Assert.Equal(65, Assert.Single(calls).TalkDurationSeconds);
    }

    [Fact]
    public async Task GetCalls_RecordingFieldsExposeOnlySafeBasename()
    {
        await using var dbContext = CreateDbContext();
        var call = AddCall(dbContext, "Completed");
        call.RecordingFileName = "1787084629.36.wav";
        call.RecordingStartedAt = DateTime.UtcNow.AddMinutes(-1);
        call.RecordingEndedAt = DateTime.UtcNow;
        await dbContext.SaveChangesAsync();
        var controller = CreateController(dbContext);

        var result = await controller.GetCalls(CancellationToken.None);
        var ok = Assert.IsType<OkObjectResult>(result.Result);
        var dto = Assert.Single(Assert.IsAssignableFrom<IReadOnlyList<CallDto>>(ok.Value));

        Assert.True(dto.HasRecording);
        Assert.Equal("1787084629.36.wav", dto.RecordingFileName);
        Assert.NotNull(dto.RecordingStartedAt);
        Assert.NotNull(dto.RecordingEndedAt);
    }

    [Fact]
    public async Task GetCalls_UnsafeRecordingName_IsNotExposed()
    {
        await using var dbContext = CreateDbContext();
        var call = AddCall(dbContext, "Completed");
        call.RecordingFileName = "../secret.wav";
        await dbContext.SaveChangesAsync();
        var controller = CreateController(dbContext);

        var result = await controller.GetCalls(CancellationToken.None);
        var ok = Assert.IsType<OkObjectResult>(result.Result);
        var dto = Assert.Single(Assert.IsAssignableFrom<IReadOnlyList<CallDto>>(ok.Value));

        Assert.False(dto.HasRecording);
        Assert.Null(dto.RecordingFileName);
    }

    [Fact]
    public async Task GetCalls_IncludesTranscription()
    {
        await using var dbContext = CreateDbContext();
        var call = AddCall(dbContext, "Completed");
        dbContext.CallTranscriptions.Add(new CallTranscription
        {
            CallId = call.Id,
            Status = CallTranscriptionStatuses.Completed,
            Text = "Test transcript",
            Provider = ParakeetTranscriptionProvider.Name,
            AttemptCount = 1
        });
        await dbContext.SaveChangesAsync();
        var controller = CreateController(dbContext);

        var result = await controller.GetCalls(CancellationToken.None);
        var ok = Assert.IsType<OkObjectResult>(result.Result);
        var dto = Assert.Single(Assert.IsAssignableFrom<IReadOnlyList<CallDto>>(ok.Value));

        Assert.NotNull(dto.Transcription);
        Assert.Equal(CallTranscriptionStatuses.Completed, dto.Transcription.Status);
        Assert.Equal("Test transcript", dto.Transcription.Text);
    }

    [Fact]
    public async Task GetTranscription_MissingTranscription_ReturnsNotFound()
    {
        await using var dbContext = CreateDbContext();
        var call = AddCall(dbContext, "Completed");
        var controller = CreateController(dbContext);

        var result = await controller.GetTranscription(call.Id, CancellationToken.None);

        Assert.IsType<NotFoundObjectResult>(result.Result);
    }

    [Fact]
    public async Task QueueTranscription_Disabled_ReturnsServiceUnavailable()
    {
        await using var dbContext = CreateDbContext();
        var call = AddCall(dbContext, "Completed");
        var controller = CreateController(dbContext);

        var result = await controller.QueueTranscription(
            call.Id,
            TranscriptionOptions(enabled: false),
            CancellationToken.None);

        var unavailable = Assert.IsType<ObjectResult>(result.Result);
        Assert.Equal(StatusCodes.Status503ServiceUnavailable, unavailable.StatusCode);
    }

    [Fact]
    public async Task QueueTranscription_RecordingNotFinalized_ReturnsConflict()
    {
        await using var dbContext = CreateDbContext();
        var call = AddCall(dbContext, "Completed");
        var controller = CreateController(dbContext, transcriptionEnabled: true);

        var result = await controller.QueueTranscription(
            call.Id,
            TranscriptionOptions(enabled: true),
            CancellationToken.None);

        Assert.IsType<ConflictObjectResult>(result.Result);
    }

    [Fact]
    public async Task QueueTranscription_Missing_CreatesPendingTranscription()
    {
        await using var dbContext = CreateDbContext();
        var call = AddCall(dbContext, "Completed");
        call.RecordingFileName = "call.wav";
        call.RecordingEndedAt = DateTime.UtcNow;
        await dbContext.SaveChangesAsync();
        var controller = CreateController(dbContext, transcriptionEnabled: true);

        var result = await controller.QueueTranscription(
            call.Id,
            TranscriptionOptions(enabled: true),
            CancellationToken.None);

        var accepted = Assert.IsType<AcceptedResult>(result.Result);
        var dto = Assert.IsType<CallTranscriptionDto>(accepted.Value);
        Assert.Equal(CallTranscriptionStatuses.Pending, dto.Status);
        Assert.Equal(0, dto.AttemptCount);
        Assert.Equal(1, await dbContext.CallTranscriptions.CountAsync());
    }

    [Fact]
    public async Task QueueTranscription_Failed_ResetsForRetryWithoutIncrementingAttempt()
    {
        await using var dbContext = CreateDbContext();
        var call = AddCall(dbContext, "Completed");
        call.RecordingFileName = "call.wav";
        call.RecordingEndedAt = DateTime.UtcNow;
        call.Transcription = new CallTranscription
        {
            CallId = call.Id,
            Status = CallTranscriptionStatuses.Failed,
            Provider = ParakeetTranscriptionProvider.Name,
            AttemptCount = 2,
            ErrorMessage = "Previous failure",
            StartedAt = DateTime.UtcNow.AddMinutes(-2),
            CompletedAt = DateTime.UtcNow.AddMinutes(-1)
        };
        dbContext.CallTranscriptions.Add(call.Transcription);
        await dbContext.SaveChangesAsync();
        var controller = CreateController(dbContext, transcriptionEnabled: true);

        var result = await controller.QueueTranscription(
            call.Id,
            TranscriptionOptions(enabled: true),
            CancellationToken.None);

        var accepted = Assert.IsType<AcceptedResult>(result.Result);
        var dto = Assert.IsType<CallTranscriptionDto>(accepted.Value);
        Assert.Equal(CallTranscriptionStatuses.Pending, dto.Status);
        Assert.Equal(2, dto.AttemptCount);
        Assert.Null(dto.ErrorMessage);
        Assert.Null(dto.StartedAt);
        Assert.Null(dto.CompletedAt);
    }

    [Fact]
    public async Task QueueTranscription_AlreadyPending_ReturnsExistingWithoutDuplicate()
    {
        await using var dbContext = CreateDbContext();
        var call = AddCall(dbContext, "Completed");
        call.RecordingFileName = "call.wav";
        call.RecordingEndedAt = DateTime.UtcNow;
        call.Transcription = new CallTranscription
        {
            CallId = call.Id,
            Status = CallTranscriptionStatuses.Pending,
            Provider = ParakeetTranscriptionProvider.Name
        };
        dbContext.CallTranscriptions.Add(call.Transcription);
        await dbContext.SaveChangesAsync();
        var controller = CreateController(dbContext, transcriptionEnabled: true);

        var result = await controller.QueueTranscription(
            call.Id,
            TranscriptionOptions(enabled: true),
            CancellationToken.None);

        Assert.IsType<OkObjectResult>(result.Result);
        Assert.Equal(1, await dbContext.CallTranscriptions.CountAsync());
    }

    [Fact]
    public async Task GetRecording_NullFileName_ReturnsNotFound()
    {
        await using var dbContext = CreateDbContext();
        var call = AddCall(dbContext, "Completed");
        var controller = CreateController(dbContext);

        var result = await controller.GetRecording(
            call.Id,
            new StubRecordingFileService(new RecordingFileResult(
                RecordingFileStatus.InvalidFileName)),
            NullLogger<CallsController>.Instance,
            CancellationToken.None);

        Assert.IsType<NotFoundObjectResult>(result);
    }

    [Fact]
    public async Task GetRecording_ExistingFile_ReturnsRangeEnabledWavStream()
    {
        await using var dbContext = CreateDbContext();
        var call = AddCall(dbContext, "Completed");
        call.RecordingFileName = "1787084629.36.wav";
        await dbContext.SaveChangesAsync();
        var controller = CreateController(dbContext);
        var stream = new MemoryStream([1, 2, 3]);

        var result = await controller.GetRecording(
            call.Id,
            new StubRecordingFileService(new RecordingFileResult(
                RecordingFileStatus.Found,
                stream)),
            NullLogger<CallsController>.Instance,
            CancellationToken.None);

        var file = Assert.IsType<FileStreamResult>(result);
        Assert.Equal("audio/wav", file.ContentType);
        Assert.True(file.EnableRangeProcessing);
        Assert.Same(stream, file.FileStream);
        await stream.DisposeAsync();
    }

    private static CallsController CreateController(
        AppDbContext dbContext,
        bool transcriptionEnabled = false) =>
        new(dbContext, new StubContactCenterSettingsService(transcriptionEnabled));

    private static AppDbContext CreateDbContext()
    {
        var options = new DbContextOptionsBuilder<AppDbContext>()
            .UseInMemoryDatabase(Guid.NewGuid().ToString())
            .Options;
        return new AppDbContext(options);
    }

    private sealed class StubContactCenterSettingsService(bool transcriptionEnabled = false)
        : IContactCenterSettingsService
    {
        private ContactCenterSettings _settings =
            ContactCenterSettingsService.CreateDefaults(transcriptionEnabled);

        public Task<ContactCenterSettings> GetAsync(
            CancellationToken cancellationToken = default) =>
            Task.FromResult(Clone(_settings));

        public Task<ContactCenterSettings> UpdateAsync(
            string sipExtension,
            string dialPrefix,
            int recordingRetentionDays,
            bool transcriptionEnabled,
            CancellationToken cancellationToken = default)
        {
            _settings = new ContactCenterSettings
            {
                Id = ContactCenterSettingsService.SingletonId,
                SipExtension = sipExtension,
                DialPrefix = dialPrefix,
                RecordingRetentionDays = recordingRetentionDays,
                TranscriptionEnabled = transcriptionEnabled,
                UpdatedAt = DateTime.UtcNow
            };

            return Task.FromResult(Clone(_settings));
        }

        private static ContactCenterSettings Clone(ContactCenterSettings settings) =>
            new()
            {
                Id = settings.Id,
                SipExtension = settings.SipExtension,
                DialPrefix = settings.DialPrefix,
                RecordingRetentionDays = settings.RecordingRetentionDays,
                TranscriptionEnabled = settings.TranscriptionEnabled,
                UpdatedAt = settings.UpdatedAt
            };
    }

    private static Call AddCall(
        AppDbContext dbContext,
        string status,
        DateTime? answeredAt = null,
        DateTime? endedAt = null)
    {
        var call = new Call
        {
            AgentExtension = "2001",
            PhoneNumber = "069693194",
            DialedNumber = "9069693194",
            Direction = "Outbound",
            Status = status,
            CreatedAt = DateTime.UtcNow.AddMinutes(-1),
            StartedAt = DateTime.UtcNow.AddMinutes(-1),
            AnsweredAt = answeredAt,
            EndedAt = endedAt
        };

        dbContext.Calls.Add(call);
        dbContext.SaveChanges();
        return call;
    }

    private static CallDto GetOkDto(ActionResult<CallDto> result)
    {
        var ok = Assert.IsType<OkObjectResult>(result.Result);
        return Assert.IsType<CallDto>(ok.Value);
    }

    private static IOptions<TranscriptionOptions> TranscriptionOptions(bool enabled) =>
        Options.Create(new TranscriptionOptions { Enabled = enabled });

    private sealed class StubRecordingFileService(RecordingFileResult result)
        : ICallRecordingFileService
    {
        public RecordingFileResult OpenRead(string? recordingFileName) => result;
    }
}
