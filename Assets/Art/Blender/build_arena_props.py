# -*- coding: utf-8 -*-
"""
Знаковые объекты арен (unity-models-environment.md §4-5).
СПЛОШНЫЕ БРУСЬЯ ЗАПРЕЩЕНЫ: фермы и мачта крана — РЕШЁТКИ (пояса + диагонали),
трансформаторы — с радиаторными рёбрами геометрией и изоляторами-«ёжиками».
Объекты строятся в обычных координатах Blender (Z вверх), метры.
Экспорт: TrussTower.fbx, TrussBeam.fbx, TowerCrane.fbx, Transformer.fbx,
BusbarBridge.fbx — по одному файлу на модуль.
Запуск: blender -b -P build_arena_props.py
"""
import os
import sys

sys.path.append(os.path.dirname(os.path.abspath(__file__)))
from lf_common import *  # noqa

# Экспорт: штатно ../Models; сборка волны v3 шла в стейджинг через LF_OUT_DIR.
MODELS = (os.path.abspath(os.environ["LF_OUT_DIR"]) if os.environ.get("LF_OUT_DIR")
          else os.path.abspath(os.path.join(os.path.dirname(os.path.abspath(__file__)), "..", "Models")))


def lattice_panel(p_a, p_b, p_c, p_d, chord_r, diag_r, material, name):
    """Одна решётчатая грань: 4 пояса по углам + диагональ a->c."""
    cyl_between(name + "_ch1", p_a, p_b, chord_r, material, vertices=12)
    cyl_between(name + "_ch2", p_b, p_c, chord_r, material, vertices=12)
    cyl_between(name + "_ch3", p_c, p_d, chord_r, material, vertices=12)
    cyl_between(name + "_ch4", p_d, p_a, chord_r, material, vertices=12)
    cyl_between(name + "_dg", p_a, p_c, diag_r, material, vertices=10)


# ------------------------------------------------------------------ ФЕРМЫ СЦЕНЫ
def build_truss_tower():
    """Truss_Tower: 0,32 x 0,32 x 6,0; диагонали зигзагом шагом 0,55 (спека §4)."""
    clean_scene()
    alu = hexmat("Truss_Alu", "#8B9299", metallic=0.85, roughness=0.35)
    h, s, step = 6.0, 0.16, 0.55
    corners = [(-s, -s), (s, -s), (s, s), (-s, s)]
    for (x, y) in corners:
        cyl_between("Chord", (x, y, 0), (x, y, h), 0.021, alu, vertices=16)
    z, flip, idx = 0.0, 1, 0
    while z < h - 0.01:
        z2 = min(z + step, h)
        for fi in range(4):
            x1, y1 = corners[fi]
            x2, y2 = corners[(fi + 1) % 4]
            cyl_between(f"Rung_{idx}", (x1, y1, z2), (x2, y2, z2), 0.011, alu, vertices=10)
            a = (x1, y1, z) if flip > 0 else (x2, y2, z)
            b = (x2, y2, z2) if flip > 0 else (x1, y1, z2)
            cyl_between(f"Diag_{idx}", a, b, 0.009, alu, vertices=10)
            idx += 1
        z, flip = z2, -flip
    root = root_and_parent("TrussTower")
    return export_fbx(os.path.join(MODELS, "TrussTower.fbx"))


def build_truss_beam():
    """Truss_Beam: горизонтальная ферма пролётом 11,2, сечение 0,32 x 0,32."""
    clean_scene()
    alu = hexmat("Truss_Alu", "#8B9299", metallic=0.85, roughness=0.35)
    L, s, step = 11.2, 0.16, 0.55
    for (y, z) in [(-s, -s), (s, -s), (s, s), (-s, s)]:
        cyl_between("Chord", (0, y, z), (L, y, z), 0.021, alu, vertices=16)
    x, flip, idx = 0.0, 1, 0
    while x < L - 0.01:
        x2 = min(x + step, L)
        for (y, z1, z2) in [(-s, -s, s), (s, -s, s)]:  # боковые грани (вертикальные)
            a = (x, y, z1) if flip > 0 else (x, y, z2)
            b = (x2, y, z2) if flip > 0 else (x2, y, z1)
            cyl_between(f"DiagS_{idx}", a, b, 0.009, alu, vertices=10)
            idx += 1
        for (z, y1, y2) in [(-s, -s, s), (s, -s, s)]:  # верх/низ грани
            a = (x, y1, z) if flip > 0 else (x, y2, z)
            b = (x2, y2, z) if flip > 0 else (x2, y1, z)
            cyl_between(f"DiagT_{idx}", a, b, 0.009, alu, vertices=10)
            idx += 1
        x, flip = x2, -flip
    root = root_and_parent("TrussBeam")
    return export_fbx(os.path.join(MODELS, "TrussBeam.fbx"))


