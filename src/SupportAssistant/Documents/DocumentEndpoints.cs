using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using SupportAssistant.Accounts;
using SupportAssistant.Data;

namespace SupportAssistant.Documents;

public static class DocumentEndpoints
{
    public const int MaxFileBytes = 5 * 1024 * 1024;
    public const int MaxDocumentsPerTenant = 100;

    // The request is slightly larger than the file because of the multipart headers.
    private const int MaxRequestBytes = MaxFileBytes + 64 * 1024;

    private static readonly string[] AllowedExtensions = [".pdf", ".txt", ".md"];

    public static void MapDocumentEndpoints(this IEndpointRouteBuilder app)
    {
        var documents = app.MapGroup("/api/documents")
            .RequireAuthorization()
            .AddEndpointFilter<CsrfFilter>();

        documents.MapGet("/", ListAsync);
        documents.MapPost("/", UploadAsync).WithMetadata(new RequestSizeLimitAttribute(MaxRequestBytes));
        documents.MapDelete("/{id:guid}", DeleteAsync);
    }

    private static async Task<IResult> ListAsync(AppDbContext db, CancellationToken cancel) =>
        // Selects columns explicitly to avoid loading the file contents.
        Results.Ok(await db.Documents
            .OrderByDescending(d => d.CreatedAt)
            .Select(d => new { d.Id, d.FileName, d.SizeBytes, Status = d.Status.ToString(), d.Error, d.CreatedAt })
            .ToListAsync(cancel));

    // Reads the form by hand instead of binding IFormFile, to control the error for oversized requests.
    private static async Task<IResult> UploadAsync(
        HttpRequest request, AppDbContext db, CurrentTenant tenant, CancellationToken cancel)
    {
        if (request.ContentLength > MaxRequestBytes)
        {
            return TooLarge();
        }

        if (!request.HasFormContentType)
        {
            return Invalid("Bir dosya seçin.");
        }

        IFormFile? file;
        try
        {
            file = (await request.ReadFormAsync(cancel)).Files.GetFile("file");
        }
        catch (BadHttpRequestException e) when (e.StatusCode == StatusCodes.Status413PayloadTooLarge)
        {
            return TooLarge();
        }
        catch (InvalidDataException)
        {
            return Invalid("Yükleme isteği okunamadı.");
        }

        if (file is null)
        {
            return Invalid("Bir dosya seçin.");
        }

        if (file.Length > MaxFileBytes)
        {
            return TooLarge();
        }

        if (file.Length == 0)
        {
            return Invalid("Dosya boş.");
        }

        // Some browsers send a full path as the file name.
        var fileName = Path.GetFileName(file.FileName.Replace('\\', '/'));
        if (!AllowedExtensions.Contains(Path.GetExtension(fileName).ToLowerInvariant()))
        {
            return Invalid("Yalnızca PDF, TXT ve MD dosyaları yüklenebilir.");
        }

        if (fileName.Length > 200)
        {
            return Invalid("Dosya adı en çok 200 karakter olabilir.");
        }

        if (await db.Documents.CountAsync(cancel) >= MaxDocumentsPerTenant)
        {
            return Invalid($"En çok {MaxDocumentsPerTenant} belge yüklenebilir.");
        }

        using var content = new MemoryStream((int)file.Length);
        await file.CopyToAsync(content, cancel);
        var document = new Document
        {
            TenantId = tenant.Id!.Value,
            FileName = fileName,
            Content = content.ToArray(),
            SizeBytes = (int)file.Length
        };
        db.Documents.Add(document);
        await db.SaveChangesAsync(cancel);

        // 202: stored, but processed later by DocumentProcessor.
        return Results.Accepted(value: new { document.Id });
    }

    // Another tenant's document gives the same 404 as a missing one, because of the query filter.
    private static async Task<IResult> DeleteAsync(Guid id, AppDbContext db, CancellationToken cancel) =>
        await db.Documents.Where(d => d.Id == id).ExecuteDeleteAsync(cancel) == 0
            ? Results.NotFound()
            : Results.NoContent();

    private static IResult Invalid(string message) => Results.Problem(message, statusCode: 400);

    private static IResult TooLarge() => Results.Problem("Dosya en çok 5 MB olabilir.", statusCode: 413);
}
