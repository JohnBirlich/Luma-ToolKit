using System.Diagnostics;
using System.IO;
using System.Net;
using System.Net.Http;
using System.Text;
using LumaToolKit.Core.Services;

namespace LumaToolKit.Services;

internal static class PawnIoInstaller
{
    public static async Task<byte[]> ReadAsync(string? offlineFile, CancellationToken token)
    {
        if (offlineFile is not null)
        {
            await using var input = File.OpenRead(offlineFile);
            return await PawnIoInstallerPackage.ReadOfficialAsync(input, token);
        }
        using var http = new HttpClient(new HttpClientHandler { AllowAutoRedirect = false });
        http.DefaultRequestHeaders.UserAgent.ParseAdd("Luma-ToolKit");
        Uri uri = PawnIoInstallerPackage.DownloadUri;
        for (int i = 0; i < 6; i++)
        {
            if (!PawnIoInstallerPackage.IsDownloadHost(uri)) throw new InvalidDataException("Invalid download host.");
            using var response = await http.GetAsync(uri, HttpCompletionOption.ResponseHeadersRead, token);
            if ((int)response.StatusCode is >= 300 and < 400 && response.Headers.Location is Uri target)
            {
                uri = new Uri(uri, target);
                continue;
            }
            response.EnsureSuccessStatusCode();
            if (response.Content.Headers.ContentLength is long n && n != PawnIoInstallerPackage.Size)
                throw new InvalidDataException("Invalid download size.");
            await using var stream = await response.Content.ReadAsStreamAsync(token);
            return await PawnIoInstallerPackage.ReadOfficialAsync(stream, token);
        }
        throw new HttpRequestException("Too many redirects.");
    }

