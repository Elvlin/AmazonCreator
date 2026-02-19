using System;
using System.IO;
using System.Net.Http;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Threading;
using System.Threading.Tasks;

namespace KDPVolumeFormatter.Services;

public static class AIClient
{
    private static readonly HttpClient HttpClient = new() { Timeout = TimeSpan.FromSeconds(120) };

    public static async Task<(string? Text, string? Error)> GenerateTextWithErrorAsync(
        string provider,
        AppSettingsDto config,
        string prompt,
        string? modelOverride = null,
        int? maxOutputTokens = null)
    {
        var textModel = string.IsNullOrWhiteSpace(modelOverride) ? config.ModelText : modelOverride.Trim();
        var localModel = string.IsNullOrWhiteSpace(modelOverride) ? config.LocalModelName : modelOverride.Trim();
        return provider switch
        {
            "OpenAI" => await CallOpenAIAsync(config.OpenAIApiKey, "https://api.openai.com", textModel, prompt, maxOutputTokens).ConfigureAwait(false),
            "Local" => await CallLocalAsync(config.LocalBaseUrl?.TrimEnd('/') ?? "http://localhost:11434", localModel, prompt, maxOutputTokens).ConfigureAwait(false),
            "Gemini" => await CallGeminiAsync(config.GeminiApiKey, textModel, prompt, maxOutputTokens).ConfigureAwait(false),
            _ => (null, "Unsupported provider.")
        };
    }

    public static async Task<(byte[]? Image, string? Error)> GenerateImageWithErrorAsync(string provider, AppSettingsDto config, string prompt, string? imageSize = null, string? referenceImagePath = null)
    {
        var model = config?.ModelImage?.Trim();
        if (string.IsNullOrEmpty(model)) return (null, "Image model is not set.");
        var size = string.IsNullOrWhiteSpace(imageSize) ? "1024x1024" : imageSize.Trim();
        return provider switch
        {
            "OpenAI" => await CallOpenAIImagesAsync(config!.OpenAIApiKey!, "https://api.openai.com", model, prompt, size, referenceImagePath).ConfigureAwait(false),
            "Gemini" => await CallGeminiImagenAsync(config!.GeminiApiKey!, model, prompt, referenceImagePath, size).ConfigureAwait(false),
            _ => (null, "Provider does not support image generation.")
        };
    }

    /// <summary>Generate an image from a text prompt. Uses config.ModelImage. Returns PNG bytes or null.</summary>
    public static async Task<byte[]?> GenerateImageAsync(string provider, AppSettingsDto config, string prompt, string? imageSize = null, string? referenceImagePath = null)
    {
        var (img, _) = await GenerateImageWithErrorAsync(provider, config, prompt, imageSize, referenceImagePath).ConfigureAwait(false);
        return img;
    }

    public static async Task<string?> GenerateTextAsync(
        string provider,
        AppSettingsDto config,
        string prompt,
        string? modelOverride = null,
        int? maxOutputTokens = null)
    {
        var (text, _) = await GenerateTextWithErrorAsync(provider, config, prompt, modelOverride, maxOutputTokens).ConfigureAwait(false);
        return text;
    }

    private static async Task<(string? Text, string? Error)> CallLocalAsync(string baseUrl, string model, string prompt, int? maxOutputTokens = null)
    {
        var openAiResult = await CallOpenAIAsync(null, baseUrl, string.IsNullOrWhiteSpace(model) ? "llama2" : model, prompt, maxOutputTokens).ConfigureAwait(false);
        if (openAiResult.Text != null) return openAiResult;
        var ollamaResult = await CallOllamaAsync(baseUrl, string.IsNullOrWhiteSpace(model) ? "llama2" : model, prompt, maxOutputTokens).ConfigureAwait(false);
        if (ollamaResult.Text != null) return ollamaResult;
        return (null, $"Local provider failed. OpenAI-compatible: {openAiResult.Error ?? "unknown"}; Ollama: {ollamaResult.Error ?? "unknown"}");
    }

