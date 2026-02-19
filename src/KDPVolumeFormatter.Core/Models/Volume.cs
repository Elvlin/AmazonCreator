namespace KDPVolumeFormatter.Core.Models;

public sealed class Volume
{
    public string VolumeId { get; set; } = "";
    public string Name { get; set; } = "";
    public int Index { get; set; }
    public List<string> ChapterIds { get; set; } = new();
    public int WordCount { get; set; }
    public int EstimatedPagesPrint { get; set; }
    public List<string> Warnings { get; set; } = new();
    public bool Locked { get; set; }
    public VolumeSummary? VolumeSummary { get; set; }
    public FrontMatterState FrontMatter { get; set; } = new();
    public BackMatterState BackMatter { get; set; } = new();
}
