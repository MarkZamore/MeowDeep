---
name: meowdeep-unity-export
description: Используй при переносе изменённых моделей MeowDeep из Blender в Unity и проверке привязок материалов, коллизий, вложенных префабов и циклов анимации.
---

# Проверка 3D-ресурсов в Unity

Экспорт из внешней папки художника выполняет `Tools/Art/BuildArt.ps1 -Target Models`. Проверять уже сохранённые FBX можно через `-Target Verify`. Проверка заново импортирует модели этажей, артефактов, ключа, сундука и стража в чистые сцены Blender и пишет размеры, число треугольников, материалы и имена клипов в `Build/Checks/art-models.json`.

Открой `Game/` в Unity 6000.3.29f1. Сохраняй `.meta` FBX, текстур и материалов. Сборщики префабов ссылаются на их GUID. URP Lit-материалы стража и финального ключа находятся в `Assets/MeowArt/Materials`, соответствие их слотов FBX задаёт `Tools/Art/unity_art.py`.

- Пять моделей этажей лежат в `Assets/MeowdeepLocations/Models/FloorNN.fbx`. Проверь их материалы из `Assets/MeowdeepLocations/Materials`, вложенные префабы и коллизии в `Assets/Rooms/FloorN/Layout.prefab`. После изменения Layout пересобери игровые сцены через `MeowDeep/Rebuild floors from room layouts` и проверь подходы к сундукам и лифтам.
- Для `Watcher.fbx` проверь клипы Idle, Walk, Run, Crouch, Hold, Joy и Sorrow. Импортёр `TravelClipImport` зацикливает позы и движение. Две эмоциональные реакции проигрываются однократно. Для игрока проверь шесть окрасов из `Assets/MeowdeepCats` в гардеробе, а в игровой сцене — движение, присед, прыжок и вытягивание лап.
- Игровые префабы `Assets/Artifacts/Relic1.prefab`–`Relic5.prefab` используют модели из `Assets/MeowdeepArtifacts` в порядке Furnace, Bell, Jester, Anchor, Eye. URP-материал и четыре карты каждого предмета лежат рядом с FBX. Шестой префаб использует сетку `Relic6` из `Assets/MeowArt/Models/FinalKey.fbx`. Проверь размер, ориентацию и материалы в лапах, на стойке и в гнёздах Казарм.

Для правки самой геометрии и повторной съёмки кадров вернись к [скиллу Blender](../meowdeep-art/SKILL.md).
