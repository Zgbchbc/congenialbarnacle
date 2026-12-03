# -*- coding: utf-8 -*-
"""
lf_common.py — общие помощники процедурной сборки «Последний рубеж».

Конвенции проекта (unity-weapons-heavy.md §0, hero-model-final):
  * Единицы — метры. 1 unit Blender = 1 м.
  * Оружие строится вдоль оси FORWARD: параметр f — расстояние от origin
    (точка хвата правой рукой) к дулу. В координатах Blender это -Y,
    потому что при экспорте FBX (axis_up='Y', axis_forward='-Z') направление
    Blender -Y становится Unity +Z (дуло), а Blender +Z — Unity +Y (верх).
    Поэтому: blender_pos(x, f, up) = (x, -f, up).
  * Пропсы арен строятся в обычных координатах Blender (Z — вверх).
  * Подвижные части — отдельные меши, имена с префиксом Moving_.
  * Сокеты — Empty-объекты с именами из спек (Socket_* / SK_*).
  * На ключевых формах обязателен bevel (фаска), примитивы — с высокой
    сегментацией (цилиндры 32-48 вершин).
"""
import bpy
import math
from mathutils import Vector

BEVEL_DEFAULT = 0.004


# ---------------------------------------------------------------- материалы
def mat(name, color, metallic=0.0, roughness=0.55):
    """Principled-материал по hex-цвету спеки. color = (r,g,b) 0..1 linear-ish."""
    m = bpy.data.materials.get(name)
    if m is None:
        m = bpy.data.materials.new(name)
        m.use_nodes = True
        bsdf = m.node_tree.nodes["Principled BSDF"]
        bsdf.inputs["Base Color"].default_value = (*color, 1.0)
        bsdf.inputs["Metallic"].default_value = metallic
        bsdf.inputs["Roughness"].default_value = roughness
    return m


def hexmat(name, hex_color, metallic=0.0, roughness=0.55):
    h = hex_color.lstrip('#')
    rgb = tuple(int(h[i:i + 2], 16) / 255.0 for i in (0, 2, 4))
    # sRGB -> linear approx
    rgb = tuple(c ** 2.2 if c > 0.04045 else c / 12.92 for c in rgb)
    return mat(name, rgb, metallic, roughness)


def assign(obj, material):
    if material is not None:
        obj.data.materials.append(material)
    return obj


# ---------------------------------------------------------------- сцена
def clean_scene():
    bpy.ops.object.select_all(action='SELECT')
    bpy.ops.object.delete(use_global=False)
    for coll in (bpy.data.meshes, bpy.data.curves, bpy.data.cameras, bpy.data.lights):
        pass  # осиротевшие блоки чистит purge при сохранении; для headless не критично


def add_bevel(obj, width=BEVEL_DEFAULT, segments=3):
    if width <= 0:
        return obj
    mod = obj.modifiers.new("Bevel", 'BEVEL')
    mod.width = width
    mod.segments = segments
    mod.limit_method = 'ANGLE'
    return obj


def shade_smooth(obj):
    for p in obj.data.polygons:
        p.use_smooth = True
    return obj


# ---------------------------------------------------------------- примитивы
def box(name, size, loc, material=None, bevel=BEVEL_DEFAULT, rot=(0, 0, 0)):
    bpy.ops.mesh.primitive_cube_add(size=1.0, location=loc, rotation=rot)
    o = bpy.context.active_object
    o.name = name
    o.dimensions = size
    bpy.ops.object.transform_apply(location=False, rotation=False, scale=True)
    assign(o, material)
    add_bevel(o, bevel)
    return o


