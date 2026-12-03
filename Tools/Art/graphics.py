"""Draw the application mark and cursor as original, supersampled print shapes."""
from pathlib import Path
import math
from PIL import Image, ImageDraw
root=Path(__file__).resolve().parents[2]
dst=root/"Game/Assets/MeowArt/Interface"
dst.mkdir(parents=True,exist_ok=True)
size=1024
im=Image.new("RGBA",(size,size))
d=ImageDraw.Draw(im)
ink="#192731"; brass="#e4b66a"; cream="#f4ead8"; teal="#47878a"
d.rounded_rectangle((20,20,1004,1004),radius=212,fill=ink)
d.rounded_rectangle((44,44,980,980),radius=196,outline="#305057",width=14)
for radius,width in [(379,6),(352,4)]:
    d.ellipse((512-radius,507-radius,512+radius,507+radius),outline=brass,width=width)
for j in range(32):
    a=math.tau*j/32
    r=346 if j%4 else 331
    d.line([(512+math.cos(a)*r,507+math.sin(a)*r),(512+math.cos(a)*371,507+math.sin(a)*371)],fill=brass,width=7 if j%4==0 else 3)
d.polygon([(274,488),(279,267),(421,356),(506,336),(604,356),(749,268),(749,490),
           (795,548),(732,614),(659,656),(512,764),(353,657),(280,609),(232,546)],fill=cream)
d.polygon([(302,315),(396,374),(313,403)],fill=teal)
d.polygon([(620,374),(724,317),(712,406)],fill=teal)
d.polygon([(336,477),(443,499),(429,535),(375,529)],fill=ink)
d.polygon([(591,502),(693,475),(654,529),(605,537)],fill=ink)
d.polygon([(457,573),(566,573),(512,622)],fill=ink)
d.polygon([(379,660),(510,711),(652,653),(513,826)],fill=teal)
d.line([(453,713),(508,756),(570,698)],fill=cream,width=8)
for side in (-1,1):
    for j in (0,1):
        d.line([(512+side*172,564+j*22),(512+side*289,546+j*30)],fill=ink,width=9)
im.resize((512,512),Image.Resampling.LANCZOS).save(dst/"MeowDeepIcon.png")
side=4
im=Image.new("RGBA",(128,128));d=ImageDraw.Draw(im)
pts=[(7,7),(18,98),(40,75),(63,117),(80,108),(57,67),(91,64)]
d.polygon(pts,fill=cream,outline=ink,width=7)
d.line([(18,27),(27,70),(38,60)],fill=teal,width=7)
im.resize((32,32),Image.Resampling.LANCZOS).save(dst/"Cursor.png")
