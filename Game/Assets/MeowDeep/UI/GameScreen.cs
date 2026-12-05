using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.SceneManagement;

namespace MeowDeep
{
    [DefaultExecutionOrder(-400)]
    public sealed partial class GameScreen : MonoBehaviour
    {
        enum ScreenPage { Play, Name, Main, Transport, Create, Catalog, Password, Connecting, Settings, Pause, RestartFloor, Peers, Addresses, Slots, Run, Recovered, Overwrite, Colors, Shop, Quit, Leave, Chat, Emotes, Setup, Report }
        struct Control
        {
            public string id;
            public Rect rect;
            public Action click;
            public Action<int> change;
            public bool isField;
        }

        static GameScreen instance;
        static int consumed = -1;
        static GuildInterface Theme => GuildInterface.Current;
        static Color Paper => Theme.ivory;
        static Color Brass => Theme.gold;
        static Color Muted => Theme.muted;
        static readonly string[] Homes = {"Создать игру","Присоединиться к игре","Играть одному","Настройки","Выход"};
        readonly List<Control> controls = new List<Control>();
        ScreenPage page, settingsFrom, quitFrom, connectionFrom;
        string scene, focused, pendingField, capture, notice = "", chatDraft = "";
        bool guest, connectionBusy;
        int selectedSlot=1, difficulty=1, unlocked=1, tab, captureFrame, emote;
        string[] addresses = Array.Empty<string>();
        static float ColumnFraction => Theme.columnWidth;
        Rect canvas, panel, menuViewport;
        Vector2 menuScroll;
        float menuContentHeight;
        bool inMenuColumn;
        float pen, scale, fps, notifyUntil;
        GUIStyle plain, bold, input;
        Texture2D charcoal, signalGrain;
        MenuPerformers performers;
        Vector2 lastMouse, pointer;
        string hoveredHome;
        int mouseFrame = -1;
        readonly Dictionary<string,int> carried = new Dictionary<string,int>();
        public static bool OverlayOpen => instance && instance.page != ScreenPage.Play;
        public static bool ChatOpen => instance && instance.page == ScreenPage.Chat;
        public static bool WardrobeOpen => instance && instance.page == ScreenPage.Colors;
        internal static bool ShopOpen => instance && instance.page == ScreenPage.Shop;
        // The wardrobe panel lets the cat keep walking; it only takes the mouse (see ActorStage).
        public static bool BlocksInput => ScreenCinema.BlocksInput || OverlayOpen && !WardrobeOpen || Time.frameCount == consumed ||
            DirectorConsole.BlocksInput;
        public static string CurrentPage => instance ? instance.page.ToString() : "";
        public static string CurrentFocus => instance ? instance.focused : "";
        static bool ConsoleBlocksInput() => DirectorConsole.IsOpen || DirectorConsole.ConsumedFrame;



        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
        static void Boot()
        {
            if (!instance) new GameObject("Интерфейс экспедиции").AddComponent<GameScreen>();
        }
        void Awake()
        {
            instance=this; DontDestroyOnLoad(gameObject);
            gameObject.AddComponent<InteractionOutline>();
            SceneManager.sceneLoaded+=Entered;
            Expedition.PanelRequested+=RequestPanel;
            charcoal = MakePaper();
        }
        void Start()
        {
            GameSettings.ApplyStartupDisplay();
            GameSettings.Apply();
        }
        void OnApplicationQuit() => GameSettings.SaveDisplayOnQuit();
        void OnDestroy()
        {
            SceneManager.sceneLoaded-=Entered;
            Expedition.PanelRequested-=RequestPanel;
            micCheck.Stop();
            if (charcoal) Destroy(charcoal);
            if (signalGrain) Destroy(signalGrain);
            DisposeNavigation();
            if (worldStopped) { worldStopped = false; Time.timeScale = 1f; AudioListener.pause = false; }
            if (instance==this) instance=null;
        }
        void Entered(Scene loaded, LoadSceneMode _)
        {
            scene = loaded.name; carried.Clear();
            EnterMerchantScene();
            roomPassword = "";
            selectedRoom = null;
            if (scene == "Menu" && !GameSettings.Data.nameConfirmed) OpenName();
            else if (scene == "Menu" && NeedsSetup) OpenSetup(true);
            else Show(scene == "Menu" ? ScreenPage.Main : ScreenPage.Play);
            performers = scene == "Menu" ? MenuPerformers.Locate() : null;
            if (page==ScreenPage.Main && !string.IsNullOrWhiteSpace(RadioLink.Status)) Notify(RadioLink.Status);
        }
        bool shopAfterSetup;

