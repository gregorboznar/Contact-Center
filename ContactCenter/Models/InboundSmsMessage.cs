namespace ContactCenter.Models;

public sealed class InboundSmsMessage
{
    public Guid Id { get; set; } = Guid.NewGuid();

    public string ExternalMessageId { get; set; } = string.Empty;

    public int GsmPort { get; set; }

    public string Sender { get; set; } = string.Empty;

    public string Content { get; set; } = string.Empty;

    public string? RawContent { get; set; }

    public string? SmsCenter { get; set; }

    public DateTime ReceivedAt { get; set; }

    public int Index { get; set; } = 1;

    public int Total { get; set; } = 1;

    public string RawProviderEvent { get; set; } = string.Empty;

    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;

    public bool IsRead { get; set; }
}
