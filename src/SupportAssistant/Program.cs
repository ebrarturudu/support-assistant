using Microsoft.EntityFrameworkCore;
using SupportAssistant.Accounts;
using SupportAssistant.Chat;
using SupportAssistant.Data;
using SupportAssistant.Demo;
using SupportAssistant.Documents;
using SupportAssistant.Embeddings;
using SupportAssistant.Limits;
using SupportAssistant.Llm;
using SupportAssistant.Panel;
using SupportAssistant.Search;

var builder = WebApplication.CreateBuilder(args);

var connectionString = builder.Configuration.GetConnectionString("Default")
    ?? throw new InvalidOperationException("Connection string 'ConnectionStrings:Default' is not configured.");

builder.Services.AddDbContext<AppDbContext>(options =>
    options.UseNpgsql(connectionString, npgsql => npgsql.UseVector()));
builder.Services.AddAccounts();
builder.Services.AddScoped<LlmQuota>();
builder.Services.AddTransient<LlmQuotaHandler>();
builder.Services.AddEmbeddings(builder.Configuration);
builder.Services.AddChat(builder.Configuration);
builder.Services.AddRateLimits(builder.Configuration);
builder.Services.AddScoped<SearchService>();
builder.Services.AddScoped<DemoSeeder>();
builder.Services.AddHostedService<DocumentProcessor>();

// Checks the database as well: the app cannot do anything useful without it.
builder.Services.AddHealthChecks().AddDbContextCheck<AppDbContext>();

var app = builder.Build();

// Runs at startup because the app is deployed as a single instance,
// so a separate migration step would only add a way to forget it.
using (var scope = app.Services.CreateScope())
{
    await scope.ServiceProvider.GetRequiredService<AppDbContext>().Database.MigrateAsync();
    if (app.Configuration.GetValue("Demo:Enabled", true))
    {
        await scope.ServiceProvider.GetRequiredService<DemoSeeder>().SeedAsync();
    }
}

// First, because everything after it relies on the real address of the visitor.
app.UseTrustedProxy();
app.UseDefaultFiles();
app.UseStaticFiles(new StaticFileOptions
{
    // Browsers keep the files but ask whether they changed, so an update of the widget
    // reaches the websites of the businesses at once.
    OnPrepareResponse = context => context.Context.Response.Headers.CacheControl = "no-cache"
});
app.UseRateLimiter();
app.UseAuthentication();
app.UseAuthorization();

app.MapHealthChecks("/health");
app.MapAccountEndpoints();
app.MapDocumentEndpoints();
app.MapSearchEndpoints();
app.MapWidgetEndpoints();
app.MapPanelEndpoints();

app.Run();
