using ContactCenter.Models;

namespace ContactCenter.Contracts.Calls;

public sealed record CallTranscriptionDto(
    Guid Id,
    string Status,
    string? Text,
    string Provider,
    string? Language,
    int AttemptCount,
    string? ErrorMessage,
    DateTime CreatedAt,
    DateTime? StartedAt,
    DateTime? CompletedAt)
{
    public static CallTranscriptionDto FromEntity(CallTranscription transcription) => new(
        transcription.Id,
        transcription.Status,
        transcription.Text,
        transcription.Provider,
        transcription.Language,
        transcription.AttemptCount,
        transcription.ErrorMessage,
        transcription.CreatedAt,
        transcription.StartedAt,
        transcription.CompletedAt);
}
