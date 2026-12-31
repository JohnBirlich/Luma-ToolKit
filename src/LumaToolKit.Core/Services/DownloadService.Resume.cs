using System.Net;
using System.Net.Http.Headers;
using System.Security.Cryptography;
using System.Text.Json;
using LumaToolKit.Core.Models;
using LumaToolKit.Core.Utilities;

namespace LumaToolKit.Core.Services;

public sealed partial class DownloadService
{
    private sealed record Partial(string ETag,long Total,string Device,string Hash);

    public async Task<DownloadResult> DownloadPinnedAsync(string url,string target,string sha,
        IProgress<DownloadProgressInfo>? progress,CancellationToken token)
    {
        if (sha.Length != 64 || !sha.All(Uri.IsHexDigit) || !TryValidateUrl(url,out var uri,out _) || uri == null)
            return new(false,false,null,0,"HTTPS / SHA-256");
        try
        {
            var cache = new VolumeGuard(_paths.BaseDirectory);
            var destination = new VolumeGuard(Path.GetDirectoryName(target)!);
            Directory.CreateDirectory(cache.Check(_paths.CacheDirectory));
            string part = cache.Child("Data/Cache/ltk-"+sha.ToUpperInvariant()+".part");
            string journal = cache.Check(part+".json");
            using var gate = new FileStream(cache.Check(part+".lock"),FileMode.CreateNew,FileAccess.Write,FileShare.None,
                1,FileOptions.DeleteOnClose);
            Partial? state = null;
            if (File.Exists(journal) && new FileInfo(journal).Length < 2048)
            {
                try { state = JsonSerializer.Deserialize<Partial>(File.ReadAllText(journal)); }
                catch (JsonException) { }
            }
            if ((File.Exists(part) || File.Exists(journal)) &&
                (state == null || state.Device != cache.Id || !sha.Equals(state.Hash,StringComparison.OrdinalIgnoreCase)))
                return new(false,false,null,0,"Cache / SHA-256");
            long offset = File.Exists(part) ? new FileInfo(part).Length : 0;
            bool resume = state != null && state.Device == cache.Id && sha.Equals(state.Hash,StringComparison.OrdinalIgnoreCase) && offset > 0 && offset < state.Total &&
                EntityTagHeaderValue.TryParse(state.ETag,out var tag) && !tag.IsWeak && tag.Tag != "*";
            void Clear()
            {
                File.Delete(cache.Check(journal));
                File.Delete(cache.Check(part));
            }
            if (!resume && state != null) { Clear(); offset = 0; }
            var result = await SendWithHttpsRedirectsAsync(uri,u =>
            {
                var request = new HttpRequestMessage(HttpMethod.Get,u);
                if (resume)
                {
                    request.Headers.Range = new RangeHeaderValue(offset,null);
                    request.Headers.IfRange = new RangeConditionHeaderValue(EntityTagHeaderValue.Parse(state!.ETag));
                }
                return request;
            },token).ConfigureAwait(false);
            using var response = result.Response;
            if (response == null || result.Error != null) return new(false,false,null,0,"HTTPS");
            var range = response.Content.Headers.ContentRange;
            if (resume && (response.StatusCode != HttpStatusCode.PartialContent || response.Headers.ETag?.ToString() != state!.ETag ||
                range?.Unit != "bytes" || range.From != offset || range.To != state.Total-1 || range.Length != state.Total ||
                response.Content.Headers.ContentLength != state.Total-offset))
            {
                Clear();
                return new(false,false,null,0,"Range / ETag изменился. Повторите загрузку с начала.");
            }
            if (!resume && response.StatusCode != HttpStatusCode.OK) return new(false,false,null,0,"HTTP " + (int)response.StatusCode);
            if (response.Content.Headers.ContentType?.MediaType is "text/html" or "application/xhtml+xml") return new(false,false,null,0,"HTML");
            long? total = resume ? state!.Total : response.Content.Headers.ContentLength;
            bool retain = total != null && response.Headers.ETag is { IsWeak:false } et &&
                et.Tag != "*" && (resume || response.Headers.AcceptRanges.Contains("bytes"));
            string? space = total == null ? null : CheckSufficientFreeSpace(total.Value,_paths.CacheDirectory,destination.Root);
            if (space != null) return new(false,false,null,0,space);
            if (!resume && retain) AtomicFileWriter.WriteAllText(cache.Check(journal),JsonSerializer.Serialize(new Partial(response.Headers.ETag!.ToString(),total!.Value,cache.Id,sha)));
            try
            {
                long received = offset;
                await using (var input = await response.Content.ReadAsStreamAsync(token))
                await using (var output = new FileStream(cache.Check(part),resume ? FileMode.Append : FileMode.CreateNew,FileAccess.Write,FileShare.None))
                {
                    var buffer = new byte[65536];
                    int n;
                    while ((n = await input.ReadAsync(buffer,token)) > 0)
                    {
                        if (received == 0 && LooksLikeHtmlPayload(buffer.AsSpan(0,n))) throw new IOException("HTML");
                        if (total.HasValue && received > total.Value-n) throw new IOException("Content-Length");
                        await output.WriteAsync(buffer.AsMemory(0,n),token);
                        received += n;
                        progress?.Report(new(received,total,total is > 0 ? 100d*received/total.Value : null));
                    }
                    output.Flush(true);
                }
                if (total != null && received != total) return new(false,false,null,received,"Загрузка прервана. Часть сохранена.");
                await using var saved = File.OpenRead(cache.Check(part));
                string hash = Convert.ToHexString(await SHA256.HashDataAsync(saved,token));
                if (!hash.Equals(sha,StringComparison.OrdinalIgnoreCase))
                {
                    saved.Close();
                    Clear();
                    return new(false,false,null,received,"SHA-256");
                }
                saved.Position = 0;
                // Caller supplies an isolated staging path, never overwrite a user file.
                await using (var final = new FileStream(destination.Check(target),FileMode.CreateNew,FileAccess.Write,FileShare.None))
                    await saved.CopyToAsync(final,token);
                saved.Close();
                Clear();
                return new(true,false,target,received,null);
            }
            finally { if (!retain) Clear(); }
        }
        catch (OperationCanceledException) { return new(false,true,null,0,"Загрузка отменена"); }
        catch (Exception ex) when (ex is IOException or HttpRequestException or UnauthorizedAccessException or ArgumentException)
        { return new(false,false,null,0,"Ошибка загрузки. Проверьте сеть и накопитель."); }
    }
}
