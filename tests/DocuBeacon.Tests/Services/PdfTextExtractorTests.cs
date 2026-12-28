using DocuBeacon.Api.Services;
using DocuBeacon.Tests.Fixtures;

namespace DocuBeacon.Tests.Services;

public class PdfTextExtractorTests
{
    private readonly PdfTextExtractor _extractor = new();

    [Fact]
    public void Extracts_the_text_of_each_page_with_its_number()
    {
        using var pdf = new MemoryStream(TestPdf.Create("Alpha is on the first page.", "Beta is on the second page."));

        var content = _extractor.Extract(pdf, "test.pdf");

        Assert.Equal(2, content.PageCount);
        Assert.Equal([(1, "Alpha is on the first page."), (2, "Beta is on the second page.")],
            content.Pages.Select(p => (p.Number, p.Text)));
    }

    [Fact]
    public void Joins_lines_with_single_spaces_so_the_chunker_can_count_words()
    {
        using var pdf = new MemoryStream(TestPdf.Create("First line\nsecond line"));

        Assert.Equal("First line second line", _extractor.Extract(pdf, "test.pdf").Pages.Single().Text);
    }

    [Fact]
    public void Skips_pages_without_text_and_keeps_the_real_page_numbers()
    {
        using var pdf = new MemoryStream(TestPdf.Create("Cover", "", "Third"));

        var content = _extractor.Extract(pdf, "test.pdf");

        Assert.Equal(3, content.PageCount);
        Assert.Equal([1, 3], content.Pages.Select(p => p.Number));
    }

    [Fact]
    public void Rejects_a_damaged_file_with_status_422()
    {
        using var pdf = new MemoryStream("%PDF-1.7 this is not really a PDF"u8.ToArray());

        var error = Assert.Throws<RequestRejectedException>(() => _extractor.Extract(pdf, "broken.pdf"));

        Assert.Equal(422, error.StatusCode);
        Assert.Contains("broken.pdf", error.Message);
    }
}
