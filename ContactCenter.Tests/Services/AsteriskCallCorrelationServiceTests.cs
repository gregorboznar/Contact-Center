using ContactCenter.Data;
using ContactCenter.Models;
using ContactCenter.Services;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using Xunit;

namespace ContactCenter.Tests.Services;

public sealed class AsteriskCallCorrelationServiceTests
{
    [Fact]
    public async Task ProcessAsync_OutboundDialBegin_PrefersLinkedIdAndAssignsRecording()
    {
        await using var dbContext = CreateDbContext();
        var call = AddCall(dbContext, "Outbound", "069693194", "9069693194");
        var service = CreateService(dbContext);
        var message = Message(
            ("Event", "DialBegin"),
            ("Channel", "PJSIP/2001-00000001"),
            ("CallerIDNum", "2001"),
            ("Exten", "9069693194"),
            ("Uniqueid", "1787084629.37"),
            ("Linkedid", "1787084629.36"));

        var result = await service.ProcessAsync(message, DateTime.UtcNow, CancellationToken.None);

        Assert.Equal(AmiCorrelationResult.Correlated, result);
        Assert.Equal("1787084629.36", call.AsteriskUniqueId);
        Assert.Equal("1787084629.36.wav", call.RecordingFileName);
    }

    [Fact]
    public async Task ProcessAsync_InboundCall_NormalizesInternationalCallerNumber()
    {
        await using var dbContext = CreateDbContext();
        var call = AddCall(dbContext, "Inbound", "+38669693194", "2001", "Ringing");
        var service = CreateService(dbContext);
        var message = Message(
            ("Event", "DialBegin"),
            ("Channel", "PJSIP/TG100-00000002"),
            ("CallerIDNum", "069 693 194"),
            ("Exten", "2001"),
            ("DestChannel", "PJSIP/2001-00000003"),
            ("Uniqueid", "1787084630.10"),
            ("Linkedid", "1787084630.10"));

        var result = await service.ProcessAsync(message, DateTime.UtcNow, CancellationToken.None);

        Assert.Equal(AmiCorrelationResult.Correlated, result);
        Assert.Equal("1787084630.10", call.AsteriskUniqueId);
    }

    [Fact]
    public async Task ProcessAsync_DoesNotMatchSameNumberInWrongDirection()
    {
        await using var dbContext = CreateDbContext();
        var inboundCall = AddCall(dbContext, "Inbound", "069693194", "2001", "Ringing");
        var service = CreateService(dbContext);
        var outboundEvent = Message(
            ("Event", "DialBegin"),
            ("Channel", "PJSIP/2001-00000001"),
            ("CallerIDNum", "2001"),
            ("Exten", "9069693194"),
            ("Linkedid", "1787084629.36"));

        var result = await service.ProcessAsync(
            outboundEvent,
            DateTime.UtcNow,
            CancellationToken.None);

        Assert.Equal(AmiCorrelationResult.Pending, result);
        Assert.Null(inboundCall.AsteriskUniqueId);
    }

    [Fact]
    public async Task ProcessAsync_RetryAfterCallCreation_CorrelatesPendingEvent()
    {
        await using var dbContext = CreateDbContext();
        var service = CreateService(dbContext);
        var observedAt = DateTime.UtcNow;
        var message = Message(
            ("Event", "DialBegin"),
            ("Channel", "PJSIP/2001-00000001"),
            ("CallerIDNum", "2001"),
            ("Exten", "9069693194"),
            ("Linkedid", "1787084629.36"));

        var pending = await service.ProcessAsync(message, observedAt, CancellationToken.None);
        var call = AddCall(dbContext, "Outbound", "069693194", "9069693194");
        var retried = await service.ProcessAsync(message, observedAt, CancellationToken.None);

        Assert.Equal(AmiCorrelationResult.Pending, pending);
        Assert.Equal(AmiCorrelationResult.Correlated, retried);
        Assert.Equal("1787084629.36", call.AsteriskUniqueId);
    }

