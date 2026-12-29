using System.Security;

namespace LumaToolKit.Core.Services;

public sealed record PortableDeploymentProgress(long CopiedBytes, long TotalBytes, int CopiedFiles, int TotalFiles);

public sealed record PortableDeploymentResult(bool IsSuccess, string? DestinationPath, string Message, string? DeployedExecutablePath = null);

/// <summary>Copies a portable application tree to a new Desktop folder without overwriting existing data.</summary>
public static class PortableDeploymentService
{
    private static readonly char[] InvalidNameChars = ['<', '>', ':', '"', '/', '\\', '|', '?', '*'];

    public static PortableDeploymentResult DeployExecutable(
        string portableSourceDirectory,
        string executablePath,
        string desktopDirectory,
        string applicationName, IProgress<PortableDeploymentProgress>? progress = null, CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(portableSourceDirectory) || !Directory.Exists(portableSourceDirectory))
            return new(false, null, "Portable source folder was not found.");
        if (string.IsNullOrWhiteSpace(executablePath) || !File.Exists(executablePath))
            return new(false, null, "Portable executable was not found.");

        string relativeExecutable;
        string executable;
        try
        {
            string source = Path.GetFullPath(portableSourceDirectory);
            executable = Path.GetFullPath(executablePath);
            relativeExecutable = Path.GetRelativePath(source, executable);
        }
        catch (Exception ex) when (ex is ArgumentException or IOException or NotSupportedException or SecurityException)
        {
            return new(false, null, ex.Message);
        }

        if (Path.IsPathRooted(relativeExecutable) || relativeExecutable == "." ||
            relativeExecutable == ".." ||
            relativeExecutable.StartsWith($"..{Path.DirectorySeparatorChar}", StringComparison.Ordinal) ||
            relativeExecutable.StartsWith($"..{Path.AltDirectorySeparatorChar}", StringComparison.Ordinal))
        {
            return new(false, null, "The executable must be inside its Portable source folder.");
        }

        try
        {
            if ((File.GetAttributes(executable) & FileAttributes.ReparsePoint) != 0)
                return new(false, null, "Portable executable links are not copied for safety.");
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException or NotSupportedException or SecurityException)
        {
            return new(false, null, ex.Message);
        }

        PortableDeploymentResult deployed = Deploy(portableSourceDirectory, desktopDirectory, applicationName, progress, cancellationToken);
        if (!deployed.IsSuccess || string.IsNullOrWhiteSpace(deployed.DestinationPath))
            return deployed;

        string deployedExecutable;
        try
        {
            deployedExecutable = Path.GetFullPath(Path.Combine(deployed.DestinationPath, relativeExecutable));
            if (!File.Exists(deployedExecutable))
            {
                try { Directory.Delete(deployed.DestinationPath, recursive: true); } catch { }
                return new(false, null, "The executable was not present in the copied Portable folder.");
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException or NotSupportedException or SecurityException)
        {
            try { Directory.Delete(deployed.DestinationPath, recursive: true); } catch { }
            return new(false, null, ex.Message);
        }

        return deployed with { DeployedExecutablePath = deployedExecutable };
    }

    public static PortableDeploymentResult Deploy(string portableSourceDirectory, string desktopDirectory,
        string applicationName, IProgress<PortableDeploymentProgress>? progress = null,
        CancellationToken cancellationToken = default) =>
        DeployCore(portableSourceDirectory, desktopDirectory, applicationName, progress, cancellationToken, GetAvailableSpace);

