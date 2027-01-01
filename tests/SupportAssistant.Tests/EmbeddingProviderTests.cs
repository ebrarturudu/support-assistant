using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using SupportAssistant.Embeddings;
using SupportAssistant.Llm;

namespace SupportAssistant.Tests;

public class EmbeddingProviderTests
{
    private static CancellationToken Cancel => TestContext.Current.CancellationToken;

    [Fact]
    public async Task Fake_vectors_are_repeatable_and_closer_for_related_words()
    {
        var vectors = await new FakeEmbeddingProvider().EmbedAsync(
            ["iade süresi", "iade süresi", "İADE süreleri", "kargo takibi", "?"], Cancel);

        Assert.Equal(vectors[0], vectors[1]);
        Assert.True(Dot(vectors[0], vectors[2]) > Dot(vectors[0], vectors[3]));
        Assert.All(vectors, v => Assert.Equal(1, Dot(v, v), precision: 4));
    }

    [Fact]
    public async Task Compatible_provider_sends_batches_and_restores_the_order()
    {
        var requests = new List<(string Url, JsonElement Body)>();
        var provider = Create(async request =>
        {
            var body = await request.Content!.ReadFromJsonAsync<JsonElement>(Cancel);
            requests.Add((request.RequestUri!.ToString(), body));
            // Answers in reverse order; each vector repeats the number from the text.
            return new
            {
                data = body.GetProperty("input").EnumerateArray()
                    .Select((text, index) => new { index, embedding = new[] { float.Parse(text.GetString()!), 0 } })
                    .Reverse()
            };
        });

        var vectors = await provider.EmbedAsync(Enumerable.Range(0, 70).Select(i => i.ToString()).ToList(), Cancel);

        Assert.Equal(Enumerable.Range(0, 70).Select(i => (float)i), vectors.Select(v => v[0]));
        Assert.Equal(2, requests.Count);
        Assert.Equal("https://llm.example/v1/embeddings", requests[0].Url);
        Assert.Equal("test-model", requests[0].Body.GetProperty("model").GetString());
    }

    [Fact]
    public async Task Compatible_provider_rejects_wrong_answers()
    {
        var wrongSize = Create(_ => Task.FromResult<object>(new { data = new[] { new { index = 0, embedding = new[] { 1f } } } }));
        var missing = Create(_ => Task.FromResult<object>(new { data = Array.Empty<object>() }));

        Assert.Contains("1 dimensions",
            (await Assert.ThrowsAsync<LlmResponseException>(() => wrongSize.EmbedAsync(["a"], Cancel))).Message);
        await Assert.ThrowsAsync<LlmResponseException>(() => missing.EmbedAsync(["a"], Cancel));
    }

    [Theory]
    [InlineData("OpenAiCompatible")]
    [InlineData("Unknown")]
    public void Incomplete_settings_stop_the_startup(string provider)
    {
        var configuration = new ConfigurationBuilder()
            .AddInMemoryCollection([new("Embedding:Provider", provider)]).Build();

        Assert.Throws<InvalidOperationException>(() => new ServiceCollection().AddEmbeddings(configuration));
    }

    private static float Dot(float[] a, float[] b) => a.Zip(b, (x, y) => x * y).Sum();

    private static OpenAiCompatibleEmbeddingProvider Create(Func<HttpRequestMessage, Task<object>> answer) =>
        new(new HttpClient(new StubHandler(answer)) { BaseAddress = new Uri("https://llm.example/v1/") },
            Options.Create(new EmbeddingOptions { Model = "test-model", Dimensions = 2 }));

    private class StubHandler(Func<HttpRequestMessage, Task<object>> answer) : HttpMessageHandler
    {
        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancel) =>
            new(HttpStatusCode.OK) { Content = JsonContent.Create(await answer(request)) };
    }
}
