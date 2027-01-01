# Luma Converter · LTK 5.0.0

## Начало работы
Откройте «Инструменты → Конвертер», перетащите файлы и выберите формат в строке. Кнопка «Для всех» появляется при наличии общего формата. Выберите папку или оставьте вывод рядом с оригиналом. Префикс добавляется к имени результата. При совпадении имён создаётся нумерованная копия. Пауза действует между заданиями. При отмене незавершённый временный результат удаляется.

LTK Full загружает нужные пакеты после подтверждения. Интернет нужен при первой подготовке отсутствующего модуля. Для подготовки всей библиотеки нажмите «Загрузить все модули». LTK Offline содержит модули и файл Modules/Offline.flag, который запрещает их сетевую дозагрузку. Распакуйте всю папку PortableLauncher. Обычные сетевые функции LTK, включая поиск и обновления, остаются отдельными функциями. Носитель с модулями можно использовать повторно. Требуется доступная для записи локальная временная папка и место для результата.

Конвертер обрабатывает файлы локально с правами текущего пользователя. Архивы движков проверяются по встроенному списку SHA-256 и распаковываются во временную папку сеанса. Отдельная установка Python, FFmpeg или Office не требуется. Повреждённый архив замените проверенной копией из того же выпуска. Для повторной загрузки Full уберите повреждённый файл из Modules/Converter при закрытом LTK. Не открывайте файлы неизвестного происхождения. Процесс конвертера не является изолированной виртуальной машиной.

## Форматы и ограничения
- Изображения. PNG, JPEG, WebP, BMP, TIFF, GIF, AVIF, HEIC, ICO и TGA. Для ряда форматов доступно только чтение. Обычная конвертация берёт первый кадр. Ширина 0 сохраняет исходные размеры, заданная ширина уменьшает крупные изображения. ICO формируется из квадратного холста. Удаление метаданных зависит от кодека.
- Медиа. FFmpeg извлекает звук и перекодирует локальные видео. Поддержка конкретного файла зависит от его потоков и кодеков. Для H.264 можно запросить ускорение NVENC, QSV или AMF с возвратом к CPU. CPU определяет число потоков у поддерживающих эту настройку движков, но не ограничивает процент загрузки. Качество действует на поддерживаемые кодеки. Режим кадров создаёт ZIP с JPEG, максимум 500 кадров. При FPS 0 в этом режиме берётся один кадр в секунду.
- Документы. Текстовые DOCX, Markdown, HTML, TXT и PDF. Сохраняется текстовое содержимое без точной вёрстки. Из PDF в JPG или PNG экспортируется первая страница. Для сканов получите изображение и выберите TXT. Объединяйте отдельно PDF или отдельно изображения в порядке очереди. Режим разделения создаёт ZIP со страницами PDF, максимум 2000.
- Таблицы. CSV и TSV в UTF-8, активный лист XLSX, JSON-массив записей. Формулы не пересчитываются. Табличный экспорт защищает от интерпретации начальных управляющих символов как формул. XML преобразуется в JSON-дерево, JSON в XML по структуре приложения. YAML обрабатывается в безопасном режиме.
- Архивы. ZIP, TAR, TGZ и создание 7Z. Для переупаковки лимит 1 ГиБ и 10000 файлов, для члена выходного 7Z до 128 МиБ. Сборка ZIP из очереди использует уникальные имена без каталогов.
- OCR. Изображение → TXT, Tesseract с языками rus и eng. Звук или видео → TXT через Whisper tiny ONNX, отрезками по 25 секунд. Доступен выбор русского, английского или автоматического режима. Проверяйте результат вручную.
- Электронные книги. EPUB и FB2 с текстовым содержимым без DRM. Обложка, разметка и оглавление исходника не переносятся.
- Модели. OBJ, STL, PLY, GLB и OFF. Переносится геометрия треугольников, без гарантии переноса материалов, единиц, анимаций или сцены. Вход до 256 МиБ.
- Шрифты. TTF и OTF перепаковываются в WOFF или WOFF2. При возврате выбирайте исходный вид контуров. Используйте файлы, на преобразование которых есть разрешение.
- Образы. IMG или RAW с секторами 512 байт → фиксированный VHD и обратно. Динамические диски и VHDX не поддерживаются. ZIP → ISO создаёт диск данных Joliet до 512 МиБ исходных файлов, максимум 5000 записей. ISO → ZIP до 1 ГиБ данных. Загрузочные структуры не копируются. Физические диски не монтируются и не записываются.

## English
Open Tools → Converter. Drop files, choose per-file output formats or use a shared target, then select an output folder and Convert. Files stay local. Existing files are preserved. Pause takes effect after the current item. Full downloads verified modules on request. Offline ships with the engines and does not download converter modules. The main launcher's online features remain separate. Extract the complete folder and keep the Modules directory intact. The first run unpacks the requested engines to a private session directory under the current user's temporary directory. Conversion runs with normal user permissions. Use trusted input files.

Document and ebook conversion uses text extraction. Spreadsheets use the active sheet. PDF image output uses page one. Images use a single frame. Video frame export is capped at 500 frames. Speech recognition uses 25-second segments. Mesh conversion transfers geometry. VHD support is limited to fixed images. Data ISO conversion does not preserve boot structures. Archive, geometry and page count limits apply. See Modules/formats.json for standard conversion pairs and Modules/manifest.json for package names, source URLs and hashes.

## Дополнительные форматы 5.0

- DOC Word 97–2003 без шифрования → текстовая конвертация. Сложные поля и некоторые кодировки могут отображаться неточно.
- XLS → первая таблица. Обратная запись XLS ограничена 65 536 строками и 256 столбцами.
- RAR → ZIP через штатный tar.exe Windows с поддержкой RAR. Один том без пароля и ссылок, до 1 ГиБ. Создания RAR нет.
- MOBI → текст и электронные книги. Поддержаны записи без сжатия и PalmDOC. DRM, HUFF/CDIC и полная вёрстка KF8 не поддерживаются.
- FBX → OBJ, GLB, STL, PLY, OFF. Переносится треугольная геометрия, а не анимация или материалы.
- QCOW2, VHDX, VMDK ↔ RAW/IMG. Только автономные образы без родителей, шифрования или внешних экстентов, до 128 ГиБ. Для записи требуется размер, кратный 512. Используйте копии. Результаты не проверялись загрузкой в гипервизорах.
- Full получает архивы у поставщиков только после согласия. Перед загрузкой смотрите условия в Modules/manifest.json. Лицензия оболочки может отличаться от лицензии вложенных исполняемых файлов.

Legacy inputs include Word 97–2003 body text, first-sheet XLS, unprotected PalmDOC MOBI, single-volume RAR via Windows tar and FBX triangle geometry. Standalone QCOW2, VHDX and sparse VMDK support conversion to and from sector-aligned raw images up to 128 GiB. Keep backups. Review component terms and source URLs in Modules/manifest.json before downloading.
