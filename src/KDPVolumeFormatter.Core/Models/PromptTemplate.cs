namespace KDPVolumeFormatter.Core.Models;

public sealed class PromptTemplate
{
    public string Id { get; set; } = "";
    public string Name { get; set; } = "";
    public string Description { get; set; } = "";
    public string TemplateText { get; set; } = "";
    public List<string> Variables { get; set; } = new();
    public bool UserEditable { get; set; } = true;
    public bool DefaultLocked { get; set; }
}
