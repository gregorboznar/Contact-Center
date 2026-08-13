namespace ContactCenter.Contracts.Sms;

public sealed record SendSmsRequestDto(
    string? PhoneNumber,
    string? Message
);
