using System.Text;
using LumaToolKit.Core.Models;
using LumaToolKit.Core.Utilities;

namespace LumaToolKit.Core.Services;

/// <summary>
/// Dedicated handler for local Visual C++ Runtimes packages.
/// Inspects the read-only preview and stages a local copy without a pinned version or hash manifest.
/// </summary>
public sealed class VcRuntimesService : IVcRuntimesService
{
    public const string ScriptFileName = "install_all.bat";
    private const int MaxPreviewChars = 32_768;
    public const string AppId = "vc-runtimes";

    public static bool IsDedicatedRuntime(AppEntry entry) =>
        entry.IsRuntime || string.Equals(entry.Id, AppId, StringComparison.OrdinalIgnoreCase);

    private readonly IPathService _paths;
    private readonly IProcessRunner _runner;
    private readonly IInstallationQueueService _history;
    private readonly ILoggerService _logger;

    public VcRuntimesService(
        IPathService paths,
        IProcessRunner runner,
        IInstallationQueueService history,
        ILoggerService logger)
    {
        _paths = paths;
        _runner = runner;
        _history = history;
        _logger = logger;
    }

    public RuntimePackageStatus InspectPackage()
    {
        string folder = _paths.VcRuntimesDirectory;
        string relFolder = _paths.ToPortablePath(folder).Path;
        string batPath = Path.Combine(folder, ScriptFileName);

        var warnings = new List<string>();
        bool folderExists = Directory.Exists(folder);

        if (!folderExists)
        {
            warnings.Add($"Папка пакета не найдена: {relFolder}");
            return new RuntimePackageStatus(
                FolderExists: false,
                InstallBatExists: false,
                HasCompanionFiles: false,
                IsReady: false,
                FolderPath: folder,
                RelativeFolderPath: relFolder,
                InstallBatPath: batPath,
                CompanionFileCount: 0,
                ExecutableCount: 0,
                TotalSizeBytes: 0,
                FormattedTotalSize: "0 Б",
                BatScriptContent: string.Empty,
                DetectedFiles: [],
                Warnings: warnings,
                Summary: "Пакет Visual C++ Runtimes отсутствует. Скопируйте распакованный архив в указанную папку.");
        }

        bool batExists = File.Exists(batPath);
        if (!batExists)
        {
            warnings.Add($"Не найден файл {ScriptFileName} внутри {relFolder}.");
        }

        var files = new List<string>();
        long totalSize = 0;
        int exeCount = 0;
        int companionCount = 0;

        try
        {
            foreach (string file in EnumeratePackageFiles(folder))
            {
                string name = Path.GetRelativePath(folder, file);
                files.Add(name);
                long length = new FileInfo(file).Length;
                totalSize += length;

                if (!name.Equals(ScriptFileName, StringComparison.OrdinalIgnoreCase))
                    companionCount++;

                if (IsInstaller(file))
                    exeCount++;
            }
            if (exeCount == 0)
                warnings.Add("В папке пакета нет файлов EXE/MSI.");
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            warnings.Add($"Проверка каталога не завершена: {ex.Message}");
        }

        files.Sort(StringComparer.OrdinalIgnoreCase);
        bool hasCompanions = exeCount > 0;
        string batContent = string.Empty;
        if (batExists)
        {
            try
            {
                if ((File.GetAttributes(batPath) & FileAttributes.ReparsePoint) == 0)
                {
                    using var reader = new StreamReader(batPath, Encoding.UTF8);
                    char[] buffer = new char[MaxPreviewChars + 1];
                    int read = reader.ReadBlock(buffer, 0, buffer.Length);
                    batContent = new string(buffer, 0, Math.Min(read, MaxPreviewChars));
                    if (read > MaxPreviewChars)
                        batContent += Environment.NewLine + "... (обрезано для предпросмотра)";
                }
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                warnings.Add($"Не удалось прочитать {ScriptFileName}: {ex.Message}");
            }
        }

        bool isReady = batExists && hasCompanions && warnings.Count == 0;
        string summary = isReady
            ? $"Готов к запуску: найден {ScriptFileName} и установщиков EXE/MSI: {exeCount}."
            : "Проверьте наличие install_all.bat и файлов установщиков в папке пакета.";

        return new RuntimePackageStatus(
            FolderExists: folderExists,
            InstallBatExists: batExists,
            HasCompanionFiles: hasCompanions,
            IsReady: isReady,
            FolderPath: folder,
            RelativeFolderPath: relFolder,
            InstallBatPath: batPath,
            CompanionFileCount: companionCount,
            ExecutableCount: exeCount,
            TotalSizeBytes: totalSize,
            FormattedTotalSize: ByteSizeFormatter.Format(totalSize),
            BatScriptContent: batContent,
            DetectedFiles: files,
            Warnings: warnings,
            Summary: summary);
    }

