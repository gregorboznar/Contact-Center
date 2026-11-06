namespace ContactCenter.Contracts.Settings;

public sealed record UpdateContactCenterSettingsRequestDto(
    string SipExtension,
    string DialPrefix,
    int RecordingRetentionDays,
    bool TranscriptionEnabled
);