    private static async Task<(string? Text, string? Error)> CallOllamaAsync(string baseUrl, string model, string prompt, int? maxOutputTokens = null)
    {
        var url = baseUrl + "/api/generate";
        object body = maxOutputTokens is > 0
            ? new { model, prompt, stream = false, options = new { num_predict = maxOutputTokens.Value } }
            : new { model, prompt, stream = false };
        using var req = new HttpRequestMessage(HttpMethod.Post, url);
        req.Content = new StringContent(JsonSerializer.Serialize(body), Encoding.UTF8, "application/json");
        try
        {
            var res = await HttpClient.SendAsync(req).ConfigureAwait(false);
            var json = await res.Content.ReadAsStringAsync().ConfigureAwait(false);
            if (!res.IsSuccessStatusCode)
                return (null, BuildDetailedHttpError("Ollama", url, model, res.StatusCode, json));
            var doc = JsonDocument.Parse(json);
            if (doc.RootElement.TryGetProperty("response", out var response))
                return (response.GetString()?.Trim(), null);
        }
        catch (Exception ex) { return (null, BuildDetailedException("Ollama", url, model, ex)); }
        return (null, "No response text.");
    }

    private static async Task<(string? Text, string? Error)> CallOpenAIAsync(string? apiKey, string baseUrl, string model, string prompt, int? maxOutputTokens = null)
    {
        try
        {
            var resolvedModel = string.IsNullOrWhiteSpace(model) ? "gpt-5-mini" : model.Trim();
            var isOfficialOpenAI = baseUrl.Contains("api.openai.com", StringComparison.OrdinalIgnoreCase);
            if (isOfficialOpenAI && IsResponsesApiModel(resolvedModel))
            {
                var responsesResult = await CallOpenAIResponsesAsync(apiKey, baseUrl, resolvedModel, prompt, maxOutputTokens).ConfigureAwait(false);
                if (responsesResult.Text != null) return responsesResult;
                if (!string.IsNullOrWhiteSpace(responsesResult.Error) &&
                    responsesResult.Error.Contains("unsupported", StringComparison.OrdinalIgnoreCase))
                {
                    return await CallOpenAIChatCompletionsAsync(apiKey, baseUrl, resolvedModel, prompt, maxOutputTokens).ConfigureAwait(false);
                }
                return responsesResult;
            }
            return await CallOpenAIChatCompletionsAsync(apiKey, baseUrl, resolvedModel, prompt, maxOutputTokens).ConfigureAwait(false);
        }
        catch (Exception ex)
        {
            return (null, BuildDetailedException("OpenAI", baseUrl + "/v1/chat/completions", model, ex));
        }
    }

    private static bool IsResponsesApiModel(string model)
    {
        return model.StartsWith("gpt-5", StringComparison.OrdinalIgnoreCase);
    }

    private static async Task<(string? Text, string? Error)> CallOpenAIChatCompletionsAsync(string? apiKey, string baseUrl, string model, string prompt, int? maxOutputTokens = null)
    {
        var url = baseUrl + "/v1/chat/completions";
        var maxTokens = Math.Clamp(maxOutputTokens ?? 500, 1, 32768);
        var body = new
        {
            model,
            messages = new[] { new { role = "user", content = prompt } },
            max_tokens = maxTokens
        };
        using var req = new HttpRequestMessage(HttpMethod.Post, url);
        req.Content = new StringContent(JsonSerializer.Serialize(body), Encoding.UTF8, "application/json");
        if (!string.IsNullOrWhiteSpace(apiKey))
            req.Headers.TryAddWithoutValidation("Authorization", "Bearer " + apiKey);
        try
        {
            var res = await HttpClient.SendAsync(req).ConfigureAwait(false);
            var json = await res.Content.ReadAsStringAsync().ConfigureAwait(false);
            if (!res.IsSuccessStatusCode)
                return (null, BuildDetailedHttpError("OpenAI", url, model, res.StatusCode, json));
            var doc = JsonDocument.Parse(json);
            if (doc.RootElement.TryGetProperty("choices", out var choices) && choices.GetArrayLength() > 0)
            {
                var content = choices[0].GetProperty("message").GetProperty("content").GetString();
                if (!string.IsNullOrWhiteSpace(content)) return (content.Trim(), null);
            }
        }
        catch (Exception ex)
        {
            return (null, BuildDetailedException("OpenAI", url, model, ex));
        }
        return (null, "No response text. Endpoint: " + url + " | Model: " + model);
    }