    public async Task<RuntimeRunResult> RunInstallAllAsync(
        bool runAsAdmin,
        string activeProfileKey,
        Action<string>? onOutputLine = null)
    {
        // Copy the current local package to a temporary working directory before starting.
        string source = _paths.VcRuntimesDirectory;
        string staged;
        try
        {
            staged = await Task.Run(() => PrepareLocalCopy(source)).ConfigureAwait(false);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            string msg = $"Не удалось подготовить пакет: {ex.Message}";
            _logger.Warn("VcRuntimes", msg);
            return new RuntimeRunResult(false, false, null, source, string.Empty, runAsAdmin, 0, msg, null, msg)
            {
                VerificationBlocked = true
            };
        }

        bool waitWasUnverified = false;
        try
        {
            var result = await RunLocalCopyAsync(source, staged, runAsAdmin, activeProfileKey, onOutputLine)
                .ConfigureAwait(false);
            waitWasUnverified = result.ProcessStarted && result.ExitCode is null;
            return result;
        }
        finally
        {
            // A delegated launch without a handle may still need the working files.
            if (waitWasUnverified)
                _logger.Warn("VcRuntimes", $"Временный комплект сохранён: {staged}. Завершение процесса не подтверждено.");
            else
                DeleteStagingDirectory(staged);
        }
    }

    private async Task<RuntimeRunResult> RunLocalCopyAsync(string source, string staged, bool runAsAdmin,
        string activeProfileKey, Action<string>? onOutputLine)
    {
        string scriptPath = Path.Combine(staged, ScriptFileName);
        string fileName = OperatingSystem.IsWindows() ? Path.Combine(Environment.SystemDirectory, "cmd.exe") : scriptPath;
        string arguments = OperatingSystem.IsWindows() ? $"/d /s /v:off /c \"\"{scriptPath}\"\"" : string.Empty;

        _logger.Info("VcRuntimes", $"Запуск {ScriptFileName} (Admin={runAsAdmin}) | WD: {staged}");
        DateTime started = DateTime.Now;

        if (runAsAdmin)
        {
            onOutputLine?.Invoke("Запуск от имени администратора: вывод отображается в отдельном окне консоли Windows (ограничение UAC).");
        }

        var request = new ProcessRunRequest(
            FileName: fileName,
            Arguments: arguments,
            WorkingDirectory: staged,
            RunAsAdmin: runAsAdmin,
            CaptureOutput: !runAsAdmin);

        ProcessRunResult result = await _runner.RunAndWaitAsync(request, onOutputLine).ConfigureAwait(false);
        double duration = Math.Max(0, (DateTime.Now - started).TotalSeconds);

        bool succeeded = result.Started && result.ExitCode is 0 or 3010 or 1641;
        bool cancelled = result.CancelledByUac || result.ExitCode is 1223 or 1602;

        string summary;
        if (cancelled)
        {
            summary = "Запуск Visual C++ Runtimes отменён пользователем (UAC).";
            _logger.Warn("VcRuntimes", summary);
        }
        else if (!result.Started)
        {
            summary = $"Не удалось запустить {ScriptFileName}: {result.ErrorMessage}";
            _logger.Error("VcRuntimes", summary);
        }
        else if (result.ExitCode == 0)
        {
            summary = $"install_all.bat завершился с кодом 0 ({duration:F1} с). BAT не возвращает отдельные коды установщиков.";
            _logger.Info("VcRuntimes", summary);
        }
        else if (result.ExitCode is 3010 or 1641)
        {
            summary = $"install_all.bat завершился успешно, рекомендуется перезагрузка ПК (код {result.ExitCode}, {duration:F1} с).";
            _logger.Info("VcRuntimes", summary);
        }
        else if (result.ExitCode is null)
        {
            summary = $"Скрипт {ScriptFileName} был запущен ({duration:F1} с), но код завершения недоступен — проверьте установку вручную.";
            _logger.Warn("VcRuntimes", summary);
        }
        else
        {
            summary = $"install_all.bat завершился с кодом {result.ExitCode} ({duration:F1} с). " +
                      "Если установка не завершилась, запустите Luma-ToolKit от имени администратора и повторите. " +
                      "Часть пакетов могла уже быть установлена.";
            _logger.Warn("VcRuntimes", summary);
        }

        string? savedLogPath = TrySaveOutputLog(staged, runAsAdmin, result, summary);

        _history.AppendHistoryRecord(new InstallHistoryRecord
        {
            Timestamp = DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss"),
            Profile = ProfileKeys.Normalize(activeProfileKey),
            AppId = VcRuntimesService.AppId,
            AppName = "Visual C++ Runtimes All-in-One",
            ProgramType = nameof(ProgramType.Package),
            Mode = runAsAdmin ? "BAT (Admin)" : "BAT (Interactive)",
            RelativePath = _paths.ToPortablePath(Path.Combine(source, ScriptFileName)).Path,
            Arguments = arguments,
            Status = cancelled
                ? nameof(InstallItemStatus.CancelledByUser)
                : succeeded
                    ? (result.ExitCode is 3010 or 1641
                        ? nameof(InstallItemStatus.SucceededRebootRequired)
                        : nameof(InstallItemStatus.Succeeded))
                    : result.Started && result.ExitCode is null
                        ? nameof(InstallItemStatus.LaunchedUnverified)
                        : nameof(InstallItemStatus.Failed),
            ExitCode = result.ExitCode,
            DurationSeconds = Math.Round(duration, 1),
            Message = summary
        });

        string outputText = string.IsNullOrWhiteSpace(result.CapturedOutput)
            ? summary
            : result.CapturedOutput;

        return new RuntimeRunResult(
            Succeeded: succeeded,
            CancelledByUser: cancelled,
            ExitCode: result.ExitCode,
            WorkingDirectory: staged,
            Arguments: arguments,
            RanElevated: runAsAdmin,
            DurationSeconds: duration,
            OutputLog: outputText,
            SavedOutputLogPath: savedLogPath,
            Summary: summary)
        {
            ProcessStarted = result.Started
        };
    }