# ------------------------------------------------------------------ БАШЕННЫЙ КРАН
def build_crane():
    """Кран Молотобойца: решётчатая мачта 1,3x1,3 (секции по 2,0), стрела,
    контрстрела с противовесом из 3 плит, кабина, грузовая плита на тросах."""
    clean_scene()
    yellow = hexmat("Crane_Yellow", "#9A7B34", metallic=0.4, roughness=0.55)
    grey = hexmat("Crane_Concrete", "#8E8E8E", metallic=0.0, roughness=0.8)
    dark = hexmat("Crane_Dark", "#33322E", metallic=0.6, roughness=0.45)

    sec_h, half = 2.0, 0.65
    n_sec = 4
    H = sec_h * n_sec
    corners = [(-half, -half), (half, -half), (half, half), (-half, half)]
    for (x, y) in corners:
        cyl_between("MastChord", (x, y, 0), (x, y, H), 0.045, yellow, vertices=14)
    idx = 0
    for s_i in range(n_sec):
        z0, z1 = s_i * sec_h, (s_i + 1) * sec_h
        for fi in range(4):
            x1, y1 = corners[fi]
            x2, y2 = corners[(fi + 1) % 4]
            cyl_between(f"MastRung_{idx}", (x1, y1, z1), (x2, y2, z1), 0.02, yellow, vertices=10)
            cyl_between(f"MastDiag_{idx}", (x1, y1, z0), (x2, y2, z1), 0.016, yellow, vertices=10)
            cyl_between(f"MastDiag2_{idx}", (x2, y2, z0), (x1, y1, z1), 0.016, yellow, vertices=10)
            idx += 1
    # Основание — бетонная плита
    box("CraneBase", (2.2, 2.2, 0.25), (0, 0, 0.125), grey, bevel=0.02)
    # Поворотная платформа и оголовок
    box("SlewPlatform", (1.5, 1.5, 0.3), (0, 0, H + 0.15), yellow, bevel=0.03)
    apex = H + 1.6
    cyl_between("Apex_L", (-0.3, 0, H + 0.3), (0, 0, apex), 0.035, yellow, vertices=12)
    cyl_between("Apex_R", (0.3, 0, H + 0.3), (0, 0, apex), 0.035, yellow, vertices=12)
    # Стрела: горизонтальная решётка 7 м вперёд (+X), сечение 0,5
    jib_len, jh = 7.0, 0.25
    for (y, z) in [(-jh, H + 0.05), (jh, H + 0.05), (0, H + 0.55)]:
        cyl_between("JibChord", (0, y, z), (jib_len, y, z if y != 0 else H + 0.3), 0.025, yellow, vertices=12)
    for i in range(12):
        x = i * (jib_len / 12)
        cyl_between(f"JibDiag_{i}", (x, -jh, H + 0.05), (x + jib_len / 12, jh, H + 0.05), 0.012, yellow, vertices=8)
    # Контрстрела 3 м назад + короб машинного отделения у её основания (КР-2)
    box("CounterJib", (3.0, 0.5, 0.25), (-1.5, 0, H + 0.2), yellow, bevel=0.02)
    box("MachineRoom", (0.9, 0.6, 0.7), (-0.65, 0, H + 0.325 + 0.35), yellow, bevel=0.03)
    # Стопка противовеса (КР-1): 3 ОТДЕЛЬНЫЕ плиты толщиной 0,5 с зазорами 0,04,
    # суммарно 1,58 м; раньше плиты 0,9 были вложены друг в друга (сдвиг 0,02).
    for i in range(3):
        box(f"Counterweight_{i}", (0.35, 1.1, 0.5),
            (-2.7, 0, H + 0.07 - 0.25 - i * (0.5 + 0.04)), grey, bevel=0.02)
    # Оттяжки от оголовка
    cyl_between("Tie_Jib", (0, 0, apex), (jib_len - 0.3, 0, H + 0.35), 0.012, dark, vertices=8)
    cyl_between("Tie_Counter", (0, 0, apex), (-2.9, 0, H + 0.3), 0.012, dark, vertices=8)
    # Кабина сбоку платформы
    cab = box("Crane_Cabin", (0.7, 0.7, 1.1), (0.55, 0.75, H - 0.3), yellow, bevel=0.04)
    box("Cabin_Glass", (0.6, 0.05, 0.5), (0.55, 1.11, H - 0.15), dark, bevel=0.01)
    # Груз: плита на двух тросах — ОТДЕЛЬНЫЙ меш (анимированный объект ±1,5°)
    cyl_between("Cable_1", (4.9, -0.3, H + 0.05), (4.9, -0.3, H - 2.2), 0.008, dark, vertices=8)
    cyl_between("Cable_2", (5.1, 0.3, H + 0.05), (5.1, 0.3, H - 2.2), 0.008, dark, vertices=8)
    load = box("Crane_Load", (2.2, 1.1, 0.18), (5.0, 0, H - 2.35), grey, bevel=0.02)
    set_pivot(load, (5.0, 0, H + 0.05))

    root = root_and_parent("TowerCrane")
    return export_fbx(os.path.join(MODELS, "TowerCrane.fbx"))


