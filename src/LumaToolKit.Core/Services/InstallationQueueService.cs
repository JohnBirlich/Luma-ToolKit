using System.Text.Encodings.Web;
using System.Text.Json;
using LumaToolKit.Core.Models;
using LumaToolKit.Core.Utilities;

namespace LumaToolKit.Core.Services;

/// <summary>
/// Sequential installation manager.
/// Exit code contract:
/// - 0 => Succeeded
/// - 3010 / 1641 => SucceededRebootRequired
/// - 1602 / 1223 => CancelledByUser
/// - null (delegated handle) => LaunchedUnverified (never falsely reported as installed)
/// - any other non-zero => Failed
/// </summary>
public sealed class InstallationQueueService : IInstallationQueueService
{
    private const int MaxHistoryRecords = 500;

    private static readonly JsonSerializerOptions ReadOptions = new()
    {
        PropertyNameCaseInsensitive = true,
        ReadCommentHandling = JsonCommentHandling.Skip,
        AllowTrailingCommas = true
    };

    private static readonly JsonSerializerOptions WriteOptions = new()
    {
        WriteIndented = true,
        Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping
    };

    private readonly IPathService _paths;
    private readonly IAppAvailabilityService _availability;
    private readonly IProcessRunner _runner;
    private readonly ILoggerService _logger;
    private readonly IMissingAppsDownloadService? _missingDownloader;
    private readonly Func<string, SourceEntry?>? _sourceLookup;
    private readonly IFileVerificationService _verification;
    private readonly Func<InstallQueueItem, FileSecurityAssessment, Task<bool>>? _confirmUnsignedAsync;
    private readonly UnsignedFileApprovalStore _approvalStore;
    private readonly Lock _historyLock = new();
    private readonly ConfigFileSafety<InstallHistoryConfig> _historySafety = new();

    private readonly Lock _runLock = new();
    private CancellationTokenSource? _preparationCancellation;
    private int _runningState;
    private volatile bool _stopRequested;

    public InstallationQueueService(
        IPathService paths,
        IAppAvailabilityService availability,
        IProcessRunner runner,
        ILoggerService logger,
        IMissingAppsDownloadService? missingDownloader = null,
        Func<string, SourceEntry?>? sourceLookup = null,
        IFileVerificationService? verification = null,
        Func<InstallQueueItem, FileSecurityAssessment, Task<bool>>? confirmUnsignedAsync = null,
        UnsignedFileApprovalStore? approvalStore = null)
    {
        _paths = paths;
        _availability = availability;
        _runner = runner;
        _logger = logger;
        _missingDownloader = missingDownloader;
        _sourceLookup = sourceLookup;
        _verification = verification ?? new FileVerificationService();
        _confirmUnsignedAsync = confirmUnsignedAsync;
        _approvalStore = approvalStore ?? new UnsignedFileApprovalStore();
    }

    public bool IsRunning => Volatile.Read(ref _runningState) != 0;
    public bool IsStopRequested => _stopRequested;

    public void RequestStopAfterCurrent()
    {
        CancellationTokenSource? preparation;
        lock (_runLock)
        {
            if (!IsRunning || _stopRequested) return;
            _stopRequested = true;
            preparation = _preparationCancellation;
        }
        // Cancel only preparation and download, never the active external installer.
        try { preparation?.Cancel(); }
        catch (ObjectDisposedException) { }
        _logger.Warn("InstallQueue", "Запрошена остановка очереди. Подготовка и загрузка отменяются; текущий установщик завершит работу штатно.");
    }

