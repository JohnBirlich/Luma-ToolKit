using System.Xml.Linq;
using Xunit;

namespace LumaToolKit.Tests;

public sealed class ThemeResourceDictionaryTests
{
    private static readonly string RepoRoot = FindRepoRoot();

    [Fact]
    public void ApplicationBrandIconIncludesEveryWindowsSizeAndIsSharedAcrossShellSurfaces()
    {
        string appRoot = Path.Combine(RepoRoot, "src", "LumaToolKit");
        byte[] icon = File.ReadAllBytes(Path.Combine(appRoot, "Assets", "luma.ico"));
        byte[] png = File.ReadAllBytes(Path.Combine(appRoot, "Assets", "luma-256.png"));
        Assert.Equal(0, System.Buffers.Binary.BinaryPrimitives.ReadUInt16LittleEndian(icon.AsSpan(0, 2)));
        Assert.Equal(1, System.Buffers.Binary.BinaryPrimitives.ReadUInt16LittleEndian(icon.AsSpan(2, 2)));
        int count = System.Buffers.Binary.BinaryPrimitives.ReadUInt16LittleEndian(icon.AsSpan(4, 2));
        Assert.Equal(9, count);
        Assert.True(icon.Length >= 6 + count * 16);
        var sizes = new List<int>();
        for (int i = 0; i < count; i++)
        {
            int entry = 6 + i * 16;
            int width = icon[entry] == 0 ? 256 : icon[entry];
            int height = icon[entry + 1] == 0 ? 256 : icon[entry + 1];
            Assert.Equal(width, height);
            sizes.Add(width);
            uint length = System.Buffers.Binary.BinaryPrimitives.ReadUInt32LittleEndian(icon.AsSpan(entry + 8, 4));
            uint offset = System.Buffers.Binary.BinaryPrimitives.ReadUInt32LittleEndian(icon.AsSpan(entry + 12, 4));
            Assert.True(length > 0 && offset >= 6 + count * 16 && (ulong)offset + length <= (ulong)icon.Length);
        }
        Assert.Equal(new[] { 16, 20, 24, 32, 40, 48, 64, 128, 256 }, sizes.Order());
        Assert.Equal(256, System.Buffers.Binary.BinaryPrimitives.ReadInt32BigEndian(png.AsSpan(16, 4)));
        Assert.Equal(256, System.Buffers.Binary.BinaryPrimitives.ReadInt32BigEndian(png.AsSpan(20, 4)));
        Assert.Equal(6, png[25]); // RGBA, preserving the transparent corners.

        var project = XDocument.Load(Path.Combine(appRoot, "LumaToolKit.csproj"));
        Assert.Contains(project.Descendants(), e => e.Name.LocalName == "ApplicationIcon" && e.Value == @"Assets\luma.ico");
        var window = XDocument.Load(Path.Combine(appRoot, "Views", "MainWindow.xaml"));
        Assert.Equal("pack://application:,,,/Assets/luma.ico", (string?)window.Root!.Attribute("Icon"));
        Assert.Contains(window.Descendants(), e => (string?)e.Attribute("Source") == "pack://application:,,,/Assets/luma-256.png");
        string tray = File.ReadAllText(Path.Combine(appRoot, "Native", "TrayIconManager.cs"));
        Assert.Contains("Environment.ProcessPath", tray, StringComparison.Ordinal);
        Assert.Contains("PrivateExtractIconsW(processPath", tray, StringComparison.Ordinal);
    }


