namespace LumaToolKit.Core.Utilities;

/// <summary>Local program discovery. Script support is opt-in for each existing workflow.</summary>
public static class WindowsProgramFiles
{
    private static readonly string[] Packages =
        [".msi", ".msix", ".msixbundle", ".appx", ".appxbundle", ".appinstaller"];

    public static string PickerPattern { get; } = "*.exe;" + string.Join(";", Packages.Select(ext => "*" + ext));

    public static bool IsPackage(string extension) => Packages.Contains(extension, StringComparer.OrdinalIgnoreCase);

    public static bool IsApplication(string extension) =>
        extension.Equals(".exe", StringComparison.OrdinalIgnoreCase) || IsPackage(extension);

    public static bool IsLauncher(string extension) => IsApplication(extension) ||
        extension.Equals(".bat", StringComparison.OrdinalIgnoreCase) ||
        extension.Equals(".cmd", StringComparison.OrdinalIgnoreCase);
}
