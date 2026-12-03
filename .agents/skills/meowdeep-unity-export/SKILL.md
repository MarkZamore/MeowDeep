---
name: meowdeep-unity-export
description: Используй при переносе изменённых моделей MeowDeep из Blender в Unity и проверке привязок материалов, коллизий, вложенных префабов и циклов анимации.
---

# Проверка 3D-ресурсов в Unity

Экспорт из внешней папки художника выполняет `Tools/Art/BuildArt.ps1 -Target Models`. Проверять уже сохранённые FBX можно через `-Target Verify`. Проверка заново импортирует семь файлов в чистые сцены Blender и пишет размеры, число треугольников, материалы и имена клипов в `Build/Checks/art-models.json`.

Открой `Game/` в Unity 6000.3.29f1. Сохраняй `.meta` FBX, текстур и материалов. Сборщики префабов ссылаются на их GUID. URP Lit-материалы находятся в `Assets/MeowArt/Materials`, соответствие слотов FBX задаёт `Tools/Art/unity_art.py`.

- Пять моделей этажей лежат в `Assets/MeowdeepLocations/Models/FloorNN.fbx`. Проверь их материалы из `Assets/MeowdeepLocations/Materials`, вложенные префабы и коллизии в `Assets/Rooms/FloorN/Layout.prefab`. После изменения Layout пересобери игровые сцены через `MeowDeep/Rebuild floors from room layouts` и проверь подходы к сундукам и лифтам.
- Для `Watcher.fbx` проверь клипы Idle, Walk, Run, Crouch, Hold, Joy и Sorrow. Импортёр `TravelClipImport` зацикливает позы и движение. Две эмоциональные реакции проигрываются однократно. Для игрока проверь шесть окрасов из `Assets/MeowdeepCats` в гардеробе, а в игровой сцене — движение, присед, прыжок и вытягивание лап.
- У `Assets/MeowArt/Models/Relics.fbx` шесть сеток с именами от `Relic1` до `Relic6`. Их центры используются при креплении к рукам. Проверь форму и цвет предмета на подставке и после подбора.

Для правки самой геометрии и повторной съёмки кадров вернись к [скиллу Blender](../meowdeep-art/SKILL.md).
