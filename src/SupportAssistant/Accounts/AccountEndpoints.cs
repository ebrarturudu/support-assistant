using Microsoft.AspNetCore.Antiforgery;
using Microsoft.AspNetCore.Identity;
using SupportAssistant.Data;

namespace SupportAssistant.Accounts;

public static class AccountEndpoints
{
    public record RegisterRequest(string? BusinessName, string? Email, string? Password);
    public record LoginRequest(string? Email, string? Password);

    public static void MapAccountEndpoints(this IEndpointRouteBuilder app)
    {
        var auth = app.MapGroup("/api/auth").AddEndpointFilter<CsrfFilter>();

        // The token is bound to the user, so the client must fetch a new one after login and logout.
        auth.MapGet("/csrf", (HttpContext context, IAntiforgery antiforgery) =>
            new { token = antiforgery.GetAndStoreTokens(context).RequestToken });

        auth.MapGet("/me", (HttpContext context) => new { email = context.User.Identity!.Name })
            .RequireAuthorization();

        auth.MapPost("/register", RegisterAsync);
        auth.MapPost("/login", LoginAsync);
        auth.MapPost("/logout", async (SignInManager<AppUser> signInManager) =>
        {
            await signInManager.SignOutAsync();
            return Results.NoContent();
        });
    }

    private static async Task<IResult> RegisterAsync(
        RegisterRequest request,
        IConfiguration configuration,
        UserManager<AppUser> userManager,
        SignInManager<AppUser> signInManager)
    {
        if (!configuration.GetValue("Registration:Enabled", true))
        {
            return Results.Problem("Yeni hesap açma şu an kapalı.", statusCode: 403);
        }

        var businessName = request.BusinessName?.Trim();
        if (string.IsNullOrEmpty(businessName) || businessName.Length > 100)
        {
            return Results.Problem("İşletme adı 1-100 karakter olmalı.", statusCode: 400);
        }

        // Saved together with the user, so a rejected user never leaves an empty tenant behind.
        var user = new AppUser
        {
            UserName = request.Email,
            Email = request.Email,
            Tenant = new Tenant { Name = businessName }
        };
        var result = await userManager.CreateAsync(user, request.Password ?? "");
        if (!result.Succeeded)
        {
            var messages = result.Errors.Select(e => e.Description).Distinct();
            return Results.Problem(string.Join(" ", messages), statusCode: 400);
        }

        await signInManager.SignInAsync(user, isPersistent: false);
        return Results.NoContent();
    }

    private static async Task<IResult> LoginAsync(LoginRequest request, SignInManager<AppUser> signInManager)
    {
        var result = await signInManager.PasswordSignInAsync(
            request.Email ?? "", request.Password ?? "", isPersistent: false, lockoutOnFailure: true);

        // One message for every reason, so the form does not reveal which accounts exist.
        return result.Succeeded
            ? Results.NoContent()
            : Results.Problem("E-posta veya şifre hatalı ya da hesap geçici olarak kilitli.", statusCode: 401);
    }
}
