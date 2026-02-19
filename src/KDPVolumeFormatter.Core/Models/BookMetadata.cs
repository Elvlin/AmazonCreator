namespace KDPVolumeFormatter.Core.Models;

public sealed class BookMetadata
{
    public string Title { get; set; } = "";
    public string Subtitle { get; set; } = "";
    public string Author { get; set; } = "";
    public string PenName { get; set; } = "";
    public string SeriesName { get; set; } = "";
    public VolumeNamingMode VolumeNamingMode { get; set; }
    public int VolumeStartIndex { get; set; }
    public List<string>? Keywords { get; set; }
    public string? Notes { get; set; }
    public string? Dedication { get; set; }
    public string? AuthorNote { get; set; }
    public string? AlsoBy { get; set; }
    public string? CopyrightYear { get; set; }
    public string? CopyrightHolder { get; set; }
}
