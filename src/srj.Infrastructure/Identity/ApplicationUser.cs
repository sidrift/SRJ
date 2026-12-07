using Microsoft.AspNetCore.Identity;

namespace srj.Infrastructure.Identity;

public class ApplicationUser : IdentityUser
{
    public string FullName { get; set; } = string.Empty;

    public bool IsVerifiedAccess { get; set; } = false;
}