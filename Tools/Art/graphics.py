"""Draw the supersampled in-game cursor."""
from pathlib import Path
from PIL import Image, ImageDraw
root=Path(__file__).resolve().parents[2]
dst=root/"Game/Assets/MeowArt/Interface"
dst.mkdir(parents=True,exist_ok=True)
ink="#192731"; cream="#f4ead8"; teal="#47878a"
im=Image.new("RGBA",(128,128));d=ImageDraw.Draw(im)
pts=[(7,7),(18,98),(40,75),(63,117),(80,108),(57,67),(91,64)]
d.polygon(pts,fill=cream,outline=ink,width=7)
d.line([(18,27),(27,70),(38,60)],fill=teal,width=7)
im.resize((32,32),Image.Resampling.LANCZOS).save(dst/"Cursor.png")
