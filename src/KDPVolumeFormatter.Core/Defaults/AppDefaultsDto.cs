namespace KDPVolumeFormatter.Core.Defaults;

public sealed class AppDefaultsDto
{
    public int ProjectSchemaVersion { get; set; }
    public string DefaultNegative { get; set; } = "";
    public List<string> CoverStylePresets { get; set; } = new();
    public List<string> InteriorStylePresets { get; set; } = new();
    public Dictionary<string, int> WordsPerPage { get; set; } = new();
    public double ChapterHeadingPageOverhead { get; set; } = 0.15;
    public List<PromptTemplateDto> PromptTemplates { get; set; } = new();
}

public sealed class PromptTemplateDto
{
    public string Id { get; set; } = "";
    public string Name { get; set; } = "";
    public string Description { get; set; } = "";
    public string TemplateText { get; set; } = "";
    public List<string> Variables { get; set; } = new();
    public bool UserEditable { get; set; } = true;
    public bool DefaultLocked { get; set; }
}
