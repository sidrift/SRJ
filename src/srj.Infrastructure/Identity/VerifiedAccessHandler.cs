using System.IdentityModel.Tokens.Jwt;
using System.Security.Claims;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;

namespace srj.Infrastructure.Identity;

public class VerifiedAccessHandler : AuthorizationHandler<VerifiedAccessRequirement>
{
    private readonly UserManager<ApplicationUser> _userManager;

    public VerifiedAccessHandler(UserManager<ApplicationUser> userManager)
    {
        _userManager = userManager;
    }

    protected override async Task HandleRequirementAsync(
        AuthorizationHandlerContext context,
        VerifiedAccessRequirement requirement
    )
    {
        var userId =
            context.User.FindFirstValue(ClaimTypes.NameIdentifier)
            ?? context.User.FindFirstValue(JwtRegisteredClaimNames.Sub)
            ?? context.User.FindFirstValue("sub");

        if (string.IsNullOrWhiteSpace(userId))
            return;

        var user = await _userManager.FindByIdAsync(userId);

        if (user is null || !user.IsVerifiedAccess)
            return;

        context.Succeed(requirement);
    }
}