        void RequestPanel(string which)
        {
            if (!WorldMap.Current || ScreenCinema.BlocksInput) return;
            if (which is "Slots" or "ShopSetup")
            {
                shopAfterSetup = which == "ShopSetup";
                difficulty=1; unlocked=Mathf.Max(1,Expedition.I.Unlocked);
                Show(ScreenPage.Slots);
            }
            else if (which=="Colors" && page==ScreenPage.Play) { rugDismissed=false; Show(ScreenPage.Colors); }
            else if (which=="Shop")
            {
                shownShopReceipt=Local?.shopReceipt??0;
                notifyUntil=0;
                if (page != ScreenPage.Shop) MerchantSays(MerchantCue.Open);
                Show(ScreenPage.Shop);
            }
        }
        void Show(ScreenPage next)
        {
            if (next is not (ScreenPage.Slots or ScreenPage.Run or ScreenPage.Recovered or ScreenPage.Overwrite))
                shopAfterSetup = false;
            hoveredHome = null;
            page=next; controls.Clear();
            menuScroll = Vector2.zero;
            menuContentHeight = 0;
            focused = next == ScreenPage.Main ? "home0" : null;
            pendingField = null; capture = null;
            consumed = Time.frameCount;
            if (next!=ScreenPage.Main) performers?.React(-1);
            CursorState();
        }
        void Notify(string line)
        {
            notice=RadioLink.Clean(line??"");
            notifyUntil=Time.unscaledTime+8;
        }
        // On the rug the right mouse button turns the view, so the cursor hides while it is held.
        internal static bool LookingAround => WardrobeOpen && Mouse.current != null && Mouse.current.rightButton.isPressed;

        void CursorState()
        {
            bool show = OverlayOpen && !LookingAround && !ScreenCinema.BlocksInput || DirectorConsole.IsOpen;
            var state = show ? CursorLockMode.None : CursorLockMode.Locked;
            if (Cursor.lockState!=state) Cursor.lockState=state;
            if (Cursor.visible!=show) Cursor.visible=show;
        }

        void LateUpdate() => performers?.Aim(page == ScreenPage.Main && !ScreenCinema.BlocksInput);

