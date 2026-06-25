namespace ContactCenter.Contracts.Auth;

public sealed record AuthenticatedUserDto(
    Guid Id,
    string Email,
    string FirstName,
    string? LastName,
    bool IsActive,
    string[] Roles
);
