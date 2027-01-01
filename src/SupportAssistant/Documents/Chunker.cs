using System.Text.RegularExpressions;

namespace SupportAssistant.Documents;

public record TextChunk(string? Heading, int? PageNumber, string Text);

/// <summary>
/// Splits sections into pieces small enough to search and quote. Never mixes two sections,
/// prefers paragraph ends, then sentence ends, then spaces.
/// </summary>
public static partial class Chunker
{
    public const int MaxLength = 1000;
    public const int Overlap = 150;

    // Leaves room for the overlap and the separator in front of a piece.
    private const int MaxPieceLength = MaxLength - Overlap - 2;

    public static IReadOnlyList<TextChunk> Split(IEnumerable<TextSection> sections) =>
        sections.SelectMany(s => SplitText(s.Text).Select(text => new TextChunk(s.Heading, s.PageNumber, text)))
            .ToList();

    private static IEnumerable<string> SplitText(string text)
    {
        var current = "";
        foreach (var (separator, piece) in Pieces(text))
        {
            if (current.Length > 0 && current.Length + separator.Length + piece.Length > MaxLength)
            {
                yield return current;
                // Repeats the end of the previous chunk, so a fact on the border stays readable.
                current = Tail(current);
            }

            current = current.Length == 0 ? piece : current + separator + piece;
        }

        if (current.Length > 0)
        {
            yield return current;
        }
    }

    private static IEnumerable<(string Separator, string Piece)> Pieces(string text)
    {
        foreach (var paragraph in ParagraphBreak().Split(text).Select(p => p.Trim()).Where(p => p.Length > 0))
        {
            if (paragraph.Length <= MaxPieceLength)
            {
                yield return ("\n\n", paragraph);
                continue;
            }

            var separator = "\n\n";
            foreach (var sentence in SentenceBreak().Split(paragraph).SelectMany(SplitLongSentence))
            {
                yield return (separator, sentence);
                separator = " ";
            }
        }
    }

    private static IEnumerable<string> SplitLongSentence(string sentence)
    {
        while (sentence.Length > MaxPieceLength)
        {
            var space = sentence.LastIndexOf(' ', MaxPieceLength - 1);
            var end = space > 0 ? space : MaxPieceLength;
            yield return sentence[..end];
            sentence = sentence[end..].TrimStart();
        }

        if (sentence.Length > 0)
        {
            yield return sentence;
        }
    }

    private static string Tail(string text)
    {
        if (text.Length <= Overlap)
        {
            return text;
        }

        var tail = text[^Overlap..];
        var space = tail.IndexOfAny([' ', '\n']);
        // Without a space the cut would be in the middle of a word, so no overlap is better.
        return space < 0 ? "" : tail[space..].Trim();
    }

    [GeneratedRegex(@"\n\s*\n")]
    private static partial Regex ParagraphBreak();

    [GeneratedRegex(@"(?<=[.!?])\s+")]
    private static partial Regex SentenceBreak();
}
