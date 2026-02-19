namespace KDPVolumeFormatter.Core.Models;

public sealed class Templates
{
    public TemplatePack FrontMatterTemplates { get; set; } = new();
    public TemplatePack BackMatterTemplates { get; set; } = new();
    public PromptTemplatePack PromptTemplates { get; set; } = new();
}
