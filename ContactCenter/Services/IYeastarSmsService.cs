namespace ContactCenter.Services;

public sealed record YeastarSmsResult(
    bool Success,
    string? ProviderResponse,
    string? ErrorMessage,
    bool IsConfigurationError = false
);

public interface IYeastarSmsService
{
    Task<YeastarSmsResult> SendSmsAsync(
        string phoneNumber,
        string message,
        CancellationToken cancellationToken = default
    );
}
