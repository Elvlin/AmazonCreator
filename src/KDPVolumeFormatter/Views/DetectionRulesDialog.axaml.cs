using System.Collections.ObjectModel;
using Avalonia.Controls;
using Avalonia.Interactivity;
using KDPVolumeFormatter.Services;

namespace KDPVolumeFormatter.Views;

public partial class DetectionRulesDialog : Window
{
    private readonly ObservableCollection<string> _rules = new();

    public DetectionRulesDialog()
    {
        InitializeComponent();
        var dto = AppSettings.LoadFull();
        foreach (var r in dto.DetectionRules ?? new List<string>())
            _rules.Add(r);
        RulesList!.ItemsSource = _rules;
    }

    private void AddClicked(object? sender, RoutedEventArgs e)
    {
        _rules.Add("^Chapter \\d+");
    }

    private void RemoveClicked(object? sender, RoutedEventArgs e)
    {
        if (RulesList?.SelectedItem is string s)
            _rules.Remove(s);
    }

    private void OkClicked(object? sender, RoutedEventArgs e)
    {
        var dto = AppSettings.LoadFull();
        dto.DetectionRules = _rules.ToList();
        AppSettings.SaveFull(dto);
        Close();
    }
}