        // Alone, the pause menu and the pages opened from it stop the world: simulation, physics, animation and sound.
        // A crew keeps playing, because the other cats are still in the dungeon.
        static bool worldStopped;
        void SyncSoloPause()
        {
            var session = Expedition.I;
            bool stop = scene != "Menu" && WorldMap.Current && session && session.IsSolo &&
                page is ScreenPage.Pause or ScreenPage.RestartFloor or ScreenPage.Settings or ScreenPage.Quit or ScreenPage.Leave;
            if (stop == worldStopped) return;
            worldStopped = stop;
            Time.timeScale = stop ? 0f : 1f;
            AudioListener.pause = stop;
        }
        void Update()
        {
            SyncSoloPause();
            UpdateMerchant();
            UpdateBarracksThought();
            TickSetup();
            WatchReport();
            if (page == ScreenPage.Shop && (Local?.CanAct != true || !Expedition.I.CanBuyFromShop))
                Show(ScreenPage.Play);
            // The fur panel belongs to the rug: it shows while the cat stands on the rug, also after a dialog or a
            // cut scene that was open when the cat stepped on it, and stepping off closes it.
            // "Готово" or Esc hides it until the cat steps off the rug or uses the wardrobe again.
            var session = Expedition.I;
            navigation.Tick(WorldMap.Current, session?.State, Local);
            if (session?.OnWardrobeRug != true) rugDismissed = false;
            if (page == ScreenPage.Colors && session?.WardrobeInReach != true)
                Show(ScreenPage.Play);
            else if (page == ScreenPage.Play && !rugDismissed && session && session.OnWardrobeRug && WorldMap.Current &&
                !ScreenCinema.BlocksInput)
                Show(ScreenPage.Colors);
            CursorState();
            fps=Mathf.Lerp(fps,1f/Mathf.Max(.001f,Time.unscaledDeltaTime),.045f);
            if (Mouse.current!=null)
            {
                var now=Mouse.current.position.ReadValue();
                if ((now-lastMouse).sqrMagnitude>.03f) {lastMouse=now; mouseFrame=Time.frameCount;}
                pointer = new Vector2(now.x,Screen.height-now.y)/Mathf.Max(.01f,scale);
            }
            performers?.Tick();
            TrackItems();
            if (ScreenCinema.BlocksInput || DirectorConsole.BlocksInput || consumed==Time.frameCount) return;
            var kb=Keyboard.current;
            bool escape=kb?.escapeKey.wasPressedThisFrame==true;
            bool enter=kb?.enterKey.wasPressedThisFrame==true || kb?.numpadEnterKey.wasPressedThisFrame==true;
            if (capture!=null)
            {
                if (escape) { capture=null; consumed=Time.frameCount; }
                else if (Time.frameCount>captureFrame)
                {
                    string value=CrewControls.Capture();
                    if (value!=null) { CrewControls.Bind(capture,value); capture=null; Soundscape.Click(); consumed=Time.frameCount; }
                }
                return;
            }
            if (page==ScreenPage.Settings && tab==2 && (Mouse.current?.backButton.wasPressedThisFrame==true || Mouse.current?.forwardButton.wasPressedThisFrame==true))
            {
                var row=controls.Find(c=>c.rect.Contains(pointer)&&c.id.StartsWith("bind/"));
                if (row.id!=null)
                {
                    CrewControls.Bind(row.id.Substring(5),CrewControls.Capture());
                    Focus(row.id,false); Soundscape.Click(); return;
                }
            }
            if (escape) { Back(); return; }
            if (page==ScreenPage.Chat)
            {
                if (enter) { if (!string.IsNullOrWhiteSpace(chatDraft)) RadioLink.SendChat(chatDraft); Show(ScreenPage.Play); }
                return;
            }
            if (page==ScreenPage.Emotes)
            {
                Vector2 cursor=pointer-canvas.center;
                if (cursor.sqrMagnitude>100) emote=Sector(cursor);
                if (!CrewControls.Held("emote")) { if (emote>=0) CrewMotion.Emote(emote); Show(ScreenPage.Play); }
                return;
            }
            if (page==ScreenPage.Play)
            {
                if (!WorldMap.Current) return;
                if (enter) { chatDraft=""; Show(ScreenPage.Chat); pendingField="draft"; }
                else if (!ActorStage.DirectorActive && RadioLink.CanAdvance &&
                    NavigationTrail.Available(WorldMap.Current, session?.State) && CrewControls.Pressed(NavigationTrail.Action))
                {
                    if (navigation.Activate(WorldMap.Current, session?.State, Local)) Soundscape.Trail();
                }
                else if (Mouse.current != null && Mathf.Abs(Mouse.current.scroll.ReadValue().y) > .001f)
                    session?.ScrollQuickSlot(Mouse.current.scroll.ReadValue().y < 0f ? 1 : -1);
                else if (QuickSlotPressed(kb) > 0)
                {
                    if (!Hotbar.Select(QuickSlotPressed(kb),Local) && Local?.held>0) Notify("Артефакт нельзя убрать в инвентарь.");
                }
                else if (CrewControls.Pressed("emote") && Local?.hp>0)
                {
                    Show(ScreenPage.Emotes); emote=-1;
                    Mouse.current?.WarpCursorPosition(new Vector2(Screen.width*.5f,Screen.height*.5f));
                }
                return;
            }
            if (page==ScreenPage.Connecting)
            {
                if (RadioLink.Busy) connectionBusy=true;
                else if (!RadioLink.IsConnected && (connectionBusy || !string.IsNullOrWhiteSpace(RadioLink.Status)))
                {
                    var reason=RadioLink.Status;
                    Show(connectionFrom);
                    if (page==ScreenPage.Catalog) RefreshCatalog();
                    Notify(reason);
                }
            }
            if (kb==null) return;
            bool prev=kb.upArrowKey.wasPressedThisFrame || kb.tabKey.wasPressedThisFrame && kb.shiftKey.isPressed;
            bool next=kb.downArrowKey.wasPressedThisFrame || kb.tabKey.wasPressedThisFrame && !kb.shiftKey.isPressed;
            if (page==ScreenPage.Main)
            {
                int current=focused!=null && focused.StartsWith("home") ? Mathf.Clamp(focused[focused.Length-1]-'0',0,Homes.Length-1):0;
                if(prev || next) Focus("home"+((current+(next?1:-1)+Homes.Length)%Homes.Length),false);
                else if(enter) Click(()=>Home(current));
                return;
            }
            if (controls.Count==0) return;
            int index=controls.FindIndex(c=>c.id==focused);
            if (prev || next)
            {
                var target=controls[(Mathf.Max(0,index)+(next?1:-1)+controls.Count)%controls.Count];
                Focus(target.id,target.isField, true); return;
            }
            if (index<0) return;
            var item=controls[index];
            if (kb.leftArrowKey.wasPressedThisFrame) item.change?.Invoke(-1);
            if (kb.rightArrowKey.wasPressedThisFrame) item.change?.Invoke(1);
            if (enter)
            {
                if (item.isField) { var n=controls[(index+1)%controls.Count]; Focus(n.id,n.isField, true); }
                else if (item.click!=null) Click(item.click);
            }
        }
        void TrackItems()
        {
            if (Expedition.I==null || Expedition.I.IsHost) return;
            var crew=Expedition.I.State?.crew;
            if (crew==null) return;
            foreach (var player in crew)
            {
                if (carried.TryGetValue(player.id,out int old) && old!=player.held && player.held>0)
                    Soundscape.Pickup(player.position);
                carried[player.id]=player.held;
            }
        }
        static int QuickSlotPressed(Keyboard kb)
        {
            if (kb==null) return 0;
            if (kb.digit1Key.wasPressedThisFrame || kb.numpad1Key.wasPressedThisFrame) return 1;
            if (kb.digit2Key.wasPressedThisFrame || kb.numpad2Key.wasPressedThisFrame) return 2;
            if (kb.digit3Key.wasPressedThisFrame || kb.numpad3Key.wasPressedThisFrame) return 3;
            return 0;
        }
        CrewMember Local => Expedition.I?.State?.Find(Expedition.I.LocalId);
        void Click(Action call) { Soundscape.Click(); call?.Invoke(); }
        void Focus(string id,bool field, bool reveal=false)
        {
            if (focused==id) return;
            focused=id; pendingField=field?id:"";
            if (reveal && scene == "Menu" && page != ScreenPage.Main)
            {
                Rect row = controls.Find(c => c.id == id).rect;
                if (row.yMin < menuViewport.yMin) menuScroll.y += row.yMin - menuViewport.yMin;
                else if (row.yMax > menuViewport.yMax) menuScroll.y += row.yMax - menuViewport.yMax;
            }
            Soundscape.Hover();
            if (page==ScreenPage.Main && id.StartsWith("home")) performers?.React(id[id.Length-1]-'0');
        }
        void Back()
        {
            switch(page)
            {
                case ScreenPage.Name:
                    if (GameSettings.Data.nameConfirmed) Show(ScreenPage.Settings);
                    else { quitFrom=page; Show(ScreenPage.Quit); }
                    break;
                case ScreenPage.Main: quitFrom=page; Show(ScreenPage.Quit); break;
                case ScreenPage.Setup:
                    if (setupStep > 0) SetupStep(setupStep - 1);
                    else { quitFrom=page; Show(ScreenPage.Quit); }
                    break;
                case ScreenPage.Play: if (WorldMap.Current) Show(ScreenPage.Pause); break;
                case ScreenPage.Transport: Show(ScreenPage.Main); break;
                case ScreenPage.Create: case ScreenPage.Catalog:
                    roomPassword=""; selectedRoom=null; RadioLink.Cancel(); Show(ScreenPage.Transport); break;
                case ScreenPage.Password: roomPassword=""; Show(ScreenPage.Catalog); RefreshCatalog(); break;
                case ScreenPage.Connecting:
                    RadioLink.Cancel(); Show(connectionFrom);
                    if (page==ScreenPage.Catalog) RefreshCatalog();
                    break;
                case ScreenPage.Shop: Show(ScreenPage.Play); MerchantSays(MerchantCue.Close); break;
                case ScreenPage.Settings: GameSettings.Save(); Show(settingsFrom); break;
                case ScreenPage.Run: Show(ScreenPage.Slots); break;
                case ScreenPage.Recovered: Show(ScreenPage.Run); break;
                case ScreenPage.Overwrite: Show(recoveredId!=null?ScreenPage.Recovered:ScreenPage.Run); break;
                case ScreenPage.RestartFloor: case ScreenPage.Leave: case ScreenPage.Peers: case ScreenPage.Addresses: Show(ScreenPage.Pause); break;
                case ScreenPage.Quit: Show(quitFrom); break;
                case ScreenPage.Colors: rugDismissed=true; Show(ScreenPage.Play); break;
                default: Show(ScreenPage.Play); break;
            }
        }

