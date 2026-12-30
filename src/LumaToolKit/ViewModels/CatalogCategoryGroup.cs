using LumaToolKit.Services;
using System.Collections.ObjectModel;

namespace LumaToolKit.ViewModels;

public sealed class CatalogCategoryGroup : ObservableObject
{
    public CatalogCategoryGroup(string key, string displayName, string iconKey, string accentHex)
    {
        Key = key;
        _displayName = displayName;
        IconKey = iconKey;
        AccentHex = accentHex;
        Apps = [];
    }

    public string Key { get; }
    private readonly string _displayName;
    public string DisplayName => LocalizationService.Translate(_displayName);
    public void RefreshLocalizedProperties() => OnPropertyChanged(nameof(DisplayName));
    public string IconKey { get; }
    public string AccentHex { get; }
    public ObservableCollection<AppCardViewModel> Apps { get; }
    public int Count => Apps.Count;
}
