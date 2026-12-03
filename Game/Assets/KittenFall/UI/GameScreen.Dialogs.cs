using System;
using System.Globalization;
using UnityEngine;

namespace MeowDeep
{
    public sealed partial class GameScreen
    {
        int lobbyPage;
        void Dialog()
        {
            switch (page)
            {
                case ScreenPage.Transport:
                    Panel(guest?"Присоединиться к игре":"Создать игру",245);
                    ActionRow("lan","Локальная сеть",()=>Show(ScreenPage.Lan));
                    ActionRow("steam","Steam",()=>{
                        Show(ScreenPage.Steam); lobbyPage=0; RadioLink.BrowseSteam(guest);
                    });
                    ActionRow("back","Назад",Back); break;
                case ScreenPage.Lan: LanForm(); break;
                case ScreenPage.Steam: SteamForm(); break;
                case ScreenPage.Connecting:
                    Panel("Подключение",217);
                    Note(string.IsNullOrWhiteSpace(RadioLink.Status)?"Устанавливаем соединение...":RadioLink.Clean(RadioLink.Status),60);
                    ActionRow("cancel","Отменить",Back); break;
                case ScreenPage.Pause: PauseMenu(); break;
                case ScreenPage.Peers: PeerLevels(); break;
                case ScreenPage.Addresses: NetworkDetails(); break;
                case ScreenPage.Slots: Slots(); break;
                case ScreenPage.Run: RunOptions(); break;
                case ScreenPage.Overwrite:
                    Panel("Заменить сохранение?",267);
                    Note("Прежний забег в слоте "+selectedSlot+" будет заменён, и спуск начнётся сразу.",60);
                    ActionRow("replace","Начать новый забег",()=>Pick(false,true));
                    ActionRow("back","Назад",Back); break;
                case ScreenPage.Colors: Wardrobe(); break;
                case ScreenPage.Shop: Shop(); break;
                case ScreenPage.Settings: SettingsPanel(); break;
                case ScreenPage.Quit:
                    Panel("Выйти из игры?",207);
                    ActionRow("cancel","Остаться",Back);
                    ActionRow("confirm","Выйти",()=>{ GameSettings.Save(); Application.Quit(); }); break;
                case ScreenPage.Leave:
                    Panel("Покинуть экспедицию?",222);
                    ActionRow("stay","Продолжить игру",Back);
                    ActionRow("leave","Выйти в главное меню",()=>{ Expedition.I.Leave(); }); break;
            }
        }
        void Shop()
        {
            var goods=ShopCatalog.Items;
            Panel(ShopCatalog.Title,71+48+goods.Length*48+52+48+22);
            Note("Монеты:  "+ShopCatalog.Coins,42);
            for(int i=0;i<goods.Length;i++)
            {
                var item=goods[i];
                ActionRow("item"+i,item.name+"     "+item.price+" "+ShopCatalog.Currency,
                    ()=>Notify(ShopCatalog.Coins>=item.price?"Покупки пока не подключены.":"Не хватает монет."));
            }
            Note(Time.unscaledTime<notifyUntil?notice:"Выберите товар.",46);
            ActionRow("back","Закрыть",Back);
        }
        // Placeholder wardrobe: the panel sits on the left, the cat is shown on the right.
        static readonly string[] Furs={"Серый","Чёрный"};
        void Wardrobe()
        {
            float width=Mathf.Min(460,canvas.width*.42f);
            Panel("Выберите цвет котика",71+42+6+Furs.Length*48+48+22,40,width,false);
            Note("Котик справа показывает выбранный цвет.",42);
            int current=Local?.color??0;
            for(int i=0;i<Furs.Length;i++)
            {
                int fur=i;
                ActionRow("fur"+i,Furs[i]+(current==i?"     (выбран)":""),()=>Expedition.I.ChooseColor(fur));
            }
            ActionRow("back","Готово",Back);
        }
        void BeginConnection(Action start)
        {
            GameSettings.Save();
            connectionFrom=page; connectionBusy=false; Show(ScreenPage.Connecting);
            start();
            connectionBusy=RadioLink.Busy;
        }
        void LanForm()
        {
            var prefs=GameSettings.Data;
            Panel(guest?"Войти по IPv4":"Локальная сеть",guest?384:329);
            Field("name","Имя игрока",ref prefs.playerName,32);
            if (guest) Field("ipv4","IPv4 хоста",ref prefs.hostAddress,64);
            Note(FormStatus(),49);
            ActionRow("go",guest?"Присоединиться":"Создать лобби",()=>BeginConnection(()=>{
                if (guest) RadioLink.JoinLan(prefs.playerName,prefs.hostAddress.Trim());
                else RadioLink.HostLan(prefs.playerName);
            }));
            ActionRow("back","Назад",Back);
        }
        string FormStatus()
        {
            if (Time.unscaledTime<notifyUntil && !string.IsNullOrEmpty(notice)) return notice;
            return RadioLink.Clean(RadioLink.Status??"");
        }
        void SteamForm()
        {
            var prefs=GameSettings.Data;
            var rooms=RadioLink.SteamRooms;
            int count=rooms?.Count??0;
            lobbyPage=Mathf.Clamp(lobbyPage,0,Mathf.Max(0,(count-1)/3));
            Panel(guest?"Лобби друзей в Steam":"Лобби Steam",guest?572:271);
            if (guest)
            {
                if (count==0) Note("Открытые лобби друзей не найдены.",37);
                for (int i=lobbyPage*3;i<Mathf.Min(count,lobbyPage*3+3);i++)
                {
                    var room=rooms[i];
                    ActionRow("room"+i,RadioLink.Clean(room.name),()=>{
                        prefs.steamId=room.id.ToString();
                        BeginConnection(()=>RadioLink.JoinSteam(prefs.steamId));
                    });
                }
                if (count>3) ActionRow("more","Страница "+(lobbyPage+1)+" / "+((count+2)/3),()=>lobbyPage=(lobbyPage+1)%((count+2)/3));
                ActionRow("refresh","Обновить список",()=>RadioLink.RefreshSteam());
                Field("lobbyId","ID лобби",ref prefs.steamId,48);
                ActionRow("byId","Войти по ID",()=>BeginConnection(()=>RadioLink.JoinSteam(prefs.steamId.Trim())));
            }
            else ActionRow("create","Создать лобби",()=>BeginConnection(()=>RadioLink.HostSteam()));
            Note(FormStatus(),58);
            ActionRow("back","Назад",Back);
        }
        void PauseMenu()
        {
            bool connected=RadioLink.IsConnected;
            Panel("Пауза",connected?405:306);
            ActionRow("resume","Вернуться в игру",()=>Show(ScreenPage.Play));
            ActionRow("settings","Настройки",OpenSettings);
            if (connected)
            {
                ActionRow("peers","Громкость напарников",()=>Show(ScreenPage.Peers));
                if (RadioLink.IsSteam || Expedition.I.IsHost)
                    ActionRow("addresses",RadioLink.IsSteam?"Лобби Steam":"Адреса хоста",()=>{
                        addresses=RadioLink.IsSteam?Array.Empty<string>():RadioLink.LanAddresses();
                        Show(ScreenPage.Addresses);
                    });
            }
            ActionRow("leave","Выйти в главное меню",()=>Show(ScreenPage.Leave));
            ActionRow("quit","Выйти из игры",()=>{quitFrom=page; Show(ScreenPage.Quit);});
        }
        void PeerLevels()
        {
            Panel("Громкость напарников",433);
            bool any=false;
            foreach (var member in Expedition.I.State.crew)
            {
                if (member.id==Expedition.I.LocalId) continue;
                any=true;
                string id=member.id;
                Slider("vol."+id,RadioLink.Clean(member.name),RadioLink.Volume(id),0,1,v=>RadioLink.SetVolume(id,v),true);
            }
            if (!any) Note("В лобби пока нет напарников.");
            ActionRow("back","Назад",Back);
        }
        void NetworkDetails()
        {
            if (RadioLink.IsSteam)
            {
                Panel("Лобби Steam",304);
                Note("ID   "+RadioLink.SteamId);
                ActionRow("copy","Скопировать ID",()=>GUIUtility.systemCopyBuffer=RadioLink.SteamId.ToString());
                ActionRow("invite","Пригласить друзей",()=>RadioLink.Invite());
            }
            else
            {
                Panel("IPv4 хоста",Mathf.Min(735,202+Mathf.Min(9,addresses.Length)*48));
                int visible=Mathf.Min(9,addresses.Length);
                if (visible==0) Note("Подходящий IPv4-адаптер не найден.");
                int totalPages=Mathf.Max(1,(addresses.Length+8)/9);
                lobbyPage=Mathf.Clamp(lobbyPage,0,totalPages-1);
                for(int i=lobbyPage*9;i<Mathf.Min(addresses.Length,lobbyPage*9+9);i++)
                {
                    string address=addresses[i];
                    ActionRow("ip"+i,RadioLink.Clean(address),()=>{
                        string[] parts=address.Split(' ','\t','(',')',':');
                        foreach(var part in parts)
                            if(System.Net.IPAddress.TryParse(part,out var ip) && ip.AddressFamily==System.Net.Sockets.AddressFamily.InterNetwork && ip.ToString()==part)
                            {GUIUtility.systemCopyBuffer=part;break;}
                    });
                }
                if(totalPages>1) ActionRow("next","Следующая страница",()=>lobbyPage=(lobbyPage+1)%totalPages);
                ActionRow("refresh","Обновить адреса",()=>addresses=RadioLink.LanAddresses());
            }
            ActionRow("back","Назад",Back);
        }

