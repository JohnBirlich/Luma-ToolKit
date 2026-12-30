namespace LumaToolKit.Core.Utilities;

public static class RetiredBuiltInCatalog
{
    public static bool IsRetiredId(string? id) =>
        string.Equals(id, "3dmark-11", StringComparison.OrdinalIgnoreCase) ||
        string.Equals(id, "cinebench", StringComparison.OrdinalIgnoreCase);

    public static bool IsRetiredFolder(string category, string name)
    {
        if (!category.Equals("Benchmarks", StringComparison.OrdinalIgnoreCase) &&
            !category.Equals("Diagnostics", StringComparison.OrdinalIgnoreCase)) return false;
        string normalized = name.Replace(" ", "").Replace("-", "");
        return normalized.Equals("3DMark", StringComparison.OrdinalIgnoreCase) ||
               normalized.Equals("3DMark11", StringComparison.OrdinalIgnoreCase) ||
               normalized.Equals("Cinebench", StringComparison.OrdinalIgnoreCase);
    }
}
