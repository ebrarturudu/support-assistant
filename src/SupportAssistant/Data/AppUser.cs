using Microsoft.AspNetCore.Identity;

namespace SupportAssistant.Data;

public class AppUser : IdentityUser
{
    public Guid TenantId { get; init; }
    public Tenant? Tenant { get; init; }
}
