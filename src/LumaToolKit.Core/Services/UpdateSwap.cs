using System.Diagnostics;
using System.Reflection.PortableExecutable;
using System.Security.Cryptography;
using System.Text.Json;
using LumaToolKit.Core.Utilities;

namespace LumaToolKit.Core.Services;

public sealed class UpdateSwap(VolumeGuard volume)
{
    public const string Live = "Luma-ToolKit.exe", Next = "Data/Cache/ltk-next.exe";
    public const string Backup = "Data/Backups/ltk-previous.exe", Helper = "Data/Cache/ltk-apply.exe";
    private const string Journal = "Data/Cache/ltk-swap.json";
    public sealed record State(string Volume, string Old, string New, string Stage, string Version, bool Rollback);
    public static string Hash(string path)
    {
        using var stream = File.OpenRead(path);
        return Convert.ToHexString(SHA256.HashData(stream));
    }

    public static void ValidateImage(string path, Version version)
    {
        using var stream = File.OpenRead(path);
        using var pe = new PEReader(stream);
        var info = FileVersionInfo.GetVersionInfo(path);
        if (pe.PEHeaders.CoffHeader.Machine != Machine.Amd64 || pe.PEHeaders.IsDll ||
            pe.PEHeaders.PEHeader?.Subsystem != Subsystem.WindowsGui || info.ProductVersion != version.ToString() ||
            info.ProductName?.StartsWith("Luma-ToolKit", StringComparison.Ordinal) != true) throw new InvalidDataException();
    }

    private string PathFor(string name) => volume.Child(name);
    private FileStream Acquire() => new(PathFor(Journal+".lock"), FileMode.OpenOrCreate,
        FileAccess.ReadWrite, FileShare.None);
    private void Save(State state)
    {
        string temp = Journal+"."+Guid.NewGuid().ToString("N")+".tmp";
        using (var stream = new FileStream(PathFor(temp),FileMode.CreateNew,FileAccess.Write,FileShare.None))
        {
            JsonSerializer.Serialize(stream,state);
            stream.Flush(true);
        }
        File.Move(PathFor(temp),PathFor(Journal),true);
    }
    private static bool Digest(string? value) => value is { Length:64 } && value.All(Uri.IsHexDigit);

    public State? Read()
    {
        var path = PathFor(Journal);
        if (!File.Exists(path)) return null;
        using var stream = File.OpenRead(PathFor(Journal));
        if (stream.Length is 0 or > 4096) throw new InvalidDataException();
        using var json = JsonDocument.Parse(stream);
        var fields = json.RootElement.EnumerateObject().Select(p=>p.Name).ToArray();
        if (fields.Length != 6 || fields.Distinct().Count() != 6) throw new InvalidDataException();
        var state = json.Deserialize<State>(new JsonSerializerOptions {
            UnmappedMemberHandling = System.Text.Json.Serialization.JsonUnmappedMemberHandling.Disallow });
        if (state == null || state.Volume != volume.Id || !Digest(state.Old) || !Digest(state.New) ||
            state.Old.Equals(state.New,StringComparison.OrdinalIgnoreCase) ||
            state.Stage is not ("prepared" or "backed-up" or "complete" or "restored") ||
            !Version.TryParse(state.Version,out var version) || version.Build < 0 ||
            version.Revision >= 0 || version.ToString() != state.Version) throw new InvalidDataException();
        return state;
    }

