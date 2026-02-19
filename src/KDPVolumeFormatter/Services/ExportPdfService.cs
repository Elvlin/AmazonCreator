using System.Collections.Generic;
using System.IO;
using System.Linq;
using KDPVolumeFormatter.Core.Models;
using KDPVolumeFormatter.Core.Services;
using QuestPDF.Fluent;
using QuestPDF.Helpers;
using QuestPDF.Infrastructure;

namespace KDPVolumeFormatter.Services;

public static class ExportPdfService
{
    private const float PointsPerInch = 72f;

    public static void Export(Project project, string outputFilePath, bool includeFrontMatter = true, bool includeBackMatter = true, bool includeToc = true)
    {
        QuestPDF.Settings.License = LicenseType.Community;
        var print = project.FormatProfiles?.Print ?? new PrintProfile();
        var fontName = print.FontName ?? "Times New Roman";
        var fontSizePt = print.FontSizePt > 0 ? print.FontSizePt : 12;
        var (widthPt, heightPt) = GetTrimSizePoints(print.TrimSize);
        var marginPt = (float)((print.OutsideMarginInches > 0 ? print.OutsideMarginInches : 0.5) * PointsPerInch);
        var topMarginPt = (float)((print.TopMarginInches > 0 ? print.TopMarginInches : 0.5) * PointsPerInch);
        var bottomMarginPt = (float)((print.BottomMarginInches > 0 ? print.BottomMarginInches : 0.5) * PointsPerInch);
        var lineHeight = print.LineSpacing == LineSpacingKind.Double ? 2f : (print.LineSpacing == LineSpacingKind.OnePointFifteen ? 1.15f : 1.25f);

        var chapters = project.Chapters.Where(c => !c.Excluded).OrderBy(c => c.Order).ToList();
        var chapterImages = (project.Images ?? new List<ImageAsset>())
            .Where(i => i.Scope == ImageScope.Chapter && !string.IsNullOrWhiteSpace(i.ScopeId) && !string.IsNullOrWhiteSpace(i.ImagePath) && File.Exists(i.ImagePath))
            .GroupBy(i => i.ScopeId!)
            .ToDictionary(g => g.Key, g => g.Select(x => x.ImagePath!).ToList());
        var front = includeFrontMatter ? FrontBackMatterService.GetFrontMatter(project, includeToc) : null;
        var back = includeBackMatter ? FrontBackMatterService.GetBackMatter(project) : null;

        Document.Create(container =>
        {
            var pageNum = 0;

            if (front != null)
            {
                container.Page(page =>
                {
                    page.Size(widthPt, heightPt);
                    page.Margin(marginPt);
                    page.DefaultTextStyle(x => x.FontFamily(fontName).FontSize(fontSizePt));
                    page.Content().Column(col =>
                    {
                        col.Item().PaddingTop(heightPt * 0.3f).AlignCenter().Text(front.TitlePageTitle).FontSize(fontSizePt + 6).Bold();
                        col.Item().PaddingTop(24).AlignCenter().Text(front.TitlePageAuthor).FontSize(fontSizePt);
                    });
                });
                pageNum++;

                container.Page(p =>
                {
                    p.Size(widthPt, heightPt);
                    p.Margin(marginPt);
                    p.DefaultTextStyle(x => x.FontFamily(fontName).FontSize(fontSizePt - 2));
                    p.Content().Column(col =>
                    {
                        col.Item().Text(front.CopyrightText);
                        if (!string.IsNullOrEmpty(front.Dedication))
                        {
                            col.Item().PaddingTop(topMarginPt * 2).AlignCenter().Text(front.Dedication).Italic();
                        }
                    });
                });
                pageNum++;

                if (includeToc && front.TocEntries.Count > 0)
                {
                    container.Page(p =>
                    {
                        p.Size(widthPt, heightPt);
                        p.Margin(marginPt);
                        p.DefaultTextStyle(x => x.FontFamily(fontName).FontSize(fontSizePt));
                        p.Header().Text("Contents").Bold();
                        p.Content().Column(col =>
                        {
                            for (int i = 0; i < front.TocEntries.Count; i++)
                            {
                                var (title, _) = front.TocEntries[i];
                                col.Item().Text($"{i + 1}. {title}");
                            }
                        });
                    });
                    pageNum++;
                }
            }

            foreach (var ch in chapters)
            {
                var chapterTitle = ch.Title ?? "Chapter";
                var text = ch.CleanText ?? ch.RawText ?? "";
                var paras = text.Replace("\r\n", "\n").Replace("\r", "\n").Split(new[] { "\n\n" }, StringSplitOptions.None);

                container.Page(page =>
                {
                    page.Size(widthPt, heightPt);
                    page.Margin(marginPt);
                    page.DefaultTextStyle(x => x.FontFamily(fontName).FontSize(fontSizePt).LineHeight(lineHeight));
                    if (print.HeadersEnabled)
                        page.Header().Text(chapterTitle).Bold();
                    if (print.FootersEnabled && print.PageNumbersEnabled)
                        page.Footer().AlignCenter().Text(x => x.CurrentPageNumber());
                    page.Content().Column(column =>
                    {
                        if (!string.IsNullOrWhiteSpace(ch.ChapterId) && chapterImages.TryGetValue(ch.ChapterId, out var imagePaths))
                        {
                            foreach (var img in imagePaths)
                                column.Item().PaddingBottom(10).Image(img).FitWidth();
                        }
                        column.Item().PaddingBottom(12).Text(chapterTitle).FontSize(fontSizePt + 2).Bold();
                        foreach (var p in paras)
                        {
                            var t = p.Trim();
                            if (string.IsNullOrEmpty(t)) continue;
                            var isSceneBreak = t.Contains("* * *") || t.Contains("\u2666");
                            if (isSceneBreak)
                                column.Item().AlignCenter().Text(t).Italic();
                            else
                                column.Item().Text(t);
                        }
                    });
                });
            }

            if (back != null && (!string.IsNullOrEmpty(back.AuthorNote) || !string.IsNullOrEmpty(back.AlsoBy)))
            {
                container.Page(page =>
                {
                    page.Size(widthPt, heightPt);
                    page.Margin(marginPt);
                    page.DefaultTextStyle(x => x.FontFamily(fontName).FontSize(fontSizePt).LineHeight(lineHeight));
                    page.Content().Column(col =>
                    {
                        if (!string.IsNullOrEmpty(back.AuthorNote))
                        {
                            col.Item().PaddingBottom(8).Text("About the Author").FontSize(fontSizePt + 2).Bold();
                            col.Item().Text(back.AuthorNote);
                            col.Item().PaddingTop(24);
                        }
                        if (!string.IsNullOrEmpty(back.AlsoBy))
                        {
                            col.Item().PaddingBottom(8).Text("Also By").FontSize(fontSizePt + 2).Bold();
                            col.Item().Text(back.AlsoBy);
                        }
                    });
                });
            }
        }).GeneratePdf(outputFilePath);
    }

    private static (float width, float height) GetTrimSizePoints(TrimSize trim)
    {
        return trim switch
        {
            TrimSize.FiveByEight => (5f * PointsPerInch, 8f * PointsPerInch),
            TrimSize.FiveFiveByEightFive => (5.5f * PointsPerInch, 8.5f * PointsPerInch),
            TrimSize.SixByNine => (6f * PointsPerInch, 9f * PointsPerInch),
            _ => (8.5f * PointsPerInch, 11f * PointsPerInch)
        };
    }
}
