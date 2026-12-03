using System;
using System.IO;
using System.Net;
using System.Net.Sockets;
using System.Text;
using UnityEngine;

namespace MeowDeep
{
    public sealed partial class GameScreen
    {
        NetworkMode networkMode;
        LobbyInfo selectedRoom;
        string roomName = "", roomPassword = "", draftName = "", catalogLocation = "";

        static string NetworkLabel(NetworkMode mode) => mode == NetworkMode.Lan ? "Локальная сеть" : "Интернет";

        void OpenName()
        {
            draftName = GameSettings.Data.playerName ?? "";
            notice = "";
            Show(ScreenPage.Name);
        }

        void NameForm()
        {
            bool rename = GameSettings.Data.nameConfirmed;
            Panel(rename ? "Сменить имя" : "Придумайте себе имя :3", 310);
            Field("playerName", "Имя игрока", ref draftName, 256);
            Note(Time.unscaledTime < notifyUntil && notice.Length > 0 ? notice : "От 1 до 32 видимых символов.", 45);
            ActionRow("confirmName", rename ? "Сохранить имя" : "Продолжить", () =>
            {
                try
                {
                    if (!GameSettings.ConfirmPlayerName(draftName))
                    {
                        Notify("Введите имя длиной от 1 до 32 видимых символов.");
                        return;
                    }
                }
                catch (Exception error) when (error is IOException || error is UnauthorizedAccessException)
                {
                    Notify("Не удалось сохранить имя. " + error.Message);
                    return;
                }
                RadioLink.RenameLocal();
                Show(rename ? ScreenPage.Settings : ScreenPage.Main);
            });
            ActionRow("back", rename ? "Отмена" : "Выход", Back);
        }

        void OpenNetwork(NetworkMode mode)
        {
            networkMode = mode;
            selectedRoom = null;
            roomPassword = "";
            roomName = GameSettings.Data.playerName;
            catalogLocation = mode == NetworkMode.Lan ? "" : GameSettings.Data.region;
            notice = "";
            lobbyPage = 0;
            Show(guest ? ScreenPage.Catalog : ScreenPage.Create);
            if (guest) RefreshCatalog();
        }

        void Region()
        {
            Field("region", "Код региона", ref GameSettings.Data.region, 24);
            Note("Оставьте поле пустым для автоматического выбора региона.", 31);
        }

        void CreateForm()
        {
            bool internet = networkMode == NetworkMode.Internet;
            Panel("Создать лобби · " + NetworkLabel(networkMode), internet ? 464 : 396);
            Field("roomName", "Название лобби", ref roomName, 256);
            Field("password", "Пароль", ref roomPassword, 128, true);
            Note("До 6 игроков. Оставьте пароль пустым для открытого лобби.", 42);
            if (internet) Region();
            Note(FormStatus(), 45);
            ActionRow("create", "Создать", () =>
            {
                if (!GameSettings.TryPlayerName(roomName, out var name))
                {
                    Notify("Введите название лобби длиной от 1 до 32 видимых символов.");
                    return;
                }
                if (!PasswordFits()) return;
                string location = internet ? NormalizeRegion() : null;
                BeginConnection(() => RadioLink.Host(networkMode, name, roomPassword, location));
            });
            ActionRow("back", "Назад", Back);
        }

        bool PasswordFits()
        {
            if (Encoding.UTF8.GetByteCount(roomPassword) <= 64) return true;
            Notify("Пароль слишком длинный. Максимум 64 байта в UTF-8.");
            return false;
        }

        string NormalizeRegion()
        {
            var prefs = GameSettings.Data;
            return prefs.region = (prefs.region ?? "").Trim().ToLowerInvariant();
        }

        void RefreshCatalog()
        {
            notice = "";
            lobbyPage = 0;
            RadioLink.Browse(networkMode, catalogLocation);
        }

