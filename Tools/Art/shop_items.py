"""Build the Night Guild's shop props and transparent catalogue thumbnails."""

from math import cos, pi, sin, tau
from pathlib import Path
import sys

import bpy
from mathutils import Vector

sys.path.insert(0, str(Path(__file__).resolve().parent))
from geometry import Mesh, ROOT, clear, export

OUTPUT = ROOT / 'Game/Assets/Environment/Props/Resources/MeowDeep/ShopItems'


def ring_surface(mesh, points, sides, bands):
    """Connect cross sections and close the two ends with the adjacent material."""
    start = len(mesh.vertices)
    mesh.vertices.extend(points)
    for band, material in enumerate(bands):
        row = start + band * sides
        for index in range(sides):
            end = (index + 1) % sides
            mesh.faces.append((row + index, row + end, row + end + sides, row + index + sides))
            mesh.surfaces.append(material)
            mesh.rounded.append(False)
    top = start + len(points) - sides
    mesh.faces.extend((tuple(reversed(range(start, start + sides))), tuple(range(top, top + sides))))
    mesh.surfaces.extend((bands[0], bands[-1]))
    mesh.rounded.extend((False, False))


def turned(mesh, sides, sections, bands, depth=1):
    points = []
    for height, radius in sections:
        for index in range(sides):
            angle = tau * (index + .5) / sides
            points.append((radius * cos(angle), depth * radius * sin(angle), height))
    ring_surface(mesh, points, sides, bands)


def handle(mesh):
    points = []
    for step in range(13):
        angle = pi * step / 12
        center = Vector((.083 * cos(angle), 0, .088 + .105 * sin(angle)))
        across = Vector((cos(angle), 0, sin(angle)))
        for index in range(6):
            section = tau * index / 6
            points.append(center + .010 * (across * cos(section) + Vector((0, sin(section), 0))))
    ring_surface(mesh, points, 6, ['Copper'] * 12)


def lantern():
    mesh = Mesh()
    turned(mesh, 10, [(-.144, .073), (-.132, .094), (-.118, .094), (-.107, .084),
                      (-.094, .088), (-.084, .082), (-.072, .062)],
           ['Ink', 'Copper', 'Brass', 'Ink', 'Copper', 'Ink'])
    turned(mesh, 8, [(-.080, .050), (-.058, .064), (.029, .061), (.050, .043)],
           ['Copper', 'Ember', 'Ember'])
    turned(mesh, 10, [(.040, .069), (.048, .089), (.061, .091), (.070, .081),
                      (.094, .049), (.104, .042), (.128, .042), (.134, .033)],
           ['Ink', 'Brass', 'Copper', 'Copper', 'Ink', 'Oxide', 'Brass'])
    for index in range(6):
        angle = tau * index / 6
        x, y = cos(angle), sin(angle)
        mesh.rod((x * .077, y * .077, -.095), (x * .081, y * .081, .057), .009, 'Ink', 6)
        mesh.rod((x * .084, y * .084, -.099), (x * .091, y * .091, -.099), .008, 'Brass', 6)
    for side in (-1, 1):
        mesh.rod((side * .057, 0, .082), (side * .085, 0, .091), .017, 'Oxide', 8)
    handle(mesh)
    return mesh


def potion():
    mesh = Mesh()
    turned(mesh, 8, [(-.124, .064), (-.118, .079), (-.098, .083), (-.088, .082),
                     (.025, .082), (.033, .082), (.051, .066), (.067, .038),
                     (.089, .034), (.093, .048), (.108, .048), (.114, .034)],
           ['Ink', 'Oxide', 'Burgundy', 'Burgundy', 'Scarf', 'Oxide', 'Oxide',
            'Viridian', 'Ink', 'Brass', 'Ink'], depth=.79)
    turned(mesh, 8, [(.106, .029), (.133, .033), (.141, .030)], ['Pine', 'Leather'])
    mesh.box((0, -.061, -.022), (.091, .015, .071), 'Paper', .007)
    # The guild's paw stamp on the paper label.
    mesh.rod((0, -.067, -.032), (0, -.071, -.032), .013, 'Burgundy', 8)
    for x, z in ((-.018, -.018), (-.008, -.011), (.008, -.011), (.018, -.018)):
        mesh.rod((x, -.067, z), (x, -.071, z), .0045, 'Burgundy', 6)
    return mesh