    [Fact]
    public void SidebarIcons_CoverEveryCategoryAndAllActionsWithNativeVectors()
    {
        XNamespace xaml = "http://schemas.microsoft.com/winfx/2006/xaml/presentation";
        XNamespace x = "http://schemas.microsoft.com/winfx/2006/xaml";
        var iconFile = XDocument.Load(Path.Combine(RepoRoot, "src", "LumaToolKit", "Themes", "SidebarIcons.xaml"));
        var icons = iconFile.Root!.Elements(xaml + "DrawingImage").ToDictionary(e => (string)e.Attribute(x + "Key")!);
        foreach (var category in LumaToolKit.Core.Utilities.CategoryCatalog.AllSidebarCategories)
        {
            Assert.True(icons.ContainsKey("SidebarCategory" + category.Key), category.Key);
        }

        Assert.Equal(40, icons.Keys.Count(key => key.StartsWith("SidebarCategory", StringComparison.Ordinal)));
        Assert.Equal(20, icons.Keys.Count(key => key.StartsWith("SidebarAction", StringComparison.Ordinal)));
        Assert.All(icons.Values, icon =>
        {
            Assert.Contains(icon.Descendants(xaml + "RectangleGeometry"), rectangle =>
                (string?)rectangle.Attribute("Rect") == "0,0,96,96");
            Assert.True(icon.Descendants(xaml + "GeometryDrawing").Count() > 1);
        });

        var main = XDocument.Load(Path.Combine(RepoRoot, "src", "LumaToolKit", "Views", "MainWindow.xaml"));
        var images = main.Descendants(xaml + "Image").Where(e =>
            ((string?)e.Attribute("Source"))?.StartsWith("{StaticResource SidebarAction", StringComparison.Ordinal) == true).ToArray();
        Assert.Equal(21, images.Length); // settings appears in both desktop and macOS sidebar.
        foreach (var image in images)
        {
            string key = ((string)image.Attribute("Source")!)["{StaticResource ".Length..^1];
            Assert.True(icons.ContainsKey(key), key);
            Assert.Equal("20", (string?)image.Attribute("Width"));
        }

        Assert.Contains(main.Descendants(xaml + "Image"), e =>
            (string?)e.Attribute("Source") == "{Binding Key, Converter={StaticResource SidebarCategoryIconConverter}}");
        Assert.Contains(XDocument.Load(Path.Combine(RepoRoot, "src", "LumaToolKit", "App.xaml")).Descendants(), e =>
            (string?)e.Attribute("Source") == "Themes/SidebarIcons.xaml");
    }

    [Fact]
    public void SidebarCategories_UseMainNavigationStyleAndKeepSelectionCommand()
    {
        string windowPath = Path.Combine(RepoRoot, "src", "LumaToolKit", "Views", "MainWindow.xaml");
        XDocument window = XDocument.Load(windowPath);
        XNamespace xaml = "http://schemas.microsoft.com/winfx/2006/xaml";
        XElement categories = window.Descendants()
            .Single(element => element.Name.LocalName == "ItemsControl" &&
                               (string?)element.Attribute("ItemsSource") == "{Binding Categories}");
        XElement categoryRadio = categories.Descendants()
            .Single(element => element.Name.LocalName == "RadioButton");
        XElement label = categoryRadio.Descendants()
            .Single(element => element.Name.LocalName == "TextBlock" &&
                               (string?)element.Attribute("Text") == "{Binding DisplayName}");

        Assert.Equal("{StaticResource SidebarNavRadioStyle}", (string?)categoryRadio.Attribute("Style"));
        Assert.Equal("{Binding IsSelected, Mode=OneWay}", (string?)categoryRadio.Attribute("IsChecked"));
        Assert.Equal("{Binding DataContext.SelectCategoryCommand, RelativeSource={RelativeSource AncestorType=Window}}",
            (string?)categoryRadio.Attribute("Command"));
        Assert.Equal("{Binding}", (string?)categoryRadio.Attribute("CommandParameter"));
        Assert.Null(label.Attribute("FontSize"));
        Assert.DoesNotContain(window.Descendants(), element => element.Name.LocalName == "TextBlock" &&
            (string?)element.Attribute("Text") == "Каталог программ");
        Assert.Contains(categoryRadio.Descendants(), element =>
            element.Name.LocalName == "ColumnDefinition" && (string?)element.Attribute("Width") == "Auto");

        XElement navStyle = XDocument.Load(Path.Combine(RepoRoot, "src", "LumaToolKit", "Themes", "Controls.xaml"))
            .Descendants()
            .Single(element => element.Name.LocalName == "Style" &&
                               (string?)element.Attribute(xaml + "Key") == "SidebarNavRadioStyle");
        Assert.Contains(navStyle.Descendants(), element => element.Name.LocalName == "Setter" &&
            (string?)element.Attribute("Property") == "Padding" && (string?)element.Attribute("Value") == "10,8");
    }

