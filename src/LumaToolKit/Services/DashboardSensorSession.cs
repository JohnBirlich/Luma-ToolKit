using System.Diagnostics;
using System.IO;
using System.IO.Pipes;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text;
using Microsoft.Win32.SafeHandles;

namespace LumaToolKit.Services;

internal static class DashboardSensorSession
{
    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern bool GetNamedPipeClientProcessId(SafePipeHandle pipe, out uint pid);

    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern SafeProcessHandle OpenProcess(uint access, bool inherit, uint pid);

    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    private static extern bool QueryFullProcessImageName(SafeProcessHandle process, uint flags, StringBuilder image, ref uint size);

    private const string HelperName = "LTK.Sensors.exe";

    public static async Task RunAsync(Action<DashboardHardwareReadings> publish, CancellationToken token)
    {
        string id = Guid.NewGuid().ToString("N");
        string folder = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            "LumaToolKit", "Sensors", id);
        string path = Path.Combine(folder, HelperName);
        string programFiles = Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles);
        if (string.IsNullOrWhiteSpace(programFiles)) throw new DirectoryNotFoundException();
        string secureFolder = Path.Combine(programFiles, "LumaToolKit.Sensors-" + id);
        string secureImage = Path.Combine(secureFolder, HelperName);
        using var resource = typeof(DashboardSensorSession).Assembly.GetManifestResourceStream(HelperName)
            ?? throw new FileNotFoundException(HelperName);
        Directory.CreateDirectory(folder);
        try
        {
            await using (var output = new FileStream(path, FileMode.CreateNew, FileAccess.Write, FileShare.None))
                await resource.CopyToAsync(output, token);

            // Lock the source for reading; the elevated bootstrap independently verifies the
            // embedded hash and copies it into an administrator-only directory before running it.
            using var image = File.Open(path, FileMode.Open, FileAccess.Read, FileShare.Read);
            resource.Position = 0;
            byte[] expected = SHA256.HashData(resource);
            if (!SHA256.HashData(image).AsSpan().SequenceEqual(expected))
                throw new InvalidDataException();

            using var pipe = new NamedPipeServerStream($"LTK.Sensors.{id}", PipeDirection.In, 1,
                PipeTransmissionMode.Byte, PipeOptions.Asynchronous | PipeOptions.CurrentUserOnly);
            token.ThrowIfCancellationRequested();
            string shell = Path.Combine(Environment.SystemDirectory, "WindowsPowerShell", "v1.0", "powershell.exe");
            string command = BuildBootstrap(path, secureFolder, Convert.ToHexString(expected), id);
            string encoded = Convert.ToBase64String(Encoding.Unicode.GetBytes(command));
            using var process = Process.Start(new ProcessStartInfo(shell, "-NoLogo -NoProfile -NonInteractive -EncodedCommand " + encoded)
            {
                UseShellExecute = true, Verb = "runas", WorkingDirectory = Environment.SystemDirectory,
                WindowStyle = ProcessWindowStyle.Hidden
            }) ?? throw new InvalidOperationException();
            using (var startup = CancellationTokenSource.CreateLinkedTokenSource(token))
            {
                startup.CancelAfter(TimeSpan.FromSeconds(30));
                await pipe.WaitForConnectionAsync(startup.Token);
            }
            if (!GetNamedPipeClientProcessId(pipe.SafePipeHandle, out uint pid) || !IsExpectedImage(pid, secureImage))
                throw new InvalidDataException();

            var frame = new byte[DashboardHardwareReadings.FrameSize];
            while (true)
            {
                using var timeout = CancellationTokenSource.CreateLinkedTokenSource(token);
                timeout.CancelAfter(TimeSpan.FromSeconds(15));
                await pipe.ReadExactlyAsync(frame, timeout.Token);
                token.ThrowIfCancellationRequested();
                publish(DashboardHardwareReadings.Decode(frame));
            }
        }
        finally
        {
            // Closing the read end stops the helper on its next write. The elevated
            // bootstrap removes its own protected directory after the helper exits.
            for (int attempt = 0; attempt < 20; attempt++)
            {
                try { File.Delete(path); Directory.Delete(folder); break; }
                catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
                {
                    await Task.Delay(200);
                }
            }
        }
    }

    private static bool IsExpectedImage(uint pid, string expectedPath)
    {
        using var handle = OpenProcess(0x1000, false, pid); // PROCESS_QUERY_LIMITED_INFORMATION
        if (handle.IsInvalid) return false;
        var name = new StringBuilder(32768);
        uint size = (uint)name.Capacity;
        return QueryFullProcessImageName(handle, 0, name, ref size) &&
            string.Equals(name.ToString(), expectedPath, StringComparison.OrdinalIgnoreCase);
    }

    private static string Quote(string value) => "'" + value.Replace("'", "''") + "'";

    private static string BuildBootstrap(string source, string secured, string hash, string id)
    {
        // No external script, profile, arbitrary command, installer or untrusted argument.
        // PowerShell is the inbox system executable; the only child is the verified helper.
        return $$"""
            $ErrorActionPreference = 'Stop'
            $source = {{Quote(source)}}
            $secured = {{Quote(secured)}}
            $expected = {{Quote(hash)}}
            $id = {{Quote(id)}}
            $programFiles = [Environment]::GetFolderPath([Environment+SpecialFolder]::ProgramFiles)
            if ($secured -ne [IO.Path]::Combine($programFiles, 'LumaToolKit.Sensors-' + $id)) { throw 'Invalid sensor directory' }
            if (([IO.File]::GetAttributes($programFiles) -band [IO.FileAttributes]::ReparsePoint) -ne 0) { throw 'Invalid Program Files directory' }
            if ([IO.Directory]::Exists($secured) -or [IO.File]::Exists($secured)) { throw 'Sensor directory already exists' }
            $admins = [Security.Principal.SecurityIdentifier]::new('S-1-5-32-544')
            $system = [Security.Principal.SecurityIdentifier]::new('S-1-5-18')
            $acl = [Security.AccessControl.DirectorySecurity]::new()
            $acl.SetOwner($admins)
            $acl.SetAccessRuleProtection($true, $false)
            foreach ($sid in @($admins,$system)) {
                $rule = [Security.AccessControl.FileSystemAccessRule]::new($sid, 'FullControl', 'ContainerInherit, ObjectInherit', 'None', 'Allow')
                $acl.AddAccessRule($rule)
            }
            $dir = [IO.DirectoryInfo]::new($secured)
            $dir.Create($acl)
            try {
                if (($dir.Attributes -band [IO.FileAttributes]::ReparsePoint) -ne 0) { throw 'Reparse point' }
                if ($dir.GetAccessControl().GetOwner([Security.Principal.SecurityIdentifier]).Value -ne 'S-1-5-32-544') { throw 'Unexpected owner' }
                $destination = [IO.Path]::Combine($secured, 'LTK.Sensors.exe')
                [IO.File]::Copy($source, $destination, $false)
                $stream = [IO.File]::OpenRead($destination)
                $sha = [Security.Cryptography.SHA256]::Create()
                try { $actual = [BitConverter]::ToString($sha.ComputeHash($stream)).Replace('-','') }
                finally { $sha.Dispose(); $stream.Dispose() }
                if ($actual -ne $expected) { throw 'Sensor image verification failed' }
                foreach ($key in [Environment]::GetEnvironmentVariables().Keys) {
                    if ($key -match '^(DOTNET_|CORECLR_|COMPLUS_|COR_|CLR_)') { [Environment]::SetEnvironmentVariable($key, $null, 'Process') }
                }
                $env:DOTNET_BUNDLE_EXTRACT_BASE_DIR = [IO.Path]::Combine($secured, 'bundle')
                $env:TEMP = $secured
                $env:TMP = $secured
                $env:PATH = [Environment]::SystemDirectory
                $start = [Diagnostics.ProcessStartInfo]::new($destination, $id)
                $start.UseShellExecute = $false
                $start.WorkingDirectory = $secured
                $start.CreateNoWindow = $true
                $child = [Diagnostics.Process]::Start($start)
                try { $child.WaitForExit() } finally { $child.Dispose() }
            } finally {
                if ([IO.Directory]::Exists($secured) -and (([IO.File]::GetAttributes($secured) -band [IO.FileAttributes]::ReparsePoint) -eq 0)) {
                    [IO.Directory]::Delete($secured, $true)
                }
            }
            """;
    }
}
