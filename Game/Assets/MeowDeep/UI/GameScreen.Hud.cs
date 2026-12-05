using System;
using System.Collections.Generic;
using UnityEngine;

namespace MeowDeep
{
    public sealed partial class GameScreen
    {
        static readonly string[] Relics={"","Горячая жаровня","Шумный колокол","Маска эха","Свинцовый груз","Мерцающий окуляр","Собранный ключ"};
        static readonly string[] Gestures={"Лапа-лицо","Поклон","Паника","Диско"};
        Texture2D coinDisc, coinRing, voiceDot, microphone;
        string Hint(Station target, CrewMember local)
        {
            if (target==null) return "";
            bool host=Expedition.I.IsHost;
            switch(target.kind)
            {
                case StationKind.Slots: return host ? "Настроить забег" : "Забег настраивает хост";
                case StationKind.Departure: return !host ? "Спуск открывает хост" :
                    "Открыть дверь и начать спуск";
                case StationKind.Shop: return "Открыть магазин";
                case StationKind.Gate: return GateHint(local);
                case StationKind.Door:
                    return target.TryGetComponent<FloorDoor>(out var door) && door.StoryLock ? "" : DoorHint();
                case StationKind.Chest:
                    return ChestHint(target.index,local);
                case StationKind.Color: return "Цвет шерсти";
                case StationKind.Socket: return local.held is >=1 and <=5?"Вставить артефакт":"Гнездо сборки";
                case StationKind.Key: return local.held==0?"Подобрать ключ":"Руки заняты";
                case StationKind.Part:
                    if (PuzzlePedestal.Locks(Array.Find(Expedition.I.State.items,item=>item.id==target.index)))
                        return "Артефакт заперт: решите головоломку";
                    return local.held==0?"Подобрать артефакт":"Руки заняты";
                case StationKind.Vane:
                    var vane=target.GetComponentInParent<WeatherVane>();
                    return vane?"Повернуть флюгер (сейчас: "+WeatherVane.Name(vane.Heading)+")":"";
                case StationKind.HandIn: return !KeyRules.Unlocked(Expedition.I.State)?"Сначала снимите замок с решётки":
                    !FinalReceiver.Allows(target, Expedition.I.State)?"Выставьте рычаги у портала":
                    local.held>0?"Передать предмет":"Узел передачи";
                case StationKind.FinalLever: return "Переключить рычаг №" + target.index;
                case StationKind.Exit: return Expedition.I.State.exitOpen?"Соберитесь на площадке":"Выход закрыт";
                case StationKind.Loot: return LootHint(target.index,local);
                case StationKind.Incubator: return IncubatorHint(target.GetComponentInParent<Incubator>(),local);
                default: return "";
            }
        }
        static string DoorHint()=>
            "["+CrewControls.Label("reachLeft")+"/"+CrewControls.Label("reachRight")+"] Схватить створку и двигаться или потянуть мышью";
        static string ChestHint(int index,CrewMember local)
        {
            var state=Expedition.I.State;
            if (!ChestRules.Opened(state,index)) return "Открыть сундук";
            int key=ChestRules.KeyAt(state,index);
            var gear=ChestRules.AvailableGear(state,index);
            string item=key>=0 && KeyRules.KeyShown(state,key,true)?LootKinds.Find(LootKinds.GateKey).caption:
                gear==null?null:LootKinds.Find(gear).caption;
            if (item==null) return "Сундук пуст";
            return Hotbar.FreeSlot(local)!=0?"Взять: "+item:"Инвентарь полон";
        }
        static string GateHint(CrewMember local)
        {
            var state=Expedition.I.State;
            if (KeyRules.Unlocked(state)) return DoorHint();
            int carried=KeyRules.Carried(local);
            int needed=KeyRules.Required(state)-KeyRules.Count(state.gateKeys);
            if (carried>0) return carried<needed?"Вставить ключ (нужен ещё один)":needed==1?"Вставить ключ":"Вставить ключи";
            return needed==1?"Найдите ключ в сундуке":"Найдите два ключа в сундуках";
        }
        static string LootHint(int id,CrewMember local)
        {
            var loot=Array.Find(Expedition.I.State.loot,entry=>entry.id==id);
            if (loot==null) return "";
            string name=LootKinds.Label(LootKinds.Slot(loot.kind,loot.tag));
            return Hotbar.FreeSlot(local)!=0?"Подобрать: "+name:"Инвентарь полон";
        }
        static string IncubatorHint(Incubator incubator,CrewMember local)
        {
            if (!incubator) return "";
            if (Expedition.I.State.incubatorActive) return "Инкубатор активирован";
            int price=incubator.Price;
            string cost=price+" "+ShopCatalog.Currency;
            return local.coins>=price?"Активировать инкубатор: "+cost:"Для активации нужно "+cost;
        }
        void Hud()
        {
            var game=Expedition.I;
            var state=game?.State; var local=Local;
            if (local==null || state==null) return;
            if (game.IsSolo && state.defeatRemaining == 0) return;
            float w=canvas.width, h=canvas.height;
            if (state.floor is >=1 and <=5 && GameSettings.Data.signalNoise)
            {
                if (!signalGrain) signalGrain = MakeSignalGrain();
                const float pixelsPerTexel = 2f;
                GUI.DrawTextureWithTexCoords(canvas, signalGrain,
                    new Rect(0f, 0f, Screen.width / (pixelsPerTexel * signalGrain.width),
                        Screen.height / (pixelsPerTexel * signalGrain.height)));
            }
            if (local.hurt>0)
            {
                bool directed=local.hitDirection.sqrMagnitude>.0001f;
                float angle=directed?HitAngle(local):0;
                var edges=directed?HurtEdges(angle):new Vector4(1,1,1,1);
                float strength=Mathf.Clamp01(local.hurt*2)*(directed?.46f:.36f);
                float band=directed?11:9;
                Color red=new Color(.8f,.08f,.045f,strength);
                for(int i=0;i<(directed?6:5);i++)
                {
                    float inset=i*band;
                    // x = top (front), y = right, z = bottom (behind), w = left.
                    if(edges.x>0) Box(new Rect(0,inset,w,band),Faded(red,edges.x));
                    if(edges.y>0) Box(new Rect(w-inset-band,0,band,h),Faded(red,edges.y));
                    if(edges.z>0) Box(new Rect(0,h-inset-band,w,band),Faded(red,edges.z));
                    if(edges.w>0) Box(new Rect(inset,0,band,h),Faded(red,edges.w));
                    red.a*=.72f;
                }
                if(directed)
                {
                    var saved=GUI.matrix;
                    GUIUtility.RotateAroundPivot(angle,canvas.center);
                    Text(new Rect(canvas.center.x-20,canvas.center.y-85,40,40),"▲",27,new Color(1,.28f,.19f),TextAnchor.MiddleCenter,true);
                    GUI.matrix=saved;
                }
            }
            if (local.hp>0)
            {
                Box(new Rect(canvas.center.x-2,canvas.center.y-2,4,4),new Color(.95f,.94f,.88f,.9f));
                float charge=ActorStage.TossCharge;
                if (charge>=0)
                {
                    // The throw strength fills under the crosshair while the drop key is held. The part that
                    // the remaining stamina cannot pay for is shaded out.
                    var bar=new Rect(canvas.center.x-62,canvas.center.y+22,124,7);
                    Box(new Rect(bar.x-2,bar.y-2,bar.width+4,bar.height+4),new Color(.016f,.024f,.028f,.72f));
                    float limit=ActorTuning.AffordableToss(1f,local.stamina,local.held==4);
                    Gauge(bar,charge,Color.Lerp(new Color(.63f,.77f,.68f),new Color(.93f,.42f,.22f),charge*charge));
                    if (limit<1f)
                        Box(new Rect(bar.x+bar.width*limit,bar.y,bar.width*(1f-limit),bar.height),new Color(.45f,.12f,.08f,.75f));
                }
                var target=CrewMotion.Aim(local,ActorStage.LocalAim(local).Forward);
                string action=Hint(target,local);
                if (!string.IsNullOrEmpty(action))
                {
                    string prefix=target.kind is StationKind.Exit or StationKind.Door?"":"["+CrewControls.Label("interact")+"]  ";
                    string line=prefix+action;
                    bold.fontSize=19;
                    float width=Mathf.Clamp(bold.CalcSize(new GUIContent(line)).x+36,346,canvas.width-40);
                    var box=new Rect(canvas.center.x-width*.5f,h*.70f,width,41);
                    Theme.Panel(box, hud: true);
                    Text(box,line,19,Paper,TextAnchor.MiddleCenter,true);
                }
            }
            const float pad=HotbarPadding;
            var meter=new Rect(pad,h-pad-80,282,80);
            Theme.Panel(meter, hud: true);
            const float meterInset=25;
            float left=meter.x+meterInset, right=meter.xMax-meterInset;
            Text(new Rect(left,meter.y+12,127,23),local.hp>0?"Здоровье":"Наблюдение",18,Paper,TextAnchor.MiddleLeft,true);
            if(local.hp>0)
            {
                Text(new Rect(right-105,meter.y+12,105,23),local.hp+" / "+CrewMember.MaxHealth,18,Paper,TextAnchor.MiddleRight,true);
                Gauge(new Rect(left,meter.y+36,right-left,6),local.hp/(float)CrewMember.MaxHealth,new Color(.78f,.35f,.27f));
                Text(new Rect(left,meter.y+47,130,19),"Выносливость",15,Muted);
                Gauge(new Rect(left+136,meter.y+54,right-left-136,5),local.stamina/4,new Color(.63f,.77f,.68f));
            }
            else
            {
                string spectator = local.rebirthIn>0 ? "Инкубатор возвращает вас…" :
                    state.phase=="Dungeon" && !local.participated
                    ? (state.floor<5 ? "Вы войдёте в игру на следующем этаже." : "Вы войдёте в игру после возврата в лобби.")
                    : "Вы наблюдаете за отрядом.";
                Text(new Rect(left,meter.y+35,right-left,33),spectator,16,Muted,TextAnchor.MiddleLeft,false,true);
            }
            if(state.incubatorActive && local.hp>0)
                Text(new Rect(meter.x,meter.y-30,meter.width,26),"Инкубатор активен",15,Brass,TextAnchor.MiddleLeft,true);
            if (RadioLink.Migrating)
            {
                var rect=new Rect(canvas.center.x-200,24,400,54);
                Theme.Panel(rect, hud: true);
                Text(rect,"Передача хоста…",23,Brass,TextAnchor.MiddleCenter,true);
            }
            else if (state.floor is >= 1 and <= 4 && state.exitOpen && !state.transitioning && local.hp>0)
                Text(new Rect(pad,22,w-2*pad,45),LiftCall(state,local),18,Paper,TextAnchor.UpperLeft);
            else if (!string.IsNullOrEmpty(game.Message))
                Text(new Rect(pad,22,w-2*pad,45),RadioLink.Clean(game.Message),18,Paper,TextAnchor.UpperLeft);
            Coins(w,pad);
            string metrics=(GameSettings.Data.showFps?Mathf.RoundToInt(fps)+" FPS   ":"")+
                           (GameSettings.Data.showPing?RadioLink.Ping+" мс":"");
            if(!string.IsNullOrEmpty(metrics)) Text(new Rect(w-pad-210,78,210,30),metrics,16,Muted,TextAnchor.MiddleRight);
            if(RadioLink.SendingVoice || game.IsSolo && VoiceEar.MicOpen && VoiceEar.Hearing) VoiceIndicator(w-pad-96,h-pad-70-14-46);
            Hotbar.Sync(local);
            if(local.hp>0) QuickSlots();
            DrawMessages(page==ScreenPage.Chat ? 8 : 3);
            if(local.flash>0) Box(canvas,Color.white);
        }
        // The artifact is on the receiver: the lift leaves once the whole living squad stands in its cabin.
        internal static string LiftCall(WorldState state, CrewMember local)
        {
            int living = 0, aboard = 0;
            var riders = state.elevatorVisitors ?? System.Array.Empty<string>();
            foreach (var member in state.crew)
            {
                if (member.hp <= 0) continue;
                living++;
                if (System.Array.IndexOf(riders, member.id) >= 0) aboard++;
            }
            if (living <= 1) return "Артефакт на месте. Зайдите в лифт";
            return System.Array.IndexOf(riders, local.id) >= 0
                ? $"В лифте {aboard} из {living}. Ждём остальных"
                : $"Артефакт на месте. Соберитесь в лифте: {aboard} из {living}";
        }

