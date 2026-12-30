using System.Text.RegularExpressions;

namespace LumaToolKit.Core.Utilities;

/// <summary>Display hints inferred from filenames, never claimed as binary metadata.</summary>
public static class InstallerVersionLabels
{
    private static readonly TimeSpan Timeout = TimeSpan.FromMilliseconds(50);
    private const RegexOptions Options = RegexOptions.IgnoreCase | RegexOptions.CultureInvariant;

    public static string? FromFileName(string path)
    {
        string stem = Path.GetFileNameWithoutExtension(path);
        Match ld = Regex.Match(stem, @"^LDPlayer(?<version>\d+)_ens_\d+_ld$", Options, Timeout);
        if (ld.Success) return ld.Groups["version"].Value;

        // Remove architecture tokens so x86_64 is not represented as a product version.
        stem = Regex.Replace(stem, @"\b(?:x86[_-]64|x86[_-]32|win[_-]64|win[_-]32)\b", "", Options, Timeout);
        var explicitVersions = Regex.Matches(stem, @"(?:^|[-_.\s])v(?<version>\d+(?:[._]\d+){0,4})(?=$|[-_.\s])", Options, Timeout);
        if (explicitVersions.Count == 1) return Normalize(explicitVersions[0].Groups["version"].Value);
        if (explicitVersions.Count > 1) return null;
        var dotted = Regex.Matches(stem, @"(?<!\d)(?<version>\d+(?:[._]\d+){1,4})(?!\d)", Options, Timeout);
        if (dotted.Count == 1) return Normalize(dotted[0].Groups["version"].Value);
        if (dotted.Count > 1) return null;
        Match trailing = Regex.Match(stem, @"[-_\s](?<version>\d+)$", Options, Timeout);
        if (trailing.Success && trailing.Groups["version"].Value is not ("32" or "64" or "86"))
            return trailing.Groups["version"].Value;
        return null;
    }

    private static string Normalize(string value) => value.Replace('_', '.');

    public static Version? SortKey(string? version)
    {
        if (string.IsNullOrWhiteSpace(version)) return null;
        string input = version.Contains('.') ? version : version + ".0";
        return Version.TryParse(input, out Version? parsed) ? parsed : null;
    }
}