    internal static PortableDeploymentResult DeployCore(string portableSourceDirectory, string desktopDirectory,
        string applicationName, IProgress<PortableDeploymentProgress>? progress, CancellationToken cancellationToken,
        Func<string, long?> availableSpace)
    {
        if (string.IsNullOrWhiteSpace(portableSourceDirectory) || !Directory.Exists(portableSourceDirectory))
            return new(false, null, "Portable source folder was not found.");
        if (string.IsNullOrWhiteSpace(desktopDirectory))
            return new(false, null, "Desktop folder could not be determined.");

        string safeName = SanitizeName(applicationName);
        string? staging = null;
        string? destination = null;

        try
        {
            cancellationToken.ThrowIfCancellationRequested();
            string source = Path.GetFullPath(portableSourceDirectory);
            string desktop = Path.GetFullPath(desktopDirectory);
            if (IsSameOrInside(source, desktop))
                return new(false, null, "Destination cannot be inside the Portable source folder.");
            if (HasReparseAncestor(source) || HasReparseAncestor(desktop))
                return new(false, null, "Linked Portable source or destination folders are not copied for safety.");

            var files = new List<(string Source, string Relative, long Size, DateTime WriteTime)>();
            var directories = new List<string>();
            CollectManifest(source, source, files, directories, cancellationToken);
            long totalBytes = files.Sum(f => f.Size);
            long? freeSpace = availableSpace(desktop);
            if (freeSpace.HasValue && freeSpace.Value < totalBytes)
                return new(false, null, "Not enough free space to copy the Portable application.");
            progress?.Report(new(0, totalBytes, 0, files.Count));
            string stagingPath = Path.Combine(desktop, $".luma-portable-{Guid.NewGuid():N}.tmp");
            staging = stagingPath;
            Directory.CreateDirectory(desktop);
            Directory.CreateDirectory(stagingPath);
            foreach (string dir in directories)
            {
                cancellationToken.ThrowIfCancellationRequested();
                string targetDir = Path.Combine(stagingPath, dir);
                if (HasReparseAncestor(targetDir)) throw new IOException("Portable destination became a link while copying.");
                Directory.CreateDirectory(targetDir);
            }
            long copied = 0;
            int copiedFiles = 0;
            foreach (var file in files)
            {
                cancellationToken.ThrowIfCancellationRequested();
                if (HasReparseAncestor(file.Source))
                    throw new IOException("Portable source changed to a link while copying.");
                string target = Path.Combine(stagingPath, file.Relative);
                if (HasReparseAncestor(target)) throw new IOException("Portable destination became a link while copying.");
                var sourceInfo = new FileInfo(file.Source);
                if (sourceInfo.Length != file.Size || sourceInfo.LastWriteTimeUtc != file.WriteTime)
                    throw new IOException("Portable source changed during preparation.");
                byte[] buffer = System.Buffers.ArrayPool<byte>.Shared.Rent(128 * 1024);
                try
                {
                    using var input = new FileStream(file.Source, FileMode.Open, FileAccess.Read, FileShare.Read,
                        bufferSize: buffer.Length, FileOptions.SequentialScan);
                    using var output = new FileStream(target, FileMode.CreateNew, FileAccess.Write, FileShare.None,
                        bufferSize: buffer.Length, FileOptions.SequentialScan);
                    long fileCopied = 0;
                    long nextProgress = copied + 1024 * 1024;
                    int count;
                    while ((count = input.Read(buffer, 0, buffer.Length)) != 0)
                    {
                        cancellationToken.ThrowIfCancellationRequested();
                        if (fileCopied + count > file.Size) throw new IOException("Portable source grew during copying.");
                        output.Write(buffer, 0, count);
                        fileCopied += count;
                        copied += count;
                        if (copied >= nextProgress)
                        {
                            progress?.Report(new(copied, totalBytes, copiedFiles, files.Count));
                            nextProgress = copied + 1024 * 1024;
                        }
                    }
                    if (fileCopied != file.Size) throw new IOException("Portable source size changed during copying.");
                }
                finally { System.Buffers.ArrayPool<byte>.Shared.Return(buffer); }
                sourceInfo.Refresh();
                if (sourceInfo.Length != file.Size || sourceInfo.LastWriteTimeUtc != file.WriteTime)
                    throw new IOException("Portable source changed during copying.");
                File.SetLastWriteTimeUtc(target, file.WriteTime);
                copiedFiles++;
                progress?.Report(new(copied, totalBytes, copiedFiles, files.Count));
            }
            cancellationToken.ThrowIfCancellationRequested();
            if (HasReparseAncestor(stagingPath) || HasReparseAncestor(desktop))
                throw new IOException("Portable destination became a link while copying.");

            for (int suffix = 1; ; suffix++)
            {
                cancellationToken.ThrowIfCancellationRequested();
                string folderName = suffix == 1 ? safeName : $"{safeName} ({suffix})";
                string candidate = Path.Combine(desktop, folderName);
                if (Directory.Exists(candidate) || File.Exists(candidate)) continue;
                try
                {
                    Directory.Move(stagingPath, candidate);
                    destination = candidate;
                    break;
                }
                catch (IOException) when (Directory.Exists(candidate) || File.Exists(candidate))
                {
                    // Another process created the name between the existence check and move; choose another.
                }
            }

            return new(true, destination, $"Portable files copied to {destination}.");
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException or NotSupportedException or SecurityException or OperationCanceledException)
        {
            try { if (staging is not null && !HasReparseAncestor(staging) && Directory.Exists(staging)) Directory.Delete(staging, recursive: true); } catch { }
            return new(false, null, ex.Message);
        }
    }

