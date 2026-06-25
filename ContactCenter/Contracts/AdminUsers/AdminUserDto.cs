namespace ContactCenter.Contracts.AdminUsers;

public sealed record AdminUserDto(
    Guid Id,
    string Email,
    string FirstName,
    string? LastName,
    bool IsActive,
    DateTime CreatedAt,
    bool IsAdmin
);
