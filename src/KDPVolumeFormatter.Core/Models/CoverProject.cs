namespace KDPVolumeFormatter.Core.Models;

public sealed class CoverProject
{
    public string CoverId { get; set; } = "";
    /// <summary>When set, this cover is for a specific volume; when null, treated as first volume.</summary>
    public string? VolumeId { get; set; }
    public CoverTargetType TargetType { get; set; }
    public List<CoverDraft> ArtDrafts { get; set; } = new();
    public string? ApprovedArtDraftId { get; set; }
    public LetteringState Lettering { get; set; } = new();
    public CoverOutputFiles FinalOutputs { get; set; } = new();
    public CoverValidationResult? Validation { get; set; }
}
