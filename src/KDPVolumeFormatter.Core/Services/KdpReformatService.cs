using System.Text;
using System.Text.RegularExpressions;
using KDPVolumeFormatter.Core.Models;

namespace KDPVolumeFormatter.Core.Services;

/// <summary>
/// Reformats chapter text for Amazon KDP: normalize whitespace, paragraph breaks,
/// scene breaks, strip weird Unicode, optional join of soft returns, detection rules, stat blocks, webnovel merge.
/// </summary>
public static class KdpReformatService
{
    public static void ReformatChapter(Chapter chapter, SceneBreakStyle sceneBreakStyle, KdpReformatOptions? options = null)
    {
        var raw = chapter.RawText ?? "";
        var formatted = NormalizeLineEndings(raw);
        formatted = StripWeirdUnicode(formatted);
        formatted = Regex.Replace(formatted, @"[ \t]+", " ");
        if (options?.ReplaceStatBlocks != false)
            formatted = ReplaceStatBlocks(formatted, sceneBreakStyle);
        if (options?.MergeWebnovelParagraphs != false)
            formatted = KdpParagraphNormalize(formatted);
        if (options?.DetectionRules is { Count: > 0 })
            formatted = ApplyDetectionRules(formatted, options.DetectionRules);
        formatted = Regex.Replace(formatted, "\n{3,}", "\n\n");
        formatted = NormalizeSceneBreaks(formatted, sceneBreakStyle);
        formatted = CollapseDuplicateSceneBreaks(formatted, sceneBreakStyle);
        formatted = JoinSoftReturns(formatted);
        formatted = NormalizeIndents(formatted);
        formatted = formatted.Trim();
        chapter.CleanText = formatted;
        chapter.WordCount = CountWords(formatted);
        chapter.Status = chapter.WordCount < 200 ? ChapterStatus.NeedsReview : ChapterStatus.Clean;
    }

    public static void ReformatAll(Project project, KdpReformatOptions? options = null)
    {
        var sceneStyle = project.FormatProfiles?.Kindle?.SceneBreakStyle ?? SceneBreakStyle.AsterismsCentered;
        foreach (var ch in project.Chapters)
            ReformatChapter(ch, sceneStyle, options);
    }

    private static string NormalizeLineEndings(string text)
    {
        return text.Replace("\r\n", "\n").Replace("\r", "\n").Replace("\t", " ");
    }