    private static bool IsSameOrInside(string root, string candidate)
    {
        string relative = Path.GetRelativePath(root, candidate);
        return relative == "." || (!Path.IsPathRooted(relative) &&
            relative != ".." && !relative.StartsWith(".." + Path.DirectorySeparatorChar, StringComparison.Ordinal));
    }

    private static bool HasReparseAncestor(string path)
    {
        string? current = path;
        while (!string.IsNullOrEmpty(current))
        {
            try
            {
                if ((File.GetAttributes(current) & FileAttributes.ReparsePoint) != 0) return true;
            }
            catch (Exception ex) when (ex is FileNotFoundException or DirectoryNotFoundException) { }
            current = Path.GetDirectoryName(current);
        }
        return false;
    }

    private static long? GetAvailableSpace(string path)
    {
        string? root = Path.GetPathRoot(path);
        if (string.IsNullOrEmpty(root)) return null;
        var drive = new DriveInfo(root);
        if (!drive.IsReady) throw new IOException("Portable destination drive is not ready.");
        return drive.AvailableFreeSpace;
    }

    private static void CollectManifest(string root, string source,
        List<(string Source, string Relative, long Size, DateTime WriteTime)> files,
        List<string> directories, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        foreach (string file in Directory.EnumerateFiles(source))
        {
            cancellationToken.ThrowIfCancellationRequested();
            var info = new FileInfo(file);
            if ((info.Attributes & FileAttributes.ReparsePoint) != 0)
                throw new IOException("Portable source contains a linked file; copying an incomplete app is unsafe.");
            files.Add((file, Path.GetRelativePath(root, file), info.Length, info.LastWriteTimeUtc));
        }

        foreach (string directory in Directory.EnumerateDirectories(source))
        {
            cancellationToken.ThrowIfCancellationRequested();
            var info = new DirectoryInfo(directory);
            if ((info.Attributes & FileAttributes.ReparsePoint) != 0)
                throw new IOException("Portable source contains a linked folder; copying an incomplete app is unsafe.");
            directories.Add(Path.GetRelativePath(root, directory));
            CollectManifest(root, directory, files, directories, cancellationToken);
        }
    }

    private static string SanitizeName(string? applicationName)
    {
        string name = string.IsNullOrWhiteSpace(applicationName) ? "Portable App" : applicationName.Trim();
        name = new string(name.Select(character => char.IsControl(character) || InvalidNameChars.Contains(character) ? '_' : character).ToArray())
            .Trim().TrimEnd('.', ' ');
        if (string.IsNullOrWhiteSpace(name) || name is "." or "..") name = "Portable App";
        return name;
    }
}
