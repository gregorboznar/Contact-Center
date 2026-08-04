using ContactCenter.Data;
using ContactCenter.Models;
using ContactCenter.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace ContactCenter.Controllers;

public record StartCallRequest(
    string AgentExtension,
    string PhoneNumber
);

[ApiController]
[Route("api/calls")]
[Authorize]
public class CallsController : ControllerBase
{
  private readonly AppDbContext _db;
  private readonly IAsteriskAmiService _asterisk;

  public CallsController(AppDbContext db, IAsteriskAmiService asterisk)
  {
    _db = db;
    _asterisk = asterisk;
  }

  [HttpGet]
  public async Task<IActionResult> GetCalls(CancellationToken cancellationToken)
  {
    var calls = await _db.Calls
        .OrderByDescending(x => x.CreatedAt)
        .Take(100)
        .ToListAsync(cancellationToken);

    return Ok(calls);
  }

  [HttpPost("start")]
  public async Task<IActionResult> StartCall(
      StartCallRequest request,
      CancellationToken cancellationToken)
  {
    if (string.IsNullOrWhiteSpace(request.AgentExtension))
    {
      return BadRequest(new { message = "Agent extension is required." });
    }

    if (string.IsNullOrWhiteSpace(request.PhoneNumber))
    {
      return BadRequest(new { message = "Phone number is required." });
    }

    var cleanPhoneNumber = OnlyDigits(request.PhoneNumber);

    if (cleanPhoneNumber.Length < 5)
    {
      return BadRequest(new { message = "Phone number is invalid." });
    }

    var dialedNumber = $"9{cleanPhoneNumber}";

    var call = new Call
    {
      AgentExtension = request.AgentExtension.Trim(),
      PhoneNumber = cleanPhoneNumber,
      DialedNumber = dialedNumber,
      Direction = "Outbound",
      Status = "Pending",
      CreatedAt = DateTime.UtcNow
    };

    _db.Calls.Add(call);
    await _db.SaveChangesAsync(cancellationToken);

    var result = await _asterisk.OriginateCallAsync(
        call.Id,
        call.AgentExtension,
        call.DialedNumber,
        cancellationToken
    );

    call.AsteriskResponse = result.RawResponse;

    if (result.Success)
    {
      call.Status = "RingingAgent";
      call.StartedAt = DateTime.UtcNow;
    }
    else
    {
      call.Status = "Failed";
      call.ErrorMessage = result.ErrorMessage;
      call.EndedAt = DateTime.UtcNow;
    }

    await _db.SaveChangesAsync(cancellationToken);

    return Ok(call);
  }

  private static string OnlyDigits(string value)
  {
    return new string(value.Where(char.IsDigit).ToArray());
  }
}