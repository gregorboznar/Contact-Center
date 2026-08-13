namespace ContactCenter.Contracts.Calls;

public sealed record SaveCallWrapUpRequestDto(
    string? Disposition,
    string? Notes
);