    public async Task<InstallQueueProgress> ExecuteQueueAsync(
        IReadOnlyList<InstallQueueItem> items,
        InstallExecutionOptions options,
        IProgress<InstallQueueProgress>? progress = null,
        Action<InstallQueueItem>? onItemUpdated = null)
    {
        ArgumentNullException.ThrowIfNull(items);
        ArgumentNullException.ThrowIfNull(options);

        using var preparation = new CancellationTokenSource();
        lock (_runLock)
        {
            if (IsRunning)
                throw new InvalidOperationException("Очередь установки уже выполняется.");
            _stopRequested = false;
            _preparationCancellation = preparation;
            Volatile.Write(ref _runningState, 1);
        }
        CancellationToken preparationToken = preparation.Token;

        int total = items.Count;
        int succeeded = 0;
        int failed = 0;
        int skipped = 0;

        _logger.Info("InstallQueue", $"Запуск очереди установки: элементов {total}, тихий режим при поддержке: {(options.PreferSilentWhenSupported ? "Да" : "Нет")}.");

        QueueCheckpoint? activeJournal = null;
        void MarkPreparationStopped(InstallQueueItem item, int index)
        {
            item.Status = InstallItemStatus.StoppedBeforeStart;
            item.StatusMessage = "Подготовка отменена пользователем до запуска";
            item.CompletedAt = DateTime.Now;
            item.ExitCode = null;
            skipped++;
            activeJournal!.Save(items);
            onItemUpdated?.Invoke(item);
            RecordItemHistory(item, "Stopped");
            ReportProgress(progress, index + 1, total, succeeded, failed, skipped, item, isRunning: true);
        }

        try
        {
            var checkpoint = activeJournal = new QueueCheckpoint(_paths);
            checkpoint.Save(items);
            void Publish(InstallQueueItem changed)
            {
                checkpoint.Save(items);
                onItemUpdated?.Invoke(changed);
            }
            for (int i = 0; i < total; i++)
            {
                InstallQueueItem item = items[i];

                if (item.Status is InstallItemStatus.Running or InstallItemStatus.LaunchedUnverified)
                {
                    skipped++;
                    continue;
                }
                // Skip entries that are already completed unless user explicitly re-queued them.
                if (item.Status is InstallItemStatus.Succeeded or InstallItemStatus.SucceededRebootRequired)
                {
                    succeeded++;
                    ReportProgress(progress, i + 1, total, succeeded, failed, skipped, item, isRunning: true);
                    continue;
                }

                if (_stopRequested)
                {
                    item.Status = InstallItemStatus.StoppedBeforeStart;
                    item.StatusMessage = "Остановлено пользователем до запуска";
                    item.CompletedAt = DateTime.Now;
                    skipped++;
                    Publish(item);
                    RecordItemHistory(item, "Stopped");
                    ReportProgress(progress, i + 1, total, succeeded, failed, skipped, item, isRunning: true);
                    continue;
                }

                item.VerificationResult = null;

                // Use the same local-package preparation as the dedicated runtime page.
                if (VcRuntimesService.IsDedicatedRuntime(item.Entry))
                {
                    item.Status = InstallItemStatus.Running;
                    item.StartedAt = DateTime.Now;
                    item.StatusMessage = "Подготовка комплекта Visual C++ Runtimes...";
                    Publish(item);
                    ReportProgress(progress, i, total, succeeded, failed, skipped, item, isRunning: true);

                    checkpoint.Check(_paths.VcRuntimesDirectory);
                    var runtimes = new VcRuntimesService(_paths, _runner, this, _logger);
                    var runtimeResult = await runtimes.RunInstallAllAsync(item.RunAsAdmin, item.ProfileKey).ConfigureAwait(false);
                    item.CompletedAt = DateTime.Now;
                    item.ExitCode = runtimeResult.ExitCode;
                    item.StatusMessage = runtimeResult.Summary;
                    item.AppliedArguments = runtimeResult.Arguments;
                    item.Status = runtimeResult.VerificationBlocked ? InstallItemStatus.Failed
                        : runtimeResult.CancelledByUser ? InstallItemStatus.CancelledByUser
                        : runtimeResult.ExitCode is 3010 or 1641 && runtimeResult.Succeeded ? InstallItemStatus.SucceededRebootRequired
                        : runtimeResult.Succeeded ? InstallItemStatus.Succeeded
                        : runtimeResult.ProcessStarted && runtimeResult.ExitCode is null ? InstallItemStatus.LaunchedUnverified
                        : InstallItemStatus.Failed;
                    if (runtimeResult.Succeeded) succeeded++;
                    else if (item.Status is InstallItemStatus.CancelledByUser or InstallItemStatus.LaunchedUnverified) skipped++;
                    else failed++;
                    if (runtimeResult.VerificationBlocked)
                        RecordItemHistory(item, "RuntimePreparationFailed");
                    Publish(item);
                    ReportProgress(progress, i + 1, total, succeeded, failed, skipped, item, isRunning: true);
                    continue;
                }

                ProgramType requestedType = GetRequestedType(item);
                if (requestedType == ProgramType.Portable &&
                    TryResolvePortableSource(item, out string? portableSource))
                {
                    item.Status = InstallItemStatus.Running;
                    item.StartedAt = DateTime.Now;
                    item.StatusMessage = "Копирование Portable-папки на рабочий стол...";
                    Publish(item);
                    ReportProgress(progress, i, total, succeeded, failed, skipped, item, isRunning: true);

                    string desktop = Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory);
                    if (string.IsNullOrWhiteSpace(desktop))
                    {
                        desktop = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), "Desktop");
                    }

                    var copyProgress = new Progress<PortableDeploymentProgress>(p =>
                    {
                        if (item.Status != InstallItemStatus.Running) return;
                        item.StatusMessage = $"Копирование Portable: {ByteSizeFormatter.Format(p.CopiedBytes)} / {ByteSizeFormatter.Format(p.TotalBytes)} ({p.CopiedFiles}/{p.TotalFiles})";
                        onItemUpdated?.Invoke(item);
                    });
                    checkpoint.Check(portableSource!);
                    PortableDeploymentResult deployment = await Task.Run(() =>
                        PortableDeploymentService.Deploy(portableSource!, desktop, item.Entry.Name, copyProgress, preparationToken)).ConfigureAwait(false);
                    if (!deployment.IsSuccess && _stopRequested)
                    {
                        MarkPreparationStopped(item, i);
                        continue;
                    }
                    item.CompletedAt = DateTime.Now;
                    item.ExitCode = deployment.IsSuccess ? 0 : null;
                    item.Status = deployment.IsSuccess ? InstallItemStatus.Succeeded : InstallItemStatus.Failed;
                    item.StatusMessage = deployment.IsSuccess
                        ? $"Скопировано на рабочий стол: {deployment.DestinationPath}"
                        : $"Не удалось скопировать Portable-папку: {deployment.Message}";
                    item.ResolvedExecutablePath = portableSource;
                    if (deployment.IsSuccess) succeeded++; else failed++;
                    Publish(item);
                    RecordItemHistory(item, "PortableCopy");
                    ReportProgress(progress, i + 1, total, succeeded, failed, skipped, item, isRunning: true);
                    continue;
                }

