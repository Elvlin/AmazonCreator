namespace KDPVolumeFormatter.Core.Models;

public sealed class AIContentDisclosure
{
    public bool UsedForCoverArt { get; set; }
    public bool UsedForInteriorArt { get; set; }
    public bool UsedForLettering { get; set; }
    public string? DisclosureText { get; set; }
}
