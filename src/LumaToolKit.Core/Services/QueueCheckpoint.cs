using System.Text.Json;
using LumaToolKit.Core.Models;
using LumaToolKit.Core.Utilities;

namespace LumaToolKit.Core.Services;

public sealed record QueueStep(string Operation,string Id,string Profile,string Variant,string? Relative,long? Bytes,
    long? Modified,InstallItemStatus Stage,int? ExitCode,bool ExitObserved,DateTimeOffset Updated)
{
    public bool CanRestore => Stage is InstallItemStatus.Queued or InstallItemStatus.StoppedBeforeStart;
    public bool Review => Stage is InstallItemStatus.Running or InstallItemStatus.LaunchedUnverified;
}

public sealed class QueueCheckpoint(IPathService paths)
{
    public sealed record Document(int SchemaVersion,string Device, QueueStep[] Steps);
    private readonly VolumeGuard _launcher = new(paths.BaseDirectory);
    private readonly VolumeGuard _media = new(paths.ActiveStorageRoot);
    private string Journal => _launcher.Child("Data/queue-v1.json");
    public string Check(string path) => _media.Check(path);

    public void Save(IEnumerable<InstallQueueItem> items)
    {
        Check(_media.Root);
        var steps = items.Select(item =>
        {
            string? path = item.ResolvedExecutablePath ?? item.SelectedVersionFile?.FullPath ??
                paths.TryResolvePath(item.OverrideExecutableRelativePath ?? item.Entry.EffectiveExecutablePath);
            FileInfo? file = string.IsNullOrEmpty(path) || !File.Exists(path) ? null : new FileInfo(path);
            string? rel = file == null ? null : Path.GetRelativePath(_media.Root,file.FullName);
            return new QueueStep(item.QueueItemId,item.Entry.Id,item.ProfileKey,item.Entry.ProgramType,rel,
                file?.Length,file?.LastWriteTimeUtc.Ticks,item.Status,item.ExitCode,item.ExitCode.HasValue,DateTimeOffset.UtcNow);
        }).ToArray();
        string json = JsonSerializer.Serialize(new Document(1,_media.Id,steps));
        // Both replicas must be durable before starting an external process.
        AtomicFileWriter.WriteAllText(_launcher.Check(Journal+".good"),json);
        AtomicFileWriter.WriteAllText(Journal,json);
    }

    public Document? Load()
    {
        foreach (var file in new[]{_launcher.Check(Journal+".good"),Journal})
        {
            if (!File.Exists(file)) continue;
            try
            {
                if (new FileInfo(file).Length > 4194304) throw new InvalidDataException();
                var doc = JsonSerializer.Deserialize<Document>(File.ReadAllText(file));
                if (doc is not { SchemaVersion:1, Steps.Length:<=4096 } || doc.Device != _media.Id ||
                    doc.Steps.Any(s=>s == null || !Enum.IsDefined(s.Stage) || string.IsNullOrWhiteSpace(s.Id)) ||
                    doc.Steps.DistinctBy(s=>s.Operation).Count()!=doc.Steps.Length) throw new InvalidDataException();
                return doc;
            }
            catch (JsonException) when (file != Journal) { }
        }
        return null;
    }

    public bool StillMatches(QueueStep step,string? current)
    {
        if (!step.CanRestore || step.Relative == null || string.IsNullOrEmpty(current)) return false;
        var file = new FileInfo(_media.Child(step.Relative));
        return file.Exists && string.Equals(file.FullName,Check(current),StringComparison.OrdinalIgnoreCase)
            && file.Length == step.Bytes && file.LastWriteTimeUtc.Ticks == step.Modified;
    }
}