    /// <summary>KDP paragraph normalizer: dialogue/bracket/emphasis/breaks stay separate; merge narration only (2–4 sentences or ~220–450 chars).</summary>
    private static string KdpParagraphNormalize(string text)
    {
        if (string.IsNullOrEmpty(text)) return text;
        // Split by blank lines; within each block join lines with space → one paragraph per block
        var blocks = Regex.Split(text.Trim(), @"\n{2,}");
        var paragraphs = new List<string>();
        foreach (var block in blocks)
        {
            var lines = block
                .Split('\n')
                .SelectMany(SplitInlineDialogueBoundaries)
                .SelectMany(SplitLeadingDialogueFromNarration)
                .SelectMany(SplitAfterClosingQuoteBoundary)
                .SelectMany(SplitDialogueAttributionFromFollowingNarration)
                .SelectMany(SplitInlineSoundEffectBursts)
                .Select(l => l.Trim())
                .Where(s => s.Length > 0)
                .ToList();
            if (lines.Count == 0) continue;
            var current = new List<string>();
            int i = 0;
            while (i < lines.Count)
            {
                var line = lines[i];
                if (IsSceneBreakToken(line))
                {
                    if (current.Count > 0)
                    {
                        paragraphs.Add(string.Join(" ", current).Trim());
                        current.Clear();
                    }
                    paragraphs.Add(line);
                    i++;
                    continue;
                }

                if (IsStatBlockLine(line))
                {
                    if (current.Count > 0)
                    {
                        paragraphs.Add(string.Join(" ", current).Trim());
                        current.Clear();
                    }

                    var run = new List<string>();
                    while (i < lines.Count && IsStatBlockLine(lines[i]))
                    {
                        run.Add(lines[i]);
                        i++;
                    }
                    paragraphs.Add(string.Join("\n", run));
                    continue;
                }

                var lineKind = ClassifyParagraph(line);
                if (lineKind == ParaKind.Dialogue || lineKind == ParaKind.Bracket || lineKind == ParaKind.Emphasis)
                {
                    if (current.Count > 0)
                    {
                        paragraphs.Add(string.Join(" ", current).Trim());
                        current.Clear();
                    }
                    paragraphs.Add(line);
                    i++;
                    continue;
                }

                current.Add(line);
                i++;
            }
            if (current.Count > 0)
                paragraphs.Add(string.Join(" ", current).Trim());
        }

        paragraphs = MergeDialogueContinuationParagraphs(paragraphs);

        const int MinNarrationChars = 220;
        const int MaxNarrationChars = 450;
        const int MaxNarrationSentences = 4;

        var result = new StringBuilder();
        var narrationAccum = new List<string>();
        void FlushNarration()
        {
            if (narrationAccum.Count == 0) return;
            var merged = string.Join(" ", narrationAccum).Trim();
            if (merged.Length == 0) return;
            if (result.Length > 0) result.Append("\n\n");
            result.Append(merged);
            narrationAccum.Clear();
        }

        foreach (var p in paragraphs)
        {
            var kind = ClassifyParagraph(p);

            switch (kind)
            {
                case ParaKind.Dialogue:
                case ParaKind.Bracket:
                case ParaKind.Emphasis:
                case ParaKind.StructuredBlock:
                    FlushNarration();
                    if (result.Length > 0) result.Append("\n\n");
                    result.Append(p);
                    break;
                case ParaKind.SceneBreak:
                    FlushNarration();
                    if (result.Length > 0) result.Append("\n\n");
                    // Keep a canonical marker so NormalizeSceneBreaks can map it to selected style.
                    result.Append("***");
                    break;
                case ParaKind.Narration:
                    narrationAccum.Add(p);
                    var total = string.Join(" ", narrationAccum).Length;
                    var sentences = CountSentences(string.Join(" ", narrationAccum));
                    if (total >= MinNarrationChars && (total >= MaxNarrationChars || sentences >= MaxNarrationSentences))
                        FlushNarration();
                    break;
            }
        }
        FlushNarration();
        return result.ToString();
    }

    private static List<string> MergeDialogueContinuationParagraphs(List<string> paragraphs)
    {
        if (paragraphs.Count == 0) return paragraphs;

        var merged = new List<string>(paragraphs.Count);
        var continuation = new List<string>();
        var inContinuation = false;

        void FlushContinuation()
        {
            if (continuation.Count == 0) return;
            merged.Add(string.Join(" ", continuation).Trim());
            continuation.Clear();
        }

        foreach (var p in paragraphs)
        {
            var t = p.Trim();
            if (t.Length == 0)
                continue;

            var kind = ClassifyParagraph(t);
            if (!inContinuation)
            {
                if (StartsWithQuoteNoClose(t))
                {
                    continuation.Add(t);
                    inContinuation = true;
                }
                else
                {
                    merged.Add(p);
                }
                continue;
            }

            if (kind == ParaKind.SceneBreak)
            {
                FlushContinuation();
                inContinuation = false;
                merged.Add(p);
                continue;
            }

            if (!IsQuote(t[0]) && LooksLikeNarrationStart(t))
            {
                FlushContinuation();
                inContinuation = false;
                merged.Add(p);
                continue;
            }

            continuation.Add(t);
            if (EndsWithQuote(t))
            {
                FlushContinuation();
                inContinuation = false;
            }
        }

        if (inContinuation)
            FlushContinuation();

        return merged;
    }

