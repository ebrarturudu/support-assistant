using System.Net;

namespace SupportAssistant.Tests;

public class HealthTests
{
    [Fact]
    public async Task Health_follows_the_database_state()
    {
        var cancel = TestContext.Current.CancellationToken;
        // Own container instead of a shared one, because this test stops the database.
        await using var app = new TestApp();
        await app.InitializeAsync();
        var client = app.CreateClient();

        var whileRunning = await client.GetAsync("/health", cancel);
        await app.Database.StopAsync(cancel);
        var afterStop = await client.GetAsync("/health", cancel);

        Assert.Equal(HttpStatusCode.OK, whileRunning.StatusCode);
        Assert.Equal(HttpStatusCode.ServiceUnavailable, afterStop.StatusCode);
    }
}
