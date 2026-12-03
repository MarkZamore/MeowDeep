# Замер плавности Windows Player

Запускайте в PowerShell на рабочем столе Windows с Unity 6000.3.29f1. Для сравнения нужны две рабочие копии игры с одинаковыми ресурсами сцен и установленными зависимостями LAN, Fusion 2.1.4 build 2500 и Photon Voice 2.65 для Fusion. Укажите их пути в первых двух строках. Команды используют один и тот же измеритель для обеих сборок.

```powershell
$baselineSource = Resolve-Path '../MeowDeep-baseline'
$fixedSource = Resolve-Path '.'
$lab = Join-Path ([IO.Path]::GetTempPath()) ('MeowDeep-Perf-' + [guid]::NewGuid().ToString('N'))
foreach ($version in 'base','fixed') {
    $source = if ($version -eq 'base') { $baselineSource } else { $fixedSource }
    $work = Join-Path $lab $version
    ./Tools/NetworkQA/Lan/BuildLanQA.ps1 -SourceRoot $source -Work $work -Performance
    $exe = Join-Path $work 'Player/MeowDeep.exe'
    python Tools/NetworkQA/Performance/run.py $exe --mode internet --output "$lab/$version-natural"
    if ($LASTEXITCODE) { throw 'Ошибка замера Fusion' }
    python Tools/NetworkQA/Performance/run.py $exe --mode internet --delay 150 --output "$lab/$version-impaired"
    if ($LASTEXITCODE) { throw 'Ошибка замера Fusion с задержкой' }
    python Tools/NetworkQA/Performance/run.py $exe --mode solo --output "$lab/$version-solo"
    if ($LASTEXITCODE) { throw 'Ошибка замера соло' }
}
python Tools/NetworkQA/Performance/compare.py $lab Build/Checks/NetworkPerformance
```

Для проверки через европейский сервер-ретранслятор запустите дополнительную сессию и включите её в отчёт.

```powershell
$exe = Join-Path $lab 'fixed/Player/MeowDeep.exe'
python Tools/NetworkQA/Performance/run.py $exe --mode internet --region eu --relay --output "$lab/fixed-relay"
if ($LASTEXITCODE) { throw 'Ошибка проверки Photon Relay' }
python Tools/NetworkQA/Performance/compare.py $lab Build/Checks/NetworkPerformance --include-relay
```

Оба тестовых процесса устанавливают `DisableNATPunchthrough`. Проверка принимает маршрут `Relayed`, подтверждённый клиентом Fusion. [Описание StartGameArgs в документации Photon](https://doc-api.photonengine.com/en/fusion/current/struct_fusion_1_1_start_game_args.html)

`-Performance` копирует проект в новый каталог TEMP, добавляет туда измерители, выбирает официальные отладочные библиотеки Fusion и сверяет SHA256 библиотеки готового QA Player. Релизный экспорт выполняется обычной командой проекта. Для отдельного замера LAN передайте `--mode lan`.

Хост создаёт комнату с одноразовым паролем в регионе `eu`. Оба процесса загружают Floor1 и рендерят Direct3D 11 в окнах 960×540 с ограничением 120 FPS. Сессия записи длится 33 секунды. Сначала игроки стоят 6 секунд, затем по 9 секунд ходят хост, гость и оба игрока. Рабочие каталоги и сохранения у процессов отдельные. При `--delay 150` SDK также добавляет джиттер до 18 мс и потери 1,5 %. Фактический RTT берётся из сессии.

`comparison.json` содержит FPS, перцентили времени кадра, интервалы принятых снимков и перемещения модели относительно предыдущего кадра. CSV сохраняют координаты персонажей и камеры, подтверждения ввода, число повторов предсказания и объём принятого снимка. Метаданные фиксируют устройство, частоту кадров и нагрузку сопутствующих процессов Unity. При запуске на одном ПК результат характеризует именно этот маршрут и совместную нагрузку двух процессов.
