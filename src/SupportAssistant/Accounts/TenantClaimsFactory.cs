using System.Security.Claims;
using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.Options;
using SupportAssistant.Data;

namespace SupportAssistant.Accounts;

/// <summary>Puts the tenant id into the encrypted login cookie, so requests need no extra lookup.</summary>
public class TenantClaimsFactory(UserManager<AppUser> userManager, IOptions<IdentityOptions> options)
    : UserClaimsPrincipalFactory<AppUser>(userManager, options)
{
    protected override async Task<ClaimsIdentity> GenerateClaimsAsync(AppUser user)
    {
        var identity = await base.GenerateClaimsAsync(user);
        identity.AddClaim(new Claim(CurrentTenant.ClaimType, user.TenantId.ToString()));
        return identity;
    }
}
