using System.Runtime.CompilerServices;
using System.Text.RegularExpressions;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Documents;
using System.Windows.Data;

namespace LumaToolKit.Services;

/// <summary>
/// Runtime Russian/English UI localization for static WPF labels. Original Russian text is
/// retained per control, so switching language in Settings and back does not lose source text.
/// </summary>
public static class LocalizationService
{
    private sealed class OriginalValues
    {
        public Dictionary<DependencyProperty, string> Values { get; } = [];
        public Dictionary<DependencyProperty, string> Rendered { get; } = [];
    }

    private static readonly ConditionalWeakTable<DependencyObject, OriginalValues> OriginalText = new();
    private static readonly Dictionary<string, string> TranslationCache = new(StringComparer.Ordinal);
    private static readonly Dictionary<string, string> English = new(StringComparer.OrdinalIgnoreCase)
    {
        ["Установить PawnIO"] = "Install PawnIO",
        ["PawnIO 2.2.0 нужен для температур, напряжений и других аппаратных датчиков. Установка меняет Windows на этом ПК и требует прав администратора. Да — использовать официальный установщик рядом с LTK, если он имеется, иначе скачать. Нет — выбрать установщик с флешки или диска. Отмена — не устанавливать. В установщике оставьте официальную подписанную версию."] = "PawnIO 2.2.0 is required for temperatures, voltages and other hardware sensors. Installation changes Windows on this PC and requires administrator permission. Yes — use the official installer beside LTK if present, otherwise download it. No — select an installer from a USB drive or disk. Cancel — do not install. Keep the official signed edition in the installer.",
        ["Установщик PawnIO (PawnIO_setup.exe)"] = "PawnIO installer (PawnIO_setup.exe)",
        ["Подготовка PawnIO..."] = "Preparing PawnIO...",
        ["Подтвердите UAC и завершите установку PawnIO"] = "Confirm UAC and complete PawnIO setup",
        ["Установка PawnIO отменена"] = "PawnIO setup cancelled",
        ["Не удалось установить PawnIO. Проверьте цифровую подпись, доступ и результат установки."] = "PawnIO setup did not complete. Check the digital signature, permissions and setup result.",
        ["Установщик не совпадает с официальным PawnIO 2.2.0. Файл не запущен."] = "The installer does not match official PawnIO 2.2.0. The file was not executed.",
        ["Не удалось получить установщик. Выберите официальный файл с диска."] = "Unable to retrieve the installer. Select the official file from disk.",
        ["PawnIO требует перезагрузки Windows"] = "PawnIO requires a Windows restart",
        ["Обслуживание USB"] = "USB maintenance",
        ["Имя профиля"] = "Profile name",
        ["Описание профиля"] = "Profile description",
        ["Новый профиль"] = "New profile",
        ["Рекомендуемый"] = "Recommended",
        ["Применить выбранные"] = "Apply selected",
        ["Импорт JSON"] = "Import JSON",
        ["Экспорт JSON"] = "Export JSON",
        ["Удалить профиль"] = "Delete profile",
        ["Сохранить профиль"] = "Save profile",
        ["Профили Tweaker"] = "Tweaker profiles",
        ["Проверка целей и восстановление по локальным снимкам"] = "Review goals and restore local snapshots",
        ["Вернуть очередь"] = "Restore queue",
        ["Забыть сеанс"] = "Forget session",
        ["Сохранять части с SHA-256"] = "Keep resumable files with SHA-256",
        ["Обновить список"] = "Refresh list",
        ["Связать"] = "Link",
        ["Отвязать"] = "Unlink",
        ["К карточке"] = "View match",
        ["В очередь"] = "Add to queue",
        ["Издатель"] = "Publisher",
        ["Версия"] = "Version",
        ["Статус"] = "Status",
        ["Источник"] = "Source",
        ["Дата"] = "Date",
        ["Поиск по названию или издателю"] = "Search name or publisher",
        ["Проверить соответствие"] = "Review match",
        ["Установленные"] = "Installed apps",
        ["Программы Windows и локальные установщики"] = "Windows apps and local installers",
        ["Проверить обновления"] = "Check for updates",
        ["Скачать EXE"] = "Download EXE",
        ["Закрыть и применить"] = "Close and apply",
        ["Вернуть предыдущую версию"] = "Restore previous version",
        ["Проверять GitHub при запуске"] = "Check GitHub at startup",
        ["Обновление LTK"] = "LTK updates",
        ["Стабильные выпуски • GitHub / JohnBirlich / Luma-ToolKit"] = "Stable releases • GitHub / JohnBirlich / Luma-ToolKit",
        ["Только обновление"] = "Update only", ["Нет установщика"] = "No installer", ["Найден пакет обновления Office. Для установки нужен исходный установщик."] = "Office update package found. The original installer is required.",
        ["Требуется выбор файла"] = "File selection required", ["Выбрать файл"] = "Choose file",
        ["Свободно {0} из {1}"] = "Free {0} of {1}",
        ["Без метки"] = "No label",
        ["Проверка дисков ещё не выполнялась."] = "Drives have not been checked yet.",
        ["Windows Update: блокировать автообновления и службы"] = "Windows Update: block automatic updates and services",
        ["Может оставить систему без обновлений безопасности; Windows может восстановить службы"] = "May leave the system without security updates; Windows may restore services.",
        ["Отключить проверку целостности подписей драйверов (BCDEdit)"] = "Disable driver signature integrity checks (BCDEdit)",
        ["Сильно ослабляет защиту ядра; Secure Boot может блокировать; подписи приложений не отключает"] = "Significantly weakens kernel protection; Secure Boot may block it; application signatures remain enabled.",
        ["Тестовый режим подписи драйверов (не отключает все подписи)"] = "Driver test signing mode (not disabling all signatures)",
        ["Разрешает тестовые подписи; не отменяет проверку подписей приложений; Secure Boot может блокировать"] = "Allows test signatures; does not remove app signature checks; Secure Boot may block it.",
        ["Приложение Luma-ToolKit"] = "Luma-ToolKit application",
        ["Введите название (например Steam, Telegram, Rufus, 7zip), Winget ID (Valve.Steam) или GitHub repo (owner/repo)."] = "Enter a name (e.g. Steam, Telegram, Rufus, 7zip), Winget ID (Valve.Steam), or GitHub repo (owner/repo).",
        ["Win10Tweaker.cmd — интерактивный твикер с резервным копированием и откатом"] = "Win10Tweaker.cmd — interactive tweaker with backup and rollback",
        ["Отметьте программы профиля {0} и сформируйте последовательную очередь"] = "Select apps in profile {0} and build a sequential queue",
        ["Выбрано: программ {0} · браузеров {1}{2} (всего {3})"] = "Selected: apps {0} · browsers {1}{2} (total {3})",
        ["Резервная копия: нет"] = "Backup: none",
        ["Резервная копия: нет сохранённых записей"] = "Backup: no saved entries",
        ["Выключено"] = "Disabled",
        ["Включено"] = "Enabled",
        ["Не проверено"] = "Not checked",
        ["требует перезагрузку"] = "restart required",
        ["только вручную"] = "manual only",
        ["нет снимка для отката"] = "no rollback snapshot",
        ["Нативные твики: {0} из {1} активны (доступно для проверки: {2})."] = "Native tweaks: {0} of {1} active (available for checking: {2}).",
        ["Изменения применяются только по явному действию. Для отката используется резервная копия в Data/Tweaker/backup.json."] = "Changes apply only by explicit action. Rollback uses the backup in Data/Tweaker/backup.json.",
        ["Отключить службу Insider Service (wisvc)"] = "Disable Insider Service (wisvc)",
        ["Только если устройство не участвует в Windows Insider; может влиять на получение сборок"] = "Only if the device is not enrolled in Windows Insider; may affect build delivery.",
        ["Отключить службу Fax"] = "Disable Fax service",
        ["Отключай только если факс-модем/факс-службы не используются"] = "Only disable if fax modem or fax services are not used.",
        ["Отключить службу карт MapsBroker"] = "Disable MapsBroker offline maps service",
        ["Отключает синхронизацию офлайн-карт; влияет на приложения, использующие карты офлайн"] = "Disables offline map sync; affects apps using offline maps.",
        ["Отключить Delivery Optimization P2P service"] = "Disable Delivery Optimization P2P service",
        ["Служба DoSvc управляет оптимизацией доставки; выключение может менять загрузку обновлений"] = "DoSvc manages delivery optimization; disabling may change update downloads.",
        ["Приватность и рекомендации"] = "Privacy and recommendations",
        ["Реклама, советы, телеметрия, разрешения приложений"] = "Ads, tips, telemetry and app permissions.",
        ["Меню рабочего стола и Проводника"] = "Desktop and File Explorer menus.",
        ["Проводник и интерфейс"] = "File Explorer and interface",
        ["Проводник, панель задач, внешний вид, меню"] = "Explorer, taskbar, appearance and menus.",
        ["Игры и производительность"] = "Gaming and performance",
        ["Game Mode, Game DVR, визуальные эффекты, мышь"] = "Game Mode, Game DVR, visual effects and mouse.",
        ["Система, питание и службы"] = "System, power and services",
        ["Службы, питание, накопители, поиск"] = "Services, power, storage and search.",
        ["Сеть и задержка"] = "Network and latency",
        ["MMCSS и сетевые параметры (экспериментально, проверяйте сами)"] = "MMCSS and network settings (experimental; verify on your system).",
        ["Дополнительно: приватность и браузеры"] = "Advanced: privacy and browsers",
        ["Буфер обмена, AI, политики браузеров, метаданные"] = "Clipboard, AI, browser policies and metadata.",
        ["Дополнительно: производительность и UI"] = "Advanced: performance and UI",
        ["GPU/CPU scheduling, проводник, горячие клавиши, питание"] = "GPU/CPU scheduling, Explorer, hotkeys and power.",
        ["Дополнительно: службы"] = "Advanced: services",
        ["Отключение отдельных служб Windows/производителей"] = "Disabling individual Windows or vendor services.",
        ["Защита и восстановление (опасные)"] = "Protection and recovery (dangerous)",
        ["Defender, SmartScreen, UAC, восстановление, Windows Update, BCD"] = "Defender, SmartScreen, UAC, recovery, Windows Update and BCD.",
        ["План питания: высокая производительность"] = "High performance power plan",
        ["На ноутбуке увеличивает расход энергии; эффект на FPS зависит от системы"] = "Increases laptop energy usage; effect on FPS depends on the system.",
        ["Отключить гибернацию"] = "Disable hibernation",
        ["Удаляет hiberfil.sys; быстрый запуск также может перестать работать"] = "Removes hiberfil.sys; Fast Startup may also stop working.",
        ["Microsoft Defender: отключить защиту в реальном времени"] = "Microsoft Defender: disable real-time protection",
        ["Tamper Protection может блокировать настройку; проверяй фактический статус"] = "Tamper Protection may block the setting; verify actual status.",
        ["SmartScreen: отключить проверки Windows и Edge"] = "SmartScreen: disable Windows and Edge checks",
        ["Ослабляет защиту от скачанных вредоносных файлов и сайтов"] = "Weakens protection against downloaded malicious files and websites.",
        ["UAC: отключить контроль учётных записей"] = "UAC: disable User Account Control",
        ["Снижает защиту от несанкционированных изменений; требуется перезагрузка"] = "Reduces protection against unauthorized changes; restart required.",
        ["System Restore: отключить защиту и создание точек"] = "System Restore: disable protection and restore-point creation",
        ["Не удаляет уже созданные точки, но отключает System Restore; требуется перезагрузка"] = "Does not remove existing restore points but disables System Restore; restart required.",
        ["Windows Update: не перезагружать автоматически при входе пользователя"] = "Windows Update: no automatic restart with a signed-in user",
        ["Policy может игнорироваться отдельными версиями; Active Hours остаётся штатным способом"] = "Some versions may ignore this policy; Active Hours remains the built-in method.",
        ["Windows 11: отключить Widgets policy"] = "Windows 11: disable Widgets policy",
        ["Скрывает/ограничивает Widgets на поддерживаемых редакциях и сборках Windows 11"] = "Hides or limits Widgets on supported Windows 11 editions and builds.",
        ["Отключить экран блокировки policy"] = "Disable lock screen via policy",
        ["На части редакций Windows 10/11 policy может игнорироваться"] = "Some Windows 10/11 editions may ignore the policy.",
        ["Отключить dmwappushservice (WAP Push)"] = "Disable dmwappushservice (WAP Push)",
        ["Отключает WAP Push Routing; обычным домашним ПК обычно не нужен."] = "Disables WAP Push Routing; usually unnecessary for typical home PCs.",
        ["Отключить DPS (Diagnostic Policy Service)"] = "Disable DPS (Diagnostic Policy Service)",
        ["Уменьшает часть диагностических средств Windows; может усложнить автоматическое устранение неполадок."] = "Reduces some Windows diagnostics; may complicate automatic troubleshooting.",
        ["Отключить WdiServiceHost"] = "Disable WdiServiceHost",
        ["Останавливает хост диагностических служб Windows."] = "Stops the Windows Diagnostic Service Host.",
        ["Отключить WdiSystemHost"] = "Disable WdiSystemHost",
        ["Останавливает системный хост диагностики Windows."] = "Stops the Windows Diagnostic System Host.",
        ["Отключить PcaSvc (Program Compatibility Assistant)"] = "Disable PcaSvc (Program Compatibility Assistant)",
        ["Может мешать подсказкам/исправлениям совместимости старых программ."] = "May interfere with compatibility prompts or fixes for older apps.",
        ["Отключить PrintNotify"] = "Disable PrintNotify",
        ["Только уведомления принтера; печать обычно остаётся доступна."] = "Printer notifications only; printing usually remains available.",
        ["Отключить TabletInputService"] = "Disable TabletInputService",
        ["Может отключить экранную клавиатуру и рукописный ввод на сенсорных устройствах."] = "May disable the on-screen keyboard and handwriting on touch devices.",
        ["Отключить QWAVE"] = "Disable QWAVE",
        ["Может повлиять на QoS для потокового аудио/видео в сети."] = "May affect QoS for streaming audio and video over the network.",
        ["Отключить SharedAccess (Internet Connection Sharing)"] = "Disable SharedAccess (Internet Connection Sharing)",
        ["Отключает общий доступ к Интернету и связанные функции точки доступа Windows."] = "Disables Internet Connection Sharing and related Windows hotspot features.",
        ["Отключить SSDPSRV (SSDP Discovery)"] = "Disable SSDPSRV (SSDP Discovery)",
        ["Отключает обнаружение UPnP-устройств в локальной сети."] = "Disables discovery of UPnP devices on the local network.",
        ["Отключить upnphost (UPnP Device Host)"] = "Disable upnphost (UPnP Device Host)",
        ["Отключает управление UPnP-устройствами; может повлиять на обнаружение устройств."] = "Disables UPnP device management; may affect discovery.",
        ["Отключить Bluetooth Support Service"] = "Disable Bluetooth Support Service",
        ["Отключай только если Bluetooth-устройства не используются."] = "Only disable if Bluetooth devices are not used.",
        ["Отключить Bluetooth Audio Gateway"] = "Disable Bluetooth Audio Gateway",
        ["Может нарушить работу Bluetooth-гарнитур и hands-free аудио."] = "May disrupt Bluetooth headsets and hands-free audio.",
        ["Отключить XboxGipSvc"] = "Disable XboxGipSvc",
        ["Может нарушить поддержку контроллеров Xbox и игровых аксессуаров."] = "May disrupt Xbox controller and gaming accessory support.",
        ["Отключить NVIDIA Telemetry Container"] = "Disable NVIDIA Telemetry Container",
        ["NVIDIA only; отключение может повлиять на телеметрию/обновление драйвера."] = "NVIDIA only; may affect telemetry and driver updates.",
        ["Отключить Windows Error Reporting service"] = "Disable Windows Error Reporting service",
        ["Отключает отправку диагностических crash reports; сбор локальных данных может измениться."] = "Stops diagnostic crash reports; local data collection may change.",
        ["Отключить Windows Error Reporting через policy"] = "Disable Windows Error Reporting via policy",
        ["Останавливает отправку error reports по policy; локальные события могут сохраниться"] = "Stops error reports via policy; local events may remain.",
        ["Отключить Click to Do (Windows 11, если доступно)"] = "Disable Click to Do (Windows 11, if available)",
        ["Политика ИИ-функции Windows 11; действие зависит от редакции и сборки"] = "Windows 11 AI feature policy; behavior depends on edition and build.",
        ["Отключить сбор Edge usage data через policy"] = "Disable Edge usage data collection via policy",
        ["Политики Microsoft Edge; применяются при установленном Edge и перезапуске браузера"] = "Microsoft Edge policies; apply when Edge is installed and restarted.",
        ["Edge: отключить фоновые приложения и Startup Boost"] = "Edge: disable background apps and Startup Boost",
        ["Браузер может запускаться медленнее; политики применяются после перезапуска Edge"] = "Browser startup may slow down; policies apply after restart.",
        ["Chrome: отключить сбор usage statistics"] = "Chrome: disable usage statistics collection",
        ["Политика Google Chrome; если браузер установлен, применяется после его перезапуска"] = "Google Chrome policy; applies after browser restart if installed.",
        ["Firefox: отключить telemetry policy"] = "Firefox: disable telemetry policy",
        ["Политика Mozilla Firefox; применяется при установленном браузере"] = "Mozilla Firefox policy; applies if Firefox is installed.",
        ["Отключить сбор метаданных устройств и автопредложения ПО"] = "Disable device metadata collection and automatic software suggestions",
        ["Windows не будет загружать часть сведений и приложений производителя устройств"] = "Windows will not download some device manufacturer information and apps.",
        ["Отключить CPU Power Throttling"] = "Disable CPU Power Throttling",
        ["Повышает активность фоновых приложений и расход энергии; тепловое ограничение не меняет"] = "Increases background app activity and energy use; does not change thermal limits.",
        ["Аппаратное планирование GPU (HAGS)"] = "Hardware-accelerated GPU scheduling (HAGS)",
        ["Windows 10 2004+ и поддерживаемый GPU; требует перезагрузки, результаты зависят от драйвера"] = "Windows 10 2004+ and a supported GPU; restart required, results depend on drivers.",
        ["Отключить MPO (Multi-Plane Overlay)"] = "Disable MPO (Multi-Plane Overlay)",
        ["Диагностический обход мерцания/подёргивания на отдельных GPU; требует перезагрузки"] = "Diagnostic workaround for flickering or stuttering on some GPUs; restart required.",
        ["MMCSS: SystemResponsiveness = 0 (экспериментально)"] = "MMCSS: SystemResponsiveness = 0 (experimental)",
        ["Microsoft округляет значения ниже 10 до 20; возможный эффект может быть малым"] = "Microsoft rounds values below 10 to 20; possible effect may be small.",
        ["Показать значок NumLock при входе"] = "Show NumLock indicator at sign-in",
        ["Начальное состояние клавиатуры; фактический эффект зависит от настроек профиля и устройства"] = "Initial keyboard state; actual behavior depends on profile and device settings.",
        ["Отключить горячие клавиши специальных возможностей"] = "Disable accessibility hotkeys",
        ["Убирает всплывающие диалоги Sticky/Filter/Toggle Keys; доступность функций можно вернуть в Settings"] = "Removes Sticky/Filter/Toggle Keys pop-up dialogs; features can be restored in Settings.",
        ["Включить длинные пути Win32"] = "Enable Win32 long paths",
        ["Разрешает приложениям, поддерживающим long paths, открывать пути длиннее MAX_PATH"] = "Allows apps that support long paths to open paths longer than MAX_PATH.",
        ["Показать подробный фон входа в Windows"] = "Show detailed Windows sign-in background",
        ["Отключает размытие фонового изображения экрана входа; Windows 10/11"] = "Disables sign-in background image blur; Windows 10/11.",
        ["Edge: отключить предзагрузку страниц"] = "Edge: disable page preloading",
        ["Может экономить память/трафик, но ссылки открываются медленнее; перезапусти Edge"] = "May save memory or data, but links may load more slowly; restart Edge.",
        ["Chrome: отключить фоновые приложения"] = "Chrome: disable background apps",
        ["Chrome полностью завершается после закрытия окон; политика применяется после перезапуска"] = "Chrome exits completely when windows close; policy applies after restart.",
        ["Chrome: отключить предварительную загрузку страниц"] = "Chrome: disable page preloading",
        ["Экономит трафик/память; может замедлить переход по ссылкам; перезапусти Chrome"] = "Saves data or memory; may slow links; restart Chrome.",
        ["Отключить аналитику Edge Discover/Copilot"] = "Disable Edge Discover/Copilot analytics",
        ["Снижает сбор контекста страницы Edge; настройки policy зависят от версии браузера"] = "Reduces Edge page-context collection; policies depend on browser version.",
        ["Скрыть кнопку Chat на панели задач (Windows 10/11 build dependent)"] = "Hide Chat taskbar button (Windows 10/11, build dependent)",
        ["Отключает только элемент UI; параметры политики могут не поддерживаться некоторыми сборками"] = "Disables only the UI element; some builds may not support the policies.",
        ["Windows Update: не получать драйверы вместе с quality updates"] = "Windows Update: exclude drivers from quality updates",
        ["Обновления Windows остаются включены; драйверы нужно обновлять отдельно"] = "Windows updates remain enabled; drivers must be updated separately.",
        ["Отображает в Проводнике пустые слоты носителей; не меняет разделы и не выполняет монтаж."] = "Shows empty slots in Explorer; does not change partitions or mount media.",
        ["Открывает предыдущие окна Проводника при повторном входе в систему."] = "Reopens previous Explorer windows at the next sign-in.",
        ["Добавляет штатный значок на рабочий стол, не создавая и не удаляя пользовательские файлы."] = "Adds the built-in desktop icon without creating or removing user files.",
        ["Запрашивает отображение дополнительных параметров при системном сбое. Не предотвращает сбои; поддержка зависит от версии Windows."] = "Requests additional crash parameters. Does not prevent crashes; support depends on version.",
        ["Игровая запись Xbox Game Bar / Game DVR"] = "Xbox Game Bar / Game DVR recording",
        ["Выключает фоновую запись и захват клипов; саму Game Bar не удаляет"] = "Turns off background recording and clip capture; does not remove Game Bar.",
        ["Включить игровой режим Windows"] = "Enable Windows Game Mode",
        ["Штатный Game Mode; не обещает прирост FPS, проверяй на своей системе"] = "Built-in Game Mode; no guaranteed FPS improvement. Test on your system.",
        ["Отключить ускорение мыши"] = "Disable mouse acceleration",
        ["Делает перемещение указателя более предсказуемым; может не подойти всем"] = "Makes pointer movement more predictable; may not suit everyone.",
        ["Game Bar: отключить стартовые подсказки"] = "Game Bar: disable startup tips",
        ["Убирает приветственные подсказки Xbox Game Bar"] = "Removes Xbox Game Bar welcome tips.",
        ["Визуальные эффекты: профиль максимальной производительности"] = "Visual effects: best performance profile",
        ["Отключает часть анимаций и эффектов; внешний вид Windows станет проще"] = "Disables some animations and effects; Windows appearance becomes simpler.",
        ["Служба SysMain: отключить"] = "Disable SysMain service",
        ["Экспериментально; отключение SysMain не гарантирует ускорения"] = "Experimental; disabling SysMain does not guarantee a speedup.",
        ["Служба Windows Search: отключить индексирование"] = "Windows Search: disable indexing",
        ["Уменьшает индексирование, но ухудшает поиск в меню Пуск и Проводнике"] = "Reduces indexing but degrades Start and Explorer search.",
        ["DiagTrack: отключить службу телеметрии"] = "Disable DiagTrack telemetry service",
        ["Может ограничить часть диагностики Windows; не отключает обновления"] = "May limit some Windows diagnostics; does not disable updates.",
        ["Службы Xbox: отключить компоненты Xbox Live"] = "Xbox services: disable Xbox Live components",
        ["Может нарушить вход Xbox Live, синхронизацию сохранений и сетевые функции игр"] = "May disrupt Xbox Live sign-in, save synchronization and online game features.",
        ["Отключить быстрый запуск Windows"] = "Disable Windows Fast Startup",
        ["Может увеличить время загрузки; требует перезагрузки для полного эффекта"] = "May increase startup time; restart for full effect.",
        ["Сеть: отключить multimedia throttling"] = "Network: disable multimedia throttling",
        ["Экспериментальный MMCSS-параметр; сравни результаты до и после, ping может не измениться"] = "Experimental MMCSS setting; compare before and after, ping may not change.",
        ["Сеть: MMCSS SystemResponsiveness = 10"] = "Network: MMCSS SystemResponsiveness = 10",
        ["Меняет резерв CPU для мультимедийных задач; не является прямой настройкой ping"] = "Changes CPU reservation for multimedia tasks; not a direct ping setting.",
        ["Буфер обмена: отключить историю"] = "Clipboard: disable history",
        ["Отключает локальную историю скопированного; текущий буфер продолжит работать"] = "Disables local clipboard history; current clipboard remains functional.",
        ["Буфер обмена: отключить синхронизацию между устройствами"] = "Clipboard: disable cross-device sync",
        ["Не передаёт элементы буфера обмена через учётную запись Microsoft"] = "Does not transmit clipboard items through the Microsoft account.",
        ["Отключить подсказки Windows Feedback"] = "Disable Windows Feedback prompts",
        ["Убирает запросы на отправку отзывов; диагностические журналы не очищает"] = "Removes feedback prompts; does not clear diagnostic logs.",
        ["Отключить Windows Recall (Windows 11, если доступно)"] = "Disable Windows Recall (Windows 11, if available)",
        ["Политика Windows 11; не удаляет компонент и не затрагивает версии без Recall"] = "Windows 11 policy; does not remove the component or affect versions without Recall.",
        ["Тёмный режим Windows и приложений"] = "Dark mode for Windows and apps",
        ["Переключает штатные темы Windows; может потребоваться перезапуск приложений"] = "Switches built-in Windows themes; apps may need to restart.",
        ["Отключить анимацию сворачивания окон"] = "Disable window minimize animation",
        ["Не меняет драйверы, службы или параметры безопасности"] = "Does not change drivers, services or security settings.",
        ["Проводник: показывать скрытые файлы"] = "File Explorer: show hidden files",
        ["Показывает скрытые элементы; защищённые системные файлы не раскрывает"] = "Shows hidden items; protected system files remain hidden.",
        ["Проводник: скрыть недавние файлы и папки"] = "File Explorer: hide recent files and folders",
        ["Убирает недавнее из быстрого доступа; историю файлов не удаляет"] = "Removes recent items from Quick access without deleting history.",
        ["Отключить прозрачность интерфейса"] = "Disable interface transparency",
        ["Может немного снизить графические эффекты; меняет только оформление"] = "May reduce graphical effects slightly; changes appearance only.",
        ["Отключить анимацию панели задач"] = "Disable taskbar animations",
        ["Выключает анимацию значков и элементов панели задач"] = "Turns off animations of taskbar icons and elements.",
        ["Проводник: полный путь в заголовке окна"] = "File Explorer: full path in title bar",
        ["Показывает полный путь текущей папки в заголовке Проводника"] = "Shows the full path of the current folder in the Explorer title bar.",
        ["Отключить Aero Peek"] = "Disable Aero Peek",
        ["Отключает предпросмотр рабочего стола при наведении на кнопку «Свернуть все окна»"] = "Disables the desktop preview when hovering over Show desktop.",
        ["Отключить недавние документы в списках переходов"] = "Disable recent documents in jump lists",
        ["Не сохраняет недавно открытые документы в Jump Lists"] = "Prevents recent documents from being saved in jump lists.",
        ["Проводник: скрыть уведомления поставщиков синхронизации"] = "File Explorer: hide sync provider notifications",
        ["Скрывает OneDrive и другие информационные сообщения в Проводнике"] = "Hides OneDrive and other informational messages in Explorer.",
        ["Панель задач: скрыть поле поиска"] = "Taskbar: hide the search box",
        ["Скрывает поле поиска; поиск Windows остаётся доступен через Win+S"] = "Hides the search box; Win+S remains available.",
        ["Отключить Search Highlights"] = "Disable Search Highlights",
        ["Убирает тематические подсказки в поиске Windows; локальный поиск остаётся доступен"] = "Removes themed Windows Search suggestions; local search remains available.",
        ["Подробный статус входа и завершения работы"] = "Verbose sign-in and shutdown status",
        ["Показывает системные этапы; не ускоряет запуск"] = "Shows system stages; does not speed up startup.",
        ["Проводник Windows 11: компактный режим"] = "Windows 11 File Explorer: compact mode",
        ["Уменьшает интервалы между элементами Проводника; Windows 11"] = "Reduces spacing between Explorer items on Windows 11.",
        ["Windows 11: классическое контекстное меню Проводника"] = "Windows 11: classic File Explorer context menu",
        ["Возвращает расширенное меню правой кнопки; перезапусти Проводник"] = "Restores the expanded right-click menu; restart Explorer.",
        ["Отключить Snap Layouts при наведении на разворот"] = "Disable Snap Layouts on maximize hover",
        ["Меняет поведение привязки окон в Windows 11; остальные способы Snap остаются"] = "Changes Windows 11 snapping behavior; other snap methods remain.",
        ["Добавляет команду завершения задачи в контекстное меню панели задач; принудительное завершение может потерять несохранённую работу. Доступность зависит от сборки."] = "Adds End task to the taskbar context menu; force-ending may lose unsaved work. Availability depends on build.",
        ["Меняет расположение кнопок; может потребоваться повторный вход в систему."] = "Changes button placement; signing in again may be necessary.",
        ["Меняет только кнопку панели задач; сочетание Win+Tab остаётся доступным."] = "Changes only the taskbar button; Win+Tab remains available.",
        ["Отключает привязку окон Windows, а не только меню Snap Layouts. Может потребоваться повторный вход в систему."] = "Disables Windows window snapping, not just Snap Layouts. Signing in again may be necessary.",
        ["Реклама, подсказки и рекомендации Windows"] = "Windows ads, tips and recommendations",
        ["Отключает рекламный ID, персонализированные советы и часть предложений в меню Пуск"] = "Disables the advertising ID, personalized tips and some Start menu suggestions.",
        ["Раздача обновлений другим ПК"] = "Share updates with other PCs",
        ["Запрещает peer-to-peer раздачу обновлений; получение обновлений Windows остаётся включённым"] = "Disables peer-to-peer update sharing; updates remain enabled.",
        ["Фоновая работа приложений UWP"] = "Background UWP apps",
        ["Ограничивает фоновые приложения для текущего пользователя; уведомления отдельных приложений могут измениться"] = "Restricts background apps for the current user; some notifications may change.",
        ["Подсказки Bing в поиске Windows"] = "Bing suggestions in Windows Search",
        ["Убирает веб-предложения в поиске меню Пуск; локальный поиск остаётся доступен"] = "Removes web suggestions in Start search; local search remains available.",
        ["Отключить потребительские приложения Microsoft"] = "Disable Microsoft consumer apps",
        ["Уменьшает автоматические рекомендации и установку промо-приложений"] = "Reduces automatic recommendations and installation of promotional apps.",
        ["Панель задач: отключить «Новости и интересы»"] = "Taskbar: disable News and interests",
        ["Скрывает ленту Windows 10; применяется политикой для компьютера"] = "Hides the Windows 10 feed through computer policy.",
        ["Отключить советы Windows на экране блокировки"] = "Disable Windows lock screen tips",
        ["Выключает контент Spotlight-подсказок на экране блокировки"] = "Turns off Spotlight suggestions on the lock screen.",
        ["Минимальный уровень диагностических данных"] = "Minimum diagnostic data level",
        ["Задаёт минимальный поддерживаемый уровень; телеметрию полностью не отключает"] = "Sets the minimum supported level; does not fully disable telemetry.",
        ["Отключить синхронизацию журнала активности"] = "Disable activity history sync",
        ["Ограничивает публикацию и передачу активности между устройствами"] = "Limits publishing and sharing activities across devices.",
        ["Отключить всплывающие уведомления Windows"] = "Disable Windows pop-up notifications",
        ["Выключает системные toast-уведомления; может скрыть полезные оповещения приложений"] = "Turns off system toast notifications; may hide useful alerts.",
        ["Включить Контроль памяти (Storage Sense)"] = "Enable Storage Sense",
        ["Включает штатную функцию очистки; сроки удаления файлов можно настроить в Параметрах"] = "Enables built-in cleanup; removal schedules can be configured in Settings.",
        ["Ограничить доступ приложений к диагностике"] = "Restrict app access to diagnostics",
        ["Запрещает приложениям доступ к диагностическим данным текущего пользователя"] = "Prevents apps from accessing diagnostic data for the current user.",
        ["Запретить приложениям доступ к местоположению"] = "Restrict app access to location",
        ["Отключает геолокацию для приложений текущего пользователя; может повлиять на карты и погоду"] = "Disables current-user app location access; may affect maps and weather.",
        ["Отключить учёт запуска приложений в меню Пуск"] = "Disable Start app-launch tracking",
        ["Ограничивает персонализацию списка часто используемых приложений"] = "Limits personalization of frequently used apps.",
        ["Снизить частоту запросов обратной связи"] = "Reduce feedback requests",
        ["Ограничивает системные запросы Windows на отправку отзывов"] = "Limits Windows requests to submit feedback.",
        ["Windows 11: скрыть кнопку Copilot"] = "Windows 11: hide Copilot button",
        ["Доступно только на Windows 11; скрывает кнопку на панели задач"] = "Only available on Windows 11; hides the taskbar button.",
        ["Отключить советы и предложения Windows"] = "Disable Windows tips and suggestions",
        ["Убирает всплывающие советы в Settings и меню Пуск"] = "Removes pop-up suggestions in Settings and Start.",
        ["Проводник: показывать расширения файлов"] = "File Explorer: show file extensions",
        ["Например, будет видно .txt, .exe и .jpg"] = "For example, .txt, .exe and .jpg will be visible.",
        ["Проводник: открывать «Этот компьютер»"] = "File Explorer: open This PC",
        ["Вместо раздела быстрого доступа"] = "Instead of Quick access.",
        ["Ускорить открытие меню"] = "Open menus faster",
        ["MenuShowDelay: 400 → 20 мс"] = "MenuShowDelay: 400 → 20 ms.",
        ["Продвинутый (включает базовый)"] = "Advanced (includes Basic)",
        ["Нет карточки в apps.json"] = "No card in apps.json",
        ["Общие"] = "Shared",
        ["Интерактивно"] = "Interactive",
        ["Поиск программ (Ctrl+F)..."] = "Search apps (Ctrl+F)...",
        ["например: gaming, office"] = "e.g. gaming, office",
        ["Фильтр по тексту..."] = "Filter by text...",
        ["Новый профиль..."] = "New profile...",
        ["Оставьте пустым для поиска через GitHub / winget-pkgs"] = "Leave blank to search via GitHub / winget-pkgs",
        ["например pbatard/rufus"] = "e.g. pbatard/rufus",
        ["например Valve.Steam"] = "e.g. Valve.Steam",
        ["Только официальный установщик..."] = "Official installer only...",
        ["Фильтр по названию, профилю или статусу..."] = "Filter by name, profile or status...",
        ["Поиск по названию, ID или пути..."] = "Search by name, ID or path...",
        ["Поиск по названию, издателю или домену..."] = "Search by name, publisher or domain...",
        ["Название (Steam, Rufus, 7zip), Winget ID (Valve.Steam) или GitHub (owner/repo)..."] = "Name (Steam, Rufus, 7zip), Winget ID (Valve.Steam), or GitHub (owner/repo)...",
        ["Не указан"] = "Not specified",
        ["Есть портативная версия"] = "Portable available",
        ["Только установщик"] = "Installer only",
        ["Пользовательский файл (оффлайн)"] = "User-provided file (offline)",
        ["Официальный (прямой URL)"] = "Official (direct URL)",
        ["GitHub Releases (официальный)"] = "GitHub Releases (official)",
        ["Официальный сайт"] = "Official website",
        ["Альтернатива ({0})"] = "Alternative ({0})",
        ["Локальный файл"] = "Local file",
        ["Локальный файл не проверен"] = "Local file not checked",
        ["Не найден локальный файл"] = "Local file not found",
        ["Коммерческий пакет. Используйте собственный лицензионный дистрибутив в папке Package/."] = "Commercial suite. Use your own licensed distribution in the Package/ folder.",
        ["Пользовательский файл (OfficeProPlus.exe / пакет Office) — официальная авто-загрузка отсутствует. Поместите лицензионный дистрибутив вручную."] = "User-provided file (OfficeProPlus.exe / Office suite): official automatic download is unavailable. Add the licensed distribution manually.",
        ["Скачайте актуальный установщик с официального сайта stardesk.net."] = "Download the current installer from the official website stardesk.net.",
        ["Пользовательский файл (StarDesk.exe) — официальная авто-загрузка отсутствует. Поместите файл на флешку вручную."] = "User-provided file (StarDesk.exe): official automatic download is unavailable. Place the file on the USB drive manually.",
        ["Официальный клиент Steam."] = "Official Steam client.",
        ["Steam НЕ имеет официальной Portable-версии. Загружается официальный установщик SteamSetup.exe в Shared\\Other\\Steam\\Installer\\."] = "Steam has no official portable version. The official SteamSetup.exe installer is downloaded to Shared\\Other\\Steam\\Installer\\.",
        ["Поддерживает официальный тихий ключ NSIS: /S."] = "Supports the official NSIS unattended switch: /S.",
        ["Официальный дистрибутив Windows — установщик NSIS (ключ тихой установки /S). Размещается в Shared\\Network\\qBittorrent\\Installer\\."] = "Official Windows distribution is the NSIS installer (silent switch /S). Place it in Shared\\Network\\qBittorrent\\Installer\\.",
        ["Рекомендуется портативный ZIP-архив с GitHub Releases."] = "The portable ZIP archive from GitHub Releases is recommended.",
        ["Официальная Portable ZIP-сборка доступна на GitHub Releases (henrypp/memreduct). Распакуйте в Shared\\Utilities\\MemReduct\\Portable\\."] = "Official portable ZIP is available on GitHub Releases (henrypp/memreduct). Extract to Shared\\Utilities\\MemReduct\\Portable\\.",
        ["Доступна официальная Portable-версия для Windows x64."] = "An official portable Windows x64 version is available.",
        ["Официальная GPLv3 Portable ZIP-версия (tportable-x64.*.zip / td-portable) на GitHub Releases. Распакуйте Telegram.exe в Programs\\Communication\\Telegram\\Portable\\."] = "Official GPLv3 portable ZIP (tportable-x64.*.zip / td-portable) on GitHub Releases. Extract Telegram.exe to Programs\\Communication\\Telegram\\Portable\\.",
        ["Устанавливается только при ручном выборе пользователем."] = "Installed only when manually selected by the user.",
        ["Нет официальной Portable-версии — только установщик (Shared\\Browsers\\YandexBrowser\\Installer\\)."] = "No official portable version; installer only (Shared\\Browsers\\YandexBrowser\\Installer\\).",
        ["Полный автономный установщик поддерживает документированный ключ /S."] = "The full offline installer supports the documented /S switch.",
        ["Официальный постоянный редирект Mozilla (Windows 64-bit, ru). Поддерживает тихую установку /S."] = "Official permanent Mozilla redirect (Windows 64-bit, ru). Supports silent installation /S.",
        ["Официальный браузер DuckDuckGo для Windows."] = "Official DuckDuckGo browser for Windows.",
        ["Нет официальной Portable-версии — только официальный установщик Windows."] = "No official portable version; official Windows installer only.",
        ["Всегда проверяйте подпись/SHA-256 при загрузке с torproject.org."] = "Always verify the signature/SHA-256 when downloading from torproject.org.",
        ["Официальный самораспаковывающийся установщик Tor Browser создаёт автономную переносимую папку."] = "The official self-extracting Tor Browser installer creates a self-contained portable folder.",
        ["Автономные установщики также публикуются на GitHub brave/brave-browser."] = "Offline installers are also published on GitHub brave/brave-browser.",
        ["Нет официальной Portable-версии — только официальный установщик Windows (GitHub / winget-pkgs)."] = "No official portable version; official Windows installer only (GitHub / winget-pkgs).",
        ["Рекомендуется автономный установщик для офлайн-USB."] = "The offline installer is recommended for offline USB use.",
        ["Нет официальной Portable-версии — только официальный установщик Google Chrome x64."] = "No official portable version; official Google Chrome x64 installer only.",
        ["Встроен в Windows 10/11 и определяется автоматически как System."] = "Built into Windows 10/11 and automatically detected as System.",
        ["Встроенный системный браузер Windows 10/11 (System). Официальный пакет доступен в winget-pkgs при необходимости обновления."] = "Built-in Windows 10/11 browser (System). An official package is available in winget-pkgs when an update is needed.",
        ["Официальный тихий ключ установщика: /S. Без обхода лицензии."] = "Official installer silent switch: /S. No license circumvention.",
        ["Нет официальной Portable-версии — только установщик winrar-x64.exe (тихий ключ /S)."] = "No official portable version; winrar-x64.exe installer only (silent switch /S).",
        ["Официальные релизы на GitHub (setup-Happ.x64.exe) и happ.su."] = "Official releases on GitHub (setup-Happ.x64.exe) and happ.su.",
        ["Официальный установщик setup-Happ.x64.exe доступен на GitHub Releases (Happ-proxy/happ-desktop)."] = "Official setup-Happ.x64.exe installer is available on GitHub Releases (Happ-proxy/happ-desktop).",
        ["Распакуйте весь архив (включая install_all.bat и vcredist*.exe) в ../Runtimes/Visual-C-Runtimes-All-in-One-Jul-2025/."] = "Extract the entire archive, including install_all.bat and vcredist*.exe, to ../Runtimes/Visual-C-Runtimes-All-in-One-Jul-2025/.",
        ["Пользовательский скрипт install_all.bat (Microsoft Visual C++ Redistributable) — поместите в Runtimes\\VisualCpp\\ вручную."] = "User-provided install_all.bat script (Microsoft Visual C++ Redistributable); place it in Runtimes\\VisualCpp\\ manually.",
        ["Портативная версия (rufus-*p.exe)."] = "Portable version (rufus-*p.exe).",
        ["Официальный однофайловый Portable EXE доступен на GitHub Releases (pbatard/rufus)."] = "Official single-file portable EXE is available on GitHub Releases (pbatard/rufus).",
        ["Всегда проверяйте хэш SHA-256 перед запуском."] = "Always check the SHA-256 hash before running.",
        ["Однофайловая Portable-утилита. Скачивайте только с проверенного источника в Advanced\\Utilities\\TinyTask\\Portable\\."] = "Single-file portable utility. Download only from a trusted source to Advanced\\Utilities\\TinyTask\\Portable\\.",
        ["Документированные ключи Inno Setup: /VERYSILENT /NORESTART /MERGETASKS=!runcode."] = "Documented Inno Setup switches: /VERYSILENT /NORESTART /MERGETASKS=!runcode.",
        ["В каталоге настроен официальный User Setup x64 (VSCodeUserSetup-x64.exe, тихая установка Inno Setup). ZIP-версия также доступна на code.visualstudio.com."] = "The catalog uses official User Setup x64 (VSCodeUserSetup-x64.exe, Inno Setup silent installation). ZIP version is also available on code.visualstudio.com.",
        ["Скачивайте портативную или установочную сборку с adbappcontrol.com."] = "Download portable or installer builds from adbappcontrol.com.",
        ["Поддерживает переносимый режим в папке Advanced\\Utilities\\ADBAppControl\\Portable\\."] = "Supports portable mode in Advanced\\Utilities\\ADBAppControl\\Portable\\.",
        ["Распакуйте всю папку пакета целиком в Package/."] = "Extract the full package folder to Package/.",
        ["Комплектная папка (Package) с DLL и настройками: Advanced\\Utilities\\DDU\\Package\\Display Driver Uninstaller.exe."] = "Complete package folder with DLLs and settings: Advanced\\Utilities\\DDU\\Package\\Display Driver Uninstaller.exe.",
        ["Загружайте только с msi.com или guru3d.com — остерегайтесь фальшивых сайтов."] = "Download only from msi.com or guru3d.com; beware of fake sites.",
        ["Нет официальной Portable-версии — только установщик MSIAfterburnerSetup.exe (устанавливает драйвер мониторинга)."] = "No official portable version; MSIAfterburnerSetup.exe installer only (installs the monitoring driver).",
        ["Также развивается под новым названием System Informer."] = "Also developed under the new name System Informer.",
        ["Process Hacker официально переименован в System Informer (systeminformer.com). Авто-докачка с GitHub winsiderss/systeminformer."] = "Process Hacker was officially renamed System Informer (systeminformer.com). Automatic download from GitHub winsiderss/systeminformer.",
        ["Доступна официальная Portable executables сборка."] = "Official portable executables are available.",
        ["Официальная Portable ZIP-версия доступна на winscp.net; в winget-pkgs размещён официальный установщик."] = "Official portable ZIP is available on winscp.net; the official installer is also listed in winget-pkgs.",
        ["Официальные релизы на GitHub."] = "Official releases on GitHub.",
        ["Официальный Portable ZIP на GitHub Releases (Orbmu2k/nvidiaProfileInspector)."] = "Official portable ZIP on GitHub Releases (Orbmu2k/nvidiaProfileInspector).",
        ["Рекомендуется ZIP (Standard Edition) без установщика."] = "The ZIP (Standard Edition) without an installer is recommended.",
        ["Официальная Portable ZIP-версия на crystalmark.info; официальный установщик также в winget-pkgs."] = "Official portable ZIP on crystalmark.info; the official installer is also in winget-pkgs.",
        ["Коммерческое ПО. Используйте официальный триал или собственную лицензию."] = "Commercial software. Use the official trial or your own license.",
        ["Коммерческий пакет (RevoUninstallerPro Portable/Package). Требуется официальная лицензия."] = "Commercial package (RevoUninstallerPro Portable/Package). An official license is required.",
        ["Храните wincmd.ini и папку plugins рядом с TOTALCMD64.EXE в Package/."] = "Keep wincmd.ini and the plugins folder alongside TOTALCMD64.EXE in Package/.",
        ["Комплектная папка Package (TOTALCMD64.EXE + плагины/INI). Копируйте папку целиком."] = "Complete Package folder (TOTALCMD64.EXE + plugins/INI). Copy the entire folder.",
        ["Доступна официальная Portable-сборка на странице builds."] = "An official portable build is available on the builds page.",
        ["Официальная Portable ZIP-сборка доступна на странице загрузок ccleaner.com/speccy/builds."] = "Official portable ZIP is available at ccleaner.com/speccy/builds.",
        ["Компактный портативный EXE с цифровой подписью GRC."] = "Compact, digitally signed portable EXE from GRC.",
        ["Однофайловый Portable EXE от GRC (grc.com/validrive.htm). Скачайте вручную с официального сайта."] = "Single-file portable EXE from GRC (grc.com/validrive.htm). Download manually from the official site.",
        ["Эталонная утилита проверки флеш-памяти от редакции c't."] = "Reference flash-memory testing utility from c't magazine.",
        ["Однофайловый Portable EXE от c't / Heise. Скачайте вручную с официальной страницы."] = "Single-file portable EXE from c't / Heise. Download manually from the official page.",
        ["Графический тест стабильности видеокарты."] = "GPU stability graphics benchmark.",
        ["Нет Portable-версии — только официальный установщик Unigine_Heaven-4.0.exe."] = "No portable version; official Unigine_Heaven-4.0.exe installer only.",
        ["Запускается напрямую без обязательной установки (кнопка Not Now)."] = "Runs directly without mandatory installation (Not Now button).",
        ["Официальный EXE TechPowerUp GPU-Z работает в автономном Portable-режиме (без обязательной установки)."] = "Official TechPowerUp GPU-Z EXE runs in standalone portable mode (installation is optional).",
        ["Рекомендуется ZIP ENGLISH (portable) сборка."] = "The ZIP ENGLISH (portable) build is recommended.",
        ["Официальная Portable ZIP-версия доступна на cpuid.com; официальный установщик доступен в winget-pkgs."] = "Official portable ZIP is available on cpuid.com; the official installer is available in winget-pkgs.",
        ["Рекомендуется официальный Portable ZIP."] = "The official portable ZIP is recommended.",
        ["Официальная Portable ZIP-версия доступна на hwinfo.com; официальный установщик доступен в winget-pkgs."] = "Official portable ZIP is available on hwinfo.com; the official installer is available in winget-pkgs.",
        ["Официальная Portable-сборка доступна на странице builds."] = "An official portable build is available on the builds page.",
        ["Официальная Portable ZIP-версия доступна на ccleaner.com/recuva/builds."] = "Official portable ZIP is available at ccleaner.com/recuva/builds.",
        ["Доступен в разделе устаревших бенчмарков UL Benchmarks."] = "Available in the UL Benchmarks legacy benchmarks section.",
        ["Устаревший бенчмарк — только установщик 3DMark11-setup.exe (официальный архив UL Benchmarks)."] = "Legacy benchmark; 3DMark11-setup.exe installer only (official UL Benchmarks archive).",
        ["Скачивайте свежую сборку перед каждой проверкой ПК."] = "Download a fresh build before each PC scan.",
        ["Одноразовая автономная утилита Dr.Web CureIt! — всегда скачивайте свежую сборку перед проверкой с free.drweb.ru."] = "One-time standalone Dr.Web CureIt! utility. Always download a fresh build from free.drweb.ru before scanning.",
        ["Официальные установщики Windows x64."] = "Official Windows x64 installers.",
        ["Нет официальной Portable-версии — официальный установщик ObsidianSetup.exe доступен на GitHub Releases (obsidianmd/obsidian-releases)."] = "No official portable version; official ObsidianSetup.exe is available on GitHub Releases (obsidianmd/obsidian-releases).",
        ["Используйте ссылку show_all=1 для чистого ZIP/установщика без партнерских предложений."] = "Use the show_all=1 link for the clean ZIP/installer without partner offers.",
        ["Официальный установщик доступен на filezilla-project.org (избегайте рекламного спонсорского бандла — используйте страницу дополнительных опций загрузки)."] = "Official installer available at filezilla-project.org (avoid sponsored bundles; use the additional download options page).",
        ["Проверено по GitHub API (ramensoftware/windhawk) и winget-pkgs (RamenSoftware.Windhawk)."] = "Verified via GitHub API (ramensoftware/windhawk) and winget-pkgs (RamenSoftware.Windhawk).",
        ["Официальный установщик (поддерживает портативный режим при установке). Онлайн-загрузка с GitHub Releases и winget."] = "Official installer (supports portable mode during installation). Online download from GitHub Releases and winget.",
        ["Проверено в winget-pkgs: Oracle.VirtualBox."] = "Verified in winget-pkgs: Oracle.VirtualBox.",
        ["Установщик с драйверами ядра. Актуальная ссылка и SHA-256 загружаются из Microsoft winget-pkgs (Oracle.VirtualBox)."] = "Installer with kernel drivers. Current URL and SHA-256 are retrieved from Microsoft winget-pkgs (Oracle.VirtualBox).",
        ["Проверено в winget-pkgs: Victoria.Victoria."] = "Verified in winget-pkgs: Victoria.Victoria.",
        ["Портативная утилита (ZIP). Ссылка и SHA-256 берутся из Microsoft winget-pkgs (Victoria.Victoria) или вручную с hdd.by/victoria/."] = "Portable utility (ZIP). URL and SHA-256 are retrieved from Microsoft winget-pkgs (Victoria.Victoria), or download manually from hdd.by/victoria/.",
        ["Только официальная загрузка без обхода лицензий."] = "Official downloads only, no license circumvention.",
        ["Официальный дистрибутив FinalWire (пробная/лицензионная версия). Основной источник — winget-pkgs, резерв — aida64.com/downloads/latesta64xe."] = "Official FinalWire distribution (trial/licensed version). Primary source is winget-pkgs; fallback is aida64.com/downloads/latesta64xe.",
        ["Проверено в winget-pkgs: OCBase.OCCT.Personal."] = "Verified in winget-pkgs: OCBase.OCCT.Personal.",
        ["Портативный файл OCCT Personal. Актуальная ссылка и SHA-256 берутся из Microsoft winget-pkgs (OCBase.OCCT.Personal)."] = "Portable OCCT Personal file. Current URL and SHA-256 are retrieved from Microsoft winget-pkgs (OCBase.OCCT.Personal).",
        ["В winget-pkgs отсутствует."] = "Not available in winget-pkgs.",
        ["Коммерческое ПО Passcovery — скачайте официальную демо/лицензионную версию вручную с passcovery.com."] = "Commercial Passcovery software: manually download the official demo/licensed version from passcovery.com.",
        ["Проверено в winget-pkgs: Passcovery.PasscoverySuite."] = "Verified in winget-pkgs: Passcovery.PasscoverySuite.",
        ["Коммерческое ПО Passcovery (официальная демо/лицензионная версия). URL и SHA-256 берутся из winget-pkgs (Passcovery.PasscoverySuite)."] = "Commercial Passcovery software (official demo/licensed version). URL and SHA-256 are retrieved from winget-pkgs (Passcovery.PasscoverySuite).",
        ["Официальный сайт NetEase MuMu Player."] = "Official NetEase MuMu Player website.",
        ["Динамическая ссылка на mumuplayer.com — откройте официальный сайт для ручной загрузки установщика."] = "Dynamic link on mumuplayer.com; open the official website to download the installer manually.",
        ["Проверено по GitHub API: Flowseal/tg-ws-proxy."] = "Verified via GitHub API: Flowseal/tg-ws-proxy.",
        ["Портативный одиночный файл TgWsProxy_windows.exe из официального GitHub Releases (Flowseal/tg-ws-proxy)."] = "Single portable TgWsProxy_windows.exe file from official GitHub Releases (Flowseal/tg-ws-proxy).",
        ["Проверено по GitHub API и winget-pkgs."] = "Verified via GitHub API and winget-pkgs.",
        ["Онлайн-докачка с GitHub Releases (obsproject/obs-studio) и Microsoft winget-pkgs (OBSProject.OBSStudio)."] = "Online download from GitHub Releases (obsproject/obs-studio) and Microsoft winget-pkgs (OBSProject.OBSStudio).",
        ["Онлайн-докачка с GitHub Releases (HandBrake/HandBrake) и Microsoft winget-pkgs (HandBrake.HandBrake)."] = "Online download from GitHub Releases (HandBrake/HandBrake) and Microsoft winget-pkgs (HandBrake.HandBrake).",
        ["Проверено в winget-pkgs: Maxon.CinebenchR23."] = "Verified in winget-pkgs: Maxon.CinebenchR23.",
        ["Авто-докачка Cinebench R23 через Microsoft winget-pkgs (Maxon.CinebenchR23); новейшую версию можно скачать с maxon.net."] = "Automatic Cinebench R23 download via Microsoft winget-pkgs (Maxon.CinebenchR23); the latest version is available at maxon.net.",
        ["Все ({0})"] = "All ({0})",
        ["Ошибки ({0})"] = "Errors ({0})",
        ["Предупр. ({0})"] = "Warnings ({0})",
        ["{0} своб."] = "{0} free",
        ["В очередь ({0})"] = "Queue ({0})",
        ["Успешно: {0}"] = "Succeeded: {0}",
        ["Ошибок: {0}"] = "Errors: {0}",
        ["Пропущено: {0}"] = "Skipped: {0}",
        ["Общих (Shared): {0}"] = "Shared: {0}",
        ["Всего в apps.json: {0}"] = "Total in apps.json: {0}",
        ["Элементов: {0}"] = "Items: {0}",
        ["Отмечено: {0}"] = "Selected: {0}",
        ["Найдено Programs: {0}"] = "Programs folders found: {0}",
        ["Создано: +{0}"] = "Created: +{0}",
        ["Папки без запускаемых файлов ({0}):"] = "Folders without executables ({0}):",
        ["Рекомендуемые программы ({0})"] = "Recommended apps ({0})",
        ["Повторить ошибки ({0})"] = "Retry failures ({0})",
        ["Открыть оф. сайты ({0})"] = "Open official sites ({0})",
        ["Сравнение одинаковых размеров по SHA-256. Это может занять несколько минут."] = "Comparing files of equal size by SHA-256. This may take several minutes.",
        ["Чтение структуры и путей программ…"] = "Reading folder structure and app paths…",
        ["{0} | {1} файлов, {2} папок, {3} | Точные: {4}, найдены другим путём: {5}, требуют проверки: {6}"] = "{0} | {1} files, {2} folders, {3} | Exact: {4}, resolved at another path: {5}, require review: {6}",
        ["Пустые папки программ (не внутренние ресурсы)"] = "Empty application folders (not internal resources)",
        ["Отсутствующие ожидаемые папки"] = "Missing expected folders",
        ["Одноимённые папки в разных категориях (не доказательство дубля)"] = "Folders with the same name in different categories (not proof of a duplicate)",
        ["Групп одинаковых непустых файлов: {0}. Совпадение SHA-256 не означает, что программы взаимозаменяемы."] = "Groups of identical nonempty files: {0}. A matching SHA-256 does not make applications interchangeable.",
        ["Побайтовые дубли не проверялись. Для этого нажмите «Сравнить содержимое (SHA-256)»."] = "Byte-identical duplicates were not checked. Select “Compare content (SHA-256)” to check them.",
        [" | Проверка частичная: имеются пропуски."] = " | Partial scan: some paths were skipped.",
        ["Проверка остановлена. Повторите при необходимости."] = "Scan cancelled. Run it again if needed.",
        ["Показано: {0} из {1}"] = "Showing {0} of {1}",
        ["Путь в каталоге: {0}"] = "Catalog path: {0}",
        ["Фактический путь: {0}"] = "Actual path: {0}",
        ["Кандидатов: {0}. "] = "Candidates: {0}. ",
        ["Точное совпадение"] = "Exact match",
        ["Найдено другим путём"] = "Resolved at another path",
        ["Требует выбора"] = "Selection required",
        ["Вне Programs"] = "Outside Programs",
        ["Системная программа"] = "System app",
        ["Введите название профиля."] = "Enter a profile name.",
        ["Выберите файл приложения или укажите относительный путь"] = "Select an application or installer or specify a relative path",
        ["Проверка..."] = "Checking...",
        ["Изменить привязку файла?"] = "Change the file binding?",
        ["Портативная версия найдена"] = "Portable version found",
        ["Закрыть окно"] = "Close window",
        ["Свернуть окно"] = "Minimize window",
        ["Развернуть или восстановить окно"] = "Maximize or restore window",
        ["Диагностика USB"] = "USB diagnostics",
        ["Чтение каталога…"] = "Reading catalog…",
        ["Единая папка: "] = "Single folder: ",
        ["Категория: "] = "Category: ",
        ["Открыть копию"] = "Open copy",
        ["С USB"] = "From USB",
        ["Закрыть диалог"] = "Close dialog",
        ["Выбор версии"] = "Choose version",
        ["Версии установщика"] = "Installer versions",
        ["  — логические теги для общего каталога Programs"] = "  — logical tags for the shared Programs catalog",
        ["Диагностика и сопоставление USB"] = "USB diagnostics and matching",
        ["Сравнить содержимое (SHA-256)"] = "Compare content (SHA-256)",
        ["Сопоставление"] = "Matching",
        ["Список содержит реальные карточки и найденные папки. Кандидаты ограничены папкой программы и типом хранения; выбор требует проверки вручную."] = "The list includes real cards and discovered folders. Candidates are limited to the application's folder and storage type; selection requires manual verification.",
        ["Поиск:"] = "Search:",
        ["Поиск программы или пути"] = "Search app or path",
        ["Только проблемы"] = "Issues only",
        ["Результаты сопоставления"] = "Matching results",
        ["Кандидат на привязку"] = "Binding candidate",
        ["Совпадение имени или хеша не доказывает версию или назначение установщика. Файлы не переименовываются и не запускаются."] = "A matching filename or hash does not prove an installer's version or purpose. Files are not renamed or executed.",
        ["Привязать выбранный файл…"] = "Bind selected file…",
        ["Структура и дубли"] = "Structure and duplicates",
        ["Отчёт диагностики"] = "Diagnostics report",
        ["Свободно "] = "Free ",
        [" из "] = " of ",
        ["Выбрать браузер для установки"] = "Select browser for installation",
        ["Метка: "] = "Label: ",
        [" · ФС: "] = " · FS: ",
        [" · свободно "] = " · free ",
        ["Не удалось проверить всю папку Scripts. Список может быть неполным."] = "Could not inspect the entire Scripts folder. The list may be incomplete.",
        ["Издатель: "] = "Publisher: ",
        ["Изменения применяются только по вашему действию. Перед массовыми изменениями создайте точку восстановления. Исходные значения хранятся в Data/Tweaker/v2 отдельно для этого ПК и пользователя. Для системных действий могут требоваться права администратора."] = "Changes apply only when you choose to apply them. Create a restore point before bulk changes. Original values are stored in Data/Tweaker/v2 separately for this PC and user. System actions may require administrator privileges.",
        ["Резервный режим запускает только встроенный шаблон. Развёртывание в Scripts/ не перезаписывает существующие файлы."] = "Fallback mode runs only the bundled template. Deployment to Scripts/ does not overwrite existing files.",
        ["Скрипт: "] = "Script: ",
        ["Путь к копии в Scripts/"] = "Path to copy in Scripts/",
        ["Относительный путь (внутри набора): "] = "Relative path (within the set): ",
        ["Запустить встроенный"] = "Run bundled script",
        ["Каталог: "] = "Catalog: ",
        [" · Файлов: "] = " · Files: ",
        [" · Размер: "] = " · Size: ",
        ["Локальный комплект копируется во временную папку без проверки эталонных хешей. Запускайте только доверенные файлы."] = "The local set is copied to a temporary folder without reference-hash checks. Run only trusted files.",
        ["Пакет"] = "Package",
        ["Общий"] = "Shared",
        ["Базовый"] = "Basic",
        ["Продвинутый"] = "Advanced",
        ["Тихо"] = "Silent",
        ["Админ"] = "Admin",
        ["100 мс · ЦП / ОЗУ"] = "100 ms · CPU / RAM",
        ["ОЗУ 100 мс · ЦП / ГП 1 с"] = "RAM 100 ms · CPU / GPU 1 s",
        ["История нагрузки"] = "Usage history",
        ["ЦП, Вт"] = "CPU, W",
        ["ГП, Вт"] = "GPU, W",
        ["ЦП, В"] = "CPU, V",
        ["ГП, В"] = "GPU, V",
        ["Аппаратные датчики"] = "Hardware sensors",
        ["Датчики выключены"] = "Sensors off",
        ["Датчики активны"] = "Sensors active",
        ["Датчики недоступны"] = "Sensors unavailable",
        ["Processor Utility за секунду, до 100%. Интервалы замера могут отличаться от Диспетчера задач."] = "Processor Utility over one second, capped at 100%. Sampling windows may differ from Task Manager.",
        ["Ожидание второй пробы"] = "Waiting for a second sample",
        ["Windows не вернула Processor Utility."] = "Windows did not report Processor Utility.",
        ["Частота по счётчику Windows Processor Frequency"] = "Windows Processor Frequency counter",
        ["Windows не вернула частоту процессора."] = "Windows did not report CPU frequency.",
        ["Самый загруженный движок выбранного GPU"] = "Busiest engine on the selected GPU",
        ["Windows не вернула загрузку для этого GPU. Другие адаптеры исключены."] = "Windows did not report load for this GPU. Other adapters are excluded.",
        ["Занятый объём недоступен. После дроби указан объём выделенной памяти по DXGI."] = "Usage unavailable. The value after the slash is dedicated capacity reported by DXGI.",
        ["Нет однозначного показания этого датчика."] = "No unique valid reading for this sensor.",
        ["Напряжение ядра по данным LibreHardwareMonitor. На Intel это оценка по регистру процессора."] = "Core voltage reported by LibreHardwareMonitor. On Intel this can be an estimate from a processor register.",
        ["Нужны два замера на тех же активных сетевых интерфейсах."] = "Two samples from the same active network interfaces are required.",
        ["Физическая память Windows. Занято = всего − доступно."] = "Windows physical memory. Used = total − available.",
        ["Windows не вернула данные физической памяти."] = "Windows did not report physical memory.",
        ["Нет доступных томов с известным размером."] = "No accessible volumes with a known capacity.",
        ["Нет доступа к PawnIO"] = "Access to PawnIO denied",
        ["Чипсет не распознан по PCI ID."] = "Chipset not recognized from PCI IDs.",
        ["Чипсет определён по PCI ID контроллера LPC."] = "Chipset identified by the LPC controller PCI ID.",
        ["LTK не отслеживает кадры отдельных приложений."] = "LTK does not track frames presented by individual applications.",
        ["PawnIO не установлен"] = "PawnIO is not installed",
        ["Остановить датчики"] = "Stop sensors",
        ["Чтение датчиков..."] = "Reading sensors...",
        ["Для аппаратных датчиков нужен установленный официальный PawnIO (https://pawnio.eu/). LTK не устанавливает драйвер автоматически. После установки перезапустите LTK."] = "Hardware sensors require the official PawnIO driver (https://pawnio.eu/). LTK does not install it automatically. Restart LTK after installing.",
        ["Запуск LTK.Sensors отменён"] = "LTK.Sensors launch cancelled",
        ["Занято"] = "Used",
        ["Температура"] = "Temperature",
        ["Чипсет"] = "Chipset",
        ["Частота"] = "Clock",
        ["Вентилятор"] = "Fan",
        ["Накопители"] = "Storage",
        ["Питание"] = "Power",
        ["Напряжение"] = "Voltage",
        ["— : Нет данных"] = "— : No data",
        ["Нагрузка"] = "Usage",
        ["Нагрузка и температура не измеряются"] = "Usage and temperature not measured",
        ["Датчики ГП недоступны"] = "GPU sensors unavailable",
        ["Материнская плата"] = "Motherboard",
        ["Версия BIOS"] = "BIOS version",
        ["Процессов"] = "Processes",
        ["Суммарно по активным интерфейсам"] = "Total across active interfaces",
        ["Получение"] = "Receive",
        ["Отправка"] = "Send",
        ["ЦП"] = "CPU",
        ["ГП"] = "GPU",
        ["ОЗУ"] = "RAM",
        ["Несколько версий"] = "Multiple versions",
        ["Обнаружены файлы с совпадающим названием и разными версиями. Выберите нужный файл вручную."] = "Files with matching names and different version hints were found. Choose the file manually.",
        ["Выбрать версию / файл"] = "Choose version / file",
        ["Привязать выбранный файл"] = "Bind selected file",
        ["Выберите другую версию или файл в этой же папке."] = "Choose a different version or file in this folder.",
        ["Выберите файл вручную."] = "Choose the file manually.",
        ["Изменение не требуется или недоступно в этом режиме."] = "No change is required or available in this mode.",
        ["В папке есть другие файлы того же формата. Выберите нужную версию вручную."] = "Other files of the same format are present in this folder. Choose the required version manually.",
        ["Пустые папки программ (не подтверждение ошибки)"] = "Empty application folders (not proof of an error)",
        ["Пустые Installer / Portable / Package"] = "Empty Installer / Portable / Package folders",
        ["Недостающие стандартные папки"] = "Missing standard folders",
        ["Одинаковые имена в разных категориях (не доказательство дубля)"] = "Identical names in different categories (not proof of duplication)",
        ["Пропуски и ошибки чтения"] = "Skipped paths and read errors",
        ["Проверка остановлена. Данные не изменялись."] = "Scan cancelled. No data was changed.",
        ["Ошибка диагностики: "] = "Diagnostics error: ",
        ["Фильтр по названию, категории или типу (Portable/Installer/Package)..."] = "Filter by name, category or type (Portable/Installer/Package)...",
        ["Портативная найдена"] = "Portable found",
        ["ОБЗОР"] = "OVERVIEW",
        ["Состояние компьютера"] = "System dashboard",
        ["Модель"] = "Model",
        ["Ядра / потоки"] = "Cores / threads",
        ["Загрузка"] = "Usage",
        ["Выделенная видеопамять"] = "Dedicated VRAM",
        ["Всего / доступно"] = "Total / available",
        ["Тип памяти"] = "Memory type",
        ["Версия Windows"] = "Windows version",
        ["Накопитель"] = "Storage",
        ["Системный том"] = "System volume",
        ["Свободно / всего"] = "Free / total",
        ["Твики"] = "Tweaks",
        ["Всего твиков"] = "Total tweaks",
        ["Активно / проверено"] = "Active / checked",
        ["Массовый профиль"] = "Bulk profile",
        ["Защита и восстановление"] = "Protection and recovery",
        ["Все системные твики Luma-ToolKit в одном месте: ручной выбор, резервная копия и откат."] = "All Luma-ToolKit system tweaks in one place: individual selection, backup and rollback.",
        ["Настройки приватности и интерфейса. Массовый профиль включает только заранее отобранные совместимые действия."] = "Privacy and interface preferences. The bulk profile includes only preselected compatible actions.",
        ["Системные параметры видны всегда. Изменения, влияющие на безопасность или восстановление, применяются отдельно и не входят в массовый профиль."] = "System settings are always visible. Changes affecting protection or recovery are individual and excluded from the bulk profile.",
        ["Изменения защиты Windows и загрузки могут снизить безопасность или стабильность. Перед использованием создайте точку восстановления; в отдельных случаях понадобится ручное восстановление."] = "Changes to Windows protection and startup can reduce security or stability. Create a restore point first; manual recovery may be necessary.",
        ["Файлы из папки Scripts/ активного накопителя. Встроенные диагностические скрипты копируются только по вашему запросу."] = "Files in the selected drive's Scripts/ folder. Bundled diagnostic scripts are copied only on request.",
        ["Добавить диагностику"] = "Add diagnostics",
        ["Windows 11: пункт «Завершить задачу»"] = "Windows 11: taskbar End task",
        ["Windows 11: выравнивание панели задач влево"] = "Windows 11: left-align taskbar",
        ["Скрыть кнопку «Представление задач»"] = "Hide Task View button",
        ["Отключить привязку окон"] = "Disable window snapping",
        ["Показывать пустые съёмные диски"] = "Show empty removable drives",
        ["Восстанавливать окна Проводника при входе"] = "Restore Explorer windows at sign-in",
        ["Показать значок «Этот компьютер»"] = "Show This PC desktop icon",
        ["Подробности системного сбоя"] = "Show system crash details",
        ["Обзор и USB"] = "Overview & USB",
        ["ПРИЛОЖЕНИЯ"] = "APPLICATIONS",
        ["Категории программ"] = "App categories",
        ["Каталог программ"] = "Applications",
        ["Браузеры и поиск"] = "Browsers & Search",
        ["Скрипты"] = "Scripts",
        ["Центр установки"] = "Install Center",
        ["Очередь установки"] = "Install Queue",
        ["История установок"] = "Install History",
        ["УПРАВЛЕНИЕ"] = "MANAGEMENT",
        ["Источники"] = "Sources",
        ["Управление каталогом"] = "Manage Catalog",
        ["Сканировать USB"] = "Scan USB",
        ["Как добавить программы"] = "How to Add Apps",
        ["СИСТЕМА"] = "SYSTEM",
        ["Проверить диски"] = "Check Drives",
        ["Логи"] = "Logs",
        ["Настройки"] = "Settings",
        ["Свернуть"] = "Minimize",
        ["Развернуть / Восстановить"] = "Maximize / Restore",
        ["Закрыть"] = "Close",
        ["Свернуть в системный трей"] = "Minimize to system tray",
        ["Очистить поиск (Esc)"] = "Clear search (Esc)",
        ["Обновить статусы и USB (F5)"] = "Refresh status and USB (F5)",
        ["Добавить новую программу (Ctrl+N)"] = "Add a new app (Ctrl+N)",
        ["Добавить"] = "Add",
        ["Скрыть"] = "Hide",
        ["Отмена"] = "Cancel",
        ["Сохранить"] = "Save",
        ["Понятно"] = "OK",
        ["Назад"] = "Back",
        ["Далее"] = "Next",
        ["Закрыть (Esc)"] = "Close (Esc)",
        ["Портативные настройки (Data/Settings.json)"] = "Portable settings (Data/Settings.json)",
        ["Внешний вид"] = "Appearance",
        ["Тема оформления"] = "Theme",
        ["Тема применяется после сохранения настроек."] = "The theme is applied after saving settings.",
        ["Профиль и каталог"] = "Profile and catalog",
        ["Фильтр профиля по умолчанию:"] = "Default profile filter:",
        ["Вид по умолчанию:"] = "Default view:",
        ["Все"] = "All",
        ["Карточки"] = "Cards",
        ["Список"] = "List",
        ["Показывать программы с отсутствующими файлами"] = "Show apps whose files are missing",
        ["Запрашивать подтверждение перед удалением карточки"] = "Confirm before removing an app card",
        ["Установка и источники"] = "Installation and sources",
        ["Предпочитать тихую установку (только для проверенных ключей)"] = "Prefer silent install (verified switches only)",
        ["Разрешить альтернативные источники (SoftPortal, по запросу)"] = "Allow alternative sources (SoftPortal, on request)",
        ["Системный трей и мониторинг USB"] = "System tray and USB monitoring",
        ["Сворачивать в трей при минимизации окна"] = "Minimize to tray when minimizing the window",
        ["Сворачивать в трей вместо закрытия"] = "Minimize to tray instead of closing",
        ["Сворачивать в трей после запуска программы"] = "Minimize to tray after launching an app",
        ["Показывать уведомление трея"] = "Show tray notifications",
        ["Интервал проверки USB (3–120 сек)"] = "USB check interval (3–120 sec)",
        ["Хранение логов (1–90 дней)"] = "Log retention (1–90 days)",
        ["Относительные папки на USB (от корня флешки)"] = "Relative USB folders (from drive root)",
        ["Папка программ"] = "Programs folder",
        ["Папка Runtimes"] = "Runtimes folder",
        ["Подпапка Visual C++ Runtimes"] = "Visual C++ Runtimes subfolder",
        ["Папка скриптов"] = "Scripts folder",
        ["Быстрый доступ к файлам конфигурации"] = "Configuration shortcuts",
        ["Папка лаунчера"] = "Launcher folder",
        ["Создать папки USB"] = "Create USB folders",
        ["Сбросить по умолчанию"] = "Reset to defaults",
        ["Восстановлены параметры по умолчанию. Нажмите «Сохранить» для применения."] = "Defaults restored. Click Save to apply.",
        ["Программы по текущему фильтру не найдены"] = "No apps match the current filters",
        ["Измените фильтр, поисковый запрос или профиль, либо добавьте программу."] = "Change the filters, search, or profile, or add an app.",
        ["+ Добавить программу"] = "+ Add app",
        ["Сканировать Programs/"] = "Scan Programs/",
        ["Все типы"] = "All types",
        ["Доступно"] = "Available",
        ["Отсутствуют"] = "Missing",
        ["Системная"] = "System",
        ["Установщик"] = "Installer",
        ["Портативная"] = "Portable",
        ["Браузеры"] = "Browsers",
        ["Сеть"] = "Network",
        ["Связь"] = "Communication",
        ["Удалённый доступ"] = "Remote Access",
        ["Передача файлов"] = "File Transfer",
        ["P2P / Торренты"] = "P2P / Torrents",
        ["Сетевая диагностика"] = "Network Diagnostics",
        ["Системные утилиты"] = "Utilities",
        ["Системные инструменты"] = "System Tools",
        ["Управление ПО"] = "Software Management",
        ["Загрузка / USB"] = "Boot / USB",
        ["Драйверы / DDU"] = "Drivers / DDU",
        ["Оборудование"] = "Hardware",
        ["Диагностика"] = "Diagnostics",
        ["Бенчмарки"] = "Benchmarks",
        ["Диски / накопители"] = "Drives / Storage",
        ["Восстановление"] = "Recovery",
        ["Безопасность"] = "Security",
        ["Восстановление паролей"] = "Password Recovery",
        ["Разработка"] = "Development",
        ["Android-инструменты"] = "Android Tools",
        ["Виртуализация"] = "Virtualization",
        ["Научное ПО"] = "Scientific Software",
        ["Мультимедиа"] = "Multimedia",
        ["Аудио-производство"] = "Audio Production",
        ["Кодеки"] = "Codecs",
        ["Офис / продуктивность"] = "Office / Productivity",
        ["Документы / PDF"] = "Documents / PDF",
        ["Архиваторы"] = "Archivers",
        ["Файлы / менеджеры"] = "File Managers",
        ["Образы дисков"] = "Disk Images",
        ["Игры"] = "Gaming",
        ["Эмуляторы"] = "Emulators",
        ["Персонализация"] = "Personalization",
        ["Автоматизация"] = "Automation",
        ["Контроллеры"] = "Controllers",
        ["Дизайн"] = "Design",
        ["ИИ"] = "AI",
        ["Другое"] = "Other",
        ["Имя"] = "Name",
        ["Название"] = "Name",
        ["Описание"] = "Description",
        ["Категория"] = "Category",
        ["Тип программы"] = "Program type",
        ["Обзор..."] = "Browse...",
        ["Поиск"] = "Search",
        ["Очистить"] = "Clear",
        ["Обновить"] = "Refresh",
        ["Открыть папку"] = "Open folder",
        ["Запустить"] = "Launch",
        ["Установить"] = "Install",
        ["Удалить"] = "Remove",
        ["Проверка и выбор диска с Programs/"] = "Find and select a drive with Programs/",
        ["Использовать"] = "Use this drive",
        ["Активно"] = "Active",
        ["Найдена Programs"] = "Programs found",
        ["Накопитель недоступен"] = "Drive unavailable",
        ["Выберите накопитель"] = "Select a drive",
        ["Папка найдена — укажите основной файл или поместите файлы в Installer/Portable/Package"] = "Folder found — choose a primary file or place files in Installer/Portable/Package",
        ["Восстановить тему"] = "Restore theme",
        ["Все программы"] = "All apps",
        ["Накопитель и папка Programs"] = "Storage drive and Programs folder",
        ["Выберите диск, содержимое которого использовать в каталоге. Изменение применяется после сохранения."] = "Choose the drive whose contents should be used by the catalog. The change applies after saving.",
        ["Язык интерфейса"] = "Interface language",
        ["Русский (Russian)"] = "Русский (Russian)",
        ["Сохранённые параметры"] = "Saved settings",
        ["Загрузка каталога выбранного диска…"] = "Loading the selected drive catalog…",
        ["Программа продолжит отвечать; чтение файлов выполняется в фоне."] = "The app remains responsive while files are read in the background.",
        ["Настройки сохранены в Data/Settings.json."] = "Settings saved to Data/Settings.json.",
        ["Не удалось записать Data/Settings.json (возможно, диск только для чтения)."] = "Could not write Data/Settings.json (the drive may be read-only).",
        ["Portable-папки скопированы на рабочий стол"] = "Portable folder copied to the Desktop",
        ["Выбранные Portable-программы устанавливаются копированием всей папки Portable в папку с названием приложения на рабочем столе."] = "Selected Portable apps are installed by copying the entire Portable folder to an app-named folder on the Desktop.",
        ["Все настройки хранятся строго рядом с Luma-ToolKit.exe на USB. Реестр Windows и AppData не используются."] = "All settings are stored beside Luma-ToolKit.exe on the USB drive. The Windows registry and AppData are not used.",
        ["Luma Dark (фиолетовый)"] = "Luma Dark (purple)",
        ["Midnight (синий)"] = "Midnight (blue)",
        ["Ocean (бирюзовый)"] = "Ocean (teal)",
        ["Forest (зелёный)"] = "Forest (green)",
        ["Rose (розовый)"] = "Rose (pink)",
        ["macOS Liquid Glass (светлая)"] = "macOS Liquid Glass (Light)",
        ["macOS Liquid Glass (системная)"] = "macOS Liquid Glass (System)",
        ["macOS Liquid Glass (тёмная)"] = "macOS Liquid Glass (Dark)",
        ["Cherry (вишнёвая)"] = "Cherry",
        ["Браузеры и поисковые системы"] = "Browsers and search engines",
        ["Обзор и состояние USB"] = "Overview and USB status",
        ["Центр установки программ"] = "Application install center",
        ["Источники загрузки и проверка"] = "Download sources and verification",
        ["Управление каталогом apps.json"] = "Manage apps.json catalog",
        ["Обновлено"] = "Updated",
        ["Папка не найдена"] = "Folder not found",
        ["Настройки Luma-ToolKit"] = "Luma-ToolKit Settings",
        ["Портативный лаунчер и менеджер установки"] = "Portable launcher and installation manager",
        ["УСТАНОВКА"] = "INSTALLATION",
        ["Развернуть"] = "Expand",
        ["Advanced (включает Basic)"] = "Advanced (includes Basic)",
        ["Автоматическая проверка всех дисков и автосоздание файлов/подпапок Programs на USB отключены. Проверка, исправление и создание структуры доступны только по явному действию пользователя."] = "Automatic drive checks and creation of Programs files/subfolders on USB are disabled. Auditing, repair, and structure creation are available only when explicitly requested.",
        ["Профиль: {0}"] = "Profile: {0}",
        ["Каталог приложений"] = "Applications catalog",
        ["Выбрать все"] = "Select all",
        ["Снять выбор"] = "Clear selection",
        ["Отметить все"] = "Select all",
        ["Только с файлами"] = "Files available only",
        ["Рекомендуемые профиля"] = "Profile recommendations",
        ["Сформировать очередь"] = "Build queue",
        ["Докачать выбранные"] = "Download selected missing apps",
        ["Добавить выбранные браузеры ({0})"] = "Add selected browsers ({0})",
        ["Включить Visual C++ Runtimes (install_all.bat)"] = "Include Visual C++ Runtimes (install_all.bat)",
        ["Тихая установка (только с проверенными ключами)"] = "Silent install (verified switches only)",
        ["Докачивать отсутствующие с оф. сайтов (при ошибке — пропуск)"] = "Download missing apps from official sites (skip on error)",
        ["Открыть папку программы"] = "Open app folder",
        ["Папка"] = "Folder",
        ["Реком."] = "Recommended",
        ["Требует прав администратора"] = "Requires administrator privileges",
        ["Нажатие создаст очередь без немедленного запуска. Перед установкой потребуется отдельное подтверждение."] = "This builds the queue without starting it. A separate confirmation is required before installation.",
        ["Перейти к очереди ({0})"] = "Open queue ({0})",
        ["Докачать недостающие"] = "Download missing",
        ["История установок пока пуста"] = "Installation history is empty",
        ["Очередь установки пуста"] = "The installation queue is empty",
        ["Запустить очередь"] = "Start queue",
        ["Остановить после текущего"] = "Stop after current item",
        ["Очистить очередь"] = "Clear queue",
        ["Повторить ошибки"] = "Retry failed items",
        ["Удалить из очереди"] = "Remove from queue",
        ["Убрать завершённые"] = "Remove completed",
        ["Настройки профиля"] = "Profile settings",
        ["Профили"] = "Profiles",
        ["Вверх"] = "Move up",
        ["Вниз"] = "Move down",
        ["Профиль"] = "Profile",
        ["Сканирование папки Programs/"] = "Scan Programs/ folder",
        ["Сканировать снова"] = "Scan again",
        ["Новых незарегистрированных программ в Programs не обнаружено."] = "No new unregistered apps found in Programs.",
        ["Пассивное сканирование папки Programs/"] = "Passive scan of Programs/ folder",
        ["Все добавленные программы по умолчанию запускаются БЕЗ прав администратора."] = "Apps are launched without administrator privileges by default.",
        ["Открыть корень USB"] = "Open USB root",
        ["Папка Programs"] = "Programs folder",
        ["СТРУКТУРА КАТАЛОГОВ USB"] = "USB FOLDER STRUCTURE",
        ["ОБРАЗЫ ISO (КОРЕНЬ USB / VENTOY)"] = "ISO IMAGES (USB ROOT / VENTOY)",
        ["ИНСТРУМЕНТЫ USB / ISO (RUFUS / VENTOY)"] = "USB / ISO TOOLS (RUFUS / VENTOY)",
        ["ИНСТРУМЕНТЫ"] = "TOOLS",
        ["Конвертер"] = "Converter",
        ["Преобразование файлов на компьютере"] = "Local file conversion",
        ["Выбрать диск"] = "Select drive",
        ["Смена диска переключает библиотеку без переноса файлов."] = "Switch libraries without moving files.",
        ["Автоопределение относительно Luma-ToolKit.exe без привязки к букве диска"] = "Automatically resolved relative to Luma-ToolKit.exe, independent of drive letter",
        ["Свободно"] = "Free",
        ["Создать недостающие папки"] = "Create missing folders",
        ["Проверить SHA-256 и подпись"] = "Verify SHA-256 and signature",
        ["Проверить SHA-256 и цифровую подпись"] = "Verify SHA-256 and digital signature",
        ["Открыть официальный сайт разработчика"] = "Open developer's official website",
        ["Найти в сети"] = "Find online",
        ["Найти / Скачать"] = "Find / Download",
        ["Найти и скачать официальную версию из интернета"] = "Find and download the official version",
        ["Открыть в Проводнике"] = "Open in File Explorer",
        ["Редактировать"] = "Edit",
        ["Редактировать карточку"] = "Edit app card",
        ["Удалить карточку (файлы на USB сохраняются)"] = "Remove app card (USB files are kept)",
        ["Удалить из каталога (без удаления файлов)"] = "Remove from catalog (files are kept)",
        ["Сообщение"] = "Message",
        ["Подтверждение"] = "Confirmation",
        ["Подтвердить"] = "Confirm",
        ["Копировать"] = "Copy",
        ["Копировать инструкцию"] = "Copy instructions",
        ["Инструкция"] = "Instructions",
        ["Инструкция по папкам"] = "Folder guide",
        ["Открыть HOW_TO_ADD_APPS.txt"] = "Open HOW_TO_ADD_APPS.txt",
        ["Папка + автосканер"] = "Folder + auto-scan",
        ["Поиск и загрузка из сети"] = "Online search and download",
        ["Пошаговая инструкция"] = "Step-by-step guide",
        ["Полный текст (HOW_TO_ADD_APPS.txt)"] = "Full text (HOW_TO_ADD_APPS.txt)",
        ["Advanced (Продвинутый пользователь)"] = "Advanced (Power user)",
        ["Basic (Обычный пользователь)"] = "Basic (Everyday use)",
        ["Архитектура"] = "Architecture",
        ["Браузер"] = "Browser",
        ["Название программы *"] = "App name *",
        ["Основной файл приложения или установщика (относительный путь)"] = "Application or installer (relative path)",
        ["Корневая папка программы (path)"] = "App folder path",
        ["Краткое описание"] = "Short description",
        ["Запуск от имени администратора (UAC)"] = "Run as administrator (UAC)",
        ["Рабочая папка (пусто = папка файла)"] = "Working folder (blank = file folder)",
        ["Поддерживает тихую установку"] = "Supports silent installation",
        ["Преобразовать пути в относительные"] = "Convert paths to relative paths",
        ["Эталонный SHA-256 (опционально)"] = "Expected SHA-256 (optional)",
        ["Название *"] = "Name *",
        ["Официальный сайт (HTTPS)"] = "Official website (HTTPS)",
        ["Прямая ссылка загрузки (только проверенная официальная, опционально)"] = "Direct download URL (verified official source only, optional)",
        ["Репозиторий GitHub (owner/repo)"] = "GitHub repository (owner/repo)",
        ["Примечания"] = "Notes",
        ["Установщику требуются права администратора"] = "Installer requires administrator privileges",
        ["Формат распространения"] = "Distribution format",
        ["Стабильный ID (slug)"] = "Stable ID (slug)",
        ["Единая папка:"] = "Shared folder:",
        ["Выбор ежедневного файла журнала"] = "Select daily log file",
        ["Журнал событий и ошибок"] = "Event and error log",
        ["Записи не найдены"] = "No entries found",
        ["Обновить журнал"] = "Refresh log",
        ["Очистить файл"] = "Clear file",
        ["События запуска программ и ошибки записываются в Data/Logs автоматически."] = "App launch events and errors are automatically logged to Data/Logs.",
        ["Не загружен"] = "Not downloaded",
        ["Установщик найден"] = "Installer found",
        ["Portable найден"] = "Portable found",
        ["Пакет найден"] = "Package found",
        ["Установлен"] = "Installed",
        ["Требуется обновление"] = "Update available",
        ["Файл не найден"] = "File not found",
        ["Открыть пакет"] = "Open package", ["Не найден"] = "Not found", ["Нет файла"] = "No file", ["Нет пакета"] = "No package",
        ["Встроен в Windows"] = "Built into Windows",
        ["Не найден в Windows"] = "Not found in Windows",
        ["Неизвестно"] = "Unknown",
        ["Интерактивная"] = "Interactive",
        ["Съёмный накопитель"] = "Removable drive",
        ["Диск лаунчера"] = "Launcher drive",
        ["Используется"] = "In use",
        ["Поиск и загрузка приложений из интернета"] = "Search and download apps from the internet",
        ["Активное хранилище"] = "Active storage",
        ["Резервная копия JSON"] = "JSON backup",
        ["Создать Programs/"] = "Create Programs/",
        ["Сканировать папку Programs"] = "Scan Programs folder",
        ["Найдено на USB"] = "Found on USB",
        ["Обнаружено на ПК"] = "Found on PC",
        ["Ожидает файлов"] = "Waiting for files",
        ["Готово к запуску"] = "Ready to launch",
        ["НЕ ЗАГРУЖЕНО"] = "NOT DOWNLOADED",
        ["USB-накопитель / Ventoy / ISO"] = "USB drive / Ventoy / ISO",
        ["USB-накопитель и Ventoy"] = "USB drive and Ventoy",
        ["Открыть папку браузера на USB"] = "Open browser folder on USB",
        ["Открыть папку на USB"] = "Open folder on USB",
        ["Открыть поиск официального сайта в Bing"] = "Search for the official website on Bing",
        ["Открыть поиск официального сайта в Google"] = "Search for the official website on Google",
        ["Профили — это логические фильтры/теги. Физическая папка Programs одна общая; переключение профиля не перемещает и не копирует файлы. Для пользовательских профилей назначайте тег профиля в карточке приложения."] = "Profiles are logical filters/tags. Programs uses one shared physical folder; switching profiles never moves or copies files. Assign profile tags on app cards for custom profiles.",
        ["1. Создайте папку, например Programs\\Development\\MyTool\\Portable\\\n2. Положите туда MyTool.exe (и DLL).\n3. Нажмите «Сканировать USB» в левом меню.\n4. Сканер определит категорию и тип. Отметьте и добавьте."] = "1. Create a folder, for example Programs\\Development\\MyTool\\Portable\\\n2. Place MyTool.exe (and its DLLs) there.\n3. Click Scan USB in the left menu.\n4. The scanner detects the category and type. Select the app and add it.",
        ["1. Нажмите «+ Добавить» вверху окна.\n2. Задайте название, профили и тип (Portable / Installer / Package).\n3. Выберите файл через «Обзор...» — путь автоматически станет относительным (../Programs/...).\n4. Папка создастся автоматически."] = "1. Click + Add at the top of the window.\n2. Set the name, profiles, and type (Portable / Installer / Package).\n3. Choose a file with Browse...; its path is made relative automatically (../Programs/...).\n4. The folder is created automatically.",
        ["1. Откройте «Источники (sources)».\n2. Введите название программы или Winget ID (например 7zip.7zip, Valve.Steam) либо owner/repo на GitHub.\n3. Нажмите «Найти релиз» → подтвердите загрузку (с проверкой SHA-256 и подписи)."] = "1. Open Sources.\n2. Enter an app name or Winget ID (for example 7zip.7zip or Valve.Steam), or a GitHub owner/repo.\n3. Click Find release and confirm the download after reviewing its SHA-256 and signature.",
        ["<ДИСК>:\\Programs\\<Категория>\\<ИмяПрограммы>\\<Тип>\\файл.exe"] = "<DRIVE>:\\Programs\\<Category>\\<AppName>\\<Type>\\file.exe",
        ["Отменить"] = "Cancel",
        ["Весь каталог"] = "Entire catalog",
        ["В каталоге"] = "In catalog",
        ["На USB / ПК"] = "On USB / PC",
        ["Добавить в очередь установки"] = "Add to installation queue",
        ["Запустить от имени администратора"] = "Run as administrator",
        ["Запуск от имени администратора"] = "Run as administrator",
        ["Исполняемый файл пакета:"] = "Package executable:",
        ["Копировать относительный путь"] = "Copy relative path",
        ["Назначить главным EXE в apps.json"] = "Set as primary file in apps.json",
        ["Найти / скачать в интернете"] = "Find / download online",
        ["Открыть каталог"] = "Open catalog",
        ["Переключить порядок сортировки"] = "Toggle sort order",
        ["Проверить SHA-256 и подпись Windows"] = "Verify SHA-256 and Windows signature",
        ["Редактировать источник"] = "Edit source",
        ["Профили..."] = "Profiles...",
        ["Бэкап конфигов"] = "Back up configuration",
        ["Только проверенные официальные источники: прямые ссылки, GitHub Releases API и Microsoft winget-pkgs (с SHA-256)."] = "Verified official sources only: direct links, GitHub Releases API, and Microsoft winget-pkgs (with SHA-256).",
        ["Разрешить альтернативные источники (SoftPortal) — только при явном выборе пользователя"] = "Allow alternative sources (SoftPortal) only when explicitly selected",
        ["Приоритет"] = "Priority",
        ["Сайт"] = "Website",
        ["Скачать / Релиз"] = "Download / Release",
        ["Альтернативная ссылка (SoftPortal, опционально)"] = "Alternative link (SoftPortal, optional)",
        ["Издатель:"] = "Publisher:",
        ["Остановить"] = "Stop",
        ["Очистить результаты"] = "Clear results",
        ["Найти актуальный официальный релиз (прямой URL / GitHub / winget-pkgs) и скачать с подтверждением"] = "Find the latest official release (direct URL / GitHub / winget-pkgs) and download after confirmation",
        ["Альтернативный источник (по запросу)"] = "Alternative source (on request)",
        ["ID источника (из sources.json)"] = "Source ID (from sources.json)",
        ["ID в Microsoft Winget"] = "Microsoft Winget ID",
        ["ID (совпадает с apps.json)"] = "ID (matches apps.json)",
        ["Добавить выбранные браузеры"] = "Add selected browsers",
        ["Выбор браузеров"] = "Browser selection",
        ["Доступные браузеры (множественный выбор)"] = "Available browsers (multi-select)",
        ["Отметьте один или несколько браузеров для текущего профиля. Автоматическая установка всех браузеров сразу отключена. Выбор сохраняется отдельно для Basic и Advanced."] = "Select one or more browsers for the current profile. Installing every browser automatically is disabled. The selection is saved separately for Basic and Advanced.",
        ["Выбор браузеров (Shared — один комплект на USB для обоих профилей)"] = "Browser selection (Shared — one copy on USB for both profiles)",
        ["Поисковые системы"] = "Search engines",
        ["Отдельный подраздел веб-поисковиков (не являются браузерами). Открываются в выбранном браузере:"] = "Search engines are separate from browsers and open in the selected browser:",
        ["Открывать в:"] = "Open in:",
        ["Системный браузер Windows (определяется автоматически)"] = "Windows default browser (detected automatically)",
        ["Портативная ✓"] = "Portable ✓",
        ["Установщик ✓"] = "Installer ✓",
        ["+ Добавить"] = "+ Add",
        ["+ В каталог"] = "+ Add to catalog",
        ["+ Добавить из Центра"] = "+ Add from Install Center",
        ["Найти и скачать отсутствующие на флешке программы активного профиля с официальных сайтов. При недоступности сервера приложение пропускается."] = "Find and download missing apps for the active profile from official sites. Apps are skipped if a server is unavailable.",
        ["Докачать недостающие (профиль)"] = "Download missing apps (profile)",
        ["Докачать все отсутствующие программы всего каталога (54 записи). Пользовательские файлы (StarDesk, Office, install_all.bat) пропускаются."] = "Download all missing apps in the catalog (54 entries). Custom files (StarDesk, Office, install_all.bat) are skipped.",
        ["Загрузки требуют предварительного просмотра размера/хоста и никогда не запускаются автоматически"] = "Downloads require reviewing the size and host and are never launched automatically",
        ["Если файла нет на флешке — докачать с официального сайта (при ошибке сервера перейти к следующему)"] = "If the file is missing from USB, download it from the official site (skip to the next app if the server fails)",
        ["При отсутствии файла на USB загружать с проверенного официального источника. Если сервер не отвечает — автоматически пропускать к следующему приложению."] = "If the USB file is missing, download it from a verified official source. Automatically skip to the next app if the server is unavailable.",
        ["Останавливает запуск следующих элементов. Текущий установщик завершит работу штатно и не будет убит принудительно."] = "Stops subsequent items. The current installer will finish normally and will not be force-terminated.",
        ["Ежедневные логи"] = "Daily logs",
        ["После запуска очереди установки или Visual C++ Runtimes записи сохранятся в Data/Logs/install-history.json."] = "After running the installation queue or Visual C++ Runtimes, records are saved to Data/Logs/install-history.json.",
        ["В папке Scripts пока нет файлов."] = "There are no files in the Scripts folder yet.",
        ["Файлы из папки ../Scripts/ на USB-флешке."] = "Files from the ../Scripts/ folder on the USB drive.",
        ["Файлы"] = "Files",
        ["Папка Scripts/"] = "Scripts folder",
        ["Запустить скрипт"] = "Run script",
        ["Открыть .cmd"] = "Open .cmd",
        ["Предпросмотр скрипта (только чтение)"] = "Script preview (read-only)",
        ["Предпросмотр install_all.bat (только чтение)"] = "install_all.bat preview (read-only)",
        ["Журнал выполнения install_all.bat"] = "install_all.bat execution log",
        ["Запустить install_all.bat"] = "Run install_all.bat",
        ["Проверьте содержимое скрипта перед подтверждением запуска. Лаунчер запускает его из собственной папки без слепой отправки Enter."] = "Review the script before confirming. The launcher runs it from its own folder without blindly sending Enter.",
        ["Предупреждения проверки пакета:"] = "Package inspection warnings:",
        ["Размер:"] = "Size:",
        ["Файлов внутри пакета"] = "Files in package",
        ["Каталог:"] = "Directory:",
        ["Открыть файл лога"] = "Open log file",
        ["Изменения сохраняются в profiles.json. Общий каталог Programs остаётся единым."] = "Changes are saved to profiles.json. The Programs catalog remains shared.",
        ["Список профилей"] = "Profile list",
        ["Сделать по умолчанию"] = "Set as default",
        ["— логические теги для общего каталога Programs"] = "— logical tags for the shared Programs catalog",
        ["Ключ (стабильный идентификатор)"] = "Key (stable identifier)",
        ["Категория (без Shared/Basic/Advanced)"] = "Category (not Shared/Basic/Advanced)",
        ["Пояснение по формату (напр. Steam)"] = "Distribution format notes (e.g. Steam)",
        ["Указывайте только проверенные официальные адреса. Прямая ссылка загрузки опциональна."] = "Use verified official URLs only. A direct download URL is optional.",
        ["Основной файл второго варианта (относительный путь)"] = "Primary file for the second variant (relative path)",
        ["Есть второй вариант (например, Portable + Installer)"] = "Has a second variant (for example, Portable + Installer)",
        ["Доп. профили (через запятую, для пользовательских профилей)"] = "Additional profiles (comma-separated; for custom profiles)",
        ["Принадлежность к профилям *"] = "Assigned profiles *",
        ["Проверенные ключи тихой установки"] = "Verified silent-install switches",
        ["Рекомендуемая"] = "Recommended",
        ["Тип варианта"] = "Variant type",
        ["Отн."] = "Relative",
        ["Включить брандмауэр"] = "Enable firewall",
        ["Быстрая диагностика"] = "Quick diagnostics",
        ["Глубокая проверка (DISM + SFC)"] = "Deep scan (DISM + SFC)",
        ["Контекстное меню"] = "Context menu",
        ["Конфиденциальность и телеметрия"] = "Privacy and telemetry",
        ["Быстрые настройки Windows"] = "Windows quick settings",
        ["Проводник и внешний вид"] = "File Explorer and appearance",
        ["Показать / скрыть системные настройки"] = "Show / hide system settings",
        ["Показать все программы →"] = "Show all apps →",
        ["Выбрать ежедневный файл журнала"] = "Select daily log file",
        ["Очистить историю"] = "Clear history",
        ["Буква диска"] = "Drive letter",
        ["МЕТКА ТОМа"] = "VOLUME LABEL",
        ["ФАЙЛОВАЯ СИСТЕМА"] = "FILE SYSTEM",
        ["ТИП"] = "TYPE",
        ["Автопроверка USB-дисков"] = "Automatic USB drive checks",
        ["Файлов"] = "Files",
        ["Безопасные настройки, которые можно применить массово. Перед изменениями сохраняется исходное значение."] = "Safe settings that can be applied in bulk. Original values are backed up before changes.",
        ["Нативные твики внутри Luma-ToolKit: безопасные изменения по подтверждению, резервная копия и откат."] = "Native Luma-ToolKit tweaks: safe changes with confirmation, backup, and rollback.",
        ["Проверки состояния системы (только чтение). Глубокая проверка запускает DISM /RestoreHealth и SFC /scannow и может занять много времени."] = "Read-only system checks. Deep scan runs DISM /RestoreHealth and SFC /scannow and may take a long time.",
        ["Проверки состояния системы (только чтение)"] = "Read-only system checks",
        ["Применить все безопасные"] = "Apply all safe tweaks",
        ["Применить рекомендуемые"] = "Apply recommended",
        ["Откатить всё"] = "Restore all",
        ["Откатить"] = "Restore",
        ["Создание или исправление папок и HOW_TO_ADD_APPS.txt выполняется только отдельными явными действиями пользователя; существующие файлы не перезаписываются."] = "Folders and HOW_TO_ADD_APPS.txt are created or repaired only after a separate explicit user action; existing files are never overwritten.",
        ["Рабочую папку программ можно выбрать вручную; пути в apps.json остаются относительными (../Programs/...)."] = "The app folder can be selected manually; paths in apps.json remain relative (../Programs/...).",
        ["+ Добавить источник"] = "+ Add source",
        ["Установщиков найдено"] = "Installers found",
        ["· Размер:"] = "· Size:", ["· ФС:"] = "· File system:", ["· Файлов:"] = "· Files:", ["· свободно"] = "· free",
        ["Автоматически скачать недостающие программы профиля с официальных сайтов. При ошибке сервера программа пропускается и загрузка идёт дальше."] = "Automatically download missing apps in the profile from official sites. If a server fails, the app is skipped and the queue continues.",
        ["Альт. площадка"] = "Alt. source", ["Аргументы обычного запуска"] = "Regular launch arguments",
        ["Быстрый запуск доступных программ или добавление в очередь установки"] = "Quickly launch available apps or add them to the installation queue",
        ["В WINDOWS"] = "ON WINDOWS", ["В ПРОФИЛЕ"] = "IN PROFILE", ["Вернуть диск USB"] = "Return to USB drive",
        ["Выбрано браузеров"] = "Browsers selected", ["Выше"] = "Move up", ["Досоздать папки"] = "Create missing folders",
        ["Закрыть (Alt+F4)"] = "Close (Alt+F4)", ["Издатель (Publisher)"] = "Publisher",
        ["Инструкция (пути)"] = "Path guide", ["Инструкция: как добавить свои приложения"] = "Guide: adding your own apps",
        ["Инструкция: структура папок и добавление своих приложений"] = "Guide: folder structure and adding your own apps",
        ["Инфо"] = "Info", ["Категория:"] = "Category:", ["Лицензия"] = "License", ["Метка (опционально)"] = "Label (optional)", ["Метка:"] = "Label:",
        ["Ниже"] = "Move down", ["Обновить состояния"] = "Refresh status", ["Открыть"] = "Open",
        ["Относительный путь (внутри набора):"] = "Relative path (within package):", ["Папка/путь второго варианта (опционально)"] = "Second variant folder/path (optional)",
        ["Повтор"] = "Retry", ["Подробно о USB / ISO"] = "USB / ISO details", ["Правило размещения файлов"] = "File placement rules",
        ["Применить"] = "Apply", ["Пример для приложений без Portable-версии (Steam)"] = "Example for apps without a Portable version (Steam)",
        ["Проверить"] = "Inspect", ["Путь к скрипту"] = "Script path", ["Резервный режим: Win10Tweaker.cmd"] = "Fallback mode: Win10Tweaker.cmd",
        ["СПОСОБ 1 · СКАНЕР"] = "METHOD 1 · SCANNER", ["СПОСОБ 2 · ВРУЧНУЮ"] = "METHOD 2 · MANUAL", ["СПОСОБ 3 · ИНТЕРНЕТ"] = "METHOD 3 · ONLINE",
        ["Сеть / адаптеры"] = "Network / adapters", ["Система и производительность"] = "System and performance", ["Системные настройки"] = "System settings",
        ["Скрыть системные настройки"] = "Hide system settings", ["Скрипт:"] = "Script:", ["Создать все папки v2.2"] = "Create all folders v2.2",
        ["Создать точку восстановления"] = "Create a restore point", ["Состояние модулей"] = "Component status", ["Таблица путей (53 папки)"] = "Path table (53 folders)",
        ["УСТАНОВЩИКИ"] = "INSTALLERS", ["Удалить из sources.json"] = "Remove from sources.json", ["Удалить старые"] = "Delete old items",
        ["Файл Programs\\HOW_TO_ADD_APPS.txt создаётся только по отдельному явному действию пользователя; существующий файл не перезаписывается."] = "Programs\\HOW_TO_ADD_APPS.txt is created only after a separate explicit user action; an existing file is never overwritten.",
        ["Эталонный SHA-256 (64 hex-символа, опционально)"] = "Expected SHA-256 (64 hex characters, optional)", ["по умолчанию"] = "by default", ["из"] = "of",
        ["установщик .exe / .msi. Например, Steam НЕ имеет официальной Portable-версии — кладите SteamSetup.exe в Other\\Steam\\Installer\\!"] = "an .exe / .msi installer. Steam has no official Portable version; put SteamSetup.exe in Other\\Steam\\Installer\\!",
        ["комплектная папка со множеством DLL/конфигов (Office Pro Plus, DDU, Total Commander, Revo Uninstaller Pro). Копируйте целиком!"] = "a complete folder containing DLLs/configuration files (Office Pro Plus, DDU, Total Commander, Revo Uninstaller Pro). Copy the entire folder!",
        ["портативная программа, запускается прямо с USB/диска со своим WorkingDirectory."] = "a portable app that runs directly from USB or disk using its own working directory.",
        ["все программы лежат в одной общей папке Programs (без отдельных физических папок профилей). Профили настраиваются внутри приложения и используют общий каталог."] = "all apps are stored in one shared Programs folder (there are no separate physical profile folders). Profiles are configured in the app and use the shared catalog.",
        ["• Автоматическая проверка дисков при запуске и автосоздание структуры Programs отключены.\n• Нажмите «Проверить диски», чтобы вручную и без записи проверить папки Programs на съёмных накопителях.\n• Создание или исправление папок и HOW_TO_ADD_APPS.txt выполняется только отдельными явными действиями пользователя; существующие файлы не перезаписываются.\n• Рабочую папку программ можно выбрать вручную; пути в apps.json остаются относительными (../Programs/...)."] = "• Automatic drive checks on startup and automatic Programs structure creation are disabled.\n• Click Check Drives to inspect Programs folders on removable drives manually without writing to them.\n• Folder creation/repair and HOW_TO_ADD_APPS.txt generation require separate explicit actions; existing files are never overwritten.\n• Choose the app storage folder manually; apps.json paths remain relative (../Programs/...).",
        ["⚠ Defender/UAC/SmartScreen/Windows Update/защита системы/BCD — это реальные изменения безопасности. Перед использованием создайте точку восстановления. Откат доступен, но при поломке системы может потребоваться ручное восстановление."] = "⚠ Defender/UAC/SmartScreen/Windows Update/system protection/BCD changes affect real security settings. Create a restore point first. Rollback is available, but manual recovery may be required if Windows is damaged.",
        ["Steam, Google Chrome, VS Code, WinRAR, qBittorrent и часть других программ не имеют официальной Portable-версии. В разделе «Источники (sources)» они отмечены бейджем «Только Installer (нет Portable)». Кнопка «Найти в сети» загрузит официальный SteamSetup.exe (с SHA-256 из Microsoft winget-pkgs или официального CDN Valve) прямо в Programs\\Other\\Steam\\Installer\\SteamSetup.exe."] = "Steam, Google Chrome, VS Code, WinRAR, qBittorrent, and some other apps have no official Portable version. They are marked Only Installer (no Portable) in Sources. Find Online downloads the official SteamSetup.exe (with SHA-256 from Microsoft winget-pkgs or Valve's official CDN) directly to Programs\\Other\\Steam\\Installer\\SteamSetup.exe.",
        ["Безопасность: твики применяются только по вашему действию. Перед массовыми изменениями создайте точку восстановления. Резервная копия исходных значений хранится в Data/Tweaker/backup.json (рядом с лаунчером). Для системных действий может потребоваться запуск Luma-ToolKit от имени администратора."] = "Security: tweaks run only when you request them. Create a restore point before applying changes in bulk. Original values are backed up to Data/Tweaker/backup.json beside the launcher. Some system actions may require running Luma-ToolKit as administrator.",
        ["Если файла нет на флешке, скачать его с официального сайта (GitHub / winget-pkgs / оф. URL). При недоступности сервера — пропустить и перейти к следующему приложению."] = "If the file is missing from USB, download it from the official site (GitHub / winget-pkgs / official URL). Skip to the next app if the server is unavailable.",
        ["Используются только задокументированные официальные ключи (Firefox /S, VS Code /VERYSILENT, WinRAR /S, qBittorrent /S). Остальные установщики запускаются интерактивно."] = "Only documented official switches are used (Firefox /S, VS Code /VERYSILENT, WinRAR /S, qBittorrent /S). Other installers run interactively.",
        ["Классическое меню Windows 11 и пункт «Завершить задачу». После применения может потребоваться перезапуск Проводника или выход из системы."] = "Classic Windows 11 context menu and End task option. Restart File Explorer or sign out for changes to take effect.",
        ["Кнопка «+ Добавить» (Ctrl+N)"] = "+ Add button (Ctrl+N)",
        ["Нажмите «Проверить диски»: накопители с Programs/ (в том числе USB, определённые как Fixed) можно выбрать кнопкой «Использовать». Выбор ничего не записывает на диск."] = "Click Check Drives to inspect drives with Programs/ (including USB drives detected as Fixed), then choose Use this drive. Selection does not write to the drive.",
        ["Настройки отображения Проводника и панели задач. Часть изменений видна после перезапуска Проводника."] = "File Explorer and taskbar appearance settings. Some changes take effect after restarting File Explorer.",
        ["Общие твики системы. Пункт питания переключает на схему «Высокая производительность»; гибернация отключает hiberfil.sys."] = "General system tweaks. The power option selects the High performance plan; hibernation disables hiberfil.sys.",
        ["Оригинальный скрипт оставлен как резервный вариант. Основные функции перенесены в нативный интерфейс выше."] = "The original script remains as a fallback. Its main features are now available in the native interface above.",
        ["Открывает встроенные страницы Windows (ms-settings / системные оснастки). Ничего не меняет автоматически."] = "Opens built-in Windows pages (ms-settings / system tools). Nothing is changed automatically.",
        ["Перейдите в «Центр установки» или «Браузеры», отметьте нужные программы и нажмите «Сформировать очередь»."] = "Go to Install Center or Browsers, select the apps you need, and click Build Queue.",
        ["Подсказка: положите Rufus/Ventoy на USB (Programs/BootTools/Rufus/Portable/ или Programs/BootTools/Ventoy/Portable/) — Luma-ToolKit обнаружит их автоматически."] = "Tip: place Rufus/Ventoy on USB (Programs/BootTools/Rufus/Portable/ or Programs/BootTools/Ventoy/Portable/); Luma-ToolKit will detect them automatically.",
        ["Проверить SHA-256 и подпись локального файла"] = "Verify local file SHA-256 and signature",
        ["Системные параметры Windows. Применяются по нажатию, резервная копия сохраняется автоматически."] = "Windows system settings. Changes are applied only when clicked, and a backup is saved automatically.",
        ["Скачать только отсутствующие на флешке из отмеченных приложений без немедленного запуска установки."] = "Download only the selected apps missing from USB without starting their installation.",
        ["Файлы внутри пакета"] = "Files in package",
        ["Пакет Microsoft Office Professional Plus (сохраняйте всю папку пакета с DLL и конфигурацией). Пользовательский файл (лицензионный пакет пользователя)."] = "Microsoft Office Professional Plus bundle (keep the entire folder with its DLLs and configuration). User-supplied licensed package.",
        ["Удалённый рабочий стол и дистанционный доступ StarDesk Remote. Пользовательский файл (добавляется на USB вручную)."] = "StarDesk Remote desktop and remote access. User-supplied files must be copied to USB manually.",
        ["Игровой клиент и библиотека Steam (Valve)."] = "Steam game client and library by Valve.",
        ["Свободный торрент-клиент с открытым исходным кодом без рекламы."] = "Free, open-source BitTorrent client with no ads.",
        ["Лёгкая утилита мониторинга и очистки системного кэша ОЗУ."] = "Lightweight utility for monitoring and clearing the system memory cache.",
        ["Быстрый мессенджер Telegram Desktop (портативная версия или установщик)."] = "Fast Telegram Desktop messenger (portable version or installer).",
        ["Яндекс Браузер на базе Chromium с защитой Protect."] = "Yandex Browser, based on Chromium and featuring Protect security.",
        ["Свободный браузер Mozilla Firefox с усиленной защитой приватности."] = "Free Mozilla Firefox browser with enhanced privacy protection.",
        ["Приватный браузер DuckDuckGo для Windows с блокировкой трекеров."] = "DuckDuckGo privacy browser for Windows with tracker blocking.",
        ["Браузер для анонимного доступа через сеть Tor."] = "Browser for anonymous access through the Tor network.",
        ["Быстрый Chromium-браузер со встроенной защитой Brave Shields."] = "Fast Chromium browser with built-in Brave Shields protection.",
        ["Браузер Google Chrome (автономный или онлайн-установщик)."] = "Google Chrome browser (offline or online installer).",
        ["Встроенный системный браузер Windows 10/11 (определяется автоматически)."] = "Built-in Windows 10/11 browser (detected automatically).",
        ["Обычный пользователь"] = "Everyday user", ["Продвинутый пользователь"] = "Advanced user",
        ["Базовый повседневный набор: общие программы, выбранные браузеры, WinRAR, Happ и Visual C++ Runtimes."] = "Everyday essentials: shared apps, selected browsers, WinRAR, Happ, and Visual C++ Runtimes.",
        ["Расширенный набор специалиста: диагностика ПК, бенчмарки, утилиты диска и GPU, разработка, сети и администрирование."] = "An expanded toolkit for professionals: PC diagnostics, benchmarks, disk and GPU utilities, development, networking, and administration.",
        ["Единый каталог: можно фильтровать по тегам Базовый / Продвинутый."] = "Unified catalog: filter apps by Basic / Advanced tags.",
        ["Выбирайте нужные браузеры вручную — массовая автоустановка всех браузеров отключена"] = "Select browsers manually; automatic bulk installation of all browsers is disabled.",
        ["Последовательное выполнение без принудительного закрытия запущенных установщиков"] = "Installers run sequentially and are never force-closed.",
        ["Журнал всех запусков установщиков и Visual C++ Runtimes (Data/Logs/install-history.json)"] = "Log of installer and Visual C++ Runtimes runs (Data/Logs/install-history.json)",
        ["Приоритет: Официальный сайт → SoftPortal (только вручную) → Локальный файл USB"] = "Priority: official website → SoftPortal (manual only) → local USB file",
        ["Папка ../Scripts/ (0 файлов)"] = "../Scripts/ folder (0 files)",
        ["Очередь готова к настройке"] = "Queue ready to configure", ["Выберите программы в Центре установки или добавьте из раздела Браузеры."] = "Select apps in Install Center or add them from Browsers.",
        ["Добавьте программы из Центра установки или раздела Браузеры."] = "Add apps from Install Center or Browsers.", ["Очередь очищена"] = "Queue cleared",
        ["Не удалось сохранить profiles.json."] = "Could not save profiles.json.",
        ["Не удалось запустить программу"] = "Could not launch the app", ["Не удалось подготовить Portable-копию"] = "Could not prepare the Portable copy", ["Ошибка запуска файла пакета"] = "Package file launch error",
        ["Запуск заблокирован — ошибка проверки"] = "Launch blocked — verification error", ["Запуск заблокирован проверкой безопасности"] = "Launch blocked by security verification",
        ["Нет связанной карточки"] = "No linked app card", ["Альтернативные источники отключены"] = "Alternative sources are disabled",
        ["Прямая ссылка не указана"] = "No direct link provided", ["Проверка источника не удалась"] = "Source verification failed",
        ["install_all.bat не найден"] = "install_all.bat not found", ["Ошибка распаковки ZIP"] = "ZIP extraction error",
        ["Точка восстановления"] = "Restore point", ["Не удалось создать точку восстановления."] = "Could not create a restore point.",
        ["Ошибка при создании точки восстановления."] = "Error creating a restore point.", ["Брандмауэр"] = "Firewall",
        ["Не удалось включить брандмауэр."] = "Could not enable the firewall.", ["Ошибка при включении брандмауэра."] = "Error enabling the firewall.",
        ["Скрипт твикера не найден"] = "Tweaker script not found", ["Не удалось запустить твикер"] = "Could not launch the tweaker",
        ["Не удалось развернуть скрипт"] = "Could not deploy the script",
        ["Автоматический запуск при ошибке проверки запрещён."] = "Automatic launch is blocked when verification fails.",
        ["Архиватор WinRAR для форматов RAR, ZIP, 7Z и других архивов."] = "WinRAR archiver for RAR, ZIP, 7Z, and other archive formats.",
        ["Сетевой прокси-клиент Happ для повседневной работы."] = "Happ proxy client for everyday networking.",
        ["Комплект Microsoft Visual C++ Redistributable All-in-One (Jul 2025) — запуск install_all.bat из собственной папки после просмотра. Пользовательский скрипт install_all.bat (добавляется на USB вручную)."] = "Microsoft Visual C++ Redistributable All-in-One (July 2025). Review install_all.bat, then run it from its folder. The user-supplied script must be copied to USB manually.",
        ["Портативная утилита для форматирования и создания загрузочных USB-накопителей."] = "Portable utility for formatting USB drives and creating bootable media.",
        ["Минималистичная портативная утилита записи и повтора действий мыши и клавиатуры."] = "Minimal portable utility for recording and replaying mouse and keyboard actions.",
        ["Редактор исходного кода Visual Studio Code (Microsoft)."] = "Visual Studio Code source code editor by Microsoft.",
        ["Установщик Happ Desktop x64 для продвинутой сетевой настройки."] = "Happ Desktop x64 installer for advanced network configuration.",
        ["Менеджер приложений Android для Windows через ADB."] = "Android app manager for Windows using ADB.",
        ["Display Driver Uninstaller — чистое удаление драйверов видеокарт NVIDIA/AMD/Intel."] = "Display Driver Uninstaller cleanly removes NVIDIA, AMD, and Intel graphics drivers.",
        ["Мониторинг, управление вентиляторами и настройка видеокарты."] = "GPU monitoring, fan control, and graphics card tuning.",
        ["Мощный диспетчер задач, анализ процессов, служб, потоков и сетевой активности. Официально переименован в System Informer (systeminformer.com)."] = "Powerful task manager for analyzing processes, services, threads, and network activity. Renamed to System Informer (systeminformer.com).",
        ["Графический клиент SFTP, FTP, WebDAV, S3 и SCP для Windows."] = "Graphical Windows client for SFTP, FTP, WebDAV, S3, and SCP.",
        ["Просмотр и тонкая настройка профилей драйвера NVIDIA."] = "View and fine-tune NVIDIA driver profiles.",
        ["Диагностика состояния SMART, износа и температуры HDD/SSD/NVMe."] = "Check SMART health, wear, and temperature for HDDs, SSDs, and NVMe drives.",
        ["Удаление программ с поиском остаточных файлов и ключей (сохраняйте комплект целиком)."] = "Uninstalls programs and searches for leftover files and registry keys (keep the complete package).",
        ["Двухпанельный файловый менеджер (сохраняйте плагины, DLL и wincmd.ini)."] = "Dual-pane file manager (keep its plugins, DLLs, and wincmd.ini).",
        ["Сводная информация о комплектующих и датчиках ПК."] = "Summary of PC components and sensors.",
        ["Быстрая проверка USB-флешек на поддельный объём (GRC)."] = "Quickly test USB flash drives for counterfeit capacity (GRC).",
        ["Полная проверка реального объёма и битых блоков USB/SD-накопителей."] = "Verify the actual capacity of USB/SD drives and detect bad blocks.",
        ["Графический стресс-тест и бенчмарк Unigine Heaven."] = "Unigine Heaven graphics stress test and benchmark.",
        ["Подробная диагностика и сенсоры видеокарты (TechPowerUp)."] = "Detailed GPU diagnostics and sensors (TechPowerUp).",
        ["Диагностика процессора, материнской платы, таймингов ОЗУ и кэша (CPUID)."] = "Diagnose the CPU, motherboard, memory timings, and cache (CPUID).",
        ["Глубокий аппаратный анализ, логирование датчиков и мониторинг системы."] = "In-depth hardware analysis, sensor logging, and system monitoring.",
        ["Восстановление случайно удалённых файлов с дисков и USB-карт."] = "Recover accidentally deleted files from drives and USB cards.",
        ["Классический графический бенчмарк DirectX 11 (Futuremark / UL)."] = "Classic DirectX 11 graphics benchmark (Futuremark / UL).",
        ["Лечащая утилита Dr.Web CureIt! для разовой антивирусной проверки (требует свежей загрузки с сайта)."] = "Dr.Web CureIt! on-demand antivirus scanner (download the latest copy from the website before use).",
        ["База знаний и редактор локальных Markdown-заметок Obsidian."] = "Obsidian knowledge base and local Markdown note editor.",
        ["Свободный кроссплатформенный клиент FTP, FTPS и SFTP."] = "Free cross-platform FTP, FTPS, and SFTP client.",
        ["Платформа модов и тонкой настройки интерфейса и поведения Windows 10/11."] = "Modding platform for customizing the interface and behavior of Windows 10/11.",
        ["Гипервизор для запуска виртуальных машин Windows, Linux и тестовых образов."] = "Hypervisor for running Windows and Linux virtual machines and test images.",
        ["Диагностика, тестирование поверхности, S.M.A.R.T. и обслуживание HDD/SSD/NVMe накопителей."] = "Drive diagnostics, surface testing, S.M.A.R.T. monitoring, and maintenance for HDDs, SSDs, and NVMe drives.",
        ["Полная диагностика оборудования, датчиков, кэша/памяти и стресс-тест стабильности ПК (официальная пробная/лицензионная версия)."] = "Comprehensive hardware, sensor, cache, and memory diagnostics plus PC stability stress tests (official trial/licensed edition).",
        ["Комплексный стресс-тест CPU, GPU, VRAM, RAM и блока питания с мониторингом ошибок (OCCT Personal)."] = "Comprehensive CPU, GPU, VRAM, RAM, and power supply stress test with error monitoring (OCCT Personal).",
        ["Официальная утилита Passcovery для восстановления паролей PDF-документов с ускорением на GPU (коммерческое ПО)."] = "Official Passcovery utility for recovering PDF document passwords with GPU acceleration (commercial software).",
        ["Официальная утилита Passcovery для восстановления паролей ZIP-архивов с ускорением на CPU/GPU (коммерческое ПО)."] = "Official Passcovery utility for recovering ZIP archive passwords with CPU/GPU acceleration (commercial software).",
        ["Универсальный официальный пакет Passcovery для восстановления паролей Office, PDF, ZIP/RAR и резервных копий."] = "Official Passcovery suite for recovering passwords from Office, PDF, ZIP/RAR files, and backups.",
        ["Эмулятор Android для Windows от NetEase с аппаратным ускорением и высокой частотой кадров."] = "NetEase Android emulator for Windows with hardware acceleration and high frame rates.",
        ["Лёгкий портативный WebSocket-прокси для стабильного подключения Telegram Desktop (GitHub Flowseal/tg-ws-proxy)."] = "Lightweight portable WebSocket proxy for reliable Telegram Desktop connectivity (GitHub Flowseal/tg-ws-proxy).",
        ["Свободная программа для записи экрана, захвата видео и онлайн-трансляций."] = "Free software for screen recording, video capture, and live streaming.",
        ["Свободный видеоконвертер и транскодер с поддержкой NVENC, QSV, VCN, x264, x265 и AV1."] = "Free video converter and transcoder supporting NVENC, QSV, VCN, x264, x265, and AV1.",
        ["Кроссплатформенный бенчмарк производительности CPU (и GPU в 2024+) от Maxon."] = "Cross-platform CPU (and, since 2024, GPU) performance benchmark by Maxon.",
        ["Инструмент для создания мультизагрузочной USB-флешки с ISO/WIM/IMG/VHD(x)/EFI."] = "Tool for creating multiboot USB drives with ISO/WIM/IMG/VHD(x)/EFI files.",
        ["Ошибка"] = "Error", ["Ошибка сохранения"] = "Save error", ["Только Installer (нет Portable)"] = "Installer only (no Portable version)",
        ["Есть Portable-версия"] = "Portable version available", ["Добавить в каталог"] = "Add to catalog",
        ["Не удалось открыть ссылку."] = "Could not open the link.", ["Ошибка загрузки."] = "Download failed.",
        ["Проверка SHA-256 и цифровой подписи Windows..."] = "Verifying SHA-256 and Windows digital signature...",
        ["Заблокировано · {blockReason}"] = "Blocked · {blockReason}", ["Не удалось сохранить профили."] = "Could not save profiles.",
        ["Не удалось обновить apps.json: {err}"] = "Could not update apps.json: {err}", ["Не указано"] = "Not specified",
        ["Не найден на USB"] = "Not found on USB", ["Только интерактивный режим"] = "Interactive mode only",
        ["В очереди"] = "Queued", ["Ожидает в очереди"] = "Waiting in queue", ["Выполняется..."] = "Running...", ["Успешно"] = "Succeeded",
        ["Копирование Portable-папки на рабочий стол..."] = "Copying Portable folder to the Desktop...",
        ["Перезагрузка"] = "Reboot required", ["Запущено*"] = "Launched*", ["Пропущено"] = "Skipped",
        ["Отменено"] = "Cancelled", ["Остановлено"] = "Stopped", ["Заблокировано"] = "Blocked"
    };