    // A journal can describe a crash, never authorize installing a staged image.
    // Reconcile an existing file without replacing it. A missing file requires
    // an independent digest from the caller (the verified helper or operator).
    public State? Recover(string? trustedOld = null)
    {
        if (Read() == null) return null;
        using var guard = Acquire();
        var state = Read() ?? throw new InvalidDataException();
        State Finish(string stage)
        {
            if (state != Read()) throw new InvalidDataException();
            if (state.Stage == stage) return state;
            var result = state with { Stage = stage };
            Save(result);
            return result;
        }
        if (File.Exists(PathFor(Live)))
        {
            using var live = File.OpenRead(PathFor(Live));
            string actual = Convert.ToHexString(SHA256.HashData(live));
            if (actual == state.Old) return Finish("restored");
            if (actual != state.New || state.Stage is "prepared" or "restored" ||
                Hash(PathFor(Backup)) != state.Old) throw new InvalidDataException();
            return Finish("complete");
        }
        if (!Digest(trustedOld) || !state.Old.Equals(trustedOld,StringComparison.OrdinalIgnoreCase))
            throw new InvalidDataException();
        string source = state.Stage == "prepared" && (!File.Exists(PathFor(Backup)) ||
            Hash(PathFor(Backup)) != state.Old) ? Helper : Backup;
        CopyChecked(source,Live,state.Old,overwrite:false);
        if (Hash(PathFor(Live)) != state.Old) throw new InvalidDataException();
        return Finish("restored");
    }

    public static int RunRecovery(string[] args)
    {
        try
        {
            if (Elevated() || args.Length != 2 || !Digest(args[1])) return 1;
            var root = Path.GetFullPath(Path.Combine(AppContext.BaseDirectory,"../.."));
            var swap = new UpdateSwap(new VolumeGuard(root));
            if (!string.Equals(Environment.ProcessPath,swap.PathFor(Helper),StringComparison.OrdinalIgnoreCase) ||
                !Hash(swap.PathFor(Helper)).Equals(args[1],StringComparison.OrdinalIgnoreCase) ||
                File.Exists(swap.PathFor(Live))) return 2;
            return swap.Recover(args[1])?.Stage == "restored" ? 0 : 3;
        }
        catch { return 4; }
    }

    private void CopyChecked(string source, string destination, string expected,bool overwrite=true)
    {
        string temp = destination + "." + Guid.NewGuid().ToString("N");
        using (var input = File.OpenRead(PathFor(source)))
        using (var output = new FileStream(PathFor(temp), FileMode.CreateNew, FileAccess.Write, FileShare.None))
        {
            input.CopyTo(output);
            output.Flush(true);
        }
        if (Hash(PathFor(temp)) != expected) throw new InvalidDataException();
        File.Move(PathFor(temp),PathFor(destination),overwrite);
    }

    public State Prepare(string? sha, Version? version)
    {
        using var guard = Acquire();
        bool rollback = sha == null;
        string old = Hash(PathFor(Live));
        if (rollback)
        {
            var last = Read();
            if (last?.Stage != "complete" || last.New != old || last.Rollback || Hash(PathFor(Backup)) != last.Old)
                throw new InvalidDataException();
            sha = last.Old;
            version = Version.Parse(FileVersionInfo.GetVersionInfo(PathFor(Backup)).ProductVersion!);
            CopyChecked(Backup,Next,sha);
        }
        else if (version == null || version <= Version.Parse(AppVersionInfo.Version)) throw new InvalidDataException();
        if (Hash(PathFor(Next)) != sha || sha == old) throw new InvalidDataException();
        ValidateImage(PathFor(Next),version!);
        Directory.CreateDirectory(PathFor("Data/Backups"));
        CopyChecked(Live,Helper,old);
        var state = new State(volume.Id,old,sha!, "prepared",version!.ToString(),rollback);
        Save(state);
        return state;
    }

