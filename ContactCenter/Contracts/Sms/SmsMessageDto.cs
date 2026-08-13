namespace ContactCenter.Contracts.Sms;

public sealed record SmsMessageDto(
    Guid Id,
    string PhoneNumber,
    string Message,
    string Status,
    string? ProviderMessageId,
    string? ProviderResponse,
    string? ErrorMessage,
    int GsmPort,
    DateTime CreatedAt,
    DateTime? SendingStartedAt,
    DateTime? SentToGatewayAt,
    DateTime? FinalStatusAt,
    DateTime? SentAt
);
