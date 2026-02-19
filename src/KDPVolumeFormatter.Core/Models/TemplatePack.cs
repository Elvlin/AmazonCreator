namespace KDPVolumeFormatter.Core.Models;

public sealed class TemplatePack
{
    public bool Enabled { get; set; } = true;
    public List<TemplateItem> Items { get; set; } = new();
}
