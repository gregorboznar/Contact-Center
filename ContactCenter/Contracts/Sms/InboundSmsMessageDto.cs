namespace ContactCenter.Contracts.Sms;

public sealed record InboundSmsMessageDto(
    Guid Id,
    string ExternalMessageId,
    int GsmPort,
    string Sender,
    string Content,
    DateTime ReceivedAt,
    int Index,
    int Total,
    bool IsRead
);