        static string Describe(SlotInfo slot)
        {
            if (slot.status==SlotCondition.Empty) return "Свободен";
            if (slot.status==SlotCondition.Corrupt) return "Повреждён";
            string date=DateTimeOffset.TryParse(slot.savedUtc,out var time)?time.ToLocalTime().ToString("dd.MM.yy  HH:mm",CultureInfo.InvariantCulture):"";
            string condition=slot.status==SlotCondition.Active?"Активен":"Завершён";
            return condition+"  /  "+GameIdentity.Floors[slot.floor]+"  /  Сл. "+slot.difficulty+"  /  "+date;
        }
        void Slots()
        {
            Panel("Сохранения экспедиции",309);
            for(int n=1;n<=3;n++)
            {
                int slot=n;
                ActionRow("slot"+n,"Слот "+n+"     "+Describe(Expedition.I.Slot(n)),()=>{
                    selectedSlot=slot; difficulty=1; Show(ScreenPage.Run);
                });
            }
            ActionRow("back","Закрыть",Back);
        }
        void RunOptions()
        {
            var slot=Expedition.I.Slot(selectedSlot);
            Panel("Слот "+selectedSlot,410);
            Note(Describe(slot),47);
            if (slot.status==SlotCondition.Active) ActionRow("continue","Продолжить забег",()=>Pick(true,false));
            int limit=unlocked;
            difficulty=Mathf.Clamp(difficulty,1,limit);
            var line=Row();
            float third=line.width/4;
            Button(new Rect(line.x,line.y,third,line.height),"previous","<",()=>difficulty=Mathf.Max(1,difficulty-1));
            Text(new Rect(line.x+third,line.y,2*third,line.height),"Сложность "+difficulty,21,Paper,TextAnchor.MiddleCenter);
            Button(new Rect(line.xMax-third,line.y,third,line.height),"next",">",()=>difficulty=Mathf.Min(limit,difficulty+1));
            ActionRow("new","Новый забег",()=>{
                if(slot.status==SlotCondition.Empty) Pick(false,false);
                else Show(ScreenPage.Overwrite);
            });
            ActionRow("back","Назад",Back);
            if (Time.unscaledTime<notifyUntil) Note(notice,40);
        }
        void Pick(bool resume,bool overwrite)
        {
            if (Expedition.I.SelectSlot(selectedSlot,difficulty,resume,overwrite)) Show(ScreenPage.Play);
            else Notify(Expedition.I.Message);
        }