    public void Commit(State state)
    {
        using var guard = Acquire();
        if (state != Read() || state.Stage != "prepared" || Hash(PathFor(Live)) != state.Old ||
            Hash(PathFor(Next)) != state.New || Hash(PathFor(Helper)) != state.Old) throw new InvalidDataException();
        ValidateImage(PathFor(Next),Version.Parse(state.Version));
        CopyChecked(Live,Backup,state.Old);
        if (Read() != state) throw new InvalidDataException();
        var backed = state with { Stage = "backed-up" };
        Save(backed);
        try
        {
            if (Read() != backed || Hash(PathFor(Backup)) != state.Old ||
                Hash(PathFor(Live)) != state.Old || Hash(PathFor(Next)) != state.New) throw new InvalidDataException();
            File.Move(PathFor(Next),PathFor(Live),true);
            if (Hash(PathFor(Live)) != state.New) throw new InvalidDataException();
        }
        catch
        {
            if (!File.Exists(PathFor(Live))) CopyChecked(Backup,Live,state.Old,overwrite:false);
            throw;
        }
        if (Read() != backed) throw new InvalidDataException();
        Save(state with { Stage = "complete" });
    }

    private static bool Elevated() => OperatingSystem.IsWindows() &&
        new System.Security.Principal.WindowsPrincipal(System.Security.Principal.WindowsIdentity.GetCurrent())
            .IsInRole(System.Security.Principal.WindowsBuiltInRole.Administrator);

    public void Launch(State state)
    {
        if (!OperatingSystem.IsWindows() || Elevated() || state != Read() ||
            !string.Equals(Environment.ProcessPath,PathFor(Live),StringComparison.OrdinalIgnoreCase))
            throw new InvalidOperationException();
        string nonce = Guid.NewGuid().ToString("N");
        using var ready = new EventWaitHandle(false,EventResetMode.AutoReset,@"Local\LTK-" + nonce);
        using var proceed = new EventWaitHandle(false,EventResetMode.AutoReset,@"Local\LTK-Go-" + nonce);
        // Keep the verified helper locked against replacement through CreateProcess.
        using var binary = new FileStream(PathFor(Helper),FileMode.Open,FileAccess.Read,FileShare.Read);
        if (Convert.ToHexString(SHA256.HashData(binary)) != state.Old) throw new InvalidDataException();
        using var child = Process.Start(new ProcessStartInfo(PathFor(Helper),
            $"--ltk-apply {Environment.ProcessId} {nonce} {state.Old} {state.New}")
            { UseShellExecute = false, WorkingDirectory = Environment.SystemDirectory });
        if (child == null || !ready.WaitOne(TimeSpan.FromSeconds(30)) || state != Read()) throw new IOException();
        proceed.Set();
    }

    public static int RunHelper(string[] args)
    {
        try
        {
            if (!OperatingSystem.IsWindows() || Elevated() || args.Length != 5 || !Guid.TryParseExact(args[2],"N",out _)) return 1;
            var root = Path.GetFullPath(Path.Combine(AppContext.BaseDirectory,"../.."));
            var swap = new UpdateSwap(new VolumeGuard(root));
            using var parent = Process.GetProcessById(int.Parse(args[1]));
            var state = swap.Read();
            if (parent.SessionId != Process.GetCurrentProcess().SessionId ||
                !string.Equals(Environment.ProcessPath,swap.PathFor(Helper),StringComparison.OrdinalIgnoreCase) ||
                !string.Equals(parent.MainModule?.FileName,swap.PathFor(Live),StringComparison.OrdinalIgnoreCase) ||
                state == null || state.Old != args[3] || state.New != args[4] ||
                Hash(swap.PathFor(Helper)) != state.Old || Hash(swap.PathFor(Live)) != state.Old) return 2;
            using var ready = EventWaitHandle.OpenExisting(@"Local\LTK-" + args[2]);
            using var proceed = EventWaitHandle.OpenExisting(@"Local\LTK-Go-" + args[2]);
            ready.Set();
            if (!proceed.WaitOne(TimeSpan.FromSeconds(10))) return 3;
            if (!parent.WaitForExit(60000)) return 3;
            try { swap.Commit(state); }
            catch
            {
                if (swap.Read() is State failed && failed.Old == state.Old && failed.New == state.New)
                    swap.Recover(state.Old);
                throw;
            }
            return 0;
        }
        catch { return 4; }
    }
}