                string? exePath = ResolveExecutable(item, requestedType, out bool ambiguous);
                if (ambiguous)
                {
                    item.Status = InstallItemStatus.SkippedMissing;
                    item.StatusMessage = "Найдено несколько подходящих файлов. Выберите нужный вариант вручную.";
                    item.CompletedAt = DateTime.Now;
                    skipped++;
                    Publish(item);
                    RecordItemHistory(item, "AmbiguousExecutable");
                    ReportProgress(progress, i + 1, total, succeeded, failed, skipped, item, isRunning: true);
                    continue;
                }
                bool resolvedByDownload = false;
                string? downloadedExecutableHash = null;
                if ((string.IsNullOrWhiteSpace(exePath) || !File.Exists(exePath)) &&
                    options.DownloadMissingFromOfficialSources &&
                    _missingDownloader is not null && requestedType == item.Entry.ParsedProgramType &&
                    string.IsNullOrWhiteSpace(item.OverrideExecutableRelativePath))
                {
                    item.Status = InstallItemStatus.Running;
                    item.StartedAt = DateTime.Now;
                    item.StatusMessage = "Файла нет на флешке — загрузка с официального сайта...";
                    Publish(item);
                    ReportProgress(progress, i + 1, total, succeeded, failed, skipped, item, isRunning: true);

                    SourceEntry? src = _sourceLookup?.Invoke(item.Entry.EffectiveSourceId);
                    var dlProg = new Progress<DownloadProgressInfo>(p =>
                    {
                        item.StatusMessage = p.TotalBytes.HasValue
                            ? $"Загрузка с оф. сайта: {ByteSizeFormatter.Format(p.BytesReceived)} / {ByteSizeFormatter.Format(p.TotalBytes.Value)} ({p.Percent:0.#}%)"
                            : $"Загрузка с оф. сайта: {ByteSizeFormatter.Format(p.BytesReceived)}...";
                        onItemUpdated?.Invoke(item);
                    });

                    BatchDownloadItemResult dlRes;
                    try
                    {
                        dlRes = await _missingDownloader.DownloadSingleMissingAsync(
                            item.Entry, src, new BatchDownloadOptions(AutoExtractPortableZips: options.AutoExtractPortableZips),
                            dlProg, preparationToken).ConfigureAwait(false);
                    }
                    catch (OperationCanceledException) when (_stopRequested)
                    {
                        MarkPreparationStopped(item, i);
                        continue;
                    }
                    if (_stopRequested || preparationToken.IsCancellationRequested)
                    {
                        MarkPreparationStopped(item, i);
                        continue;
                    }

                    if (dlRes.IsSuccess && !string.IsNullOrWhiteSpace(dlRes.ResolvedExecutablePath) &&
                        !FileVerificationService.IsArchiveContainer(dlRes.ResolvedExecutablePath) &&
                        File.Exists(dlRes.ResolvedExecutablePath) && MatchesRequestedStorage(dlRes.ResolvedExecutablePath, requestedType))
                    {
                        exePath = dlRes.ResolvedExecutablePath;
                        if (!string.IsNullOrWhiteSpace(exePath))
                        {
                            ApplyVariantMetadataForResolvedPath(item, exePath, requestedType);
                        }
                        resolvedByDownload = dlRes.Status == BatchDownloadItemStatus.Downloaded;
                        downloadedExecutableHash = dlRes.ExpectedSha256;
                        item.VerificationResult = dlRes.Verification;
                        item.StatusMessage = resolvedByDownload
                            ? $"Загружено ({dlRes.SourceUsed}) — проверка безопасности перед запуском..."
                            : "Локальный установщик найден.";
                        Publish(item);
                    }
                    else
                    {
                        item.VerificationResult = dlRes.Verification;
                        item.Status = dlRes.Status switch
                        {
                            BatchDownloadItemStatus.BlockedSecurity => InstallItemStatus.BlockedSecurity,
                            BatchDownloadItemStatus.Failed => InstallItemStatus.Failed,
                            _ => InstallItemStatus.SkippedMissing
                        };
                        item.StatusMessage = dlRes.Status switch
                        {
                            BatchDownloadItemStatus.BlockedSecurity => $"Заблокировано проверкой безопасности — {dlRes.Message}",
                            BatchDownloadItemStatus.SkippedUserFile => "Пользовательский файл отсутствует на флешке — пропущено",
                            BatchDownloadItemStatus.ManualWebsiteRequired => "Нет прямой ссылки (требуется ручная загрузка с оф. сайта) — пропущено",
                            BatchDownloadItemStatus.Downloaded => "Скачан архив, но установщик не распакован или не найден — пропущено",
                            _ => $"Не удалось скачать с оф. сайта — переход к следующему ({dlRes.Message})"
                        };
                        item.CompletedAt = DateTime.Now;
                        item.ExitCode = null;
                        if (item.Status is InstallItemStatus.Failed or InstallItemStatus.BlockedSecurity) failed++; else skipped++;
                        _logger.Warn("InstallQueue", $"«{item.Entry.Name}»: {item.StatusMessage}");
                        Publish(item);
                        string historyMode = item.Status switch
                        {
                            InstallItemStatus.BlockedSecurity => "BlockedSecurity",
                            InstallItemStatus.Failed => "DownloadFailed",
                            _ => "Skipped"
                        };
                        RecordItemHistory(item, historyMode);
                        ReportProgress(progress, i + 1, total, succeeded, failed, skipped, item, isRunning: true);
                        continue;
                    }
                }

