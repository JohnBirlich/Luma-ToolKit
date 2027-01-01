using System.Diagnostics;
using System.IO.Compression;
using System.Security.Cryptography;
using System.Text.Json;

namespace LumaToolKit.Core.Services;

public sealed record ConverterFile(string File, string[] Groups, string Url, long Size, string Sha256, string License);
public sealed record ConversionRoute(string Inputs, string Outputs, string Modules)
{
    public bool Matches(string input) => Inputs.Split(' ').Contains(input);
}
public sealed record ConversionOptions(int Quality = 85, int Width = 0, int Fps = 0, int Threads = 2,
    bool Hardware = false, bool Strip = true, string Language = "auto", string Mode = "standard", string Prefix = "");

public sealed class ConversionEngine : IDisposable
{
    static readonly HttpClient Http = new() { Timeout = TimeSpan.FromMinutes(8) };
    static Stream Asset(string name) => typeof(ConversionEngine).Assembly.GetManifestResourceStream("Converter." + name)!;
    static T Read<T>(string name)
    {
        using var s = Asset(name);
        return JsonSerializer.Deserialize<T>(s, JsonSerializerOptions.Web)!;
    }
    public static readonly ConverterFile[] Files = Read<ConverterFile[]>("modules.json");
    static readonly ConversionRoute[] Routes = Read<ConversionRoute[]>("routes.json");
    public static string Extension(string path) => Path.GetExtension(path).TrimStart('.').ToLowerInvariant();
    public static string[] Targets(string path) => Routes.Where(r => r.Matches(Extension(path)))
        .SelectMany(r => r.Outputs.Split(' ')).Distinct().ToArray();
    public static string[] Modules(string path, string format)
    {
        var route = Routes.FirstOrDefault(r => r.Matches(Extension(path)) && r.Outputs.Split(' ').Contains(format))
            ?? throw new NotSupportedException($"{Extension(path)} → {format}");
        return route.Modules.Split(' ', StringSplitOptions.RemoveEmptyEntries).Append("base").Distinct().ToArray();
    }
    public static string[] Plan(string path, string format, string mode)
    {
        string ext = Extension(path);
        return (mode, format) switch
        {
            ("standard", _) => Modules(path,format),
            ("split","zip") when ext=="pdf" => ["base","pdf"],
            ("frames","zip") when Modules(path,"mp4").Contains("media") => ["base","media"],
            ("merge","pdf") when Modules(path,"pdf").Contains("pdf") => Modules(path,"pdf"),
            ("pack","zip") when ext is not ("tar" or "tgz" or "zip") && Targets(path).Length>0 => ["base","archive"],
            _ => throw new NotSupportedException($"{ext} → {mode}")
        };
    }

    public static ConverterFile[] Required(IEnumerable<string> modules) =>
        Files.Where(f => f.Groups.Intersect(modules).Any()).ToArray();

    readonly VolumeGuard _root;
    readonly string _session = Path.Combine(Path.GetTempPath(), "LTK-" + Guid.NewGuid().ToString("N"));
    readonly HashSet<string> _ready = new();
    public string Folder => _root.Child("Modules/Converter");
    public bool Offline => File.Exists(_root.Child("Modules/Offline.flag"));
    public ConversionEngine(string folder) => _root = new VolumeGuard(folder);
    string Local(ConverterFile f) => _root.Child("Modules/Converter/" + f.File);
    public bool Present(ConverterFile f) => new FileInfo(Local(f)) is { Exists:true } fi && fi.Length == f.Size;
    static async Task Verify(Stream file, ConverterFile entry, CancellationToken token)
    {
        if (file.Length != entry.Size || !Convert.ToHexString(await SHA256.HashDataAsync(file,token))
            .Equals(entry.Sha256, StringComparison.OrdinalIgnoreCase))
            throw new InvalidDataException("SHA-256 · " + entry.File);
        file.Position = 0;
    }
    async Task Download(ConverterFile entry, CancellationToken token)
    {
        Directory.CreateDirectory(Folder);
        string dest = Local(entry);
        string part = dest + "." + Guid.NewGuid().ToString("N") + ".part";
        using var reply = await Http.GetAsync(entry.Url, HttpCompletionOption.ResponseHeadersRead, token);
        reply.EnsureSuccessStatusCode();
        if (reply.RequestMessage?.RequestUri?.Scheme != "https") throw new InvalidDataException("HTTPS");
        try
        {
            await using (var stream = new FileStream(part, FileMode.CreateNew, FileAccess.ReadWrite, FileShare.None, 131072, true))
            {
                await using var source = await reply.Content.ReadAsStreamAsync(token);
                var buffer = new byte[131072];
                int n;
                while ((n = await source.ReadAsync(buffer,token)) > 0)
                {
                    if (stream.Length + n > entry.Size) throw new InvalidDataException(entry.File);
                    await stream.WriteAsync(buffer.AsMemory(0,n),token);
                }
                stream.Position = 0;
                await Verify(stream,entry,token);
            }
            File.Move(_root.Check(part),Local(entry),false);
        }
        finally { if (File.Exists(part)) File.Delete(_root.Check(part)); }
    }
    public async Task PrepareAsync(IEnumerable<string> modules, bool allowDownload, IProgress<string>? progress, CancellationToken token)
    {
        Directory.CreateDirectory(_session);
        foreach (var f in Required(modules))
        {
            token.ThrowIfCancellationRequested();
            if (_ready.Contains(f.File)) continue;
            progress?.Report(f.File);
            if (!File.Exists(Local(f)))
            {
                if (Offline || !allowDownload) throw new FileNotFoundException(f.File);
                await Download(f,token);
            }
            await using var stream = File.OpenRead(Local(f));
            await Verify(stream,f,token);
            if (f.File.EndsWith(".whl") || f.File.EndsWith(".zip"))
            {
                using var archive = new ZipArchive(stream, ZipArchiveMode.Read, true);
                foreach (var item in archive.Entries)
                {
                    token.ThrowIfCancellationRequested();
                    if (item.Name.Length == 0) continue;
                    var relative = System.Text.RegularExpressions.Regex.Replace(item.FullName, @"^[^/]+\.data/(platlib|purelib)/", "");
                    var path = Path.GetFullPath(Path.Combine(_session, relative));
                    if (!path.StartsWith(_session + Path.DirectorySeparatorChar,StringComparison.OrdinalIgnoreCase))
                        throw new InvalidDataException(item.FullName);
                    Directory.CreateDirectory(Path.GetDirectoryName(path)!);
                    item.ExtractToFile(path,true);
                }
            }
            else
            {
                await using var file = File.Create(Path.Combine(_session,f.File));
                await stream.CopyToAsync(file,token);
            }
            _ready.Add(f.File);
        }
        if (File.Exists(Path.Combine(_session,"worker.py"))) return;
        using var worker = Asset("worker.py");
        var script = Path.Combine(_session,"worker.py");
        using (var target = File.Create(script+".part"))
            await worker.CopyToAsync(target,token);
        File.Move(script+".part",script);
    }

