using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Linq;
using Avalonia.Controls;
using Avalonia.Interactivity;
using KDPVolumeFormatter.Services;

namespace KDPVolumeFormatter.Views;

public sealed class KeybindingRow
{
    public string ActionKey { get; set; } = "";
    public string ActionDisplayName { get; set; } = "";
    public string Shortcut { get; set; } = "";
}

public partial class SettingsDialog : Window
{
    private ObservableCollection<KeybindingRow> _keybindingRows = new();

    public SettingsDialog()
    {
        InitializeComponent();
        KeybindingList!.ItemsSource = _keybindingRows;
    }

    public void Set(string apiKey, string imageModel)
    {
        var d = AppSettings.LoadFull();
        if (d.Provider == "Gemini") d.GeminiApiKey = apiKey;
        else if (d.Provider == "OpenAI") d.OpenAIApiKey = apiKey;
        d.ModelImage = imageModel;
        Set(d);
    }

    public void Set(AppSettingsDto dto)
    {
        ProviderCombo!.SelectedIndex = dto.Provider switch
        {
            "Gemini" => 1,
            "Local" => 2,
            _ => 0
        };
        OpenAIApiKeyBox!.Text = dto.OpenAIApiKey ?? "";
        GeminiApiKeyBox!.Text = dto.GeminiApiKey ?? "";
        LocalBaseUrlBox!.Text = dto.LocalBaseUrl ?? "http://localhost:11434";
        LocalModelNameBox!.Text = dto.LocalModelName ?? "";
        PrintFontNameBox!.Text = dto.DefaultPrintFontName ?? "Times New Roman";
        PrintFontSizePtBox!.Text = (dto.DefaultPrintFontSizePt > 0 ? dto.DefaultPrintFontSizePt : 12).ToString();
        KindleIndentBox!.Text = (dto.DefaultKindleFirstLineIndentInches > 0 ? dto.DefaultKindleFirstLineIndentInches : 0.2).ToString("F2");
        SceneBreakStyleCombo!.SelectedIndex = dto.DefaultSceneBreakStyleIndex >= 0 && dto.DefaultSceneBreakStyleIndex <= 1 ? dto.DefaultSceneBreakStyleIndex : 0;
        ReformatModeCombo!.SelectedIndex = dto.UseLlmForKdpReformat ? 1 : 0;

        _keybindingRows.Clear();
        var displayNames = new Dictionary<string, string>(System.StringComparer.OrdinalIgnoreCase)
        {
            ["New"] = "New",
            ["Open"] = "Open...",
            ["Save"] = "Save",
            ["SaveAs"] = "Save As...",
            ["Undo"] = "Undo",
            ["ImportChapters"] = "Import Chapters",
            ["RecentProjects"] = "Recent Projects",
            ["Exit"] = "Exit",
            ["Settings"] = "Settings",
            ["About"] = "About"
        };
        var defaults = AppSettings.GetDefaultKeybindings();
        var order = new[] { "New", "Open", "Save", "SaveAs", "Undo", "ImportChapters", "RecentProjects", "Exit", "Settings", "About" };
        foreach (var key in order)
        {
            if (!defaults.TryGetValue(key, out var defaultShortcut)) defaultShortcut = "";
            var shortcut = dto.Keybindings.TryGetValue(key, out var s) ? s : defaultShortcut;
            _keybindingRows.Add(new KeybindingRow
            {
                ActionKey = key,
                ActionDisplayName = displayNames.TryGetValue(key, out var dn) ? dn : key,
                Shortcut = shortcut ?? ""
            });
        }
        UpdateProviderPanels();
        UpdateTextModelList(dto.ModelText);
        UpdateReformatTextModelList(dto.ModelTextReformat);
        UpdateImageModelList(dto.ModelImage);
    }

    private void UpdateTextModelList(string? currentModelId)
    {
        var idx = ProviderCombo!.SelectedIndex;
        IReadOnlyList<ImageModelOption> list = idx == 0 ? AppSettings.OpenAITextModels : idx == 1 ? AppSettings.GeminiTextModels : Array.Empty<ImageModelOption>();
        ModelTextCombo!.ItemsSource = list;
        ModelTextCombo.IsEnabled = idx == 0 || idx == 1;
        var selected = list.FirstOrDefault(m => string.Equals(m.Id, currentModelId, StringComparison.OrdinalIgnoreCase)) ?? list.FirstOrDefault();
        ModelTextCombo.SelectedItem = selected;
    }