    [Fact]
    public void CatalogCards_ShowFileVersionAndExposeVerificationWithoutBrowserSidebarEntry()
    {
        XDocument window = XDocument.Load(Path.Combine(RepoRoot, "src", "LumaToolKit", "Views", "MainWindow.xaml"));
        Assert.DoesNotContain(window.Descendants(), element => element.Name.LocalName == "TextBlock" &&
            (string?)element.Attribute("Text") == "Браузеры и поиск");

        XDocument catalog = XDocument.Load(Path.Combine(RepoRoot, "src", "LumaToolKit", "Views", "Pages", "CatalogPage.xaml"));
        Assert.Equal(2, catalog.Descendants().Count(element => element.Name.LocalName == "TextBlock" &&
            (string?)element.Attribute("Text") == "{Binding VersionInfoText}"));
        Assert.Equal(2, catalog.Descendants().Count(element => element.Name.LocalName == "Button" &&
            (string?)element.Attribute("Command") == "{Binding DataContext.VerifyAppFileCommand, RelativeSource={RelativeSource AncestorType=UserControl}}"));
    }

    [Theory]
    [InlineData("CatalogPage", 2)]
    [InlineData("BrowsersPage", 2)]
    [InlineData("OverviewPage", 1)]
    public void AppIconsUseThemeIndependentImageAndFallback(string page, int count)
    {
        var document = XDocument.Load(Path.Combine(RepoRoot, "src", "LumaToolKit", "Views", "Pages", page + ".xaml"));
        var images = document.Descendants().Where(element => element.Name.LocalName == "Image" &&
            (string?)element.Attribute("Source") == "{Binding Icon}").ToArray();
        Assert.Equal(count, images.Length);
        foreach (var image in images)
        {
            Assert.Equal("{Binding HasIcon, Converter={StaticResource BoolToVisibilityConverter}}", (string?)image.Attribute("Visibility"));
            var fallback = Assert.Single(image.Parent!.Elements(), element => element.Name.LocalName == "Path");
            Assert.Equal("{Binding HasIcon, Converter={StaticResource BoolToVisibilityConverter}, ConverterParameter=Invert}",
                (string?)fallback.Attribute("Visibility"));
        }
    }

    [Fact]
    public void SavingSettingsWithoutStorageChangeResumesIconLoading()
    {
        string source = File.ReadAllText(Path.Combine(RepoRoot, "src", "LumaToolKit", "ViewModels", "MainViewModel.cs"));
        int begin = source.IndexOf("private void OpenSettings()", StringComparison.Ordinal);
        int end = source.IndexOf("private void OpenLogs()", StringComparison.Ordinal);
        Assert.True(begin >= 0 && end > begin);
        string settings = source[begin..end];
        Assert.Contains("SyncSourcesLinkedCards();", settings, StringComparison.Ordinal);
        Assert.Contains("StartAsyncIconLoading(restartVersions: false);", settings, StringComparison.Ordinal);
    }

    [Fact]
    public void IconPublicationDoesNotWaitForIdleDispatcherPriority()
    {
        string card = File.ReadAllText(Path.Combine(RepoRoot, "src", "LumaToolKit", "ViewModels", "AppCardViewModel.cs"));
        int begin = card.IndexOf("public async Task<(long ReadMs, long DispatchMs)> LoadIconAsync", StringComparison.Ordinal);
        Assert.True(begin >= 0);
        string icon = card[begin..];
        Assert.Contains("DispatcherPriority.DataBind", icon, StringComparison.Ordinal);
        Assert.DoesNotContain("DispatcherPriority.Background", icon, StringComparison.Ordinal);
        string scheduler = File.ReadAllText(Path.Combine(RepoRoot, "src", "LumaToolKit", "ViewModels", "MainViewModel.CatalogRefresh.cs"));
        int start = scheduler.IndexOf("private async Task LoadIconsAsync", StringComparison.Ordinal);
        int end = scheduler.IndexOf("private void CancelDeferredCardLoading", StringComparison.Ordinal);
        Assert.True(start >= 0 && end > start);
        string workers = scheduler[start..end];
        Assert.DoesNotContain("Dispatcher.Yield(DispatcherPriority.Background)", workers, StringComparison.Ordinal);
        Assert.Contains("await Task.Delay(1)", workers, StringComparison.Ordinal);
        Assert.Contains("Icon loading stages:", workers, StringComparison.Ordinal);
    }

