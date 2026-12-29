using System.Text.Json;

namespace LumaToolKit.Core.Services;

/// <summary>Never turn a failed read into permission to overwrite the user's configuration.</summary>
internal sealed class ConfigFileSafety<T> where T : class
{
    private string? _lastGoodSnapshot;
    private bool _blocked;

    public string? Read(string path, string baseDirectory)
    {
        try
        {
            return File.ReadAllText(path);
        }
        catch (Exception ex) when (ex is FileNotFoundException or DirectoryNotFoundException)
        {
            // File.Exists returns false on I/O errors, inaccessible files and detached media.
            // Only initialize a genuinely new document under the existing launcher root.
            if (_lastGoodSnapshot is not null || _blocked || !Directory.Exists(baseDirectory))
                throw new IOException("Файл конфигурации временно недоступен. Исходные данные не изменены.", ex);
            return null;
        }
    }

    public void Block() => _blocked = true;

    public void Forget()
    {
        _lastGoodSnapshot = null;
        _blocked = false;
    }

    public void Remember(T value)
    {
        _lastGoodSnapshot = JsonSerializer.Serialize(value);
        _blocked = false;
    }

    public T LastGoodOr(Func<T> fallback) => _lastGoodSnapshot is null
        ? fallback() : JsonSerializer.Deserialize<T>(_lastGoodSnapshot) ?? fallback();

    public bool CanWrite(string path, string baseDirectory, JsonSerializerOptions options,
        string? requiredArray, out string? error)
    {
        if (_blocked)
        {
            error = "Сохранение заблокировано после ошибки чтения. Восстановите файл и обновите конфигурацию.";
            return false;
        }

        // Also protect callers which save without loading first, and files that became
        // corrupt/unavailable between loading and a later save.
        try
        {
            string? existing = Read(path, baseDirectory);
            if (existing is not null)
                Parse(existing, options, requiredArray);
            error = null;
            return true;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or JsonException)
        {
            Block();
            error = $"Сохранение заблокировано: исходный файл недоступен или повреждён ({ex.Message}).";
            return false;
        }
    }

    public static T Parse(string json, JsonSerializerOptions options, string? requiredArray)
    {
        using JsonDocument doc = JsonDocument.Parse(json, new JsonDocumentOptions
        {
            CommentHandling = options.ReadCommentHandling,
            AllowTrailingCommas = options.AllowTrailingCommas
        });
        if (doc.RootElement.ValueKind != JsonValueKind.Object)
            throw new JsonException("Ожидался JSON-объект.");
        if (requiredArray is not null && !doc.RootElement.EnumerateObject().Any(p =>
            string.Equals(p.Name, requiredArray, StringComparison.OrdinalIgnoreCase) && p.Value.ValueKind == JsonValueKind.Array))
            throw new JsonException($"Отсутствует массив {requiredArray}.");
        return JsonSerializer.Deserialize<T>(json, options) ?? throw new JsonException("Пустой документ.");
    }
}
