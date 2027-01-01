using System.Net;
using System.Text;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using SupportAssistant.Data;
using SupportAssistant.Documents;
using UglyToad.PdfPig.Content;
using UglyToad.PdfPig.Core;
using UglyToad.PdfPig.Fonts.Standard14Fonts;
using UglyToad.PdfPig.Writer;

namespace SupportAssistant.Tests;

public class DocumentTests(TestApp app)
{
    private static CancellationToken Cancel => TestContext.Current.CancellationToken;

    [Fact]
    public async Task Demo_documents_are_split_by_heading()
    {
        var client = await PanelClient.RegisteredAsync(app);
        foreach (var path in Directory.GetFiles(Path.Combine(AppContext.BaseDirectory, "demo-veri", "mavi-raf")))
        {
            (await client.UploadAsync(Path.GetFileName(path), await File.ReadAllBytesAsync(path, Cancel)))
                .EnsureSuccessStatusCode();
        }

        var documents = await client.WaitUntilProcessedAsync();

        Assert.Equal(5, documents.Count);
        Assert.All(documents, d => Assert.Equal("Ready", d.Status));
        var returns = await ChunksAsync(documents.Single(d => d.FileName == "iade-ve-degisim.md").Id);
        Assert.Equal(
            ["İade süresi", "İade edilemeyen ürünler", "İade kargo ücreti", "Para iadesi", "Değişim"],
            returns.Select(c => c.Heading));
        Assert.StartsWith("Ürünler teslim tarihinden itibaren 30 gün", returns[0].Text);
    }

    [Fact]
    public async Task Pdf_chunks_keep_their_page_number()
    {
        var client = await PanelClient.RegisteredAsync(app);

        var document = await client.UploadAndProcessAsync("kilavuz.pdf", CreatePdf("First page text", "Second page text"));

        Assert.Equal("Ready", document.Status);
        var chunks = await ChunksAsync(document.Id);
        Assert.Equal([(1, "First page text"), (2, "Second page text")], chunks.Select(c => (c.PageNumber!.Value, c.Text)));
    }

    [Fact]
    public async Task Deleting_a_document_deletes_its_chunks()
    {
        var client = await PanelClient.RegisteredAsync(app);
        var document = await client.UploadAndProcessAsync("a.txt", "Metin."u8.ToArray());
        Assert.Single(await ChunksAsync(document.Id));

        var response = await client.SendAsync(HttpMethod.Delete, $"/api/documents/{document.Id}");

        Assert.Equal(HttpStatusCode.NoContent, response.StatusCode);
        Assert.Empty(await client.ListAsync());
        Assert.Empty(await ChunksAsync(document.Id));
    }

    [Theory]
    [InlineData("bos.txt", 0, HttpStatusCode.BadRequest, "Dosya boş")]
    [InlineData("program.exe", 10, HttpStatusCode.BadRequest, "Yalnızca PDF, TXT ve MD")]
    [InlineData("sinirda.txt", DocumentEndpoints.MaxFileBytes, HttpStatusCode.Accepted, "")]
    [InlineData("buyuk.txt", DocumentEndpoints.MaxFileBytes + 1, HttpStatusCode.RequestEntityTooLarge, "en çok 5 MB")]
    [InlineData("cok-buyuk.txt", DocumentEndpoints.MaxFileBytes * 2, HttpStatusCode.RequestEntityTooLarge, "en çok 5 MB")]
    public async Task Upload_checks_type_and_size(string fileName, int size, HttpStatusCode status, string message)
    {
        var client = await PanelClient.RegisteredAsync(app);
        // Spaces, so that the accepted file does not create thousands of chunks.
        var content = new byte[size];
        Array.Fill(content, (byte)' ');

        var response = await client.UploadAsync(fileName, content);

        Assert.Equal(status, response.StatusCode);
        Assert.Contains(message, await response.Content.ReadAsStringAsync(Cancel));
    }

    public static TheoryData<string, byte[], string> UnreadableFiles => new()
    {
        { "bozuk.pdf", "%PDF-1.7 this is not really a pdf"u8.ToArray(), "PDF okunamadı" },
        { "taranmis.pdf", CreatePdf(""), "metin bulunamadı" },
        { "bosluk.txt", " \n\n "u8.ToArray(), "metin bulunamadı" },
        { "eski-kodlama.txt", [0x73, 0xFC, 0x72, 0x65], "UTF-8" }
    };

    [Theory]
    [MemberData(nameof(UnreadableFiles), DisableDiscoveryEnumeration = true)]
    public async Task Unreadable_files_fail_with_an_explanation(string fileName, byte[] content, string message)
    {
        var client = await PanelClient.RegisteredAsync(app);

        var document = await client.UploadAndProcessAsync(fileName, content);

        Assert.Equal("Failed", document.Status);
        Assert.Contains(message, document.Error);
    }

    [Theory]
    [InlineData(1, "Ready")]
    [InlineData(DocumentProcessor.MaxAttempts, "Failed")]
    public async Task Interrupted_documents_are_retried_a_limited_number_of_times(int attempts, string expected)
    {
        var client = await PanelClient.RegisteredAsync(app);
        using (var scope = app.Services.CreateScope())
        {
            // The state that a crash in the middle of processing leaves behind.
            var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            db.Documents.Add(new Document
            {
                TenantId = await db.Users.Where(u => u.Email == client.Email).Select(u => u.TenantId).SingleAsync(Cancel),
                FileName = "yarim.txt",
                Content = "Metin."u8.ToArray(),
                Status = DocumentStatus.Processing,
                Attempts = attempts
            });
            await db.SaveChangesAsync(Cancel);
        }

        Assert.Equal(expected, Assert.Single(await client.WaitUntilProcessedAsync()).Status);
    }

    private async Task<List<DocumentChunk>> ChunksAsync(Guid documentId)
    {
        using var scope = app.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        return await db.Chunks.IgnoreQueryFilters()
            .Where(c => c.DocumentId == documentId).OrderBy(c => c.Position).ToListAsync(Cancel);
    }

    private static byte[] CreatePdf(params string[] pages)
    {
        var builder = new PdfDocumentBuilder();
        var font = builder.AddStandard14Font(Standard14Font.Helvetica);
        foreach (var text in pages)
        {
            var page = builder.AddPage(PageSize.A4);
            if (text.Length > 0)
            {
                page.AddText(text, 12, new PdfPoint(50, 700), font);
            }
        }

        return builder.Build();
    }
}
