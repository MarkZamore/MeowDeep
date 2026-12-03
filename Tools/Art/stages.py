"""Author the five 4 m modular interior kits. Run with Blender in background mode."""
import math
import random
import sys
from pathlib import Path
sys.path.insert(0,str(Path(__file__).resolve().parent))
from geometry import Mesh, ROOT, clear, export, save_source

KITS = [
    ("Slate","Mica","Copper","Ember"),       # Pump galleries
    ("Pine","Burgundy","Brass","Ember"),    # Scriptorium
    ("Mica","Violet","Brass","Glass"),      # Retort chambers
    ("Viridian","Moss","Oxide","Glass"),    # Cistern
    ("Slate","Burgundy","Rivet","Ember"),   # Night watch
]

def floor(n, stone, trim, metal, glow):
    mesh=Mesh()
    mesh.box((0,0,-.20),(4,4,.24),"Ink")
    rng=random.Random(n*44)
    if n==2:
        for j in range(8):
            for i in range(2):
                x=-1+i*2
                mesh.box((x,-1.75+j*.5,-.045),(1.98,.485,.09),"Pine",.013)
                for dx in [-.89,.89]: mesh.rod((x+dx,-1.75+j*.5,-.003),(x+dx,-1.75+j*.5,.0),.023,"Ink",6)
    else:
        for j in range(4):
            for i in range(4):
                color=trim if rng.random()<.12 and n in (1,4) else stone
                mesh.box((i-1.5,j-1.5,-.045),(.990,.990,.09),color,.025)
        if n in (1,4):
            mesh.box((0,0,-.023),(.34,4,.04),"Ink")
            for j in range(30):
                mesh.box((0,(j+.5)*4/30-2,-.015),(.31,.045,.03),metal,.012)
        if n==3:
            for x in (-1.85,1.85):
                mesh.box((x,0,-.009),(.037,4,.018),metal)
        if n==5:
            for x in (-1.5,1.5):
                for y in (-1.5,1.5):
                    mesh.rod((x,y,-.012),(x,y,0),.06,metal,8)
    return mesh.obj("Tile")

def wall(n, stone, trim, metal, glow):
    m=Mesh()
    m.box((0,0,1.5),(4,.22,3),"Ink")
    for side in (-1,1):
        y=side*.113
        for row in range(5):
            ends=[-2,-1,0,1,2] if row%2==0 else [-2,-1.5,-.5,.5,1.5,2]
            for x1,x2 in zip(ends,ends[1:]):
                m.box(((x1+x2)/2,y,row*.58+.31),(x2-x1-.025,.09,.55),stone,.018)
        for z,h in ((.12,.24),(2.78,.19),(2.96,.08)):
            m.box((0,y*1.6,z),(4,.19,h),trim,.018)
        for x in (-1.85,1.85):
            m.box((x,y*1.6,1.48),(.16,.21,2.8),metal,.024)
            for z in (.24,1.45,2.71): m.box((x,y*1.75,z),(.25,.20,.075),"Ink",.012)
        if n in (1,4):
            for z,r in ((.49,.081),(.72,.051),(2.58,.053)):
                m.rod((-2,y*2,z),(2,y*2,z),r,metal)
                for x in (-1.36,1.36): m.rod((x-.045,y*2,z),(x+.045,y*2,z),r+.026,"Ink")
        elif n==2:
            m.box((0,y*1.53,1.81),(3.28,.13,1.59),"Pine",.015)
            for z in (1.14,1.82,2.56): m.box((0,y*2,z),(3.5,.27,.11),metal,.012)
            for row in (1.23,1.9):
                rng=random.Random(int(row*100))
                x=-1.5
                while x<1.48:
                    w=rng.uniform(.09,.19); h=rng.uniform(.38,.6)
                    col=rng.choice(("Burgundy","Binding","Mica","Leather"))
                    m.box((x+w/2,y*2,row+h/2),(w-.012,.19,h),col,.012)
                    m.box((x+w/2,y*2.85,row+.10),(w-.025,.014,.025),"Paper")
                    x+=w
        elif n==3:
            for x in (-.75,0,.75):
                points=[(x+.26*math.cos(k*math.tau/6),y*1.7,1.65+.38*math.sin(k*math.tau/6)) for k in range(6)]
                for k in range(6): m.rod(points[k],points[(k+1)%6],.022,metal,6)
            m.box((0,y*1.7,.79),(3.6,.11,.055),metal)
        else:
            for x in (-1.1,0,1.1):
                m.box((x,y*1.6,1.67),(.46,.07,1.26),trim,.03)
                m.piece([(x-.23,y*1.9,1.10),(x+.23,y*1.9,1.10),(x,y*1.9,.86)],[(0,1,2),(2,1,0)],trim)
                m.box((x,y*2,1.87),(.06,.02,.46),metal)
                m.box((x,y*2,1.86),(.31,.03,.06),metal)
    return m.obj("Wall")

def ceiling(n,stone,trim,metal,glow):
    m=Mesh()
    m.box((0,0,.045),(4,4,.09),stone)
    for y in (-1.88,1.88):
        m.box((0,y,-.043),(4,.22,.11),trim,.02)
    if n in (1,2,5):
        for x in (-1,1):
            m.box((x,0,-.024),(.15,4,.07),metal,.015)
    else:
        for x in (-1.53,1.53):
            m.rod((x,-2,-.04),(x,2,-.04),.065,metal)
    return m.obj("Ceiling")

