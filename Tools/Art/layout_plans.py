"""Draw the three MeowDeep plans from the coordinates authored in the Unity editor scripts."""
from pathlib import Path
import math
import os
import re
from PIL import Image, ImageDraw, ImageFont

from art_paths import artist_root

ROOT = Path(__file__).resolve().parents[2]
EDITOR = ROOT / "Game/Assets/KittenFall/Editor"
OUT = artist_root(ROOT) / "Design"
OUT.mkdir(parents=True, exist_ok=True)
LOBBY = (EDITOR / "WorldAuthor.cs").read_text(encoding="utf8")
STAGE = (EDITOR / "StageKits.cs").read_text(encoding="utf8")
NUMBER = r"-?(?:\d+(?:\.\d*)?|\.\d+)f?"
VECTOR = rf"new Vector3\(\s*({NUMBER}),\s*({NUMBER}),\s*({NUMBER})\s*\)"

def values(groups):
    return tuple(float(x.rstrip("f")) for x in groups)

def match(text, pattern):
    found = re.search(pattern, text, re.S)
    if found is None:
        raise ValueError("Could not locate authored geometry: " + pattern)
    return found

def stage_point(name):
    return values(match(STAGE, rf"Vector3 {name}\s*=\s*"+VECTOR).groups())

def stage_array(name):
    body = match(STAGE, rf"Vector3\[\] {name}\s*=\s*\{{(.*?)\}};")[1]
    return [values(row) for row in re.findall(VECTOR, body)]

def lobby_point(name):
    return values(match(LOBBY, rf"map\.{name}\s*=\s*"+VECTOR).groups())

def lobby_shape(name):
    call = match(LOBBY, rf'Shape\("{name}",[^\n]+')[0]
    vectors = [values(x) for x in re.findall(VECTOR, call)]
    if len(vectors) != 2: raise ValueError(call)
    return vectors

def floor_furniture(pattern):
    return values(match(STAGE, pattern).groups())

def xz(p):
    return p[0], p[2]

def coords(p):
    def numeric(v):
        return f"{v:g}".replace(".",",")
    return f"X {numeric(p[0])}   Z {numeric(p[2])}"

PAPER = "#ece7d9"
SHEET = "#f8f4e9"
INK = "#223b3c"
MUTED = "#516965"
FAINT = "#cccbb8"
TEAL = "#24736d"
GREEN = "#135e5b"
BRASS = "#986426"
VERMILION = "#9c4d3c"
SLATE = "#49555c"
FONT_DIR = Path(os.environ.get("WINDIR", "C:/Windows")) / "Fonts"
def font(size, bold=False):
    return ImageFont.truetype(str(FONT_DIR/("segoeuib.ttf" if bold else "segoeui.ttf")),size)

class Drawing:
    def __init__(self, title, subtitle, height, area):
        self.w, self.h = 1560, height
        self.image = Image.new("RGB", (self.w,self.h), PAPER)
        self.draw = ImageDraw.Draw(self.image)
        self.bounds = area
        self.scale = 32
        self.x = 98
        self.y = 219
        self.text((58,28),"MeowDeep",29,TEAL,True)
        self.text((56,73),title,48,INK,True)
        self.text((59,145),subtitle,22,MUTED)
        self.line([(58,190),(1502,190)],INK,2)
        self.legend_x = 1063

    def text(self, xy, label, size=20, color=INK, bold=False, anchor=None):
        self.draw.text(xy,label,fill=color,font=font(size,bold),anchor=anchor)

    def line(self, points, color, width=1):
        self.draw.line(points,fill=color,width=width)

    def p(self, x, z):
        xl, xr, zb, zt = self.bounds
        return round(self.x+(x-xl)*self.scale),round(self.y+(zt-z)*self.scale)

    def box(self, x, z, w, d, fill, border=None, width=1):
        self.draw.rectangle([self.p(x-w/2,z+d/2),self.p(x+w/2,z-d/2)],fill=fill,outline=border,width=width)

    def circle(self,x,z,r,fill,border=None,width=1):
        self.draw.ellipse([self.p(x-r,z+r),self.p(x+r,z-r)],fill=fill,outline=border,width=width)

    def grid(self):
        xl,xr,zb,zt=self.bounds
        self.draw.rectangle([self.p(xl,zt),self.p(xr,zb)],fill=SHEET)
        for x in range(math.ceil(xl/2)*2,int(xr)+1,2):
            self.line([self.p(x,zb),self.p(x,zt)],"#dddbcc",1)
            if x%4==0:
                xx,yy=self.p(x,zb); self.text((xx,yy+14),str(x),16,MUTED,anchor="mt")
        for z in range(math.ceil(zb/2)*2,int(zt)+1,2):
            self.line([self.p(xl,z),self.p(xr,z)],"#dddbcc",1)
            if z%4==0:
                xx,yy=self.p(xl,z);self.text((xx-13,yy),str(z),16,MUTED,anchor="rm")
        xx,yy=self.p(xr,zb)
        self.text((xx+10,yy+11),"+X",16,TEAL,True)
        xx,yy=self.p(xl,zt)
        self.text((xx-38,yy-2),"+Z",16,TEAL,True)

    def badge(self, x, z, label, color, radius=14):
        a,b=self.p(x,z)
        self.draw.ellipse((a-radius,b-radius,a+radius,b+radius),fill=color,outline=SHEET,width=2)
        self.text((a,b-1),str(label),17,SHEET,True,"mm")

    def legend(self, rows):
        x=self.legend_x; y=214
        for mark,title,caption,col in rows:
            self.draw.ellipse((x,y+7,x+36,y+43),fill=col)
            self.text((x+18,y+24),mark,20,SHEET,True,"mm")
            self.text((x+53,y),title,24,INK,True)
            self.text((x+54,y+37),caption,18,MUTED)
            y+=78

    def footer(self, terms):
        x,y=98,self.h-90
        self.line([(58,y-18),(1502,y-18)],FAINT,2)
        for label,color in terms:
            self.draw.rectangle((x,y+9,x+22,y+23),fill=color)
            self.text((x+32,y),label,20,MUTED)
            x+=round(self.draw.textlength(label,font=font(20)))+72
        x=1343
        self.line([(x,y+20),(x+128,y+20)],INK,3)
        for a in (x,x+64,x+128):
            self.line([(a,y+14),(a,y+25)],INK,2)
        self.text((x+64,y+30),"4 м",16,MUTED,anchor="mt")

    def save(self,file):
        self.image.save(OUT/file,optimize=True)

