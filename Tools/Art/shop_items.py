"""Render shop icons from the artist-supplied carry models."""
from pathlib import Path
import sys

import bpy
from mathutils import Vector

sys.path.insert(0, str(Path(__file__).resolve().parent))
from geometry import ROOT, clear

CARRY = ROOT / "Game/Assets/MeowdeepCarry"
OUTPUT = ROOT / "Game/Assets/Environment/Props/Resources/MeowDeep/ShopItems"


def setup_materials(obj, name):
    for material in obj.data.materials:
        tree = material.node_tree
        shader = next(node for node in tree.nodes if node.type == "BSDF_PRINCIPLED")

        def texture(suffix, data=False):
            node = tree.nodes.new("ShaderNodeTexImage")
            node.image = bpy.data.images.load(str(CARRY / "Textures" / f"T_{name}_{suffix}.png"), check_existing=True)
            if data:
                node.image.colorspace_settings.name = "Non-Color"
            return node

        tree.links.new(texture("BC").outputs["Color"], shader.inputs["Base Color"])
        normal = tree.nodes.new("ShaderNodeNormalMap")
        tree.links.new(texture("N", True).outputs["Color"], normal.inputs["Color"])
        tree.links.new(normal.outputs["Normal"], shader.inputs["Normal"])
        packed = texture("MS", True)
        packed.image.alpha_mode = "CHANNEL_PACKED"
        channels = tree.nodes.new("ShaderNodeSeparateColor")
        tree.links.new(packed.outputs["Color"], channels.inputs["Color"])
        tree.links.new(channels.outputs["Red"], shader.inputs["Metallic"])
        roughness = tree.nodes.new("ShaderNodeMath")
        roughness.operation = "SUBTRACT"
        roughness.inputs[0].default_value = 1.0
        tree.links.new(packed.outputs["Alpha"], roughness.inputs[1])
        tree.links.new(roughness.outputs[0], shader.inputs["Roughness"])
        if material.name == "Potion_Glass":
            shader.inputs["Alpha"].default_value = .12
        if name == "Lantern":
            tree.links.new(texture("E").outputs["Color"], shader.inputs["Emission Color"])
            shader.inputs["Emission Strength"].default_value = 1.5


def studio_light(name, location, color, energy, size):
    data = bpy.data.lights.new(name, 'AREA')
    data.color, data.energy, data.size = color, energy, size
    light = bpy.data.objects.new(name, data)
    bpy.context.collection.objects.link(light)
    light.location = location
    light.rotation_euler = (-light.location).to_track_quat('-Z', 'Y').to_euler()


def thumbnail(obj, name):
    center = obj.matrix_world @ (sum((Vector(corner) for corner in obj.bound_box), Vector()) / 8)
    obj.location -= center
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


if __name__ == "__main__":
    for model, icon in (("Lantern", "Lantern"), ("Potion", "HealingPotion"), ("Club", "StunClub")):
        clear()
        bpy.ops.import_scene.fbx(filepath=str(CARRY / "Models" / (model + ".fbx")), use_anim=False)
        obj, = [item for item in bpy.context.selected_objects if item.type == "MESH"]
        setup_materials(obj, model)
        thumbnail(obj, icon)
