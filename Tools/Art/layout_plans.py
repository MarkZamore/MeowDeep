"""Draw the lobby plan from the coordinates authored in the Unity editor scripts."""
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
NUMBER = r"-?(?:\d+(?:\.\d*)?|\.\d+)f?"
VECTOR = rf"new Vector3\(\s*({NUMBER}),\s*({NUMBER}),\s*({NUMBER})\s*\)"

def values(groups):
    return tuple(float(x.rstrip("f")) for x in groups)

def match(text, pattern):
    found = re.search(pattern, text, re.S)
    if found is None:
        raise ValueError("Could not locate authored geometry: " + pattern)
    return found

def lobby_point(name):
    return values(match(LOBBY, rf"map\.{name}\s*=\s*"+VECTOR).groups())

def lobby_shape(name):
    call = match(LOBBY, rf'Shape\("{name}",[^\n]+')[0]
    vectors = [values(x) for x in re.findall(VECTOR, call)]
    if len(vectors) != 2: raise ValueError(call)
    return vectors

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
    spare,ss=lobby_shape("Spare platform")
    g.box(*xz(spare),ss[0],ss[2],"#e0dfd0",MUTED,2)
    shop=lobby_point("shop");desk=lobby_point("slots");fur=lobby_point("color")
    shop_w=values(match(LOBBY,rf'"Shop stand"[^\n]*Vector3.one\*({NUMBER})').groups())[0]
    desk_dims=values(match(LOBBY,rf'"Run desk"[^\n]*?'+VECTOR).groups())
    fur_dims=values(match(LOBBY,rf'"Fur color"[^\n]*?'+VECTOR).groups())
    g.box(*xz(shop),shop_w,shop_w,"#c09a5d",BRASS,2)
    g.badge(*xz(shop),"B",BRASS,13)
    g.box(*xz(desk),desk_dims[0],desk_dims[2],SLATE,INK,2)
    g.badge(*xz(desk),"C",GREEN)
    g.box(*xz(fur),fur_dims[0],fur_dims[2],"#a5b8ad",INK,2)
    g.badge(*xz(fur),"D",GREEN)
    g.badge(*xz(spare),"E",SLATE)
    g.badge(start_x+.5*step_x*(n-1),start_z-step_z-2,"A",TEAL)
    g.legend([("A","Старт отряда","Шесть персональных площадок",TEAL),
              ("B","Магазин",coords(shop),BRASS),
              ("C","Журнал забегов",coords(desk),GREEN),
              ("D","Выбор окраса",coords(fur),GREEN),
              ("E","Свободная платформа",coords(spare),SLATE)])
    g.footer([("Граница лобби",INK),("Площадки",MUTED),("Магазин",BRASS)])
    g.save("lobby.png")

if __name__ == "__main__":
    lobby()
