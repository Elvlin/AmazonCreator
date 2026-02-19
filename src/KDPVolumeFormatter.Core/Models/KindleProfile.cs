namespace KDPVolumeFormatter.Core.Models;

public sealed class KindleProfile
{
    public double FirstLineIndentInches { get; set; } = 0.2;
    public int SpaceBeforePt { get; set; }
    public int SpaceAfterPt { get; set; }
    public LineSpacingKind LineSpacing { get; set; } = LineSpacingKind.Single;
    public ChapterHeadingStyle ChapterHeadingStyle { get; set; }
    public SceneBreakStyle SceneBreakStyle { get; set; }
    public bool TocEnabled { get; set; } = true;
}
