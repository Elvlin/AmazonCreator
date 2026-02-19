namespace KDPVolumeFormatter.Core.Models;

public sealed class Issue
{
    public string IssueId { get; set; } = "";
    public IssueSeverity Severity { get; set; }
    public IssueCategory Category { get; set; }
    public string Message { get; set; } = "";
    public IssueLocation? Location { get; set; }
    public bool AutoFixAvailable { get; set; }
    public bool Ignored { get; set; }
}
