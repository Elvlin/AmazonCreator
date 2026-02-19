namespace KDPVolumeFormatter.Core.Models;

public sealed class FrontMatterState
{
    public bool Enabled { get; set; } = true;
    public List<string>? EnabledTemplateIds { get; set; }
}