    private static string _language = "ru-RU";
    public static event EventHandler? LanguageChanged;
    public static string Language => _language;
    public static bool IsEnglish => _language.StartsWith("en", StringComparison.OrdinalIgnoreCase);

    public static void SetLanguage(string? language)
    {
        string normalized = string.Equals(language, "en-US", StringComparison.OrdinalIgnoreCase) ||
                            string.Equals(language, "en", StringComparison.OrdinalIgnoreCase)
            ? "en-US"
            : "ru-RU";
        if (string.Equals(_language, normalized, StringComparison.OrdinalIgnoreCase)) return;
        _language = normalized;
        LanguageChanged?.Invoke(null, EventArgs.Empty);
        if (Application.Current is { } app)
        {
            // Applying translated content can synchronously close or create dialogs. Iterate
            // a stable snapshot instead of the live WindowCollection.
            Window[] windows = app.Windows.Cast<Window>().ToArray();
            foreach (Window window in windows)
            {
                if (ReferenceEquals(window.Dispatcher, app.Dispatcher) && !window.Dispatcher.HasShutdownStarted)
                    ApplyToWindow(window);
            }
        }
    }

    public static string ProgramTypeLabel(LumaToolKit.Core.Models.ProgramType type) => Translate(type switch
    {
        LumaToolKit.Core.Models.ProgramType.Installer => "Установщик",
        LumaToolKit.Core.Models.ProgramType.Package => "Пакет",
        LumaToolKit.Core.Models.ProgramType.System => "Система",
        _ => "Портативная"
    });