    public async Task<string> RunAsync(string[] inputs, string folder, string format, ConversionOptions options,
        CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        if (inputs.Length == 0 || !Directory.Exists(folder)) throw new DirectoryNotFoundException(folder);
        foreach (var item in inputs)
        {
            if (!File.Exists(item)) throw new FileNotFoundException(item);
            if (Required(Plan(item,format,options.Mode)).Any(f => !_ready.Contains(f.File))) throw new InvalidOperationException("Modules");
        }
        if (options.Mode == "merge" && inputs.Any(x=>Extension(x)!="pdf" && !Modules(x,"pdf").Contains("image")))
            throw new NotSupportedException("PDF / images");
        var guard = new VolumeGuard(folder);
        string stage = guard.Child(".ltk-" + Guid.NewGuid().ToString("N") + "." + format);
        if (options.Prefix.IndexOfAny(Path.GetInvalidFileNameChars())>=0 || options.Prefix.Length>40)
            throw new InvalidDataException("Invalid filename prefix");
        string stem = options.Prefix + Path.GetFileNameWithoutExtension(inputs[0]);
        if (options.Mode!="standard") stem += "-" + options.Mode;
        string? vmdkName = null;
        if (format=="vmdk")
        {
            for(int i=0;i<10000;i++)
            {
                string name=stem+(i==0?"":$" ({i})")+".vmdk";
                if (!File.Exists(guard.Child(name)) && !Directory.Exists(guard.Child(name))) { vmdkName=name;break; }
            }
            if(vmdkName==null) throw new IOException(stem);
        }
        try
        {
            var start = new ProcessStartInfo(Path.Combine(_session,"python.exe"))
            {
                WorkingDirectory = _session, UseShellExecute = false, CreateNoWindow = true,
                RedirectStandardError = true, RedirectStandardInput = true, RedirectStandardOutput = true,
                StandardInputEncoding = new System.Text.UTF8Encoding(false), StandardErrorEncoding = System.Text.Encoding.UTF8
            };
            foreach (var arg in new[]{"-I","-B","-X","utf8","worker.py"}) start.ArgumentList.Add(arg);
            start.Environment["OPENBLAS_NUM_THREADS"] = options.Threads.ToString();
            start.Environment["OMP_NUM_THREADS"] = options.Threads.ToString();
            using var process = Process.Start(start)!;
            var err = process.StandardError.ReadToEndAsync();
            var log = process.StandardOutput.ReadToEndAsync();
            try
            {
                await process.StandardInput.WriteLineAsync(JsonSerializer.Serialize(new {inputs = inputs.Select(Path.GetFullPath), output=stage, finalName=vmdkName, options},JsonSerializerOptions.Web));
                process.StandardInput.Close();
                await process.WaitForExitAsync(token);
            }
            finally
            {
                if (!process.HasExited)
                {
                    try { process.Kill(true); } catch (InvalidOperationException) { }
                    await process.WaitForExitAsync();
                }
            }
            string message = (await err).Trim();
            await log;
            token.ThrowIfCancellationRequested();
            if (process.ExitCode != 0 || !File.Exists(stage) || new FileInfo(stage).Length == 0)
                throw new InvalidDataException(message.Length > 0 ? message[Math.Max(0,message.Length-450)..] : $"Converter · {process.ExitCode}");
            if (vmdkName!=null)
            {
                var final=guard.Child(vmdkName);
                File.Move(guard.Check(stage),final,false);
                return final;
            }
            for (int i=0;i<10000;i++)
            {
                string dest = guard.Child(stem + (i == 0 ? "" : $" ({i})") + "." + format);
                if (File.Exists(dest) || Directory.Exists(dest)) continue;
                File.Move(guard.Check(stage),dest,false);
                return dest;
            }
            throw new IOException(stem);
        }
        finally { if (File.Exists(stage)) File.Delete(guard.Check(stage)); }
    }
    public void Dispose()
    {
        try { if (Directory.Exists(_session)) Directory.Delete(_session,true); }
        catch (IOException) { }
        catch (UnauthorizedAccessException) { }
    }
}