                if (string.IsNullOrWhiteSpace(exePath) || !File.Exists(exePath))
                {
                    item.Status = InstallItemStatus.SkippedMissing;
                    item.StatusMessage = "Установщик не найден на USB — пропущено";
                    item.StartedAt = DateTime.Now;
                    item.CompletedAt = item.StartedAt;
                    item.ExitCode = null;
                    skipped++;
                    _logger.Warn("InstallQueue", $"Пропущено «{item.Entry.Name}»: файл не найден ({item.OverrideExecutableRelativePath ?? item.Entry.EffectiveExecutablePath}).");
                    Publish(item);
                    RecordItemHistory(item, "Skipped");
                    ReportProgress(progress, i + 1, total, succeeded, failed, skipped, item, isRunning: true);
                    continue;
                }

                // Only newly downloaded executables need the download security gate.
                // Existing local files are selected by the user; catalog hashes are not launch requirements.
                if (resolvedByDownload)
                {
                    item.Status = InstallItemStatus.Running;
                    item.StartedAt ??= DateTime.Now;
                    item.ResolvedExecutablePath = exePath;
                    item.StatusMessage = "Проверка SHA-256 и цифровой подписи Authenticode...";
                    Publish(item);

                    SourceEntry? itemSource = _sourceLookup?.Invoke(item.Entry.EffectiveSourceId);
                    // A completed download already resolved its digest scope. Do not
                    // fall back to archive metadata when launching an extracted executable.
                    string? expectedSha = downloadedExecutableHash;
                    string? expectedPublisher = itemSource?.Publisher;

                    FileVerificationResult verification;
                    try
                    {
                        verification = await _verification.VerifyFileAsync(
                            exePath,
                            string.IsNullOrWhiteSpace(expectedSha) ? null : expectedSha,
                            expectedPublisher, preparationToken).ConfigureAwait(false);
                    }
                    catch (OperationCanceledException) when (_stopRequested)
                    {
                        MarkPreparationStopped(item, i);
                        continue;
                    }
                    catch (Exception ex)
                    {
                        verification = new FileVerificationResult(
                            FilePath: exePath,
                            FileExists: File.Exists(exePath),
                            FileSizeBytes: 0,
                            ActualSha256: null,
                            ExpectedSha256: expectedSha,
                            HashMatches: null,
                            SignatureStatus: SignatureStatus.Error,
                            SignerSubject: null,
                            SignerIssuer: null,
                            PublisherMatches: null,
                            Summary: $"Исключение при проверке файла: {ex.Message}",
                            TrustDiagnostic: ex.Message);
                    }

                    if (_stopRequested)
                    {
                        MarkPreparationStopped(item, i);
                        continue;
                    }
                    item.VerificationResult = verification;
                    FileSecurityAssessment assessment = SecurityGatePolicy.Evaluate(
                        verification,
                        requirePublisherMatch: !string.IsNullOrWhiteSpace(expectedPublisher));

                    if (assessment.IsHardBlocked)
                    {
                        item.Status = InstallItemStatus.BlockedSecurity;
                        item.StatusMessage = assessment.UserReason;
                        item.CompletedAt = DateTime.Now;
                        item.ExitCode = null;
                        failed++;
                        _logger.Error("InstallQueue", $"ЗАБЛОКИРОВАНО «{item.Entry.Name}» ({exePath}): {assessment.UserReason} | {verification.Summary}");
                        Publish(item);
                        RecordItemHistory(item, "BlockedSecurity");
                        ReportProgress(progress, i + 1, total, succeeded, failed, skipped, item, isRunning: true);
                        continue;
                    }

                    if (assessment.RequiresExplicitConfirmation)
                    {
                        bool approved = _approvalStore.IsApproved(exePath, verification.ActualSha256);
                        if (!approved)
                        {
                            if (_confirmUnsignedAsync is not null)
                            {
                                item.StatusMessage = "Ожидание подтверждения запуска неподписанного файла...";
                                Publish(item);
                                approved = await _confirmUnsignedAsync(item, assessment).ConfigureAwait(false);
                            }

                            if (approved && !string.IsNullOrWhiteSpace(verification.ActualSha256))
                            {
                                _approvalStore.RecordApproval(exePath, verification.ActualSha256);
                                _logger.Warn("InstallQueue", $"Пользователь явно подтвердил запуск неподписанного файла «{item.Entry.Name}» ({Path.GetFileName(exePath)}, SHA-256: {verification.ActualSha256}).");
                            }
                        }

                        if (!approved)
                        {
                            item.Status = InstallItemStatus.CancelledByUser;
                            item.StatusMessage = "Запуск неподписанного файла отклонён пользователем (подтверждение не получено).";
                            item.CompletedAt = DateTime.Now;
                            item.ExitCode = null;
                            skipped++;
                            _logger.Warn("InstallQueue", $"Отклонён запуск неподписанного файла «{item.Entry.Name}» ({exePath}).");
                            Publish(item);
                            RecordItemHistory(item, "UnsignedDeclined");
                            ReportProgress(progress, i + 1, total, succeeded, failed, skipped, item, isRunning: true);
                            continue;
                        }
                    }
                    else
                    {
                        _logger.Info("InstallQueue", $"Проверка безопасности пройдена для «{item.Entry.Name}»: {verification.Summary}");
                    }
                }

                if (_stopRequested)
                {
                    MarkPreparationStopped(item, i);
                    continue;
                }

