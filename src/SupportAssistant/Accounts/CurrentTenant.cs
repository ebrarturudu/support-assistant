namespace SupportAssistant.Accounts;

/// <summary>The tenant of the logged-in user, or null outside of a logged-in request.</summary>
public class CurrentTenant(IHttpContextAccessor httpContextAccessor)
{
    public const string ClaimType = "tenant_id";

    public Guid? Id =>
        Guid.TryParse(httpContextAccessor.HttpContext?.User.FindFirst(ClaimType)?.Value, out var id) ? id : null;
}