        static Texture2D MakePaper()
        {
            var sheet=new Texture2D(128,128,TextureFormat.RGB24,false){wrapMode=TextureWrapMode.Repeat,filterMode=FilterMode.Bilinear};
            var pixels=new Color32[128*128];
            for(int y=0;y<128;y++) for(int x=0;x<128;x++)
            {
                int d=Mathf.RoundToInt(10*Mathf.PerlinNoise(x*.028f,y*.032f)+4*Mathf.PerlinNoise(x*.74f,y*.68f));
                pixels[y*128+x]=new Color32((byte)(27+d),(byte)(30+d),(byte)(32+d),255);
            }
            sheet.SetPixels32(pixels); sheet.Apply(false,true); return sheet;
        }

        static Texture2D MakeSignalGrain()
        {
            const int side = 128;
            var grain = new Texture2D(side, side, TextureFormat.RGBA32, false)
            {
                name = "Зерно помех",
                wrapMode = TextureWrapMode.Repeat,
                filterMode = FilterMode.Point
            };
            var random = new System.Random(65413);
            var pixels = new Color32[side * side];
            for (int i = 0; i < pixels.Length; i++)
            {
                byte value = (byte)random.Next(256);
                pixels[i] = new Color32(value, value, value, (byte)random.Next(3, 10));
            }
            grain.SetPixels32(pixels);
            grain.Apply(false, true);
            return grain;
        }
        void OnGUI()
        {
            if (ScreenCinema.BlocksInput || ConsoleBlocksInput()) return;
            if (plain==null)
            {
                var font=GameTypography.Font;
                plain=new GUIStyle(GUI.skin.label){font=font,padding=new RectOffset(),richText=false,clipping=TextClipping.Clip};
                bold=new GUIStyle(plain){fontStyle=FontStyle.Bold};
                input=new GUIStyle(GUIStyle.none){font=font,fontSize=22,padding=new RectOffset(18,14,4,2),alignment=TextAnchor.MiddleLeft};
                input.normal.textColor = input.focused.textColor = Paper;
            }
            Matrix4x4 previous=GUI.matrix;
            int depth=GUI.depth;
            GUI.depth=-120;
            scale=Mathf.Max(.05f,Mathf.Min(Screen.width/1080f,Screen.height/800f));
            canvas=new Rect(0,0,Screen.width/scale,Screen.height/scale);
            GUI.matrix=Matrix4x4.Scale(new Vector3(scale,scale,1));
            try
            {
                if (Event.current.type==EventType.Repaint) controls.Clear();
                if (page==ScreenPage.Main) MainMenu();
                else if (page==ScreenPage.Play || page==ScreenPage.Chat || page==ScreenPage.Emotes || page==ScreenPage.Colors)
                {
                    if (WorldMap.Current && !DirectorConsole.HideHud) { Hud(); VoiceHud(); }
                    if (page==ScreenPage.Chat) Chat();
                    if (page==ScreenPage.Emotes) Wheel();
                    if (page==ScreenPage.Colors) Wardrobe();
                }
                else if (scene == "Menu") MenuDialog();
                else Dialog();
                DrawDialogueSubtitle();
                if (pendingField!=null && Event.current.type==EventType.Repaint)
                {
                    GUI.FocusControl(pendingField); pendingField=null;
                }
                var brightness=GameSettings.Data.brightness;
                if (brightness<1) Box(canvas,new Color(0,0,0,(1-brightness)*.7f));
                if (brightness>1) Box(canvas,new Color(1,1,1,(brightness-1)*.27f));
            }
            finally { GUI.matrix=previous; GUI.depth=depth; }
        }
        static void Box(Rect rect,Color color)
        {
            Color old=GUI.color; GUI.color=color; GUI.DrawTexture(rect,Texture2D.whiteTexture); GUI.color=old;
        }
        void Text(Rect rect,string value,int size,Color color,TextAnchor align=TextAnchor.MiddleLeft,bool heavy=false,bool wrap=false)
        {
            var style=heavy?bold:plain;
            style.fontSize=size; style.alignment=align; style.normal.textColor=color; style.wordWrap=wrap;
            if (inMenuColumn && !wrap && !string.IsNullOrEmpty(value))
            {
                float width = style.CalcSize(new GUIContent(value)).x;
                if (width > rect.width) style.fontSize = Mathf.Max(15, Mathf.FloorToInt(size * rect.width / width));
            }
            GUI.Label(rect,value??"",style);
        }
        void Register(string id,Rect rect,Action click,Action<int> change=null,bool isField=false)
        {
            var current=Event.current;
            var screenRect = rect;
            if (inMenuColumn) screenRect.position += menuViewport.position - menuScroll;
            bool pointerInside = !inMenuColumn || menuViewport.Contains(pointer);
            if (current.type==EventType.Repaint)
            {
                controls.Add(new Control{id=id,rect=screenRect,click=click,change=change,isField=isField});
                if (focused==null) { focused=id; if(isField) pendingField=id; }
                if (page == ScreenPage.Main && id.StartsWith("home"))
                {
                    if (screenRect.Contains(pointer) && Mouse.current != null)
                    {
                        if (hoveredHome != id)
                        {
                            hoveredHome = id;
                            if (focused == id) performers?.React(id[id.Length - 1] - '0');
                            else Focus(id, false);
                        }
                    }
                    else if (hoveredHome == id) hoveredHome = null;
                    return;
                }
                if (capture==null && mouseFrame==Time.frameCount && pointerInside && screenRect.Contains(pointer)) Focus(id,isField);
            }
            if (capture==null && pointerInside && rect.Contains(current.mousePosition) && (current.type==EventType.MouseDown || (current.type==EventType.MouseMove && page!=ScreenPage.Main)))
                Focus(id,isField);
        }
        // The compact button art ends in diamond tips: captions stay between them.
        const float ButtonInset = .075f;
        // The icon card art: the icon frame spans .064-.208 of the width, the text field starts after the divider.
        const float CardIconCenter = .136f, CardText = .275f, CardTextEnd = .915f;

