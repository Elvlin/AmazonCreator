using Avalonia.Controls;
using Avalonia.Interactivity;
using KDPVolumeFormatter.Services;

namespace KDPVolumeFormatter.Views;

public partial class ImportSettingsDialog : Window
{
    public ImportSettingsDialog()
    {
        InitializeComponent();
        var dto = AppSettings.LoadFull();
        EncodingCombo!.SelectedIndex = dto.ImportEncoding switch
        {
            "UTF-8" => 1,
            "UTF-8 (BOM)" => 2,
            "Windows-1252" => 3,
            _ => 0
        };
    }

    private void OkClicked(object? sender, RoutedEventArgs e)
    {
        var dto = AppSettings.LoadFull();
        dto.ImportEncoding = EncodingCombo!.SelectedIndex switch
        {
            1 => "UTF-8",
            2 => "UTF-8 (BOM)",
            3 => "Windows-1252",
            _ => "Auto"
        };
        AppSettings.SaveFull(dto);
        Close();
    }
}