    public static string Format(string pattern, params object?[] values) =>
        string.Format(System.Globalization.CultureInfo.GetCultureInfo(IsEnglish ? "en-US" : "ru-RU"), Translate(pattern), values);

    public static string FormatBytes(long bytes) => LumaToolKit.Core.Utilities.ByteSizeFormatter.Format(bytes, IsEnglish);

    public static string Translate(string? russianText)
    {
        if (string.IsNullOrEmpty(russianText) || !IsEnglish) return russianText ?? string.Empty;
        if (russianText.Contains('\n'))
        {
            string newline = russianText.Contains("\r\n", StringComparison.Ordinal) ? "\r\n" : "\n";
            return string.Join(newline, russianText.Split('\n').Select(line => Translate(line.TrimEnd('\r'))));
        }
        lock (TranslationCache)
        {
            if (TranslationCache.TryGetValue(russianText, out string? cached)) return cached;
        }
        if (English.TryGetValue(russianText, out string? english)) return Cache(russianText, english);

        Match tweakSummary = Regex.Match(russianText, @"^Нативные твики: (\d+) из (\d+) активны \(доступно для проверки: (\d+)\)\. (.+)$");
        if (tweakSummary.Success)
            return $"Native tweaks: {tweakSummary.Groups[1].Value} of {tweakSummary.Groups[2].Value} active (available for checking: {tweakSummary.Groups[3].Value}). {Translate(tweakSummary.Groups[4].Value)}";
        Match tweakActive = Regex.Match(russianText, @"^(\d+) активных$");
        if (tweakActive.Success) return $"{tweakActive.Groups[1].Value} active";
        Match tweakBackup = Regex.Match(russianText, @"^Резервная копия: (\d+) значений и служб, (\d+) состояний питания(?<legacy>\. Старый непривязанный бэкап сохранён отдельно\.)?$");
        if (tweakBackup.Success)
            return $"Backup: {tweakBackup.Groups[1].Value} values and services, {tweakBackup.Groups[2].Value} power states" +
                (tweakBackup.Groups["legacy"].Success ? ". The old unbound backup was saved separately." : "");


        Match catalogCount = Regex.Match(russianText, @"^Показано (\d+) из (\d+) программ профиля (.+)$");
        if (catalogCount.Success)
            return $"Showing {catalogCount.Groups[1].Value} of {catalogCount.Groups[2].Value} apps in profile {catalogCount.Groups[3].Value}";
        Match scriptsCount = Regex.Match(russianText, @"^Папка \.\./Scripts/ \((\d+) файлов\)$");
        if (scriptsCount.Success) return $"../Scripts/ folder ({scriptsCount.Groups[1].Value} files)";
        Match manageCount = Regex.Match(russianText, @"^Полный каталог: (\d+) записей \(Shared, Basic, Advanced\) · относительные пути$");
        if (manageCount.Success) return $"Full catalog: {manageCount.Groups[1].Value} entries (Shared, Basic, Advanced) · relative paths";

        Match settingsMessage = Regex.Match(russianText, @"^Не удалось (обновить|сохранить) apps\.json: (.+)$");
        if (settingsMessage.Success)
            return $"Could not {(settingsMessage.Groups[1].Value == "обновить" ? "update" : "save")} apps.json: {settingsMessage.Groups[2].Value}";
        settingsMessage = Regex.Match(russianText, @"^Не удалось создать папку: (.+)$");
        if (settingsMessage.Success) return $"Could not create the folder: {settingsMessage.Groups[1].Value}";
        settingsMessage = Regex.Match(russianText, @"^Не удалось очистить историю: (.+)$");
        if (settingsMessage.Success) return $"Could not clear history: {settingsMessage.Groups[1].Value}";
        settingsMessage = Regex.Match(russianText, @"^Для «(.+)» нет локального файла на USB для проверки\.$");
        if (settingsMessage.Success) return $"No local file for “{settingsMessage.Groups[1].Value}” was found on the USB drive for verification.";
        settingsMessage = Regex.Match(russianText, @"^Не удалось выполнить проверку SHA-256 / цифровой подписи для «(.+)»\.$");
        if (settingsMessage.Success) return $"Could not verify the SHA-256 hash / digital signature for “{settingsMessage.Groups[1].Value}”.";
        settingsMessage = Regex.Match(russianText, @"^Путь: (.+)$");
        if (settingsMessage.Success) return $"Path: {settingsMessage.Groups[1].Value}";
        settingsMessage = Regex.Match(russianText, @"^Файл: (.+)$");
        if (settingsMessage.Success) return $"File: {settingsMessage.Groups[1].Value}";
        settingsMessage = Regex.Match(russianText, @"^Поместите файл на USB в папку (.+) или проверьте раздел «Источники»\.$");
        if (settingsMessage.Success) return $"Place the file on the USB drive in the {settingsMessage.Groups[1].Value} folder or check Sources.";
        settingsMessage = Regex.Match(russianText, @"^Не удалось перечислить диски: (.+)$");
        if (settingsMessage.Success) return $"Could not enumerate drives: {settingsMessage.Groups[1].Value}";
        settingsMessage = Regex.Match(russianText, @"^Ошибка: (.+)$");
        if (settingsMessage.Success) return $"Error: {settingsMessage.Groups[1].Value}";
        settingsMessage = Regex.Match(russianText, @"^Файл (.+) не найден рядом с Luma-ToolKit\.exe\.$");
        if (settingsMessage.Success) return $"File {settingsMessage.Groups[1].Value} was not found beside Luma-ToolKit.exe.";
        if (string.Equals(russianText, "Восстановлены параметры по умолчанию. Нажмите «Сохранить» для применения.", StringComparison.Ordinal))
            return "Defaults restored. Click Save to apply.";
        if (string.Equals(russianText, "Не удалось открыть папку.", StringComparison.Ordinal)) return "Could not open the folder.";
        if (string.Equals(russianText, "Все стандартные папки Programs/, Runtimes/ и Scripts/ уже существуют.", StringComparison.Ordinal))
            return "All standard Programs/, Runtimes/, and Scripts/ folders already exist.";
        settingsMessage = Regex.Match(russianText, @"^Создано недостающих папок структуры USB (.+): (\d+)\.$");
        if (settingsMessage.Success) return $"Created {settingsMessage.Groups[2].Value} missing USB folders for version {settingsMessage.Groups[1].Value}.";

        Match portableCopy = Regex.Match(russianText, @"^Скопировано на рабочий стол: (.+)$");
        if (portableCopy.Success) return $"Copied to the Desktop: {portableCopy.Groups[1].Value}";
        portableCopy = Regex.Match(russianText, @"^Не удалось скопировать Portable-папку: (.+)$");
        if (portableCopy.Success) return $"Could not copy the Portable folder: {portableCopy.Groups[1].Value}";

        Match cardTooltip = Regex.Match(russianText, @"^Файл не найден: (.+)$");
        if (cardTooltip.Success) return $"File not found: {cardTooltip.Groups[1].Value}";
        cardTooltip = Regex.Match(russianText, @"^Запустить встроенный в Windows «(.+)»$");
        if (cardTooltip.Success) return $"Launch built-in Windows app “{cardTooltip.Groups[1].Value}”";
        cardTooltip = Regex.Match(russianText, @"^Запустить «(.+)» от имени администратора$");
        if (cardTooltip.Success) return $"Run “{cardTooltip.Groups[1].Value}” as administrator";
        cardTooltip = Regex.Match(russianText, @"^Запустить «(.+)» \((.+)\)$");
        if (cardTooltip.Success) return $"Launch “{cardTooltip.Groups[1].Value}” ({cardTooltip.Groups[2].Value})";
        Match argsTooltip = Regex.Match(russianText, @"^Аргументы запуска: (.*)$");
        if (argsTooltip.Success) return $"Launch arguments: {argsTooltip.Groups[1].Value}";

        Match toast = Regex.Match(russianText, @"^Добавлено в очередь: (.+)$");
        if (toast.Success) return $"Added to queue: {toast.Groups[1].Value}";
        toast = Regex.Match(russianText, @"^«(.+)» уже находится в очереди\.$");
        if (toast.Success) return $"{toast.Groups[1].Value} is already in the queue.";
        toast = Regex.Match(russianText, @"^Не удалось открыть папку (.+)\.$");
        if (toast.Success) return $"Could not open folder {toast.Groups[1].Value}.";
        toast = Regex.Match(russianText, @"^Активное хранилище: (.+)$");
        if (toast.Success) return $"Active storage: {toast.Groups[1].Value}";
        toast = Regex.Match(russianText, @"^Ошибка чтения выбранного диска: (.+)$");
        if (toast.Success) return $"Error reading the selected drive: {toast.Groups[1].Value}";
        toast = Regex.Match(russianText, @"^Ошибка онлайн-поиска: (.+)$");
        if (toast.Success) return $"Online search error: {toast.Groups[1].Value}";
        toast = Regex.Match(russianText, @"^Обновлено: (\d+) из (\d+) доступно \((.+)\)\.$");
        if (toast.Success) return $"Updated: {toast.Groups[1].Value} of {toast.Groups[2].Value} available ({toast.Groups[3].Value}).";
        toast = Regex.Match(russianText, @"^На дисках с Programs/ автоматически создано недостающих папок: (\d+)\.$");
        if (toast.Success) return $"Created {toast.Groups[1].Value} missing folders on drives with Programs/.";
        toast = Regex.Match(russianText, @"^Возвращено хранилище USB рядом с Luma-ToolKit\.exe: (.+)$");
        if (toast.Success) return $"Switched back to USB storage beside Luma-ToolKit.exe: {toast.Groups[1].Value}";
        toast = Regex.Match(russianText, @"^«(.+)» уже есть в каталоге apps\.json\.$");
        if (toast.Success) return $"“{toast.Groups[1].Value}” is already in apps.json.";
        toast = Regex.Match(russianText, @"^Добавлено в каталог и sources\.json: (.+)$");
        if (toast.Success) return $"Added to the catalog and sources.json: {toast.Groups[1].Value}";
        toast = Regex.Match(russianText, @"^«(.+)» добавлено в каталог!$");
        if (toast.Success) return $"“{toast.Groups[1].Value}” added to the catalog!";
        toast = Regex.Match(russianText, @"^Запуск «(.+)» уже выполняется\.\.\.$");
        if (toast.Success) return $"“{toast.Groups[1].Value}” is already running...";
        toast = Regex.Match(russianText, @"^Запуск (.+)\.\.\.$");
        if (toast.Success) return $"Launching {toast.Groups[1].Value}...";
        toast = Regex.Match(russianText, @"^Скопировано: (.+)$");
        if (toast.Success) return $"Copied: {toast.Groups[1].Value}";
        toast = Regex.Match(russianText, @"^Добавлено: (.+)$");
        if (toast.Success) return $"Added: {toast.Groups[1].Value}";
        toast = Regex.Match(russianText, @"^Сохранено: (.+)$");
        if (toast.Success) return $"Saved: {toast.Groups[1].Value}";
        toast = Regex.Match(russianText, @"^Удалено из каталога: (.+) \(файлы сохранены\)$");
        if (toast.Success) return $"Removed from catalog: {toast.Groups[1].Value} (files kept)";
        toast = Regex.Match(russianText, @"^Добавлено программ: (\d+)$");
        if (toast.Success) return $"Apps added: {toast.Groups[1].Value}";
        toast = Regex.Match(russianText, @"^Очередь остановится после текущего установщика \(активный процесс не прерывается\)\.$");
        if (toast.Success) return "The queue will stop after the current installer (the active process will not be interrupted).";
        toast = Regex.Match(russianText, @"^«(.+)» возвращена в очередь для повтора\.$");
        if (toast.Success) return $"“{toast.Groups[1].Value}” has been returned to the queue for retry.";
        toast = Regex.Match(russianText, @"^Ошибка: (.+)$");
        if (toast.Success) return $"Error: {toast.Groups[1].Value}";
        toast = Regex.Match(russianText, @"^Применено: (.+)$");
        if (toast.Success) return $"Applied: {toast.Groups[1].Value}";
        toast = Regex.Match(russianText, @"^Восстановлено: (.+)$");
        if (toast.Success) return $"Restored: {toast.Groups[1].Value}";
        toast = Regex.Match(russianText, @"^Ошибка отката: (.+)$");
        if (toast.Success) return $"Rollback error: {toast.Groups[1].Value}";
        toast = Regex.Match(russianText, @"^Ошибка применения твика\.$");
        if (toast.Success) return "Failed to apply tweak.";
        toast = Regex.Match(russianText, @"^Точка восстановления создана\.$");
        if (toast.Success) return "Restore point created.";
        toast = Regex.Match(russianText, @"^Брандмауэр включён\.$");
        if (toast.Success) return "Firewall enabled.";
        toast = Regex.Match(russianText, @"^Настройки сохранены в (.+)\.$");
        if (toast.Success) return $"Settings saved to {toast.Groups[1].Value}.";
        toast = Regex.Match(russianText, @"^Профиль «(.+)»");
        if (toast.Success) return $"Profile “{toast.Groups[1].Value}”" + russianText[toast.Length..];

        Match queueStatus = Regex.Match(russianText, @"^Выполняется очередь \((\d+)\)\.\.\.$");
        if (queueStatus.Success) return $"Running installation queue ({queueStatus.Groups[1].Value})...";
        queueStatus = Regex.Match(russianText, @"^Остановка после «(.+)»\.\.\.$");
        if (queueStatus.Success) return $"Stopping after “{queueStatus.Groups[1].Value}”...";
        queueStatus = Regex.Match(russianText, @"^Выполнение: (\d+) / (\d+) — (.+)$");
        if (queueStatus.Success) return $"Running: {queueStatus.Groups[1].Value} / {queueStatus.Groups[2].Value} — {queueStatus.Groups[3].Value}";
        if (string.Equals(russianText, "Очередь остановлена после текущего установщика", StringComparison.Ordinal)) return "Queue stopped after the current installer";
        if (string.Equals(russianText, "Выполнение очереди завершено", StringComparison.Ordinal)) return "Queue execution completed";
        queueStatus = Regex.Match(russianText, @"^Успешно: (\d+) · Ошибок: (\d+) · Пропущено/остановлено: (\d+)$");
        if (queueStatus.Success) return $"Succeeded: {queueStatus.Groups[1].Value} · Failed: {queueStatus.Groups[2].Value} · Skipped/stopped: {queueStatus.Groups[3].Value}";
        if (string.Equals(russianText, "Остановка после завершения текущего установщика...", StringComparison.Ordinal))
            return "Stopping after the current installer finishes...";

        Match profileSummary = Regex.Match(russianText, @"^Профиль: (.+) · (.+)$");
        if (profileSummary.Success) return $"Profile: {profileSummary.Groups[1].Value} · {profileSummary.Groups[2].Value}";
        Match profileBadge = Regex.Match(russianText, @"^Профиль: (.+)$");
        if (profileBadge.Success) return $"Profile: {profileBadge.Groups[1].Value}";
        Match silentArgs = Regex.Match(russianText, @"^Тихая: (.+)$");
        if (silentArgs.Success) return $"Silent: {silentArgs.Groups[1].Value}";
        Match numericResult = Regex.Match(russianText, @"^(Отмечены рекомендуемые программы|Отмечены программы с найденными файлами) \((\d+)\)\.$");
        if (numericResult.Success)
        {
            string description = numericResult.Groups[1].Value.StartsWith("Отмечены рекомендуемые", StringComparison.Ordinal)
                ? "Recommended apps selected"
                : "Apps with available files selected";
            return $"{description} ({numericResult.Groups[2].Value}).";
        }

        Match storagePath = Regex.Match(russianText, @"^Активная папка Programs: (.+?) \(внешний диск; apps\.json остаётся относительным\)$");
        if (storagePath.Success) return $"Active Programs folder: {storagePath.Groups[1].Value} (external drive; apps.json paths stay relative)";
        Match launcherPath = Regex.Match(russianText, @"^Активная папка Programs: (.+?) \(рядом с Luma-ToolKit\.exe\)$");
        if (launcherPath.Success) return $"Active Programs folder: {launcherPath.Groups[1].Value} (next to Luma-ToolKit.exe)";

        if (russianText.StartsWith("Свободно ", StringComparison.OrdinalIgnoreCase) && russianText.Contains(" из ", StringComparison.Ordinal))
            return "Free " + russianText["Свободно ".Length..].Replace(" из ", " of ", StringComparison.Ordinal);
        return Cache(russianText, russianText);
    }