        void Button(Rect rect,string id,string value,Action action,bool home=false,Texture2D icon=null,string detail=null)
        {
            Theme.Adjust(id, ref rect, ref value);
            Register(id,rect,action);
            bool active = focused == id;
            var image = home ? (active ? Theme.mainButtonFocused : Theme.mainButton)
                : (active ? Theme.buttonFocused : detail != null ? Theme.roomCard : Theme.buttonImage);
            Theme.Control(rect, image, active, home);
            var inside = new Rect(rect.x + 12, rect.y + 2, rect.width - 24, rect.height - 4);
            if (!home)
            {
                float edge = Mathf.Max(12, rect.width * ButtonInset);
                inside.xMin = rect.x + edge;
                inside.xMax = rect.xMax - edge;
            }
            if (home)
            {
                // The diamond in the selected frame is slightly below its vertical midpoint.
                float marker = rect.height * .46f;
                var markerBounds = new Rect(rect.x + rect.width * .0816f - marker * .5f,
                    rect.y + rect.height * .525f - marker * .5f, marker, marker);
                if (active) GuildInterface.Draw(markerBounds, Theme.focusMarker, ScaleMode.ScaleToFit);
                inside.xMin = rect.x + rect.width * .18f;
                inside.xMax -= rect.width * .04f;
            }
            if (detail!=null)
            {
                float iconCenter = rect.x + rect.width * CardIconCenter;
                float iconSize = Mathf.Min(44, rect.height * .7f);
                if (icon) GUI.DrawTexture(new Rect(iconCenter - iconSize / 2, rect.center.y - iconSize / 2, iconSize, iconSize),
                    icon, ScaleMode.ScaleToFit);
                float labelX = rect.x + rect.width * CardText;
                float labelWidth = rect.x + rect.width * CardTextEnd - labelX;
                Text(new Rect(labelX, inside.y+4, labelWidth, 27), value, 20, Paper);
                Text(new Rect(labelX, inside.y+29, labelWidth, 22), detail, 16, Muted);
            }
            else
            {
                int size = home ? Mathf.RoundToInt(rect.height * .43f) : 20;
                plain.fontSize = size;
                plain.wordWrap = false;
                float measured = plain.CalcSize(new GUIContent(value)).x;
                if (measured > inside.width) size = Mathf.Max(12, Mathf.FloorToInt(size * inside.width / measured));
                Text(inside, value, size, Paper, home ? TextAnchor.MiddleLeft : TextAnchor.MiddleCenter);
            }
            if (GUI.Button(rect,GUIContent.none,GUIStyle.none) && capture==null) Click(action);
        }
        void MainMenu()
        {
            float w=canvas.width,h=canvas.height;
            var column=new Rect(0,0,ColumnFraction*w,h);
            GUI.DrawTextureWithTexCoords(column,charcoal,new Rect(0,0,2,4));
            var title = Theme.titleBounds;
            var button = Theme.firstButton;
            var mainArt = Theme.mainButton ? Theme.mainButton : Theme.mainButtonFocused;
            float rowHeight = button.height * h;
            float buttonWidth = button.width * w, buttonHeight = rowHeight;
            if (mainArt)
            {
                float aspect = (float)mainArt.width / mainArt.height;
                float heightLimit = Mathf.Max(rowHeight, h * (Theme.buttonSpacing - .007f));
                buttonHeight = Mathf.Min(heightLimit, buttonWidth / aspect);
                buttonWidth = buttonHeight * aspect;
            }
            float x = title.x*w, width = title.width*w;
            int size=Mathf.RoundToInt(h*.111f);
            bold.fontSize=size;
            float measured=bold.CalcSize(new GUIContent(GameIdentity.Name)).x;
            if(measured>width) size=Mathf.FloorToInt(size*width/measured);
            Text(new Rect(x, title.y*h, width, title.height*h), GameIdentity.Name, size, Paper, TextAnchor.MiddleLeft, true);
            GuildInterface.Draw(new Rect(x, (title.yMax - .012f)*h, width, h*.024f),
                Theme.titleDivider, ScaleMode.ScaleToFit);
            for(int i=0;i<Homes.Length;i++)
            {
                int index=i;
                float y = h * (button.y + i * Theme.buttonSpacing) + (rowHeight - buttonHeight) * .5f;
                Button(new Rect(button.x*w,y,buttonWidth,buttonHeight),"home"+i,Homes[i],()=>Home(index),true);
            }
            if (Time.unscaledTime<notifyUntil)
                Text(new Rect(x,.85f*h,width,.13f*h),notice,16,Paper,TextAnchor.UpperLeft,false,true);
        }
        void Home(int index)
        {
            switch(index)
            {
                case 0: case 1: guest=index==1; Show(ScreenPage.Transport); break;
                case 2: Expedition.I.Solo(); break;
                case 3: OpenSettings(); break;
                case 4: quitFrom=page; Show(ScreenPage.Quit); break;
            }
        }
        void OpenSettings() { settingsFrom=page; tab=0; Show(ScreenPage.Settings); }
        void MenuDialog()
        {
            var column = new Rect(0, 0, canvas.width * ColumnFraction, canvas.height);
            GUI.DrawTextureWithTexCoords(column, charcoal, new Rect(0, 0, 2, 4));
            float inset = Mathf.Min(40, column.width * .07f);
            menuViewport = new Rect(inset, 28, column.width - 2 * inset, canvas.height - 56);
            var content = new Rect(0, 0, menuViewport.width - 18, Mathf.Max(menuViewport.height, menuContentHeight));
            menuScroll = GUI.BeginScrollView(menuViewport, menuScroll, content);
            inMenuColumn = true;
            try
            {
                Dialog();
                if (Event.current.type == EventType.Repaint) menuContentHeight = pen + 12;
            }
            finally
            {
                inMenuColumn = false;
                GUI.EndScrollView();
            }
            if (page == ScreenPage.Setup) SetupPictures();
        }