def lobby():
    _, extent = lobby_shape("Terrazzo")
    dx, dz = extent[0]/2, extent[2]/2
    g=Drawing("Зал отправления","Шесть мест в отряде  /  Вид сверху",1030,(-dx,dx,-dz,dz))
    g.grid()
    g.draw.rectangle([g.p(-dx,dz),g.p(dx,-dz)],outline=INK,width=5)
    # Preserve C# integer division in the spawn grid.
    rx=rf"new Vector3\(\s*({NUMBER})\s*\+\s*i\s*%\s*(\d+)\s*\*\s*({NUMBER}),\s*{NUMBER},\s*({NUMBER})\s*-\s*i\s*/\s*(\d+)\s*\*\s*({NUMBER})\)"
    start_x,n,step_x,start_z,cols,step_z=values(match(LOBBY,rx).groups())
    pad_dims=values(match(LOBBY,rf'"Spawn pad "[^\n]*?'+VECTOR).groups())
    for i in range(6):
        x=start_x+i%int(n)*step_x;z=start_z-i//int(cols)*step_z
        g.box(x,z,pad_dims[0],pad_dims[2],"#e2e1cd",MUTED,2)
        g.circle(x,z,.35,None,BRASS,2)
        g.badge(x,z,str(i+1),TEAL,11)
    platform,ps=lobby_shape("Assembly platform")
    g.box(*xz(platform),ps[0],ps[2],"#c3c9c2",SLATE,3)
    spare,ss=lobby_shape("Spare platform")
    g.box(*xz(spare),ss[0],ss[2],"#e0dfd0",MUTED,2)
    cube=lobby_point("cube");desk=lobby_point("slots");fur=lobby_point("color")
    cube_w=values(match(LOBBY,rf'"Launch cube"[^\n]*Vector3.one\*({NUMBER})').groups())[0]
    desk_dims=values(match(LOBBY,rf'"Run desk"[^\n]*?'+VECTOR).groups())
    fur_dims=values(match(LOBBY,rf'"Fur color"[^\n]*?'+VECTOR).groups())
    g.box(*xz(cube),cube_w,cube_w,"#c09a5d",BRASS,2)
    g.badge(*xz(cube),"B",BRASS,13)
    g.box(*xz(desk),desk_dims[0],desk_dims[2],SLATE,INK,2)
    g.badge(*xz(desk),"C",GREEN)
    g.box(*xz(fur),fur_dims[0],fur_dims[2],"#a5b8ad",INK,2)
    g.badge(*xz(fur),"D",GREEN)
    g.badge(*xz(spare),"E",SLATE)
    g.badge(start_x+.5*step_x*(n-1),start_z-step_z-2,"A",TEAL)
    g.legend([("A","Старт отряда","Шесть персональных площадок",TEAL),
              ("B","Куб спуска",coords(cube),BRASS),
              ("C","Журнал забегов",coords(desk),GREEN),
              ("D","Выбор окраса",coords(fur),GREEN),
              ("E","Свободная платформа",coords(spare),SLATE)])
    g.footer([("Граница лобби",INK),("Площадки",MUTED),("Куб запуска",BRASS)])
    g.save("lobby.png")

