# MeowDeep

Исходники игрового джема ведём в репозитории `MarkZamore/MeowDeep`. Открывай в Unity Hub каталог `Game`. Зафиксированная версия Editor - 6000.3.29f1.

## Название и запуск

В Unity Player Settings поле **Product Name** и отдельный жирный заголовок главного меню должны показывать **MeowDeep** именно в этом регистре. `GameIdentity.Name` связывает меню с настройкой, которую записывает `JamProject.Configure`. При проверке Windows сравни надпись в меню и поле ProductName у `MeowDeep.exe`.

Обычный запуск начинается в Intro. В меню доступны создание игры, подключение, одиночная игра, настройки и выход. Одиночный игрок выбирает забег у стойки в лобби, затем запускает двадцатисекундный отсчёт кубом. На первых четырёх этажах нужно принести местный артефакт к приёмнику. В Казармах нужно заполнить пять гнёзд, забрать ключ, сдать его и дойти до выхода. Сохранение относится к состоянию отряда на входе в этаж.

## Установка из Git

Клонируй проект с установленным Git LFS и выполни `git lfs pull`. Пять файлов `Game/Assets/Textures/Meowdeep/Meowdeep_Stage*.fbx` содержат геометрию игровых помещений. До первого открытия в Unity установи официальный Photon Voice SDK 2.65. Список зависимостей и способ установки в новую копию приведены в [Docs/Dependencies.md](Docs/Dependencies.md). Остальные пакеты восстанавливает Unity Package Manager по `Game/Packages/packages-lock.json`.

```powershell
python Tools/Dependencies/InstallPhoton.py "$env:USERPROFILE/Desktop/photon-voice-sdk_v2.65.unitypackage"
```

## Где менять игру

- [Core](Game/Assets/KittenFall/Core) содержит состояние отряда, выбор слота, чекпоинты, правила переноса артефактов и переходов. Решения о сдаче предмета, здоровье и смене этажа принадлежат хосту. Соло использует ту же сессию.
- [Actors](Game/Assets/KittenFall/Actors) отвечает за управление от первого лица, выносливость, присед, подсадку и наблюдение. В `ActorTuning.cs` собраны параметры, а `WatcherBrain.cs` управляет патрулём и реакцией на световые лучи видимости и шум.
- [UI](Game/Assets/KittenFall/UI), [Cinema](Game/Assets/KittenFall/Cinema) и [Audio](Game/Assets/KittenFall/Audio) отвечают за интерфейс, переходы, музыку и обратную связь. Сочетание Input System и IMGUI требует Active Input Handling = Both. Для фона сетевой сессии включён Run In Background.
- [Network](Game/Assets/KittenFall/Network) содержит два сетевых режима. LAN работает по IPv4 на UDP 7770 через FishNet/Tugboat и использует Unity Microphone. В Steam лобби и приглашения ведёт Steam Matchmaking, игровые сообщения передаёт Photon Realtime, голос обрабатывает Photon Voice. Для прототипа Steam использует App ID 480. Для проверки Photon нужен доступ в интернет.
- [World](Game/Assets/KittenFall/World) отображает артефакты и состояние выходов по данным сессии. [WorldAuthor.cs](Game/Assets/KittenFall/Editor/WorldAuthor.cs) размещает игровые станции, точки рождения и запекает навигацию. [StageKits.cs](Game/Assets/KittenFall/Editor/StageKits.cs) собирает комнаты из модулей. Сохранённые сцены и префабы редактируются в обычном Unity Editor. Полная регенерация заново записывает эти сцены и префабы, поэтому перед ней учитывай ручные изменения.
- После правки комнат выбери `MeowDeep/Rebuild floors from room layouts`. Команда собирает пять сцен из сохранённых Layout и оставляет предыдущие сцены с навигацией в `Build/SceneBackups`.
- Для обновления проходов на одном этаже открой его сцену, выполни `MeowDeep/Bake navigation for active floor` и сохрани сцену.
- [Справка по консоли](Docs/Console.md) описывает F10, полигон Lab, диагностику ИИ и запись камеры.

## Blender и исходная графика

Перед любой 3D-правкой читай [blender-core](.agents/skills/blender-core/SKILL.md). Через его таблицу подбери профильный скилл, например по ригу или UV. В репозитории лежат все 28 готовых скиллов EL4CTEO. Их происхождение зафиксировано в [файле ревизии](.agents/skills/blender-skills.version), условия - в [лицензии MIT](.agents/skills/LICENSE.blender-skills).

Для изменения собственных ресурсов игры используй [meowdeep-art](.agents/skills/meowdeep-art/SKILL.md), для импорта в Unity и проверки геометрии - [meowdeep-unity-export](.agents/skills/meowdeep-unity-export/SKILL.md). Художники хранят сцены Blender и атласы вне Git. По умолчанию инструменты используют соседний каталог `../MeowDeep-ArtSource`; другой путь задаётся переменной `MEOWDEEP_ART_SOURCE`. Готовые ресурсы интегрируй прямо в `Game/Assets`, сохраняя GUID существующих ассетов. Генераторы собственных материалов, ригов, реквизита и слайдов находятся в `Tools/Art`. Музыку и игровые звуки создаёт `Tools/Audio/compose.py`.

```powershell
./Tools/Art/BuildArt.ps1 -Target Verify
```

## Сборка, проверки и выпуск

Запускай команды из корня в PowerShell. Профиль `Game/Assets/KittenFall/Windows x64.asset` содержит девять игровых сцен. Для сборки достаточно сохранённых сцен и импортированных ресурсов. Пересборку авторских сцен запускай при изменении генераторов командой `./Tools/Build.ps1 Author`.

```powershell
./Tools/Build.ps1 EditTests
./Tools/Build.ps1 PlayTests
./Tools/Build.ps1 Windows
python Tools/Release/package_win64.py pack Build/Win64 Build/MeowDeep-Win64-prerelease-1.zip
```

Для графических Play Mode-проверок нужен рабочий стол Windows. Отчёты Unity ищи в `Build/Checks`. Паковщик запускает MSVC x64, переносит иконку и сведения о версии в точку входа, сверяет состав Player. Упаковывай свежий экспорт до его первого запуска. Для проверки распакуй ZIP в пустую доступную для записи папку и запусти EXE. Настройки, слоты, логи и видео создаются в `UserData` рядом с ним.

Завершённые изменения храни в Git вместе с `.meta`. Для командных правок начинай ветку `feature-<логин>-<номер>` от актуальной `main`. Собирай итоговый коммит в чистой копии. С номером нового prerelease обнови имя ZIP и тег, скачай опубликованный файл отдельно и сверь его с локальным архивом.

```powershell
python Tools/Release/package_win64.py verify <локальный-архив> <скачанный-архив>
```
