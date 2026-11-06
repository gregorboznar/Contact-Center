namespace ContactCenter.Models;

public class ContactCenterSettings
{
    public int Id { get; set; } = 1;

    public string SipExtension { get; set; } = "2001";

    public string DialPrefix { get; set; } = "9";

    public int RecordingRetentionDays { get; set; } = 90;

    public bool TranscriptionEnabled { get; set; }

    public DateTime UpdatedAt { get; set; } = DateTime.UtcNow;
}