# ------------------------------------------------------------------ ТРАНСФОРМАТОР
def build_transformer():
    """Трансформатор Фазана: бак с радиаторными РЁБРАМИ геометрией,
    расширительный бак сверху, 3 изолятора-«ёжика» с юбками.
    Игровое ядро weak_transformer_* — отдельный объект программистов;
    здесь декоративная оболочка тех же габаритов."""
    clean_scene()
    body_m = hexmat("Tr_Body", "#5F6B62", metallic=0.5, roughness=0.55)
    dark = hexmat("Tr_Dark", "#33322E", metallic=0.6, roughness=0.45)
    ceramic = hexmat("Tr_Ceramic", "#7A4A38", metallic=0.05, roughness=0.4)

    W, D, H = 1.7, 0.95, 1.45
    z0 = 0.55  # низ бака на раме
    box("Tank", (W, D, H), (0, 0, z0 + H / 2), body_m, bevel=0.03)
    box("Lid", (W + 0.08, D + 0.08, 0.07), (0, 0, z0 + H + 0.035), dark, bevel=0.02)
    box("BaseFrame", (W + 0.15, D + 0.15, 0.12), (0, 0, 0.06), dark, bevel=0.01)
    for sx in (-W / 2 + 0.15, W / 2 - 0.15):
        cyl_between("Wheel", (sx, -D / 2, 0.16), (sx, D / 2, 0.16), 0.02, dark, vertices=10)
    # Радиаторные рёбра на обеих длинных сторонах: 9 тонких панелей
    for side in (-1, 1):
        for i in range(9):
            x = -W / 2 + 0.14 + i * (W - 0.28) / 8
            box(f"Rib_{side}_{i}", (0.05, 0.14, H - 0.25),
                (x, side * (D / 2 + 0.07), z0 + H / 2), body_m, bevel=0.008)
        # коллекторные трубы рёбер сверху и снизу
        cyl_between(f"RibPipeT_{side}", (-W / 2 + 0.1, side * (D / 2 + 0.07), z0 + H - 0.18),
                    (W / 2 - 0.1, side * (D / 2 + 0.07), z0 + H - 0.18), 0.03, body_m, vertices=14)
        cyl_between(f"RibPipeB_{side}", (-W / 2 + 0.1, side * (D / 2 + 0.07), z0 + 0.18),
                    (W / 2 - 0.1, side * (D / 2 + 0.07), z0 + 0.18), 0.03, body_m, vertices=14)
    # Расширительный бак (консерватор) — горизонтальный цилиндр на стойках
    cyl_between("Conservator", (-0.55, 0.15, z0 + H + 0.42), (0.55, 0.15, z0 + H + 0.42),
                0.16, body_m, vertices=28)
    for sx in (-0.4, 0.4):
        box("ConsSupport", (0.05, 0.05, 0.28), (sx, 0.15, z0 + H + 0.2), dark, bevel=0.005)
    # 3 изолятора-«ёжика»: стержень + юбки-диски убывающего радиуса
    for i, ix in enumerate((-0.55, 0.0, 0.55)):
        base_z = z0 + H + 0.07
        cyl_between(f"Bushing_{i}", (ix, -0.15, base_z), (ix, -0.15, base_z + 0.5), 0.035, ceramic, vertices=16)
        for j in range(4):
            r = 0.085 - j * 0.012
            cyl_between(f"BushingSkirt_{i}_{j}", (ix, -0.15, base_z + 0.08 + j * 0.11),
                        (ix, -0.15, base_z + 0.11 + j * 0.11), r, ceramic, vertices=20)
        cyl_between(f"BushingCap_{i}", (ix, -0.15, base_z + 0.5), (ix, -0.15, base_z + 0.58),
                    0.012, dark, vertices=10)

    root = root_and_parent("Transformer")
    return export_fbx(os.path.join(MODELS, "Transformer.fbx"))


