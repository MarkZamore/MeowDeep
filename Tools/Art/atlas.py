"""Typeset the new source-art studies in a portable two-page PNG atlas."""
from pathlib import Path
from PIL import Image, ImageDraw, ImageFont
import os

from art_paths import artist_root

ROOT=Path(__file__).resolve().parents[2]
SRC=ROOT/"Build/Checks/ArtStudies"
DEST=artist_root(ROOT)/"Design"
DEST.mkdir(parents=True,exist_ok=True)
FONTS=Path(os.environ.get("WINDIR","C:/Windows"))/"Fonts"
def font(size,bold=False):
    return ImageFont.truetype(str(FONTS/("segoeuib.ttf" if bold else "segoeui.ttf")),size)
paper="#e8e1d0";ink="#24383b";soft="#576967";rule="#b8b6a4";teal="#236863"
w,h=1560,1220
canvas=Image.new("RGB",(w,h),paper);d=ImageDraw.Draw(canvas)
def tag(x,y,text):
    d.text((x,y),text,font=font(20,True),fill=teal)
def crop(name,rect):
    im=Image.open(SRC/(name+".png")).convert("RGBA")
    bounds=im.getchannel("A").getbbox()
    im=im.crop(bounds)
    x,y,width,height=rect
    scale=min(width/im.width,height/im.height)
    im=im.resize((round(im.width*scale),round(im.height*scale)),Image.Resampling.LANCZOS)
    canvas.paste(im,(x+(width-im.width)//2,y+(height-im.height)//2),im)
def head(label):
    d.text((61,32),"MeowDeep",font=font(61,True),fill=ink)
    d.text((63,116),label,font=font(27),fill=soft)
    d.line((62,177,w-62,177),fill=ink,width=2)
head("Материалы, персонажи и находки")
tag(65,200,"ПЕРСОНАЖИ")
for j,(name,caption) in enumerate((("Wayfarer","Путешественник"),("Watcher","Одержимый кот"))):
    x=63+729*j
    crop(name,(x+20,258,650,408))
    d.text((x+20,670),caption,font=font(30,True),fill=ink)
    d.text((x+20,722),"Риг 9 костей   /   Высота 1,29 м",font=font(22),fill=soft)
d.line((62,795,w-62,795),fill=rule,width=2)
tag(65,822,"АРТЕФАКТЫ")
crop("Relics",(84,874,1392,228))
for j,label in enumerate(("Жаровня","Колокол","Маска эха","Груз","Окуляр","Ключ")):
    d.text((176+j*241,1126),label,font=font(21,True),fill=ink,anchor="mt")
canvas.save(DEST/"Cast-and-relics.png",optimize=True)
canvas=Image.new("RGB",(w,h),paper);d=ImageDraw.Draw(canvas)
head("Модульная архитектура пяти этажей")
names=("Служебный ход","Библиотека","Алхимические залы","Затопленные стоки","Казармы")
colors=("#526876","#8b664f","#697585","#547369","#645661")
for i,name in enumerate(names):
    r,c=divmod(i,3);x=62+c*482;y=212+r*460
    crop("Stage"+str(i+1),(x,y,457,322))
    d.rectangle((x,y+342,x+41,y+347),fill=colors[i])
    d.text((x,y+365),name,font=font(28,True),fill=ink)
    d.text((x,y+414),f"Meowdeep_Stage{i+1:02d}.fbx",font=font(20),fill=soft)
x=62+2*482;y=672
d.line((x,y+60,x+420,y+60),fill=rule,width=2)
tag(x,y+90,"БАЗОВЫЙ МОДУЛЬ")
d.text((x,y+136),"4 × 4 м",font=font(55,True),fill=ink)
d.text((x,y+229),"Высота стены 3 м",font=font(24),fill=soft)
d.text((x,y+275),"Проём между залами 4 м",font=font(24),fill=soft)
canvas.save(DEST/"Dungeon-kits.png",optimize=True)
