using System.Text;
using System.Text.RegularExpressions;
using KDPVolumeFormatter.Core.Models;
using NPOI.XWPF.Extractor;
using NPOI.XWPF.UserModel;

namespace KDPVolumeFormatter.Core.Services;

public static class ChapterImportService
{
    public static List<Chapter> ImportFiles(IEnumerable<string> filePaths)
    {
        var chapters = new List<Chapter>();
        int order = 0;
        foreach (var path in filePaths)
        {
            var ext = Path.GetExtension(path).ToLowerInvariant();
            var sourceType = ext switch
            {
                ".rtf" => SourceType.RTF,
                ".doc" => SourceType.DOC,
                ".docx" => SourceType.DOCX,
                _ => SourceType.TXT
            };
            string rawText;
            try
            {
                if (sourceType == SourceType.DOC || sourceType == SourceType.DOCX)
                    rawText = ReadWordContent(path, ext);
                else
                    rawText = ReadFileContent(path, sourceType);
            }
            catch
            {
                rawText = "";
            }

            var chapter = new Chapter
            {
                ChapterId = Guid.NewGuid().ToString("N")[..12],
                Order = order++,
                SourcePath = path,
                SourceType = sourceType,
                Title = Path.GetFileNameWithoutExtension(path),
                RawText = rawText,
                CleanText = rawText,
                WordCount = CountWords(rawText),
                Status = ChapterStatus.Clean,
                Excluded = false
            };
            chapters.Add(chapter);
        }
        return chapters;
    }

    private static string ReadFileContent(string path, SourceType sourceType)
    {
        byte[] bytes = File.ReadAllBytes(path);
        var encoding = DetectEncoding(bytes) ?? Encoding.UTF8;
        var text = encoding.GetString(bytes);

        if (sourceType == SourceType.RTF)
            text = StripRtfToPlainText(text);

        return text.NormalizeLineEndings();
    }

    private static string ReadWordContent(string path, string ext)
    {
        if (ext != ".docx")
            return "[Legacy .doc is not supported. Save as .docx (Word 2007+) and re-import.]";
        using var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read);
        using var doc = new XWPFDocument(stream);
        var extractor = new XWPFWordExtractor(doc);
        var text = extractor.Text ?? "";
        return text.NormalizeLineEndings();
    }

    private static Encoding? DetectEncoding(byte[] bytes)
    {
        if (bytes.Length >= 3 && bytes[0] == 0xEF && bytes[1] == 0xBB && bytes[2] == 0xBF)
            return Encoding.UTF8;
        if (bytes.Length >= 2 && bytes[0] == 0xFF && bytes[1] == 0xFE)
            return Encoding.Unicode;
        if (bytes.Length >= 2 && bytes[0] == 0xFE && bytes[1] == 0xFF)
            return Encoding.BigEndianUnicode;
        return null;
    }

    private static string StripRtfToPlainText(string rtf)
    {
        var sb = new StringBuilder();
        int i = 0;
        while (i < rtf.Length)
        {
            if (rtf[i] == '\\')
            {
                i++;
                if (i >= rtf.Length) break;
                if (rtf[i] == '\\' || rtf[i] == '{' || rtf[i] == '}')
                {
                    sb.Append(rtf[i]);
                    i++;
                    continue;
                }
                var start = i;
                while (i < rtf.Length && char.IsLetter(rtf[i])) i++;
                var keyword = rtf[start..i];
                if (i < rtf.Length && (rtf[i] == '-' || char.IsDigit(rtf[i])))
                {
                    i++;
                    while (i < rtf.Length && char.IsDigit(rtf[i])) i++;
                }
                if (i < rtf.Length && rtf[i] == ' ') i++;
                if (keyword.Equals("par", StringComparison.OrdinalIgnoreCase) ||
                    keyword.Equals("line", StringComparison.OrdinalIgnoreCase))
                    sb.Append('\n');
                continue;
            }
            if (rtf[i] == '{' || rtf[i] == '}')
            {
                i++;
                continue;
            }
            sb.Append(rtf[i]);
            i++;
        }
        return sb.ToString();
    }

    private static int CountWords(string text)
    {
        if (string.IsNullOrWhiteSpace(text)) return 0;
        return Regex.Split(text.Trim(), @"\s+").Length;
    }
}

internal static class StringExtensions
{
    public static string NormalizeLineEndings(this string s)
    {
        if (string.IsNullOrEmpty(s)) return s;
        return s.Replace("\r\n", "\n").Replace("\r", "\n");
    }
}