        // Where the hit came from relative to the view: 0 = ahead, 90 = right, ±180 = behind, -90 = left.
        public static float HitAngle(CrewMember member)
        {
            Vector3 from=-member.hitDirection;
            return Mathf.DeltaAngle(0,Mathf.Atan2(from.x,from.z)*Mathf.Rad2Deg-member.yaw);
        }
        // Per-edge strength of the damage frame (top, right, bottom, left). A straight hit lights one edge,
        // a diagonal one fades into the two neighbouring edges.
        public static Vector4 HurtEdges(float angle)
        {
            float rad=angle*Mathf.Deg2Rad, ahead=Mathf.Cos(rad), side=Mathf.Sin(rad);
            float peak=Mathf.Max(Mathf.Abs(ahead),Mathf.Abs(side));
            static float Edge(float value,float peak)=>Mathf.Clamp01((value/peak-.3f)/.7f);
            return new Vector4(Edge(ahead,peak),Edge(side,peak),Edge(-ahead,peak),Edge(-side,peak));
        }
        static Color Faded(Color color,float amount){ color.a*=amount; return color; }
        static void Gauge(Rect rect,float normalized,Color fill)
        {
            Theme.Meter(rect, normalized, fill);
        }
        // Lines stay on screen for ChatLinger seconds, then fade out. The Enter chat shows the full history.
        const float ChatLinger=10f, ChatFade=1.5f;
        readonly Dictionary<ChatLine,float> chatArrival=new Dictionary<ChatLine,float>();
        float ChatAlpha(ChatLine line,bool open)
        {
            float now=Time.unscaledTime;
            if(!chatArrival.TryGetValue(line,out float arrived)) chatArrival[line]=arrived=now;
            if(open) return 1;
            return 1-Mathf.Clamp01((now-arrived-ChatLinger)/ChatFade);
        }
        void DrawMessages(int count)
        {
            var history=RadioLink.Chat;
            if(history==null || history.Count==0) { chatArrival.Clear(); return; }
            if(chatArrival.Count>history.Count+16)
            {
                var live=new HashSet<ChatLine>(history);
                foreach(var stale in new List<ChatLine>(chatArrival.Keys)) if(!live.Contains(stale)) chatArrival.Remove(stale);
            }
            bool open=page==ScreenPage.Chat;
            int start=Mathf.Max(0,history.Count-count);
            float bottom=canvas.height-(open?187:124);
            for(int i=history.Count-1;i>=start;i--)
            {
                var line=history[i];
                float alpha=ChatAlpha(line,open);
                if(alpha<=0) continue;
                string value=(line.dead?"[Наблюдатели] ":"")+RadioLink.Clean(line.name)+": "+RadioLink.Clean(line.text);
                var rect=new Rect(28,bottom-25,Mathf.Min(630,canvas.width*.55f),25);
                plain.fontSize=17; plain.wordWrap=true; plain.padding=new RectOffset();
                float height=Mathf.Clamp(plain.CalcHeight(new GUIContent(value),rect.width-14)+6,25,116);
                rect.height=height; rect.y=bottom-height;
                Theme.Panel(rect, hud: true, opacity: alpha);
                Color ink=line.dead?Muted:Paper; ink.a*=alpha;
                Text(new Rect(rect.x+7,rect.y,rect.width-14,rect.height),value,17,ink,TextAnchor.MiddleLeft,false,true);
                bottom-=height+2;
            }
        }

