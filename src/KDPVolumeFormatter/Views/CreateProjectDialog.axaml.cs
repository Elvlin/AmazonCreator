using Avalonia.Controls;
using Avalonia.Interactivity;

namespace KDPVolumeFormatter.Views;

public partial class CreateProjectDialog : Window
{
    public CreateProjectDialog()
    {
        InitializeComponent();
    }

    public void Set(string? title, string? author)
    {
        TitleBox!.Text = title ?? "";
        AuthorBox!.Text = author ?? "";
    }

    public bool ResultOk { get; private set; }
    public string BookTitle => TitleBox?.Text?.Trim() ?? "";
    public string Author => AuthorBox?.Text?.Trim() ?? "";

    private void OkClicked(object? sender, RoutedEventArgs e)
    {
        ResultOk = true;
        Close();
    }
}
