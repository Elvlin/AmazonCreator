namespace KDPVolumeFormatter.Core.Models;

public sealed class Chapter
{
    public string ChapterId { get; set; } = "";
    public int Order { get; set; }
    public string SourcePath { get; set; } = "";
    public SourceType SourceType { get; set; }
    public string Title { get; set; } = "";
    public string RawText { get; set; } = "";
    public string CleanText { get; set; } = "";
    public List<Block> Blocks { get; set; } = new();
    public int WordCount { get; set; }
    public ChapterStatus Status { get; set; }
    public bool Excluded { get; set; }
}
