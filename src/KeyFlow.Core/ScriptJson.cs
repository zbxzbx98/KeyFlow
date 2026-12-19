using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Serialization;
using KeyFlow.Core.Models;

namespace KeyFlow.Core;

public sealed class ScriptFormatException : Exception
{
    public ScriptFormatException(string message, Exception? inner = null) : base(message, inner) { }
}

public static class ScriptJson
{
    public static readonly JsonSerializerOptions Options = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        PropertyNameCaseInsensitive = true,
        WriteIndented = true,
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
        Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
        Converters = { new JsonStringEnumConverter(JsonNamingPolicy.CamelCase) }
    };

    public static string Serialize(ScriptDocument document) => JsonSerializer.Serialize(document, Options);

    public static ScriptDocument Deserialize(string json)
    {
        ScriptDocument? document;
        try
        {
            document = JsonSerializer.Deserialize<ScriptDocument>(json, Options);
        }
        catch (JsonException ex)
        {
            throw new ScriptFormatException($"脚本 JSON 无法解析：{ex.Message}", ex);
        }

        if (document is null)
            throw new ScriptFormatException("脚本 JSON 内容为空。");
        if (document.FormatVersion != 1)
            throw new ScriptFormatException($"不支持的脚本版本 formatVersion={document.FormatVersion}，当前只支持版本 1。");
        document.Steps ??= new List<ScriptStep>();
        document.Name ??= "未命名脚本";
        document.Description ??= "";
        return document;
    }
}
