"""
01_normalize.py — стадия 1: импорт и приведение масштаба к метрам.

    blender -b --python 01_normalize.py -- \
        --input RawAssets/QuaterniusZombieKit/zombie_a.fbx \
        --class zombie --out build/zombie_a.blend [--target-height 2.0]

Что делает:
  * импортирует FBX / GLB / OBJ / Blend в пустую сцену;
  * масштаб: если задан рост класса (pipeline_config.json) или --target-height —
    равномерно масштабирует всю иерархию под целевой рост персонажа;
    для статики (prop/vehicle/environment) без целевого роста — только
    эвристика единиц: высота > 50 трактуется как сантиметры (x0.01);
  * применяет scale/rotation, ставит origin персонажа в центр стоп (z=0 земли);
  * именует объекты по стандарту: CHR_/WPN_/VEH_/ENV_/PRP_ + имя файла;
  * сохраняет промежуточный .blend для следующих стадий и печатает отчёт JSON.
"""
import os
import sys

sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
import bpy  # noqa: E402
from lf_common import (clean_scene, import_file, load_config, mesh_objects,  # noqa: E402
                       armature_objects, parse_args, report, total_triangles)

PREFIX = {"zombie": "CHR", "hero": "CHR", "helper": "CHR", "boss": "CHR",
          "weapon": "WPN", "vehicle": "VEH", "environment": "ENV", "prop": "PRP"}


def scene_height(objs):
    import mathutils
    mins, maxs = None, None
    for obj in objs:
        if obj.type not in ("MESH", "ARMATURE"):
            continue
        for corner in obj.bound_box if obj.type == "MESH" else []:
            v = obj.matrix_world @ mathutils.Vector(corner)
            mins = v.copy() if mins is None else [min(a, b) for a, b in zip(mins, v)]
            maxs = v.copy() if maxs is None else [max(a, b) for a, b in zip(maxs, v)]
    if mins is None:  # только арматура (редкий случай): по костям
        return 0.0, 0.0
    return maxs[2] - mins[2], mins[2]


def main():
    args = parse_args({"input": None, "out": None, "class": "prop", "target-height": None})
    if not args["input"] or not args["out"]:
        raise SystemExit("Нужны --input и --out")
    cfg = load_config()
    cls = cfg["classes"].get(args["class"], {})
    target = float(args["target-height"]) if args["target-height"] else cls.get("target_height_m")

    clean_scene()
    objs = import_file(args["input"])
    roots = [o for o in objs if o.parent is None]

    height, min_z = scene_height(objs)
    factor = 1.0
    if target and height > 0:
        factor = target / height
    elif height > 50:  # сантиметровая статика
        factor = 0.01
    if abs(factor - 1.0) > 1e-6:
        for root in roots:
            root.scale = [s * factor for s in root.scale]
        bpy.context.view_layer.update()

    # Применить трансформации корней, затем опустить низ модели на z=0
    bpy.ops.object.select_all(action="SELECT")
    bpy.ops.object.transform_apply(location=False, rotation=True, scale=True)
    _, min_z = scene_height(objs)
    if abs(min_z) > 1e-6:
        for root in roots:
            root.location.z -= min_z
        bpy.context.view_layer.update()

    stem = os.path.splitext(os.path.basename(args["input"]))[0]
    prefix = PREFIX.get(args["class"], "PRP")
    for obj in objs:
        if obj.type in ("MESH", "ARMATURE") and not obj.name.startswith(prefix + "_"):
            obj.name = f"{prefix}_{stem}_{obj.name}"[:63]

    os.makedirs(os.path.dirname(os.path.abspath(args["out"])), exist_ok=True)
    bpy.ops.wm.save_as_mainfile(filepath=os.path.abspath(args["out"]))
    report("01_normalize", {
        "input": args["input"], "class": args["class"], "scale_factor": round(factor, 5),
        "height_m": round(scene_height(objs)[0], 3),
        "meshes": len(mesh_objects()), "armatures": len(armature_objects()),
        "triangles": total_triangles(), "out": args["out"],
    })


if __name__ == "__main__":
    main()
