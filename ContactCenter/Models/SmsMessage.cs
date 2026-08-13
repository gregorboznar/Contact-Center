namespace ContactCenter.Models;

public sealed class SmsMessage
{
    public Guid Id { get; set; } = Guid.NewGuid();

    public string PhoneNumber { get; set; } = string.Empty;

    public string Message { get; set; } = string.Empty;

    public string Status { get; set; } = "Pending";

    public string? ProviderMessageId { get; set; }

    public string? ProviderResponse { get; set; }

    public string? ErrorMessage { get; set; }

    public int GsmPort { get; set; } = 1;

    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;

    public DateTime? SendingStartedAt { get; set; }

    public DateTime? SentToGatewayAt { get; set; }

    public DateTime? FinalStatusAt { get; set; }

    public DateTime? SentAt { get; set; }
}