    [Fact]
    public async Task ProcessAsync_AmbiguousExactMatches_UsesClosestCreationTime()
    {
        await using var dbContext = CreateDbContext();
        var observedAt = DateTime.UtcNow;
        var older = AddCall(dbContext, "Outbound", "069693194", "9069693194");
        older.CreatedAt = observedAt.AddMinutes(-5);
        var closer = AddCall(dbContext, "Outbound", "069693194", "9069693194");
        closer.CreatedAt = observedAt.AddSeconds(-2);
        await dbContext.SaveChangesAsync();
        var service = CreateService(dbContext);
        var message = Message(
            ("Event", "DialBegin"),
            ("Channel", "PJSIP/2001-00000001"),
            ("CallerIDNum", "2001"),
            ("Exten", "9069693194"),
            ("Linkedid", "1787084629.36"));

        await service.ProcessAsync(message, observedAt, CancellationToken.None);

        Assert.Null(older.AsteriskUniqueId);
        Assert.Equal("1787084629.36", closer.AsteriskUniqueId);
    }

    [Fact]
    public async Task ProcessAsync_MixMonitorEvents_SetTimestampsIdempotently()
    {
        await using var dbContext = CreateDbContext();
        var call = AddCall(dbContext, "Outbound", "069693194", "9069693194");
        call.AsteriskUniqueId = "1787084629.36";
        call.RecordingFileName = "1787084629.36.wav";
        await dbContext.SaveChangesAsync();
        var service = CreateService(dbContext);
        var startedAt = DateTime.UtcNow.AddSeconds(-10);
        var repeatedAt = startedAt.AddSeconds(2);
        var endedAt = startedAt.AddSeconds(10);

        await service.ProcessAsync(
            Message(("Event", "MixMonitorStart"), ("Linkedid", "1787084629.36")),
            startedAt,
            CancellationToken.None);
        await service.ProcessAsync(
            Message(("Event", "MixMonitorStart"), ("Linkedid", "1787084629.36")),
            repeatedAt,
            CancellationToken.None);
        await service.ProcessAsync(
            Message(("Event", "MixMonitorStop"), ("Linkedid", "1787084629.36")),
            endedAt,
            CancellationToken.None);

        Assert.Equal(startedAt, call.RecordingStartedAt);
        Assert.Equal(endedAt, call.RecordingEndedAt);
    }

    [Theory]
    [InlineData("+386 69 693 194", "069693194")]
    [InlineData("00386-69-693-194", "069693194")]
    [InlineData("9069693194", "069693194")]
    public void NormalizeExternalPhoneNumber_NormalizesSupportedFormats(
        string input,
        string expected)
    {
        Assert.Equal(
            expected,
            AsteriskCallCorrelationService.NormalizeExternalPhoneNumber(input));
    }

    private static AsteriskCallCorrelationService CreateService(AppDbContext dbContext) =>
        new(
            dbContext,
            new StubContactCenterSettingsService(),
            NullLogger<AsteriskCallCorrelationService>.Instance);

    private sealed class StubContactCenterSettingsService : IContactCenterSettingsService
    {
        private readonly ContactCenterSettings _settings =
            ContactCenterSettingsService.CreateDefaults();

        public Task<ContactCenterSettings> GetAsync(
            CancellationToken cancellationToken = default) =>
            Task.FromResult(new ContactCenterSettings
            {
                Id = _settings.Id,
                SipExtension = _settings.SipExtension,
                DialPrefix = _settings.DialPrefix,
                RecordingRetentionDays = _settings.RecordingRetentionDays,
                TranscriptionEnabled = _settings.TranscriptionEnabled,
                UpdatedAt = _settings.UpdatedAt
            });

        public Task<ContactCenterSettings> UpdateAsync(
            string sipExtension,
            string dialPrefix,
            int recordingRetentionDays,
            bool transcriptionEnabled,
            CancellationToken cancellationToken = default) =>
            throw new NotSupportedException();
    }

    private static AppDbContext CreateDbContext()
    {
        var options = new DbContextOptionsBuilder<AppDbContext>()
            .UseInMemoryDatabase(Guid.NewGuid().ToString())
            .Options;
        return new AppDbContext(options);
    }

    private static Call AddCall(
        AppDbContext dbContext,
        string direction,
        string phoneNumber,
        string dialedNumber,
        string status = "Calling")
    {
        var call = new Call
        {
            AgentExtension = "2001",
            PhoneNumber = phoneNumber,
            DialedNumber = dialedNumber,
            Direction = direction,
            Status = status,
            CreatedAt = DateTime.UtcNow,
            StartedAt = DateTime.UtcNow
        };
        dbContext.Calls.Add(call);
        dbContext.SaveChanges();
        return call;
    }

    private static AmiMessage Message(params (string Name, string Value)[] fields) =>
        new(fields.Select(field =>
            new KeyValuePair<string, string>(field.Name, field.Value)));
}
