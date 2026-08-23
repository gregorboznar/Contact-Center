namespace ContactCenter.Models;

public class Call
{
    public Guid Id { get; set; } = Guid.NewGuid();

    public string AgentExtension { get; set; } = string.Empty;

    public string PhoneNumber { get; set; } = string.Empty;

    public string DialedNumber { get; set; } = string.Empty;

    public string Direction { get; set; } = "Outbound";

    public string Status { get; set; } = "Pending";

    public string? AsteriskResponse { get; set; }

    public string? ErrorMessage { get; set; }

    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;

    public DateTime? StartedAt { get; set; }

    public DateTime? RingingAt { get; set; }

    public DateTime? AnsweredAt { get; set; }

    public DateTime? EndedAt { get; set; }

    public string? Notes { get; set; }

    public string? Disposition { get; set; }

    public string? AsteriskUniqueId { get; set; }

    public string? RecordingFileName { get; set; }

    public DateTime? RecordingStartedAt { get; set; }

    public DateTime? RecordingEndedAt { get; set; }

    public CallTranscription? Transcription { get; set; }
}