        const float HotbarPadding = 28, SlotSide = 64;
        static float QuickSlotCaptionTop(float height) => height - HotbarPadding - SlotSide - 30;

        void QuickSlots()
        {
            const float side=SlotSide, gap=12;
            float abilityOffset=Hotbar.Size*(side+gap);
            float rowWidth=abilityOffset+side;
            float x=canvas.center.x-rowWidth/2, y=canvas.yMax-HotbarPadding-side;
            var local=Local;
            for(int slot=1;slot<=Hotbar.Size;slot++)
            {
                var cell=new Rect(x+(slot-1)*(side+gap),y,side,side);
                bool chosen=Hotbar.Selected==slot;
                Theme.Control(cell, chosen ? Theme.slotSelected : Theme.slot, chosen, inset: true);
                Text(new Rect(cell.x+6,cell.y+3,20,18),slot.ToString(),14,chosen?Brass:Muted,TextAnchor.UpperLeft,true);
                string item=Hotbar.Item(slot);
                if(LootKinds.Parse(item,out var kind,out _))
                {
                    var iconRect=new Rect(cell.x+16,cell.y+13,38,38);
                    switch(kind)
                    {
                        case LootKinds.Soul:
                            Box(new Rect(iconRect.center.x-10,iconRect.center.y-10,20,20),
                                new Color(.55f,.9f,1f,.55f+.25f*Mathf.Sin(Time.unscaledTime*3)));
                            break;
                        case LootKinds.GateKey:
                            KeyIcon(new Rect(iconRect.center.x-15,iconRect.center.y-7,30,14));
                            break;
                        case LootKinds.TestCube:
                            var face=new Rect(iconRect.center.x-10,iconRect.center.y-7,18,18);
                            Frame(new Rect(face.x+4,face.y-5,face.width,face.height),2,Muted);
                            Box(face,Brass);
                            Frame(face,2,Paper);
                            break;
                        default:
                            var icon=ItemIcon(kind);
                            if(icon) GUI.DrawTexture(iconRect,icon,ScaleMode.ScaleToFit,true);
                            else Text(iconRect,LootKinds.Label(item),12,Paper,TextAnchor.MiddleCenter,false,true);
                            break;
                    }
                    // The club in the paws darkens from the top while its next blow is not ready.
                    if(kind==LootKinds.Club && chosen && local!=null && local.clubRecovery>0)
                    {
                        float wait=Mathf.Clamp01(local.clubRecovery/ActorTuning.ClubRecovery)*(cell.height-8);
                        Box(new Rect(cell.x+4,cell.y+4,cell.width-8,wait),new Color(0,0,0,.5f));
                    }
                    if(LootKinds.TryDurability(item,out int remaining,out int maximum))
                        Durability(cell,kind,remaining,maximum);
                }
            }
            DrawNavigation(new Rect(x+abilityOffset,y,side,side));
            string selected=Hotbar.Item(Hotbar.Selected);
            string caption=Time.unscaledTime<notifyUntil&&!string.IsNullOrEmpty(notice)?notice:
                local!=null && local.held>0 && local.held<Relics.Length?Relics[local.held]:
                Hotbar.Selected==Hotbar.Hands?"Руки":string.IsNullOrEmpty(selected)?"Пусто":LootKinds.Label(selected);
            Text(new Rect(canvas.center.x-200,QuickSlotCaptionTop(canvas.height),400,26),caption,16,Muted,TextAnchor.MiddleCenter);
        }
        // Wear of an item on its quick slot: a notch for every blow the club has left, a bar for the lantern's oil.
        static void Durability(Rect cell,string kind,int remaining,int maximum)
        {
            float share=maximum>0?Mathf.Clamp01(remaining/(float)maximum):0;
            var color=share>.5f?new Color(.63f,.77f,.68f):share>.25f?Brass:new Color(.86f,.38f,.3f);
            var rail=new Rect(cell.x+7,cell.yMax-12,cell.width-14,6);
            Box(new Rect(rail.x-1,rail.y-1,rail.width+2,rail.height+2),new Color(0,0,0,.6f));
            if(kind==LootKinds.Club && maximum is > 0 and <= 12)
            {
                const float notchGap=2;
                float notch=(rail.width-notchGap*(maximum-1))/maximum;
                for(int i=0;i<maximum;i++)
                    Box(new Rect(rail.x+i*(notch+notchGap),rail.y,notch,rail.height),
                        i<remaining?color:new Color(1,1,1,.12f));
            }
            else
            {
                Box(rail,new Color(1,1,1,.12f));
                Box(new Rect(rail.x,rail.y,rail.width*share,rail.height),color);
            }
        }
        // A small brass key: a ring on the left, the shaft and two teeth on the right.
        static void KeyIcon(Rect r)
        {
            float ring=r.height;
            Frame(new Rect(r.x,r.y,ring,ring),3,Brass);
            Box(new Rect(r.x+ring,r.center.y-1.5f,r.width-ring,3),Brass);
            Box(new Rect(r.xMax-4,r.center.y,3,r.height*.5f),Brass);
            Box(new Rect(r.xMax-9,r.center.y,3,r.height*.35f),Brass);
        }
        static void Frame(Rect r,float t,Color color)
        {
            Box(new Rect(r.x,r.y,r.width,t),color); Box(new Rect(r.x,r.yMax-t,r.width,t),color);
            Box(new Rect(r.x,r.y,t,r.height),color); Box(new Rect(r.xMax-t,r.y,t,r.height),color);
        }