def club():
    mesh = Mesh()
    turned(mesh, 8, [(-.223, .025), (-.215, .032), (-.202, .034), (-.195, .026),
                     (-.115, .028), (-.102, .035), (-.090, .035), (-.079, .028),
                     (.011, .038), (.025, .043), (.173, .057), (.192, .054), (.209, .038)],
           ['Ink', 'Rivet', 'Brass', 'Binding', 'Leather', 'Oxide',
            'Brass', 'Pine', 'Ink', 'Pine', 'Oxide', 'Ink'], depth=.87)
    for index in range(4):
        height = -.184 + .018 * index
        mesh.rod((-.025, -.010, height), (.024, -.014, height + .015), .004, 'Leather', 6)
    for side in (-1, 1):
        mesh.rod((side * .025, -.025, .014), (side * .040, -.030, .178), .011, 'Ink', 6)
    for height in (.052, .101, .148, .178):
        mesh.rod((0, -.028, height), (0, -.045, height), .008, 'Brass', 6)
    return mesh


def studio_light(name, location, color, energy, size):
    data = bpy.data.lights.new(name, 'AREA')
    data.color, data.energy, data.size = color, energy, size
    light = bpy.data.objects.new(name, data)
    bpy.context.collection.objects.link(light)
    light.location = location
    light.rotation_euler = (-light.location).to_track_quat('-Z', 'Y').to_euler()


def thumbnail(obj, name):
    scene = bpy.context.scene
    scene.render.engine = 'CYCLES'
    scene.cycles.samples = 24
    scene.cycles.use_denoising = True
    scene.render.resolution_x = scene.render.resolution_y = 192
    scene.render.resolution_percentage = 100
    scene.render.film_transparent = True
    scene.render.image_settings.color_mode = 'RGBA'
    scene.render.filepath = str(OUTPUT / (name + 'Icon.png'))
    scene.view_settings.view_transform = 'AgX'
    studio_light('Warm key', (-.55, -.75, .64), (1, .83, .67), 32, .56)
    studio_light('Cool fill', (.64, -.25, .26), (.60, .77, 1), 19, .42)
    studio_light('Rim', (.12, .53, .49), (1, .84, .65), 28, .32)
    data = bpy.data.cameras.new('Catalogue camera')
    camera = bpy.data.objects.new('Catalogue camera', data)
    bpy.context.collection.objects.link(camera)
    camera.location = (.61, -1.1, .31)
    camera.rotation_euler = (-camera.location).to_track_quat('-Z', 'Y').to_euler()
    data.type = 'ORTHO'
    data.ortho_scale = max(obj.dimensions) * 1.24
    if name == 'StunClub':
        camera.rotation_euler.rotate_axis('Z', -.62)
        data.ortho_scale *= .92
    scene.camera = camera
    bpy.ops.render.render(write_still=True)


if __name__ == '__main__':
    for name, model in (('Lantern', lantern), ('HealingPotion', potion), ('StunClub', club)):
        clear()
        mesh = model()
        center = (min(p[2] for p in mesh.vertices) + max(p[2] for p in mesh.vertices)) / 2
        mesh.vertices = [(x, y, z - center) for x, y, z in mesh.vertices]
        obj = mesh.obj(name)
        # Triangulate for deterministic import and preserve the flat painted facets.
        obj.modifiers.new('Export triangles', 'TRIANGULATE')
        export(OUTPUT / (name + '.fbx'), [obj])
        thumbnail(obj, name)
