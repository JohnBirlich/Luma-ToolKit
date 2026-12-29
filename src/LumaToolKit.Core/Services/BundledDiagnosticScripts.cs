namespace LumaToolKit.Core.Services;

public sealed record DiagnosticScriptDeployment(int Copied, int AlreadyExists);

/// <summary>Copies read-only diagnostic scripts on explicit request. Existing files are never replaced.</summary>
public static class BundledDiagnosticScripts
{
    private static readonly string[] ScriptNames =
    [
        "System-Inventory.ps1", "Storage-Health.ps1", "Network-Status.ps1", "Power-Status.ps1",
        "Startup-Inventory.ps1", "Cleanup-Preview.ps1", "Windows-Error-Summary.ps1"
    ];

    public static IReadOnlyList<string> Names => Array.AsReadOnly(ScriptNames);

    public static byte[] Read(string name)
    {
        if (!ScriptNames.Contains(name, StringComparer.Ordinal))
            throw new ArgumentException("Unknown diagnostic script", nameof(name));
        var assembly = typeof(BundledDiagnosticScripts).Assembly;
        string resource = "LumaToolKit.Core.Defaults.Diagnostics." + name;
        using var stream = assembly.GetManifestResourceStream(resource)
            ?? throw new InvalidOperationException("Встроенный скрипт не найден: " + name);
        using var buffer = new MemoryStream();
        stream.CopyTo(buffer);
        return buffer.ToArray();
    }

    public static DiagnosticScriptDeployment Deploy(string scriptsDirectory, Func<bool>? mediaStillMatches = null)
    {
        string target = Path.Combine(Path.GetFullPath(scriptsDirectory), "LTK-Diagnostics");
        var scripts = ScriptNames.Select(name => (Name: name, Bytes: Read(name))).ToArray();
        void Check()
        {
            if (mediaStillMatches is not null && !mediaStillMatches())
                throw new IOException("Накопитель изменился во время копирования.");
            EnsureUnlinkedPath(target);
        }

        Check();
        Directory.CreateDirectory(target);
        int copied = 0, existing = 0;
        foreach (var script in scripts)
        {
            Check();
            string path = Path.Combine(target, script.Name);
            if (File.Exists(path) || Directory.Exists(path)) { existing++; continue; }
            string temporary = Path.Combine(target, "." + Guid.NewGuid().ToString("N") + ".tmp");
            try
            {
                using (var stream = new FileStream(temporary, FileMode.CreateNew, FileAccess.Write, FileShare.None))
                {
                    stream.Write(script.Bytes);
                    stream.Flush(flushToDisk: true);
                }
                Check();
                try { File.Move(temporary, path, overwrite: false); copied++; }
                catch (IOException) when (File.Exists(path) || Directory.Exists(path)) { existing++; }
            }
            finally
            {
                // Do not touch the previous volume or a redirected directory after a media change.
                try { Check(); File.Delete(temporary); }
                catch (IOException) { }
                catch (UnauthorizedAccessException) { }
            }
        }
        return new DiagnosticScriptDeployment(copied, existing);
    }

    private static void EnsureUnlinkedPath(string path)
    {
        for (string? current = path; current is not null; current = Path.GetDirectoryName(current))
        {
            try
            {
                if ((File.GetAttributes(current) & FileAttributes.ReparsePoint) != 0)
                    throw new IOException("Скрипты не копируются в каталог-ссылку.");
            }
            catch (Exception ex) when (ex is FileNotFoundException or DirectoryNotFoundException) { }
            string? parent = Path.GetDirectoryName(current);
            if (parent is null || string.Equals(parent, current, StringComparison.OrdinalIgnoreCase)) break;
        }
    }
}
