using UnityEngine;
using UnityEngine.Rendering;

namespace LastFrontier.Weapons
{
    /// <summary>
    /// Визуальный слой снаряда: дочерний объект «Visual» у WeaponProjectile.
    /// Один пул снарядов обслуживает все 21 ствол — при запуске визуал
    /// подменяется по WeaponData (меш + материал + масштаб из полей
    /// Projectile*/SubProjectile*), механика при этом не трогается.
    ///
    /// Конвенция модельера боеприпасов: нос шаблона — локальный −Z.
    /// Корень снаряда летит по LookRotation (полёт = +Z), поэтому визуал
    /// развёрнут базовым yaw 180°: −Z меша смотрит по полёту.
    /// Вращение/покачивание в полёте (кувырок «Прыгуна», диск
    /// «Циркулярки») применяется поверх базового разворота в локальных
    /// осях МЕША (см. WeaponData.SpinAxisLocal / WobbleAxisLocal).
    ///
    /// Если меш ствола не назначен (модельер/интегратор ещё не поставили
    /// шаблон), Apply ничего не трогает — снаряд летит со встроенным
    /// визуалом префаба, как до визуальной волны.
    /// </summary>
    public sealed class ProjectileVisual : MonoBehaviour
    {
        private static readonly Quaternion BaseYaw = Quaternion.Euler(0f, 180f, 0f);

        private MeshFilter _filter;
        private MeshRenderer _renderer;

        // Кеш разрешённых материалов: пересборка массива — только при
        // смене ствола/контура, а не на каждый выстрел.
        private WeaponData _cachedData;
        private bool _cachedSub;
        private Material[] _cachedMaterials;

        /// <summary>Найти или создать визуальный ребёнок «Visual» у снаряда.</summary>
        public static ProjectileVisual Attach(GameObject root)
        {
            Transform child = root.transform.Find("Visual");
            if (child == null)
            {
                var go = new GameObject("Visual");
                go.transform.SetParent(root.transform, false);
                child = go.transform;
            }
            var visual = child.GetComponent<ProjectileVisual>();
            if (visual == null)
                visual = child.gameObject.AddComponent<ProjectileVisual>();
            visual.EnsureComponents();
            return visual;
        }

        private void Awake() => EnsureComponents();

        private void EnsureComponents()
        {
            if (_filter == null) _filter = GetComponent<MeshFilter>();
            if (_filter == null) _filter = gameObject.AddComponent<MeshFilter>();
            if (_renderer == null) _renderer = GetComponent<MeshRenderer>();
            if (_renderer == null) _renderer = gameObject.AddComponent<MeshRenderer>();
            // Снаряды не отбрасывают и не принимают тени (бюджет кадра).
            _renderer.shadowCastingMode = ShadowCastingMode.Off;
            _renderer.receiveShadows = false;
            _renderer.lightProbeUsage = LightProbeUsage.Off;
            _renderer.reflectionProbeUsage = ReflectionProbeUsage.Off;
        }

        /// <summary>Подменить визуал по данным ствола. subBarrel — второй
        /// контур «Ключа» (стальные дробины вместо пули).</summary>
        public void Apply(WeaponData data, bool subBarrel)
        {
            if (data == null) return;
            EnsureComponents();

            Mesh mesh = subBarrel
                ? (data.SubProjectileMesh != null ? data.SubProjectileMesh : data.ProjectileMesh)
                : data.ProjectileMesh;
            if (mesh == null)
                return; // шаблон ещё не поставлен — легаси-визуал префаба

            _filter.sharedMesh = mesh;

            if (_cachedData != data || _cachedSub != subBarrel)
            {
                _cachedData = data;
                _cachedSub = subBarrel;
                _cachedMaterials = ResolveMaterials(data, subBarrel);
            }
            if (_cachedMaterials != null)
                _renderer.sharedMaterials = _cachedMaterials;

            Vector3 scale = subBarrel ? data.SubProjectileScale : data.ProjectileScale;
            if (scale == Vector3.zero) scale = Vector3.one; // защита от пустого поля в старых ассетах
            transform.localScale = scale;
            transform.localRotation = BaseYaw;
        }

        private static Material[] ResolveMaterials(WeaponData data, bool subBarrel)
        {
            if (subBarrel)
            {
                if (data.SubProjectileMaterial != null)
                    return new[] { data.SubProjectileMaterial };
                // второй контур без своего материала — как основной
            }
            if (data.ProjectileMaterials != null && data.ProjectileMaterials.Length > 0)
                return data.ProjectileMaterials;
            if (data.ProjectileMaterial != null)
                return new[] { data.ProjectileMaterial };
            return null; // материал префаба/меша не трогаем
        }

        /// <summary>Поворот визуала в полёте: базовый разворот носа, затем
        /// вращение и покачивание в локальных осях меша. Углы — градусы.</summary>
        public void SetFlightRotation(float spinAngleDeg, Vector3 spinAxis,
            float wobbleAngleDeg, Vector3 wobbleAxis)
        {
            Quaternion q = BaseYaw;
            if (spinAxis.sqrMagnitude > 0.001f)
                q *= Quaternion.AngleAxis(spinAngleDeg, spinAxis.normalized);
            if (Mathf.Abs(wobbleAngleDeg) > 0.001f && wobbleAxis.sqrMagnitude > 0.001f)
                q *= Quaternion.AngleAxis(wobbleAngleDeg, wobbleAxis.normalized);
            transform.localRotation = q;
        }
    }
}
