# Сетевые зависимости MeowDeep

Для чистой копии проекта нужны Unity 6000.3.29f1, Python 3.11+ и официальный файл `photon-voice-sdk_v2.65.unitypackage`. На странице издателя войдите в свой аккаунт и выберите **Unity Voice SDK version 2.65** с Photon Realtime 4. [Скачать у Photon](https://www.photonengine.com/sdks#voice)

Перед первым запуском Editor выполните из корня:

```powershell
python Tools/Dependencies/InstallPhoton.py "$env:USERPROFILE/Desktop/photon-voice-sdk_v2.65.unitypackage"
```

Установщик проверяет SHA-256 и извлекает клиент Realtime, аудиокодек Opus, библиотеки Voice и их метаданные в `Game/Assets/Photon`. Это локальная зависимость для разработки. Для проверки отдельной рабочей копии укажите `--project <путь-к-Game>`. Повторный запуск сверяет уже установленные файлы.

Unity Package Manager устанавливает FishNet и Steamworks.NET по манифесту и lock-файлу проекта. LAN использует Tugboat на UDP 7770. В режиме Steam клиент Steam должен быть открыт под учётной записью. Spacewar использует App ID 480. Windows-плагин ранней инициализации собирается скриптом `Game/Assets/KittenFall/Network/Native~/build.cmd` из x64 Native Tools.

Для Photon Cloud игре выделены два клиентских App ID, отдельно для Realtime и Voice. Они заданы в `Game/Assets/KittenFall/Network/Photon/PhotonRoom.cs`. Steam Matchmaking отдаёт приглашённым участникам имя комнаты и регион Photon. Владелец лобби проверяет игровые запросы и билеты Steam. Photon Voice воспроизводит речь у аватара напарника и разделяет живых участников и наблюдателей.

При распространении используется собранный Windows Player. Уведомления из пакета о лицензиях Opus и WebRTC находятся в папке данных сборки. Доступ к исходной поставке SDK предоставляется издателем. [Условия Photon](https://www.photonengine.com/terms/licenseterms)

## Вместимость

В одной игровой партии шесть мест, включая хоста. В Steam каждый участник занимает подключение к Realtime и ещё одно при подключении к Voice. Для созданных приложений выбран бесплатный план разработки на 20 одновременных подключений к каждому сервису. На джеме четыре полных отряда потребуют 24 подключения к каждому сервису, если все используют голос. Для публичного запуска условия и ёмкость обоих приложений проверяют в Photon Dashboard. Соло и LAN работают независимо от этих квот. [Тарифы Realtime](https://www.photonengine.com/realtime/pricing) и [тарифы Voice](https://www.photonengine.com/voice/pricing).