                string workingDir = ResolveWorkingDirectory(item.Entry, exePath);
                string variantArgs = item.ResolvedVariantArguments ?? item.Entry.Arguments ?? string.Empty;
                string variantSilentArgs = item.ResolvedVariantSilentArguments ?? item.Entry.SilentArguments ?? string.Empty;
                bool variantSupportsSilent = item.ResolvedVariantSupportsSilentInstall ?? item.Entry.SupportsSilentInstall;
                bool variantRunAsAdmin = item.ResolvedVariantRunAsAdmin ?? item.Entry.RunAsAdmin;
                bool canSilent = (options.PreferSilentWhenSupported || item.UseSilentMode) &&
                                 variantSupportsSilent &&
                                 !string.IsNullOrWhiteSpace(variantSilentArgs);

                bool isMsi = Path.GetExtension(exePath).Equals(".msi", StringComparison.OrdinalIgnoreCase);
                bool isBatch = Path.GetExtension(exePath).Equals(".bat", StringComparison.OrdinalIgnoreCase) ||
                               Path.GetExtension(exePath).Equals(".cmd", StringComparison.OrdinalIgnoreCase);

                string launchFile;
                string launchArgs;
                string modeLabel;

                if (isMsi)
                {
                    launchFile = "msiexec.exe";
                    string msiExtra = canSilent
                        ? variantSilentArgs.Trim()
                        : variantArgs.Trim();
                    launchArgs = string.IsNullOrWhiteSpace(msiExtra)
                        ? $"/i \"{exePath}\""
                        : $"/i \"{exePath}\" {msiExtra}";
                    modeLabel = canSilent ? "Silent (MSI)" : "Interactive (MSI)";
                }
                else if (isBatch)
                {
                    // Never send blind Enter keypresses; run the batch file natively from its own folder.
                    launchFile = OperatingSystem.IsWindows() ? "cmd.exe" : exePath;
                    string batExtra = variantArgs.Trim();
                    launchArgs = OperatingSystem.IsWindows()
                        ? (string.IsNullOrWhiteSpace(batExtra)
                            ? $"/c \"\"{exePath}\"\""
                            : $"/c \"\"{exePath}\" {batExtra}\"")
                        : batExtra;
                    modeLabel = "Interactive (BAT)";
                }
                else
                {
                    launchFile = exePath;
                    launchArgs = canSilent
                        ? variantSilentArgs.Trim()
                        : variantArgs.Trim();
                    modeLabel = canSilent ? "Silent" : "Interactive";
                }

                item.ResolvedExecutablePath = exePath;
                item.WorkingDirectory = workingDir;
                item.AppliedArguments = launchArgs;
                item.StartedAt = DateTime.Now;
                item.CompletedAt = null;
                item.ExitCode = null;
                item.Status = InstallItemStatus.Running;
                item.StatusMessage = canSilent
                    ? $"Выполняется тихая установка ({variantSilentArgs.Trim()})..."
                    : "Выполняется интерактивная установка...";

                Publish(item);
                ReportProgress(progress, i, total, succeeded, failed, skipped, item, isRunning: true);

                bool elevate = item.RunAsAdmin || variantRunAsAdmin;
                string relDisplay = _paths.IsOnSameDrive(exePath) ? _paths.ToPortablePath(exePath).Path : exePath;
                _logger.Info("InstallQueue", $"[{i + 1}/{total}] Запуск «{item.Entry.Name}» ({modeLabel}, Admin={elevate}): {relDisplay} | WD: {workingDir} | Args: {launchArgs}");

                var request = new ProcessRunRequest(
                    FileName: launchFile,
                    Arguments: launchArgs,
                    WorkingDirectory: workingDir,
                    RunAsAdmin: elevate,
                    CaptureOutput: false);

                // Last boundary before execution. A stop during preparation must not start an installer.
                if (_stopRequested)
                {
                    MarkPreparationStopped(item, i);
                    continue;
                }
                checkpoint.Check(exePath);
                if (item.SelectedVersionFile is { } choice && !UsbCatalogDiagnostics.IsCurrentVersionFile(choice))
                    throw new IOException("Selected installer changed");
                ProcessRunResult runResult = await _runner.RunAndWaitAsync(request).ConfigureAwait(false);
                item.CompletedAt = DateTime.Now;
                item.ExitCode = runResult.ExitCode;

