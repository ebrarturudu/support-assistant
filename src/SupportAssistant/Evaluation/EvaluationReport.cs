using System.Globalization;
using System.Text;
using SupportAssistant.Chat;
using SupportAssistant.Embeddings;
using SupportAssistant.Search;

namespace SupportAssistant.Evaluation;

public static class EvaluationReport
{
    private static readonly CultureInfo Turkish = CultureInfo.GetCultureInfo("tr-TR");

    public static string Write(
        DateTime time, IReadOnlyList<QuestionResult> results, IEmbeddingProvider embeddings, IChatProvider chat, ChatOptions options)
    {
        var answerable = results.Where(r => r.Question.Answerable).ToList();
        var unanswerable = results.Where(r => !r.Question.Answerable).ToList();
        var text = new StringBuilder();

        text.AppendLine($"# Değerlendirme raporu, {time.ToString("yyyy-MM-dd HH:mm", CultureInfo.InvariantCulture)} UTC").AppendLine();
        if (embeddings is FakeEmbeddingProvider || chat is FakeChatProvider)
        {
            text.AppendLine("> **DİKKAT: SAHTE (FAKE) SAĞLAYICI KULLANILDI.** Bu sayılar gerçek bir modelin başarısını göstermez.")
                .AppendLine("> Fake embedding yalnızca ortak kelimelere bakar, Fake sohbet en iyi parçayı aynen alıntılar.").AppendLine();
        }

        text.AppendLine("## Ayarlar").AppendLine()
            .AppendLine("| Ayar | Değer |").AppendLine("|---|---|")
            .AppendLine($"| Embedding modeli | {Label(embeddings is FakeEmbeddingProvider)}{Cell(embeddings.Model)}, {embeddings.Dimensions} boyut |")
            .AppendLine($"| Sohbet modeli | {Label(chat is FakeChatProvider)}{Cell(chat.Model)} |")
            .AppendLine($"| En düşük benzerlik | {options.MinSimilarity.ToString(Turkish)} |")
            .AppendLine($"| Cevap token sınırı | {options.MaxOutputTokens} |")
            .AppendLine($"| Sorular | {answerable.Count} cevaplanabilir, {unanswerable.Count} cevaplanamaz |").AppendLine();

        text.AppendLine("## Arama").AppendLine()
            .AppendLine($"Cevaplanabilir {answerable.Count} soruda doğru belge ve başlığın ilk {Evaluator.SearchDepth} sonuçtaki yeri.").AppendLine()
            .AppendLine($"| Yöntem | Hit@1 | Hit@5 | MRR@{Evaluator.SearchDepth} |").AppendLine("|---|---|---|---|");
        foreach (var mode in new[] { SearchMode.Vector, SearchMode.Text, SearchMode.Hybrid })
        {
            var metrics = new RetrievalMetrics(answerable.Select(r => r.Ranks[mode]).ToList());
            text.AppendLine($"| {mode} | {Share(metrics.Hits(1), answerable.Count)} | {Share(metrics.Hits(5), answerable.Count)} | {metrics.Mrr.ToString("F3", Turkish)} |");
        }

        text.AppendLine().AppendLine("## Cevap (hibrit arama ile)").AppendLine()
            .AppendLine("| Ölçüt | Sonuç |").AppendLine("|---|---|")
            .AppendLine($"| Doğru \"bulamadım\" (cevaplanamaz sorular) | {Share(unanswerable.Count(r => !r.Answer.Answered), unanswerable.Count)} |")
            .AppendLine($"| Gereksiz \"bulamadım\" (cevaplanabilir sorular, düşük olmalı) | {Share(answerable.Count(r => !r.Answer.Answered), answerable.Count)} |")
            .AppendLine($"| Cevapta beklenen bilgi var | {Share(answerable.Count(r => r.HasExpectedText), answerable.Count)} |")
            .AppendLine($"| Doğru belge kaynak gösterildi | {Share(answerable.Count(r => r.CitesRightDocument), answerable.Count)} |").AppendLine()
            .AppendLine("Beklenen bilgi, belgedeki ifade cevapta aynen aranarak ölçülür. Aynı bilgiyi başka kelimelerle veren doğru bir cevap \"yok\" sayılır,")
            .AppendLine("belgeyi kopyalayan Fake ise avantajlıdır. Bu yüzden cevaplar aşağıdan elle de okunmalıdır.").AppendLine();

        text.AppendLine("## Soru soru sonuçlar").AppendLine()
            .AppendLine("Sıra sütunları doğru parçanın yeridir (V: vektör, M: metin, H: hibrit). Benzerlik, bulunan en yakın parçanındır.").AppendLine()
            .AppendLine("| No | Soru | V | M | H | Benzerlik | Beklenen | Var mı | Cevap |").AppendLine("|---|---|---|---|---|---|---|---|---|");
        foreach (var result in results)
        {
            var question = result.Question;
            var correct = question.Answerable ? result.HasExpectedText : !result.Answer.Answered;
            text.AppendLine($"| {question.Id} | {Cell(question.Question)} | {Rank(result, SearchMode.Vector)} | {Rank(result, SearchMode.Text)} | {Rank(result, SearchMode.Hybrid)} "
                + $"| {result.BestSimilarity?.ToString("F2", Turkish) ?? "–"} | {Cell(question.Expected ?? "(bulamadım)")} | {(correct ? "evet" : "**hayır**")} | {Cell(result.Answer.Answer)} |");
        }

        return text.ToString();
    }

    private static string Label(bool fake) => fake ? "FAKE: " : "";

    private static string Rank(QuestionResult result, SearchMode mode) => result.Ranks[mode]?.ToString() ?? "–";

    private static string Share(int count, int total) =>
        total == 0 ? "–" : $"{count}/{total} (%{(100.0 * count / total).ToString("F0", Turkish)})";

    private static string Cell(string text) => text.Replace("|", "\\|").ReplaceLineEndings(" ");
}
