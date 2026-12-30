param(
    [Parameter(Mandatory = $true)][string]$Executable,
    [string]$Icon = (Join-Path $PSScriptRoot '..\src\LumaToolKit\Assets\luma.ico')
)
$ErrorActionPreference = 'Stop'
if (-not ('LtkIconVerifier' -as [type])) {
    Add-Type -TypeDefinition @'
using System;
using System.IO;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using System.Security.Cryptography;

public static class LtkIconVerifier
{
    private delegate bool EnumName(IntPtr module, IntPtr type, IntPtr name, IntPtr parameter);
    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    private static extern IntPtr LoadLibraryExW(string path, IntPtr file, uint flags);
    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern bool FreeLibrary(IntPtr module);
    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    private static extern bool EnumResourceNamesW(IntPtr module, IntPtr type, EnumName callback, IntPtr parameter);
    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    private static extern IntPtr FindResourceW(IntPtr module, IntPtr name, IntPtr type);
    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern uint SizeofResource(IntPtr module, IntPtr resource);
    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern IntPtr LoadResource(IntPtr module, IntPtr resource);
    [DllImport("kernel32.dll")]
    private static extern IntPtr LockResource(IntPtr resource);

    private static byte[] ReadResource(IntPtr module, IntPtr name, int type)
    {
        IntPtr res = FindResourceW(module, name, (IntPtr)type);
        if (res == IntPtr.Zero) throw new InvalidDataException("Missing executable icon resource.");
        int length = checked((int)SizeofResource(module, res));
        IntPtr data = LockResource(LoadResource(module, res));
        if (length <= 0 || data == IntPtr.Zero) throw new InvalidDataException("Unreadable executable icon resource.");
        var bytes = new byte[length];
        Marshal.Copy(data, bytes, 0, length);
        return bytes;
    }

    private static string Hash(byte[] bytes)
    {
        using (var sha = SHA256.Create())
            return BitConverter.ToString(sha.ComputeHash(bytes));
    }

    public static string Verify(string executable, string iconPath)
    {
        byte[] source = File.ReadAllBytes(iconPath);
        int count = BitConverter.ToUInt16(source, 4);
        var expected = new Dictionary<int, string>();
        if (BitConverter.ToUInt16(source, 0) != 0 || BitConverter.ToUInt16(source, 2) != 1)
            throw new InvalidDataException("Invalid ICO header.");
        for (int i = 0; i < count; i++)
        {
            int offset = 6 + i * 16;
            int width = source[offset] == 0 ? 256 : source[offset];
            int height = source[offset + 1] == 0 ? 256 : source[offset + 1];
            if (width != height) throw new InvalidDataException("Non-square icon frame.");
            int size = checked((int)BitConverter.ToUInt32(source, offset + 8));
            int start = checked((int)BitConverter.ToUInt32(source, offset + 12));
            var frame = new byte[size];
            Buffer.BlockCopy(source, start, frame, 0, size);
            expected.Add(width, Hash(frame));
        }

        // Load resources only. Never execute the application or its entry point.
        IntPtr module = LoadLibraryExW(executable, IntPtr.Zero, 0x22);
        if (module == IntPtr.Zero) throw new System.ComponentModel.Win32Exception(Marshal.GetLastWin32Error());
        try
        {
            var groups = new List<byte[]>();
            Exception readError = null;
            bool ok = EnumResourceNamesW(module, (IntPtr)14, (m, t, n, p) =>
            {
                try { groups.Add(ReadResource(m, n, 14)); return true; }
                catch (Exception ex) { readError = ex; return false; }
            }, IntPtr.Zero);
            if (readError != null) throw readError;
            if (!ok || groups.Count != 1) throw new InvalidDataException("Expected one primary application icon group.");
            byte[] group = groups[0];
            int actualCount = BitConverter.ToUInt16(group, 4);
            if (actualCount != expected.Count) throw new InvalidDataException("Executable icon frame count differs from source.");
            var seen = new HashSet<int>();
            for (int i = 0; i < actualCount; i++)
            {
                int offset = 6 + i * 14;
                int width = group[offset] == 0 ? 256 : group[offset];
                int height = group[offset + 1] == 0 ? 256 : group[offset + 1];
                int id = BitConverter.ToUInt16(group, offset + 12);
                string expectedHash;
                if (width != height || !seen.Add(width) || !expected.TryGetValue(width, out expectedHash)
                    || Hash(ReadResource(module, (IntPtr)id, 3)) != expectedHash)
                    throw new InvalidDataException("Executable icon differs from current source at " + width + "px.");
            }
            return "Verified executable icon: " + actualCount + " frames, all match the current Luma icon.";
        }
        finally { FreeLibrary(module); }
    }
}
'@
}
[LtkIconVerifier]::Verify((Resolve-Path -LiteralPath $Executable).Path, (Resolve-Path -LiteralPath $Icon).Path)
