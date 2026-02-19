namespace KDPVolumeFormatter.Core.Models;

public sealed class TemplateItem
{
    public string Name { get; set; } = "";
    public string Content { get; set; } = "";
    public int Order { get; set; }
    public bool Enabled { get; set; } = true;
}
