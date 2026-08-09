using System.Text;
using ContactCenter.Contracts.Calls;
using ContactCenter.Data;
using ContactCenter.Models;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace ContactCenter.Controllers;

[ApiController]
[Route("api/calls")]
[Authorize]
public sealed class CallsController(AppDbContext dbContext) : ControllerBase
{
    private const string BrowserExtension = "2001";
    private const string OutboundDirection = "Outbound";
    private const string DialPrefix = "9";
    private const int MaximumErrorMessageLength = 2000;

    private static readonly IReadOnlyDictionary<string, string> CanonicalStatuses =
        new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
        {
            ["Ringing"] = "Ringing",
            ["InCall"] = "InCall",
            ["Ended"] = "Ended",
            ["Failed"] = "Failed"
        };

    [HttpGet]
    public async Task<ActionResult<IReadOnlyList<CallDto>>> GetCalls(
        CancellationToken cancellationToken)
    {
        var calls = await dbContext.Calls
            .AsNoTracking()
            .OrderByDescending(call => call.CreatedAt)
            .Take(100)
            .Select(call => new CallDto(
                call.Id,
                call.AgentExtension,
                call.PhoneNumber,
                call.DialedNumber,
                call.Direction,
                call.Status,
                call.ErrorMessage,
                call.CreatedAt,
                call.StartedAt,
                call.EndedAt
            ))
            .ToListAsync(cancellationToken);

        return Ok(calls);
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
                "Enter a nine-digit Slovenian national mobile number beginning with 0."
            );

            return ValidationProblem(ModelState);
        }

        var now = DateTime.UtcNow;
        var call = new Call
        {
            AgentExtension = BrowserExtension,
            PhoneNumber = phoneNumber,
            DialedNumber = $"{DialPrefix}{phoneNumber}",
            Direction = OutboundDirection,
            Status = "Calling",
            CreatedAt = now,
            StartedAt = now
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
                "Status must be Ringing, InCall, Ended, or Failed."
            );

            return ValidationProblem(ModelState);
        }

        var call = await dbContext.Calls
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

        call.Status = nextStatus;

        if (nextStatus is "Ended" or "Failed")
        {
            call.EndedAt = DateTime.UtcNow;
        }

        call.ErrorMessage = nextStatus == "Failed"
            ? TruncateErrorMessage(request.ErrorMessage)
            : null;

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
            "Calling" => nextStatus is "Ringing" or "InCall" or "Ended" or "Failed",
            "Ringing" => nextStatus is "InCall" or "Ended" or "Failed",
            "InCall" => nextStatus == "Ended",
            _ => false
        };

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

    private static CallDto ToDto(Call call) =>
        new(
            call.Id,
            call.AgentExtension,
            call.PhoneNumber,
            call.DialedNumber,
            call.Direction,
            call.Status,
            call.ErrorMessage,
            call.CreatedAt,
            call.StartedAt,
            call.EndedAt
        );
}