    private static async Task<(string? Text, string? Error)> CallOpenAIResponsesAsync(string? apiKey, string baseUrl, string model, string prompt, int? maxOutputTokens = null)
    {
        var url = baseUrl.TrimEnd('/') + "/v1/responses";
        var body = new JsonObject
        {
            ["model"] = model,
            ["input"] = prompt
        };
        if (maxOutputTokens is > 0)
            body["max_output_tokens"] = maxOutputTokens.Value;
        using var req = new HttpRequestMessage(HttpMethod.Post, url);
        req.Content = new StringContent(body.ToJsonString(), Encoding.UTF8, "application/json");
        if (!string.IsNullOrWhiteSpace(apiKey))
            req.Headers.TryAddWithoutValidation("Authorization", "Bearer " + apiKey);
        try
        {
            var res = await HttpClient.SendAsync(req).ConfigureAwait(false);
            var json = await res.Content.ReadAsStringAsync().ConfigureAwait(false);
            if (!res.IsSuccessStatusCode)
                return (null, BuildDetailedHttpError("OpenAI", url, model, res.StatusCode, json));
            if (TryExtractResponsesText(json, out var text))
                return (text, null);

            var status = TryGetJsonString(json, "status") ?? "";
            var responseId = TryGetJsonString(json, "id") ?? "";
            if (!string.IsNullOrWhiteSpace(responseId) &&
                (status.Equals("in_progress", StringComparison.OrdinalIgnoreCase) ||
                 status.Equals("queued", StringComparison.OrdinalIgnoreCase)))
            {
                var retrieveUrl = baseUrl.TrimEnd('/') + "/v1/responses/" + responseId;
                for (var i = 0; i < 20; i++)
                {
                    await Task.Delay(500).ConfigureAwait(false);
                    using var getReq = new HttpRequestMessage(HttpMethod.Get, retrieveUrl);
                    if (!string.IsNullOrWhiteSpace(apiKey))
                        getReq.Headers.TryAddWithoutValidation("Authorization", "Bearer " + apiKey);
                    var pollRes = await HttpClient.SendAsync(getReq).ConfigureAwait(false);
                    var pollJson = await pollRes.Content.ReadAsStringAsync().ConfigureAwait(false);
                    if (!pollRes.IsSuccessStatusCode)
                        return (null, BuildDetailedHttpError("OpenAI", retrieveUrl, model, pollRes.StatusCode, pollJson));
                    if (TryExtractResponsesText(pollJson, out var pollText))
                        return (pollText, null);

                    var pollStatus = TryGetJsonString(pollJson, "status") ?? "";
                    if (pollStatus.Equals("completed", StringComparison.OrdinalIgnoreCase))
                        return (null, BuildNoTextError("OpenAI", retrieveUrl, model, pollJson, pollStatus));
                    if (pollStatus.Equals("failed", StringComparison.OrdinalIgnoreCase) ||
                        pollStatus.Equals("cancelled", StringComparison.OrdinalIgnoreCase) ||
                        pollStatus.Equals("incomplete", StringComparison.OrdinalIgnoreCase))
                        return (null, BuildNoTextError("OpenAI", retrieveUrl, model, pollJson, pollStatus));
                }
                return (null, BuildNoTextError("OpenAI", retrieveUrl, model, json, "timeout_waiting_for_completion"));
            }
            return (null, BuildNoTextError("OpenAI", url, model, json, status));
        }
        catch (Exception ex)
        {
            return (null, BuildDetailedException("OpenAI", url, model, ex));
        }
    }

    private static async Task<(string? Text, string? Error)> CallGeminiAsync(string apiKey, string model, string prompt, int? maxOutputTokens = null)
    {
        if (string.IsNullOrWhiteSpace(apiKey)) return (null, "Gemini API key is empty.");
        var modelId = string.IsNullOrWhiteSpace(model) ? "gemini-2.5-flash" : model.Trim();
        var url = $"https://generativelanguage.googleapis.com/v1beta/models/{Uri.EscapeDataString(modelId)}:generateContent?key={Uri.EscapeDataString(apiKey)}";
        var tokenLimit = Math.Clamp(maxOutputTokens ?? 500, 1, 32768);
        var body = new
        {
            contents = new[] { new { parts = new[] { new { text = prompt } } } },
            generationConfig = new { maxOutputTokens = tokenLimit }
        };
        using var req = new HttpRequestMessage(HttpMethod.Post, url);
        req.Content = new StringContent(JsonSerializer.Serialize(body), Encoding.UTF8, "application/json");
        try
        {
            var res = await HttpClient.SendAsync(req).ConfigureAwait(false);
            var json = await res.Content.ReadAsStringAsync().ConfigureAwait(false);
            if (!res.IsSuccessStatusCode)
                return (null, BuildDetailedHttpError("Gemini", url, modelId, res.StatusCode, json));
            var doc = JsonDocument.Parse(json);
            if (doc.RootElement.TryGetProperty("candidates", out var candidates) && candidates.GetArrayLength() > 0)
            {
                var content = candidates[0].GetProperty("content").GetProperty("parts")[0].GetProperty("text").GetString();
                return (content?.Trim(), null);
            }
        }
        catch (Exception ex)
        {
            return (null, BuildDetailedException("Gemini", url, modelId, ex));
        }
        return (null, "No response text. Endpoint: " + url + " | Model: " + modelId);
    }

