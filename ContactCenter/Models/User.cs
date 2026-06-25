using Microsoft.AspNetCore.Identity;

namespace ContactCenter.Models;

public class User : IdentityUser<Guid>
{
    public string FirstName { get; set; } = string.Empty;

    public string? LastName { get; set; }

    public bool IsActive { get; set; } = true;

    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
}