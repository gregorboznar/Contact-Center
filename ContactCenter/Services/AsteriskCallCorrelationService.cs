using ContactCenter.Data;
using ContactCenter.Models;
using Microsoft.EntityFrameworkCore;

namespace ContactCenter.Services;

public enum AmiCorrelationResult
{
    Ignored,
    Pending,
    Correlated
}

public sealed class AsteriskCallCorrelationService(
    AppDbContext dbContext,
    IContactCenterSettingsService settingsService,
    ILogger<AsteriskCallCorrelationService> logger)
{
    private static readonly string[] OutboundPhoneFields =
    [
        "Exten",
        "DialString",
        "DestCallerIDNum",
        "DestConnectedLineNum",
        "DestExten"
    ];

    private static readonly string[] InboundPhoneFields =
        ["CallerIDNum", "ConnectedLineNum"];

    public async Task<AmiCorrelationResult> ProcessAsync(
        AmiMessage message,
        DateTime observedAt,
        CancellationToken cancellationToken,
        bool logPending = true)
    {
        var eventName = message.EventName;

        if (eventName is null ||
            eventName is not ("DialBegin" or "MixMonitorStart" or "MixMonitorStop" or "Hangup"))
        {
            return AmiCorrelationResult.Ignored;
        }

        var settings = await settingsService.GetAsync(cancellationToken);
        var agentExtension = settings.SipExtension;

        var asteriskId = GetPreferredAsteriskId(message);

        if (!IsSafeAsteriskId(asteriskId))
        {
            logger.LogWarning(
                "Ignoring AMI {EventName} because its linked/unique identifier is missing or unsafe.",
                eventName);
            return AmiCorrelationResult.Ignored;
        }

        var existingCall = await dbContext.Calls.SingleOrDefaultAsync(
            call => call.AsteriskUniqueId == asteriskId,
            cancellationToken);

        if (existingCall is not null)
        {
            await ApplyEventAsync(existingCall, message, observedAt, cancellationToken);
            return AmiCorrelationResult.Correlated;
        }

        var candidateDirections = GetCandidateDirections(message, agentExtension);

        if (candidateDirections.Count == 0)
        {
            return eventName is "DialBegin" or "MixMonitorStart"
                ? AmiCorrelationResult.Pending
                : AmiCorrelationResult.Ignored;
        }

        var phoneNumbersByDirection = candidateDirections.ToDictionary(
            direction => direction,
            direction => GetEventPhoneNumbers(message, direction),
            StringComparer.Ordinal);

        if (phoneNumbersByDirection.Values.All(numbers => numbers.Count == 0))
        {
            return AmiCorrelationResult.Pending;
        }

        var activeCalls = await dbContext.Calls
            .Where(call =>
                call.AsteriskUniqueId == null &&
                call.AgentExtension == agentExtension &&
                (call.Status == "Pending" ||
                 call.Status == "Calling" ||
                 call.Status == "Ringing" ||
                 call.Status == "Connected" ||
                 call.Status == "OnHold"))
            .ToListAsync(cancellationToken);

        var matches = activeCalls
            .Where(call =>
                phoneNumbersByDirection.TryGetValue(call.Direction, out var numbers) &&
                CallMatchesAnyNumber(call, numbers))
            .OrderBy(call => Math.Abs((call.CreatedAt - observedAt).Ticks))
            .ToList();

        if (matches.Count == 0)
        {
            if (logPending)
            {
                logger.LogInformation(
                    "AMI {EventName} correlation pending. AsteriskId: {AsteriskId}, AgentExtension: {AgentExtension}, Phone: {MaskedPhone}",
                    eventName,
                    asteriskId,
                    agentExtension,
                    MaskPhone(phoneNumbersByDirection.Values.SelectMany(numbers => numbers).FirstOrDefault()));
            }

            return AmiCorrelationResult.Pending;
        }

        var call = matches[0];

        if (matches.Count > 1)
        {
            logger.LogWarning(
                "AMI {EventName} matched {CandidateCount} active calls; selecting the closest matching call by creation time. CallId: {CallId}, AsteriskId: {AsteriskId}",
                eventName,
                matches.Count,
                call.Id,
                asteriskId);
        }

        call.AsteriskUniqueId = asteriskId;
        call.RecordingFileName = $"{asteriskId}.wav";
        await ApplyEventAsync(call, message, observedAt, cancellationToken);

        logger.LogInformation(
            "Assigned Asterisk ID to call record. CallId: {CallId}, Direction: {Direction}, AsteriskId: {AsteriskId}, RecordingFileName: {RecordingFileName}",
            call.Id,
            call.Direction,
            asteriskId,
            call.RecordingFileName);

        return AmiCorrelationResult.Correlated;
    }

    public static string? GetPreferredAsteriskId(AmiMessage message) =>
        FirstNotBlank(
            message["Linkedid"],
            message["DestLinkedid"],
            message["Uniqueid"],
            message["DestUniqueid"]);

    public static string? NormalizeExternalPhoneNumber(string? value)
    {
        if (string.IsNullOrWhiteSpace(value))
        {
            return null;
        }

        var trimmed = value.Trim();

        if (trimmed.Any(character =>
                !char.IsDigit(character) &&
                character is not '+' and not ' ' and not '-' and not '(' and not ')' and not '.'))
        {
            return null;
        }

        var digits = new string(trimmed.Where(char.IsDigit).ToArray());

        if (digits.StartsWith("00386", StringComparison.Ordinal))
        {
            digits = $"0{digits[5..]}";
        }
        else if (digits.StartsWith("386", StringComparison.Ordinal))
        {
            digits = $"0{digits[3..]}";
        }

        if (digits.Length == 10 && digits.StartsWith("90", StringComparison.Ordinal))
        {
            digits = digits[1..];
        }

        return digits.Length > 4 ? digits : null;
    }

    public static bool IsSafeAsteriskId(string? value) =>
        !string.IsNullOrWhiteSpace(value) &&
        value.Length <= 100 &&
        value is not "." and not ".." &&
        value.IndexOfAny(['/', '\\']) < 0 &&
        !value.Any(char.IsControl);

    private async Task ApplyEventAsync(
        Call call,
        AmiMessage message,
        DateTime observedAt,
        CancellationToken cancellationToken)
    {
        var changed = false;

        if (message.EventName == "MixMonitorStart" && call.RecordingStartedAt is null)
        {
            call.RecordingStartedAt = observedAt;
            changed = true;
        }

        if (message.EventName == "MixMonitorStop" && call.RecordingEndedAt is null)
        {
            call.RecordingEndedAt = observedAt;
            changed = true;
        }
        if (message.EventName == "Hangup" && call.RecordingStartedAt is not null && call.RecordingEndedAt is null && string.Equals(message["Uniqueid"], call.AsteriskUniqueId, StringComparison.Ordinal))
        {
            call.RecordingEndedAt = observedAt;
            changed = true;

            logger.LogInformation(
                "Finalized call recording from Hangup fallback. CallId: {CallId}, AsteriskId: {AsteriskId}",
                call.Id,
                call.AsteriskUniqueId);
        }

        if (changed || dbContext.ChangeTracker.HasChanges())
        {
            await dbContext.SaveChangesAsync(cancellationToken);
        }
    }

    private static bool CallMatchesAnyNumber(Call call, HashSet<string> eventPhoneNumbers)
    {
        var phoneNumber = NormalizeExternalPhoneNumber(call.PhoneNumber);
        var dialedNumber = NormalizeExternalPhoneNumber(call.DialedNumber);

        return (phoneNumber is not null && eventPhoneNumbers.Contains(phoneNumber)) ||
               (dialedNumber is not null && eventPhoneNumbers.Contains(dialedNumber));
    }

    private static HashSet<string> GetCandidateDirections(
        AmiMessage message,
        string agentExtension)
    {
        var directions = new HashSet<string>(StringComparer.Ordinal);

        if (MentionsAgentExtension(message["Channel"], agentExtension) ||
            MentionsAgentExtension(message["CallerIDNum"], agentExtension))
        {
            directions.Add("Outbound");
        }

        if (MentionsAgentExtension(message["DestChannel"], agentExtension) ||
            MentionsAgentExtension(message["DestCallerIDNum"], agentExtension) ||
            MentionsAgentExtension(message["DestConnectedLineNum"], agentExtension) ||
            MentionsAgentExtension(message["DestExten"], agentExtension) ||
            MentionsAgentExtension(message["DialString"], agentExtension) ||
            MentionsAgentExtension(message["Exten"], agentExtension))
        {
            directions.Add("Inbound");
        }

        return directions;
    }

    private static HashSet<string> GetEventPhoneNumbers(
        AmiMessage message,
        string direction)
    {
        var fields = direction == "Inbound"
            ? InboundPhoneFields
            : OutboundPhoneFields;

        return fields
            .Select(field => NormalizeExternalPhoneNumber(message[field]))
            .Where(number => number is not null)
            .Cast<string>()
            .ToHashSet(StringComparer.Ordinal);
    }

    private static bool MentionsAgentExtension(string? value, string agentExtension)
    {
        if (string.IsNullOrWhiteSpace(value))
        {
            return false;
        }

        if (string.Equals(value.Trim(), agentExtension, StringComparison.Ordinal))
        {
            return true;
        }

        var tokens = value.Split(['/', '-', '@', ';', ':'], StringSplitOptions.RemoveEmptyEntries);
        return tokens.Any(token => string.Equals(token, agentExtension, StringComparison.Ordinal));
    }

    private static string? FirstNotBlank(params string?[] values) =>
        values.FirstOrDefault(value => !string.IsNullOrWhiteSpace(value))?.Trim();

    private static string MaskPhone(string? value) =>
        string.IsNullOrEmpty(value)
            ? "unknown"
            : $"***{value[^Math.Min(4, value.Length)..]}";
}