        void Slider(string id,string caption,float value,float low,float high,Action<float> set,bool percent=false)
        {
            var line=Row(34);
            Register(id,line,null,d=>set(Mathf.Clamp(value+d*(high-low)/20,low,high)));
            Text(new Rect(line.x,line.y,line.width*.39f,line.height),caption,18,focused==id?Brass:Paper);
            float current=GUI.HorizontalSlider(new Rect(line.x+line.width*.42f,line.center.y-6,line.width*.43f,20),value,low,high);
            if(!Mathf.Approximately(current,value)) set(current);
            string label=percent?Mathf.RoundToInt(current*100)+"%":current.ToString("0.00",CultureInfo.InvariantCulture);
            Text(new Rect(line.xMax-76,line.y,76,line.height),label,18,Muted,TextAnchor.MiddleRight);
        }
        void Toggle(string id,string caption,bool flag,Action<bool> set)
        {
            var line=Row(35);
            Button(line,id,caption+"     "+(flag?"Вкл":"Выкл"),()=>set(!flag));
        }
        void SettingsPanel()
        {
            var p=GameSettings.Data;
            Panel("Настройки",tab==2?719:580);
            string[] titles={"Графика","Звук","Управление"};
            var tabs=Row(39);
            for(int i=0;i<3;i++)
            {
                int index=i;
                var rect=new Rect(tabs.x+i*tabs.width/3,tabs.y,tabs.width/3-4,tabs.height);
                Button(rect,"tab"+i,titles[i],()=>{tab=index; capture=null; controls.Clear();});
                if(tab==i) Box(new Rect(rect.x+1,rect.yMax-3,rect.width-2,3),Brass);
            }
            if(tab==0)
            {
                Slider("bright","Яркость",p.brightness,.5f,1.5f,v=>p.brightness=v);
                Toggle("full","Полный экран",p.fullscreen,v=>{p.fullscreen=v;GameSettings.Apply();});
                Toggle("vsync","Вертикальная синхронизация",p.vSync,v=>{p.vSync=v;GameSettings.Apply();});
                Note("Частота монитора    "+Mathf.RoundToInt((float)Screen.currentResolution.refreshRateRatio.value)+" Гц");
                Toggle("fps","Частота кадров",p.showFps,v=>p.showFps=v);
                Toggle("ping","Пинг",p.showPing,v=>p.showPing=v);
                Toggle("noise","Помехи на экране",p.signalNoise,v=>p.signalNoise=v);
            }
            else if(tab==1)
            {
                Slider("master","Общая громкость",p.masterVolume,0,1,v=>{p.masterVolume=v;Soundscape.ApplyLevels();},true);
                Slider("music","Музыка",p.musicVolume,0,1,v=>{p.musicVolume=v;Soundscape.ApplyLevels();},true);
                Slider("voice","Голоса",p.voiceVolume,0,1,v=>{p.voiceVolume=v;Soundscape.ApplyLevels();},true);
                Slider("world","Эффекты",p.worldVolume,0,1,v=>{p.worldVolume=v;Soundscape.ApplyLevels();},true);
                Slider("ui","Интерфейс",p.uiVolume,0,1,v=>{p.uiVolume=v;Soundscape.ApplyLevels();},true);
                string[] modes={"По голосу","По нажатию","При удержании"};
                ActionRow("radio","Рация     "+modes[p.radioMode],()=>p.radioMode=(p.radioMode+1)%3);
            }
            else
            {
                Slider("sensitivity","Чувствительность мыши",p.sensitivity,.1f,3f,v=>p.sensitivity=v);
                for(int i=0;i<CrewControls.Actions.Length;i++)
                {
                    string action=CrewControls.Actions[i];
                    var rect=Row(34);
                    Button(rect,"bind/"+action,CrewControls.Captions[i]+"     "+(capture==action?"Нажмите кнопку...":CrewControls.Label(action)),()=>{
                        capture=action;captureFrame=Time.frameCount;
                    });
                }
            }
            ActionRow("back","Сохранить и вернуться",Back);
        }
    }
}
