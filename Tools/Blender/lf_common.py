"""
lf_common.py — общий стандарт конвейера ассетов «Последнего рубежа».

Используется всеми стадиями (01–04). Запуск стадий — headless:
    blender -b --python 01_normalize.py -- --input <файл> --class zombie --out <файл.blend>

Стандарт (источники: unity-models-zombies.md, unity-models-hero.md,
unity-weapons-firearms.md, unity-art-direction.md):
  * 1 unit = 1 метр, персонаж стоит на земле (origin в центре стоп, z=0).
  * Скелет персонажей — Mixamo-совместимый, имена костей с префиксом
    ``mixamorig:``, 55–65 костей, <=4 влияния на вершину.
  * LOD: LOD0 100%, LOD1 ~50%, LOD2 ~22% треугольников, суффиксы _LOD0/_LOD1/_LOD2.
  * Экспорт FBX: forward -Z, up Y, scale 1.0, без leaf-bones, текстуры не встраивать.
"""
import json
import os
import sys

import bpy

CONFIG_PATH = os.path.join(os.path.dirname(os.path.abspath(__file__)), "pipeline_config.json")


def load_config():
    with open(CONFIG_PATH, "r", encoding="utf-8") as f:
        return json.load(f)


def argv_after_dashes():
    """Аргументы скрипта после '--' при запуске blender -b --python s.py -- args."""
    if "--" in sys.argv:
        return sys.argv[sys.argv.index("--") + 1:]
    return []


def parse_args(spec):
    """spec: {name: default}. Поддерживает --name value и флаги --name."""
    args = argv_after_dashes()
    out = dict(spec)
    i = 0
    while i < len(args):
        tok = args[i]
        if tok.startswith("--"):
            key = tok[2:]
            if i + 1 < len(args) and not args[i + 1].startswith("--"):
                out[key] = args[i + 1]
                i += 2
            else:
                out[key] = True
                i += 1
        else:
            i += 1
    return out


def clean_scene():
    bpy.ops.wm.read_factory_settings(use_empty=True)


def import_file(path):
    ext = os.path.splitext(path)[1].lower()
    if ext == ".fbx":
        bpy.ops.import_scene.fbx(filepath=path)
    elif ext in (".glb", ".gltf"):
        bpy.ops.import_scene.gltf(filepath=path)
    elif ext == ".obj":
        bpy.ops.wm.obj_import(filepath=path)
    elif ext == ".blend":
        with bpy.data.libraries.load(path, link=False) as (src, dst):
            dst.objects = list(src.objects)
        for obj in dst.objects:
            if obj is not None:
                bpy.context.scene.collection.objects.link(obj)
    else:
        raise ValueError(f"Неподдерживаемый формат: {ext}")
    return [o for o in bpy.context.scene.objects]


def normalize_bone_key(name):
    """'mixamorig:Hips' / 'DEF-spine' / 'Hips.001' -> ключ для BONE_MAP.

    Приведение: нижний регистр, без пробелов; подчёркивания сохраняются
    (spine_01 и upper_arm_l — разные семейства имён источников).
    """
    n = name.split(":")[-1].split("|")[-1]
    if n.startswith("DEF-"):
        n = n[4:]
    if "." in n:
        base, _, suffix = n.rpartition(".")
        if suffix.isdigit():
            n = base
    return n.lower().replace(" ", "")