    [Fact]
    public void TweakerProtectionSectionIsAlwaysVisibleButBulkStillExcludesHighImpactChanges()
    {
        var page = XDocument.Load(Path.Combine(RepoRoot, "src", "LumaToolKit", "Views", "Pages", "TweakerPage.xaml"));
        var items = Assert.Single(page.Descendants(), element => element.Name.LocalName == "ItemsControl" &&
            (string?)element.Attribute("ItemsSource") == "{Binding TweakerDangerousItems}");
        Assert.DoesNotContain(items.Ancestors(), element => element.Attributes().Any(attribute =>
            attribute.Value.Contains("IsTweakerDangerZoneVisible", StringComparison.Ordinal)));
        string service = File.ReadAllText(Path.Combine(RepoRoot, "src", "LumaToolKit", "Services", "Tweaker", "TweakerService.cs"));
        Assert.Contains("if (tweak.DangerLevel == TweakerDangerLevel.Dangerous) { skipped++; continue; }", service, StringComparison.Ordinal);
    }

    [Fact]
    public void DashboardSamplesIndependentlyAndPublishesOnlyLatestVisibleGeneration()
    {
        string dashboard = File.ReadAllText(Path.Combine(RepoRoot, "src", "LumaToolKit", "Views", "Pages", "SystemDashboard.xaml.cs"));
        Assert.Contains("new PeriodicTimer(TimeSpan.FromMilliseconds(100))", dashboard, StringComparison.Ordinal);
        Assert.Contains("Volatile.Write(ref _latestLive", dashboard, StringComparison.Ordinal);
        Assert.Contains("Volatile.Read(ref _latestLive)", dashboard, StringComparison.Ordinal);
        Assert.Contains("current.Generation == _generation", dashboard, StringComparison.Ordinal);
        Assert.Contains("_samplingStop?.Cancel();", dashboard, StringComparison.Ordinal);
        Assert.Contains("_samplingWorker is { IsCompleted: false }", dashboard, StringComparison.Ordinal);
    }

    [Fact]
    public void LocalLaunch_NoMandatoryAuthorizationAndManifestUsesPerProcessElevation()
    {
        string mainViewModel = File.ReadAllText(Path.Combine(RepoRoot, "src", "LumaToolKit", "ViewModels", "MainViewModel.cs"));
        Assert.DoesNotContain("AuthorizeExecutableLaunchAsync", mainViewModel, StringComparison.Ordinal);
        Assert.Contains("private async Task LaunchCardAsync", mainViewModel, StringComparison.Ordinal);
        Assert.Contains("VerifyAppFileCommand", mainViewModel, StringComparison.Ordinal);
        Assert.DoesNotContain("GetAwaiter().GetResult()", mainViewModel, StringComparison.Ordinal);

        XDocument manifest = XDocument.Load(Path.Combine(RepoRoot, "src", "LumaToolKit", "app.manifest"));
        XNamespace asmV3 = "urn:schemas-microsoft-com:asm.v3";
        XElement requestedLevel = Assert.Single(manifest.Descendants(asmV3 + "requestedExecutionLevel"));
        Assert.Equal("asInvoker", (string?)requestedLevel.Attribute("level"));
        Assert.Equal("false", (string?)requestedLevel.Attribute("uiAccess"));

        string launcher = File.ReadAllText(Path.Combine(RepoRoot, "src", "LumaToolKit.Core", "Services", "ProgramLauncherService.cs"));
        Assert.Contains("Verb = elevate ? \"runas\" : string.Empty", launcher, StringComparison.Ordinal);
    }

    [Fact]
    public void AuthenticodeVerification_RequiresWholeChainRevocationAndDoesNotUseCacheOnlyMode()
    {
        string verifier = File.ReadAllText(Path.Combine(RepoRoot, "src", "LumaToolKit.Core", "Services", "FileVerificationService.cs"));
        Assert.Contains("fdwRevocationChecks = WtdRevokeWholeChain", verifier, StringComparison.Ordinal);
        Assert.Contains("WtdRevocationCheckChainExcludeRoot | WtdDisableMd2AndMd4", verifier, StringComparison.Ordinal);
        Assert.DoesNotContain("WtdCacheOnlyUrlRetrieval", verifier, StringComparison.Ordinal);
    }

