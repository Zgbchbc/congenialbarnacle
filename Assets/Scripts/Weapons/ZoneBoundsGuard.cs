using UnityEngine;
using LastFrontier.Combat;

namespace LastFrontier.Weapons
{
    /// <summary>
    /// AABB-сторож игровой зоны v3 (план баллистики §2.5): второй контур
    /// защиты поверх физических стен. Границы — из CombatConfig:
    /// x ∈ [−FieldHalfWidth−0.7, +FieldHalfWidth+0.7],
    /// z ∈ [SpawnZ−1.5, HeroZ+2.5], y ∈ [−0.5, 6].
    /// Снаряд, вышедший за AABB, деспавнится БЕЗ эффектов — это страховка
    /// от туннелирования сквозь тонкие коллайдеры на скоростях до 140 м/с.
    /// Пули не покидают игровую зону — жёсткое правило v3.
    /// </summary>
    public static class ZoneBoundsGuard
    {
        public const float MinY = -0.5f;
        public const float MaxY = 6f;

        public static float MinX => -(CombatConfig.FieldHalfWidth + 0.7f);
        public static float MaxX => CombatConfig.FieldHalfWidth + 0.7f;
        public static float MinZ => CombatConfig.SpawnZ - 1.5f;
        public static float MaxZ => CombatConfig.HeroZ + 2.5f;

        public static bool IsOutside(Vector3 p)
        {
            return p.x < MinX || p.x > MaxX
                || p.z < MinZ || p.z > MaxZ
                || p.y < MinY || p.y > MaxY;
        }
    }

    /// <summary>
    /// Строитель невидимых физических стен зоны (первый контур §2.5):
    /// боковые и дальний края поля — на полную высоту WallHeight, а
    /// разделитель на x = CombatConfig.ZoneDividerX — НИЗКИЙ (DividerHeight):
    /// по финальному решению Wright (2026-12-03 22:17) разделитель — физический
    /// НЕРАЗРУШАЕМЫЙ поглотитель: запаса прочности у него нет и целью он не
    /// является (ни IDamageable, ни IWeaponTarget на нём нет), снаряд при
    /// физическом попадании просто исчезает (см. WeaponProjectile.Sweep).
    /// Никаких пропусков/окон в нём нет: долететь до колонны наград могут
    /// только снаряды, чья траектория физически проходит НАД разделителем.
    /// Отсюда высота 1,2 м: плоский огонь героя идёт на высоте дула (~1,35 м),
    /// прицел помощников по колонне — точка +2,0 м (HelperAimBrain), что даёт
    /// пересечение плоскости разделителя на 1,70–1,90 м; всё, что летит ниже
    /// 1,2 м (низкие и случайные пули, нижние дробины, нисходящие траектории),
    /// стена поглощает. Стены создаются в Awake дочерними объектами с
    /// BoxCollider на слое "ZoneBounds".
    ///
    /// СТЫК СЦЕНЫ: если слоя "ZoneBounds" в проекте нет (NameToLayer = −1),
    /// стены ставятся на Default и пишется Warning — слой должен завести
    /// сценический интегратор в TagManager (заведён: 8/9/10). Маска снарядов:
    /// WeaponController.TargetMask по умолчанию уже включает
    /// Enemy+World+ZoneBounds — стена видна рейкастам и поглощает пули.
    /// Компонент вешается на объект сцены Game один раз.
    /// </summary>
    public sealed class ZoneBoundsWalls : MonoBehaviour
    {
        [Tooltip("Высота краёв зоны, м (совпадает с MaxY стража)")]
        public float WallHeight = 6f;
        [Tooltip("Высота разделителя зон, м: ниже высоты дула (~1,35) и ниже " +
            "траекторий прицельного огня по колонне (1,70–1,90 на x разделителя) — " +
            "прицельные проходят над стеной, низкие/случайные она поглощает")]
        public float DividerHeight = 1.2f;
        [Tooltip("Толщина разделителя и краёв, м (≥0.3 — анти-туннелирование)")]
        public float WallThickness = 0.35f;

        private void Awake()
        {
            int layer = LayerMask.NameToLayer("ZoneBounds");
            if (layer < 0)
            {
                layer = 0; // Default
                Debug.LogWarning("[ZoneBoundsWalls] слоя ZoneBounds нет в проекте — " +
                    "стены зоны поставлены на Default. Завести слой в TagManager (стык сцены).");
            }

            float minX = ZoneBoundsGuard.MinX, maxX = ZoneBoundsGuard.MaxX;
            float minZ = ZoneBoundsGuard.MinZ, maxZ = ZoneBoundsGuard.MaxZ;
            float midZ = (minZ + maxZ) * 0.5f;
            float lenZ = maxZ - minZ;
            float midX = (minX + maxX) * 0.5f;
            float lenX = maxX - minX;
            float cy = WallHeight * 0.5f;

            // Разделитель зон: зомби слева, колонны наград справа. Низкий
            // (DividerHeight): прицельный огонь по колонне проходит НАД ним,
            // низкие/случайные снаряды он поглощает физическим коллайдером.
            CreateWall("Divider", new Vector3(CombatConfig.ZoneDividerX, DividerHeight * 0.5f, midZ),
                new Vector3(WallThickness, DividerHeight, lenZ), layer);
            // Боковые края.
            CreateWall("LeftEdge", new Vector3(minX, cy, midZ),
                new Vector3(WallThickness, WallHeight, lenZ), layer);
            CreateWall("RightEdge", new Vector3(maxX, cy, midZ),
                new Vector3(WallThickness, WallHeight, lenZ), layer);
            // Дальний край (сторона спавна).
            CreateWall("FarEdge", new Vector3(midX, cy, minZ),
                new Vector3(lenX, WallHeight, WallThickness), layer);
        }

        private void CreateWall(string wallName, Vector3 center, Vector3 size, int layer)
        {
            GameObject go = new GameObject(wallName);
            go.transform.SetParent(transform, false);
            go.transform.position = center;
            go.layer = layer;
            BoxCollider box = go.AddComponent<BoxCollider>();
            box.size = size;
        }
    }
}
