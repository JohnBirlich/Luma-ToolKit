namespace LumaToolKit.Core.Services;

public sealed record LibraryDrive(VolumeGuard Volume, string Label, bool Home, bool Available)
{
    public bool CanSelect(string programs)
    {
        try
        {
            if (Path.IsPathRooted(programs) || string.IsNullOrWhiteSpace(programs)) return false;
            var folder = Volume.Child(programs);
            return Available && (Home || Directory.Exists(folder));
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException)
        {
            return false;
        }
    }

    public static List<LibraryDrive> Find(string home, string programs)
    {
        var result = new List<LibraryDrive>();
        void Add(string path, DriveInfo? drive)
        {
            try
            {
                if (drive != null && (drive.DriveType is not (DriveType.Fixed or DriveType.Removable) || !drive.IsReady)) return;
                var volume = new VolumeGuard(path);
                if (result.Any(d => Path.TrimEndingDirectorySeparator(d.Volume.Root).Equals(
                    Path.TrimEndingDirectorySeparator(volume.Root), StringComparison.OrdinalIgnoreCase))) return;
                var option = new LibraryDrive(volume, drive?.VolumeLabel ?? "", drive == null, true);
                result.Add(option with { Available = option.CanSelect(programs) });
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { }
        }
        Add(home, null);
        foreach (var drive in DriveInfo.GetDrives()) Add(drive.Name, drive);
        return result;
    }
}
