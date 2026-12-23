using System.Net;
using System.Text.Json;

namespace TerrariaInGameWiki;

/// <summary>
/// Normalizes AI provider endpoints, detects provider protocols (OpenAI-compatible vs Anthropic Messages),
/// and imports provider configurations from JSON, .env key-value pairs, raw API keys, or base URLs.
/// </summary>
internal static class AiProviderImporter
{
    internal static bool IsLoopback(Uri uri) =>
        uri.IdnHost.Equals("localhost", StringComparison.OrdinalIgnoreCase) ||
        (IPAddress.TryParse(uri.IdnHost.Trim('[', ']'), out var addr) && IPAddress.IsLoopback(addr));

    internal static bool IsAnthropic(AiPlannerSettings settings)
    {
        if (Uri.TryCreate(settings.EndpointUrl, UriKind.Absolute, out var uri))
        {
            string path=uri.AbsolutePath.TrimEnd('/');
            if(path.EndsWith("/chat/completions",StringComparison.OrdinalIgnoreCase))return false;
            if(path.EndsWith("/messages",StringComparison.OrdinalIgnoreCase))return true;
        }
        return AiPlannerPresets.Find(settings.ProviderPreset)?.IsAnthropic==true;
    }

    internal static string NormalizeEndpoint(string raw, string? presetHint = null)
    {
        string text = (raw ?? "").Trim();
        if (text.Length == 0) return "";
        if (!Uri.TryCreate(text, UriKind.Absolute, out var uri) || uri.Scheme is not ("http" or "https"))
            return text;

        if (uri.UserInfo.Length != 0 || uri.Fragment.Length != 0) return text;
        string path = uri.AbsolutePath.TrimEnd('/');
        var matched = MatchPresetByEndpoint(text);
        bool anthropic = matched?.IsAnthropic ?? AiPlannerPresets.Find(presetHint)?.IsAnthropic == true;
        if (path.Length == 0)
            path = matched != null ? new Uri(matched.EndpointUrl).AbsolutePath : anthropic ? "/v1/messages" : "/v1/chat/completions";
        else if (path.EndsWith("/v1", StringComparison.OrdinalIgnoreCase))
            path += anthropic ? "/messages" : "/chat/completions";
        else if (!anthropic && (path.EndsWith("/v2", StringComparison.OrdinalIgnoreCase) ||
            path.EndsWith("/v3", StringComparison.OrdinalIgnoreCase) || path.EndsWith("/v4", StringComparison.OrdinalIgnoreCase) ||
            path.EndsWith("/openai", StringComparison.OrdinalIgnoreCase)))
            path += "/chat/completions";
        return uri.GetLeftPart(UriPartial.Authority) + path + uri.Query;
    }

    private static AiPlannerSettings Merge(AiPlannerSettings current, string? provider, string? endpoint,
        string? model, string? key)
    {
        var preset = AiPlannerPresets.Find(provider);
        bool hasEndpoint = !string.IsNullOrWhiteSpace(endpoint);
        string address = hasEndpoint ? NormalizeEndpoint(endpoint!, provider) :
            preset is { EndpointUrl.Length: > 0 } ? preset.EndpointUrl : current.EndpointUrl;
        var matched = hasEndpoint ? MatchPresetByEndpoint(address) : null;
        preset = matched ?? preset;
        string id = preset?.Id ?? provider ?? (hasEndpoint ? "Custom" : current.ProviderPreset);
        bool sameOrigin = Uri.TryCreate(current.EndpointUrl, UriKind.Absolute, out var oldUri) &&
            Uri.TryCreate(address, UriKind.Absolute, out var newUri) &&
            string.Equals(oldUri.GetLeftPart(UriPartial.Authority), newUri.GetLeftPart(UriPartial.Authority), StringComparison.OrdinalIgnoreCase);
        bool keepModel = sameOrigin && id.Equals(current.ProviderPreset, StringComparison.OrdinalIgnoreCase);
        return current.WithEndpoint(id,address) with
        {
            Model = !string.IsNullOrWhiteSpace(model) ? model :
                !keepModel && preset is {DefaultModel.Length: > 0} ? preset.DefaultModel : current.Model,
            ApiKey = !string.IsNullOrWhiteSpace(key) ? key : sameOrigin ? current.ApiKey : "",
            ApiKeyOrigin = !string.IsNullOrWhiteSpace(key) || !sameOrigin ? null : current.ApiKeyOrigin
        };
    }

