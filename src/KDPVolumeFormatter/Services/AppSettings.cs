using System.Collections.Generic;
using System.IO;
using System.Text.Json;

namespace KDPVolumeFormatter.Services;

/// <summary>Display option for image model dropdown (Id = API model id, DisplayName = label).</summary>
public sealed class ImageModelOption
{
    public string Id { get; }
    public string DisplayName { get; }
    public ImageModelOption(string id, string displayName) { Id = id; DisplayName = displayName; }
}

public sealed class AppSettingsDto
{
    public string Provider { get; set; } = "OpenAI";
    public string GeminiApiKey { get; set; } = "";
    public string OpenAIApiKey { get; set; } = "";
    public string LocalBaseUrl { get; set; } = "http://localhost:11434";
    public string LocalModelName { get; set; } = "";
    public string ModelImage { get; set; } = "";
    public string ModelText { get; set; } = "";
    public bool UseLlmForKdpReformat { get; set; }
    public string ModelTextReformat { get; set; } = "";
    public Dictionary<string, string> PromptTemplateOverrides { get; set; } = new();
    public Dictionary<string, string> Keybindings { get; set; } = new();
    public string ImportEncoding { get; set; } = "Auto";
    public List<string> DetectionRules { get; set; } = new();
    public string DefaultPrintFontName { get; set; } = "Times New Roman";
    public int DefaultPrintFontSizePt { get; set; } = 12;
    public double DefaultKindleFirstLineIndentInches { get; set; } = 0.2;
    public int DefaultSceneBreakStyleIndex { get; set; } = 0;
}

public static class AppSettings
{
    /// <summary>Curated OpenAI text models for prompt/summary processing.</summary>
    public static IReadOnlyList<ImageModelOption> OpenAITextModels { get; } = new[]
    {
        new ImageModelOption("gpt-5", "GPT-5"),
        new ImageModelOption("gpt-5-mini", "GPT-5 Mini"),
        new ImageModelOption("gpt-5-nano", "GPT-5 Nano"),
        new ImageModelOption("gpt-4o", "GPT-4o"),
        new ImageModelOption("gpt-4o-mini", "GPT-4o Mini")
    };

    /// <summary>Curated Gemini text models for prompt/summary processing.</summary>
    public static IReadOnlyList<ImageModelOption> GeminiTextModels { get; } = new[]
    {
        new ImageModelOption("gemini-2.5-pro", "Gemini 2.5 Pro"),
        new ImageModelOption("gemini-2.5-flash", "Gemini 2.5 Flash"),
        new ImageModelOption("gemini-2.5-flash-lite", "Gemini 2.5 Flash-Lite")
    };

    /// <summary>Published OpenAI image models for /v1/images/generations.</summary>
    public static IReadOnlyList<ImageModelOption> OpenAIImageModels { get; } = new[]
    {
        new ImageModelOption("dall-e-2", "DALL-E 2"),
        new ImageModelOption("dall-e-3", "DALL-E 3"),
        new ImageModelOption("gpt-image-1", "GPT Image 1"),
        new ImageModelOption("gpt-image-1-mini", "GPT Image 1 Mini"),
        new ImageModelOption("gpt-image-1.5", "GPT Image 1.5")
    };

    /// <summary>Published Gemini/Imagen models for image generation.</summary>
    public static IReadOnlyList<ImageModelOption> GeminiImageModels { get; } = new[]
    {
        new ImageModelOption("imagen-3.0-generate-002", "Imagen 3"),
        new ImageModelOption("imagen-4.0-generate-001", "Imagen 4 (Standard)"),
        new ImageModelOption("imagen-4.0-ultra-generate-001", "Imagen 4 Ultra"),
        new ImageModelOption("imagen-4.0-fast-generate-001", "Imagen 4 Fast")
    };

    private static string SettingsPath =>
        Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            "KDPVolumeFormatter",
            "settings.json");

    public static AppSettingsDto LoadFull()
    {
        try
        {
            var dir = Path.GetDirectoryName(SettingsPath);
            if (!string.IsNullOrEmpty(dir)) Directory.CreateDirectory(dir);
            var json = File.ReadAllText(SettingsPath);
            var d = JsonSerializer.Deserialize<AppSettingsDto>(json);
            if (d == null) return new AppSettingsDto();
            d.PromptTemplateOverrides ??= new Dictionary<string, string>();
            if (d.Keybindings.Count == 0)
                d.Keybindings = GetDefaultKeybindings();
            return d;
        }
        catch
        {
            var d = new AppSettingsDto();
            d.Keybindings = GetDefaultKeybindings();
            return d;
        }
    }

    public static Dictionary<string, string> GetDefaultKeybindings()
    {
        return new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
        {
            ["New"] = "Ctrl+N",
            ["Open"] = "Ctrl+O",
            ["Save"] = "Ctrl+S",
            ["SaveAs"] = "Ctrl+Shift+S",
            ["Undo"] = "Ctrl+Z",
            ["ImportChapters"] = "Ctrl+I",
            ["RecentProjects"] = "",
            ["Exit"] = "Alt+F4",
            ["Settings"] = "",
            ["About"] = ""
        };
    }

    public static void SaveFull(AppSettingsDto dto)
    {
        try
        {
            var dir = Path.GetDirectoryName(SettingsPath);
            if (!string.IsNullOrEmpty(dir)) Directory.CreateDirectory(dir);
            File.WriteAllText(SettingsPath, JsonSerializer.Serialize(dto, new JsonSerializerOptions { WriteIndented = true }));
        }
        catch { /* ignore */ }
    }

    public static (string ApiKey, string ImageModel) Load()
    {
        var d = LoadFull();
        var key = d.Provider switch
        {
            "Gemini" => d.GeminiApiKey,
            "OpenAI" => d.OpenAIApiKey,
            _ => ""
        };
        return (key, d.ModelImage);
    }

    public static void Save(string apiKey, string imageModel)
    {
        var d = LoadFull();
        if (d.Provider == "Gemini") d.GeminiApiKey = apiKey;
        else if (d.Provider == "OpenAI") d.OpenAIApiKey = apiKey;
        d.ModelImage = imageModel;
        SaveFull(d);
    }
}