    private static async Task<(byte[]? Image, string? Error)> CallOpenAIImagesAsync(string apiKey, string baseUrl, string model, string prompt, string size, string? referenceImagePath)
    {
        if (string.IsNullOrWhiteSpace(apiKey)) return (null, "OpenAI API key is empty.");
        var includeResponseFormat = model.StartsWith("dall-e-", StringComparison.OrdinalIgnoreCase);
        try
        {
            if (!string.IsNullOrWhiteSpace(referenceImagePath) && File.Exists(referenceImagePath))
            {
                var (editRes, editJson) = await SendOpenAIImageEditRequestAsync(baseUrl.TrimEnd('/') + "/v1/images/edits", apiKey, model, prompt, size, referenceImagePath).ConfigureAwait(false);
                if (!editRes.IsSuccessStatusCode)
                    return (null, BuildDetailedHttpError("OpenAI", baseUrl.TrimEnd('/') + "/v1/images/edits", model, editRes.StatusCode, editJson));
                var (editBytes, editParseError) = await ParseOpenAIImageResponseAsync(editJson).ConfigureAwait(false);
                if (editBytes != null && editBytes.Length > 0) return (editBytes, null);
                return (null, editParseError ?? "No image bytes in edit response.");
            }

            var url = baseUrl.TrimEnd('/') + "/v1/images/generations";
            var (res, json) = await SendOpenAIImagesRequestAsync(url, apiKey, model, prompt, includeResponseFormat, size).ConfigureAwait(false);
            if (!res.IsSuccessStatusCode && includeResponseFormat)
            {
                var err = ExtractErrorMessage(json);
                if (err.Contains("unknown parameter", StringComparison.OrdinalIgnoreCase) &&
                    err.Contains("response_format", StringComparison.OrdinalIgnoreCase))
                {
                    (res, json) = await SendOpenAIImagesRequestAsync(url, apiKey, model, prompt, includeResponseFormat: false, size).ConfigureAwait(false);
                }
            }
            if (!res.IsSuccessStatusCode)
            {
                var err = ExtractErrorMessage(json);
                var sizeRejected = err.Contains("size", StringComparison.OrdinalIgnoreCase) &&
                                   (err.Contains("invalid", StringComparison.OrdinalIgnoreCase) ||
                                    err.Contains("unsupported", StringComparison.OrdinalIgnoreCase));
                if (sizeRejected && !string.Equals(size, "1024x1024", StringComparison.Ordinal))
                    (res, json) = await SendOpenAIImagesRequestAsync(url, apiKey, model, prompt, includeResponseFormat: false, "1024x1024").ConfigureAwait(false);
            }
            if (!res.IsSuccessStatusCode)
                return (null, BuildDetailedHttpError("OpenAI", url, model, res.StatusCode, json));
            var (bytes, parseError) = await ParseOpenAIImageResponseAsync(json).ConfigureAwait(false);
            if (bytes != null && bytes.Length > 0) return (bytes, null);
            return (null, parseError ?? "No image bytes in response.");
        }
        catch (Exception ex) { return (null, BuildDetailedException("OpenAI", baseUrl.TrimEnd('/') + "/v1/images/generations", model, ex)); }
    }

    private static async Task<(HttpResponseMessage Response, string Body)> SendOpenAIImagesRequestAsync(
        string url, string apiKey, string model, string prompt, bool includeResponseFormat, string size)
    {
        object body = includeResponseFormat
            ? new { model, prompt, n = 1, size, response_format = "b64_json" }
            : new { model, prompt, n = 1, size };
        using var req = new HttpRequestMessage(HttpMethod.Post, url);
        req.Content = new StringContent(JsonSerializer.Serialize(body), Encoding.UTF8, "application/json");
        req.Headers.TryAddWithoutValidation("Authorization", "Bearer " + apiKey);
        var res = await HttpClient.SendAsync(req).ConfigureAwait(false);
        var json = await res.Content.ReadAsStringAsync().ConfigureAwait(false);
        return (res, json);
    }

