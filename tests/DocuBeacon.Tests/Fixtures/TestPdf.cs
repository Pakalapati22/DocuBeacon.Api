using UglyToad.PdfPig.Content;
using UglyToad.PdfPig.Core;
using UglyToad.PdfPig.Fonts.Standard14Fonts;
using UglyToad.PdfPig.Writer;

namespace DocuBeacon.Tests.Fixtures;

/// <summary>Builds small PDFs in memory, so the tests need no sample files.</summary>
public static class TestPdf
{
    /// <summary>Creates one page per string. An empty string makes a page without text, like a scan.</summary>
    public static byte[] Create(params string[] pages)
    {
        var builder = new PdfDocumentBuilder();
        var font = builder.AddStandard14Font(Standard14Font.Helvetica);

        foreach (var text in pages)
        {
            var page = builder.AddPage(PageSize.A4);
            var y = 780;
            foreach (var line in text.Split('\n', StringSplitOptions.RemoveEmptyEntries))
            {
                page.AddText(line, 11, new PdfPoint(40, y), font);
                y -= 16;
            }
        }

        return builder.Build();
    }
}