    internal static AiProviderPreset? MatchPresetByEndpoint(string endpoint)
    {
        if (!Uri.TryCreate(endpoint, UriKind.Absolute, out var uri))
            return null;
        foreach (var preset in AiPlannerPresets.All)
        {
            if (string.IsNullOrEmpty(preset.EndpointUrl)) continue;
            if (Uri.TryCreate(preset.EndpointUrl, UriKind.Absolute, out var pUri) &&
                (string.Equals(pUri.Host, uri.Host, StringComparison.OrdinalIgnoreCase) || IsLoopback(pUri) && IsLoopback(uri)) &&
                pUri.Port == uri.Port)
                return preset;
        }
        return null;
    }

    internal static string ExportTemplateJson(AiPlannerSettings settings, bool includeKey = false)
    {
        var obj = new
        {
            provider = settings.ProviderPreset,
            endpoint = settings.EndpointUrl,
            model = settings.Model,
            api_key = includeKey ? settings.ApiKey : "",
            context_window = settings.ContextWindowMessages,
            max_output_tokens = settings.MaxOutputTokens,
            timeout_seconds = settings.TimeoutSeconds
        };
        return JsonSerializer.Serialize(obj, new JsonSerializerOptions { WriteIndented = true });
    }

    internal static bool TryImport(string rawText, AiPlannerSettings current, out AiPlannerSettings updated, out string summary)
    {
        if(!Parse(rawText,current,out updated,out summary))return false;
        if(!Uri.TryCreate(updated.EndpointUrl,UriKind.Absolute,out var uri) || uri.Host.Length==0 ||
            uri.UserInfo.Length>0 || uri.Fragment.Length>0 ||
            !(uri.Scheme=="https" || uri.Scheme=="http" && IsLoopback(uri)))
        {
            updated=current;
            summary=WikiL10n.T("端点无效。远程连接需要 HTTPS。","Invalid endpoint. Remote connections require HTTPS.");
            return false;
        }
        if(updated.ApiKey.Any(char.IsControl))
        {
            updated=current;
            summary=WikiL10n.T("密钥包含无效字符。","Invalid key characters.");
            return false;
        }
        return true;
    }

