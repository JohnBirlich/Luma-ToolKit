using System.Text.Encodings.Web;
using System.Text.Json;
using LumaToolKit.Core.Models;
using LumaToolKit.Core.Utilities;

namespace LumaToolKit.Core.Services;

/// <summary>
/// Stores launcher settings exclusively in Data/Settings.json next to Luma-ToolKit.exe.
/// </summary>
public sealed class SettingsService : ISettingsService
{
    private static readonly JsonSerializerOptions ReadOptions = new()
    {
        PropertyNameCaseInsensitive = true,
        ReadCommentHandling = JsonCommentHandling.Skip,
        AllowTrailingCommas = true
    };

    private static readonly JsonSerializerOptions WriteOptions = new()
    {
        WriteIndented = true,
        Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping
    };

    private readonly IPathService _paths;
    private readonly ILoggerService _logger;
    private readonly ConfigFileSafety<LauncherSettings> _safety = new();

    public SettingsService(IPathService paths, ILoggerService logger)
    {
        _paths = paths;
        _logger = logger;
    }

    public LauncherSettings Load()
    {
        string path = _paths.SettingsPath;
        try
        {
            string? json = _safety.Read(path, _paths.BaseDirectory);
            if (json is null)
            {
                var defaults = new LauncherSettings();
                defaults.Normalize();
                Save(defaults, out _);
                return defaults;
            }

            LauncherSettings settings = ConfigFileSafety<LauncherSettings>.Parse(json, ReadOptions, null);
            settings.SelectedCategory = CategoryCatalog.NormalizeFilterKey(settings.SelectedCategory);
            settings.Normalize();
            _safety.Remember(settings);
            return settings;
        }
        catch (Exception ex) when (ex is JsonException or IOException or UnauthorizedAccessException)
        {
            _safety.Block();
            _logger.Warn("Settings", $"Не удалось прочитать Data/Settings.json ({ex.Message}). Сохранение заблокировано.");
            return _safety.LastGoodOr(() =>
            {
                var defaults = new LauncherSettings();
                defaults.Normalize();
                return defaults;
            });
        }
    }

    public bool Save(LauncherSettings settings, out string? errorMessage)
    {
        ArgumentNullException.ThrowIfNull(settings);
        if (!_safety.CanWrite(_paths.SettingsPath, _paths.BaseDirectory, ReadOptions, null, out errorMessage))
            return false;

        try
        {
            settings.SelectedCategory = CategoryCatalog.NormalizeFilterKey(settings.SelectedCategory);
            settings.Normalize();

            string json = JsonSerializer.Serialize(settings, WriteOptions) + Environment.NewLine;
            AtomicFileWriter.WriteAllText(_paths.SettingsPath, json);
            _safety.Remember(settings);
            errorMessage = null;
            return true;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or NotSupportedException)
        {
            _logger.Error("Settings", "Не удалось сохранить Data/Settings.json.", ex);
            errorMessage = ex.Message;
            return false;
        }
    }
}
