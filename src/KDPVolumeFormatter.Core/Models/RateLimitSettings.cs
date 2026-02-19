namespace KDPVolumeFormatter.Core.Models;

public sealed class RateLimitSettings
{
    public int MaxRequestsPerMinute { get; set; } = 20;
    public int MaxConcurrentJobs { get; set; } = 2;
}