    public static async Task<int> InstallAsync(byte[] verified)
    {
        string id = Guid.NewGuid().ToString("N");
        string folder = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "LumaToolKit", "PawnIO", id);
        Directory.CreateDirectory(folder);
        string file = Path.Combine(folder, "PawnIO_setup.exe");
        try
        {
            using (var output = new FileStream(file, FileMode.CreateNew, FileAccess.Write, FileShare.None))
                await output.WriteAsync(verified);
            // Keep the staging file locked. The elevated bootstrap independently validates the copy.
            using var locked = File.Open(file, FileMode.Open, FileAccess.Read, FileShare.Read);
            string powershell = Path.Combine(Environment.SystemDirectory, "WindowsPowerShell", "v1.0", "powershell.exe");
            string code = Bootstrap(file, id);
            var info = new ProcessStartInfo(powershell, "-NoLogo -NoProfile -NonInteractive -EncodedCommand " +
                Convert.ToBase64String(Encoding.Unicode.GetBytes(code)))
            {
                UseShellExecute = true, Verb = "runas", WorkingDirectory = Environment.SystemDirectory,
                WindowStyle = ProcessWindowStyle.Hidden
            };
            using var process = Process.Start(info) ?? throw new InvalidOperationException();
            await process.WaitForExitAsync();
            return process.ExitCode;
        }
        finally
        {
            try { File.Delete(file); Directory.Delete(folder); }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { }
        }
    }

    private static string Quote(string value) => "'" + value.Replace("'", "''") + "'";

    private static string Bootstrap(string source, string id) => $$"""
        $ErrorActionPreference = 'Stop'
        $source = {{Quote(source)}}
        $id = {{Quote(id)}}
        $expected = '{{PawnIoInstallerPackage.Sha256}}'
        $thumb = '{{PawnIoInstallerPackage.SignerThumbprint}}'
        $size = {{PawnIoInstallerPackage.Size}}
        $env:PSModulePath = [IO.Path]::Combine($PSHOME, 'Modules')
        $programFiles = [Environment]::GetFolderPath([Environment+SpecialFolder]::ProgramFiles)
        $secured = [IO.Path]::Combine($programFiles, 'LumaToolKit.PawnIO-' + $id)
        if (($id -notmatch '^[a-f0-9]{32}$') -or ([IO.File]::GetAttributes($programFiles) -band [IO.FileAttributes]::ReparsePoint)) { exit 2 }
        if ([IO.Directory]::Exists($secured) -or [IO.File]::Exists($secured)) { exit 2 }
        $admins = [Security.Principal.SecurityIdentifier]::new('S-1-5-32-544')
        $system = [Security.Principal.SecurityIdentifier]::new('S-1-5-18')
        $acl = [Security.AccessControl.DirectorySecurity]::new()
        $acl.SetOwner($admins)
        $acl.SetAccessRuleProtection($true, $false)
        foreach ($sid in @($admins,$system)) {
            $acl.AddAccessRule([Security.AccessControl.FileSystemAccessRule]::new($sid, 'FullControl', 'ContainerInherit, ObjectInherit', 'None', 'Allow'))
        }
        $dir = [IO.DirectoryInfo]::new($secured)
        $dir.Create($acl)
        $dest = [IO.Path]::Combine($secured, 'PawnIO_setup.exe')
        $result = 2
        try {
            if (($dir.Attributes -band [IO.FileAttributes]::ReparsePoint) -or $dir.GetAccessControl().GetOwner([Security.Principal.SecurityIdentifier]).Value -ne 'S-1-5-32-544') { throw 'Invalid installer directory' }
            $stream = [IO.File]::OpenRead($source)
            try {
                if ($stream.Length -ne $size) { throw 'Wrong installer size' }
                $bytes = [byte[]]::new($size)
                $offset = 0
                while ($offset -lt $size) {
                    $n = $stream.Read($bytes, $offset, $size - $offset)
                    if ($n -le 0) { throw 'Incomplete installer' }
                    $offset += $n
                }
                if ($stream.ReadByte() -ne -1) { throw 'Oversized installer' }
            } finally { $stream.Dispose() }
            $sha = [Security.Cryptography.SHA256]::Create()
            try { $actual = [BitConverter]::ToString($sha.ComputeHash($bytes)).Replace('-','') } finally { $sha.Dispose() }
            if ($actual -ne $expected) { throw 'Wrong installer hash' }
            $output = [IO.File]::Open($dest, [IO.FileMode]::CreateNew, [IO.FileAccess]::Write, [IO.FileShare]::None)
            try { $output.Write($bytes,0,$bytes.Length) } finally { $output.Dispose() }
            $signature = Microsoft.PowerShell.Security\Get-AuthenticodeSignature -LiteralPath $dest
            if ($signature.Status -ne 'Valid' -or $signature.SignerCertificate.Thumbprint -ne $thumb) { throw 'Untrusted installer signature' }
            foreach ($key in [Environment]::GetEnvironmentVariables().Keys) {
                if ($key -match '^(DOTNET_|CORECLR_|COMPLUS_|COR_|CLR_)') { [Environment]::SetEnvironmentVariable($key,$null,'Process') }
            }
            $env:TEMP = $secured
            $env:TMP = $secured
            $env:PATH = [Environment]::SystemDirectory
            $start = [Diagnostics.ProcessStartInfo]::new($dest)
            $start.UseShellExecute = $false
            $start.WorkingDirectory = $secured
            $child = [Diagnostics.Process]::Start($start)
            try { $child.WaitForExit(); $result = $child.ExitCode } finally { $child.Dispose() }
        } catch { $result = 2 }
        finally {
            if ([IO.Directory]::Exists($secured) -and -not ([IO.File]::GetAttributes($secured) -band [IO.FileAttributes]::ReparsePoint)) {
                if ([IO.File]::Exists($dest)) { [IO.File]::Delete($dest) }
                if ([IO.Directory]::GetFileSystemEntries($secured).Length -eq 0) { [IO.Directory]::Delete($secured,$false) }
            }
        }
        exit $result
        """;
}
