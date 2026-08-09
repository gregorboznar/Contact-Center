namespace ContactCenter.Contracts.Calls;

public sealed record UpdateCallStatusRequestDto(
    string? Status,
    string? ErrorMessage
);
