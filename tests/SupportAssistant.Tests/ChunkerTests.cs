using SupportAssistant.Documents;

namespace SupportAssistant.Tests;

public class ChunkerTests
{
    private static IReadOnlyList<TextChunk> Split(string text) => Chunker.Split([new TextSection("Başlık", 3, text)]);

    [Fact]
    public void Short_sections_stay_whole_and_keep_their_source()
    {
        Assert.Equal(new TextChunk("Başlık", 3, "Bir.\n\nİki."), Assert.Single(Split("Bir.\n\nİki.")));
    }

    [Fact]
    public void Sections_are_never_mixed()
    {
        var chunks = Chunker.Split([new TextSection("A", null, "a"), new TextSection("B", null, "b")]);

        Assert.Equal([new TextChunk("A", null, "a"), new TextChunk("B", null, "b")], chunks);
    }

    [Fact]
    public void Breaks_between_paragraphs_and_repeats_the_end()
    {
        var first = string.Join(' ', Enumerable.Range(0, 100).Select(i => $"bir{i}"));
        var second = string.Join(' ', Enumerable.Range(0, 100).Select(i => $"iki{i}"));

        var chunks = Split($"{first}\n\n{second}");

        Assert.Equal(2, chunks.Count);
        Assert.Equal(first, chunks[0].Text);
        Assert.EndsWith($"bir99\n\n{second}", chunks[1].Text);
        Assert.InRange(chunks[1].Text.Length - second.Length, 50, Chunker.Overlap + 2);
    }

    [Fact]
    public void Long_paragraphs_break_after_a_sentence()
    {
        var chunks = Split(string.Join(' ', Enumerable.Range(0, 200).Select(i => $"Bu {i}. örnek cümledir.")));

        Assert.True(chunks.Count > 1);
        Assert.All(chunks, c => Assert.InRange(c.Text.Length, 1, Chunker.MaxLength));
        Assert.All(chunks, c => Assert.EndsWith(".", c.Text));
    }

    [Fact]
    public void Text_without_spaces_is_still_split_completely()
    {
        var chunks = Split(new string('x', 5000));

        Assert.All(chunks, c => Assert.InRange(c.Text.Length, 1, Chunker.MaxLength));
        Assert.Equal(5000, chunks.Sum(c => c.Text.Length));
    }

    [Fact]
    public void Hash_signs_in_code_blocks_are_not_headings()
    {
        var sections = TextExtractor.Extract("a.md", "# Kurulum\n```\n# yorum\n```\n"u8.ToArray());

        Assert.Equal("Kurulum", Assert.Single(sections).Heading);
    }
}