    private static string Cache(string source, string translated)
    {
        lock (TranslationCache)
        {
            if (TranslationCache.Count > 2048) TranslationCache.Clear();
            TranslationCache[source] = translated;
        }
        return translated;
    }

    public static void ApplyToWindow(Window window)
    {
        if (window is null) return;
        window.Language = System.Windows.Markup.XmlLanguage.GetLanguage(IsEnglish ? "en-US" : "ru-RU");
        TranslateProperty(window, Window.TitleProperty, window.Title);
        ApplyRecursive(window, new HashSet<DependencyObject>(ReferenceEqualityComparer.Instance));
    }

    public static void ApplyToElement(DependencyObject node)
    {
        if (!IsEnglish && !OriginalText.TryGetValue(node, out _)) return;
        TranslateElement(node);
    }

    private static void TranslateElement(DependencyObject node)
    {
        switch (node)
        {
            case TextBlock textBlock:
                TranslateProperty(textBlock, TextBlock.TextProperty, textBlock.Text);
                Inline[] inlineSnapshot = textBlock.Inlines.ToArray();
                foreach (Inline inline in inlineSnapshot)
                {
                    if (inline is Run run) TranslateProperty(run, Run.TextProperty, run.Text);
                }
                break;
            case AccessText accessText:
                TranslateProperty(accessText, AccessText.TextProperty, accessText.Text);
                break;
            case HeaderedItemsControl headeredItems:
                if (headeredItems.Header is string itemsHeader) TranslateProperty(headeredItems, HeaderedItemsControl.HeaderProperty, itemsHeader);
                break;
            case HeaderedContentControl headered:
                if (headered.Header is string header) TranslateProperty(headered, HeaderedContentControl.HeaderProperty, header);
                if (headered.Content is string content) TranslateProperty(headered, ContentControl.ContentProperty, content);
                break;
            case ContentControl contentControl when contentControl.Content is string controlContent:
                TranslateProperty(contentControl, ContentControl.ContentProperty, controlContent);
                break;
        }

        if (node is FrameworkElement frameworkElement)
        {
            if (frameworkElement.ToolTip is string toolTip)
            {
                TranslateProperty(frameworkElement, FrameworkElement.ToolTipProperty, toolTip);
            }
            if (frameworkElement is TextBox && frameworkElement.Tag is string tag)
                TranslateProperty(frameworkElement, FrameworkElement.TagProperty, tag);
            string automationName = System.Windows.Automation.AutomationProperties.GetName(frameworkElement);
            if (!string.IsNullOrEmpty(automationName))
                TranslateProperty(frameworkElement, System.Windows.Automation.AutomationProperties.NameProperty, automationName);
            string helpText = System.Windows.Automation.AutomationProperties.GetHelpText(frameworkElement);
            if (!string.IsNullOrEmpty(helpText))
                TranslateProperty(frameworkElement, System.Windows.Automation.AutomationProperties.HelpTextProperty, helpText);
        }
    }

