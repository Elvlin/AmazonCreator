using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.ComponentModel;
using Avalonia.Controls;
using Avalonia.Interactivity;
using KDPVolumeFormatter.Core.Defaults;

namespace KDPVolumeFormatter.Views;

public sealed class TemplateRow : INotifyPropertyChanged
{
    private string _templateText;
    public string Id { get; set; } = "";
    public string Name { get; set; } = "";
    public string Description { get; set; } = "";
    public string DefaultTemplateText { get; set; } = "";
    public string TemplateText { get => _templateText; set { _templateText = value ?? ""; PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(TemplateText))); } }
    public bool UserEditable { get; set; } = true;
    public bool DefaultLocked { get; set; }

    public TemplateRow()
    {
        _templateText = "";
    }

    public void ResetToDefault() => TemplateText = DefaultTemplateText;

    public event PropertyChangedEventHandler? PropertyChanged;
}

public partial class TemplatesDialog : Window
{
    private readonly ObservableCollection<TemplateRow> _rows = new();
    public bool ResultOk { get; private set; }

    public TemplatesDialog()
    {
        InitializeComponent();
        TemplatesList!.ItemsSource = _rows;
    }

    public void SetTemplates(AppDefaultsDto defaults, IReadOnlyDictionary<string, string>? overrides = null)
    {
        _rows.Clear();
        if (defaults.PromptTemplates is { Count: > 0 } list)
        {
            foreach (var t in list)
            {
                var id = t.Id ?? "";
                var effective = (overrides != null && overrides.TryGetValue(id, out var o)) ? (o ?? "") : (t.TemplateText ?? "");
                _rows.Add(new TemplateRow
                {
                    Id = id,
                    Name = string.IsNullOrEmpty(t.Name) ? (t.Id ?? "") : t.Name,
                    Description = t.Description ?? "",
                    TemplateText = effective,
                    DefaultTemplateText = t.TemplateText ?? "",
                    UserEditable = t.UserEditable,
                    DefaultLocked = t.DefaultLocked
                });
            }
        }
        EmptyMessage!.IsVisible = _rows.Count == 0;
    }

    private void ResetClicked(object? sender, RoutedEventArgs e)
    {
        if ((sender as Control)?.DataContext is TemplateRow row)
            row.ResetToDefault();
    }

    private void TestRunClicked(object? sender, RoutedEventArgs e)
    {
        if ((sender as Control)?.DataContext is TemplateRow row)
        {
            var preview = row.TemplateText.Length > 200 ? row.TemplateText[..200] + "..." : row.TemplateText;
            if (string.IsNullOrWhiteSpace(preview)) preview = "(empty template)";
            var msg = new MessageDialog();
            msg.SetMessage("Test run: " + row.Name, preview);
            _ = msg.ShowDialog(this);
        }
    }

    public Dictionary<string, string> GetOverrides()
    {
        var result = new Dictionary<string, string>();
        foreach (var row in _rows)
        {
            var current = row.TemplateText ?? "";
            var def = row.DefaultTemplateText ?? "";
            if (!string.Equals(current, def, System.StringComparison.Ordinal))
                result[row.Id] = current;
        }
        return result;
    }

    private void SaveClicked(object? sender, RoutedEventArgs e)
    {
        ResultOk = true;
        Close();
    }

    private void CloseClicked(object? sender, RoutedEventArgs e) => Close();
}