    private static bool Parse(string rawText,AiPlannerSettings current,out AiPlannerSettings updated,out string summary)
    {
        updated = current;
        string trimmed = (rawText ?? "").Trim();
        if (trimmed.Length == 0)
        {
            summary = WikiL10n.T("剪贴板为空，无法导入。", "Clipboard is empty.");
            return false;
        }

        // 1. JSON format (supports standard & third-party key names)
        if (trimmed.StartsWith('{'))
        {
            if (TryImportJson(trimmed, current, out updated, out summary))return true;
            summary=WikiL10n.T("JSON 配置无效。","Invalid JSON configuration.");
            return false;
        }

        // 2. .env / KEY=VALUE lines
        if (trimmed.Contains('=') && !trimmed.StartsWith("http://", StringComparison.OrdinalIgnoreCase) &&
            !trimmed.StartsWith("https://", StringComparison.OrdinalIgnoreCase))
        {
            if (TryImportEnvLines(trimmed, current, out updated, out summary))
                return true;
            if (summary.Length>0) return false;
        }

        // 3. Raw URL
        if (Uri.TryCreate(trimmed, UriKind.Absolute, out var uri) && uri.Scheme is "http" or "https")
        {
            updated = Merge(current, null, trimmed, null, null);
            summary = WikiL10n.T($"已导入端点（{updated.ProviderPreset}）", $"Imported endpoint ({updated.ProviderPreset})");
            return true;
        }

        // 4. Raw API Key with known prefix auto-detection
        if (!trimmed.Any(char.IsWhiteSpace) && trimmed.Length >= 16)
        {
            AiProviderPreset? detected = trimmed switch
            {
                _ when trimmed.StartsWith("sk-ant-", StringComparison.Ordinal) => AiPlannerPresets.Find("Claude"),
                _ when trimmed.StartsWith("AIza", StringComparison.Ordinal) => AiPlannerPresets.Find("Gemini"),
                _ when trimmed.StartsWith("sk-or-v1-", StringComparison.Ordinal) => AiPlannerPresets.Find("OpenRouter"),
                _ when trimmed.StartsWith("gsk_", StringComparison.Ordinal) => AiPlannerPresets.Find("Groq"),
                _ when trimmed.StartsWith("xai-", StringComparison.Ordinal) => AiPlannerPresets.Find("xAI"),
                _ => null
            };
            if (detected != null)
            {
                updated = current.WithEndpoint(detected.Id, detected.EndpointUrl) with
                {
                    Model = detected.DefaultModel,
                    ApiKey = trimmed
                };
                summary = WikiL10n.T($"已自动识别并导入 {detected.DisplayName} Key", $"Auto-detected & imported {detected.DisplayName} key");
                return true;
            }
            if (trimmed.StartsWith("sk-", StringComparison.Ordinal))
            {
                updated = current with { ApiKey = trimmed };
                summary = WikiL10n.T($"已导入 API Key 到当前供应商（{current.ProviderPreset}）", $"Imported API key for {current.ProviderPreset}");
                return true;
            }
        }

        summary = WikiL10n.T(
            "未识别的配置格式。支持 JSON、.env 键值对、API 端点 URL 或 API Key。",
            "Unrecognized format. Supports JSON, .env lines, endpoint URL, or API key.");
        return false;
    }

    private static bool TryImportJson(string jsonText, AiPlannerSettings current, out AiPlannerSettings updated, out string summary)
    {
        updated = current;
        summary = "";
        try
        {
            using var doc = JsonDocument.Parse(jsonText);
            var root = doc.RootElement;
            if (root.ValueKind != JsonValueKind.Object) return false;

            // Unwrap common container keys if present
            if (root.TryGetProperty("ai", out var nested) && nested.ValueKind == JsonValueKind.Object) root = nested;
            else if (root.TryGetProperty("settings", out nested) && nested.ValueKind == JsonValueKind.Object) root = nested;

            string? Str(params string[] keys)
            {
                foreach (var prop in root.EnumerateObject())
                {
                    foreach (var k in keys)
                    {
                        if (string.Equals(prop.Name, k, StringComparison.OrdinalIgnoreCase) &&
                            prop.Value.ValueKind == JsonValueKind.String)
                            return prop.Value.GetString()?.Trim();
                    }
                }
                return null;
            }

            int? IntVal(params string[] keys)
            {
                foreach (var prop in root.EnumerateObject())
                {
                    foreach (var k in keys)
                    {
                        if (string.Equals(prop.Name, k, StringComparison.OrdinalIgnoreCase) &&
                            prop.Value.ValueKind == JsonValueKind.Number && prop.Value.TryGetInt32(out int v))
                            return v;
                    }
                }
                return null;
            }

            string? provider = Str("provider", "providerPreset", "provider_preset", "vendor");
            string? endpoint = Str("endpoint", "endpointUrl", "endpoint_url", "base_url", "baseUrl", "api_base", "apiBase", "url");
            string? model = Str("model", "modelName", "model_name", "default_model");
            string? key = Str("apiKey", "api_key", "key", "token", "secret");
            int? ctx = IntVal("contextWindowMessages", "context_window", "context");
            int? maxOut = IntVal("maxOutputTokens", "max_output_tokens", "max_tokens");

            if (provider == null && endpoint == null && model == null && key == null)
                return false;

            int? seconds = IntVal("timeoutSeconds", "timeout_seconds");
            var merged = Merge(current,provider,endpoint,model,key);
            updated = merged with
            {
                TimeoutSeconds = seconds ?? merged.TimeoutSeconds,
                ContextWindowMessages = ctx ?? current.ContextWindowMessages,
                MaxOutputTokens = maxOut ?? current.MaxOutputTokens
            };
            summary = WikiL10n.T($"已从 JSON 导入：{updated.ProviderPreset} / {updated.Model}", $"Imported JSON: {updated.ProviderPreset} / {updated.Model}");
            return true;
        }
        catch (JsonException)
        {
            return false;
        }
    }

