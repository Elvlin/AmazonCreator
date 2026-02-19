using System.Reflection;
using System.Text.Json;
using KDPVolumeFormatter.Core.Models;

namespace KDPVolumeFormatter.Core.Defaults;

public static class DefaultsLoader
{
    private const string ResourceName = "KDPVolumeFormatter.Core.Defaults.app_defaults.json";
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        PropertyNameCaseInsensitive = true,
        WriteIndented = true
    };

    public static AppDefaultsDto Load()
    {
        var assembly = Assembly.GetExecutingAssembly();
        using var stream = assembly.GetManifestResourceStream(ResourceName)
            ?? throw new InvalidOperationException($"Embedded resource not found: {ResourceName}");
        var dto = JsonSerializer.Deserialize<AppDefaultsDto>(stream, JsonOptions)
            ?? throw new InvalidOperationException("app_defaults.json deserialized to null.");
        return dto;
    }

    public static Project CreateBlankProject(AppDefaultsDto defaults)
    {
        var projectId = Guid.NewGuid().ToString("N")[..12];
        var now = DateTime.UtcNow;
        var project = new Project
        {
            ProjectSchemaVersion = defaults.ProjectSchemaVersion,
            ProjectId = projectId,
            Name = "Untitled Project",
            CreatedAt = now,
            UpdatedAt = now,
            Language = "en",
            GenrePreset = "",
            Metadata = new BookMetadata(),
            Chapters = new List<Chapter>(),
            Volumes = new List<Volume>(),
            FormatProfiles = new FormatProfileSet(),
            AISettings = new AISettings(),
            Templates = new Templates
            {
                FrontMatterTemplates = new TemplatePack(),
                BackMatterTemplates = new TemplatePack(),
                PromptTemplates = new PromptTemplatePack()
            },
            Covers = new List<CoverProject>(),
            Images = new List<ImageAsset>(),
            Issues = new List<Issue>(),
            ExportHistory = new List<ExportJob>()
        };
        return project;
    }
}