def build_busbar():
    """Шинный мост Фазана: 2 ПОРТАЛЬНЫЕ опоры (Ш-1) + решётчатая траверса
    сечением 0,3 (Ш-2а) + 3 шины на гирляндах тарельчатых изоляторов (Ш-2б)."""
    clean_scene()
    steel = hexmat("Bus_Steel", "#6A6E72", metallic=0.8, roughness=0.35)
    ceramic = hexmat("Tr_Ceramic", "#7A4A38", metallic=0.05, roughness=0.4)
    span, H = 12.0, 5.2
    pw = 0.9  # полуширина портала (стойки по Y ±0,9)
    for sx in (-span / 2, span / 2):
        tag = "L" if sx < 0 else "R"
        # Портал: 2 стойки + верхняя балка-траверса портала + X-раскосы в плоскости портала
        for sy in (-pw, pw):
            cyl_between(f"PortalPost_{tag}", (sx, sy, 0), (sx, sy, H), 0.06, steel, vertices=16)
            box(f"PortalFoot_{tag}", (0.34, 0.34, 0.18), (sx, sy, 0.09), steel, bevel=0.02)
        cyl_between(f"PortalBeam_{tag}", (sx, -pw - 0.15, H), (sx, pw + 0.15, H), 0.055, steel, vertices=14)
        cyl_between(f"PortalBrace_{tag}_1", (sx, -pw, H - 1.5), (sx, pw, H), 0.022, steel, vertices=10)
        cyl_between(f"PortalBrace_{tag}_2", (sx, pw, H - 1.5), (sx, -pw, H), 0.022, steel, vertices=10)
        cyl_between(f"PortalBrace_{tag}_3", (sx, -pw, 0.2), (sx, pw, 1.6), 0.022, steel, vertices=10)
        cyl_between(f"PortalBrace_{tag}_4", (sx, pw, 0.2), (sx, -pw, 1.6), 0.022, steel, vertices=10)
    # Решётчатая траверса вдоль пролёта: 4 пояса сечением 0,3 + стойки и диагонали
    half_t = 0.15
    for (dy, dz) in ((-half_t, -half_t), (half_t, -half_t), (half_t, half_t), (-half_t, half_t)):
        cyl_between("TravChord", (-span / 2, dy, H + dz), (span / 2, dy, H + dz), 0.02, steel, vertices=12)
    seg, idx = 1.5, 0
    x = -span / 2
    while x < span / 2 - 0.01:
        x2 = min(x + seg, span / 2)
        for sy in (-half_t, half_t):  # боковые грани: вертикаль + диагональ
            cyl_between(f"TravPost_{idx}", (x2, sy, H - half_t), (x2, sy, H + half_t), 0.012, steel, vertices=8)
            cyl_between(f"TravDiag_{idx}", (x, sy, H - half_t), (x2, sy, H + half_t), 0.012, steel, vertices=8)
            idx += 1
        for sz in (-half_t, half_t):  # верх/низ грани: поперечины
            cyl_between(f"TravCross_{idx}", (x2, -half_t, H + sz), (x2, half_t, H + sz), 0.012, steel, vertices=8)
            idx += 1
        x = x2
    # 3 шины + подвесы-гирлянды: стержень + 5 тарельчатых дисков (словарь изоляторов Transformer)
    for i, dy in enumerate((-0.5, 0.0, 0.5)):
        cyl_between(f"Busbar_{i}", (-span / 2, dy, H - 0.35), (span / 2, dy, H - 0.35),
                    0.028, steel, vertices=14)
        for sx in (-span / 2, span / 2):
            cyl_between(f"DropStem_{i}", (sx, dy, H), (sx, dy, H - 0.35), 0.008, ceramic, vertices=8)
            for j in range(5):
                zc = H - 0.055 - j * 0.06
                cyl_between(f"DropDisc_{i}_{j}", (sx, dy, zc - 0.013), (sx, dy, zc + 0.013),
                            0.045, ceramic, vertices=18)
    root = root_and_parent("BusbarBridge")
    return export_fbx(os.path.join(MODELS, "BusbarBridge.fbx"))


BUILDERS = (build_truss_tower, build_truss_beam, build_crane,
            build_transformer, build_busbar)


if __name__ == "__main__":
    for b in BUILDERS:
        b()