# ---------------------------------------------------------------------------
# Карта переименования костей -> mixamorig:<Name>
# Ключи — нормализованные имена источников (нижний регистр, без префиксов
# пространств имён). Покрывает: «голые» Mixamo-имена, UE Mannequin, простые
# авторские риги (Kenney/Quaternius/GLB-риги), Bip01.
# Rigify-риги конвейером НЕ перевариваются — для них нужен ручной ретаргет,
# скрипт честно падает с ошибкой (см. 02_rig_standard.py).
# ---------------------------------------------------------------------------
_BONE_MAP_RAW = {
    # таз / позвоночник
    "hips": "Hips", "pelvis": "Hips", "hip": "Hips", "root": "Hips", "bip01 pelvis": "Hips",
    "spine": "Spine", "spine_01": "Spine", "spine1": "Spine1", "spine_02": "Spine1",
    "spine2": "Spine2", "spine_03": "Spine2", "chest": "Spine2",
    "neck": "Neck", "neck_01": "Neck", "head": "Head",
    # руки
    "leftshoulder": "LeftShoulder", "shoulder_l": "LeftShoulder", "clavicle_l": "LeftShoulder",
    "rightshoulder": "RightShoulder", "shoulder_r": "RightShoulder", "clavicle_r": "RightShoulder",
    "leftarm": "LeftArm", "upperarm_l": "LeftArm", "upper_arm_l": "LeftArm", "arm_l": "LeftArm",
    "rightarm": "RightArm", "upperarm_r": "RightArm", "upper_arm_r": "RightArm", "arm_r": "RightArm",
    "leftforearm": "LeftForeArm", "lowerarm_l": "LeftForeArm", "forearm_l": "LeftForeArm",
    "rightforearm": "RightForeArm", "lowerarm_r": "RightForeArm", "forearm_r": "RightForeArm",
    "lefthand": "LeftHand", "hand_l": "LeftHand",
    "righthand": "RightHand", "hand_r": "RightHand",
    # ноги
    "leftupleg": "LeftUpLeg", "thigh_l": "LeftUpLeg", "upleg_l": "LeftUpLeg",
    "rightupleg": "RightUpLeg", "thigh_r": "RightUpLeg", "upleg_r": "RightUpLeg",
    "leftleg": "LeftLeg", "calf_l": "LeftLeg", "shin_l": "LeftLeg",
    "rightleg": "RightLeg", "calf_r": "RightLeg", "shin_r": "RightLeg",
    "leftfoot": "LeftFoot", "foot_l": "LeftFoot",
    "rightfoot": "RightFoot", "foot_r": "RightFoot",
    "lefttoebase": "LeftToeBase", "ball_l": "LeftToeBase", "toe_l": "LeftToeBase",
    "righttoebase": "RightToeBase", "ball_r": "RightToeBase", "toe_r": "RightToeBase",
}

# Пальцы: LeftHandThumb1..3, Index/Middle/Ring/Pinky 1..3 (обе руки)
for _side in ("Left", "Right"):
    for _finger in ("Thumb", "Index", "Middle", "Ring", "Pinky"):
        for _seg in (1, 2, 3):
            _target = f"{_side}Hand{_finger}{_seg}"
            _s = "l" if _side == "Left" else "r"
            _BONE_MAP_RAW[f"{_side.lower()}hand{_finger.lower()}{_seg}"] = _target
            _BONE_MAP_RAW[f"{_finger.lower()}_{_seg:02d}_{_s}"] = _target
            _BONE_MAP_RAW[f"{_finger.lower()}{_seg}_{_s}"] = _target

BONE_MAP = {normalize_bone_key(k): v for k, v in _BONE_MAP_RAW.items()}

# Родители для добавляемых костей команды (unity-models-zombies.md)
EXTRA_BONE_PARENTS = {
    "Jaw": "Head",      # челюсть зомби/боссов
    "Throat": "Neck",   # пульсирующее горло Гудка
    "Belly": "Spine1",  # живот Толстяка (строго +Z передней стороны)
}

# Сокеты оружия (unity-weapons-firearms.md §0) — создаются как Empty на меше
WEAPON_SOCKETS = ["SK_Muzzle", "SK_Grip", "SK_GripFront", "SK_Mag", "SK_Eject", "SK_ReloadHand"]
# Сокеты персонажа (unity-models-hero.md)
HERO_SOCKETS = {"SKT_Weapon_R": "RightHand", "SKT_Prop_L": "LeftHand",
                "SKT_Backpack": "Spine2", "SKT_Helmet": "Head"}


def mesh_objects():
    return [o for o in bpy.context.scene.objects if o.type == "MESH"]


def armature_objects():
    return [o for o in bpy.context.scene.objects if o.type == "ARMATURE"]


def total_triangles():
    total = 0
    for obj in mesh_objects():
        me = obj.data
        me.calc_loop_triangles()
        total += len(me.loop_triangles)
    return total


def report(stage, data):
    print(f"[LF-PIPELINE] {stage}: {json.dumps(data, ensure_ascii=False)}")
