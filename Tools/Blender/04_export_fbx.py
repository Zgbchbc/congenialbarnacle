"""
04_export_fbx.py — стадия 4: экспорт FBX под Unity.

    blender -b --python 04_export_fbx.py -- \
        --input build/zombie_a_lod.blend --out Assets/Art/Characters/Zombies/.../zombie_a.fbx

Настройки экспорта (конвенция проекта, pipeline_config.json/export):
  * global_scale 1.0, оси forward -Z / up Y (Unity-конвенция через FBX);
  * add_leaf_bones=False — хвостовые кости Mixamo не плодим;
  * текстуры НЕ встраиваем (embed): карты лежат рядом и импортируются Unity
    отдельно под правила ASTC из AssetImportRules.cs;
  * анимации: по умолчанию bake_anim=False (меш/риг); с --animations —
    отдельный FBX только с арматурой и экшенами (имя файла @clip соглашение
    задаётся вызывающим: <model>@<clip>.fbx);
  * перед экспортом: применить все оставшиеся модификаторы кроме ARMATURE,
    проверить, что в сцене нет мешей без материала (Unity-розовый — брак).
"""
import os
import sys

sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
import bpy  # noqa: E402
from lf_common import load_config, mesh_objects, parse_args, report  # noqa: E402


def main():
    args = parse_args({"input": None, "out": None, "animations": None})
    if not args["input"] or not args["out"]:
        raise SystemExit("Нужны --input и --out")
    cfg = load_config()["export"]
    bpy.ops.wm.open_mainfile(filepath=os.path.abspath(args["input"]))

    no_material = [o.name for o in mesh_objects() if len(o.data.materials) == 0]
    for obj in mesh_objects():
        bpy.context.view_layer.objects.active = obj
        for mod in list(obj.modifiers):
            if mod.type != "ARMATURE":
                try:
                    bpy.ops.object.modifier_apply(modifier=mod.name)
                except RuntimeError:
                    pass  # мульти-юзерные данные и т.п. — экспорт всё равно состоится

    os.makedirs(os.path.dirname(os.path.abspath(args["out"])), exist_ok=True)
    bpy.ops.export_scene.fbx(
        filepath=os.path.abspath(args["out"]),
        use_selection=False,
        global_scale=cfg["global_scale"],
        apply_unit_scale=True,
        axis_forward=cfg["axis_forward"],
        axis_up=cfg["axis_up"],
        add_leaf_bones=cfg["add_leaf_bones"],
        bake_anim=bool(args.get("animations")),
        bake_anim_use_all_bones=True,
        bake_anim_simplify_factor=0.0,  # ключи не прореживать: телеграфы >=0.6 c точны
        primary_bone_axis="Y",
        secondary_bone_axis="X",
        use_mesh_modifiers=True,
        mesh_smooth_type="FACE",
        path_mode="COPY" if cfg["embed_textures"] else "AUTO",
        embed_textures=cfg["embed_textures"],
    )
    report("04_export_fbx", {
        "out": args["out"], "meshes": len(mesh_objects()),
        "meshes_without_material": no_material,
        "animations_baked": bool(args.get("animations")),
    })


if __name__ == "__main__":
    main()
