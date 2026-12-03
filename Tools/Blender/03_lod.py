"""
03_lod.py — стадия 3: генерация LOD1/LOD2 из LOD0.

    blender -b --python 03_lod.py -- \
        --input build/zombie_a_rig.blend --class zombie --out build/zombie_a_lod.blend

Правила (unity-art-direction.md §8, unity-models-zombies.md):
  * LOD1 = 50% треугольников LOD0, LOD2 = 22% (силуэт + пятна, без лица/пальцев);
  * каждый меш LOD0 получает копии <имя>_LOD1 и <имя>_LOD2 рядом с <имя>_LOD0;
    Unity собирает их в LODGroup правилом импорта (AssetImportRules.cs);
  * Decimate (COLLAPSE) с сохранением vertex-групп: скиннинг LOD остаётся на
    том же скелете; швы UV Decimate может рвать — для толпы допустимо,
    для героя/боссов LOD1 делается вручную, скрипт помечает их skip_manual;
  * меши меньше min_faces_for_lod (конфиг) LOD не получают — они и так дешёвые;
  * отчёт сверяет суммарный полигонаж LOD0 с бюджетом класса.
"""
import os
import sys

sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
import bpy  # noqa: E402
from lf_common import load_config, mesh_objects, parse_args, report  # noqa: E402

MANUAL_LOD_CLASSES = {"hero", "boss"}  # LOD1 героя/боссов — ручная работа модельера


def tri_count(obj):
    me = obj.data
    me.calc_loop_triangles()
    return len(me.loop_triangles)


def make_lod(src, suffix, ratio):
    bpy.ops.object.select_all(action="DESELECT")
    src.select_set(True)
    bpy.context.view_layer.objects.active = src
    bpy.ops.object.duplicate()
    lod = bpy.context.view_layer.objects.active
    lod.name = f"{src.name.rsplit('_LOD0', 1)[0]}_{suffix}"
    lod.data = src.data.copy()
    lod.data.name = lod.name
    # На LOD-копии скиннинг-модификатор оставляем, Decimate ставим ПОСЛЕ арматуры
    dec = lod.modifiers.new(name="LF_Decimate", type="DECIMATE")
    dec.ratio = ratio
    dec.use_collapse_triangulate = True
    if any(m.type == "ARMATURE" for m in src.modifiers):
        dec.vertex_group_factor = 1.0  # мягче редуцировать у взвешенных вершин
    bpy.ops.object.modifier_apply(modifier=dec.name)
    return lod


def main():
    args = parse_args({"input": None, "out": None, "class": "zombie"})
    if not args["input"] or not args["out"]:
        raise SystemExit("Нужны --input и --out")
    cfg = load_config()
    cls = cfg["classes"].get(args["class"], {})
    ratios = cfg["lod"]["ratios"]
    min_faces = cfg["lod"]["min_faces_for_lod"]
    bpy.ops.wm.open_mainfile(filepath=os.path.abspath(args["input"]))

    sources = [o for o in mesh_objects() if "_LOD" not in o.name]
    total0 = 0
    made = {"LOD1": 0, "LOD2": 0}
    skipped_small, skipped_manual = [], []
    for src in sources:
        tris = tri_count(src)
        total0 += tris
        src.name = f"{src.name}_LOD0" if not src.name.endswith("_LOD0") else src.name
        if args["class"] in MANUAL_LOD_CLASSES:
            skipped_manual.append(src.name)
            continue
        if tris < min_faces:
            skipped_small.append(src.name)
            continue
        for suffix, ratio in ratios.items():
            make_lod(src, suffix, ratio)
            made[suffix] += 1

    budget = cls.get("tri_budget_lod0")
    report("03_lod", {
        "class": args["class"], "lod0_triangles": total0,
        "budget_lod0": budget, "over_budget": bool(budget and total0 > budget),
        "lod_meshes_made": made, "skipped_small": skipped_small,
        "skipped_manual_lod1": skipped_manual, "out": args["out"],
    })
    bpy.ops.wm.save_as_mainfile(filepath=os.path.abspath(args["out"]))


if __name__ == "__main__":
    main()
