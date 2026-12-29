using System.Runtime.InteropServices;
using System.Text;

namespace LumaToolKit.Core.Services;

/// <summary>Reads the vendor-declared ARPPRODUCTICON from a read-only MSI database.
/// Does not open an installation session, run custom actions, or write extracted files.</summary>
public static class MsiProductIconReader
{
    private const int MaxIconBytes = 4 * 1024 * 1024;

    public static byte[]? Read(string path)
    {
        if (!OperatingSystem.IsWindows() || !File.Exists(path)) return null;
        uint database = 0, propertyView = 0, property = 0, iconView = 0, parameter = 0, icon = 0;
        try
        {
            // MSIDBOPEN_READONLY = 0.
            if (MsiOpenDatabaseW(path, IntPtr.Zero, out database) != 0 ||
                MsiDatabaseOpenViewW(database, "SELECT `Value` FROM `Property` WHERE `Property` = 'ARPPRODUCTICON'", out propertyView) != 0 ||
                MsiViewExecute(propertyView, 0) != 0 || MsiViewFetch(propertyView, out property) != 0)
                return null;

            uint length = 255;
            var name = new StringBuilder((int)length + 1);
            if (MsiRecordGetStringW(property, 1, name, ref length) != 0 || length == 0) return null;
            // Bind the untrusted property value as a parameter, not SQL text.
            parameter = MsiCreateRecord(1);
            if (parameter == 0 || MsiRecordSetStringW(parameter, 1, name.ToString()) != 0 ||
                MsiDatabaseOpenViewW(database, "SELECT `Data` FROM `Icon` WHERE `Name` = ?", out iconView) != 0 ||
                MsiViewExecute(iconView, parameter) != 0 || MsiViewFetch(iconView, out icon) != 0)
                return null;

            uint size = MsiRecordDataSize(icon, 1);
            if (size < 6 || size > MaxIconBytes) return null;
            var bytes = new byte[(int)size];
            uint read = size;
            if (MsiRecordReadStream(icon, 1, bytes, ref read) != 0 || read != size) return null;
            return bytes;
        }
        finally
        {
            Close(icon); Close(iconView); Close(parameter);
            Close(property); Close(propertyView); Close(database);
        }
    }

    private static void Close(uint handle) { if (handle != 0) MsiCloseHandle(handle); }

    [DllImport("msi.dll", CharSet = CharSet.Unicode, ExactSpelling = true)]
    private static extern uint MsiOpenDatabaseW(string databasePath, IntPtr persist, out uint database);
    [DllImport("msi.dll", CharSet = CharSet.Unicode, ExactSpelling = true)]
    private static extern uint MsiDatabaseOpenViewW(uint database, string query, out uint view);
    [DllImport("msi.dll", ExactSpelling = true)]
    private static extern uint MsiViewExecute(uint view, uint record);
    [DllImport("msi.dll", ExactSpelling = true)]
    private static extern uint MsiViewFetch(uint view, out uint record);
    [DllImport("msi.dll", CharSet = CharSet.Unicode, ExactSpelling = true)]
    private static extern uint MsiRecordGetStringW(uint record, uint field, StringBuilder value, ref uint length);
    [DllImport("msi.dll", ExactSpelling = true)]
    private static extern uint MsiCreateRecord(uint fields);
    [DllImport("msi.dll", CharSet = CharSet.Unicode, ExactSpelling = true)]
    private static extern uint MsiRecordSetStringW(uint record, uint field, string value);
    [DllImport("msi.dll", ExactSpelling = true)]
    private static extern uint MsiRecordDataSize(uint record, uint field);
    [DllImport("msi.dll", ExactSpelling = true)]
    private static extern uint MsiRecordReadStream(uint record, uint field, [Out] byte[] buffer, ref uint count);
    [DllImport("msi.dll", ExactSpelling = true)]
    private static extern uint MsiCloseHandle(uint handle);
}