    private void UpdateReformatTextModelList(string? currentModelId)
    {
        var idx = ProviderCombo!.SelectedIndex;
        var list = new List<ImageModelOption>
        {
            new("", idx == 2 ? "(Use Local model name)" : "(Use Text model above)")
        };
        if (idx == 0) list.AddRange(AppSettings.OpenAITextModels);
        else if (idx == 1) list.AddRange(AppSettings.GeminiTextModels);
        ModelTextReformatCombo!.ItemsSource = list;
        ModelTextReformatCombo.IsEnabled = idx == 0 || idx == 1;
        var selected = list.FirstOrDefault(m => string.Equals(m.Id, currentModelId, StringComparison.OrdinalIgnoreCase)) ?? list[0];
        ModelTextReformatCombo.SelectedItem = selected;
    }

    private void UpdateImageModelList(string? currentModelId)
    {
        var idx = ProviderCombo!.SelectedIndex;
        IReadOnlyList<ImageModelOption> list = idx == 0 ? AppSettings.OpenAIImageModels : idx == 1 ? AppSettings.GeminiImageModels : Array.Empty<ImageModelOption>();
        ModelImageCombo!.ItemsSource = list;
        ModelImageCombo.IsEnabled = idx == 0 || idx == 1;
        var selected = list.FirstOrDefault(m => string.Equals(m.Id, currentModelId, StringComparison.OrdinalIgnoreCase)) ?? list.FirstOrDefault();
        ModelImageCombo.SelectedItem = selected;
    }

    public void SetInitialTab(int tabIndex)
    {
        if (MainTabs != null)
            MainTabs.SelectedIndex = Math.Max(0, Math.Min(tabIndex, 2));
    }

    public bool ResultOk { get; private set; }

    public AppSettingsDto GetResult()
    {
        var dto = new AppSettingsDto
        {
            Provider = ProviderCombo!.SelectedIndex switch { 1 => "Gemini", 2 => "Local", _ => "OpenAI" },
            OpenAIApiKey = OpenAIApiKeyBox?.Text ?? "",
            GeminiApiKey = GeminiApiKeyBox?.Text ?? "",
            LocalBaseUrl = LocalBaseUrlBox?.Text?.Trim() ?? "http://localhost:11434",
            LocalModelName = LocalModelNameBox?.Text?.Trim() ?? "",
            ModelText = (ModelTextCombo?.SelectedItem as ImageModelOption)?.Id ?? "",
            UseLlmForKdpReformat = (ReformatModeCombo?.SelectedIndex ?? 0) == 1,
            ModelTextReformat = (ModelTextReformatCombo?.SelectedItem as ImageModelOption)?.Id ?? "",
            ModelImage = (ModelImageCombo?.SelectedItem as ImageModelOption)?.Id ?? "",
            DefaultPrintFontName = PrintFontNameBox?.Text?.Trim() ?? "Times New Roman",
            DefaultPrintFontSizePt = int.TryParse(PrintFontSizePtBox?.Text, out var fs) && fs >= 6 && fs <= 72 ? fs : 12,
            DefaultKindleFirstLineIndentInches = double.TryParse(KindleIndentBox?.Text, System.Globalization.NumberStyles.Any, System.Globalization.CultureInfo.InvariantCulture, out var ki) && ki >= 0 ? ki : 0.2,
            DefaultSceneBreakStyleIndex = SceneBreakStyleCombo?.SelectedIndex ?? 0
        };
        dto.Keybindings = new Dictionary<string, string>(System.StringComparer.OrdinalIgnoreCase);
        foreach (var row in _keybindingRows)
            dto.Keybindings[row.ActionKey] = row.Shortcut?.Trim() ?? "";
        return dto;
    }

    private void UpdateProviderPanels()
    {
        var idx = ProviderCombo!.SelectedIndex;
        OpenAIPanel!.IsVisible = idx == 0;
        GeminiPanel!.IsVisible = idx == 1;
        LocalPanel!.IsVisible = idx == 2;
    }

    private void ProviderCombo_SelectionChanged(object? sender, SelectionChangedEventArgs e)
    {
        UpdateProviderPanels();
        UpdateTextModelList(null);
        UpdateReformatTextModelList(null);
        UpdateImageModelList(null);
    }

    private void OkClicked(object? sender, RoutedEventArgs e)
    {
        ResultOk = true;
        Close();
    }

    private void CancelClicked(object? sender, RoutedEventArgs e) => Close();
}
