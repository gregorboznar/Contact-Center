namespace ContactCenter.Contracts.Calls;

public sealed record CallDto(
    Guid Id,
    string AgentExtension,
    string PhoneNumber,
    string DialedNumber,
    string Direction,
    string Status,
    string? ErrorMessage,
    DateTime CreatedAt,
    DateTime? StartedAt,
    DateTime? RingingAt,
    DateTime? AnsweredAt,
    DateTime? EndedAt,
    string? Notes,
    string? Disposition,
    long? TalkDurationSeconds,
    bool HasRecording,
    string? RecordingFileName,
    DateTime? RecordingStartedAt,
    DateTime? RecordingEndedAt,
    CallTranscriptionDto? Transcription
);
