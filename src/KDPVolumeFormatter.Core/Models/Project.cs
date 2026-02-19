namespace KDPVolumeFormatter.Core.Models;

public sealed class Project
{
    public int ProjectSchemaVersion { get; set; } = 1;
    public string ProjectId { get; set; } = "";
    public string Name { get; set; } = "";
    public DateTime CreatedAt { get; set; }
    public DateTime UpdatedAt { get; set; }
    public string Language { get; set; } = "en";
    public string GenrePreset { get; set; } = "";
    public BookMetadata Metadata { get; set; } = new();
    public List<Chapter> Chapters { get; set; } = new();
    public List<Volume> Volumes { get; set; } = new();
    public FormatProfileSet FormatProfiles { get; set; } = new();
    public AISettings AISettings { get; set; } = new();
    public Templates Templates { get; set; } = new();
    public List<CoverProject> Covers { get; set; } = new();
    public List<ImageAsset> Images { get; set; } = new();
    public List<Issue> Issues { get; set; } = new();
    public AIContentDisclosure? AIDisclosure { get; set; }
    public List<ExportJob> ExportHistory { get; set; } = new();
}