    [Fact]
    public void ReleasePublish_EnablesReadyToRunForWindowsX64()
    {
        string publishScript = File.ReadAllText(Path.Combine(RepoRoot, "scripts", "publish.ps1"));
        Assert.Contains("-p:PublishReadyToRun=true", publishScript, StringComparison.Ordinal);
        Assert.Contains("-r win-x64", publishScript, StringComparison.Ordinal);
    }

    [Fact]
    public void ThemeServiceBatchesPaletteReplacementAndHasAcrylicFallback()
    {
        string themeService = File.ReadAllText(Path.Combine(RepoRoot, "src", "LumaToolKit", "Services", "ThemeService.cs"));
        string backdropHelper = File.ReadAllText(Path.Combine(RepoRoot, "src", "LumaToolKit", "Native", "WindowBackdropHelper.cs"));

        Assert.Contains("dictionaries[existingIndex] = replacement", themeService, StringComparison.Ordinal);
        Assert.Contains("AccentState.EnableAcrylicBlurBehind", backdropHelper, StringComparison.Ordinal);
        Assert.Contains("WithAlpha(p.BgBase, reduceTransparency ? (byte)255 : (byte)0xD8)", themeService, StringComparison.Ordinal);
    }

    [Fact]
    public void ColorsDictionary_DoesNotDeclareDuplicateResourceKeys()
    {
        string path = Path.Combine(RepoRoot, "src", "LumaToolKit", "Themes", "Colors.xaml");
        XDocument document = XDocument.Load(path);
        XNamespace xaml = "http://schemas.microsoft.com/winfx/2006/xaml";

        string[] duplicateKeys = document
            .Descendants()
            .Attributes(xaml + "Key")
            .Select(attribute => attribute.Value)
            .GroupBy(key => key, StringComparer.Ordinal)
            .Where(group => group.Count() > 1)
            .Select(group => group.Key)
            .OrderBy(key => key, StringComparer.Ordinal)
            .ToArray();

        Assert.Empty(duplicateKeys);
    }

    [Theory]
    [InlineData("CatalogPage", "{Binding FilteredCategoryGroups}")]
    [InlineData("ManageAppsPage", "{Binding ManageApps}")]
    [InlineData("InstallCenterPage", "{Binding InstallableApps}")]
    public void LargeCatalogSurfaces_UseVirtualizingPanelsWithinTheirOwnScrollViewer(string page, string source)
    {
        XDocument document = XDocument.Load(Path.Combine(RepoRoot, "src", "LumaToolKit", "Views", "Pages", page + ".xaml"));
        XElement items = document.Descendants().Single(element => element.Name.LocalName == "ItemsControl" &&
            (string?)element.Attribute("ItemsSource") == source);
        Assert.Equal("True", (string?)items.Attribute("VirtualizingPanel.IsVirtualizing"));
        Assert.Equal("Recycling", (string?)items.Attribute("VirtualizingPanel.VirtualizationMode"));
        Assert.Equal("Pixel", (string?)items.Attribute("VirtualizingPanel.ScrollUnit"));
        Assert.DoesNotContain(items.Ancestors(), element => element.Name.LocalName == "ScrollViewer");
        XElement template = Assert.Single(items.Elements(), e => e.Name.LocalName == "ItemsControl.Template");
        XElement scroll = Assert.Single(template.Descendants(), e => e.Name.LocalName == "ScrollViewer");
        Assert.Equal("True", (string?)scroll.Attribute("CanContentScroll"));
        Assert.Contains(scroll.Descendants(), e => e.Name.LocalName == "ItemsPresenter");
        XElement panel = Assert.Single(items.Elements(), e => e.Name.LocalName == "ItemsControl.ItemsPanel");
        Assert.Contains(panel.Descendants(), e => e.Name.LocalName == "VirtualizingStackPanel");
        Assert.DoesNotContain(items.Descendants(), element => element.Name.LocalName == "Expander");
    }

