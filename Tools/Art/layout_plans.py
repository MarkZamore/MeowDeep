"""Draw the lobby plan from the markers and collision layout supplied with the artist prefab."""
from pathlib import Path
import math
import os
import json
from PIL import Image, ImageDraw, ImageFont

from art_paths import artist_root

ROOT = Path(__file__).resolve().parents[2]
OUT = artist_root(ROOT) / "Design"
OUT.mkdir(parents=True, exist_ok=True)
LAYOUT = ROOT / "Game/Assets/MeowdeepLobby/LobbyLayout.json"

def unity_point(entry):
    east, north, up = entry["p"]
    return -east, up, -north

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
        x=self.w-58-4*self.scale
        self.line([(x,y+20),(x+4*self.scale,y+20)],INK,3)
        for a in (x,x+2*self.scale,x+4*self.scale):
            self.line([(a,y+14),(a,y+25)],INK,2)
        self.text((x+2*self.scale,y+30),"4 м",16,MUTED,anchor="mt")

    def save(self,file):
        self.image.save(OUT/file,optimize=True)

def lobby():
    layout = json.loads(LAYOUT.read_text(encoding="utf8"))
    floor = next(c for c in layout["colliders"] if c["name"] == "Floor")
    dx, dz = floor["size"][0]/2, floor["size"][1]/2
    g = Drawing("Зал ночной гильдии", "Шесть мест в отряде  /  Вид сверху", 1030, (-dx,dx,-dz,dz))
    g.scale = 66
    g.grid()
    for c in layout["colliders"]:
        if c["name"] == "Floor":
            continue
        x, _, z = unity_point(c)
        w, d, _ = c["size"]
        angle = math.radians(c["yaw"])
        points = [g.p(x+i*math.cos(angle)-j*math.sin(angle), z+i*math.sin(angle)+j*math.cos(angle))
                  for i,j in ((-w/2,-d/2),(-w/2,d/2),(w/2,d/2),(w/2,-d/2))]
        g.draw.polygon(points, fill=FAINT, outline=MUTED)
    markers = {p["name"]: unity_point(p) for p in layout["markers"]}
    for n in range(1,7):
        x, _, z = markers[f"Spawn_Player_{n:02d}"]
        g.badge(x,z,str(n),TEAL)
    legend = []
    for marker, letter, label in (("Shop","Л","Лавка"),("RunSettings","Н","Настройки забега"),
                                 ("Wardrobe","Г","Гардероб"),("LevelStart","С","Спуск")):
        point = markers["Interact_"+marker]
        g.badge(point[0],point[2],letter,BRASS)
        legend.append((letter,label,coords(point),BRASS))
    g.legend(legend)
    g.footer([("Места отряда",TEAL),("Игровые станции",BRASS)])
    g.save("lobby.png")

if __name__ == "__main__":
    lobby()