    private static async Task<(HttpResponseMessage Response, string Body)> SendOpenAIImageEditRequestAsync(
        string url, string apiKey, string model, string prompt, string size, string referenceImagePath)
    {
        using var req = new HttpRequestMessage(HttpMethod.Post, url);
        using var multipart = new MultipartFormDataContent();
        multipart.Add(new StringContent(model), "model");
        multipart.Add(new StringContent(prompt), "prompt");
        multipart.Add(new StringContent("1"), "n");
        multipart.Add(new StringContent(size), "size");

        var imageBytes = await File.ReadAllBytesAsync(referenceImagePath).ConfigureAwait(false);
        var imageContent = new ByteArrayContent(imageBytes);
        var ext = Path.GetExtension(referenceImagePath).ToLowerInvariant();
        imageContent.Headers.ContentType = new System.Net.Http.Headers.MediaTypeHeaderValue(
            ext == ".jpg" || ext == ".jpeg" ? "image/jpeg" : "image/png");
        multipart.Add(imageContent, "image", Path.GetFileName(referenceImagePath));
        req.Content = multipart;
        req.Headers.TryAddWithoutValidation("Authorization", "Bearer " + apiKey);

        var res = await HttpClient.SendAsync(req).ConfigureAwait(false);
        var json = await res.Content.ReadAsStringAsync().ConfigureAwait(false);
        return (res, json);
    }

    private static async Task<(byte[]? Bytes, string? Error)> ParseOpenAIImageResponseAsync(string json)
    {
        var doc = JsonDocument.Parse(json);
        if (!doc.RootElement.TryGetProperty("data", out var data) || data.GetArrayLength() == 0)
            return (null, "No image data in response.");
        var first = data[0];
        if (first.TryGetProperty("b64_json", out var b64))
        {
            var b64Str = b64.GetString();
            if (!string.IsNullOrEmpty(b64Str)) return (Convert.FromBase64String(b64Str), null);
        }
        if (first.TryGetProperty("url", out var urlEl))
        {
            var imageUrl = urlEl.GetString();
            if (!string.IsNullOrWhiteSpace(imageUrl))
            {
                try
                {
                    var bytes = await HttpClient.GetByteArrayAsync(imageUrl).ConfigureAwait(false);
                    if (bytes.Length > 0) return (bytes, null);
                }
                catch (Exception ex)
                {
                    return (null, "Image URL download failed: " + ex.Message);
                }
            }
        }
        return (null, "No b64_json or image URL in response.");
    }

