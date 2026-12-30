using LumaToolKit.Core.Services;
using Xunit;

namespace LumaToolKit.Tests;

public sealed class RetiredBuiltInCatalogTests
{
    [Fact]
    public void OldCatalogDoesNotRestoreRetiredAppsOrSourcesAndDoesNotDeleteFiles()
    {
        string root = Path.Combine(Path.GetTempPath(), $"ltk-retired-{Guid.NewGuid():N}");
        string launcher = Path.Combine(root, "PortableLauncher");
        Directory.CreateDirectory(launcher);
        try
        {
            string apps = """
                {"schemaVersion":2,"applications":[
                  {"id":"3dmark-11","name":"3DMark 11","path":"../Programs/Benchmarks/3DMark11/Installer/setup.exe","profiles":["Advanced"]},
                  {"id":"cinebench","name":"Cinebench","path":"../Programs/Benchmarks/Cinebench/Portable/Cinebench.exe","profiles":["Advanced"]},
                  {"id":"custom-benchmark","name":"Custom Benchmark","path":"../Programs/Benchmarks/Custom/Portable/test.exe","profiles":["Advanced"]}
                ]}
                """;
            string sources = """
                {"schemaVersion":2,"sources":[{"id":"3dmark-11","name":"3DMark 11"},{"id":"cinebench","name":"Cinebench"},{"id":"custom-benchmark","name":"Custom Benchmark"}]}
                """;
            File.WriteAllText(Path.Combine(launcher, "apps.json"), apps);
            File.WriteAllText(Path.Combine(launcher, "sources.json"), sources);
            string existing = Path.Combine(root, "Programs", "Benchmarks", "Cinebench", "Portable", "Cinebench.exe");
            Directory.CreateDirectory(Path.GetDirectoryName(existing)!);
            File.WriteAllText(existing, "fixture only");
            var paths = new PortablePathService(launcher);
            var logger = new FileLoggerService(paths);
            var configService = new AppsConfigService(paths, logger);
            var sourceService = new SourcesService(paths, logger);
            var config = configService.Load();
            Assert.True(config.Success);
            Assert.Equal("custom-benchmark", Assert.Single(config.Config.Applications).Id);
            Assert.Equal("custom-benchmark", Assert.Single(sourceService.Load(out _).Sources).Id);
            Assert.Empty(ProgramsFolderCatalog.DiscoverUnregisteredFolders(paths.ProgramsDirectory,
                config.Config.Applications, paths.TryResolvePath, p => paths.ToPortablePath(p).Path));
            Assert.DoesNotContain(paths.GetExpectedUsbRelativeFolders(config.Config.Applications),
                p => p.Contains("Cinebench", StringComparison.OrdinalIgnoreCase) || p.Contains("3DMark", StringComparison.OrdinalIgnoreCase));
            Assert.Equal(apps, File.ReadAllText(Path.Combine(launcher, "apps.json")));
            Assert.Equal(sources, File.ReadAllText(Path.Combine(launcher, "sources.json")));
            Assert.Equal("fixture only", File.ReadAllText(existing));
        }
        finally { Directory.Delete(root, true); }
    }
}

