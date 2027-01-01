using System.Net;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting.Server;
using Microsoft.AspNetCore.Hosting.Server.Features;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Playwright;
using static Microsoft.Playwright.Assertions;

namespace SupportAssistant.Tests;

/// <summary>Uses the pages in a real browser. Needs an installed Google Chrome, as on GitHub's runners.</summary>
public sealed class BrowserTests(TestApp app) : IAsyncLifetime
{
    private const string Attack = "<img src=x onerror=\"window.hacked=true\">";

    private WebApplicationFactory<Program> server = null!;
    private string url = null!;
    private IPlaywright playwright = null!;
    private IBrowser browser = null!;
    private IBrowserContext context = null!;
    private IPage page = null!;

    public async ValueTask InitializeAsync()
    {
        // A browser needs a real port; the other tests talk to the app in memory.
        server = app.With([]);
        // Port 0 lets the system pick a free one. UseKestrel(0) would take the default port 5000.
        server.UseKestrel(options => options.Listen(IPAddress.Loopback, 0));
        server.StartServer();
        url = server.Services.GetRequiredService<IServer>().Features.Get<IServerAddressesFeature>()!.Addresses.First();

        playwright = await Playwright.CreateAsync();
        browser = await playwright.Chromium.LaunchAsync(new() { Channel = "chrome" });
        context = await browser.NewContextAsync(new() { Locale = "tr-TR", Permissions = ["clipboard-read", "clipboard-write"] });
        page = await context.NewPageAsync();
    }

    public async ValueTask DisposeAsync()
    {
        await browser.DisposeAsync();
        playwright.Dispose();
        await server.DisposeAsync();
    }

    [Fact]
    public async Task Demo_page_answers_with_sources()
    {
        await page.GotoAsync(url);

        await page.GetByRole(AriaRole.Button, new() { Name = "Kargo ücreti ne kadar?" }).ClickAsync();

        var chat = page.GetByRole(AriaRole.Dialog, new() { Name = "Mavi Raf Asistanı" });
        await Expect(chat.Locator(".bot").Last).ToContainTextAsync("79 TL");
        await chat.GetByText("Kaynaklar (1)").ClickAsync();
        await Expect(chat.GetByText("kargo.md › Kargo ücreti")).ToBeVisibleAsync();
    }

    [Fact]
    public async Task Widget_works_with_the_keyboard()
    {
        await page.GotoAsync(url);
        var launcher = page.GetByRole(AriaRole.Button, new() { Name = "Soru sor" });
        await launcher.FocusAsync();

        await page.Keyboard.PressAsync("Enter");
        await Expect(page.GetByLabel("Sorunuz")).ToBeFocusedAsync();
        await page.Keyboard.TypeAsync("Yarın hava nasıl olacak?");
        await page.Keyboard.PressAsync("Enter");
        await Expect(page.Locator(".bot").Last).ToHaveTextAsync("Bu bilgiyi belgelerde bulamadım.");

        await page.Keyboard.PressAsync("Escape");
        await Expect(page.GetByRole(AriaRole.Dialog)).ToBeHiddenAsync();
        await Expect(launcher).ToBeFocusedAsync();
    }

    [Theory]
    [InlineData("/")]
    [InlineData("/panel/")]
    public async Task Pages_fit_on_a_small_phone(string path)
    {
        await page.SetViewportSizeAsync(320, 640);
        if (path == "/panel/")
        {
            await RegisterAsync();
        }
        else
        {
            await page.GotoAsync(url + path);
        }

        await page.GetByRole(AriaRole.Button, new() { Name = "Soru sor" }).ClickAsync();
        var box = (await page.GetByRole(AriaRole.Dialog).BoundingBoxAsync())!;

        Assert.Equal((0, 0, 320, 640), (box.X, box.Y, box.Width, box.Height));
        Assert.Equal(320, await page.EvaluateAsync<int>("document.documentElement.scrollWidth"));

        // The launcher would lie on top of the send button here.
        await Expect(page.GetByRole(AriaRole.Button, new() { Name = "Soru sor" })).ToBeHiddenAsync();
        await page.GetByLabel("Sorunuz").FillAsync("xyzzy");
        await page.GetByRole(AriaRole.Button, new() { Name = "Gönder" }).ClickAsync();
        await Expect(page.Locator(".visitor")).ToHaveTextAsync("xyzzy");
        await page.GetByRole(AriaRole.Button, new() { Name = "Sohbeti kapat" }).ClickAsync();
        await Expect(page.GetByRole(AriaRole.Button, new() { Name = "Soru sor" })).ToBeFocusedAsync();
    }