        void Coins(float w,float pad)
        {
            const float side=40;
            var emblem=new Rect(w-pad-side,20,side,side);
            if(!coinDisc) coinDisc=MakeIcon(64,64,(x,y)=>Vector2.Distance(new Vector2(x,y),new Vector2(32,32))-30);
            if(!coinRing) coinRing=MakeIcon(64,64,(x,y)=>Mathf.Abs(Vector2.Distance(new Vector2(x,y),new Vector2(32,32))-23)-2.5f);
            DrawTinted(emblem,coinDisc,Brass);
            DrawTinted(emblem,coinRing,new Color(.55f,.36f,.14f));
            Text(emblem,"M",17,new Color(.42f,.26f,.09f),TextAnchor.MiddleCenter,true);
            Text(new Rect(emblem.x-170,emblem.y,160,side),ShopCatalog.Coins.ToString(),24,Paper,TextAnchor.MiddleRight,true);
        }

        void VoiceIndicator(float x,float y)
        {
            var back=new Rect(x,y,96,46);
            Theme.Panel(back, hud: true);
            if(!voiceDot) voiceDot=MakeIcon(32,32,(px,py)=>Vector2.Distance(new Vector2(px,py),new Vector2(16,16))-13);
            if(!microphone) microphone=MakeIcon(40,56,MicrophoneShape);
            float pulse=.65f+.35f*Mathf.Abs(Mathf.Sin(Time.unscaledTime*4));
            DrawTinted(new Rect(back.x+14,back.center.y-7,14,14),voiceDot,new Color(.92f,.22f,.16f,pulse));
            DrawTinted(new Rect(back.x+44,back.y+6,25,34),microphone,Paper);
        }
        // Signed distance in pixels of a microphone glyph drawn top-down on a 40x56 grid.
        static float MicrophoneShape(float x,float y)
        {
            float capsule=Capsule(x,y,20,8,20,26,8);
            float arc=Mathf.Abs(Vector2.Distance(new Vector2(x,y),new Vector2(20,24))-13)-2.2f;
            if(y<24) arc=Mathf.Max(arc,24-y);
            float stem=Box2(x,y,20,43,2.2f,6);
            float foot=Box2(x,y,20,50,9,2.2f);
            return Mathf.Min(Mathf.Min(capsule,arc),Mathf.Min(stem,foot));
        }
        static float Capsule(float x,float y,float ax,float ay,float bx,float by,float r)
        {
            var p=new Vector2(x,y); var a=new Vector2(ax,ay); var b=new Vector2(bx,by);
            float t=Mathf.Clamp01(Vector2.Dot(p-a,b-a)/(b-a).sqrMagnitude);
            return Vector2.Distance(p,a+t*(b-a))-r;
        }
        static float Box2(float x,float y,float cx,float cy,float hx,float hy)
        {
            float dx=Mathf.Abs(x-cx)-hx, dy=Mathf.Abs(y-cy)-hy;
            return new Vector2(Mathf.Max(dx,0),Mathf.Max(dy,0)).magnitude+Mathf.Min(Mathf.Max(dx,dy),0);
        }
        // White texture whose alpha covers the shape; distance is measured in pixels from the top-left corner.
        static Texture2D MakeIcon(int width,int height,Func<float,float,float> distance)
        {
            var icon=new Texture2D(width,height,TextureFormat.RGBA32,false){name="Значок HUD",wrapMode=TextureWrapMode.Clamp,filterMode=FilterMode.Bilinear,hideFlags=HideFlags.DontSave};
            var pixels=new Color32[width*height];
            for(int row=0;row<height;row++)
                for(int col=0;col<width;col++)
                {
                    float d=distance(col+.5f,row+.5f);
                    byte a=(byte)(Mathf.Clamp01(.5f-d)*255);
                    pixels[(height-1-row)*width+col]=new Color32(255,255,255,a);
                }
            icon.SetPixels32(pixels); icon.Apply(false,true);
            return icon;
        }
        static void DrawTinted(Rect rect,Texture2D texture,Color color)
        {
            Color old=GUI.color; GUI.color=color; GUI.DrawTexture(rect,texture,ScaleMode.StretchToFill,true); GUI.color=old;
        }
        void Chat()
        {
            var rect=new Rect(28,canvas.height-177,Mathf.Min(630,canvas.width*.55f),44);
            Theme.Field(rect, true); GUI.SetNextControlName("draft");
            chatDraft=GUI.TextField(FieldInterior(rect),chatDraft,240,input);
        }
        static int Sector(Vector2 offset)
        {
            float angle=Mathf.Repeat(Mathf.Atan2(offset.x,-offset.y)*Mathf.Rad2Deg+45,360);
            return Mathf.FloorToInt(angle/90)%4;
        }
        void Wheel()
        {
            for(int i=0;i<4;i++)
            {
                float radians=i*Mathf.PI*.5f;
                Vector2 center=canvas.center+new Vector2(Mathf.Sin(radians)*147,-Mathf.Cos(radians)*110);
                var rect=new Rect(center.x-78,center.y-22,156,44);
                Theme.Control(rect, i==emote ? Theme.emoteSelected : Theme.emote, i==emote);
                Text(rect,Gestures[i],20,Paper,TextAnchor.MiddleCenter,true);
            }
        }
    }
}
