using System.ComponentModel.DataAnnotations;

namespace ContactCenter.Contracts.AdminUsers;

public sealed class UpdateAdminUserRequestDto
{
    [Required]
    [EmailAddress]
    public string Email { get; set; } = string.Empty;

    [Required]
    [MaxLength(100)]
    public string FirstName { get; set; } = string.Empty;

    [MaxLength(100)]
    public string? LastName { get; set; }

    public bool IsActive { get; set; } = true;

    public bool IsAdmin { get; set; }
}
