using System;
using System.Globalization;
using UnityEngine;

namespace MeowDeep
{
    public sealed partial class GameScreen
    {
        int lobbyPage;
        string recoveredId;
        RunCheckpoint[] recovered = Array.Empty<RunCheckpoint>();
        int recoveredPage, profileWins, profileDifficulty;
        void Dialog()
        {
            switch (page)
            {
                case ScreenPage.Name: NameForm(); break;
                case ScreenPage.Transport:
                    Panel(guest?"Присоединиться к игре":"Создать игру",245);
                    ActionRow("lan","Локальная сеть / VPN",()=>OpenNetwork(NetworkMode.Lan));
                    ActionRow("internet","Интернет",()=>OpenNetwork(NetworkMode.Internet));
                    ActionRow("back","Назад",Back); break;
                case ScreenPage.Create: CreateForm(); break;
                case ScreenPage.Catalog: Catalog(); break;
                case ScreenPage.Password: PasswordForm(); break;
                case ScreenPage.Connecting:
                    Panel("Подключение",217);
                    Note(string.IsNullOrWhiteSpace(RadioLink.Status)?"Устанавливаем соединение...":RadioLink.Clean(RadioLink.Status),60);
                    ActionRow("cancel","Отменить",Back); break;
                case ScreenPage.Pause: PauseMenu(); break;
                case ScreenPage.RestartFloor:
                    Panel("Перезапустить локацию?", 260);
                    Note("Здоровье и вещи вернутся к состоянию на входе на этаж.", 55);
                    ActionRow("restart-confirm", "Перезапустить", () => { if (Expedition.I.RestartFloor()) Show(ScreenPage.Play); });
                    ActionRow("restart-cancel", "Отмена", Back);
                    break;
                case ScreenPage.Peers: PeerLevels(); break;
                case ScreenPage.Addresses: NetworkDetails(); break;
                case ScreenPage.Slots: Slots(); break;
                case ScreenPage.Run: RunOptions(); break;
                case ScreenPage.Recovered: RecoveredRuns(); break;
                case ScreenPage.Overwrite:
                    Panel("Заменить сохранение?",321);
                    Note("Прежний забег в слоте "+selectedSlot+" будет заменён, когда вы откроете дверь «Спуск».",60);
                    if (recoveredId==null) ActionRow("replace","Начать новый забег",()=>Pick(false,true));
                    else ActionRow("replace","Восстановить забег",()=>PickRecovered(true));
                    if (Time.unscaledTime<notifyUntil) Note(notice,42);
                    ActionRow("back","Назад",Back); break;
                case ScreenPage.Shop: Shop(); break;
                case ScreenPage.Settings: SettingsPanel(); break;
                case ScreenPage.Setup: SetupPanel(); break;
                case ScreenPage.Report: ReportPanel(); break;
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
        int shownShopReceipt;
        bool rugDismissed;
        readonly System.Collections.Generic.Dictionary<string, Texture2D> itemIcons = new();

        Texture2D ItemIcon(string kind)
        {
            if (!itemIcons.TryGetValue(kind, out var icon))
                itemIcons[kind] = icon = Resources.Load<Texture2D>("MeowDeep/" + LootKinds.Find(kind).visual + "Icon");
            return icon;
        }

        void Shop()
        {
            var goods=ShopCatalog.Items;
            var local=Local;
            if (local!=null && local.shopReceipt!=shownShopReceipt)
            {
                shownShopReceipt=local.shopReceipt;
                var result=local.shopResult switch
                {
                    ShopResult.Purchased => "Покупка в быстрой ячейке.",
                    ShopResult.NotEnoughCoins => "Не хватает монет.",
                    ShopResult.InventoryFull => "Все быстрые ячейки заняты.",
                    ShopResult.TooFar => "Подойдите к лавке и наведите на неё прицел.",
                    _ => ""
                };
                if (result.Length>0) Notify(result);
                if (local.shopResult==ShopResult.Purchased) Soundscape.Purchase();
            }
            Panel(ShopCatalog.Title, 100 + 48 + goods.Length * 68 + 52 + 48 + 24);
            Note("Монеты:  "+ShopCatalog.Coins,42);
            for(int i=0;i<goods.Length;i++)
            {
                var item=goods[i];
                int order=i+1;
                Button(Row(62),"item"+i,item.Name+"     "+item.price+" монета",()=>Expedition.I.OrderFromShop(order),
                    icon:ItemIcon(item.kind),detail:item.description);
            }
            Note(Time.unscaledTime<notifyUntil?notice:ShopCatalog.Coins==0?"Монеты можно найти в сундуках на этажах.":"",46);
            ActionRow("back","Закрыть",Back);
        }
        // Wardrobe: the panel sits on the left while the cat stands on the rug. The cat stays in first person and sees
        // its coat in the mirror; walking off the rug closes the panel.
        static readonly string[] Furs={"Серо-белый","Дымчатый","Шоколадный","Трёхцветный","Рыжий полосатый","Сиамский"};
        void Wardrobe()
        {
            float width=Mathf.Min(460,canvas.width*.42f);
            Panel("Выберите цвет котика", 558, 40, width);
            Note("Зажмите ПКМ, чтобы осмотреться. Сойдите с коврика, чтобы закрыть.",64);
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
        string FormStatus()
        {
            if (Time.unscaledTime<notifyUntil && !string.IsNullOrEmpty(notice)) return notice;
            return RadioLink.Clean(RadioLink.Status??"");
        }
        void PauseMenu()
        {
            bool connected=RadioLink.IsConnected;
            bool canRestart = Expedition.I.CanRestartFloor;
            float height = (connected ? 405 : 306) + (canRestart ? 48 : 0);
            Panel("Пауза", height, maxWidth: Mathf.Min(500, height * 1.32f));
            if (canRestart) ActionRow("restart-floor","Перезапустить локацию",()=>Show(ScreenPage.RestartFloor));
            ActionRow("resume","Вернуться в игру",()=>Show(ScreenPage.Play));
            ActionRow("settings","Настройки",OpenSettings);
            if (connected)
            {
                ActionRow("peers","Громкость напарников",()=>Show(ScreenPage.Peers));
                ActionRow("addresses","Сведения о лобби",()=>{
                    lobbyPage=0;
                    addresses=RadioLink.IsInternet || !Expedition.I.IsHost ? Array.Empty<string>() : RadioLink.LanAddresses();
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
            if (RadioLink.IsInternet || !Expedition.I.IsHost)
            {
                var current=RadioLink.CurrentRoom;
                Panel(NetworkLabel(RadioLink.IsInternet?NetworkMode.Internet:NetworkMode.Lan),290);
                if (current!=null)
                {
                    Note(RadioLink.Clean(current.name));
                    Note(RoomDetails(current));
                    if (!string.IsNullOrEmpty(current.location))
                        ActionRow("copy",RadioLink.IsInternet?"Скопировать регион":"Скопировать IPv4",()=>GUIUtility.systemCopyBuffer=current.location);
                }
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
            if (slot.Available) return "Свободен";
            if (slot.status==SlotCondition.Corrupt) return "Повреждён";
            string date=DateTimeOffset.TryParse(slot.savedUtc,out var time)?time.ToLocalTime().ToString("dd.MM.yy  HH:mm",CultureInfo.InvariantCulture):"";
            return "Активен  /  "+GameIdentity.Floors[slot.floor]+"  /  Сл. "+slot.difficulty+"  /  "+date;
        }
        void Slots()
        {
            Panel("Сохранения экспедиции",309);
            for(int n=1;n<=3;n++)
            {
                int slot=n;
                ActionRow("slot"+n,"Слот "+n+"     "+Describe(Expedition.I.Slot(n)),()=>{
                    selectedSlot=slot; difficulty=1; recoveredId=null;
                    recovered=Expedition.I.RecoveredRuns(); recoveredPage=0; Show(ScreenPage.Run);
                });
            }
            ActionRow("back","Закрыть",Back);
        }
        void RunOptions()
        {
            var slot=Expedition.I.Slot(selectedSlot);
            float height = 392 + (recovered.Length > 0 ? 48 : 0) + (slot.status == SlotCondition.Active ? 48 : 0) +
                (unlocked == 1 ? 48 : 0) + (Time.unscaledTime < notifyUntil ? 46 : 0);
            Panel("Слот "+selectedSlot,height);
            Note(Describe(slot),47);
            if (slot.status==SlotCondition.Active) ActionRow("continue","Продолжить забег",()=>Pick(true,false));
            int limit=unlocked;
            difficulty=Mathf.Clamp(difficulty,1,limit);
            Note(difficulty == 1 ? "Один ключ снимает замок с решётки." : "Для решётки нужны два ключа.", 42);
            if (limit == 1) Note("Сложность 2 откроется после прохождения сложности 1.", 48);
            var line=Row();
            float third=line.width/4;
            Button(new Rect(line.x,line.y,third,line.height),"previous","<",()=>difficulty=Mathf.Max(1,difficulty-1));
            Text(new Rect(line.x+third,line.y,2*third,line.height),"Сложность "+difficulty,21,Paper,TextAnchor.MiddleCenter);
            Button(new Rect(line.xMax-third,line.y,third,line.height),"next",">",()=>difficulty=Mathf.Min(limit,difficulty+1));
            if (recovered.Length>0)
                ActionRow("recover","Продолжить переданный хостом забег",()=>Show(ScreenPage.Recovered));
            ActionRow("new","Новый забег",()=>{
                recoveredId=null;
                if(slot.Available) Pick(false,false);
                else Show(ScreenPage.Overwrite);
            });
            ActionRow("back","Назад",Back);
            if (Time.unscaledTime<notifyUntil) Note(notice,40);
        }
        void Pick(bool resume,bool overwrite)
        {
            if (Expedition.I.SelectSlot(selectedSlot,difficulty,resume,overwrite)) FinishRunSelection();
            else Notify(Expedition.I.Message);
        }
        void RecoveredRuns()
        {
            Panel("Переданные забеги", 430);
            const int perPage=4;
            int pages=Mathf.Max(1,(recovered.Length+perPage-1)/perPage);
            recoveredPage=Mathf.Clamp(recoveredPage,0,pages-1);
            for (int i=recoveredPage*perPage;i<Mathf.Min(recovered.Length,(recoveredPage+1)*perPage);i++)
            {
                var entry=recovered[i];
                string date=DateTimeOffset.TryParse(entry.savedUtc,out var utc)?utc.ToLocalTime().ToString("dd.MM.yy HH:mm"):"";
                ActionRow("restore/"+entry.runId,GameIdentity.Floors[entry.floor]+"  /  Сл. "+entry.difficulty+"  /  "+date,()=>{
                    recoveredId=entry.runId;
                    if (Expedition.I.Slot(selectedSlot).Available) PickRecovered(false);
                    else Show(ScreenPage.Overwrite);
                });
            }
            if(pages>1) ActionRow("more","Страница "+(recoveredPage+1)+" из "+pages+"   ›",()=>recoveredPage=(recoveredPage+1)%pages);
            if (Time.unscaledTime<notifyUntil) Note(notice,45);
            ActionRow("back","Назад",Back);
        }
        void PickRecovered(bool replace)
        {
            if (Expedition.I.SelectRecovered(selectedSlot,recoveredId,replace)) FinishRunSelection();
            else Notify(Expedition.I.Message);
        }

        void FinishRunSelection()
        {
            if (shopAfterSetup) RequestPanel("Shop");
            else Show(ScreenPage.Play);
        }

        static GUIStyle sliderThumbStyle;
        static GUIStyle SliderThumbStyle => sliderThumbStyle ??= new GUIStyle(GUIStyle.none) { fixedWidth = 14, fixedHeight = 24 };

        void Slider(string id,string caption,float value,float low,float high,Action<float> set,bool percent=false)
        {
            var line = Row(34);
            Theme.Adjust(id, ref line, ref caption);
            Register(id,line,null,d=>set(Mathf.Clamp(value+d*(high-low)/20,low,high)));
            Text(new Rect(line.x,line.y,line.width*.39f,line.height),caption,18,focused==id?Brass:Paper);
            var track = new Rect(line.x + line.width*.42f, line.center.y - 12, line.width*.43f, 24);
            float current = GUI.HorizontalSlider(track, value, low, high, GUIStyle.none, SliderThumbStyle);
            var rail = new Rect(track.x + 7, track.center.y - 4, track.width - 14, 8);
            float fraction = Mathf.InverseLerp(low, high, current);
            Theme.Meter(rail, fraction, Color.white, slider: true);
            float x = Mathf.Lerp(rail.xMin, rail.xMax, fraction);
            GuildInterface.Draw(new Rect(x - 8, track.y, 16, 24), Theme.sliderThumb, ScaleMode.ScaleToFit);
            if (!Theme.sliderThumb) Box(new Rect(x - 3, track.center.y - 5, 6, 10), Brass);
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
            Panel("Настройки",tab==2?(scene=="Menu"?747:575):tab==1?700:662);
            string[] titles={"Графика","Звук","Управление","Профиль"};
            int columns = inMenuColumn && panel.width < 500 ? 2 : titles.Length;
            Rect tabs = default;
            for(int i=0;i<titles.Length;i++)
            {
                int index=i;
                if (i % columns == 0) tabs = Row(39);
                var rect=new Rect(tabs.x+(i%columns)*tabs.width/columns,tabs.y,tabs.width/columns-4,tabs.height);
                Button(rect,"tab"+i,titles[i],()=>{
                    tab=index; capture=null; controls.Clear(); menuScroll=Vector2.zero;
                    if(index==3)
                    {
                        profileWins=Expedition.I.Victories;
                        profileDifficulty=Expedition.I.Unlocked;
                    }
                });
                if(tab==i) Box(new Rect(rect.x+17,rect.yMax-7,rect.width-34,2),Brass);
            }
            if(tab==0)
            {
                Slider("bright","Яркость",p.brightness,.5f,1.5f,v=>p.brightness=v);
                Toggle("full","Полный экран",GameSettings.Fullscreen,GameSettings.SetFullscreen);
                Toggle("vsync","Вертикальная синхронизация",p.vSync,v=>{p.vSync=v;GameSettings.Apply();});
                Note("Частота монитора    "+Mathf.RoundToInt((float)Screen.currentResolution.refreshRateRatio.value)+" Гц");
                Toggle("fps","Частота кадров",p.showFps,v=>p.showFps=v);
                Toggle("ping","Пинг",p.showPing,v=>p.showPing=v);
                Toggle("noise","Помехи на экране",p.signalNoise,v=>p.signalNoise=v);
                Toggle("mist","Дымка на этажах",p.groundMist,v=>{p.groundMist=v;FloorAtmosphere.ApplySetting();});
                Toggle("sway","Покачивание камеры",p.cameraSway,v=>p.cameraSway=v);
            }
            else if(tab==1)
            {
                Slider("master","Общая громкость",p.masterVolume,0,1,v=>{p.masterVolume=v;Soundscape.ApplyLevels();},true);
                Slider("music","Музыка",p.musicVolume,0,1,v=>{p.musicVolume=v;Soundscape.ApplyLevels();},true);
                Slider("voice","Голоса",p.voiceVolume,0,1,v=>{p.voiceVolume=v;Soundscape.ApplyLevels();},true);
                Slider("world","Эффекты",p.worldVolume,0,1,v=>{p.worldVolume=v;Soundscape.ApplyLevels();},true);
                Slider("ui","Интерфейс",p.uiVolume,0,1,v=>{p.uiVolume=v;Soundscape.ApplyLevels();},true);
                if (WorldAcoustics.BinauralAvailable)
                    Toggle("binaural","Объёмный звук в наушниках",!p.disableBinaural,v=>p.disableBinaural=!v);
                string[] modes={"По голосу","По нажатию","При удержании"};
                ActionRow("radio","Рация     "+modes[p.radioMode],()=>p.radioMode=(p.radioMode+1)%3);
                Toggle("voicecommands","Голосовые команды",p.voiceCommands,v=>p.voiceCommands=v);
                ActionRow("microphone","Микрофон     "+SoundDevices.MicrophoneLabel,SoundDevices.NextMicrophone);
                ActionRow("speakers","Динамики     "+SoundDevices.SpeakersLabel,SoundDevices.NextSpeakers);
                if (!string.IsNullOrEmpty(SpeakerRoute.Problem)) Note(SpeakerRoute.Problem);
            }
            else if(tab==2)
            {
                Slider("sensitivity","Чувствительность мыши",p.sensitivity,.1f,3f,v=>p.sensitivity=v);
                int bindingColumns = inMenuColumn ? 1 : 2;
                Rect bindingRow = default;
                for(int i=0;i<CrewControls.Actions.Length;i++)
                {
                    string action=CrewControls.Actions[i];
                    if (i % bindingColumns == 0) bindingRow = Row(inMenuColumn ? 30 : 36);
                    var rect = bindingRow;
                    if (bindingColumns == 2)
                    {
                        rect.width = (bindingRow.width - 6) * .5f;
                        if (i % 2 != 0) rect.x = bindingRow.xMax - rect.width;
                    }
                    Button(rect,"bind/"+action,CrewControls.Captions[i]+"     "+(capture==action?"Нажмите кнопку...":CrewControls.Label(action)),()=>{
                        capture=action;captureFrame=Time.frameCount;
                    });
                }
            }
            else
            {
                Note("Имя игрока   "+GameSettings.Data.playerName);
                ActionRow("rename","Сменить имя",OpenName);
                ActionRow("language","Язык     "+VoiceLexicon.LanguageName(GameSettings.Language),()=>p.language=VoiceLexicon.Next(p.language));
                if (scene=="Menu") ActionRow("setup","Пройти первичную настройку",()=>OpenSetup(false));
                Note("Язык голосовых команд. Перевод интерфейса появится позже.");
                Note("Победы   "+profileWins);
                Note("Открытая сложность   "+profileDifficulty);
            }
            ActionRow("back","Сохранить и вернуться",Back);
        }
    }
}
