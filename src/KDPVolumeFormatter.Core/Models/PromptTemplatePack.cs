namespace KDPVolumeFormatter.Core.Models;

public sealed class PromptTemplatePack
{
    public PromptTemplate? VolumeSummaryPrompt { get; set; }
    public PromptTemplate? VolumeSummaryUpdatePrompt { get; set; }
    public PromptTemplate? VolumeSummaryFinalizePrompt { get; set; }
    public PromptTemplate? CoverArtPrompt { get; set; }
    public PromptTemplate? CoverArtPromptVariants { get; set; }
    public PromptTemplate? CoverLetteringPlanPrompt { get; set; }
    public PromptTemplate? CoverLetteringOverlayPrompt { get; set; }
    public PromptTemplate? InteriorArtVolumePrompt { get; set; }
    public PromptTemplate? InteriorArtChapterPrompt { get; set; }
    public PromptTemplate? ChapterSummaryForIllustrationPrompt { get; set; }
    public PromptTemplate? InteriorArtFromSceneOptionPrompt { get; set; }
    public PromptTemplate? BlurbFromVolumeSummaryPrompt { get; set; }
}
