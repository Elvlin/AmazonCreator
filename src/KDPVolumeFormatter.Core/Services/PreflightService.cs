using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;
using KDPVolumeFormatter.Core.Models;

namespace KDPVolumeFormatter.Core.Services;

/// <summary>
/// Runs pre-export checks and returns a list of issues to fix before upload.
/// </summary>
public static class PreflightService
{
    public static IReadOnlyList<Issue> Run(Project project)
    {
        var list = new List<Issue>();
        if (project == null) return list;

        if (string.IsNullOrWhiteSpace(project.Metadata?.Title))
            Add(list, IssueSeverity.Error, "Book title is missing.");
        if (string.IsNullOrWhiteSpace(project.Metadata?.Author))
            Add(list, IssueSeverity.Warning, "Author display name is missing.");
        if (project.Chapters.Count == 0)
            Add(list, IssueSeverity.Error, "No chapters. Import manuscript first.");
        if (project.Volumes.Count == 0 && project.Chapters.Count > 0)
            Add(list, IssueSeverity.Warning, "No volumes defined. Create at least one volume (or use single-volume mode).");
        if (string.IsNullOrWhiteSpace(project.Language))
            Add(list, IssueSeverity.Warning, "Book language is missing.");

        var print = project.FormatProfiles?.Print;
        if (print != null)
        {
            if (string.IsNullOrWhiteSpace(print.FontName))
                Add(list, IssueSeverity.Warning, "Print font is not set.");
            if (print.FontSizePt < 6 || print.FontSizePt > 24)
                Add(list, IssueSeverity.Warning, "Print font size should typically be 10-12 pt.");
            if (print.OutsideMarginInches < 0.25)
                Add(list, IssueSeverity.Warning, "Outside margin is below 0.25\". KDP recommends at least 0.25\".");
            if (print.TopMarginInches < 0.25 || print.BottomMarginInches < 0.25)
                Add(list, IssueSeverity.Warning, "Top/bottom margins should be at least 0.25\" for KDP.");
        }
        else
        {
            Add(list, IssueSeverity.Info, "No print profile; defaults will be used for PDF export.");
        }

        var kindle = project.FormatProfiles?.Kindle;
        if (kindle != null && !kindle.TocEnabled && project.Chapters.Count > 0)
            Add(list, IssueSeverity.Warning, "Kindle TOC is disabled. Enable TOC for better Kindle navigation.");

        var hasEbookCover = project.Covers?.Any(c => c.TargetType == CoverTargetType.EbookFront && c.ArtDrafts.Count > 0) ?? false;
        if (!hasEbookCover)
            Add(list, IssueSeverity.Warning, "No ebook cover artwork. Add cover in Cover tab if you export EPUB or Cover JPG.");

        foreach (var ch in project.Chapters.Where(c => !c.Excluded))
            AnalyzeChapter(ch, list);

        return list;
    }

