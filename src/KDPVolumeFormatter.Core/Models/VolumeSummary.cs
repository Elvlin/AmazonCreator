namespace KDPVolumeFormatter.Core.Models;

public sealed class VolumeSummary
{
    public SummarySourceMode SourceMode { get; set; }
    public string SourceChapterRange { get; set; } = "";
    public string ShortSummary { get; set; } = "";
    public string LongSummary { get; set; } = "";
    public List<string> Characters { get; set; } = new();
    public string Setting { get; set; } = "";
    public List<string> Themes { get; set; } = new();
    public List<string> VisualMotifs { get; set; } = new();
    public List<string> ToneKeywords { get; set; } = new();
}
