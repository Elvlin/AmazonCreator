using System.Diagnostics;
using Avalonia.Controls;
using Avalonia.Interactivity;
using KDPVolumeFormatter;

namespace KDPVolumeFormatter.Views;

public partial class AboutDialog : Window
{
    public AboutDialog()
    {
        InitializeComponent();
        ProductText!.Text = AppInfo.ProductName;
        VersionText!.Text = AppInfo.VersionWithBuildStamp + "\n" + AppInfo.ExecutablePath;
        MakerText!.Text = AppInfo.MakerLine;
        SupportText!.Text = "Support: " + AppInfo.SupportEmail;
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
            Process.Start(new ProcessStartInfo
            {
                FileName = path,
                UseShellExecute = true
            });
        }
        catch { /* ignore */ }
    }

    private void CloseClicked(object? sender, RoutedEventArgs e) => Close();
}