        void Panel(string caption,float height,float maxWidth=680)
        {
            if (!inMenuColumn)
            {
                float width = Mathf.Min(maxWidth, canvas.width - 32);
                Panel(caption, height, canvas.center.x - width * .5f, width);
                return;
            }
            panel = new Rect(0, 0, menuViewport.width - 18, menuViewport.height);
            bold.fontSize = 32;
            bold.wordWrap = true;
            float titleHeight = bold.CalcHeight(new GUIContent(caption), panel.width) + 10;
            float top = Mathf.Max(8, (menuViewport.height - height) * .35f);
            var heading = new Rect(0, top, panel.width, titleHeight);
            Theme.Adjust("panel/" + page, ref heading, ref caption);
            Text(heading, caption, 32, Paper, TextAnchor.MiddleCenter, true, true);
            GuildInterface.Draw(new Rect(heading.x, heading.yMax, heading.width, 12), Theme.titleDivider);
            pen = heading.yMax + 16;
        }
        void Panel(string caption,float height,float x,float width)
        {
            float top = canvas.center.y - height / 2;
            if (page == ScreenPage.Shop) top = Mathf.Min(top, QuickSlotCaptionTop(canvas.height) - 114 - height);
            panel=new Rect(x,top,width,height);
            Theme.Adjust("panel/" + page, ref panel, ref caption);
            Theme.Panel(panel);
            float titleInset = Mathf.Max(19f, Theme.DialogBand(panel) * .58f);
            float pad = PanelPadding;
            Text(new Rect(panel.x + pad, panel.y + titleInset, panel.width - 2 * pad, 38),
                caption, 32, Paper, TextAnchor.MiddleCenter, true);
            pen = panel.y + titleInset + 44f;
        }
        float PanelPadding => inMenuColumn ? 0f : Mathf.Max(32f, panel.width * .075f);

