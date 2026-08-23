namespace ContactCenter.Models;

public sealed class CallTranscription
{
    public Guid Id { get; set; } = Guid.NewGuid();

    public Guid CallId { get; set; }

    public string Status { get; set; } = CallTranscriptionStatuses.Pending;

    public string? Text { get; set; }

    public string Provider { get; set; } = ParakeetTranscriptionProvider.Name;

    public string? Language { get; set; }

    public int AttemptCount { get; set; }

    public string? ErrorMessage { get; set; }

    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;

    public DateTime? StartedAt { get; set; }

    public DateTime? CompletedAt { get; set; }

    public Call Call { get; set; } = null!;
}

public static class CallTranscriptionStatuses
{
    public const string Pending = "Pending";
    public const string Processing = "Processing";
    public const string Completed = "Completed";
    public const string Failed = "Failed";
    public const string NoAudio = "NoAudio";
}

public static class ParakeetTranscriptionProvider
{
    public const string Name = "sherpa-onnx/parakeet-tdt-0.6b-v3-int8";
}
