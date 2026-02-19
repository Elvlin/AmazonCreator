using System.IO.Compression;
using System.Text;
using KDPVolumeFormatter.Core.Models;

namespace KDPVolumeFormatter.Core.Services;

public static class ExportEpubService
{
    public static void Export(Project project, string outputFilePath, string? fontName = null, double firstLineIndentInches = 0.2, bool includeFrontMatter = true, bool includeBackMatter = true, bool includeToc = true)
    {
        var indentEm = (firstLineIndentInches * 96.0 / 72.0).ToString("F2", System.Globalization.CultureInfo.InvariantCulture);
        var title = project.Metadata?.Title ?? project.Name ?? "Untitled";
        var author = project.Metadata?.Author ?? "Unknown";
        var lang = string.IsNullOrEmpty(project.Language) ? "en" : project.Language;
        var bookId = project.ProjectId ?? System.Guid.NewGuid().ToString("N")[..12];
        var modified = System.DateTime.UtcNow.ToString("yyyy-MM-ddTHH:mm:ssZ");
        var tocEnabled = project.FormatProfiles?.Kindle?.TocEnabled ?? true;
        includeToc = includeToc && tocEnabled;

        var front = includeFrontMatter ? FrontBackMatterService.GetFrontMatter(project, includeToc) : null;
        var back = includeBackMatter ? FrontBackMatterService.GetBackMatter(project) : null;
        var chapters = project.Chapters.Where(c => !c.Excluded).OrderBy(c => c.Order).ToList();
        var chapterImageHrefs = new Dictionary<string, List<string>>();

        var manifestItems = new List<string>();
        var spineItems = new List<string>();
        var navPoints = new List<(string id, string title, string href)>();

        using var stream = File.Create(outputFilePath);
        using (var zip = new ZipArchive(stream, ZipArchiveMode.Create))
        {
            var mimetype = zip.CreateEntry("mimetype", CompressionLevel.NoCompression);
            using (var w = new StreamWriter(mimetype.Open(), new UTF8Encoding(false)))
                w.Write("application/epub+zip");

            AddEntry(zip, "META-INF/container.xml", GetContainerXml());
            AddEntry(zip, "OEBPS/stylesheet.css", GetStylesheet(indentEm, fontName ?? "Georgia"));

            // Export interior art images and map them to chapter ids.
            var imageIndex = 0;
            foreach (var img in (project.Images ?? new List<ImageAsset>())
                .Where(i => i.Scope == ImageScope.Chapter && !string.IsNullOrWhiteSpace(i.ScopeId) && !string.IsNullOrWhiteSpace(i.ImagePath) && File.Exists(i.ImagePath)))
            {
                imageIndex++;
                var ext = Path.GetExtension(img.ImagePath!).ToLowerInvariant();
                var mediaType = ext == ".jpg" || ext == ".jpeg" ? "image/jpeg" : "image/png";
                var relPath = $"images/interior_{imageIndex}{(ext == ".jpg" || ext == ".jpeg" ? ".jpg" : ".png")}";
                var fullPath = "OEBPS/" + relPath;
                var entry = zip.CreateEntry(fullPath, CompressionLevel.Optimal);
                using (var src = File.OpenRead(img.ImagePath!))
                using (var dst = entry.Open())
                    src.CopyTo(dst);
                manifestItems.Add($"<item id=\"img{imageIndex}\" href=\"{relPath}\" media-type=\"{mediaType}\"/>");
                if (!chapterImageHrefs.ContainsKey(img.ScopeId!))
                    chapterImageHrefs[img.ScopeId!] = new List<string>();
                chapterImageHrefs[img.ScopeId!].Add(relPath);
            }

            int itemIndex = 0;

            if (front != null)
            {
                var titleId = "title";
                AddEntry(zip, "OEBPS/title.xhtml", GetTitlePageXhtml(front.TitlePageTitle, front.TitlePageAuthor));
                manifestItems.Add($"<item id=\"{titleId}\" href=\"title.xhtml\" media-type=\"application/xhtml+xml\" properties=\"\"/>");
                spineItems.Add($"<itemref idref=\"{titleId}\"/>");
                navPoints.Add((titleId, "Title", "title.xhtml"));
                itemIndex++;

                var copyId = "copyright";
                AddEntry(zip, "OEBPS/copyright.xhtml", GetSimplePageXhtml("Copyright", front.CopyrightText));
                manifestItems.Add($"<item id=\"{copyId}\" href=\"copyright.xhtml\" media-type=\"application/xhtml+xml\"/>");
                spineItems.Add($"<itemref idref=\"{copyId}\"/>");
                navPoints.Add((copyId, "Copyright", "copyright.xhtml"));
                itemIndex++;

                if (!string.IsNullOrEmpty(front.Dedication))
                {
                    var dedId = "dedication";
                    AddEntry(zip, "OEBPS/dedication.xhtml", GetSimplePageXhtml("Dedication", front.Dedication!));
                    manifestItems.Add($"<item id=\"{dedId}\" href=\"dedication.xhtml\" media-type=\"application/xhtml+xml\"/>");
                    spineItems.Add($"<itemref idref=\"{dedId}\"/>");
                    navPoints.Add((dedId, "Dedication", "dedication.xhtml"));
                }

                if (includeToc && front.TocEntries.Count > 0)
                {
                    var tocId = "toc";
                    var tocXhtml = GetTocPageXhtml(front.TocEntries);
                    AddEntry(zip, "OEBPS/toc.xhtml", tocXhtml);
                    manifestItems.Add($"<item id=\"{tocId}\" href=\"toc.xhtml\" media-type=\"application/xhtml+xml\" properties=\"nav\"/>");
                    spineItems.Add($"<itemref idref=\"{tocId}\"/>");
                    navPoints.Add((tocId, "Contents", "toc.xhtml"));
                }
            }

            for (int i = 0; i < chapters.Count; i++)
            {
                var ch = chapters[i];
                var id = "ch" + (i + 1);
                var href = "chapter" + (i + 1) + ".xhtml";
                var chTitle = ch.Title ?? ("Chapter " + (i + 1));
                var imageHrefs = !string.IsNullOrWhiteSpace(ch.ChapterId) && chapterImageHrefs.TryGetValue(ch.ChapterId, out var imgs)
                    ? imgs
                    : new List<string>();
                var xhtml = GetChapterXhtml(chTitle, ch.CleanText ?? ch.RawText ?? "", imageHrefs);
                AddEntry(zip, "OEBPS/" + href, xhtml);
                manifestItems.Add($"<item id=\"{id}\" href=\"{href}\" media-type=\"application/xhtml+xml\"/>");
                spineItems.Add($"<itemref idref=\"{id}\"/>");
                navPoints.Add((id, chTitle, href));
            }

            if (back != null && (!string.IsNullOrEmpty(back.AuthorNote) || !string.IsNullOrEmpty(back.AlsoBy)))
            {
                var backSb = new StringBuilder();
                if (!string.IsNullOrEmpty(back.AuthorNote)) backSb.Append("<h2>About the Author</h2><p>").Append(System.Net.WebUtility.HtmlEncode(back.AuthorNote)).Append("</p>");
                if (!string.IsNullOrEmpty(back.AlsoBy)) backSb.Append("<h2>Also By</h2><p>").Append(System.Net.WebUtility.HtmlEncode(back.AlsoBy)).Append("</p>");
                var backId = "back";
                AddEntry(zip, "OEBPS/back.xhtml", GetSimplePageXhtml("Back Matter", backSb.ToString(), bodyIsHtml: true));
                manifestItems.Add($"<item id=\"{backId}\" href=\"back.xhtml\" media-type=\"application/xhtml+xml\"/>");
                spineItems.Add($"<itemref idref=\"{backId}\"/>");
                navPoints.Add((backId, "Back Matter", "back.xhtml"));
            }

            manifestItems.Add("<item id=\"nav\" href=\"nav.xhtml\" media-type=\"application/xhtml+xml\" properties=\"nav\"/>");
            manifestItems.Add("<item id=\"ncx\" href=\"toc.ncx\" media-type=\"application/x-dtbncx+xml\"/>");

            var navXhtml = GetNavXhtml(title, navPoints);
            AddEntry(zip, "OEBPS/nav.xhtml", navXhtml);
            var ncx = GetNcx(title, author, bookId, navPoints);
            AddEntry(zip, "OEBPS/toc.ncx", ncx);

            var opf = GetContentOpf(title, author, lang, bookId, modified, manifestItems, spineItems);
            AddEntry(zip, "OEBPS/content.opf", opf);
        }
    }

