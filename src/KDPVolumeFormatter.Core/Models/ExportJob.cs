namespace KDPVolumeFormatter.Core.Models;

public sealed class ExportJob
{
    public string JobId { get; set; } = "";
    public string VolumeId { get; set; } = "";
    public List<string> Targets { get; set; } = new(); // EPUB, CoverJpg, PrintPdf, PrintDocx, WrapCover
    public string OutputFolder { get; set; } = "";
    public string NamingPattern { get; set; } = "";
    public bool IncludeFrontMatter { get; set; } = true;
    public bool IncludeBackMatter { get; set; } = true;
    public DateTime? CompletedAt { get; set; }
    public JobStatus Status { get; set; }
    public string? Error { get; set; }
}
