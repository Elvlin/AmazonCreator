using Avalonia.Controls;
using Avalonia.Interactivity;
using Avalonia;
using System.Diagnostics;
using System.IO;

namespace KDPVolumeFormatter.Views;

public partial class MessageDialog : Window
{
    public MessageDialog()
    {
        InitializeComponent();
    }

    public void SetMessage(string title, string message)
    {
        Title = title;
        MessageTextBox!.Text = message;
    }

    private async void CopyClicked(object? sender, RoutedEventArgs e)
    {
        var text = MessageTextBox?.Text ?? "";
        var clipboard = TopLevel.GetTopLevel(this)?.Clipboard;
        if (clipboard != null)
            await clipboard.SetTextAsync(text);
    }

    private void OpenLogFolderClicked(object? sender, RoutedEventArgs e)
    {
        try
        {
            var logDir = Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                "KDPVolumeFormatter",
                "logs");
            Directory.CreateDirectory(logDir);
            Process.Start(new ProcessStartInfo
            {
                FileName = "explorer.exe",
                Arguments = logDir,
                UseShellExecute = true
            });
        }
        catch
        {
            // Non-fatal; keep dialog usable even if folder open fails.
        }
    }

    private void OkClicked(object? sender, RoutedEventArgs e) => Close();
}
