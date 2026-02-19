using System.IO;
using KDPVolumeFormatter.Core.Models;
using QuestPDF.Fluent;
using QuestPDF.Helpers;
using QuestPDF.Infrastructure;

namespace KDPVolumeFormatter.Services;

/// <summary>
/// Generates a print-ready cover PDF (front + spine + back) with bleed for KDP.
/// </summary>
public static class CoverPdfService
{
    private const float PointsPerInch = 72f;
    private const float BleedInches = 0.125f;
    private const double WhitePaperInchesPerPage = 0.002252;
    private const double SpineCoverFactor = 0.06;

    public static void Export(string coverImagePath, string outputPdfPath, TrimSize trimSize, int estimatedPageCount)
    {
        if (!File.Exists(coverImagePath))
            throw new FileNotFoundException("Cover image not found.", coverImagePath);

        QuestPDF.Settings.License = LicenseType.Community;
        var (trimW, trimH) = GetTrimSizeInches(trimSize);
        var spineInches = (estimatedPageCount * WhitePaperInchesPerPage) + SpineCoverFactor;
        var totalWidthInches = (trimW + BleedInches * 2) * 2 + spineInches;
        var totalHeightInches = trimH + BleedInches * 2;
        var widthPt = (float)totalWidthInches * PointsPerInch;
        var heightPt = (float)totalHeightInches * PointsPerInch;

        Document.Create(container =>
        {
            container.Page(page =>
            {
                page.Size(widthPt, heightPt);
                page.Margin(0);
                page.Content().Layers(layers =>
                {
                    layers.Layer().Width(widthPt).Height(heightPt).AlignCenter().AlignMiddle()
                        .Image(coverImagePath).FitArea();
                });
            });
        }).GeneratePdf(outputPdfPath);
    }

    public static double GetSpineWidthInches(int estimatedPageCount)
    {
        return (estimatedPageCount * WhitePaperInchesPerPage) + SpineCoverFactor;
    }

    public static (double width, double height) GetTrimSizeInches(TrimSize trim)
    {
        return trim switch
        {
            TrimSize.FiveByEight => (5, 8),
            TrimSize.FiveFiveByEightFive => (5.5, 8.5),
            TrimSize.SixByNine => (6, 9),
            _ => (8.5, 11)
        };
    }
}
