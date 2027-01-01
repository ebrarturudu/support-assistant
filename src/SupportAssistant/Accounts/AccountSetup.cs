using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.Identity;
using SupportAssistant.Data;

namespace SupportAssistant.Accounts;

public static class AccountSetup
{
    public static void AddAccounts(this IServiceCollection services)
    {
        services.AddHttpContextAccessor();
        services.AddScoped<CurrentTenant>();
        services.AddDataProtection()
            .SetApplicationName("SupportAssistant")
            .PersistKeysToDbContext<AppDbContext>();

        services.AddIdentityCore<AppUser>(options =>
            {
                options.User.RequireUniqueEmail = true;
                // Length matters more than forced symbols, which lead to predictable passwords.
                options.Password.RequiredLength = 10;
                options.Password.RequireDigit = false;
                options.Password.RequireLowercase = false;
                options.Password.RequireUppercase = false;
                options.Password.RequireNonAlphanumeric = false;
            })
            .AddEntityFrameworkStores<AppDbContext>()
            .AddSignInManager()
            .AddClaimsPrincipalFactory<TenantClaimsFactory>()
            .AddErrorDescriber<TurkishIdentityErrors>();

        services.AddAuthentication(IdentityConstants.ApplicationScheme).AddIdentityCookies();
        services.ConfigureApplicationCookie(options =>
        {
            options.Cookie.Name = "support_assistant";
            options.Cookie.SameSite = SameSiteMode.Strict;
            // This is a JSON API: answer with a status code instead of redirecting to a login page.
            options.Events.OnRedirectToLogin = context =>
            {
                context.Response.StatusCode = StatusCodes.Status401Unauthorized;
                return Task.CompletedTask;
            };
            options.Events.OnRedirectToAccessDenied = context =>
            {
                context.Response.StatusCode = StatusCodes.Status403Forbidden;
                return Task.CompletedTask;
            };
        });
        services.AddAuthorization();
        services.AddAntiforgery(options =>
        {
            options.HeaderName = CsrfFilter.HeaderName;
            // The library leaves this cookie without the Secure flag unless told otherwise.
            options.Cookie.SecurePolicy = CookieSecurePolicy.SameAsRequest;
        });
    }
}