    private static void ApplyRecursive(DependencyObject node, HashSet<DependencyObject> visited)
    {
        if (!visited.Add(node)) return;
        TranslateElement(node);
        object[] logicalChildren;
        try
        {
            logicalChildren = LogicalTreeHelper.GetChildren(node).Cast<object>().ToArray();
        }
        catch (InvalidOperationException)
        {
            // A binding/template update can rebuild the logical tree while localization runs.
            logicalChildren = [];
        }
        foreach (object child in logicalChildren)
        {
            if (child is DependencyObject dependencyObject) ApplyRecursive(dependencyObject, visited);
        }

        if (node is Visual or System.Windows.Media.Media3D.Visual3D)
        {
            int count;
            try { count = VisualTreeHelper.GetChildrenCount(node); }
            catch { count = 0; }
            for (int i = 0; i < count; i++)
            {
                DependencyObject child;
                try { child = VisualTreeHelper.GetChild(node, i); }
                catch { continue; }
                ApplyRecursive(child, visited);
            }
        }
    }

    private static void TranslateProperty(DependencyObject target, DependencyProperty property, string current)
    {
        // Bound values are translated by their view-model getters. Never replace a live binding with a localized local value.
        if (BindingOperations.IsDataBound(target, property)) return;
        OriginalValues saved = OriginalText.GetValue(target, _ => new OriginalValues());
        if (!saved.Values.TryGetValue(property, out string? original) ||
            saved.Rendered.TryGetValue(property, out string? previous) && !string.Equals(current, previous, StringComparison.Ordinal))
        {
            original = current;
            saved.Values[property] = original;
        }

        string translated = Translate(original);
        saved.Rendered[property] = translated;
        if (!string.Equals(current, translated, StringComparison.Ordinal))
        {
            target.SetCurrentValue(property, translated);
        }
    }
}