    private static async Task<(byte[]? Image, string? Error)> CallGeminiImagenAsync(string apiKey, string modelId, string prompt, string? referenceImagePath, string size)
    {
        if (string.IsNullOrWhiteSpace(apiKey)) return (null, "Gemini API key is empty.");
        var finalPrompt = prompt;
        if (!string.IsNullOrWhiteSpace(referenceImagePath) && File.Exists(referenceImagePath))
        {
            var styleLock = await BuildGeminiStyleLockFromReferenceAsync(apiKey, referenceImagePath).ConfigureAwait(false);
            if (!string.IsNullOrWhiteSpace(styleLock))
            {
                finalPrompt =
                    prompt + "\n\nSTYLE/CHARACTER CONTINUITY (HARD CONSTRAINT):\n" +
                    styleLock + "\n" +
                    "- Keep the same main character identity from reference cover.\n" +
                    "- Keep face structure, hairstyle, outfit motifs, silhouette, and rendering style consistent.\n" +
                    "- Do not redesign protagonist; only change pose/scene/action.";
            }
        }
        var url = $"https://generativelanguage.googleapis.com/v1beta/models/{Uri.EscapeDataString(modelId)}:predict?key={Uri.EscapeDataString(apiKey)}";
        var parameters = new JsonObject
        {
            ["sampleCount"] = 1
        };
        var aspectRatio = TryMapAspectRatio(size);
        if (!string.IsNullOrWhiteSpace(aspectRatio))
            parameters["aspectRatio"] = aspectRatio;
        var body = new
        {
            instances = new[] { new { prompt = finalPrompt } },
            parameters
        };
        using var req = new HttpRequestMessage(HttpMethod.Post, url);
        req.Content = new StringContent(JsonSerializer.Serialize(body), Encoding.UTF8, "application/json");
        try
        {
            var res = await HttpClient.SendAsync(req).ConfigureAwait(false);
            var json = await res.Content.ReadAsStringAsync().ConfigureAwait(false);
            if (!res.IsSuccessStatusCode && !string.IsNullOrWhiteSpace(aspectRatio))
            {
                var err = ExtractErrorMessage(json);
                var aspectRejected = err.Contains("aspect", StringComparison.OrdinalIgnoreCase) &&
                                     (err.Contains("invalid", StringComparison.OrdinalIgnoreCase) ||
                                      err.Contains("unsupported", StringComparison.OrdinalIgnoreCase));
                if (aspectRejected)
                {
                    var retryBody = new
                    {
                        instances = new[] { new { prompt = finalPrompt } },
                        parameters = new { sampleCount = 1 }
                    };
                    using var retryReq = new HttpRequestMessage(HttpMethod.Post, url);
                    retryReq.Content = new StringContent(JsonSerializer.Serialize(retryBody), Encoding.UTF8, "application/json");
                    res = await HttpClient.SendAsync(retryReq).ConfigureAwait(false);
                    json = await res.Content.ReadAsStringAsync().ConfigureAwait(false);
                }
            }
            if (!res.IsSuccessStatusCode)
                return (null, BuildDetailedHttpError("Gemini", url, modelId, res.StatusCode, json));
            var doc = JsonDocument.Parse(json);
            if (doc.RootElement.TryGetProperty("predictions", out var predictions) && predictions.GetArrayLength() > 0)
            {
                var first = predictions[0];
                if (first.TryGetProperty("bytesBase64Encoded", out var b64))
                {
                    var b64Str = b64.GetString();
                    if (!string.IsNullOrEmpty(b64Str)) return (Convert.FromBase64String(b64Str), null);
                }
                if (first.TryGetProperty("image", out var img) && img.TryGetProperty("bytesBase64Encoded", out var b64Img))
                {
                    var b64Str = b64Img.GetString();
                    if (!string.IsNullOrEmpty(b64Str)) return (Convert.FromBase64String(b64Str), null);
                }
            }
        }
        catch (Exception ex) { return (null, BuildDetailedException("Gemini", url, modelId, ex)); }
        return (null, "No image bytes in response.");
    }

    private static string? TryMapAspectRatio(string size)
    {
        if (string.IsNullOrWhiteSpace(size)) return null;
        return size.Trim() switch
        {
            "1024x1536" => "2:3",
            "1536x1024" => "3:2",
            "1024x1024" => "1:1",
            _ => null
        };
    }

    private static async Task<string?> BuildGeminiStyleLockFromReferenceAsync(string apiKey, string referenceImagePath)
    {
        try
        {
            var ext = Path.GetExtension(referenceImagePath).ToLowerInvariant();
            var mime = ext == ".jpg" || ext == ".jpeg" ? "image/jpeg" : "image/png";
            var bytes = await File.ReadAllBytesAsync(referenceImagePath).ConfigureAwait(false);
            if (bytes.Length == 0) return null;

            var url = $"https://generativelanguage.googleapis.com/v1beta/models/gemini-2.5-flash:generateContent?key={Uri.EscapeDataString(apiKey)}";
            var body = new
            {
                contents = new[]
                {
                    new
                    {
                        parts = new object[]
                        {
                            new { text =
                                "Extract strict style + character continuity constraints from this cover image for next-volume cover generation. " +
                                "Return only short bullet lines. Include: face traits, hair, body build, outfit motifs, color palette, brush/render style, lighting mood." },
                            new { inline_data = new { mime_type = mime, data = Convert.ToBase64String(bytes) } }
                        }
                    }
                },
                generationConfig = new { maxOutputTokens = 220 }
            };

            using var req = new HttpRequestMessage(HttpMethod.Post, url);
            req.Content = new StringContent(JsonSerializer.Serialize(body), Encoding.UTF8, "application/json");
            var res = await HttpClient.SendAsync(req).ConfigureAwait(false);
            var json = await res.Content.ReadAsStringAsync().ConfigureAwait(false);
            if (!res.IsSuccessStatusCode) return null;
            var doc = JsonDocument.Parse(json);
            if (doc.RootElement.TryGetProperty("candidates", out var candidates) && candidates.GetArrayLength() > 0)
            {
                var parts = candidates[0].GetProperty("content").GetProperty("parts");
                for (var i = 0; i < parts.GetArrayLength(); i++)
                {
                    var p = parts[i];
                    if (p.TryGetProperty("text", out var textEl))
                    {
                        var txt = textEl.GetString();
                        if (!string.IsNullOrWhiteSpace(txt)) return txt.Trim();
                    }
                }
            }
        }
        catch { }
        return null;
    }

