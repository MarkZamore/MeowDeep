"""Build the assembled expedition key at its original hand pivot."""
from math import cos,sin,tau,pi
from pathlib import Path
import sys
sys.path.insert(0,str(Path(__file__).resolve().parent))
from geometry import Mesh,ROOT,clear,export

def ring(mesh, center, radius, thickness, material, steps):
    x, y, z = center
    points = [(x + radius * cos(tau * i / steps), y, z + radius * sin(tau * i / steps))
              for i in range(steps + 1)]
    for start, end in zip(points, points[1:]):
        mesh.rod(start, end, thickness, material, 8)

def key():
    m=Mesh()
    ring(m,(0,0,.100),.091,.013,"Brass",32)
    ring(m,(0,-.004,.100),.071,.006,"Glass",30)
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
mesh = key()
center = [(min(v[i] for v in mesh.vertices) + max(v[i] for v in mesh.vertices)) / 2 for i in range(3)]
mesh.vertices = [tuple(v[i] - center[i] for i in range(3)) for v in mesh.vertices]
export(ROOT/"Game/Assets/MeowArt/Models/FinalKey.fbx", [mesh.obj("Relic6")])
