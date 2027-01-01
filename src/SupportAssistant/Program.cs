using Microsoft.EntityFrameworkCore;
using SupportAssistant.Accounts;
using SupportAssistant.Data;
using SupportAssistant.Demo;
using SupportAssistant.Documents;
using SupportAssistant.Embeddings;
using SupportAssistant.Search;

var builder = WebApplication.CreateBuilder(args);

var connectionString = builder.Configuration.GetConnectionString("Default")
    ?? throw new InvalidOperationException("Connection string 'ConnectionStrings:Default' is not configured.");

builder.Services.AddDbContext<AppDbContext>(options =>
    options.UseNpgsql(connectionString, npgsql => npgsql.UseVector()));
builder.Services.AddAccounts();
builder.Services.AddEmbeddings(builder.Configuration);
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

app.UseAuthentication();
app.UseAuthorization();

app.MapHealthChecks("/health");
app.MapAccountEndpoints();
app.MapDocumentEndpoints();
app.MapSearchEndpoints();

app.Run();