    private static void AddEntry(ZipArchive zip, string path, string content)
    {
        var entry = zip.CreateEntry(path, CompressionLevel.Optimal);
        using var w = new StreamWriter(entry.Open(), new UTF8Encoding(false));
        w.Write(content);
    }

    private static string GetContainerXml() => @"<?xml version=""1.0"" encoding=""UTF-8""?>
<container version=""1.0"" xmlns=""urn:oasis:names:tc:opendocument:xmlns:container"">
  <rootfiles>
    <rootfile full-path=""OEBPS/content.opf"" media-type=""application/oebps-package+xml""/>
  </rootfiles>
</container>";

    private static string GetStylesheet(string indentEm, string fontFamily) => $@"
body {{ font-family: {fontFamily}, serif; margin: 1em; }}
p {{ margin: 0 0 1em 0; text-indent: {indentEm}em; }}
h1 {{ font-size: 1.5em; margin: 1em 0 0.5em 0; text-indent: 0; text-align: center; }}
h2 {{ font-size: 1.2em; margin: 1em 0 0.5em 0; text-indent: 0; text-align: left; }}
.scene-break {{ text-align: center; margin: 1.5em 0; font-style: italic; }}
.interior-art {{ display: block; max-width: 100%; margin: 0 0 1em 0; }}
";