    private static bool LooksLikeNarrationStart(string text)
    {
        // Action-beat narration like "He looked away." / "Alex said..." should break continuation.
        return Regex.IsMatch(
            text,
            @"^(He|She|They|It|[A-Z][a-z]{2,})\s+(looked|looks|look|turned|turns|said|asked|replied|walked|walks|stepped|steps|nodded|nods|smiled|smiles|sighed|sighs|stared|stares|glanced|glances|moved|moves|paused|pauses|took|takes|was|were|is|are)\b",
            RegexOptions.CultureInvariant);
    }

    private enum ParaKind { Narration, Dialogue, Bracket, SceneBreak, Emphasis, StructuredBlock }

    private static ParaKind ClassifyParagraph(string p)
    {
        var t = p.Trim();
        if (t.Length == 0) return ParaKind.Narration;
        if (t.Contains('\n')) return ParaKind.StructuredBlock;
        // Scene break: only ***, ---, * * *, ## etc.
        if (IsSceneBreakToken(t))
            return ParaKind.SceneBreak;
        // Bracket: starts with [ or ends with ]
        if (t.StartsWith("[") || t.EndsWith("]")) return ParaKind.Bracket;
        // Dialogue continuation: line ends in a closing quote after sentence punctuation.
        if (t.Length >= 3 && IsQuote(t[^1]) && (t.Contains(".\"") || t.Contains("!\"") || t.Contains("?\"") || t.Contains(".\u201D") || t.Contains("!\u201D") || t.Contains("?\u201D")))
            return ParaKind.Dialogue;
        // Dialogue: starts with " or " or ' and ends with closing quote (ASCII + Unicode curly)
        if (IsDialogueParagraph(t)) return ParaKind.Dialogue;
        // Standalone sound-effect bursts (e.g., BAM!!! Bam!!!) should stay isolated.
        if (IsSoundEffectBurst(t)) return ParaKind.Emphasis;
        // Emphasis: short (<=20 chars), mostly caps/punctuation
        if (t.Length <= 20 && Regex.IsMatch(t, @"^[A-Z0-9\s!.,;*#@^&'_-]+$") && t.Any(char.IsLetter))
            return ParaKind.Emphasis;
        return ParaKind.Narration;
    }

    private static int CountSentences(string s)
    {
        if (string.IsNullOrWhiteSpace(s)) return 0;
        int n = 0;
        for (int i = 0; i < s.Length; i++)
        {
            if (s[i] != '.' && s[i] != '!' && s[i] != '?') continue;
            var j = i + 1;
            while (j < s.Length && IsSentenceCloser(s[j])) j++;
            if (j >= s.Length || char.IsWhiteSpace(s[j]))
                n++;
        }
        return n > 0 ? n : 1;
    }

    private static bool StartsWithQuoteNoClose(string text)
    {
        var t = text.Trim();
        if (t.Length < 2 || !IsQuote(t[0])) return false;
        for (int i = 1; i < t.Length; i++)
            if (IsQuote(t[i])) return false;
        return true;
    }

    private static bool EndsWithQuote(string text)
    {
        var t = text.Trim();
        return t.Length > 0 && IsQuote(t[^1]);
    }

    private static bool IsDialogueParagraph(string text)
    {
        if (string.IsNullOrWhiteSpace(text)) return false;
        var t = text.Trim();
        if (t.Length < 2) return false;
        if (!IsQuote(t[0])) return false;

        for (int i = t.Length - 1; i >= 1; i--)
        {
            if (IsQuote(t[i])) return true;
        }

        // Tolerate missing/truncated closing quote in scraped/imported text.
        if (t.Length <= 220 && (t.Contains('?') || t.Contains('!') || t.Contains('.')))
            return true;

        return false;
    }

    private static bool IsQuote(char c)
    {
        return c == '"' || c == '\'' || c == '\u201C' || c == '\u201D' || c == '\u2018' || c == '\u2019';
    }

    private static bool IsSentenceCloser(char c)
    {
        return c == '"' || c == '\'' || c == ')' || c == ']' || c == '\u201D' || c == '\u2019';
    }

    private static bool IsSceneBreakToken(string text)
    {
        return Regex.IsMatch(text, @"^\s*[\*\-]{3,14}\s*$")
            || Regex.IsMatch(text, @"^\s*\* \* \*\s*$")
            || Regex.IsMatch(text, @"^\s*#{2,14}\s*$");
    }

