using UglyToad.PdfPig.Content;
using UglyToad.PdfPig.Core;
using UglyToad.PdfPig.Fonts.Standard14Fonts;
using UglyToad.PdfPig.Writer;

namespace ChipDocs.Tests.Infrastructure;

/// <summary>Builds small real PDFs for import tests.</summary>
public static class TestPdf
{
    /// <param name="title">Set large on page 1, like a cover-page title.</param>
    /// <param name="lines">Body text on page 1. Include something unique so each PDF has its own hash.</param>
    public static byte[] Create(string title, params string[] lines)
    {
        var builder = new PdfDocumentBuilder();
        var font = builder.AddStandard14Font(Standard14Font.Helvetica);
        var page = builder.AddPage(PageSize.A4);

        page.AddText(title, 24, new PdfPoint(50, 760), font);
        var y = 720.0;
        foreach (var line in lines)
        {
            page.AddText(line, 11, new PdfPoint(50, y), font);
            y -= 18;
        }

        var second = builder.AddPage(PageSize.A4);
        second.AddText("Electrical characteristics and pin descriptions.", 11, new PdfPoint(50, 760), font);

        return builder.Build();
    }
}
