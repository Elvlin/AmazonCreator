namespace KDPVolumeFormatter.Core.Models;

public sealed class FormatProfileSet
{
    public KindleProfile Kindle { get; set; } = new();
    public PrintProfile Print { get; set; } = new();
    public AutoSettings AutoSettings { get; set; } = new();
}
