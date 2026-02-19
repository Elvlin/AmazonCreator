using Avalonia.Controls;
using Avalonia.Interactivity;

namespace KDPVolumeFormatter.Views;

public partial class UserGuideDialog : Window
{
    public UserGuideDialog()
    {
        InitializeComponent();
    }

    private void CloseClicked(object? sender, RoutedEventArgs e) => Close();
}
