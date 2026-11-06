using ContactCenter.Models;

namespace ContactCenter.Services;

public interface IContactCenterSettingsService
{
    Task<ContactCenterSettings> GetAsync(CancellationToken cancellationToken = default);

    Task<ContactCenterSettings> UpdateAsync(
        string sipExtension,
        string dialPrefix,
        int recordingRetentionDays,
        bool transcriptionEnabled,
        CancellationToken cancellationToken = default);
}
