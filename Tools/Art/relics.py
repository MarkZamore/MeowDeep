"""Build six palm-sized, individually readable expedition relics."""
from math import cos,sin,tau,pi
from pathlib import Path
import sys
sys.path.insert(0,str(Path(__file__).resolve().parent))
from geometry import Mesh,ROOT,clear,export,save_source

def curve(m,points,r,mat):
    for a,b in zip(points,points[1:]):m.rod(a,b,r,mat,8)

def loop(m,c,rad,r,mat,axis="xy",steps=20,start=0,end=tau):
    x,y,z=c
    p=[]
    for k in range(steps+1):
        a=start+(end-start)*k/steps
        if axis=="xy":p.append((x+rad*cos(a),y+rad*sin(a),z))
        else:p.append((x+rad*cos(a),y,z+rad*sin(a)))
    curve(m,p,r,mat)

def brazier():
    m=Mesh()
    for j in range(3):
        x=.135*cos(tau*j/3);y=.135*sin(tau*j/3)
        m.rod((x,y,-.15),(x*.59,y*.59,-.02),.020,"Ink",7)
        m.oval((x,y,-.15),(.028,.028,.014),"Brass",8,5)
    m.rod((0,0,-.06),(0,0,.03),.080,"Copper",12,end=.155)
    loop(m,(0,0,.032),.152,.014,"Brass")
    for j in range(5):
        x=.077*cos(tau*j/5);y=.077*sin(tau*j/5)
        m.rod((x,y,.043),(x*.71+.017,y*.78,.144+j*.008),.046,"Ember",5,end=.003)
    m.rod((0,0,.042),(.031,0,.204),.062,"Ember",6,end=.002)
    return m

def bell():
    m=Mesh()
    profile=[(-.13,.16),(-.107,.164),(-.095,.138),(-.044,.117),(.044,.094),(.086,.068),(.096,.037)]
    for (a,r),(b,q) in zip(profile,profile[1:]):
        m.rod((0,0,a),(0,0,b),r,"Brass",20,end=q)
    loop(m,(0,0,-.085),.134,.008,"Oxide")
    loop(m,(0,0,.064),.081,.006,"Oxide")
    m.oval((0,0,-.135),(.035,.035,.050),"Ink",12,8)
    loop(m,(0,0,.137),.052,.016,"Copper","xz")
    return m

def mask():
    m=Mesh()
    points=[(-.148,0,.10),(-.106,0,.161),(0,-.024,.188),(.106,0,.161),(.148,0,.10),
            (.146,.014,.014),(.081,.014,-.115),(0,.04,-.171),(-.081,.014,-.115),(-.146,.014,.014)]
    center=(0,-.073,.018)
    for i in range(len(points)):
        m.piece([points[i],points[(i+1)%len(points)],center],[(0,1,2),(2,1,0)],"Paper" if i%3 else "Chalk")
    for s in (-1,1):
        eye=[(s*.023,-.061,.055),(s*.121,-.03,.091),(s*.099,-.041,.030),(s*.055,-.067,.020)]
        m.piece(eye,[(0,1,2,3),(3,2,1,0)],"Ink")
        m.rod((s*.052,-.069,.048),(s*.089,-.050,.059),.009,"Glass",6)
        curve(m,[(s*.123,-.011,-.002),(s*.098,-.047,-.048),(s*.047,-.039,-.090)],.006,"Oxide")
    m.rod((0,-.074,.052),(0,-.087,-.044),.011,"Brass",6,end=.018)
    loop(m,(0,.020,.174),.020,.006,"Brass","xz")
    return m

def weight():
    m=Mesh()
    m.rod((0,0,-.17),(0,0,-.131),.155,"Ink",8,end=.179)
    m.rod((0,0,-.131),(0,0,.045),.179,"Slate",8,end=.098)
    m.rod((0,0,.045),(0,0,.064),.098,"Rivet",8)
    loop(m,(0,0,.102),.071,.022,"Ink","xz")
    for j in range(8):
        a=(j+.5)*tau/8
        for z,r in ((-.099,.152),(-.076,.140)):
            tx,ty=-sin(a),cos(a);x=r*cos(a);y=r*sin(a)
            m.rod((x-.027*tx,y-.027*ty,z),(x+.027*tx,y+.027*ty,z),.006,"Chalk",6)
    return m

def lens():
    m=Mesh()
    for y1,y2,r,col in ((-.146,-.115,.112,"Brass"),(-.115,-.022,.102,"Copper"),
                          (-.022,.058,.083,"Leather"),(.058,.116,.064,"Brass"),(.116,.14,.075,"Ink")):
        m.rod((0,y1,0),(0,y2,0),r,col,16)
    m.oval((0,-.148,0),(.092,.018,.092),"Glass",20,9)
    for j in range(4):
        a=j*tau/4
        m.rod((.10*cos(a),-.10,.10*sin(a)),(.081*cos(a),.037,.081*sin(a)),.010,"Brass",6)
    m.rod((0,0,.086),(0,0,.131),.024,"Ink",8)
    m.rod((0,0,.12),(0,0,.151),.033,"Brass",12)
    return m

def key():
    m=Mesh()
    loop(m,(0,0,.100),.091,.013,"Brass","xz",32)
    loop(m,(0,-.004,.100),.071,.006,"Glass","xz",30)
    for i in range(5):
        a=pi/2+tau*i/5
        x=.061*cos(a);z=.1+.061*sin(a)
        m.rod((0,-.008,.100),(x,-.008,z),.010,"Brass",5,end=.002)
        m.oval((.091*cos(a),0,.1+.091*sin(a)),(.016,.013,.016),"Glass",9,6)
    m.rod((0,0,-.015),(0,0,-.184),.016,"Brass",8)
    m.rod((0,0,-.025),(0,0,-.049),.023,"Copper",10)
    m.box((.023,0,-.149),(.058,.027,.019),"Brass")
    m.box((.041,0,-.128),(.017,.027,.044),"Brass")
    m.box((.014,0,-.136),(.013,.027,.031),"Brass")
    return m

clear()
obs=[]
for i,func in enumerate((brazier,bell,mask,weight,lens,key),1):
    m=func()
    mins=[min(v[a] for v in m.vertices) for a in range(3)]
    maxs=[max(v[a] for v in m.vertices) for a in range(3)]
    center=[(a+b)/2 for a,b in zip(mins,maxs)]
    m.vertices=[tuple(v[j]-center[j] for j in range(3)) for v in m.vertices]
    obs.append(m.obj("Relic"+str(i)))
export(ROOT/"Game/Assets/MeowArt/Models/Relics.fbx",obs)
for i,ob in enumerate(obs):ob.location.x=i*.5
save_source("Relics")
