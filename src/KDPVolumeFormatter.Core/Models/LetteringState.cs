namespace KDPVolumeFormatter.Core.Models;

public sealed class LetteringState
{
    public LetteringMode Mode { get; set; }
    public string TitleText { get; set; } = "";
    public string SubtitleText { get; set; } = "";
    public string AuthorText { get; set; } = "";
    public string SeriesText { get; set; } = "";
    public string VolumeText { get; set; } = "";
    public string LayoutPreset { get; set; } = "";
    public string FontPreset { get; set; } = "";
    public double FontSizeScale { get; set; } = 1.0;
    public bool OutlineEnabled { get; set; }
    public bool ShadowEnabled { get; set; }
    public bool SafeGuidesEnabled { get; set; }
    public string? OverlayPngPath { get; set; }
    public string? FlattenedPath { get; set; }
}
