namespace ContactCenter.Services;

public interface IYeastarSmsCommandSender
{
    bool IsConnected { get; }

    Task<YeastarSmsCommandResult> SendAsync(
        int gsmPort,
        string phoneNumber,
        string message,
        string providerMessageId,
        CancellationToken cancellationToken);
}

public sealed record YeastarSmsCommandResult(string ProviderResponse);
