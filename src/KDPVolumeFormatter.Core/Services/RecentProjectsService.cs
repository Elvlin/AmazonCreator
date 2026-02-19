using System.Text.Json;

namespace KDPVolumeFormatter.Core.Services;

public sealed class RecentProjectsService
{
    private const int MaxRecent = 10;
    private readonly string _configPath;
    private readonly List<string> _paths = new();

    public RecentProjectsService()
    {
        var appData = Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData);
        var dir = Path.Combine(appData, "KDPVolumeFormatter");
        Directory.CreateDirectory(dir);
        _configPath = Path.Combine(dir, "recent.json");
        Load();
    }

    public IReadOnlyList<string> Paths => _paths;

    public void Add(string filePath)
    {
        if (string.IsNullOrWhiteSpace(filePath)) return;
        var normalized = Path.GetFullPath(filePath);
        _paths.RemoveAll(p => string.Equals(p, normalized, StringComparison.OrdinalIgnoreCase));
        _paths.Insert(0, normalized);
        while (_paths.Count > MaxRecent) _paths.RemoveAt(_paths.Count - 1);
        Save();
    }

    public void Clear()
    {
        _paths.Clear();
        Save();
    }

    private void Load()
    {
        try
        {
            if (!File.Exists(_configPath)) return;
            var json = File.ReadAllText(_configPath);
            var list = JsonSerializer.Deserialize<List<string>>(json);
            if (list is null) return;
            _paths.Clear();
            foreach (var p in list.Take(MaxRecent))
                if (!string.IsNullOrWhiteSpace(p) && File.Exists(p))
                    _paths.Add(p);
        }
        catch { /* ignore */ }
    }

    private void Save()
    {
        try
        {
            var json = JsonSerializer.Serialize(_paths);
            File.WriteAllText(_configPath, json);
        }
        catch { /* ignore */ }
    }
}