    private static void AnalyzeChapter(Chapter chapter, List<Issue> list)
    {
        var clean = chapter.CleanText ?? "";
        if (string.IsNullOrWhiteSpace(clean))
        {
            AddChapterIssue(
                list,
                IssueSeverity.Warning,
                chapter,
                "Chapter has no formatted text after cleanup.",
                "Open Chapters tab, check source import, then run Reformat for KDP again.");
            return;
        }

        if (Regex.IsMatch(clean, @"\n{3,}"))
            AddChapterIssue(
                list,
                IssueSeverity.Warning,
                chapter,
                "Chapter contains 3+ consecutive newlines; spacing may look inconsistent on Kindle.",
                "Remove extra blank lines in raw text, then reformat.",
                lineNumber: 1);

        var paragraphs = Regex.Split(clean.Trim(), @"\n{2,}").Where(p => !string.IsNullOrWhiteSpace(p)).ToList();
        for (int paragraphIndex = 0; paragraphIndex < paragraphs.Count; paragraphIndex++)
        {
            var p = paragraphs[paragraphIndex];
            var trimmed = p.Trim();
            if (trimmed.Length > 1200)
                AddChapterIssue(
                    list,
                    IssueSeverity.Warning,
                    chapter,
                    "Very long paragraph detected (>1200 chars). Review for accidental paragraph merge.",
                    "Split the paragraph at speaker/action boundaries, then reformat.",
                    paragraphNumber: paragraphIndex + 1);

            if (LooksLikeMergedDialogueWithNarration(trimmed))
                AddChapterIssue(
                    list,
                    IssueSeverity.Warning,
                    chapter,
                    "Possible dialogue+narration merge in one paragraph. Review quote boundaries.",
                    "Move dialogue, SFX, and narration to separate paragraphs, then reformat.",
                    paragraphNumber: paragraphIndex + 1);
        }

        var lines = clean.Split('\n');
        var statRunStart = FindStatRunStartLine(lines);
        if (statRunStart.HasValue)
        {
            AddChapterIssue(
                list,
                IssueSeverity.Warning,
                chapter,
                "Possible leftover stat/UI block detected after reformat.",
                "If this is game UI text, convert it to a scene break or keep as intentional block formatting.",
                lineNumber: statRunStart.Value);
        }

        int shortNarrationRun = 0;
        for (int paragraphIndex = 0; paragraphIndex < paragraphs.Count; paragraphIndex++)
        {
            var p = paragraphs[paragraphIndex];
            var t = p.Trim();
            if (t.Length <= 80 && !IsSceneBreakLine(t) && !IsDialogueLine(t) && !IsBracketLine(t) && !IsEmphasisLine(t))
                shortNarrationRun++;
            else
                shortNarrationRun = 0;

            if (shortNarrationRun >= 8)
            {
                AddChapterIssue(
                    list,
                    IssueSeverity.Info,
                    chapter,
                    "Many short narration paragraphs in a row; source may still be webnovel-style line breaks.",
                    "Merge short narration lines into fuller paragraphs where pacing allows.",
                    paragraphNumber: paragraphIndex + 1);
                break;
            }
        }
    }

    private static bool LooksLikeMergedDialogueWithNarration(string text)
    {
        if (!IsDialogueLine(text)) return false;

        var quoteIndexes = text
            .Select((c, i) => (c, i))
            .Where(x => x.c == '"' || x.c == '\'' || x.c == '\u201C' || x.c == '\u201D' || x.c == '\u2018' || x.c == '\u2019')
            .Select(x => x.i)
            .ToList();

        if (quoteIndexes.Count < 2) return false;

        var lastQuote = quoteIndexes[^1];
        if (lastQuote >= text.Length - 1) return false;

        var tail = text[(lastQuote + 1)..].TrimStart(' ', ',', ';', ':');
        if (tail.Length < 80 || !tail.Any(char.IsLetter))
            return false;

        // Ignore normal attribution tails unless they balloon into a full paragraph.
        if (IsLikelyDialogueAttributionTail(tail) && tail.Length < 160)
            return false;

        // Require sentence-like prose in the tail; avoids warning on short trailing tags.
        return Regex.IsMatch(tail, @"[\.!\?]\s+[A-Z]");
    }

    private static bool IsSceneBreakLine(string text)
    {
        return Regex.IsMatch(text, @"^\s*[\*\-]{3,14}\s*$")
            || Regex.IsMatch(text, @"^\s*\* \* \*\s*$")
            || Regex.IsMatch(text, @"^\s*#{2,14}\s*$")
            || text.Trim() == "\u2666";
    }

    private static bool IsDialogueLine(string text)
    {
        var t = text.Trim();
        if (t.Length < 2) return false;
        var first = t[0];
        if (!(first == '"' || first == '\'' || first == '\u201C' || first == '\u201D' || first == '\u2018' || first == '\u2019')) return false;

        for (int i = t.Length - 1; i >= 1; i--)
            if (t[i] == '"' || t[i] == '\'' || t[i] == '\u201C' || t[i] == '\u201D' || t[i] == '\u2018' || t[i] == '\u2019')
                return true;

        return false;
    }

    private static bool IsBracketLine(string text)
    {
        var t = text.Trim();
        return t.StartsWith("[") || t.EndsWith("]");
    }

