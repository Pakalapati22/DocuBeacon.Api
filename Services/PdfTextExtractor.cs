using DocuBeacon.Api.Models;
using UglyToad.PdfPig;
using UglyToad.PdfPig.DocumentLayoutAnalysis.TextExtractor;
using UglyToad.PdfPig.Exceptions;

namespace DocuBeacon.Api.Services;

/// <summary>Reads the text of a PDF page by page. Scanned pages have no text and are skipped.</summary>
public class PdfTextExtractor
{
    public PdfContent Extract(Stream pdf, string fileName, CancellationToken cancellationToken = default)
    {
        try
        {
            using var document = PdfDocument.Open(pdf);
            var pages = new List<PdfPageText>();

            foreach (var page in document.GetPages())
            {
                cancellationToken.ThrowIfCancellationRequested();

                // Collapse line breaks and repeated spaces, because the chunker counts words between single spaces.
                var raw = ContentOrderTextExtractor.GetText(page);
                var text = string.Join(' ', raw.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries));
                if (text.Length > 0)
                {
                    pages.Add(new PdfPageText(page.Number, text));
                }
            }

            return new PdfContent(document.NumberOfPages, pages);
        }
        catch (PdfDocumentEncryptedException ex)
        {
            throw new RequestRejectedException(StatusCodes.Status422UnprocessableEntity,
                $"\"{fileName}\" is password protected. Remove the password and upload it again.", ex);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            // PdfPig throws many exception types for malformed files, and all of them mean the same to the caller.
            throw new RequestRejectedException(StatusCodes.Status422UnprocessableEntity,
                $"\"{fileName}\" could not be read. The PDF may be damaged.", ex);
        }
    }
}