    private static IEnumerable<string> SplitInlineDialogueBoundaries(string line)
    {
        if (string.IsNullOrWhiteSpace(line))
            return Array.Empty<string>();

        // Split when a new quote starts after a completed sentence in the same source line.
        // Example: ... shoulder. "You should stop..."
        var parts = Regex.Split(line, @"(?<=[\.!\?]['""\u201D\u2019]?)\s+(?=[""'\u201C\u2018])");
        return parts;
    }

    private static IEnumerable<string> SplitLeadingDialogueFromNarration(string line)
    {
        if (string.IsNullOrWhiteSpace(line))
            return Array.Empty<string>();

        var t = line.Trim();
        if (!IsQuote(t[0]))
            return new[] { line };

        for (int i = 1; i < t.Length; i++)
        {
            if (!IsQuote(t[i])) continue;
            if (i >= t.Length - 1) break;

            var tail = t[(i + 1)..].TrimStart();
            if (tail.Length == 0) break;
            if (IsLikelyDialogueAttributionTail(tail))
                return new[] { line };

            if (char.IsUpper(tail[0]) || tail[0] == '[' || tail[0] == '_')
                return new[] { t[..(i + 1)], tail };

            break;
        }

        return new[] { line };
    }

    private static bool IsLikelyDialogueAttributionTail(string tail)
    {
        // Keep common dialogue tags attached to the quote paragraph.
        return Regex.IsMatch(
            tail,
            @"^(he|she|i|we|they|you|it|[A-Z][a-z]+)\s+(said|asked|replied|whispered|shouted|muttered|snapped|added|called|cried|answered)\b",
            RegexOptions.IgnoreCase);
    }

    private static IEnumerable<string> SplitAfterClosingQuoteBoundary(string line)
    {
        if (string.IsNullOrWhiteSpace(line))
            return Array.Empty<string>();

        var t = line.Trim();
        var m = Regex.Match(t, @"^(.*?[\.!\?]['""\u201D\u2019])\s+([A-Z\[].+)$");
        if (!m.Success)
            return new[] { line };

        var tail = m.Groups[2].Value.TrimStart();
        if (IsLikelyDialogueAttributionTail(tail))
            return new[] { line };

        return new[] { m.Groups[1].Value, tail };
    }

    private static IEnumerable<string> SplitDialogueAttributionFromFollowingNarration(string line)
    {
        if (string.IsNullOrWhiteSpace(line))
            return Array.Empty<string>();

        var t = line.Trim();
        if (!IsQuote(t[0]))
            return new[] { line };

        // Split when a line has: "Dialogue," Name said... . Narration starts here...
        // Keep attribution attached to dialogue, move following narration to next paragraph.
        var m = Regex.Match(
            t,
            @"^(?<head>.*?[""\u201D](?:\s*[,;:])?\s+(?:(?:[A-Z][a-z]+)|he|she|they|we|i|you|it)\s+(?:said|asked|replied|whispered|shouted|muttered|mumbled|snapped|added|called|cried|answered)\b[^.!?]*[.!?])\s+(?<tail>[A-Z\[].+)$");

        if (!m.Success)
            return new[] { line };

        return new[] { m.Groups["head"].Value.Trim(), m.Groups["tail"].Value.Trim() };
    }

    private static IEnumerable<string> SplitInlineSoundEffectBursts(string line)
    {
        if (string.IsNullOrWhiteSpace(line))
            return Array.Empty<string>();

        // Split inline SFX bursts into a standalone paragraph block:
        // "He swung. BAM!!! Bam!!! Many stars..." -> ["He swung.", "BAM!!! Bam!!!", "Many stars..."]
        var matches = Regex.Matches(
            line,
            @"\s+((?:[A-Za-z]{2,12}[!?]{1,3})(?:\s+[A-Za-z]{2,12}[!?]{1,3}){0,4})(?=\s+\S)");

        if (matches.Count == 0)
            return new[] { line };

        var parts = new List<string>();
        int index = 0;
        foreach (Match match in matches)
        {
            var candidate = match.Groups[1].Value;
            if (!IsSoundEffectBurst(candidate))
                continue;

            var before = line[index..match.Index].Trim();
            if (before.Length > 0)
                parts.Add(before);

            parts.Add(candidate.Trim());
            index = match.Index + match.Length;
        }

        var tail = line[index..].Trim();
        if (tail.Length > 0)
            parts.Add(tail);

        return parts.Count == 0 ? new[] { line } : parts;
    }

