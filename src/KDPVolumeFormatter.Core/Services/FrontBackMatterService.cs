using System.Collections.Generic;
using System.Linq;
using KDPVolumeFormatter.Core.Models;

namespace KDPVolumeFormatter.Core.Services;

/// <summary>
/// Generates front matter and back matter content for PDF and EPUB export.
/// </summary>
public static class FrontBackMatterService
{
    public sealed class FrontMatterContent
    {
        public string TitlePageTitle { get; set; } = "";
        public string TitlePageAuthor { get; set; } = "";
        public string CopyrightText { get; set; } = "";
        public string? Dedication { get; set; }
        public List<(string Title, string? ChapterId)> TocEntries { get; set; } = new();
    }

    public sealed class BackMatterContent
    {
        public string? AuthorNote { get; set; }
        public string? AlsoBy { get; set; }
    }

    public static FrontMatterContent GetFrontMatter(Project project, bool includeToc)
    {
        var m = project.Metadata;
        var title = m?.Title ?? project.Name ?? "Untitled";
        var author = m?.Author ?? "Unknown";
        var year = string.IsNullOrEmpty(m?.CopyrightYear) ? System.DateTime.UtcNow.Year.ToString() : m.CopyrightYear;
        var holder = string.IsNullOrEmpty(m?.CopyrightHolder) ? author : m.CopyrightHolder;

        var tocEntries = new List<(string, string?)>();
        if (includeToc && project.Chapters != null)
        {
            var chapters = project.Chapters.Where(c => !c.Excluded).OrderBy(c => c.Order).ToList();
            for (int i = 0; i < chapters.Count; i++)
            {
                var ch = chapters[i];
                tocEntries.Add((ch.Title ?? $"Chapter {i + 1}", ch.ChapterId));
            }
        }

        return new FrontMatterContent
        {
            TitlePageTitle = title,
            TitlePageAuthor = author,
            CopyrightText = $"Copyright \u00A9 {year} by {holder}. All rights reserved.",
            Dedication = string.IsNullOrWhiteSpace(m?.Dedication) ? null : m.Dedication.Trim(),
            TocEntries = tocEntries
        };
    }

    public static BackMatterContent GetBackMatter(Project project)
    {
        var m = project.Metadata;
        return new BackMatterContent
        {
            AuthorNote = string.IsNullOrWhiteSpace(m?.AuthorNote) ? null : m.AuthorNote.Trim(),
            AlsoBy = string.IsNullOrWhiteSpace(m?.AlsoBy) ? null : m.AlsoBy.Trim()
        };
    }
}