        void SearchLanAddress()
        {
            string address = (GameSettings.Data.hostAddress ?? "").Trim();
            if (!IPAddress.TryParse(address, out var ip) || ip.AddressFamily != AddressFamily.InterNetwork ||
                ip.ToString() != address)
            {
                Notify("Введите полный IPv4-адрес хоста, например 192.168.1.20.");
                return;
            }
            GameSettings.Data.hostAddress = catalogLocation = address;
            GameSettings.Save();
            RefreshCatalog();
        }

        static string RoomDetails(LobbyInfo room)
        {
            return NetworkLabel(room.mode) + "   ·   " + RadioLink.Clean(room.stage) + "   ·   " +
                   room.players + " / " + room.capacity + "   ·   " + RadioLink.Clean(room.location);
        }

        void RoomRow(LobbyInfo room)
        {
            string id = "room/" + room.id;
            var row = Row(61);
            Action select = () =>
            {
                if (room.players >= room.capacity)
                {
                    Notify("Все места заняты.");
                    return;
                }
                selectedRoom = room;
                roomPassword = "";
                if (room.locked) { notice = ""; Show(ScreenPage.Password); }
                else BeginConnection(() => RadioLink.Join(room, ""));
            };
            Register(id, row, select);
            bool active = focused == id;
            Box(row, active ? Brass : Muted);
            Box(new Rect(row.x+2,row.y+2,row.width-4,row.height-4), Ink);
            float x = row.x + 12;
            if (room.locked)
            {
                // A drawn lock stays legible in the bundled font on every Windows locale.
                Box(new Rect(x+3,row.y+10,9,10), Brass);
                Box(new Rect(x+5,row.y+12,5,7), Ink);
                Box(new Rect(x,row.y+17,15,11), Brass);
                x += 23;
            }
            Text(new Rect(x,row.y+3,row.xMax-x-10,29), RadioLink.Clean(room.name), 21, Paper, TextAnchor.MiddleLeft, true);
            Text(new Rect(row.x+12,row.y+31,row.width-24,25), RoomDetails(room), 16, Muted);
            if (GUI.Button(row,GUIContent.none,GUIStyle.none)) Click(select);
        }

        void Catalog()
        {
            bool lan = networkMode == NetworkMode.Lan;
            Panel("Найти лобби · " + NetworkLabel(networkMode), 640);
            if (lan)
            {
                Field("ipv4", "IPv4 хоста / VPN", ref GameSettings.Data.hostAddress, 15);
                var row = Row();
                var half = (row.width - 8) / 2;
                Button(new Rect(row.x,row.y,half,row.height), "nearby", "Найти в локальной сети", () => { catalogLocation = ""; RefreshCatalog(); });
                Button(new Rect(row.x+half+8,row.y,half,row.height), "byAddress", "Найти по адресу", SearchLanAddress);
            }
            else
            {
                Region();
                ActionRow("refresh", "Обновить список", () =>
                {
                    catalogLocation = NormalizeRegion();
                    GameSettings.Save();
                    RefreshCatalog();
                });
            }
            var rooms = RadioLink.Rooms;
            int count = rooms?.Count ?? 0;
            const int perPage = 3;
            int pages = Mathf.Max(1,(count + perPage - 1) / perPage);
            lobbyPage = Mathf.Clamp(lobbyPage,0,pages-1);
            if (count == 0) Note("Пока нет доступных лобби.", 54);
            for (int i = lobbyPage * perPage; i < Mathf.Min(count,(lobbyPage+1)*perPage); i++) RoomRow(rooms[i]);
            if (pages > 1) ActionRow("more", "Страница " + (lobbyPage+1) + " из " + pages + "   ›",
                () => lobbyPage = (lobbyPage+1) % pages);
            Note(FormStatus(), 55);
            ActionRow("back", "Назад", Back);
        }

        void PasswordForm()
        {
            Panel("Закрытое лобби", 350);
            Note(RadioLink.Clean(selectedRoom.name));
            Field("joinPassword", "Пароль лобби", ref roomPassword, 128, true);
            Note(FormStatus(), 48);
            ActionRow("join", "Присоединиться", () =>
            {
                if (PasswordFits()) BeginConnection(() => RadioLink.Join(selectedRoom,roomPassword));
            });
            ActionRow("back", "Назад", Back);
        }
    }
}
