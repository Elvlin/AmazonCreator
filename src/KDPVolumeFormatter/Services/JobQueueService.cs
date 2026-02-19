using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Runtime.CompilerServices;

namespace KDPVolumeFormatter.Services;

public enum JobStatus { Pending, Running, Completed, Failed }

public sealed class JobItem : INotifyPropertyChanged
{
    private string _id = "";
    private string _name = "";
    private JobStatus _status;
    private string? _errorMessage;

    public string Id { get => _id; set => SetField(ref _id, value); }
    public string Name { get => _name; set => SetField(ref _name, value); }
    public JobStatus Status { get => _status; set => SetField(ref _status, value); }
    public string? ErrorMessage { get => _errorMessage; set => SetField(ref _errorMessage, value); }

    public event PropertyChangedEventHandler? PropertyChanged;

    private void SetField<T>(ref T field, T value, [CallerMemberName] string? name = null)
    {
        if (EqualityComparer<T>.Default.Equals(field, value)) return;
        field = value;
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(name));
    }
}

public sealed class JobQueueService
{
    private readonly ObservableCollection<JobItem> _jobs = new();

    public ObservableCollection<JobItem> Jobs => _jobs;
    public int Count => _jobs.Count;
    public int RunningCount => _jobs.Count(j => j.Status == JobStatus.Running);

    public event Action? Changed;

    public void Add(string name, out string id)
    {
        id = Guid.NewGuid().ToString("N")[..8];
        var item = new JobItem { Id = id, Name = name, Status = JobStatus.Pending };
        _jobs.Add(item);
        Changed?.Invoke();
    }

    public void SetRunning(string id)
    {
        var item = _jobs.FirstOrDefault(j => j.Id == id);
        if (item != null) { item.Status = JobStatus.Running; item.ErrorMessage = null; Changed?.Invoke(); }
    }

    public void SetRunningStage(string id, string stage)
    {
        var item = _jobs.FirstOrDefault(j => j.Id == id);
        if (item != null)
        {
            item.Status = JobStatus.Running;
            item.ErrorMessage = null;
            item.Name = string.IsNullOrWhiteSpace(stage) ? item.Name : stage;
            Changed?.Invoke();
        }
    }

    public void SetCompleted(string id)
    {
        var item = _jobs.FirstOrDefault(j => j.Id == id);
        if (item != null) { item.Status = JobStatus.Completed; item.ErrorMessage = null; Changed?.Invoke(); }
    }

    public void SetFailed(string id, string? message = null)
    {
        var item = _jobs.FirstOrDefault(j => j.Id == id);
        if (item != null) { item.Status = JobStatus.Failed; item.ErrorMessage = message; Changed?.Invoke(); }
    }

    public void Remove(string id)
    {
        var item = _jobs.FirstOrDefault(j => j.Id == id);
        if (item != null) { _jobs.Remove(item); Changed?.Invoke(); }
    }

    public void ClearCompleted()
    {
        for (int i = _jobs.Count - 1; i >= 0; i--)
        {
            if (_jobs[i].Status == JobStatus.Completed || _jobs[i].Status == JobStatus.Failed)
                _jobs.RemoveAt(i);
        }
        Changed?.Invoke();
    }
}