    private static bool IsSoundEffectBurst(string text)
    {
        var t = text.Trim();
        if (t.Length < 3 || t.Length > 40)
            return false;

        if (!Regex.IsMatch(t, @"^(?:[A-Za-z]{2,12}[!?]{1,3})(?:\s+[A-Za-z]{2,12}[!?]{1,3}){0,4}$"))
            return false;

        var tokens = t.Split(' ', StringSplitOptions.RemoveEmptyEntries);
        if (tokens.Length >= 2)
            return true;

        var token = tokens[0];
        int punctCount = token.Count(c => c == '!' || c == '?');
        var word = new string(token.TakeWhile(char.IsLetter).ToArray());
        var isAllCaps = word.Length >= 2 && word.All(char.IsUpper);
        var isShortBurstWord = word.Length is >= 2 and <= 4;

        // Avoid splitting normal prose like "violence!?" while keeping short SFX like "Bam!!!".
        return isAllCaps || (punctCount >= 2 && isShortBurstWord);
    }

    /// <summary>Remove lines matching any of the Detection rules (regex).</summary>
    private static string ApplyDetectionRules(string text, IReadOnlyList<string> patterns)
    {
        if (string.IsNullOrEmpty(text) || patterns.Count == 0) return text;
        var lines = text.Split('\n');
        var kept = new List<string>();
        foreach (var line in lines)
        {
            bool match = false;
            foreach (var pattern in patterns)
            {
                if (string.IsNullOrWhiteSpace(pattern)) continue;
                try
                {
                    if (Regex.IsMatch(line, pattern)) { match = true; break; }
                }
                catch { /* invalid regex skip */ }
            }
            if (!match) kept.Add(line);
        }
        return string.Join("\n", kept);
    }

    /// <summary>Replace runs of stat/UI-style lines (Label: value, [ ... ], _____) with one scene break. Blank lines between stat lines are treated as part of the same run.</summary>
    private static string ReplaceStatBlocks(string text, SceneBreakStyle style)
    {
        var sceneBreak = style == SceneBreakStyle.DiamondOrnament ? "\n\n  \u2666  \n\n" : "\n\n  * * *  \n\n";
        var lines = text.Split('\n');
        var sb = new StringBuilder();
        int i = 0;
        while (i < lines.Length)
        {
            var run = new List<int>();
            while (i < lines.Length)
            {
                if (IsStatBlockLine(lines[i])) { run.Add(i); i++; }
                else if (run.Count >= 1 && string.IsNullOrWhiteSpace(lines[i]) && i + 1 < lines.Length && IsStatBlockLine(lines[i + 1]))
                    i++; // skip blank between stat lines so run can continue
                else
                    break;
            }
            if (run.Count >= 2)
            {
                if (sb.Length > 0) sb.Append("\n\n");
                sb.Append(sceneBreak.Trim());
                sb.Append("\n\n");
                i = run[^1] + 1;
                continue;
            }
            if (run.Count == 1) { if (sb.Length > 0) sb.Append("\n"); sb.Append(lines[run[0]]); sb.Append("\n"); i = run[0] + 1; continue; }
            if (i < lines.Length) { sb.Append(lines[i]); sb.Append("\n"); i++; }
        }
        return sb.ToString().TrimEnd();
    }

