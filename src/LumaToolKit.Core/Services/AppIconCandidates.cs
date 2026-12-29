using LumaToolKit.Core.Models;

namespace LumaToolKit.Core.Services;

/// <summary>Icon-only candidates from the already inspected app. Never changes launch resolution.</summary>
public static class AppIconCandidates
{
    public static IReadOnlyList<string> GetPaths(AppAvailabilitySnapshot snapshot) =>
        new[] { snapshot.InstalledExecutablePath, snapshot.PortableExecutablePath,
                snapshot.ResolvedPrimaryExecutable, snapshot.InstallerExecutablePath }
            .Where(IsSupported).OfType<string>()
            .Distinct(StringComparer.OrdinalIgnoreCase).ToArray();

    public static bool IsSupported(string? path) =>
        !string.IsNullOrWhiteSpace(path) &&
        (Path.GetExtension(path).Equals(".exe", StringComparison.OrdinalIgnoreCase) ||
         Path.GetExtension(path).Equals(".msi", StringComparison.OrdinalIgnoreCase));
}
