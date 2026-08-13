using System.Text;
using ContactCenter.Contracts.Sms;
using ContactCenter.Data;
using ContactCenter.Models;
using ContactCenter.Services;
using ContactCenter.Configuration;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

namespace ContactCenter.Controllers;

[ApiController]
[Route("api/sms")]
[Authorize]
public sealed class SmsController(
    AppDbContext dbContext,
    IOptions<YeastarOptions> yeastarOptions) : ControllerBase
{
    private const int MaximumMessageLength = 300;

    [HttpGet("recent")]
    public async Task<ActionResult<IReadOnlyList<SmsMessageDto>>> GetRecent(
        CancellationToken cancellationToken)
    {
        var messages = await dbContext.SmsMessages
            .AsNoTracking()
            .OrderByDescending(sms => sms.CreatedAt)
            .Take(50)
            .Select(sms => new SmsMessageDto(
                sms.Id,
                sms.PhoneNumber,
                sms.Message,
                sms.Status,
                sms.ProviderMessageId,
                sms.ProviderResponse,
                sms.ErrorMessage,
                sms.GsmPort,
                sms.CreatedAt,
                sms.SendingStartedAt,
                sms.SentToGatewayAt,
                sms.FinalStatusAt,
                sms.SentAt
            ))
            .ToListAsync(cancellationToken);

        return Ok(messages);
    }

    [HttpGet("inbox")]
    public async Task<ActionResult<IReadOnlyList<InboundSmsMessageDto>>> GetInbox(
        CancellationToken cancellationToken)
    {
        var messages = await dbContext.InboundSmsMessages
            .AsNoTracking()
            .OrderByDescending(sms => sms.ReceivedAt)
            .Take(50)
            .Select(sms => new InboundSmsMessageDto(
                sms.Id,
                sms.ExternalMessageId,
                sms.GsmPort,
                sms.Sender,
                sms.Content,
                sms.ReceivedAt,
                sms.Index,
                sms.Total,
                sms.IsRead
            ))
            .ToListAsync(cancellationToken);

        return Ok(messages);
    }

    [HttpPost("inbox/{id:guid}/read")]
    public async Task<ActionResult<InboundSmsMessageDto>> MarkInboxMessageRead(
        Guid id,
        CancellationToken cancellationToken)
    {
        var message = await dbContext.InboundSmsMessages
            .SingleOrDefaultAsync(sms => sms.Id == id, cancellationToken);

        if (message is null)
        {
            return NotFound(new ProblemDetails
            {
                Title = "Inbound SMS not found",
                Detail = "The requested inbound SMS message does not exist.",
                Status = StatusCodes.Status404NotFound
            });
        }

        if (!message.IsRead)
        {
            message.IsRead = true;
            await dbContext.SaveChangesAsync(cancellationToken);
        }

        return Ok(ToInboundDto(message));
    }

    [HttpPost("send")]
    public async Task<ActionResult<SmsMessageDto>> Send(
        SendSmsRequestDto request,
        CancellationToken cancellationToken)
    {
        if (!TryNormalizePhoneNumber(request.PhoneNumber, out var phoneNumber))
        {
            ModelState.AddModelError(
                nameof(request.PhoneNumber),
                "Enter a nine-digit Slovenian national mobile number beginning with 0."
            );
        }

        var message = request.Message?.Trim() ?? string.Empty;

        if (message.Length == 0)
        {
            ModelState.AddModelError(nameof(request.Message), "Message is required.");
        }
        else if (message.Length > MaximumMessageLength)
        {
            ModelState.AddModelError(
                nameof(request.Message),
                $"Message cannot exceed {MaximumMessageLength} characters."
            );
        }

        if (!ModelState.IsValid)
        {
            return ValidationProblem(ModelState);
        }

        var smsMessage = new SmsMessage
        {
            PhoneNumber = phoneNumber,
            Message = message,
            Status = "Pending",
            GsmPort = yeastarOptions.Value.SmsPort,
            CreatedAt = DateTime.UtcNow
        };

        dbContext.SmsMessages.Add(smsMessage);
        await dbContext.SaveChangesAsync(cancellationToken);

        return Ok(ToDto(smsMessage));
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

            if (char.IsWhiteSpace(character) || character == '-')
            {
                continue;
            }

            return false;
        }

        phoneNumber = digits.ToString();
        return phoneNumber.Length == 9 && phoneNumber[0] == '0';
    }

    private static SmsMessageDto ToDto(SmsMessage smsMessage) =>
        new(
            smsMessage.Id,
            smsMessage.PhoneNumber,
            smsMessage.Message,
            smsMessage.Status,
            smsMessage.ProviderMessageId,
            smsMessage.ProviderResponse,
            smsMessage.ErrorMessage,
            smsMessage.GsmPort,
            smsMessage.CreatedAt,
            smsMessage.SendingStartedAt,
            smsMessage.SentToGatewayAt,
            smsMessage.FinalStatusAt,
            smsMessage.SentAt
        );

    private static InboundSmsMessageDto ToInboundDto(InboundSmsMessage smsMessage) =>
        new(
            smsMessage.Id,
            smsMessage.ExternalMessageId,
            smsMessage.GsmPort,
            smsMessage.Sender,
            smsMessage.Content,
            smsMessage.ReceivedAt,
            smsMessage.Index,
            smsMessage.Total,
            smsMessage.IsRead
        );
}
