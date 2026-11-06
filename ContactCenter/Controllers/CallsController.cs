using System.Text;
using ContactCenter.Contracts.Calls;
using ContactCenter.Configuration;
using ContactCenter.Data;
using ContactCenter.Models;
using ContactCenter.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

namespace ContactCenter.Controllers;

[ApiController]
[Route("api/calls")]
[Authorize]
public sealed class CallsController(
    AppDbContext dbContext,
    IContactCenterSettingsService settingsService) : ControllerBase
{
    private const string OutboundDirection = "Outbound";
    private const string InboundDirection = "Inbound";
    private const int MaximumErrorMessageLength = 2000;
    private const int MaximumNotesLength = 4000;
    private const int MaximumPhoneNumberLength = 50;

    private static readonly IReadOnlyDictionary<string, string> CanonicalStatuses =
        new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
        {
            ["Pending"] = "Pending",
            ["Calling"] = "Calling",
            ["Ringing"] = "Ringing",
            ["Connected"] = "Connected",
            ["OnHold"] = "OnHold",
            ["Completed"] = "Completed",
            ["Missed"] = "Missed",
            ["Declined"] = "Declined",
            ["Busy"] = "Busy",
            ["Failed"] = "Failed",
            ["InCall"] = "Connected",
            ["Ended"] = "Completed"
        };

    private static readonly IReadOnlyDictionary<string, string> CanonicalDispositions =
        new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
        {
            ["Resolved"] = "Resolved",
            ["Follow up required"] = "Follow up required",
            ["Callback requested"] = "Callback requested",
            ["Interested"] = "Interested",
            ["Not interested"] = "Not interested",
            ["Wrong number"] = "Wrong number",
            ["No answer"] = "No answer",
            ["Busy"] = "Busy",
            ["Voicemail"] = "Voicemail",
            ["Transferred"] = "Transferred"
        };

    [HttpGet]
    public async Task<ActionResult<IReadOnlyList<CallDto>>> GetCalls(
        CancellationToken cancellationToken)
    {
        var calls = await dbContext.Calls
            .AsNoTracking()
            .Include(call => call.Transcription)
            .OrderByDescending(call => call.CreatedAt)
            .Take(100)
            .ToListAsync(cancellationToken);

        return Ok(calls.Select(ToDto).ToList());
    }

    [HttpGet("{id:guid}/transcription")]
    public async Task<ActionResult<CallTranscriptionDto>> GetTranscription(
        Guid id,
        CancellationToken cancellationToken)
    {
        var callExists = await dbContext.Calls
            .AsNoTracking()
            .AnyAsync(call => call.Id == id, cancellationToken);

        if (!callExists)
        {
            return CallNotFound();
        }

        var transcription = await dbContext.CallTranscriptions
            .AsNoTracking()
            .SingleOrDefaultAsync(
                candidate => candidate.CallId == id,
                cancellationToken);

        if (transcription is null)
        {
            return NotFound(new ProblemDetails
            {
                Title = "Transcription not found",
                Detail = "A transcription has not been queued for the requested call.",
                Status = StatusCodes.Status404NotFound
            });
        }

        return Ok(CallTranscriptionDto.FromEntity(transcription));
    }

    [HttpPost("{id:guid}/transcription")]
    public async Task<ActionResult<CallTranscriptionDto>> QueueTranscription(
        Guid id,
        [FromServices] IOptions<TranscriptionOptions> options,
        CancellationToken cancellationToken)
    {
        var settings = await settingsService.GetAsync(cancellationToken);

        if (!settings.TranscriptionEnabled ||
            !ContactCenterSettingsService.IsTranscriptionInfrastructureConfigured(options.Value))
        {
            return StatusCode(
                StatusCodes.Status503ServiceUnavailable,
                new ProblemDetails
                {
                    Title = "Transcription unavailable",
                    Detail = "Call transcription is disabled in this environment.",
                    Status = StatusCodes.Status503ServiceUnavailable
                });
        }

        var call = await dbContext.Calls
            .Include(candidate => candidate.Transcription)
            .SingleOrDefaultAsync(candidate => candidate.Id == id, cancellationToken);

        if (call is null)
        {
            return CallNotFound();
        }

        if (string.IsNullOrWhiteSpace(call.RecordingFileName) ||
            call.RecordingEndedAt is null)
        {
            return Conflict(new ProblemDetails
            {
                Title = "Recording is not ready",
                Detail = "The call recording must be finalized before it can be transcribed.",
                Status = StatusCodes.Status409Conflict
            });
        }

        var transcription = call.Transcription;
        var created = transcription is null;

        if (transcription is null)
        {
            transcription = new CallTranscription
            {
                CallId = call.Id,
                Status = CallTranscriptionStatuses.Pending,
                Provider = ParakeetTranscriptionProvider.Name,
                CreatedAt = DateTime.UtcNow
            };
            call.Transcription = transcription;
            dbContext.CallTranscriptions.Add(transcription);
        }
        else if (transcription.Status == CallTranscriptionStatuses.Failed)
        {
            transcription.Status = CallTranscriptionStatuses.Pending;
            transcription.Text = null;
            transcription.ErrorMessage = null;
            transcription.StartedAt = null;
            transcription.CompletedAt = null;
        }
        else
        {
            return Ok(CallTranscriptionDto.FromEntity(transcription));
        }

        try
        {
            await dbContext.SaveChangesAsync(cancellationToken);
        }
        catch (DbUpdateException) when (created)
        {
            dbContext.ChangeTracker.Clear();
            var concurrentlyQueued = await dbContext.CallTranscriptions
                .AsNoTracking()
                .SingleOrDefaultAsync(
                    transcription => transcription.CallId == id,
                    cancellationToken);

            if (concurrentlyQueued is null)
            {
                throw;
            }

            return Ok(CallTranscriptionDto.FromEntity(concurrentlyQueued));
        }

        var dto = CallTranscriptionDto.FromEntity(transcription);

        return Accepted($"/api/calls/{id}/transcription", dto);
    }

    [HttpGet("{id:guid}/recording")]
    public async Task<IActionResult> GetRecording(
        Guid id,
        [FromServices] ICallRecordingFileService recordingFileService,
        [FromServices] ILogger<CallsController> logger,
        CancellationToken cancellationToken)
    {
        var call = await dbContext.Calls
            .AsNoTracking()
            .SingleOrDefaultAsync(call => call.Id == id, cancellationToken);

        if (call is null)
        {
            return RecordingNotFound();
        }

        var recording = recordingFileService.OpenRead(call.RecordingFileName);

        if (recording.Status != RecordingFileStatus.Found || recording.Stream is null)
        {
            logger.LogWarning(
                "Call recording missing or unavailable. CallId: {CallId}, RecordingFileName: {RecordingFileName}, Status: {RecordingFileStatus}",
                call.Id,
                SafeLogFileName(call.RecordingFileName),
                recording.Status);
            return RecordingNotFound();
        }

        logger.LogInformation(
            "Call recording found and streaming. CallId: {CallId}, RecordingFileName: {RecordingFileName}",
            call.Id,
            call.RecordingFileName);

        return File(recording.Stream, "audio/wav", enableRangeProcessing: true);
    }

    [HttpPost("start-log")]
    public async Task<ActionResult<CallDto>> StartLog(
        StartCallLogRequestDto request,
        CancellationToken cancellationToken)
    {
        if (!TryNormalizePhoneNumber(request.PhoneNumber, out var phoneNumber))
        {
            ModelState.AddModelError(
                nameof(request.PhoneNumber),
                "Enter a nine-digit Slovenian national mobile number beginning with 0.");

            return ValidationProblem(ModelState);
        }

        var settings = await settingsService.GetAsync(cancellationToken);
        var now = DateTime.UtcNow;
        var call = new Call
        {
            AgentExtension = settings.SipExtension,
            PhoneNumber = phoneNumber,
            DialedNumber = $"{settings.DialPrefix}{phoneNumber}",
            Direction = OutboundDirection,
            Status = "Calling",
            CreatedAt = now,
            StartedAt = now
        };

        dbContext.Calls.Add(call);
        await dbContext.SaveChangesAsync(cancellationToken);

        return Created("/api/calls", ToDto(call));
    }

    [HttpPost("incoming-log")]
    public async Task<ActionResult<CallDto>> StartIncomingLog(
        StartIncomingCallLogRequestDto request,
        CancellationToken cancellationToken)
    {
        var phoneNumber = request.PhoneNumber?.Trim() ?? string.Empty;

        if (phoneNumber.Length == 0 ||
            phoneNumber.Length > MaximumPhoneNumberLength ||
            phoneNumber.IndexOfAny(['\r', '\n']) >= 0)
        {
            ModelState.AddModelError(
                nameof(request.PhoneNumber),
                $"PhoneNumber is required and cannot exceed {MaximumPhoneNumberLength} characters.");
            return ValidationProblem(ModelState);
        }

        var settings = await settingsService.GetAsync(cancellationToken);
        var now = DateTime.UtcNow;
        var call = new Call
        {
            AgentExtension = settings.SipExtension,
            PhoneNumber = phoneNumber,
            DialedNumber = settings.SipExtension,
            Direction = InboundDirection,
            Status = "Ringing",
            CreatedAt = now,
            StartedAt = now,
            RingingAt = now
        };

        dbContext.Calls.Add(call);
        await dbContext.SaveChangesAsync(cancellationToken);

        return Created("/api/calls", ToDto(call));
    }

    [HttpPost("{id:guid}/status")]
    public async Task<ActionResult<CallDto>> UpdateStatus(
        Guid id,
        UpdateCallStatusRequestDto request,
        CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(request.Status) ||
            !CanonicalStatuses.TryGetValue(request.Status.Trim(), out var nextStatus))
        {
            ModelState.AddModelError(
                nameof(request.Status),
                "Status must be Pending, Calling, Ringing, Connected, OnHold, Completed, Missed, Declined, Busy, or Failed.");
            return ValidationProblem(ModelState);
        }

        var call = await dbContext.Calls
            .Include(call => call.Transcription)
            .SingleOrDefaultAsync(call => call.Id == id, cancellationToken);

        if (call is null)
        {
            return NotFound(new ProblemDetails
            {
                Title = "Call not found",
                Detail = "The requested call log does not exist.",
                Status = StatusCodes.Status404NotFound
            });
        }

        if (string.Equals(call.Status, nextStatus, StringComparison.Ordinal))
        {
            return Ok(ToDto(call));
        }

        if (!IsAllowedTransition(call.Status, nextStatus))
        {
            return Conflict(new ProblemDetails
            {
                Title = "Invalid call status transition",
                Detail = $"A call in status '{call.Status}' cannot change to '{nextStatus}'.",
                Status = StatusCodes.Status409Conflict
            });
        }

        var now = DateTime.UtcNow;
        call.Status = nextStatus;

        if (nextStatus == "Ringing")
        {
            call.RingingAt ??= now;
        }

        if (nextStatus == "Connected")
        {
            call.AnsweredAt ??= now;
        }

        if (IsTerminalStatus(nextStatus))
        {
            call.EndedAt ??= now;
        }

        call.ErrorMessage = nextStatus == "Failed"
            ? TruncateErrorMessage(request.ErrorMessage)
            : null;

        await dbContext.SaveChangesAsync(cancellationToken);
        return Ok(ToDto(call));
    }

    [HttpPost("{id:guid}/wrap-up")]
    public async Task<ActionResult<CallDto>> SaveWrapUp(
        Guid id,
        SaveCallWrapUpRequestDto request,
        CancellationToken cancellationToken)
    {
        string? disposition = null;

        if (string.IsNullOrWhiteSpace(request.Disposition) ||
            !CanonicalDispositions.TryGetValue(
                request.Disposition.Trim(),
                out disposition))
        {
            ModelState.AddModelError(
                nameof(request.Disposition),
                "Select a valid call disposition.");
        }

        var notes = string.IsNullOrWhiteSpace(request.Notes)
            ? null
            : request.Notes.Trim();

        if (notes?.Length > MaximumNotesLength)
        {
            ModelState.AddModelError(
                nameof(request.Notes),
                $"Notes cannot exceed {MaximumNotesLength} characters.");
        }

        if (!ModelState.IsValid)
        {
            return ValidationProblem(ModelState);
        }

        var call = await dbContext.Calls
            .Include(call => call.Transcription)
            .SingleOrDefaultAsync(call => call.Id == id, cancellationToken);

        if (call is null)
        {
            return NotFound(new ProblemDetails
            {
                Title = "Call not found",
                Detail = "The requested call log does not exist.",
                Status = StatusCodes.Status404NotFound
            });
        }

        if (call.AnsweredAt is null ||
            call.Status is not ("Connected" or "OnHold" or "Completed" or "Failed"))
        {
            return Conflict(new ProblemDetails
            {
                Title = "Call cannot be wrapped up",
                Detail = "Only a call that was connected can be wrapped up.",
                Status = StatusCodes.Status409Conflict
            });
        }

        var now = DateTime.UtcNow;

        if (call.Status is "Connected" or "OnHold")
        {
            call.Status = "Completed";
        }

        call.EndedAt ??= now;
        call.Disposition = disposition!;
        call.Notes = notes;

        await dbContext.SaveChangesAsync(cancellationToken);
        return Ok(ToDto(call));
    }

    private static bool TryNormalizePhoneNumber(string? input, out string phoneNumber)
    {
        phoneNumber = string.Empty;

        if (string.IsNullOrWhiteSpace(input))
        {
            return false;
        }

        var digits = new StringBuilder(9);

        foreach (var character in input.Trim())
        {
            if (character is >= '0' and <= '9')
            {
                digits.Append(character);
                continue;
            }

            if (char.IsWhiteSpace(character) || character is '-' or '(' or ')' or '.')
            {
                continue;
            }

            return false;
        }

        phoneNumber = digits.ToString();
        return phoneNumber.Length == 9 && phoneNumber[0] == '0';
    }

    private static bool IsAllowedTransition(string currentStatus, string nextStatus) =>
        currentStatus switch
        {
            "Pending" => nextStatus is "Calling" or "Ringing" or "Failed",
            "Calling" => nextStatus is "Ringing" or "Connected" or "Completed" or
                "Declined" or "Busy" or "Failed",
            "Ringing" => nextStatus is "Connected" or "Completed" or "Missed" or
                "Declined" or "Busy" or "Failed",
            "Connected" => nextStatus is "OnHold" or "Completed" or "Failed",
            "OnHold" => nextStatus is "Connected" or "Completed" or "Failed",
            _ => false
        };

    private static bool IsTerminalStatus(string status) =>
        status is "Completed" or "Missed" or "Declined" or "Busy" or "Failed";

    private static string? TruncateErrorMessage(string? errorMessage)
    {
        if (string.IsNullOrWhiteSpace(errorMessage))
        {
            return null;
        }

        var trimmed = errorMessage.Trim();
        return trimmed.Length <= MaximumErrorMessageLength
            ? trimmed
            : trimmed[..MaximumErrorMessageLength];
    }

    private static CallDto ToDto(Call call)
    {
        long? talkDurationSeconds = null;

        if (call.AnsweredAt is not null && call.EndedAt is not null)
        {
            talkDurationSeconds = Math.Max(
                0,
                (long)(call.EndedAt.Value - call.AnsweredAt.Value).TotalSeconds);
        }

        var safeRecordingFileName = CallRecordingFileService.IsSafeRecordingFileName(
            call.RecordingFileName)
            ? call.RecordingFileName
            : null;

        return new CallDto(
            call.Id,
            call.AgentExtension,
            call.PhoneNumber,
            call.DialedNumber,
            call.Direction,
            call.Status,
            call.ErrorMessage,
            call.CreatedAt,
            call.StartedAt,
            call.RingingAt,
            call.AnsweredAt,
            call.EndedAt,
            call.Notes,
            call.Disposition,
            talkDurationSeconds,
            safeRecordingFileName is not null,
            safeRecordingFileName,
            call.RecordingStartedAt,
            call.RecordingEndedAt,
            call.Transcription is null
                ? null
                : CallTranscriptionDto.FromEntity(call.Transcription));
    }

    private static NotFoundObjectResult RecordingNotFound() => new(new ProblemDetails
    {
        Title = "Recording not found",
        Detail = "A recording is not available for the requested call.",
        Status = StatusCodes.Status404NotFound
    });

    private static NotFoundObjectResult CallNotFound() => new(new ProblemDetails
    {
        Title = "Call not found",
        Detail = "The requested call log does not exist.",
        Status = StatusCodes.Status404NotFound
    });

    private static string SafeLogFileName(string? recordingFileName) =>
        CallRecordingFileService.IsSafeRecordingFileName(recordingFileName)
            ? recordingFileName!
            : "invalid-or-missing";
}