    private static string GetTitlePageXhtml(string bookTitle, string bookAuthor)
    {
        var t = System.Net.WebUtility.HtmlEncode(bookTitle);
        var a = System.Net.WebUtility.HtmlEncode(bookAuthor);
        return $@"<?xml version=""1.0"" encoding=""UTF-8""?>
<!DOCTYPE html>
<html xmlns=""http://www.w3.org/1999/xhtml"" lang=""en"">
<head><meta charset=""UTF-8""/><title>{t}</title><link rel=""stylesheet"" href=""stylesheet.css""/></head>
<body>
  <div style=""text-align: center; margin-top: 30%;"">
    <h1>{t}</h1>
    <p>{a}</p>
  </div>
</body>
</html>";
    }

    private static string GetSimplePageXhtml(string pageTitle, string bodyContent, bool bodyIsHtml = false)
    {
        var title = System.Net.WebUtility.HtmlEncode(pageTitle);
        var body = bodyIsHtml ? (bodyContent ?? "") : "<p>" + System.Net.WebUtility.HtmlEncode(bodyContent ?? "").Replace("\n", "<br/>") + "</p>";
        return $@"<?xml version=""1.0"" encoding=""UTF-8""?>
<!DOCTYPE html>
<html xmlns=""http://www.w3.org/1999/xhtml"" lang=""en"">
<head><meta charset=""UTF-8""/><title>{title}</title><link rel=""stylesheet"" href=""stylesheet.css""/></head>
<body>
  <h1>{title}</h1>
  {body}
</body>
</html>";
    }

    private static string GetTocPageXhtml(List<(string Title, string? ChapterId)> entries)
    {
        var sb = new StringBuilder();
        sb.Append("<h1>Contents</h1><ul>");
        foreach (var (t, _) in entries)
            sb.Append("<li>").Append(System.Net.WebUtility.HtmlEncode(t)).Append("</li>");
        sb.Append("</ul>");
        return GetSimplePageXhtml("Contents", sb.ToString(), bodyIsHtml: true);
    }

    private static string GetChapterXhtml(string chapterTitle, string bodyText, IReadOnlyList<string> imageHrefs)
    {
        var sb = new StringBuilder();
        sb.Append("<h1>");
        sb.Append(System.Net.WebUtility.HtmlEncode(chapterTitle));
        sb.Append("</h1>");
        if (imageHrefs != null)
        {
            foreach (var href in imageHrefs)
            {
                if (!string.IsNullOrWhiteSpace(href))
                    sb.Append("<img class=\"interior-art\" src=\"").Append(System.Net.WebUtility.HtmlEncode(href)).Append("\" alt=\"Interior illustration\"/>");
            }
        }
        var paras = (bodyText ?? "").Replace("\r\n", "\n").Replace("\r", "\n").Split(new[] { "\n\n" }, StringSplitOptions.None);
        foreach (var p in paras)
        {
            var t = p.Trim();
            if (string.IsNullOrEmpty(t)) continue;
            var isSceneBreak = t.Contains("* * *") || t.Contains("\u2666");
            if (isSceneBreak)
                sb.Append("<p class=\"scene-break\">").Append(System.Net.WebUtility.HtmlEncode(t)).Append("</p>");
            else
                sb.Append("<p>").Append(System.Net.WebUtility.HtmlEncode(t).Replace("\n", " ")).Append("</p>");
        }
        var titleEsc = System.Net.WebUtility.HtmlEncode(chapterTitle);
        return $@"<?xml version=""1.0"" encoding=""UTF-8""?>
<!DOCTYPE html>
<html xmlns=""http://www.w3.org/1999/xhtml"" lang=""en"">
<head><meta charset=""UTF-8""/><title>{titleEsc}</title><link rel=""stylesheet"" href=""stylesheet.css""/></head>
<body>{sb}</body>
</html>";
    }

