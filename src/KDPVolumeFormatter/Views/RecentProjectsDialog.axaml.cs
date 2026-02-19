using System.Collections.Generic;
using Avalonia.Controls;
using Avalonia.Interactivity;

namespace KDPVolumeFormatter.Views;

public partial class RecentProjectsDialog : Window
{
    public RecentProjectsDialog()
    {
        InitializeComponent();
    }

    public void SetPaths(IEnumerable<string> paths)
    {
        PathList!.ItemsSource = paths;
    }

    public string? SelectedPath { get; private set; }

    private void OpenClicked(object? sender, RoutedEventArgs e)
    {
        SelectedPath = PathList!.SelectedItem as string;
        Close();
    }

    private void CancelClicked(object? sender, RoutedEventArgs e) => Close();
}
