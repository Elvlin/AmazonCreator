using System.Text.Json;
using System.Text.Json.Serialization;
using KDPVolumeFormatter.Core.Models;
using KDPVolumeFormatter.Core.Defaults;
using System.Linq;

namespace KDPVolumeFormatter.Core.Services;

public sealed class ProjectService
{
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        WriteIndented = true,
        Converters = { new JsonStringEnumConverter() }
    };

    private Project? _current;
    private Project? _undoSnapshot;
    private string? _currentFilePath;
    private readonly Func<Project, CancellationToken, Task>? _autosaveCallback;
    private CancellationTokenSource? _autosaveCts;
    private readonly TimeSpan _autosaveDebounce = TimeSpan.FromMilliseconds(500);

    public Project? Current => _current;
    public string? CurrentFilePath => _currentFilePath;
    public bool CanUndo => _undoSnapshot is not null;

    public ProjectService(Func<Project, CancellationToken, Task>? autosaveCallback = null)
    {
        _autosaveCallback = autosaveCallback;
    }

    public event Action<Project?>? ProjectChanged;
    public event Action? UndoStateChanged;

    public Project New(AppDefaultsDto defaults)
    {
        _current = DefaultsLoader.CreateBlankProject(defaults);
        _currentFilePath = null;
        _undoSnapshot = null;
        ProjectChanged?.Invoke(_current);
        UndoStateChanged?.Invoke();
        return _current;
    }

    public void DuplicateCurrent(AppDefaultsDto defaults)
    {
        if (_current is null) return;
        var clone = Clone(_current);
        clone.ProjectId = Guid.NewGuid().ToString("N")[..12];
        clone.Name = _current.Name + " (copy)";
        clone.CreatedAt = DateTime.UtcNow;
        clone.UpdatedAt = DateTime.UtcNow;
        clone.ExportHistory = new List<ExportJob>();
        clone.Issues = new List<Issue>();
        foreach (var c in clone.Covers)
        {
            c.ApprovedArtDraftId = null;
            c.ArtDrafts = c.ArtDrafts.Select(d => new CoverDraft { DraftId = d.DraftId, CreatedAt = d.CreatedAt, Source = d.Source, ImagePath = d.ImagePath, PromptUsed = d.PromptUsed, Approved = false }).ToList();
        }
        foreach (var img in clone.Images)
            img.Status = ImageAssetStatus.Draft;
        _current = clone;
        _currentFilePath = null;
        ProjectChanged?.Invoke(_current);
        UndoStateChanged?.Invoke();
    }

    public async Task<Project?> LoadAsync(string filePath, CancellationToken ct = default)
    {
        await using var stream = File.OpenRead(filePath);
        var project = await JsonSerializer.DeserializeAsync<Project>(stream, JsonOptions, ct);
        if (project is null) return null;
        _current = project;
        _currentFilePath = filePath;
        _undoSnapshot = null;
        ProjectChanged?.Invoke(_current);
        UndoStateChanged?.Invoke();
        return _current;
    }

    public async Task SaveAsync(string? filePath = null, CancellationToken ct = default)
    {
        if (_current is null) return;
        var path = filePath ?? _currentFilePath ?? throw new InvalidOperationException("No file path set.");
        var tempPath = path + ".tmp";
        await using (var stream = File.Create(tempPath))
        {
            await JsonSerializer.SerializeAsync(stream, _current, JsonOptions, ct);
        }
        File.Move(tempPath, path, overwrite: true);
        _currentFilePath = path;
        _current.UpdatedAt = DateTime.UtcNow;
    }

    public void SetFilePath(string path)
    {
        _currentFilePath = path;
    }

    public void Update(Action<Project> mutate)
    {
        if (_current is null) return;
        mutate(_current);
        _current.UpdatedAt = DateTime.UtcNow;
        NotifyAndDebounceAutosave();
        ProjectChanged?.Invoke(_current);
    }

    public void SnapshotForUndo()
    {
        if (_current is null) return;
        _undoSnapshot = Clone(_current);
        UndoStateChanged?.Invoke();
    }

    public void Undo()
    {
        if (_undoSnapshot is null || _current is null) return;
        _current = _undoSnapshot;
        _undoSnapshot = null;
        _current.UpdatedAt = DateTime.UtcNow;
        NotifyAndDebounceAutosave();
        ProjectChanged?.Invoke(_current);
        UndoStateChanged?.Invoke();
    }

    private void NotifyAndDebounceAutosave()
    {
        if (_autosaveCallback is null || _current is null) return;
        _autosaveCts?.Cancel();
        _autosaveCts = new CancellationTokenSource();
        var token = _autosaveCts.Token;
        var project = _current;
        _ = Task.Run(async () =>
        {
            try
            {
                await Task.Delay(_autosaveDebounce, token);
                await _autosaveCallback(project, token);
            }
            catch (OperationCanceledException) { }
        }, token);
    }

    private static Project Clone(Project p)
    {
        var json = JsonSerializer.Serialize(p, JsonOptions);
        return JsonSerializer.Deserialize<Project>(json, JsonOptions) ?? throw new InvalidOperationException("Clone deserialize failed.");
    }
}