    private static string GetNavXhtml(string bookTitle, List<(string id, string title, string href)> navPoints)
    {
        var titleEsc = System.Net.WebUtility.HtmlEncode(bookTitle);
        var sb = new StringBuilder();
        sb.Append(@"<nav epub:type=""toc"" id=""toc""><h2>Contents</h2><ol>");
        foreach (var (id, title, href) in navPoints)
        {
            var t = System.Net.WebUtility.HtmlEncode(title);
            sb.Append($"<li><a href=\"{href}\">{t}</a></li>");
        }
        sb.Append("</ol></nav>");
        return $@"<?xml version=""1.0"" encoding=""UTF-8""?>
<!DOCTYPE html>
<html xmlns=""http://www.w3.org/1999/xhtml"" xmlns:epub=""http://www.idpf.org/2007/ops"" lang=""en"">
<head><meta charset=""UTF-8""/><title>Contents</title><link rel=""stylesheet"" href=""stylesheet.css""/></head>
<body>{sb}</body>
</html>";
    }

    private static string GetNcx(string title, string author, string bookId, List<(string id, string title, string href)> navPoints)
    {
        var titleEsc = System.Net.WebUtility.HtmlEncode(title);
        var authorEsc = System.Net.WebUtility.HtmlEncode(author);
        var sb = new StringBuilder();
        for (int i = 0; i < navPoints.Count; i++)
        {
            var (_, titleText, href) = navPoints[i];
            var t = System.Net.WebUtility.HtmlEncode(titleText);
            sb.Append($"<navPoint id=\"navpoint-{i + 1}\"><navLabel><text>{t}</text></navLabel><content src=\"{href}\"/></navPoint>");
        }
        return $@"<?xml version=""1.0"" encoding=""UTF-8""?>
<ncx xmlns=""http://www.daisy.org/z3986/2005/ncx/"" version=""2005-1"">
  <head>
    <meta name=""dtb:uid"" content=""{System.Net.WebUtility.HtmlEncode(bookId)}""/>
  </head>
  <docTitle><text>{titleEsc}</text></docTitle>
  <docAuthor><text>{authorEsc}</text></docAuthor>
  <navMap>{sb}</navMap>
</ncx>";
    }

    private static string GetContentOpf(string title, string author, string lang, string bookId, string modified, List<string> manifestItems, List<string> spineItems)
    {
        var manifest = string.Join("\n    ", manifestItems);
        var spine = string.Join("\n    ", spineItems);
        return $@"<?xml version=""1.0"" encoding=""UTF-8""?>
<package xmlns=""http://www.idpf.org/2007/opf"" unique-identifier=""bookid"" version=""3.0"">
  <metadata xmlns:dc=""http://purl.org/dc/elements/1.1/"">
    <dc:title>{System.Net.WebUtility.HtmlEncode(title)}</dc:title>
    <dc:creator>{System.Net.WebUtility.HtmlEncode(author)}</dc:creator>
    <dc:identifier id=""bookid"">{System.Net.WebUtility.HtmlEncode(bookId)}</dc:identifier>
    <dc:language>{System.Net.WebUtility.HtmlEncode(lang)}</dc:language>
    <meta property=""dcterms:modified"">{modified}</meta>
  </metadata>
  <manifest>
    <item id=""css"" href=""stylesheet.css"" media-type=""text/css""/>
    {manifest}
  </manifest>
  <spine>
    {spine}
  </spine>
</package>";
    }
}