                ClassifyOutcome(item, runResult, ref succeeded, ref failed, ref skipped);
                Publish(item);
                RecordItemHistory(item, modeLabel);
                ReportProgress(progress, i + 1, total, succeeded, failed, skipped, item, isRunning: true);
            }
        }
        finally
        {
            lock (_runLock)
            {
                _preparationCancellation = null;
                Volatile.Write(ref _runningState, 0);
            }
        }

        var finalProgress = new InstallQueueProgress(
            CurrentIndex: total,
            TotalCount: total,
            SucceededCount: succeeded,
            FailedCount: failed,
            SkippedCount: skipped,
            Percent: total > 0 ? 100.0 : 0.0,
            ActiveItem: null,
            IsRunning: false,
            StopRequested: _stopRequested);

        progress?.Report(finalProgress);
        _logger.Info("InstallQueue", $"Очередь завершена. Успешно: {succeeded}, ошибок: {failed}, пропущено/остановлено: {skipped}.");
        return finalProgress;
    }

    public IReadOnlyList<InstallHistoryRecord> LoadHistory()
    {
        lock (_historyLock)
        {
            try
            {
                string? json = _historySafety.Read(_paths.InstallHistoryPath, _paths.BaseDirectory);
                if (json is null) return [];
                InstallHistoryConfig parsed = ConfigFileSafety<InstallHistoryConfig>.Parse(json, ReadOptions, "records");
                _historySafety.Remember(parsed);
                return parsed.Records.AsReadOnly();
            }
            catch (Exception ex)
            {
                _historySafety.Block();
                _logger.Warn("InstallHistory", $"Не удалось прочитать install-history.json: {ex.Message}");
                return _historySafety.LastGoodOr(() => new InstallHistoryConfig()).Records.AsReadOnly();
            }
        }
    }

    public void AppendHistoryRecord(InstallHistoryRecord record)
    {
        ArgumentNullException.ThrowIfNull(record);

        lock (_historyLock)
        {
            try
            {
                Directory.CreateDirectory(_paths.LogsDirectory);
                var records = new List<InstallHistoryRecord> { record };

                // Do not discard existing history after a transient I/O failure or corruption.
                string? existing = _historySafety.Read(_paths.InstallHistoryPath, _paths.BaseDirectory);
                if (existing is not null)
                {
                    InstallHistoryConfig parsed = ConfigFileSafety<InstallHistoryConfig>.Parse(existing, ReadOptions, "records");
                    records.AddRange(parsed.Records.Take(MaxHistoryRecords - 1));
                }
                var payload = new InstallHistoryConfig { Records = records };
                string json = JsonSerializer.Serialize(payload, WriteOptions) + Environment.NewLine;
                AtomicFileWriter.WriteAllText(_paths.InstallHistoryPath, json);
                _historySafety.Remember(payload);
            }
            catch (Exception ex)
            {
                _historySafety.Block();
                _logger.Warn("InstallHistory", $"Не удалось сохранить запись в install-history.json: {ex.Message}");
            }
        }
    }

    public bool ClearHistory(out string? errorMessage)
    {
        lock (_historyLock)
        {
            try
            {
                Directory.CreateDirectory(_paths.LogsDirectory);
                var payload = new InstallHistoryConfig { Records = [] };
                string json = JsonSerializer.Serialize(payload, WriteOptions) + Environment.NewLine;
                AtomicFileWriter.WriteAllText(_paths.InstallHistoryPath, json);
                _historySafety.Remember(payload);
                _logger.Info("InstallHistory", "История установок очищена пользователем.");
                errorMessage = null;
                return true;
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                errorMessage = ex.Message;
                return false;
            }
        }
    }

    private bool TryResolvePortableSource(InstallQueueItem item, out string? sourceFolder)
    {
        sourceFolder = null;
        // A directory alone does not mean a portable program is present. Resolve the actual
        // same-identity executable first; don't hunt parent directories for arbitrary Portable folders.
        string? executable = ResolveExecutable(item, ProgramType.Portable, out bool ambiguous);
        if (ambiguous || executable is null || !File.Exists(executable)) return false;
        string? candidate = Path.GetDirectoryName(executable);
        for (int depth = 0; depth < 5 && candidate is not null; depth++)
        {
            if (string.Equals(Path.GetFileName(candidate), "Portable", StringComparison.OrdinalIgnoreCase))
            {
                sourceFolder = candidate;
                return true;
            }
            candidate = Path.GetDirectoryName(candidate);
        }
        return false;
    }

    private ProgramType GetRequestedType(InstallQueueItem item)
    {
        if (!string.IsNullOrWhiteSpace(item.OverrideExecutableRelativePath))
        {
            string? overridden = _paths.TryResolvePath(item.OverrideExecutableRelativePath);
            if (overridden is not null)
            {
                AppVariant? exact = item.Entry.GetEffectiveVariants().FirstOrDefault(v =>
                    PathsEqual(ResolveVariantExecutablePath(v), overridden));
                if (exact is not null) return exact.ParsedProgramType;
                if (item.Entry.ParsedProgramType == ProgramType.Package) return ProgramType.Package;
                if (StorageType(overridden) is { } storage) return storage;
            }
        }
        return item.Entry.IsBrowser ? ProgramType.Installer : item.Entry.ParsedProgramType;
    }

    private string? ResolveExecutable(InstallQueueItem item, ProgramType requestedType, out bool ambiguous)
    {
        ambiguous = false;
        if (item.SelectedVersionFile is { } selected)
        {
            if (item.VersionSelectionInvalidated || requestedType != ProgramType.Installer ||
                !PathsEqual(item.OverrideExecutableRelativePath, selected.FullPath) ||
                !PathsEqual(_paths.TryResolvePath(item.Entry.EffectiveExecutablePath), selected.FullPath) ||
                !MatchesRequestedStorage(selected.FullPath, requestedType) ||
                !UsbCatalogDiagnostics.IsCurrentVersionFile(selected)) return null;
            ApplyVariantMetadataForResolvedPath(item, selected.FullPath, requestedType);
            return selected.FullPath;
        }
        var variants = item.Entry.GetEffectiveVariants();
        var matching = variants.Where(v => v.ParsedProgramType == requestedType).ToArray();
        if (!string.IsNullOrWhiteSpace(item.OverrideExecutableRelativePath))
        {
            string? overridden = _paths.TryResolvePath(item.OverrideExecutableRelativePath);
            if (overridden is null || !File.Exists(overridden) || !MatchesRequestedStorage(overridden, requestedType)) return null;
            // Explicit override must still be a currently recognized file of this app, not a
            // stale path from another app or drive. Package sub-items are intentionally selectable.
            var snap = _availability.Inspect(item.Entry, includeFileVersion: false);
            bool recognized = matching.Any(v => PathsEqual(ResolveVariantExecutablePath(v), overridden)) ||
                item.Entry.AdditionalExecutables.Any(p => PathsEqual(_paths.TryResolvePath(p), overridden)) ||
                PathsEqual(SnapshotPath(snap, requestedType), overridden) ||
                (requestedType == ProgramType.Package && snap.DiscoveredPackageExecutables.Any(p =>
                    PathsEqual(_paths.TryResolvePath(p), overridden)));
            if (!recognized) return null;
            ApplyVariantMetadataForResolvedPath(item, overridden, requestedType);
            return overridden;
        }

        // An existing explicit primary wins, but only for its requested variant.
        if (variants[0].ParsedProgramType == requestedType && ResolveVariantExecutablePath(variants[0]) is { } main)
        {
            ApplyVariantMetadataForResolvedPath(item, main, requestedType);
            return main;
        }

        // Aliases are explicitly configured, not searched across environments. A basename match alone
        // is not an alias. Multiple candidates require explicit choice unless the primary exists.
        string[] aliases = item.Entry.ParsedProgramType == requestedType
            ? item.Entry.AdditionalExecutables.Select(_paths.TryResolvePath)
                .Where(path => path is not null && File.Exists(path) &&
                    MatchesRequestedStorage(path, requestedType))
                .Select(path => path!).Distinct(PathComparer).ToArray()
            : [];
        string[] alternatePaths = matching.Skip(variants[0].ParsedProgramType == requestedType ? 1 : 0)
            .Select(ResolveVariantExecutablePath).Where(p => p is not null).Select(p => p!)
            .Distinct(PathComparer).ToArray();
        string[] explicitCandidates = aliases.Concat(alternatePaths).Distinct(PathComparer).ToArray();
        if (explicitCandidates.Length > 1)
        {
            ambiguous = true;
            return null;
        }
        if (explicitCandidates.Length == 1)
        {
            string path = explicitCandidates[0];
            ApplyVariantMetadataForResolvedPath(item, path, requestedType);
            return path;
        }

        // Availability may recognize a versioned filename in the correct app/variant folder.
        // Never substitute another variant, even if it is the only one available.
        var available = _availability.Inspect(item.Entry, includeFileVersion: false);
        string? fromSnapshot = SnapshotPath(available, requestedType);
        if (fromSnapshot is null || !File.Exists(fromSnapshot) || !MatchesRequestedStorage(fromSnapshot, requestedType)) return null;
        ApplyVariantMetadataForResolvedPath(item, fromSnapshot, requestedType);
        return fromSnapshot;
    }

    private static string? SnapshotPath(AppAvailabilitySnapshot snap, ProgramType requestedType) => requestedType switch
    {
        ProgramType.Installer => snap.InstallerExecutablePath,
        ProgramType.Portable => snap.PortableExecutablePath,
        _ => snap.ResolvedPrimaryExecutable
    };

    private static StringComparer PathComparer => OperatingSystem.IsWindows()
        ? StringComparer.OrdinalIgnoreCase : StringComparer.Ordinal;

    private static bool PathsEqual(string? first, string? second) => first is not null && second is not null &&
        PathComparer.Equals(Path.GetFullPath(first), Path.GetFullPath(second));

    private ProgramType? StorageType(string path)
    {
        string relative = Path.GetRelativePath(_paths.ProgramsDirectory, path);
        if (Path.IsPathRooted(relative) || relative == ".." ||
            relative.StartsWith(".." + Path.DirectorySeparatorChar, StringComparison.Ordinal)) return null;
        string[] segments = relative.Split(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
        int storageIndex = segments.Length > 0 && LumaToolKit.Core.Utilities.CategoryCatalog.IsProfileSegment(segments[0]) ? 3 : 2;
        if (segments.Length <= storageIndex + 1) return null;
        string leaf = segments[storageIndex];
        if (leaf.Equals("Installer", StringComparison.OrdinalIgnoreCase)) return ProgramType.Installer;
        if (leaf.Equals("Portable", StringComparison.OrdinalIgnoreCase)) return ProgramType.Portable;
        if (leaf.Equals("Package", StringComparison.OrdinalIgnoreCase)) return ProgramType.Package;
        return null;
    }

    private bool MatchesRequestedStorage(string path, ProgramType requestedType)
    {
        ProgramType? physical = StorageType(path);
        // Office packages may intentionally live in an Installer subfolder; a Portable binary
        // must never be treated as an installer or package merely because its name matches.
        return requestedType == ProgramType.System || physical is null || physical == requestedType ||
            (requestedType == ProgramType.Package && physical == ProgramType.Installer);
    }

    private string? ResolveVariantExecutablePath(AppVariant variant)
    {
        if (!string.IsNullOrWhiteSpace(variant.MainExecutable))
        {
            string? main = _paths.TryResolvePath(variant.MainExecutable);
            if (!string.IsNullOrWhiteSpace(main) && File.Exists(main) && MatchesRequestedStorage(main, variant.ParsedProgramType)) return main;
        }

        if (!string.IsNullOrWhiteSpace(variant.Path))
        {
            string? path = _paths.TryResolvePath(variant.Path);
            if (!string.IsNullOrWhiteSpace(path) && File.Exists(path) && MatchesRequestedStorage(path, variant.ParsedProgramType)) return path;
        }

        return null;
    }

    private void ApplyVariantMetadataForResolvedPath(InstallQueueItem item, string resolvedPath, ProgramType requestedType)
    {
        var matching = item.Entry.GetEffectiveVariants().Where(v => v.ParsedProgramType == requestedType).ToArray();
        AppVariant[] exact = matching.Where(v => PathsEqual(ResolveVariantExecutablePath(v), resolvedPath)).ToArray();
        AppVariant? match = exact.Length == 1 ? exact[0] : null;
        if (match is null && exact.Length == 0)
        {
            // Versioned executable/fallback alias: use metadata only when exactly one configured
            // variant of the requested type could own the file. Never borrow another type's flags.
            if (matching.Length == 1) match = matching[0];
        }

        item.ResolvedVariantProgramType = ProgramTypeHelper.ToKey(requestedType);
        item.ResolvedVariantArguments = match?.Arguments ?? string.Empty;
        item.ResolvedVariantSilentArguments = match?.SilentArguments ?? string.Empty;
        item.ResolvedVariantSupportsSilentInstall = match?.SupportsSilentInstall ?? false;
        item.ResolvedVariantRunAsAdmin = match?.RunAsAdmin ?? false;
    }

    private string ResolveWorkingDirectory(AppEntry entry, string resolvedExePath)
    {
        if (!string.IsNullOrWhiteSpace(entry.WorkingDirectory))
        {
            string? custom = _paths.TryResolvePath(entry.WorkingDirectory);
            if (custom is not null && Directory.Exists(custom))
            {
                return custom;
            }
        }

        return Path.GetDirectoryName(resolvedExePath) ?? _paths.BaseDirectory;
    }

    private void ClassifyOutcome(
        InstallQueueItem item,
        ProcessRunResult result,
        ref int succeeded,
        ref int failed,
        ref int skipped)
    {
        if (result.CancelledByUac || result.ExitCode is 1602 or 1223)
        {
            item.Status = InstallItemStatus.CancelledByUser;
            item.StatusMessage = result.CancelledByUac
                ? "Отменено пользователем (UAC)"
                : $"Установка отменена пользователем (код {result.ExitCode})";
            skipped++;
            _logger.Warn("InstallQueue", $"«{item.Entry.Name}»: {item.StatusMessage}");
            return;
        }

        if (!result.Started)
        {
            item.Status = InstallItemStatus.Failed;
            item.StatusMessage = string.IsNullOrWhiteSpace(result.ErrorMessage)
                ? "Не удалось запустить установщик"
                : $"Ошибка запуска: {result.ErrorMessage}";
            failed++;
            _logger.Error("InstallQueue", $"«{item.Entry.Name}»: {item.StatusMessage}");
            return;
        }

        if (result.ExitCode is null)
        {
            // Never falsely equate process delegation with verified installation success.
            item.Status = InstallItemStatus.LaunchedUnverified;
            item.StatusMessage = "Запущено (код завершения недоступен — проверьте установку вручную)";
            skipped++;
            _logger.Warn("InstallQueue", $"«{item.Entry.Name}»: {item.StatusMessage}");
            return;
        }

        if (result.ExitCode.Value == 0)
        {
            item.Status = InstallItemStatus.Succeeded;
            item.StatusMessage = $"Завершено успешно (код 0, {item.DurationSeconds:F1} с)";
            succeeded++;
            _logger.Info("InstallQueue", $"«{item.Entry.Name}»: {item.StatusMessage}");
            return;
        }

        if (result.ExitCode.Value is 3010 or 1641)
        {
            item.Status = InstallItemStatus.SucceededRebootRequired;
            item.StatusMessage = $"Установлено, требуется перезагрузка ПК (код {result.ExitCode.Value})";
            succeeded++;
            _logger.Info("InstallQueue", $"«{item.Entry.Name}»: {item.StatusMessage}");
            return;
        }

        item.Status = InstallItemStatus.Failed;
        item.StatusMessage = string.IsNullOrWhiteSpace(result.ErrorMessage)
            ? $"Завершено с ошибкой (код {result.ExitCode.Value})"
            : $"Ошибка (код {result.ExitCode.Value}): {result.ErrorMessage}";
        failed++;
        _logger.Error("InstallQueue", $"«{item.Entry.Name}»: {item.StatusMessage}");
    }

    private void RecordItemHistory(InstallQueueItem item, string mode)
    {
        string relPath = !string.IsNullOrWhiteSpace(item.ResolvedExecutablePath) && _paths.IsOnSameDrive(item.ResolvedExecutablePath)
            ? _paths.ToPortablePath(item.ResolvedExecutablePath).Path
            : (item.OverrideExecutableRelativePath ?? item.Entry.EffectiveExecutablePath);

        AppendHistoryRecord(new InstallHistoryRecord
        {
            Timestamp = DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss"),
            Profile = item.ProfileKey,
            AppId = item.Entry.Id,
            AppName = item.Entry.Name,
            ProgramType = item.Entry.ProgramType,
            Mode = mode,
            RelativePath = relPath,
            Arguments = item.AppliedArguments,
            Status = item.Status.ToString(),
            ExitCode = item.ExitCode,
            DurationSeconds = Math.Round(item.DurationSeconds, 1),
            Message = item.StatusMessage
        });
    }

    private void ReportProgress(
        IProgress<InstallQueueProgress>? progress,
        int completedOrCurrent,
        int total,
        int succeeded,
        int failed,
        int skipped,
        InstallQueueItem? activeItem,
        bool isRunning)
    {
        double pct = total > 0 ? Math.Clamp(completedOrCurrent * 100.0 / total, 0.0, 100.0) : 0.0;
        progress?.Report(new InstallQueueProgress(
            CurrentIndex: completedOrCurrent,
            TotalCount: total,
            SucceededCount: succeeded,
            FailedCount: failed,
            SkippedCount: skipped,
            Percent: pct,
            ActiveItem: activeItem,
            IsRunning: isRunning,
            StopRequested: _stopRequested));
    }
}
