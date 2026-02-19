namespace KDPVolumeFormatter.Core.Models;

public sealed class Job
{
    public string JobId { get; set; } = "";
    public JobType Type { get; set; }
    public JobStatus Status { get; set; }
    public double Progress { get; set; }
    public List<string> Log { get; set; } = new();
    public string? Error { get; set; }
}
