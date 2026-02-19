namespace KDPVolumeFormatter.Core.Models;

public sealed class PrintProfile
{
    public TrimSize TrimSize { get; set; }
    public bool Bleed { get; set; }
    public string FontName { get; set; } = "Times New Roman";
    public int FontSizePt { get; set; } = 12;
    public LineSpacingKind LineSpacing { get; set; } = LineSpacingKind.OnePointFifteen;
    public double OutsideMarginInches { get; set; } = 0.25;
    public double TopMarginInches { get; set; } = 0.25;
    public double BottomMarginInches { get; set; } = 0.25;
    public double InsideGutterInches { get; set; }
    public bool HeadersEnabled { get; set; }
    public bool FootersEnabled { get; set; }
    public bool PageNumbersEnabled { get; set; } = true;
}
