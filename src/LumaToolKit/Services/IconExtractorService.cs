using System.Collections.Concurrent;
using System.IO;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using LumaToolKit.Native;
using LumaToolKit.Core.Services;

namespace LumaToolKit.Services;

/// <summary>
/// Extracts crisp 48x48 / 32x32 EXE icons using PrivateExtractIconsW (with SHGetFileInfoW fallback),
/// converts HICON to frozen BitmapSource, and releases all native icon handles safely.
/// </summary>
public sealed class IconExtractorService : IIconExtractorService
{
    private readonly ConcurrentDictionary<string, ImageSource?> _cache = new(StringComparer.OrdinalIgnoreCase);
    private readonly SemaphoreSlim _ioGate = new(4, 4);
    private long _cacheGeneration;

    public async Task<ImageSource?> ExtractIconAsync(
        string? fullExePath,
        int preferredSize = 48,
        CancellationToken cancellationToken = default)
    {
        if (!AppIconCandidates.IsSupported(fullExePath))
        {
            return null;
        }

        long generation = Interlocked.Read(ref _cacheGeneration);
        // Path alone is not a valid key after a USB swap or a downloaded replacement.
        string? cacheKey = await Task.Run(() =>
        {
            try
            {
                var file = new FileInfo(fullExePath!);
                return file.Exists ? $"{generation}|{fullExePath}|{preferredSize}|{file.Length}|{file.LastWriteTimeUtc.Ticks}" : null;
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException)
            {
                return null;
            }
        }, cancellationToken).ConfigureAwait(false);
        if (cacheKey is null) return null;
        if (_cache.TryGetValue(cacheKey, out var cached))
        {
            return cached;
        }

        await _ioGate.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            if (_cache.TryGetValue(cacheKey, out cached))
            {
                return cached;
            }

            ImageSource? extracted = await Task.Run(
                () => ExtractInternal(fullExePath!, preferredSize),
                cancellationToken).ConfigureAwait(false);

            if (extracted is not null && !cancellationToken.IsCancellationRequested &&
                generation == Interlocked.Read(ref _cacheGeneration))
            {
                _cache[cacheKey] = extracted;
            }
            return extracted;
        }
        catch (OperationCanceledException)
        {
            return null;
        }
        finally
        {
            _ioGate.Release();
        }
    }

    public void ClearCache()
    {
        Interlocked.Increment(ref _cacheGeneration);
        _cache.Clear();
    }

    private static ImageSource? ExtractInternal(string fullExePath, int preferredSize)
    {
        if (!File.Exists(fullExePath))
        {
            return null;
        }

        if (Path.GetExtension(fullExePath).Equals(".msi", StringComparison.OrdinalIgnoreCase))
            return ExtractMsiIcon(fullExePath, preferredSize);

        IntPtr hIcon = TryPrivateExtract(fullExePath, preferredSize);

        if (hIcon == IntPtr.Zero && preferredSize != 32)
        {
            hIcon = TryPrivateExtract(fullExePath, 32);
        }

        if (hIcon == IntPtr.Zero)
        {
            hIcon = TryShellExtract(fullExePath);
        }

        if (hIcon == IntPtr.Zero)
        {
            return null;
        }

        try
        {
            BitmapSource bitmap = Imaging.CreateBitmapSourceFromHIcon(
                hIcon,
                Int32Rect.Empty,
                BitmapSizeOptions.FromEmptyOptions());

            bitmap.Freeze();
            return bitmap;
        }
        catch
        {
            return null;
        }
        finally
        {
            NativeMethods.DestroyIcon(hIcon);
        }
    }

    private static ImageSource? ExtractMsiIcon(string path, int preferredSize)
    {
        try
        {
            byte[]? bytes = MsiProductIconReader.Read(path);
            // Only decode a genuine ICO container; never load embedded executables.
            if (bytes is null || bytes.Length < 6 || bytes[0] != 0 || bytes[1] != 0 ||
                bytes[2] != 1 || bytes[3] != 0) return null;
            using var stream = new MemoryStream(bytes, writable: false);
            var decoder = new IconBitmapDecoder(stream, BitmapCreateOptions.PreservePixelFormat, BitmapCacheOption.OnLoad);
            var frame = decoder.Frames
                .Where(f => f.PixelWidth <= 256 && f.PixelHeight <= 256)
                .OrderBy(f => Math.Abs(f.PixelWidth - preferredSize)).FirstOrDefault();
            if (frame is null) return null;
            frame.Freeze();
            return frame;
        }
        catch (Exception)
        {
            // Missing/unsupported/corrupt icon data must not prevent catalog loading.
            return null;
        }
    }

    private static IntPtr TryPrivateExtract(string fullExePath, int size)
    {
        try
        {
            var icons = new IntPtr[1];
            var ids = new uint[1];
            uint count = NativeMethods.PrivateExtractIconsW(fullExePath, 0, size, size, icons, ids, 1, 0);
            return count > 0 && count != uint.MaxValue ? icons[0] : IntPtr.Zero;
        }
        catch
        {
            return IntPtr.Zero;
        }
    }

    private static IntPtr TryShellExtract(string fullExePath)
    {
        try
        {
            var info = new NativeMethods.SHFILEINFOW();
            IntPtr result = NativeMethods.SHGetFileInfoW(
                fullExePath,
                0,
                ref info,
                (uint)Marshal.SizeOf<NativeMethods.SHFILEINFOW>(),
                NativeMethods.SHGFI_ICON | NativeMethods.SHGFI_LARGEICON);

            return result != IntPtr.Zero ? info.hIcon : IntPtr.Zero;
        }
        catch
        {
            return IntPtr.Zero;
        }
    }
}