    private static bool IsStatBlockLine(string line)
    {
        var t = line.Trim();
        if (t.Length == 0) return false;
        if (Regex.IsMatch(t, @"^\s*_+\s*$")) return true;
        if (Regex.IsMatch(t, @"^\s*\[.+\]\s*$")) return true;
        if (Regex.IsMatch(t, @"^\s*[\p{L}][^:]{0,80}:\s*.+")) return true;
        return false;
    }

    private static string StripWeirdUnicode(string text)
    {
        if (string.IsNullOrEmpty(text)) return text;
        var sb = new StringBuilder(text.Length);
        foreach (var c in text)
        {
            if (char.IsSurrogate(c)) continue;
            if (c == '\uFEFF' || c == '\u200B' || c == '\u200C' || c == '\u200D' || c == '\u2060') continue;
            if (c == '\u00A0') { sb.Append(' '); continue; }
            sb.Append(c);
        }
        return sb.ToString();
    }

    private static string JoinSoftReturns(string text)
    {
        var lines = text.Split('\n');
        var result = new StringBuilder();
        for (int i = 0; i < lines.Length; i++)
        {
            var line = lines[i];
            if (i > 0 && result.Length > 0)
            {
                var lastNewline = result.ToString().LastIndexOf('\n');
                var lastLine = lastNewline >= 0 ? result.ToString().Substring(lastNewline + 1) : result.ToString();
                var endsWithSentence = lastLine.Length > 0 && (lastLine[^1] == '.' || lastLine[^1] == '!' || lastLine[^1] == '?' || lastLine[^1] == ':');
                var currentTrim = line.TrimStart();
                var startsLower = currentTrim.Length > 0 && char.IsLetter(currentTrim[0]) && !char.IsUpper(currentTrim[0]);
                if (!endsWithSentence && startsLower && !string.IsNullOrWhiteSpace(line))
                {
                    result.Append(' ');
                    result.Append(line.TrimStart());
                    continue;
                }
            }
            if (result.Length > 0) result.Append('\n');
            result.Append(line);
        }
        return result.ToString();
    }

    private static string NormalizeIndents(string text)
    {
        var lines = text.Split('\n');
        for (int i = 0; i < lines.Length; i++)
        {
            var trimmed = lines[i].Trim();
            if (IsSceneBreakToken(lines[i]) || trimmed == "\u2666")
                continue;
            lines[i] = lines[i].TrimStart();
        }
        return string.Join("\n", lines);
    }

    // Only short runs (3-14 chars) become scene breaks; long decorative lines (status bars, dividers) are left as-is.
    private static string NormalizeSceneBreaks(string text, SceneBreakStyle style)
    {
        var marker = style == SceneBreakStyle.DiamondOrnament ? "  \u2666  " : "  * * *  ";
        var normalized = new List<string>();
        var lines = text.Split('\n');
        foreach (var line in lines)
            normalized.Add(IsSceneBreakToken(line) ? marker : line);
        return string.Join("\n", normalized);
    }

    private static string CollapseDuplicateSceneBreaks(string text, SceneBreakStyle style)
    {
        var marker = style == SceneBreakStyle.DiamondOrnament ? "\u2666" : "* * *";
        var lines = text.Split('\n');
        var result = new List<string>(lines.Length);
        var prevWasMarker = false;

        for (int i = 0; i < lines.Length; i++)
        {
            var trimmed = lines[i].Trim();
            var isMarker = trimmed == marker;

            if (isMarker)
            {
                if (prevWasMarker) continue;
                result.Add(lines[i]);
                prevWasMarker = true;
                continue;
            }

            if (string.IsNullOrWhiteSpace(trimmed) && prevWasMarker)
            {
                // keep a single blank line after marker, skip extras.
                if (result.Count > 0 && !string.IsNullOrWhiteSpace(result[^1])) result.Add(lines[i]);
                continue;
            }

            result.Add(lines[i]);
            prevWasMarker = false;
        }

        return string.Join("\n", result);
    }

    private static int CountWords(string text)
    {
        if (string.IsNullOrWhiteSpace(text)) return 0;
        return Regex.Split(text.Trim(), @"\s+").Length;
    }
}
