using System.Text;
using UglyToad.PdfPig;
using UglyToad.PdfPig.DocumentLayoutAnalysis.TextExtractor;
using UglyToad.PdfPig.Exceptions;

namespace SupportAssistant.Documents;

/// <summary>Text below one heading, or one PDF page.</summary>
public record TextSection(string? Heading, int? PageNumber, string Text);

/// <summary>A problem with the file itself. The message is shown to the user.</summary>
public class UnreadableDocumentException(string message, Exception? inner = null) : Exception(message, inner);

public static class TextExtractor
{
    public static IReadOnlyList<TextSection> Extract(string fileName, byte[] content)
    {
        var sections = Path.GetExtension(fileName).ToLowerInvariant() switch
        {
            ".pdf" => ReadPdf(content),
            ".md" => SplitByHeadings(DecodeUtf8(content)),
            _ => [new TextSection(null, null, DecodeUtf8(content))]
        };

        // PostgreSQL text columns cannot store the null character, which some PDFs contain.
        var withText = sections
            .Select(s => s with { Text = s.Text.Replace("\0", "").Replace("\r\n", "\n").Trim() })
            .Where(s => s.Text.Length > 0)
            .ToList();

        if (withText.Count == 0)
        {
            throw new UnreadableDocumentException(
                "Belgede metin bulunamadı. Taranmış (resim) PDF'ler desteklenmiyor.");
        }

        return withText;
    }

    private static string DecodeUtf8(byte[] content)
    {
        try
        {
            var text = new UTF8Encoding(false, throwOnInvalidBytes: true).GetString(content);
            return text.TrimStart('\uFEFF');
        }
        catch (DecoderFallbackException e)
        {
            // Guessing the encoding could silently turn Turkish letters into wrong ones.
            throw new UnreadableDocumentException("Metin dosyası UTF-8 olarak kaydedilmeli.", e);
        }
    }

    private static List<TextSection> ReadPdf(byte[] content)
    {
        try
        {
            using var pdf = PdfDocument.Open(content);
            return pdf.GetPages()
                .Select(page => new TextSection(null, page.Number, ContentOrderTextExtractor.GetText(page, true)))
                .ToList();
        }
        catch (PdfDocumentEncryptedException e)
        {
            throw new UnreadableDocumentException("Şifreli PDF okunamaz. Şifreyi kaldırıp tekrar yükleyin.", e);
        }
        catch (Exception e)
        {
            // The library throws many exception types for damaged files, and retrying would not help.
            throw new UnreadableDocumentException("PDF okunamadı. Dosya bozuk olabilir.", e);
        }
    }

    private static List<TextSection> SplitByHeadings(string markdown)
    {
        var sections = new List<TextSection>();
        string? heading = null;
        var body = new StringBuilder();
        var inCodeBlock = false;

        foreach (var line in markdown.Split('\n'))
        {
            if (line.TrimStart().StartsWith("```"))
            {
                inCodeBlock = !inCodeBlock;
            }

            var level = line.TakeWhile(c => c == '#').Count();
            if (!inCodeBlock && level is >= 1 and <= 6 && line.Length > level && line[level] == ' ')
            {
                sections.Add(new TextSection(heading, null, body.ToString()));
                heading = line[level..].Trim();
                body.Clear();
            }
            else
            {
                body.Append(line).Append('\n');
            }
        }

        sections.Add(new TextSection(heading, null, body.ToString()));
        return sections;
    }
}
