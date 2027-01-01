using Npgsql;
using SupportAssistant.Evaluation;

namespace SupportAssistant.Tests;

public sealed class EvaluationTests(TestApp app) : IDisposable
{
    private readonly string folder = Directory.CreateTempSubdirectory("evaluation-test").FullName;

    private static CancellationToken Cancel => TestContext.Current.CancellationToken;

    [Fact]
    public void Retrieval_metrics_follow_their_definition()
    {
        var metrics = new RetrievalMetrics([1, 2, 5, null]);

        Assert.Equal(1, metrics.Hits(1));
        Assert.Equal(3, metrics.Hits(5));
        Assert.Equal((1 + 1 / 2.0 + 1 / 5.0) / 4, metrics.Mrr, precision: 10);
    }

    [Theory]
    [InlineData("Ürünleri 30 GÜN içinde iade edebilirsiniz.", "30 gün", true)]
    [InlineData("Teslimat 1 – 3 iş günü sürer.", "1-3 iş günü", true)]
    [InlineData("YALNIZCA TÜRKİYE içine", "yalnızca Türkiye", true)]
    [InlineData("Bir ay içinde iade edebilirsiniz.", "30 gün", false)]
    public void Expected_text_ignores_only_case_spacing_and_dashes(string answer, string expected, bool found)
    {
        Assert.Equal(found, AnswerCheck.Contains(answer, expected));
    }

    [Fact]
    public async Task Command_writes_a_report_that_is_labelled_as_fake()
    {
        await WriteQuestionsAsync();

        var (exitCode, output) = await RunAsync();

        Assert.Equal(0, exitCode);
        var file = Assert.Single(Directory.GetFiles(Path.Combine(folder, "raporlar")));
        Assert.EndsWith("-fake.md", file);
        var report = await File.ReadAllTextAsync(file, Cancel);
        Assert.Contains("SAHTE (FAKE) SAĞLAYICI KULLANILDI", report);
        Assert.Contains("FAKE: fake-v2, 2048 boyut", report);
        Assert.Contains("| Hybrid | 1/1 (%100) | 1/1 (%100) | 1,000 |", report);
        Assert.Contains("| Doğru \"bulamadım\" (cevaplanamaz sorular) | 1/1 (%100) |", report);
        Assert.Contains("| Cevapta beklenen bilgi var | 1/1 (%100) |", report);
        Assert.Contains("DİKKAT", output);
    }

    [Fact]
    public async Task Paid_models_need_a_confirmation()
    {
        await WriteQuestionsAsync();

        // The address does not exist, so the test would fail if anything was sent.
        var (exitCode, output) = await RunAsync(
            "--Chat:Provider=OpenAiCompatible", "--Chat:BaseUrl=https://llm.invalid/v1", "--Chat:Model=test-model", "--Chat:ApiKey=gizli-anahtar");

        Assert.Equal(1, exitCode);
        Assert.Contains("0 embedding (fake-v2) ve 2 sohbet (test-model)", output);
        Assert.DoesNotContain("gizli-anahtar", output);
        Assert.False(Directory.Exists(Path.Combine(folder, "raporlar")));
    }

    private Task WriteQuestionsAsync() => File.WriteAllTextAsync(Path.Combine(folder, "sorular.json"),
        """
        [
          {"id": "1", "soru": "Kargo ücreti ne kadar?", "cevaplanabilir": true, "belge": "kargo.md", "baslik": "Kargo ücreti", "beklenen": "79 TL"},
          {"id": "2", "soru": "Yarın hava nasıl olacak?", "cevaplanabilir": false, "belge": null, "baslik": null, "beklenen": null}
        ]
        """, Cancel);

    private async Task<(int ExitCode, string Output)> RunAsync(params string[] settings)
    {
        // An own name per test: the command deletes and creates its database.
        var connection = new NpgsqlConnectionStringBuilder(app.Database.GetConnectionString()) { Database = $"t{Guid.NewGuid():N}" };
        var output = new StringWriter();
        var exitCode = await EvaluationCommand.RunAsync(
            ["evaluate", folder, $"--ConnectionStrings:Default={connection.ConnectionString}", .. settings], output);
        return (exitCode, output.ToString());
    }

    public void Dispose() => Directory.Delete(folder, recursive: true);
}