def lantern(n,stone,trim,metal,glow):
    m=Mesh()
    m.rod((0,.0,.03),(0,.0,.15),.18,"Ink",8,end=.14)
    m.rod((0,0,.15),(0,0,.43),.115,glow,8)
    for i in range(4):
        a=math.pi/4+math.tau*i/4
        x,y=.121*math.cos(a),.121*math.sin(a)
        m.rod((x,y,.126),(x,y,.48),.019,metal,6)
    m.rod((0,0,.43),(0,0,.51),.16,metal,8,end=.11)
    m.rod((0,0,.50),(0,0,.55),.06,"Ink",8)
    return m.obj("Lamp")

def table(n,stone,trim,metal,glow):
    m=Mesh()
    for x in (-.98,.98):
        for y in (-.51,.51):
            m.box((x,y,.50),(.10,.10,1),metal,.014)
            m.box((x,y,.065),(.145,.145,.13),"Ink",.015)
    m.box((0,0,1.045),(2.15,1.2,.15),"Pine" if n in (2,5) else trim,.035)
    for x in (-.87,.87):
        m.box((x,0,1.115),(.03,1.15,.009),metal)
    return m.obj("Table")

def prop(n,stone,trim,metal,glow):
    m=Mesh()
    if n==1:
        for x in (-.57,.57):
            m.rod((x,0,.12),(x,0,1.15),.35,"Oxide",14)
            for z in (.12,.69,1.16): m.rod((x,0,z-.045),(x,0,z+.045),.37,"Copper",14)
        m.rod((-.57,0,1.27),(.57,0,1.27),.095,"Copper")
        m.box((0,0,.09),(2,.93,.18),"Ink",.08)
        m.rod((0,.0,.7),(0,-.41,.7),.09,"Brass")
        for i in range(8):
            a=i*math.tau/8;b=(i+1)*math.tau/8
            p=(.23*math.cos(a),-.42,.70+.23*math.sin(a)); q=(.23*math.cos(b),-.42,.70+.23*math.sin(b))
            m.rod(p,q,.028,"Scarf",6)
            if i%2==0:m.rod((0,-.42,.70),p,.015,"Brass",6)
    if n==2:
        m.box((0,0,.1),(1.33,.79,.20),"Pine",.05)
        m.box((0,0,.68),(.22,.22,1.08),"Pine",.03)
        m.box((0,0,1.22),(1.25,.76,.12),"Brass",.035)
        for j in range(3):
            m.box((-.17,j*.008,1.3+j*.07),(.79,.53,.064),"Paper",.016)
            m.box((-.17,j*.008,1.33+j*.07),(.83,.55,.02),"Burgundy",.012)
        m.rod((.43,.09,1.29),(.43,.09,1.49),.074,"Ink",10)
    if n==3:
        for x,r,h in ((0,.41,1.50),(-.55,.24,.84),(.53,.26,.92)):
            m.rod((x,0,.07),(x,0,.18),r,"Brass",12)
            m.oval((x,0,h*.50),(r,r,h*.42),"Violet" if x else "Glass",12,8)
            m.rod((x,0,h*.77),(x,0,h),r*.37,"Brass",10)
            m.rod((x,0,h),(x,0,h+.055),r*.50,"Copper",10)
        m.rod((0,0,1.55),(.55,0,1.55),.045,"Copper",8)
        m.rod((.55,0,.96),(.55,0,1.55),.045,"Copper",8)
    if n==4:
        for i in range(3):
            x=(i-1)*.44
            m.rod((x,0,.06),(x,0,1.52-i*.23),.20,"Oxide",12)
            m.rod((x,0,1.52-i*.23),(x,-.28,1.52-i*.23),.20,"Oxide",12)
            m.rod((x,-.28,1.52-i*.23),(x,-.31,1.52-i*.23),.169,"Ink",12)
        m.box((0,0,.11),(1.56,.8,.22),"Moss",.06)
    if n==5:
        for x in (-.75,.75):
            m.box((x,0,.68),(.14,.59,1.36),"Pine",.03)
        for z in (.24,.84,1.20):m.box((0,0,z),(1.64,.12,.11),"Leather")
        for i in range(4):
            x=-.54+i*.35
            m.rod((x,-.09,.12),(x,-.09,1.67),.031,"Pine",7)
            m.rod((x,-.09,1.61),(x,-.09,1.92),.092,"Rivet",4,end=.003)
        m.box((0,0,.09),(1.76,.65,.18),stone,.04)
    return m.obj("Prop")

for n,palette in enumerate(KITS,1):
    clear()
    objects=[factory(n,*palette) for factory in (floor,wall,ceiling,prop,lantern,table)]
    name=f"Meowdeep_Stage{n:02d}"
    # Display modules side by side in the editable library. FBX nodes share local pivots.
    export(ROOT/'Game/Assets/Textures/Meowdeep'/(name+'.fbx'),objects)
    for i,ob in enumerate(objects): ob.location.x=(i%3)*5; ob.location.y=(i//3)*5
    save_source(name)
    print(name, {o.name:len(o.data.polygons) for o in objects},flush=True)
