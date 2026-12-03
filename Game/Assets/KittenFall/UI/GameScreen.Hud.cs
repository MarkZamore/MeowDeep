using System;
using UnityEngine;

namespace MeowDeep
{
    public sealed partial class GameScreen
    {
        static readonly string[] Relics={"","Горячая жаровня","Шумный колокол","Маска эха","Свинцовый груз","Мерцающий окуляр","Собранный ключ"};
        static readonly string[] Gestures={"Лапа-лицо","Поклон","Паника","Диско"};
        static readonly Color Glass=new Color(.029f,.043f,.048f,.85f);
        string Hint(Station target, CrewMember local)
        {
            if (target==null) return "";
            bool host=Expedition.I.IsHost;
            switch(target.kind)
            {
                case StationKind.Slots: return host?"Выбрать забег":"Забег выбирает хост";
                case StationKind.Cube: return host?(Expedition.I.State.countdown>=0?"Отменить отсчёт":"Запустить отсчёт"):"Куб запуска";
                case StationKind.Color: return "Цвет шерсти";
                case StationKind.Socket: return local.held is >=1 and <=5?"Вставить артефакт":"Гнездо сборки";
                case StationKind.Key: return local.held==0?"Подобрать ключ":"Руки заняты";
                case StationKind.Part: return local.held==0?"Подобрать артефакт":"Руки заняты";
                case StationKind.HandIn: return local.held>0?"Передать предмет":"Узел передачи";
                case StationKind.Exit: return Expedition.I.State.exitOpen?"Соберитесь на площадке":"Выход закрыт";
                default: return "";
            }
        }
        void Hud()
        {
            var game=Expedition.I;
            var state=game?.State; var local=Local;
            if (local==null || state==null) return;
            float w=canvas.width, h=canvas.height;
            if (state.floor is >=1 and <=5 && GameSettings.Data.signalNoise)
            {
                if (!signalGrain) signalGrain = MakeSignalGrain();
                int tick = Mathf.FloorToInt(Time.unscaledTime * 18);
                GUI.DrawTextureWithTexCoords(canvas, signalGrain,
                    new Rect((tick * 17 & 63) / 64f, (tick * 29 & 63) / 64f, w / 96f, h / 96f));
                float shift=Mathf.Floor(Time.unscaledTime*9)%6;
                for (float y=shift;y<h;y+=6) Box(new Rect(0,y,w,1),new Color(0,0,0,.025f));
                float sweep=Mathf.Repeat(Time.unscaledTime*23,h+90)-90;
                Box(new Rect(0,sweep,w,12),new Color(.68f,.78f,.83f,.014f));
            }
            if (local.hurt>0)
            {
                Color red=new Color(.8f,.08f,.045f,Mathf.Clamp01(local.hurt*2)*.36f);
                for(int i=0;i<5;i++)
                {
                    float inset=i*9;
                    Box(new Rect(inset,inset,w-2*inset,9),red);
                    Box(new Rect(inset,h-inset-9,w-2*inset,9),red);
                    Box(new Rect(inset,inset,9,h-2*inset),red);
                    Box(new Rect(w-inset-9,inset,9,h-2*inset),red);
                    red.a*=.72f;
                }
                if(local.directionalHit)
                {
                    Vector3 from=state.enemyPosition-local.position;
                    float angle=Mathf.Atan2(from.x,from.z)*Mathf.Rad2Deg-local.yaw;
                    var saved=GUI.matrix;
                    GUIUtility.RotateAroundPivot(angle,canvas.center);
                    Text(new Rect(canvas.center.x-20,canvas.center.y-85,40,40),"▲",27,new Color(1,.28f,.19f),TextAnchor.MiddleCenter,true);
                    GUI.matrix=saved;
                }
            }
            if (local.hp>0)
            {
                Box(new Rect(canvas.center.x-2,canvas.center.y-2,4,4),new Color(.95f,.94f,.88f,.9f));
                var target=CrewMotion.Aim(local);
                string action=Hint(target,local);
                if (!string.IsNullOrEmpty(action))
                {
                    var line=new Rect(canvas.center.x-173,h*.70f,346,41);
                    Box(line,Glass);
                    string prefix=target.kind==StationKind.Exit?"":"["+CrewControls.Label("interact")+"]  ";
                    Text(line,prefix+action,19,Paper,TextAnchor.MiddleCenter,true);
                }
            }
            const float pad=28;
            var meter=new Rect(pad,h-pad-80,282,80);
            Box(meter,Glass); Box(new Rect(meter.x,meter.y,3,meter.height),Brass);
            float left=meter.x+14, right=meter.xMax-14;
            Text(new Rect(left,meter.y+4,141,32),local.hp>0?"Здоровье":"Наблюдение",19,Paper,TextAnchor.MiddleLeft,true);
            if(local.hp>0)
            {
                Text(new Rect(right-108,meter.y+4,108,32),local.hp+" / 100",19,Paper,TextAnchor.MiddleRight,true);
                Gauge(new Rect(left,meter.y+37,right-left,6),local.hp/100f,new Color(.78f,.35f,.27f));
                Text(new Rect(left,meter.y+44,145,26),"Выносливость",15,Muted);
                Gauge(new Rect(left+151,meter.y+56,right-left-151,5),local.stamina/4,new Color(.63f,.77f,.68f));
            }
            else
            {
                string spectator = state.phase=="Dungeon" && !local.participated
                    ? (state.floor<5 ? "Вы войдёте в игру на следующем этаже." : "Вы войдёте в игру после возврата в лобби.")
                    : "Вы наблюдаете за отрядом.";
                Text(new Rect(left,meter.y+34,right-left,41),spectator,16,Muted,TextAnchor.MiddleLeft,false,true);
            }
            if(local.held>0 && local.held<Relics.Length)
            {
                var item=new Rect(w-pad-280,h-pad-49,280,49);
                Box(item,Glass);
                Text(item,Relics[local.held]+"    ["+CrewControls.Label("drop")+"]",20,Paper,TextAnchor.MiddleCenter);
            }
            if (RadioLink.Migrating)
            {
                var rect=new Rect(canvas.center.x-200,24,400,54);
                Box(rect,Glass);
                Text(rect,"Передача хоста…",23,Brass,TextAnchor.MiddleCenter,true);
            }
            else if (state.countdown>=0)
            {
                var rect=new Rect(canvas.center.x-140,24,280,54);
                Box(rect,Glass);
                Text(rect,"Спуск через  "+Mathf.CeilToInt(state.countdown)+" с",23,Brass,TextAnchor.MiddleCenter,true);
            }
            else if (!string.IsNullOrEmpty(game.Message))
                Text(new Rect(pad,22,w-2*pad,45),RadioLink.Clean(game.Message),18,Paper,TextAnchor.UpperLeft);
            string metrics=(GameSettings.Data.showFps?Mathf.RoundToInt(fps)+" FPS   ":"")+
                           (GameSettings.Data.showPing?RadioLink.Ping+" мс":"");
            if(!string.IsNullOrEmpty(metrics)) Text(new Rect(w-235,18,210,30),metrics,16,Muted,TextAnchor.MiddleRight);
            if(RadioLink.SendingVoice)
                Text(new Rect(w-240,53,215,32),"●  В эфире",20,Brass,TextAnchor.MiddleRight,true);
            DrawMessages(page==ScreenPage.Chat ? 8 : 3);
            if(local.flash>0) Box(canvas,Color.white);
        }
        static void Gauge(Rect rect,float normalized,Color fill)
        {
            Box(rect,new Color(.27f,.29f,.30f)); rect.width*=Mathf.Clamp01(normalized); Box(rect,fill);
        }
        void DrawMessages(int count)
        {
            var history=RadioLink.Chat;
            if(history==null || history.Count==0) return;
            int start=Mathf.Max(0,history.Count-count);
            float bottom=canvas.height-(page==ScreenPage.Chat?187:124);
            for(int i=history.Count-1;i>=start;i--)
            {
                var line=history[i];
                string value=(line.dead?"[Наблюдатели] ":"")+RadioLink.Clean(line.name)+": "+RadioLink.Clean(line.text);
                var rect=new Rect(28,bottom-25,Mathf.Min(630,canvas.width*.55f),25);
                plain.fontSize=17; plain.wordWrap=true; plain.padding=new RectOffset();
                float height=Mathf.Clamp(plain.CalcHeight(new GUIContent(value),rect.width-14)+6,25,116);
                rect.height=height; rect.y=bottom-height;
                Box(rect,new Color(.016f,.024f,.028f,.70f));
                Text(new Rect(rect.x+7,rect.y,rect.width-14,rect.height),value,17,line.dead?Muted:Paper,TextAnchor.MiddleLeft,false,true);
                bottom-=height+2;
            }
        }
        void Chat()
        {
            var rect=new Rect(28,canvas.height-177,Mathf.Min(630,canvas.width*.55f),44);
            Box(rect,Brass); GUI.SetNextControlName("draft");
            chatDraft=GUI.TextField(new Rect(rect.x+2,rect.y+2,rect.width-4,rect.height-4),chatDraft,240,input);
        }
        static int Sector(Vector2 offset)
        {
            float angle=Mathf.Repeat(Mathf.Atan2(offset.x,-offset.y)*Mathf.Rad2Deg+45,360);
            return Mathf.FloorToInt(angle/90)%4;
        }
        void Wheel()
        {
            Box(canvas,new Color(0,0,0,.36f));
            for(int i=0;i<4;i++)
            {
                float radians=i*Mathf.PI*.5f;
                Vector2 center=canvas.center+new Vector2(Mathf.Sin(radians)*147,-Mathf.Cos(radians)*110);
                var rect=new Rect(center.x-78,center.y-22,156,44);
                Box(rect,i==emote?Brass:Glass);
                Text(rect,Gestures[i],20,i==emote?Ink:Paper,TextAnchor.MiddleCenter,true);
            }
        }
    }
}
