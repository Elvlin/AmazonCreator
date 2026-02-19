namespace KDPVolumeFormatter.Core.Models;

public sealed class CoverDraft
{
    public string DraftId { get; set; } = "";
    public DateTime CreatedAt { get; set; }
    public CoverDraftSource Source { get; set; }
    public string ImagePath { get; set; } = "";
    public string? PromptUsed { get; set; }
    public bool Approved { get; set; }
}
