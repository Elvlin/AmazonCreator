using System.Diagnostics;
using Avalonia.Controls;
using Avalonia.Interactivity;
using KDPVolumeFormatter;

namespace KDPVolumeFormatter.Views;

public partial class SupportDialog : Window
{
    public SupportDialog()
    {
        InitializeComponent();
        EmailButton!.Content = AppInfo.SupportEmail;
        var hasUrl = !string.IsNullOrWhiteSpace(AppInfo.SupportUrl) && AppInfo.SupportUrl.StartsWith("http", StringComparison.OrdinalIgnoreCase);
        if (hasUrl)
        {
            UrlButton!.Content = AppInfo.SupportUrl;
            UrlButton.IsVisible = true;
        }
    }

    private void EmailClicked(object? sender, RoutedEventArgs e)
    {
        try
        {
            Process.Start(new ProcessStartInfo
            {
                FileName = "mailto:" + AppInfo.SupportEmail,
                UseShellExecute = true
            });
        }
        catch { /* ignore */ }
    }

    private void UrlClicked(object? sender, RoutedEventArgs e)
    {
        if (string.IsNullOrWhiteSpace(AppInfo.SupportUrl) || !AppInfo.SupportUrl.StartsWith("http", StringComparison.OrdinalIgnoreCase))
            return;
        try
        {
            Process.Start(new ProcessStartInfo
            {
                FileName = AppInfo.SupportUrl,
                UseShellExecute = true
            });
        }
        catch { /* ignore */ }
    }

    private async void CopyDiagnosticsClicked(object? sender, RoutedEventArgs e)
    {
        var clipboard = (this as Avalonia.Controls.TopLevel)?.Clipboard;
        if (clipboard != null)
            await clipboard.SetTextAsync(AppInfo.GetDiagnostics());
    }

    private void OpenLogsFolderClicked(object? sender, RoutedEventArgs e)
    {
        var path = AppInfo.LogsFolderPath;
        try
        {
            if (!Directory.Exists(path))
                Directory.CreateDirectory(path);
            Process.Start(new ProcessStartInfo { FileName = path, UseShellExecute = true });
        }
        catch { /* ignore */ }
    }

    private void CloseClicked(object? sender, RoutedEventArgs e) => Close();
}
