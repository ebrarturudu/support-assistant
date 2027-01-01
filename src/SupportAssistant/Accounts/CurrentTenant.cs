namespace SupportAssistant.Accounts;

/// <summary>The tenant whose data the current request or job may see. Null means no data at all.</summary>
public class CurrentTenant(IHttpContextAccessor httpContextAccessor)
{
    public const string ClaimType = "tenant_id";

    private Guid? chosenId;

    public Guid? Id => chosenId ?? IdOfLoggedInUser;

    /// <summary>For code without a logged-in user. Never pass an id that came from the client unchecked.</summary>
    public void Use(Guid tenantId) => chosenId = tenantId;

    private Guid? IdOfLoggedInUser =>
        Guid.TryParse(httpContextAccessor.HttpContext?.User.FindFirst(ClaimType)?.Value, out var id) ? id : null;
}