    [Fact]
    public void CriticalConfirmations_AreRealDialogsAndUnsignedApprovalCannotBypassThem()
    {
        string dialogService = File.ReadAllText(Path.Combine(RepoRoot, "src", "LumaToolKit", "Services", "DialogService.cs"));
        string app = File.ReadAllText(Path.Combine(RepoRoot, "src", "LumaToolKit", "App.xaml.cs"));
        string dialog = File.ReadAllText(Path.Combine(RepoRoot, "src", "LumaToolKit", "Views", "Dialogs", "ConfirmDialog.xaml.cs"));
        string viewModel = File.ReadAllText(Path.Combine(RepoRoot, "src", "LumaToolKit", "ViewModels", "MainViewModel.cs"));
        int callbackStart = app.IndexOf("confirmUnsignedAsync:", StringComparison.Ordinal);
        int callbackEnd = app.IndexOf("approvalStore:", callbackStart, StringComparison.Ordinal);
        Assert.True(callbackStart >= 0 && callbackEnd > callbackStart);
        Assert.Contains("isDanger: true", app[callbackStart..callbackEnd], StringComparison.Ordinal);
        Assert.Contains("if (!isDanger) return true;", dialogService, StringComparison.Ordinal);
        Assert.Contains("return dialog.ShowDialog() == true;", dialogService, StringComparison.Ordinal);
        Assert.Contains("ConfirmButton.IsDefault = false;", dialog, StringComparison.Ordinal);
        Assert.Contains("CancelButton.IsDefault = true;", dialog, StringComparison.Ordinal);
        Assert.Contains("DialogResult = false;", dialog, StringComparison.Ordinal);
        Assert.Contains("ConfirmTweakerAction(item.Definition, apply: true)", viewModel, StringComparison.Ordinal);
        Assert.Contains("ConfirmTweakerAction(item.Definition, apply: false)", viewModel, StringComparison.Ordinal);
        Assert.Contains("ChoosePortableLaunch(card.Name", viewModel, StringComparison.Ordinal);
    }

    [Fact]
    public void OnlineArchiveAndCatalogRefresh_DoNotFallBackToArbitraryExecutableOrLoadVersionsOnDispatcher()
    {
        string vmDir = Path.Combine(RepoRoot, "src", "LumaToolKit", "ViewModels");
        string online = File.ReadAllText(Path.Combine(vmDir, "MainViewModel.DrivesAndOnline.cs"));
        string main = File.ReadAllText(Path.Combine(vmDir, "MainViewModel.cs"));
        string refresh = File.ReadAllText(Path.Combine(vmDir, "MainViewModel.CatalogRefresh.cs"));
        Assert.Contains("ZipInstallStaging.SelectUniquePrimary(extracted.DiscoveredExecutables", online, StringComparison.Ordinal);
        Assert.Contains("ZipInstallStaging.SelectUniquePrimary(extracted.DiscoveredExecutables", main, StringComparison.Ordinal);
        Assert.DoesNotContain("extracted.DiscoveredExecutables.FirstOrDefault()", online, StringComparison.Ordinal);
        Assert.DoesNotContain("extracted.DiscoveredExecutables.FirstOrDefault()", main, StringComparison.Ordinal);
        Assert.Contains("return isZip && !publishPayload ? string.Empty : finalExecutablePath;", online, StringComparison.Ordinal);
        Assert.Contains("staging.Commit(overwriteExisting || publishPayload", online, StringComparison.Ordinal);
        Assert.Contains("var result = await Task.Run(", refresh, StringComparison.Ordinal);
        Assert.Contains("_availability.Inspect(entry, includeFileVersion: false)", refresh, StringComparison.Ordinal);
        Assert.Contains("generation != _catalogGeneration", refresh, StringComparison.Ordinal);
        Assert.Contains("InvalidateMediaSnapshots()", refresh, StringComparison.Ordinal);
    }

    private static string FindRepoRoot()
    {
        string? dir = AppContext.BaseDirectory;
        while (!string.IsNullOrEmpty(dir))
        {
            if (File.Exists(Path.Combine(dir, "LumaToolKit.sln")))
            {
                return dir;
            }
            dir = Directory.GetParent(dir)?.FullName;
        }
        throw new DirectoryNotFoundException("Could not locate LumaToolKit.sln from test base directory.");
    }
}
