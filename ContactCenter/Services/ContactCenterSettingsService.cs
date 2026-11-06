using ContactCenter.Configuration;
using ContactCenter.Data;
using ContactCenter.Models;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Caching.Memory;
using Microsoft.Extensions.Options;

namespace ContactCenter.Services;

public sealed class ContactCenterSettingsService(
    AppDbContext dbContext,
    IMemoryCache memoryCache,
    IOptions<TranscriptionOptions> transcriptionOptions) : IContactCenterSettingsService
{
    public const int SingletonId = 1;
    private const string CacheKey = "contact-center-settings";

    public static ContactCenterSettings CreateDefaults(bool transcriptionEnabled = false) =>
        new()
        {
            Id = SingletonId,
            SipExtension = "2001",
            DialPrefix = "9",
            RecordingRetentionDays = 90,
            TranscriptionEnabled = transcriptionEnabled,
            UpdatedAt = DateTime.UtcNow
        };

    public async Task<ContactCenterSettings> GetAsync(CancellationToken cancellationToken = default)
    {
        if (memoryCache.TryGetValue(CacheKey, out ContactCenterSettings? cached) &&
            cached is not null)
        {
            return Clone(cached);
        }

        var settings = await dbContext.ContactCenterSettings
            .AsNoTracking()
            .SingleOrDefaultAsync(
                candidate => candidate.Id == SingletonId,
                cancellationToken);

        if (settings is null)
        {
            settings = CreateDefaults(transcriptionOptions.Value.Enabled);
            dbContext.ContactCenterSettings.Add(settings);
            await dbContext.SaveChangesAsync(cancellationToken);
            settings = Clone(settings);
        }

        memoryCache.Set(CacheKey, Clone(settings));
        return Clone(settings);
    }

    public async Task<ContactCenterSettings> UpdateAsync(
        string sipExtension,
        string dialPrefix,
        int recordingRetentionDays,
        bool transcriptionEnabled,
        CancellationToken cancellationToken = default)
    {
        var settings = await dbContext.ContactCenterSettings
            .SingleOrDefaultAsync(
                candidate => candidate.Id == SingletonId,
                cancellationToken);

        if (settings is null)
        {
            settings = CreateDefaults(transcriptionOptions.Value.Enabled);
            dbContext.ContactCenterSettings.Add(settings);
        }

        settings.SipExtension = sipExtension;
        settings.DialPrefix = dialPrefix;
        settings.RecordingRetentionDays = recordingRetentionDays;
        settings.TranscriptionEnabled = transcriptionEnabled;
        settings.UpdatedAt = DateTime.UtcNow;

        await dbContext.SaveChangesAsync(cancellationToken);
        memoryCache.Remove(CacheKey);
        memoryCache.Set(CacheKey, Clone(settings));
        return Clone(settings);
    }

    public static bool IsTranscriptionInfrastructureConfigured(TranscriptionOptions options) =>
        !string.IsNullOrWhiteSpace(options.PythonPath) &&
        !string.IsNullOrWhiteSpace(options.ScriptPath) &&
        !string.IsNullOrWhiteSpace(options.RecordingDirectory);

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
