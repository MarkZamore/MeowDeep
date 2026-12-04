---
name: meowdeep-art
description: Используй при изменении геометрии, палитры, рига, анимации или сюжетных кадров MeowDeep в Blender. Находит авторский генератор и позволяет воспроизвести проверку модели.
---

# Художественные ресурсы MeowDeep

Во внешней рабочей папке художника открой схемы из `Design` или сцены из `Meowdeep`. Путь задаёт `MEOWDEEP_ART_SOURCE`, по умолчанию используется соседняя папка `../MeowDeep-ArtSource`.

- Модульные декорации для съёмки сюжетных кадров создаёт `Tools/Art/stages.py` во внешней папке художника. Геометрию игровых этажей передаёт художник в FBX.
- `Tools/Art/traveller.py` создаёт риг, веса и семь клипов Watcher для Unity и сцену Wayfarer для иллюстраций во внешнем архиве художника. У кота девять костей, высота до кончика уха около 1,29 м, в Blender он смотрит вдоль -Y. После правки проверь глаза, лапы и хвост в движении.
- Пять моделей артефактов с материалами и картами художника лежат в `Game/Assets/MeowdeepArtifacts`. Генератор `Tools/Art/final_key.py` собирает шестой предмет, финальный ключ. Для атласа `field_studies.py` импортирует все шесть игровых FBX.
- `Tools/Art/plank.py` строит три доски для ям с кольями длиной 3,2, 5,2 и 6,8 м и запекает в палитровом дереве Pine бесшовную текстуру досок с картой нормалей. FBX и обе PNG ложатся в `Game/Assets/MeowArt/Models`, префабы из них собирает `MeowDeep/Rebuild plank prefabs` в Unity. В открытом Blender выполни файл и вызови `build(fresh=False)`, чтобы доски появились в новой сцене.
- Палитра хранится в `Tools/Art/palette.json`. За окраску поверхностей отвечает `paint.py`. Команда `Models` заново записывает исходные сцены моделей, FBX, материалы и их карты. Команда `Cinema` сохраняет прежние иллюстрации финала во внешнем архиве художника.
- Семь иллюстраций вступления хранятся в `Resources/MeowCinema/Intro1.png`–`Intro7.png`. Субтитры и тайминг задаёт `ScreenCinema.cs`. Дорожка `Resources/MeowCinema/Voice/IntroNarration.wav` должна иметь ту же длительность, что и вступление. При замене PNG или WAV сохрани их `.meta`.
- Четыре иллюстрации финала хранятся в `Resources/MeowCinema/Final1.png`–`Final4.png`. Субтитры и тайминг задаёт `ScreenCinema.cs`, озвучка хранится в `Resources/MeowCinema/Voice/FinaleNarration.wav`.

В PowerShell из корня запусти нужный вариант. Скрипт использует Blender 5.3, Python и Pillow. Для портативной установки передай путь параметром `-Blender`.

```powershell
./Tools/Art/BuildArt.ps1 -Target Models
./Tools/Art/BuildArt.ps1 -Target Cinema
./Tools/Art/BuildArt.ps1 -Target Atlas
```

Для проверки существующих файлов достаточно `./Tools/Art/BuildArt.ps1 -Target Verify`. Сопоставь изменённые размеры и силуэты с атласом. Для игровой проверки открой [скилл импорта в Unity](../meowdeep-unity-export/SKILL.md).
