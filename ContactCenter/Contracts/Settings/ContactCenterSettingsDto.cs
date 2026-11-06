namespace ContactCenter.Contracts.Settings;

public sealed record ContactCenterSettingsDto(
    string SipExtension,
    string DialPrefix,
    int RecordingRetentionDays,
    bool TranscriptionEnabled,
    bool TranscriptionConfigured,
    DateTime UpdatedAt
);