    private static bool IsEmphasisLine(string text)
    {
        var t = text.Trim();
        return t.Length <= 20 && Regex.IsMatch(t, @"^[A-Z0-9\s!.,;*#@^&'_-]+$") && t.Any(char.IsLetter);
    }

    private static bool LooksLikeStatLine(string line)
    {
        var t = line.Trim();
        if (t.Length == 0) return false;
        if (Regex.IsMatch(t, @"^\s*_+\s*$")) return true;

        // Bracketed status lines are common in webnovel system/UI text.
        if (Regex.IsMatch(t, @"^\s*\[[^\]]{1,120}\]\s*$"))
            return Regex.IsMatch(t, @"[\d%/\+\-:]");

        var m = Regex.Match(t, @"^(?<key>[A-Za-z][A-Za-z0-9 _\-]{0,24}):\s*(?<value>.+)$");
        if (!m.Success) return false;

        var key = m.Groups["key"].Value.Trim();
        var value = m.Groups["value"].Value.Trim();
        if (key.Length == 0 || value.Length == 0 || value.Length > 60) return false;

        var keyWordCount = key.Split(' ', StringSplitOptions.RemoveEmptyEntries).Length;
        if (keyWordCount > 4) return false;

        // Favor true stat/UI shapes over prose with a colon.
        if (Regex.IsMatch(value, @"\d|%|/|\+|\-")) return true;
        if (Regex.IsMatch(value, @"^(Low|Medium|High|Rank [A-Z]|Level \d+)\b", RegexOptions.IgnoreCase)) return true;

        return false;
    }

    private static bool IsLikelyDialogueAttributionTail(string tail)
    {
        return Regex.IsMatch(
            tail,
            @"^(he|she|i|we|they|you|it|[A-Z][a-z]+)\s+(said|asked|replied|whispered|shouted|muttered|snapped|added|called|cried|answered)\b",
            RegexOptions.IgnoreCase);
    }

    private static int? FindStatRunStartLine(string[] lines)
    {
        for (int i = 0; i < lines.Length; i++)
        {
            if (!LooksLikeStatLine(lines[i])) continue;

            int statLines = 1;
            int j = i + 1;
            while (j < lines.Length)
            {
                if (LooksLikeStatLine(lines[j]))
                {
                    statLines++;
                    j++;
                    continue;
                }

                if (string.IsNullOrWhiteSpace(lines[j]) && j + 1 < lines.Length && LooksLikeStatLine(lines[j + 1]))
                {
                    j++;
                    continue;
                }

                break;
            }

            if (statLines >= 2)
                return i + 1;
        }

        return null;
    }

    private static void AddChapterIssue(
        List<Issue> list,
        IssueSeverity severity,
        Chapter chapter,
        string message,
        string fix,
        int? paragraphNumber = null,
        int? lineNumber = null)
    {
        var chapterLabel = string.IsNullOrWhiteSpace(chapter.Title)
            ? chapter.ChapterId
            : chapter.Title.Trim();

        var locationParts = new List<string> { $"Chapter \"{chapterLabel}\"" };
        if (paragraphNumber.HasValue) locationParts.Add($"paragraph {paragraphNumber.Value}");
        if (lineNumber.HasValue) locationParts.Add($"line {lineNumber.Value}");

        var composed = $"{message} Where: {string.Join(", ", locationParts)}. Fix: {fix}";
        Add(list, severity, composed, chapter.ChapterId);
    }

    private static void Add(List<Issue> list, IssueSeverity severity, string message, string? chapterId = null)
    {
        if (list.Any(i => i.Severity == severity && i.Message == message && i.Location?.ChapterId == chapterId))
            return;

        list.Add(new Issue
        {
            IssueId = "preflight-" + list.Count,
            Severity = severity,
            Category = IssueCategory.Preflight,
            Message = message,
            Location = chapterId == null ? null : new IssueLocation { Tab = "Chapters", ChapterId = chapterId },
            AutoFixAvailable = false,
            Ignored = false
        });
    }
}
