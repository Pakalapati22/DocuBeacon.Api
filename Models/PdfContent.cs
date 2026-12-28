namespace DocuBeacon.Api.Models;

/// <summary>Text of one PDF page. Number is 1-based, as shown in a PDF viewer.</summary>
public record PdfPageText(int Number, string Text);

/// <summary>Extracted PDF text. Pages holds only the pages that contain text.</summary>
public record PdfContent(int PageCount, IReadOnlyList<PdfPageText> Pages);