    [Fact]
    public async Task Panel_covers_the_way_from_registration_to_another_website()
    {
        await RegisterAsync();
        await page.GetByLabel("Belge seç").SetInputFilesAsync(
            new FilePayload { Name = "kargo.md", MimeType = "text/markdown", Buffer = "Kargo ücreti 79 TL'dir."u8.ToArray() });
        await page.GetByRole(AriaRole.Button, new() { Name = "Yükle" }).ClickAsync();
        await Expect(page.Locator("#documents li")).ToContainTextAsync("Hazır", new() { Timeout = 15000 });

        await page.GetByRole(AriaRole.Button, new() { Name = "Kodu kopyala" }).ClickAsync();
        await Expect(page.GetByText("Kopyalandı.")).ToBeVisibleAsync();
        var code = await page.EvaluateAsync<string>("navigator.clipboard.readText()");
        Assert.Matches($"^<script src=\"{url}/widget.js\" data-bot=\"[0-9a-f-]{{36}}\" defer></script>$", code);

        // Another website with the copied line, and with styles that must not reach the widget.
        // A real server, because Chrome does not let pages that Playwright makes up load local scripts.
        await using var shopServer = WebApplication.Create();
        shopServer.Urls.Add("http://127.0.0.1:0");
        shopServer.MapGet("/", () => Results.Content(
            $"<!DOCTYPE html><style>button {{ display: none !important }}</style><h1>Mağaza</h1>{code}", "text/html; charset=utf-8"));
        await shopServer.StartAsync(TestContext.Current.CancellationToken);
        var shop = shopServer.Urls.First();
        var website = await context.NewPageAsync();
        var refused = website.WaitForConsoleMessageAsync(new() { Predicate = m => m.Text.Contains("Support Assistant yüklenemedi") });
        await website.GotoAsync(shop);
        await refused;
        Assert.Equal(0, await website.Locator("support-assistant").CountAsync());

        await page.GetByLabel("İzinli siteler").FillAsync(shop + "/sayfa");
        await page.GetByRole(AriaRole.Button, new() { Name = "Kaydet" }).ClickAsync();
        await Expect(page.GetByText("Kaydedildi.")).ToBeVisibleAsync();

        await website.ReloadAsync();
        await website.GetByRole(AriaRole.Button, new() { Name = "Soru sor" }).ClickAsync();
        await website.GetByLabel("Sorunuz").FillAsync("Kargo ücreti?");
        await website.GetByRole(AriaRole.Button, new() { Name = "Gönder" }).ClickAsync();
        await Expect(website.Locator(".bot").Last).ToContainTextAsync("79 TL");

        // The question now shows up in the panel.
        await page.GetByRole(AriaRole.Button, new() { Name = "Yenile" }).ClickAsync();
        await Expect(page.Locator("#questions li")).ToContainTextAsync("Kargo ücreti?");
    }

    [Fact]
    public async Task Html_from_documents_questions_and_settings_is_shown_as_text()
    {
        await RegisterAsync();
        await page.GetByLabel("Belge seç").SetInputFilesAsync(new FilePayload
        {
            Name = "<img src=x onerror=window.hacked=true>.md",
            MimeType = "text/markdown",
            Buffer = System.Text.Encoding.UTF8.GetBytes($"## Kargo {Attack}\nKargo ücreti {Attack} 79 TL")
        });
        await page.GetByRole(AriaRole.Button, new() { Name = "Yükle" }).ClickAsync();
        await Expect(page.Locator("#documents li")).ToContainTextAsync("Hazır", new() { Timeout = 15000 });
        await page.GetByLabel("Bot adı").FillAsync(Attack);
        await page.GetByLabel("Karşılama mesajı").FillAsync(Attack);
        await page.GetByRole(AriaRole.Button, new() { Name = "Kaydet" }).ClickAsync();
        await Expect(page.GetByText("Kaydedildi.")).ToBeVisibleAsync();
        await Expect(page.Locator("support-assistant h2")).ToHaveTextAsync(Attack);

        await page.GetByRole(AriaRole.Button, new() { Name = "Soru sor" }).ClickAsync();
        await page.GetByLabel("Sorunuz").FillAsync($"Kargo ücreti {Attack}");
        await page.GetByRole(AriaRole.Button, new() { Name = "Gönder" }).ClickAsync();
        await Expect(page.Locator(".bot").Last).ToContainTextAsync($"Kargo ücreti {Attack} 79 TL");
        await page.GetByText("Kaynaklar (1)").ClickAsync();
        await page.Keyboard.PressAsync("Escape");
        await page.GetByRole(AriaRole.Button, new() { Name = "Yenile" }).ClickAsync();
        await Expect(page.Locator("#questions li")).ToContainTextAsync(Attack);

        // Playwright also looks into the shadow root of the widget.
        Assert.Equal(0, await page.Locator("img").CountAsync());
        Assert.False(await page.EvaluateAsync<bool>("window.hacked === true"));
    }

    private async Task RegisterAsync()
    {
        await page.GotoAsync(url + "/panel/");
        await page.GetByRole(AriaRole.Button, new() { Name = "Hesap açın" }).ClickAsync();
        var form = page.Locator("#register-form");
        await form.GetByLabel("İşletme adı").FillAsync("Test");
        await form.GetByLabel("E-posta").FillAsync($"{Guid.NewGuid():N}@test.example");
        await form.GetByLabel("Şifre").FillAsync(PanelClient.Password);
        await form.GetByRole(AriaRole.Button, new() { Name = "Hesap aç", Exact = true }).ClickAsync();
        await Expect(page.GetByRole(AriaRole.Heading, new() { Name = "Belgeler" })).ToBeVisibleAsync();
        await Expect(page.GetByRole(AriaRole.Button, new() { Name = "Soru sor" })).ToBeVisibleAsync();
    }
}
