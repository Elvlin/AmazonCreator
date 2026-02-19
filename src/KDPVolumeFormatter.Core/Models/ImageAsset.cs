namespace KDPVolumeFormatter.Core.Models;

public sealed class ImageAsset
{
    public string ImageId { get; set; } = "";
    public ImageScope Scope { get; set; }
    public string ScopeId { get; set; } = "";
    public ImagePlacement Placement { get; set; }
    public string ImagePath { get; set; } = "";
    public ImageAssetStatus Status { get; set; }
    public string? PromptUsed { get; set; }
    public string Caption { get; set; } = "";
}
