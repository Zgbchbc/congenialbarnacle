"""
run_pipeline.py — оркестратор конвейера: один ассет от сырья до FBX в проект.

    python3 run_pipeline.py --input RawAssets/QuaterniusZombieKit/zombie_a.fbx \
        --class zombie \
        --dest Assets/Art/Characters/Zombies/QuaterniusZombieKit/zombie_a.fbx

Стадии (каждая — отдельный headless Blender, промежуточные .blend в Tools/build/):
    01_normalize -> 02_rig_standard (только классы с ригом; для статики пропуск) ->
    03_lod -> 04_export_fbx.
Blender ищется: $BLENDER_BIN, затем `blender` в PATH. Ошибка любой стадии
останавливает конвейер с её кодом выхода — тихих полуфабрикатов не бывает.
Для классов без рига (weapon/prop/vehicle/environment) стадия 02 пропускается,
но для weapon отчёт стадии 01 дополняется ручной проверкой сокетов SK_* в Unity.
"""
import argparse
import os
import subprocess
import sys

HERE = os.path.dirname(os.path.abspath(__file__))
UNITY_ROOT = os.path.abspath(os.path.join(HERE, "..", ".."))
RIG_CLASSES = {"zombie", "hero", "helper", "boss"}


def run_blender(blender, script, args):
    cmd = [blender, "-b", "--python", os.path.join(HERE, script), "--"] + args
    print("[LF-PIPELINE] $", " ".join(cmd))
    res = subprocess.run(cmd)
    if res.returncode != 0:
        raise SystemExit(f"Стадия {script} упала с кодом {res.returncode}")


def main():
    ap = argparse.ArgumentParser()
    ap.add_argument("--input", required=True, help="сырой файл из RawAssets/")
    ap.add_argument("--class", dest="cls", required=True)
    ap.add_argument("--dest", required=True, help="FBX в проект, путь от корня unity/")
    ap.add_argument("--target-height", type=float, default=None)
    a = ap.parse_args()

    blender = os.environ.get("BLENDER_BIN") or "blender"
    stem = os.path.splitext(os.path.basename(a.input))[0]
    build = os.path.join(HERE, "build")
    os.makedirs(build, exist_ok=True)
    src = a.input if os.path.isabs(a.input) else os.path.join(UNITY_ROOT, a.input)
    dest = a.dest if os.path.isabs(a.dest) else os.path.join(UNITY_ROOT, a.dest)

    b1 = os.path.join(build, f"{stem}_1.blend")
    stage1 = ["--input", src, "--class", a.cls, "--out", b1]
    if a.target_height:
        stage1 += ["--target-height", str(a.target_height)]
    run_blender(blender, "01_normalize.py", stage1)

    cur = b1
    if a.cls in RIG_CLASSES:
        b2 = os.path.join(build, f"{stem}_2.blend")
        run_blender(blender, "02_rig_standard.py",
                    ["--input", cur, "--class", a.cls, "--out", b2])
        cur = b2

    b3 = os.path.join(build, f"{stem}_3.blend")
    run_blender(blender, "03_lod.py", ["--input", cur, "--class", a.cls, "--out", b3])
    run_blender(blender, "04_export_fbx.py", ["--input", b3, "--out", dest])
    print(f"[LF-PIPELINE] ГОТОВО: {dest}")


if __name__ == "__main__":
    main()
