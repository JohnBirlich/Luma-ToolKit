using System.Runtime.InteropServices;
using System.Text;

namespace LumaToolKit.Core.Services;

public sealed class VolumeGuard
{
    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    private static extern bool GetVolumeNameForVolumeMountPointW(string root, StringBuilder name, int capacity);

    public static string Identity(string path)
    {
        var root = Path.GetPathRoot(Path.GetFullPath(path))!;
        if (!OperatingSystem.IsWindows()) return root;
        var name = new StringBuilder(128);
        if (!GetVolumeNameForVolumeMountPointW(root, name, name.Capacity)) throw new IOException("Volume unavailable");
        return name.ToString();
    }

    private readonly Func<string,string> _identify;
    public string Root { get; }
    public string Id { get; }
    public VolumeGuard(string root, Func<string,string>? identify = null)
    {
        _identify = identify ?? Identity;
        Root = Path.GetFullPath(root);
        Id = _identify(Root);
    }

    public string Check(string path)
    {
        var full = Path.GetFullPath(path);
        string relative = Path.GetRelativePath(Root, full);
        if (Path.IsPathRooted(relative) || relative == ".." || relative.StartsWith(".." + Path.DirectorySeparatorChar)
            || relative.Contains(':') || !Directory.Exists(Root) || _identify(full) != Id)
            throw new IOException("Storage changed");
        for (string? p = full; p != null; p = Path.GetDirectoryName(p))
        {
            try
            {
                if (File.GetAttributes(p).HasFlag(FileAttributes.ReparsePoint)) throw new IOException("Link refused");
            }
            catch (FileNotFoundException) { }
            catch (DirectoryNotFoundException) { }
        }
        return full;
    }

    public string Child(string relative) => Check(Path.Combine(Root, relative));
}
