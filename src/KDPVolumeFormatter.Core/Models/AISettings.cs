namespace KDPVolumeFormatter.Core.Models;

public sealed class AISettings
{
    public bool Enabled { get; set; }
    public AIProvider Provider { get; set; }
    public string? ApiKeyEncrypted { get; set; }
    public string? LocalImageBaseUrl { get; set; }
    public string? LocalImageModel { get; set; }
    public string ModelImage { get; set; } = "";
    public string ModelText { get; set; } = "";
    public RateLimitSettings RateLimit { get; set; } = new();
    public bool CostEstimateEnabled { get; set; }
}
