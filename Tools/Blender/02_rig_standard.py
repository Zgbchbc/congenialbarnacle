"""
02_rig_standard.py — стадия 2: приведение скелета к стандарту mixamorig.

    blender -b --python 02_rig_standard.py -- \
        --input build/zombie_a.blend --class zombie --out build/zombie_a_rig.blend

Что делает:
  * переименовывает кости по BONE_MAP (lf_common.py) в mixamorig:<Name>,
    синхронно переименовывает vertex-группы мешей (скиннинг не рвётся);
  * добавляет недостающие кости команды из конфига класса
    (зомби: Jaw<-Head, Throat<-Neck, Belly<-Spine1) — маленькие кости-маркеры,
    аниматор/код двигают их процедурой;
  * герою/помощникам ставит сокеты-Empty на кости (SKT_Weapon_R и др.),
    оружию — проверяет/расставляет SK_* по именам существующих Empty;
  * валидирует: число костей в диапазоне конфига (55–65), обязательное ядро
    (Hips/Spine/Head/руки/ноги) на месте, <=4 влияний на вершину (выборка);
  * Rigify-риги (кости ORG-/MCH-/DEF- в массе) не переваривает: отчёт с
    verdict=manual_retarget и выход с кодом 2 — честный отказ, а не тихий брак.
"""
import os
import sys

sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
import bpy  # noqa: E402
from lf_common import (BONE_MAP, EXTRA_BONE_PARENTS, HERO_SOCKETS, WEAPON_SOCKETS,  # noqa: E402
                       armature_objects, load_config, mesh_objects, normalize_bone_key,
                       parse_args, report)

CORE_BONES = ["Hips", "Spine", "Spine1", "Spine2", "Neck", "Head",
              "LeftArm", "LeftForeArm", "LeftHand", "RightArm", "RightForeArm", "RightHand",
              "LeftUpLeg", "LeftLeg", "LeftFoot", "RightUpLeg", "RightLeg", "RightFoot"]


def is_rigify(arm):
    names = [b.name for b in arm.data.bones]
    rigify_marks = sum(1 for n in names if n.startswith(("ORG-", "MCH-", "DEF-")))
    return rigify_marks > len(names) * 0.3


def rename_bones(arm):
    renamed, unknown = {}, []
    bpy.context.view_layer.objects.active = arm
    bpy.ops.object.mode_set(mode="EDIT")
    edit_bones = arm.data.edit_bones
    for bone in list(edit_bones):
        if bone.name.startswith("mixamorig:"):
            renamed[bone.name] = bone.name
            continue
        target = BONE_MAP.get(normalize_bone_key(bone.name))
        if target:
            new_name = f"mixamorig:{target}"
            old = bone.name
            bone.name = new_name
            renamed[old] = new_name
        else:
            unknown.append(bone.name)
    bpy.ops.object.mode_set(mode="OBJECT")
    # Синхронно переименовать vertex-группы мешей, скиннящихся на эту арматуру
    for mesh in mesh_objects():
        if any(m.type == "ARMATURE" and m.object == arm for m in mesh.modifiers):
            for vg in mesh.vertex_groups:
                if vg.name in renamed:
                    vg.name = renamed[vg.name]
    return renamed, unknown


def add_extra_bones(arm, extra_names):
    existing = {b.name.split(":")[-1] for b in arm.data.bones}
    added = []
    bpy.context.view_layer.objects.active = arm
    bpy.ops.object.mode_set(mode="EDIT")
    eb = arm.data.edit_bones
    by_short = {b.name.split(":")[-1]: b for b in eb}
    for name in extra_names:
        if name in existing:
            continue
        parent_short = EXTRA_BONE_PARENTS.get(name)
        parent = by_short.get(parent_short)
        if parent is None:
            continue
        bone = eb.new(f"mixamorig:{name}")
        bone.parent = parent
        bone.head = parent.head + (parent.tail - parent.head) * 0.6
        bone.tail = bone.head + (parent.tail - parent.head) * 0.25 + __import__("mathutils").Vector((0, 0.02, 0))
        bone.use_deform = True
        added.append(name)
    bpy.ops.object.mode_set(mode="OBJECT")
    return added


def add_bone_sockets(arm, socket_map):
    created = []
    for sock_name, bone_short in socket_map.items():
        if bpy.data.objects.get(sock_name):
            continue
        bone_name = next((b.name for b in arm.data.bones if b.name.endswith(bone_short)), None)
        if bone_name is None:
            continue
        empty = bpy.data.objects.new(sock_name, None)
        empty.empty_display_size = 0.05
        bpy.context.scene.collection.objects.link(empty)
        empty.parent = arm
        empty.parent_type = "BONE"
        empty.parent_bone = bone_name
        created.append(sock_name)
    return created


def check_influences(arm):
    """Выборка: максимум групп с весом >0 на вершину по всем скиненным мешам."""
    worst = 0
    for mesh in mesh_objects():
        if not any(m.type == "ARMATURE" and m.object == arm for m in mesh.modifiers):
            continue
        for v in mesh.data.vertices:
            worst = max(worst, sum(1 for g in v.groups if g.weight > 0.001))
            if worst > 4:
                return worst
    return worst


def main():
    args = parse_args({"input": None, "out": None, "class": "zombie"})
    if not args["input"] or not args["out"]:
        raise SystemExit("Нужны --input и --out")
    cfg = load_config()
    cls = cfg["classes"].get(args["class"], {})
    bpy.ops.wm.open_mainfile(filepath=os.path.abspath(args["input"]))

    arms = armature_objects()
    if cls.get("rig") == "mixamorig" and not arms:
        raise SystemExit(f"Класс {args['class']} требует арматуру, в файле её нет")

    result = {"class": args["class"], "armatures": []}
    exit_code = 0
    for arm in arms:
        info = {"armature": arm.name}
        if is_rigify(arm):
            info["verdict"] = "manual_retarget"
            result["armatures"].append(info)
            exit_code = 2
            continue
        renamed, unknown = rename_bones(arm)
        info["renamed"] = len(renamed)
        info["unknown_bones"] = unknown
        info["extra_added"] = add_extra_bones(arm, cls.get("extra_bones", []))
        if args["class"] in ("hero", "helper"):
            info["sockets"] = add_bone_sockets(arm, HERO_SOCKETS)
        shorts = {b.name.split(":")[-1] for b in arm.data.bones}
        info["bones"] = len(arm.data.bones)
        info["missing_core"] = [b for b in CORE_BONES if b not in shorts]
        lo, hi = cfg["skin"]["bone_count_range"]
        info["bone_count_ok"] = lo <= info["bones"] <= hi or args["class"] == "boss"
        info["max_influences"] = check_influences(arm)
        info["verdict"] = "ok" if not info["missing_core"] else "incomplete_rig"
        result["armatures"].append(info)

    if args["class"] == "weapon":
        present = {o.name for o in bpy.context.scene.objects if o.type == "EMPTY"}
        result["weapon_sockets_present"] = [s for s in WEAPON_SOCKETS if s in present]
        result["weapon_sockets_missing"] = [s for s in WEAPON_SOCKETS if s not in present]

    bpy.ops.wm.save_as_mainfile(filepath=os.path.abspath(args["out"]))
    report("02_rig_standard", result)
    if exit_code:
        raise SystemExit(exit_code)


if __name__ == "__main__":
    main()