    private static bool TryExtractResponsesText(string json, out string text)
    {
        text = "";
        try
        {
            var doc = JsonDocument.Parse(json);
            if (doc.RootElement.TryGetProperty("output_text", out var outputText))
            {
                var direct = outputText.GetString();
                if (!string.IsNullOrWhiteSpace(direct))
                {
                    text = direct.Trim();
                    return true;
                }
            }
            if (doc.RootElement.TryGetProperty("output", out var outputArr) && outputArr.ValueKind == JsonValueKind.Array)
            {
                var sb = new StringBuilder();
                foreach (var item in outputArr.EnumerateArray())
                {
                    if (!item.TryGetProperty("content", out var contentArr) || contentArr.ValueKind != JsonValueKind.Array) continue;
                    foreach (var part in contentArr.EnumerateArray())
                    {
                        if (part.TryGetProperty("text", out var textEl))
                            sb.Append(textEl.GetString());
                    }
                }
                var merged = sb.ToString().Trim();
                if (!string.IsNullOrWhiteSpace(merged))
                {
                    text = merged;
                    return true;
                }
            }
        }
        catch { }
        return false;
    }

    private static string? TryGetJsonString(string json, string property)
    {
        try
        {
            var doc = JsonDocument.Parse(json);
            if (doc.RootElement.TryGetProperty(property, out var p) && p.ValueKind == JsonValueKind.String)
                return p.GetString();
        }
        catch { }
        return null;
    }

    private static string BuildDetailedHttpError(string provider, string endpoint, string model, System.Net.HttpStatusCode statusCode, string? body)
    {
        var msg = $"HTTP {(int)statusCode}: {ExtractErrorMessage(body)}\nEndpoint: {endpoint}\nModel: {model}";
        LogError(provider, endpoint, model, msg, body);
        return msg;
    }

    private static string BuildNoTextError(string provider, string endpoint, string model, string? body, string? status)
    {
        var s = string.IsNullOrWhiteSpace(status) ? "unknown" : status;
        var msg = $"No response text. Status: {s}\nEndpoint: {endpoint}\nModel: {model}\nBody: {Truncate(body, 800)}";
        LogError(provider, endpoint, model, msg, body);
        return msg;
    }

    private static string BuildDetailedException(string provider, string endpoint, string model, Exception ex)
    {
        var msg = $"Request failed: {ex.Message}\nEndpoint: {endpoint}\nModel: {model}";
        LogError(provider, endpoint, model, msg, ex.ToString());
        return msg;
    }

    private static string Truncate(string? value, int max)
    {
        if (string.IsNullOrEmpty(value)) return "";
        return value.Length <= max ? value : value[..max] + "...";
    }

    private static void LogError(string provider, string endpoint, string model, string message, string? body)
    {
        try
        {
            var dir = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "KDPVolumeFormatter", "logs");
            Directory.CreateDirectory(dir);
            var path = Path.Combine(dir, "ai-errors.log");
            var line = $"[{DateTime.Now:yyyy-MM-dd HH:mm:ss}] Provider={provider} Model={model}\nEndpoint={endpoint}\nMessage={message}\nBody={Truncate(body, 4000)}\n---\n";
            File.AppendAllText(path, line);
        }
        catch { }
    }

    private static string ExtractErrorMessage(string? json)
    {
        if (string.IsNullOrWhiteSpace(json)) return "Empty response body.";
        try
        {
            var doc = JsonDocument.Parse(json);
            if (doc.RootElement.TryGetProperty("error", out var error))
            {
                if (error.ValueKind == JsonValueKind.String) return error.GetString() ?? "Unknown error.";
                if (error.TryGetProperty("message", out var message)) return message.GetString() ?? "Unknown error.";
            }
            if (doc.RootElement.TryGetProperty("message", out var rootMsg)) return rootMsg.GetString() ?? "Unknown error.";
        }
        catch { }
        return json.Length > 300 ? json[..300] + "..." : json;
    }
}
