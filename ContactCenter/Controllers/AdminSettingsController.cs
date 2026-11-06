using ContactCenter.Configuration;
using ContactCenter.Contracts.Settings;
using ContactCenter.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Options;

namespace ContactCenter.Controllers;

[ApiController]
[Route("api/admin/settings")]
[Authorize(Roles = AdminRoleName)]
public sealed class AdminSettingsController(
    IContactCenterSettingsService settingsService,
    IOptions<TranscriptionOptions> transcriptionOptions) : ControllerBase
{
    private const string AdminRoleName = "Admin";
    private const int MinimumRetentionDays = 1;
    private const int MaximumRetentionDays = 3650;
    private const int MaximumSipExtensionLength = 20;
    private const int MaximumDialPrefixLength = 5;

    [HttpGet]
    public async Task<ActionResult<ContactCenterSettingsDto>> GetSettings(
        CancellationToken cancellationToken)
    {
        var settings = await settingsService.GetAsync(cancellationToken);
        return Ok(ToDto(settings));
    }

    [HttpPut]
    public async Task<ActionResult<ContactCenterSettingsDto>> UpdateSettings(
        UpdateContactCenterSettingsRequestDto request,
        CancellationToken cancellationToken)
    {
        var sipExtension = request.SipExtension?.Trim() ?? string.Empty;
        var dialPrefix = request.DialPrefix?.Trim() ?? string.Empty;

        if (sipExtension.Length is 0 or > MaximumSipExtensionLength ||
            !sipExtension.All(char.IsDigit))
        {
            ModelState.AddModelError(
                nameof(request.SipExtension),
                $"SIP extension must be 1–{MaximumSipExtensionLength} digits.");
        }

        if (dialPrefix.Length is 0 or > MaximumDialPrefixLength ||
            !dialPrefix.All(char.IsDigit))
        {
            ModelState.AddModelError(
                nameof(request.DialPrefix),
                $"Dial prefix must be 1–{MaximumDialPrefixLength} digits.");
        }

        if (request.RecordingRetentionDays is < MinimumRetentionDays or > MaximumRetentionDays)
        {
            ModelState.AddModelError(
                nameof(request.RecordingRetentionDays),
                $"Recording retention must be between {MinimumRetentionDays} and {MaximumRetentionDays} days.");
        }

        if (request.TranscriptionEnabled &&
            !ContactCenterSettingsService.IsTranscriptionInfrastructureConfigured(
                transcriptionOptions.Value))
        {
            ModelState.AddModelError(
                nameof(request.TranscriptionEnabled),
                "Transcription cannot be enabled because the transcription service is not configured.");
        }

        if (!ModelState.IsValid)
        {
            return ValidationProblem(ModelState);
        }

        var settings = await settingsService.UpdateAsync(
            sipExtension,
            dialPrefix,
            request.RecordingRetentionDays,
            request.TranscriptionEnabled,
            cancellationToken);

        return Ok(ToDto(settings));
    }

    private ContactCenterSettingsDto ToDto(Models.ContactCenterSettings settings) =>
        new(
            settings.SipExtension,
            settings.DialPrefix,
            settings.RecordingRetentionDays,
            settings.TranscriptionEnabled,
            ContactCenterSettingsService.IsTranscriptionInfrastructureConfigured(
                transcriptionOptions.Value),
            settings.UpdatedAt);
}