    private static IEnumerable<string> EnumeratePackageFiles(string folder)
    {
        if ((File.GetAttributes(folder) & FileAttributes.ReparsePoint) != 0)
            throw new IOException("Ссылки на каталоги не допускаются в пакете.");

        foreach (string path in Directory.EnumerateFileSystemEntries(folder))
        {
            var attributes = File.GetAttributes(path);
            if ((attributes & FileAttributes.ReparsePoint) != 0)
                throw new IOException($"Ссылка в пакете не поддерживается: {Path.GetFileName(path)}.");

            if ((attributes & FileAttributes.Directory) != 0)
            {
                foreach (string file in EnumeratePackageFiles(path))
                    yield return file;
            }
            else if (!Path.GetFileName(path).Equals(".gitkeep", StringComparison.OrdinalIgnoreCase))
                yield return path;
        }
    }

    private static bool IsInstaller(string path) =>
        Path.GetExtension(path).Equals(".exe", StringComparison.OrdinalIgnoreCase) ||
        Path.GetExtension(path).Equals(".msi", StringComparison.OrdinalIgnoreCase);

    private string PrepareLocalCopy(string source)
    {
        if (!Directory.Exists(source) || !File.Exists(Path.Combine(source, ScriptFileName)))
            throw new IOException($"Не найден файл {ScriptFileName}.");
        var files = EnumeratePackageFiles(source).ToArray();
        if (!files.Any(IsInstaller))
            throw new IOException("В папке пакета нет файлов EXE/MSI.");

        string staged = Directory.CreateTempSubdirectory("LumaVc-").FullName;
        try
        {
            if (OperatingSystem.IsWindows() && staged.Any(c => char.IsControl(c) || "&|<>^()%!".Contains(c)))
                throw new IOException("Временная папка содержит символы, несовместимые с BAT.");

            foreach (string original in files)
            {
                if ((File.GetAttributes(original) & FileAttributes.ReparsePoint) != 0)
                    throw new IOException($"Ссылка на файл не допускается: {Path.GetFileName(original)}.");
                string destination = Path.Combine(staged, Path.GetRelativePath(source, original));
                Directory.CreateDirectory(Path.GetDirectoryName(destination)!);
                File.Copy(original, destination, overwrite: false);
            }
            if (!File.Exists(Path.Combine(staged, ScriptFileName)))
                throw new IOException($"Не найден файл {ScriptFileName} во временной копии.");
            return staged;
        }
        catch
        {
            DeleteStagingDirectory(staged);
            throw;
        }
    }

    private void DeleteStagingDirectory(string path)
    {
        try { Directory.Delete(path, recursive: true); }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            _logger.Warn("VcRuntimes", $"Не удалось удалить временный пакет после подготовки или запуска: {ex.Message}");
        }
    }

    private string? TrySaveOutputLog(string workDir, bool runAsAdmin, ProcessRunResult result, string summary)
    {
        try
        {
            Directory.CreateDirectory(_paths.LogsDirectory);
            string fileName = $"vc-runtimes-{DateTime.Now:yyyyMMdd-HHmmss}.log";
            string fullPath = Path.Combine(_paths.LogsDirectory, fileName);

            var sb = new StringBuilder();
            sb.AppendLine($"Timestamp: {DateTime.Now:yyyy-MM-dd HH:mm:ss}");
            sb.AppendLine($"Script: {ScriptFileName}");
            sb.AppendLine($"WorkingDirectory: {workDir}");
            sb.AppendLine($"RunAsAdmin: {runAsAdmin}");
            sb.AppendLine($"ExitCode: {result.ExitCode?.ToString() ?? "N/A"}");
            sb.AppendLine($"Summary: {summary}");
            sb.AppendLine(new string('-', 60));
            if (!string.IsNullOrWhiteSpace(result.CapturedOutput))
            {
                sb.AppendLine(result.CapturedOutput);
            }
            else if (runAsAdmin)
            {
                sb.AppendLine("(Вывод консоли недоступен для перехвата при запуске с повышением прав UAC.)");
            }

            File.WriteAllText(fullPath, sb.ToString(), new UTF8Encoding(false));
            return fullPath;
        }
        catch
        {
            return null;
        }
    }
}
