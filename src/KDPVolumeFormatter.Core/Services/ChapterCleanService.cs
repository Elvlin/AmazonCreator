using System.Text.RegularExpressions;
using KDPVolumeFormatter.Core.Models;

namespace KDPVolumeFormatter.Core.Services;

public static class ChapterCleanService
{
    public static void CleanAll(Chapter chapter)
    {
        var raw = chapter.RawText ?? "";
        var cleaned = raw
            .Replace("\r\n", "\n").Replace("\r", "\n")
            .Replace("\t", " ");
        cleaned = Regex.Replace(cleaned, @"[ \t]+", " ");
        cleaned = Regex.Replace(cleaned, "\n{3,}", "\n\n");
        cleaned = cleaned.Trim();
        chapter.CleanText = cleaned;
        chapter.WordCount = CountWords(cleaned);
        chapter.Status = chapter.WordCount < 200 ? ChapterStatus.NeedsReview : ChapterStatus.Clean;
    }

    public static void CleanAll(Project project)
    {
        foreach (var ch in project.Chapters)
            CleanAll(ch);
    }

    private static int CountWords(string text)
    {
        if (string.IsNullOrWhiteSpace(text)) return 0;
        return Regex.Split(text.Trim(), @"\s+").Length;
    }
}
