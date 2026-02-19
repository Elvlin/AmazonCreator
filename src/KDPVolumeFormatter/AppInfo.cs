using System.Reflection;
using System.Runtime.InteropServices;

namespace KDPVolumeFormatter;

/// <summary>
/// Central branding and support configuration. All UI strings and URLs read from here.
/// </summary>
public static class AppInfo
{
    public const string ProductName = "KDP Volume Formatter";
    public const string MakerLine = "Made by Elvlin © 2026";
    public const string SupportEmail = "warpoliver@gmail.com";
    public const string SupportUrl = "mailto:warpoliver@gmail.com";
    /// <summary>Optional: GitHub issues or other bug report URL. If set, Report a bug opens this; otherwise uses mailto with diagnostics.</summary>
    public const string? BugReportUrl = null;

    /// <summary>Absolute path to the running executable when available.</summary>
    public static string ExecutablePath =>
        Environment.ProcessPath
        ?? Path.Combine(AppContext.BaseDirectory, "KDPVolumeFormatter.exe");

    /// <summary>Folder containing the application executable (e.g. for "Projects" next to exe).</summary>
    public static string AppDirectory =>
        Path.GetDirectoryName(ExecutablePath)
        ?? AppContext.BaseDirectory
        ?? Environment.CurrentDirectory;

    /// <summary>Root folder for auto-created project folders (next to the exe).</summary>
    public static string DefaultProjectsRoot => Path.Combine(AppDirectory, "Projects");

    /// <summary>Folder path for app logs (e.g. for "Open logs folder").</summary>
    public static string LogsFolderPath =>
        Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            "KDPVolumeFormatter",
            "Logs");

    /// <summary>Default path for a new project: Projects\{sanitized title}\{sanitized title}.kdp.json under the exe.</summary>
    public static string GetDefaultProjectPath(string projectTitle)
    {
        var sanitized = string.IsNullOrWhiteSpace(projectTitle)
            ? "Untitled"
            : string.Join("_", (projectTitle ?? "").Trim().Split(Path.GetInvalidFileNameChars(), StringSplitOptions.RemoveEmptyEntries)).TrimStart('.');
        if (string.IsNullOrEmpty(sanitized)) sanitized = "Untitled";
        var dir = Path.Combine(DefaultProjectsRoot, sanitized);
        return Path.Combine(dir, sanitized + ".kdp.json");
    }

    /// <summary>Application version from assembly (e.g. 1.0.0.0).</summary>
    public static string Version
    {
        get
        {
            var asm = Assembly.GetExecutingAssembly();
            var version = asm.GetName().Version;
            if (version != null) return version.ToString();
            var info = asm.GetCustomAttribute<AssemblyInformationalVersionAttribute>();
            return info?.InformationalVersion ?? "1.0.0";
        }
    }

    /// <summary>Build timestamp based on executable write time (local machine time).</summary>
    public static string BuildStamp
    {
        get
        {
            try
            {
                var ts = File.GetLastWriteTime(ExecutablePath);
                return ts.ToString("yyyy-MM-dd HH:mm:ss");
            }
            catch
            {
                return "unknown";
            }
        }
    }

    /// <summary>Display string used in UI to identify the exact running build.</summary>
    public static string VersionWithBuildStamp => $"v{Version} | build {BuildStamp}";

    /// <summary>Diagnostics text: version, OS, runtime, etc. For clipboard and bug report body.</summary>
    public static string GetDiagnostics()
    {
        var os = RuntimeInformation.OSDescription?.Trim() ?? "Unknown";
        var arch = RuntimeInformation.OSArchitecture.ToString();
        var framework = RuntimeInformation.FrameworkDescription?.Trim() ?? "Unknown";
        return $"{ProductName} {VersionWithBuildStamp}\r\nEXE: {ExecutablePath}\r\nOS: {os}\r\nArchitecture: {arch}\r\nRuntime: {framework}\r\n";
    }

    /// <summary>mailto: link for bug report with subject and body prefilled.</summary>
    public static string GetBugReportMailto()
    {
        var subject = Uri.EscapeDataString(ProductName + " bug report");
        var body = Uri.EscapeDataString(GetDiagnostics());
        return $"mailto:{SupportEmail}?subject={subject}&body={body}";
    }
}