def cyl_between(name, p1, p2, radius, material=None, vertices=32, bevel=0.0):
    """Цилиндр между двумя точками (диагонали ферм, тетива, трубы по осям)."""
    p1, p2 = Vector(p1), Vector(p2)
    mid = (p1 + p2) / 2
    depth = (p2 - p1).length
    bpy.ops.mesh.primitive_cylinder_add(vertices=vertices, radius=radius,
                                        depth=depth, location=mid)
    o = bpy.context.active_object
    o.name = name
    direction = (p2 - p1).normalized()
    o.rotation_mode = 'QUATERNION'
    o.rotation_quaternion = Vector((0, 0, 1)).rotation_difference(direction)
    assign(o, material)
    shade_smooth(o)
    if bevel > 0:
        add_bevel(o, bevel)
    return o


def cyl_fwd(name, x, f1, f2, up, radius, material=None, vertices=40):
    """Цилиндр вдоль оси оружия (forward): от f1 до f2 на высоте up, смещение x."""
    return cyl_between(name, (x, -f1, up), (x, -f2, up), radius, material, vertices)


def cone_fwd(name, x, f1, f2, up, r1, r2, material=None, vertices=40):
    """Усечённый конус вдоль forward: r1 у f1, r2 у f2."""
    mid_f = (f1 + f2) / 2
    bpy.ops.mesh.primitive_cone_add(vertices=vertices, radius1=r1, radius2=r2,
                                    depth=abs(f2 - f1), location=(x, -mid_f, up))
    o = bpy.context.active_object
    o.name = name
    o.rotation_euler = (math.radians(90 if f2 > f1 else -90), 0, 0)
    # cone_add: ось +Z, radius1 снизу. Поворот +90 по X: +Z -> -Y (к дулу) при f2>f1
    assign(o, material)
    shade_smooth(o)
    return o


def torus(name, loc, major_radius, minor_radius, material=None,
          rot=(0, 0, 0), major_segments=40, minor_segments=12):
    bpy.ops.mesh.primitive_torus_add(major_radius=major_radius,
                                     minor_radius=minor_radius,
                                     major_segments=major_segments,
                                     minor_segments=minor_segments,
                                     location=loc, rotation=rot)
    o = bpy.context.active_object
    o.name = name
    assign(o, material)
    shade_smooth(o)
    return o


def set_pivot(obj, loc):
    """Переносит origin объекта в точку loc (пивот подвижной части)."""
    bpy.context.scene.cursor.location = loc
    bpy.ops.object.select_all(action='DESELECT')
    obj.select_set(True)
    bpy.context.view_layer.objects.active = obj
    bpy.ops.object.origin_set(type='ORIGIN_CURSOR', center='MEDIAN')
    return obj


# ---------------------------------------------------------------- структура
def empty(name, loc, parent=None, size=0.05):
    e = bpy.data.objects.new(name, None)
    e.empty_display_size = size
    e.location = loc
    bpy.context.collection.objects.link(e)
    if parent is not None:
        e.parent = parent
    return e


def root_and_parent(root_name):
    """Создаёт корневой Empty в origin и прицепляет к нему все меши/сокеты сцены."""
    r = empty(root_name, (0, 0, 0), size=0.1)
    for o in list(bpy.context.scene.objects):
        if o is not r and o.parent is None and o.type in ('MESH', 'EMPTY'):
            o.parent = r
    return r


def stats():
    tris = 0
    meshes = 0
    for o in bpy.context.scene.objects:
        if o.type == 'MESH':
            meshes += 1
            deps = bpy.context.evaluated_depsgraph_get()
            ev = o.evaluated_get(deps)
            tris += sum(len(p.vertices) - 2 for p in ev.data.polygons)
    return meshes, tris


def export_fbx(filepath):
    meshes, tris = stats()
    bpy.ops.export_scene.fbx(
        filepath=filepath,
        use_selection=False,
        apply_unit_scale=True,
        axis_up='Y',
        axis_forward='-Z',
        use_mesh_modifiers=True,
        mesh_smooth_type='FACE',
        path_mode='AUTO',
        object_types={'MESH', 'EMPTY'},
    )
    print(f"[LF] EXPORTED {filepath}  meshes={meshes} tris~{tris}")
    return meshes, tris
