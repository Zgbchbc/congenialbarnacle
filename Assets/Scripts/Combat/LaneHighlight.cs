using UnityEngine;

namespace LastFrontier.Combat
{
    /// <summary>
    /// Подсветка активной линии прицела (ревью UI §3: в проекте не было НИЧЕГО —
    /// игрок угадывал свою линию по трассерам). Чистый код, без ассетов:
    /// два рантайм-квада (полоса вдоль линии + пятно у дальнего конца) на
    /// временном Unlit/Transparent материале; финальный вид — за теххудожником.
    ///
    /// Правила из ревью UI §3:
    ///  • заливка тёплое золото #C9A44A, alpha ~0.12, НЕ сплошной «лазер»;
    ///  • пятно-маркер Ø1.2 у дальней границы — там, где глаза игрока (у толпы);
    ///  • переключение мгновенное, без анимаций;
    ///  • renderQueue 2998 — НИЖЕ подсветки телеграфов боссов (3000):
    ///    опасные зоны всегда рисуются поверх прицела.
    /// Цель «колонна»/«ворота» — полоса поворачивается к объекту (от рубежа
    /// героя к позиции объекта из AimController).
    /// Видна только пока палец на экране (Aim.IsTouching) — как и сам огонь.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class LaneHighlight : MonoBehaviour
    {
        [Tooltip("Источник текущего прицела.")]
        public AimController Aim;
        [Tooltip("Цвет заливки активной линии.")]
        public Color FillColor = new Color(0.788f, 0.643f, 0.290f, 0.12f); // #C9A44A, alpha 0.12
        [Tooltip("Высота над землёй, м (ниже телеграфов боссов по renderQueue и по Y).")]
        public float GroundY = 0.02f;

        private GameObject _strip;
        private GameObject _spot;
        private Material _material;
        private Mesh _mesh;

        private void Awake()
        {
            _mesh = CreateQuadMesh();
            var shader = Shader.Find("Unlit/Transparent");
            if (shader == null) shader = Shader.Find("Unlit/Color");
            if (shader == null) shader = Shader.Find("Sprites/Default");
            _material = new Material(shader) { color = FillColor };
            _material.renderQueue = 2998;
            _strip = CreateQuad("LaneHighlightStrip");
            _spot = CreateQuad("LaneHighlightSpot");
        }

        private GameObject CreateQuad(string name)
        {
            var go = new GameObject(name);
            go.transform.SetParent(transform, false);
            var mf = go.AddComponent<MeshFilter>();
            mf.sharedMesh = _mesh;
            var mr = go.AddComponent<MeshRenderer>();
            mr.sharedMaterial = _material;
            mr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            mr.receiveShadows = false;
            go.SetActive(false);
            return go;
        }

        private void OnDestroy()
        {
            if (_material != null) Destroy(_material);
            if (_mesh != null) Destroy(_mesh);
        }

        private void LateUpdate()
        {
            if (Aim == null || !Aim.IsTouching)
            {
                SetVisible(false);
                return;
            }

            AimTarget t = Aim.Current;
            float heroZ = CombatConfig.HeroZ;
            float farZ = CombatConfig.SpawnZ;

            if (t.Kind == AimKind.Lane)
            {
                int lane = Mathf.Clamp(t.Lane, 0, CombatConfig.LaneCount - 1);
                float x = CombatConfig.LanesX[lane];
                PlaceStrip(new Vector3(x, 0f, farZ), new Vector3(x, 0f, heroZ), 1.84f);
                PlaceSpot(new Vector3(x, 0f, farZ + 1.2f));
            }
            else
            {
                Transform target = t.Kind == AimKind.Column ? Aim.ColumnTarget : Aim.GatesTarget;
                if (target == null) { SetVisible(false); return; }
                Vector3 tp = target.position;
                // Полоса от рубежа героя к объекту: «прицел повернулся к цели».
                float heroX = CombatConfig.LanesX[1];
                PlaceStrip(new Vector3(heroX, 0f, heroZ), new Vector3(tp.x, 0f, tp.z), 1.4f);
                PlaceSpot(new Vector3(tp.x, 0f, tp.z));
            }
            SetVisible(true);
        }

        private void PlaceStrip(Vector3 a, Vector3 b, float width)
        {
            Vector3 mid = (a + b) * 0.5f;
            Vector3 d = b - a;
            float len = Mathf.Max(0.1f, d.magnitude);
            _strip.transform.position = new Vector3(mid.x, GroundY, mid.z);
            _strip.transform.rotation = Quaternion.Euler(0f, Mathf.Atan2(d.x, d.z) * Mathf.Rad2Deg, 0f);
            _strip.transform.localScale = new Vector3(width, 1f, len);
        }

        private void PlaceSpot(Vector3 at)
        {
            _spot.transform.position = new Vector3(at.x, GroundY + 0.001f, at.z);
            _spot.transform.rotation = Quaternion.identity;
            _spot.transform.localScale = new Vector3(1.2f, 1f, 1.2f);
        }

        private void SetVisible(bool v)
        {
            if (_strip.activeSelf != v) _strip.SetActive(v);
            if (_spot.activeSelf != v) _spot.SetActive(v);
        }

        private static Mesh CreateQuadMesh()
        {
            var mesh = new Mesh { name = "LaneHighlightQuad" };
            mesh.vertices = new[]
            {
                new Vector3(-0.5f, 0f, -0.5f), new Vector3(0.5f, 0f, -0.5f),
                new Vector3(0.5f, 0f, 0.5f), new Vector3(-0.5f, 0f, 0.5f)
            };
            mesh.uv = new[] { new Vector2(0, 0), new Vector2(1, 0), new Vector2(1, 1), new Vector2(0, 1) };
            mesh.triangles = new[] { 0, 2, 1, 0, 3, 2 };
            mesh.RecalculateNormals();
            return mesh;
        }
    }
}
