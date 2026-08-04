namespace ContactCenter.Services;

public record AmiOriginateResult(
    bool Success,
    string ActionId,
    string RawResponse,
    string? ErrorMessage
);

public interface IAsteriskAmiService
{
  Task<AmiOriginateResult> OriginateCallAsync(
      Guid callId,
      string agentExtension,
      string dialedNumber,
      CancellationToken cancellationToken = default
  );
}