        Rect Row(float h=42)
        {
            float pad = PanelPadding;
            var rect=new Rect(panel.x+pad,pen,panel.width-2*pad,h); pen+=h+6; return rect;
        }
        void ActionRow(string id,string caption,Action act) => Button(Row(),id,caption,act);
        void Note(string line,float height=36)
        {
            if (inMenuColumn)
            {
                plain.fontSize = 19;
                plain.wordWrap = true;
                height = Mathf.Max(height, plain.CalcHeight(new GUIContent(line), panel.width) + 4);
            }
            Text(Row(height),line,19,Muted,TextAnchor.MiddleLeft,false,true);
        }
        static Rect FieldInterior(Rect frame)
        {
            float inset = Mathf.Max(6f, frame.width * .045f);
            return new Rect(frame.x + inset, frame.y + 3, frame.width - inset * 2, frame.height - 6);
        }

        void Field(string id,string caption,ref string value,int length=64,bool password=false)
        {
            var line = Row(inMenuColumn ? 24 : 42);
            var rect = inMenuColumn ? Row() : new Rect(line.x+180,line.y,line.width-180,line.height);
            Theme.Adjust(id, ref rect, ref caption);
            Text(new Rect(line.x, line.y, inMenuColumn ? line.width : 178, line.height), caption, 19, Paper);
            Register(id,rect,null,null,true);
            Theme.Field(rect, focused == id);
            rect = FieldInterior(rect);
            GUI.SetNextControlName(id);
            value=password?GUI.PasswordField(rect,value??"",'●',length,input):GUI.TextField(rect,value??"",length,input);
        }
    }
}