    private static bool TryImportEnvLines(string text, AiPlannerSettings current, out AiPlannerSettings updated, out string summary)
    {
        updated = current;
        summary = "";
        string? provider = null, endpoint = null, model = null, key = null;
        string? keyVariable = null, inferredProvider = null;

        foreach (string rawLine in text.Split(['\r', '\n'], StringSplitOptions.RemoveEmptyEntries))
        {
            string line = rawLine.Trim();
            if (line.Length == 0 || line.StartsWith('#')) continue;
            if (line.StartsWith("export ", StringComparison.OrdinalIgnoreCase)) line = line[7..].Trim();
            int eq = line.IndexOf('=');
            if (eq <= 0) continue;
            string k = line[..eq].Trim().ToUpperInvariant();
            string v = line[(eq + 1)..].Trim().Trim('"', '\'');
            if (v.Length == 0) continue;

            string? identified = k switch
            {
                "OPENAI_API_KEY" => "OpenAI",
                "ANTHROPIC_API_KEY" or "CLAUDE_API_KEY" => "Claude",
                "GEMINI_API_KEY" or "GOOGLE_API_KEY" => "Gemini",
                "DEEPSEEK_API_KEY" => "DeepSeek",
                "OPENROUTER_API_KEY" => "OpenRouter",
                "GROQ_API_KEY" => "Groq",
                "XAI_API_KEY" => "xAI",
                "MISTRAL_API_KEY" => "Mistral",
                "TOGETHER_API_KEY" => "Together",
                "SILICONFLOW_API_KEY" => "SiliconFlow",
                "DASHSCOPE_API_KEY" or "QWEN_API_KEY" => "Qwen",
                "MOONSHOT_API_KEY" or "KIMI_API_KEY" => "Kimi",
                "ZHIPU_API_KEY" or "ZHIPUAI_API_KEY" => "Zhipu",
                _ => null
            };
            if (identified != null || k is "API_KEY" or "LLM_API_KEY")
            {
                if (keyVariable != null && (keyVariable != k || key != v))
                {
                    summary=WikiL10n.T("发现多个密钥字段，请每次只导入一个供应商。","Import one provider key at a time.");
                    return false;
                }
                keyVariable=k;
                key=v;
                inferredProvider=identified;
                continue;
            }
            switch (k)
            {
                case "OPENAI_BASE_URL" or "OPENAI_API_BASE" or "API_BASE" or "BASE_URL" or "ENDPOINT" or "LLM_ENDPOINT":
                    endpoint = v; break;
                case "MODEL" or "OPENAI_MODEL" or "LLM_MODEL" or "AI_MODEL":
                    model = v; break;
                case "PROVIDER" or "AI_PROVIDER":
                    provider = v; break;
            }
        }

        if (provider == null && endpoint == null && model == null && key == null)
            return false;

        // OpenAI-compatible clients often use OPENAI_API_KEY with a different API base.
        var target=endpoint==null?AiPlannerPresets.Find(provider):MatchPresetByEndpoint(endpoint);
        if (inferredProvider is not (null or "OpenAI") && target!=null && target.Id!=inferredProvider)
        {
            summary=WikiL10n.T("密钥的供应商与目标端点不一致。","Key provider and endpoint do not match.");
            return false;
        }
        provider??=inferredProvider;
        updated = Merge(current,provider,endpoint,model,key);
        summary = WikiL10n.T($"已从环境变量导入：{updated.ProviderPreset} / {updated.Model}", $"Imported env config: {updated.ProviderPreset} / {updated.Model}");
        return true;
    }
}