def dungeon(fifth):
    edges=match(STAGE,r"float\[\]\[\] TileEdges\s*=\s*\{(.*?)\n\s*\};")[1]
    spanrows=[values(re.findall(NUMBER,txt)) for txt in re.findall(r"new float\[\]\s*\{([^}]+)\}",edges)]
    xl,xr=spanrows[0][0],spanrows[-1][-1]
    g=Drawing("Казармы" if fifth else "Первые четыре этажа",
              "Этаж 5  /  Узлы сборки в третьем зале" if fifth else "Служебный ход  /  Библиотека  /  Алхимические залы  /  Затопленные стоки",
              965 if fifth else 925,(xl,xr,-6,6))
    g.grid()
    walls=(spanrows[0][-1],spanrows[1][-1])
    if not fifth:
        edges=values(re.findall(NUMBER,match(STAGE,r"float\[\] edges = \{([^}]+)\}")[1]))
        for a,b in ((edges[1],edges[2]),(edges[3],edges[4])):
            g.box((a+b)/2,0,b-a,12,"#bedad2")
            for z in range(-5,6):
                if abs(z)>1:g.line([g.p(a+.15,z-.13),g.p(b-.15,z+.13)],"#90bbb3",2)
            g.box((a+b)/2,0,b-a+.36,2.4,"#d4d6c6",MUTED,2)
            for z in [-.84,-.42,0,.42,.84]:
                g.line([g.p(a-.17,z),g.p(b+.17,z)],"#96a79a",1)
    g.draw.rectangle([g.p(xl,6),g.p(xr,-6)],outline=INK,width=7)
    for x in walls:
        g.line([g.p(x,-6),g.p(x,-2)],INK,8)
        g.line([g.p(x,2),g.p(x,6)],INK,8)
    tables=floor_furniture(rf"float tableX = index == 0 \? ({NUMBER}) : index == 1 \? ({NUMBER}) : ({NUMBER})")
    props=floor_furniture(rf"float propX = index == 0 \? ({NUMBER}) : index == 1 \? ({NUMBER}) : ({NUMBER})")
    for x in tables:
        g.box(x,4.55,2.15,1.2,"#b4b7a6",MUTED,2)
        for s in (-.84,.84):g.line([g.p(x+s,4.12),g.p(x+s,4.98)],MUTED,2)
    for x,z in [(v,-4.78) for v in props]+[(-12.4,4.47)]:
        g.draw.polygon([g.p(x-.25,z),g.p(x,z+.23),g.p(x+.25,z),g.p(x,z-.23)],fill="#ac9d80")
    starts=stage_array("Spawns")
    for i,p in enumerate(starts):
        g.badge(*xz(p),str(i+1),TEAL,10)
    g.badge(sum(p[0] for p in starts)/len(starts),0,"A",TEAL)
    points={k:stage_point(v) for k,v in zip("BCDEH",("LocalPart","HandIn","Exit","Enemy","Key"))}
    g.box(*xz(points["D"]),2.7,2.7,"#c5c9bd",SLATE,2)
    for name in "BCDE":
        g.badge(*xz(points[name]),name,VERMILION if name=="E" else BRASS if name=="B" else GREEN)
    rows=[("A","Вход","Шесть точек появления",TEAL),
          ("B","Местный артефакт",coords(points["B"]),BRASS),
          ("C","Приёмный узел",coords(points["C"]),GREEN),
          ("D","Подъёмник",coords(points["D"]),GREEN),
          ("E","Пост одержимого",coords(points["E"]),VERMILION)]
    if fifth:
        for letter,key in (("F","ReturnedParts"),("G","Sockets")):
            places=stage_array(key)
            for i,p in enumerate(places):
                g.badge(*xz(p),str(i+1),TEAL if letter=="F" else BRASS,10)
            top=max(places,key=lambda p:p[2])
            g.badge(top[0],top[2]+.92,letter,TEAL if letter=="F" else BRASS,12)
        g.badge(*xz(points["H"]),"H",BRASS)
        rows += [("F","Вернувшиеся части","Четыре подставки",TEAL),
                 ("G","Гнёзда сборки","Пять вкладов",BRASS),
                 ("H","Итоговый ключ",coords(points["H"]),BRASS)]
    g.legend(rows)
    y=693
    g.text((96,y),"Переходы",22,INK,True)
    g.text((96,y+40),"Проёмы на X -4 и X 4 соединяют залы вдоль центральной оси Z 0.",21,MUTED)
    if fifth:
        g.text((96,y+89),"Доставьте пять частей в G, заберите ключ в H и передайте его в C.",21,MUTED)
    else:
        g.text((96,y+80),"Бирюзовым показаны каналы этажа 4. Мостки пересекают их при Z 0.",19,MUTED)
    g.footer([("Стены",INK),("Столы",MUTED),("Обстановка","#ac9d80")])
    g.save("dungeon5.png" if fifth else "dungeon1-4.png")

if __name__ == "__main__":
    lobby()
    dungeon(False)
    dungeon(True)
