using System.Collections.Generic;
using LastFrontier.Combat;
using UnityEngine;

namespace LastFrontier.Bosses
{
    /// <summary>
    /// Видимая подсветка опасных зон телеграфов боссов (отчёт игрока §1.4:
    /// «атаку не видно» — у TelegraphStarted/TelegraphZone/ZoneStrike не было
    /// НИ ОДНОГО подписчика, ни звука, ни картинки).
    ///
    /// Кодовая часть: пул плоских квадов на земле, создаётся в рантайме из
    /// примитивной геометрии — НОВЫХ АССЕТОВ НЕ ТРЕБУЕТ. Материал — временный
    /// Unlit/Transparent красный; финальный материал/шейдер подберёт
    /// технический художник (компонент — только логика показа по событиям).
    ///
    /// Что подсвечивается:
    ///  • DancerBoss.TelegraphZone(lane) — полоса линии на всё время жеста
    ///    (1.3 с); ZoneStrike(lane) гасит полосу в момент удара.
    ///  • HammerBoss: TelegraphStarted("HammerSlam") — круг радиуса SlamRadius
    ///    перед боссом на время замаха (WindupSeconds); SlamLanded гасит.
    ///  • FazanBoss.CurtainTelegraph(boundary) — узкая полоса по границе линий.
    ///  • Остальные именные телеграфы — полоса текущей линии босса на 1.2 с.
    /// Смерть/деспавн босса гасит всё.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class BossTelegraphZones : MonoBehaviour
    {
        [Tooltip("Цвет подсветки опасной зоны (альфа — из материала).")]
        public Color ZoneColor = new Color(1f, 0.16f, 0.10f, 0.38f);
        [Tooltip("Высота квадов над землёй, м (выше заливки прицела, ниже телеграфов Гиганта не критично).")]
        public float GroundY = 0.03f;

        private sealed class ZoneQuad
        {
            public GameObject Go;
            public float HideAt;
        }

        private readonly List<ZoneQuad> _pool = new List<ZoneQuad>(6);
        private Material _material;
        private Mesh _mesh;
        private BossBase _boss;

        private void Awake()
        {
            _mesh = CreateQuadMesh();
            var shader = Shader.Find("Unlit/Transparent");
            if (shader == null) shader = Shader.Find("Unlit/Color");
            if (shader == null) shader = Shader.Find("Sprites/Default");
            _material = new Material(shader) { color = ZoneColor };
            _material.renderQueue = 3000;
        }

        private void OnEnable()
        {
            BossEvents.BossSpawned += HandleBossSpawned;
            BossEvents.BossDefeated += HandleBossDefeated;
        }

        private void OnDisable()
        {
            BossEvents.BossSpawned -= HandleBossSpawned;
            BossEvents.BossDefeated -= HandleBossDefeated;
            Unwire();
            HideAll();
        }

        private void OnDestroy()
        {
            if (_material != null) Destroy(_material);
            if (_mesh != null) Destroy(_mesh);
        }

        // ---------- Подписки на босса ----------

        private void HandleBossSpawned(BossBase boss)
        {
            Unwire();
            _boss = boss;
            if (boss == null) return;
            boss.TelegraphStarted += OnTelegraphStarted;
            var dancer = boss as DancerBoss;
            if (dancer != null)
            {
                dancer.TelegraphZone += OnDancerTelegraphZone;
                dancer.ZoneStrike += OnDancerZoneStrike;
            }
            var hammer = boss as HammerBoss;
            if (hammer != null) hammer.SlamLanded += OnHammerSlamLanded;
            var fazan = boss as FazanBoss;
            if (fazan != null) fazan.CurtainTelegraph += OnFazanCurtainTelegraph;
        }

        private void HandleBossDefeated(BossBase boss)
        {
            Unwire();
            HideAll();
        }

        private void Unwire()
        {
            var boss = _boss;
            _boss = null;
            if (boss == null) return;
            boss.TelegraphStarted -= OnTelegraphStarted;
            var dancer = boss as DancerBoss;
            if (dancer != null)
            {
                dancer.TelegraphZone -= OnDancerTelegraphZone;
                dancer.ZoneStrike -= OnDancerZoneStrike;
            }
            var hammer = boss as HammerBoss;
            if (hammer != null) hammer.SlamLanded -= OnHammerSlamLanded;
            var fazan = boss as FazanBoss;
            if (fazan != null) fazan.CurtainTelegraph -= OnFazanCurtainTelegraph;
        }

        // ---------- События телеграфов ----------

        private void OnTelegraphStarted(BossBase boss, string attack)
        {
            if (boss == null) return;
            // Танцор и Фазан подсвечиваются своими именными событиями точнее.
            if (boss is DancerBoss || boss is FazanBoss) return;

            var hammer = boss as HammerBoss;
            if (hammer != null && attack == "HammerSlam")
            {
                // Круг slam'а: центр — перед боссом на полрадиуса к герою.
                Vector3 c = boss.transform.position + Vector3.forward * hammer.SlamRadius * 0.5f;
                ShowQuad(c, hammer.SlamRadius * 2f, hammer.SlamRadius * 2f, hammer.WindupSeconds, "slam");
                return;
            }
            // Общий случай: опасна текущая линия босса.
            ShowLane(boss.Lane, 1.2f, "lane" + boss.Lane);
        }

        private void OnDancerTelegraphZone(int lane)
        {
            var dancer = _boss as DancerBoss;
            float dur = dancer != null ? dancer.PointGestureSeconds : 1.3f;
            ShowLane(lane, dur, "lane" + lane);
        }

        private void OnDancerZoneStrike(int lane)
        {
            HideByTag("lane" + lane); // удар случился — подсветка больше не нужна
        }

        private void OnHammerSlamLanded(Vector3 pos)
        {
            HideByTag("slam");
        }

        private void OnFazanCurtainTelegraph(int boundary)
        {
            // Граница между линиями boundary и boundary+1: узкая полоса по шву.
            int b = Mathf.Clamp(boundary, 0, CombatConfig.LaneCount - 2);
            float x = (CombatConfig.LanesX[b] + CombatConfig.LanesX[b + 1]) * 0.5f;
            var fazan = _boss as FazanBoss;
            float dur = fazan != null ? fazan.CurtainTelegraphSeconds : 0.9f;
            ShowQuad(new Vector3(x, 0f, 0f), 0.7f, FieldLength(), dur, "curtain" + b, centerZ: true);
        }

        // ---------- Пул квадов ----------

        private static float FieldLength() => CombatConfig.HeroZ - CombatConfig.SpawnZ;

        private void ShowLane(int lane, float duration, string tag)
        {
            lane = Mathf.Clamp(lane, 0, CombatConfig.LaneCount - 1);
            ShowQuad(new Vector3(CombatConfig.LanesX[lane], 0f, 0f),
                     2.3f, FieldLength(), duration, tag, centerZ: true);
        }

        private void ShowQuad(Vector3 center, float width, float length, float duration, string tag, bool centerZ = false)
        {
            ZoneQuad zq = null;
            for (int i = 0; i < _pool.Count; i++)
                if (!_pool[i].Go.activeSelf) { zq = _pool[i]; break; }
            if (zq == null)
            {
                if (_pool.Count >= 6) { zq = _pool[0]; }
                else
                {
                    zq = new ZoneQuad { Go = new GameObject("TelegraphZone") };
                    zq.Go.transform.SetParent(transform, false);
                    var mf = zq.Go.AddComponent<MeshFilter>();
                    mf.sharedMesh = _mesh;
                    var mr = zq.Go.AddComponent<MeshRenderer>();
                    mr.sharedMaterial = _material;
                    mr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                    mr.receiveShadows = false;
                    _pool.Add(zq);
                }
            }
            float z = centerZ ? (CombatConfig.SpawnZ + CombatConfig.HeroZ) * 0.5f : center.z;
            zq.Go.transform.position = new Vector3(center.x, GroundY, z);
            zq.Go.transform.rotation = Quaternion.identity;
            zq.Go.transform.localScale = new Vector3(width, 1f, length);
            zq.Go.name = "TelegraphZone:" + tag;
            zq.HideAt = Time.time + Mathf.Max(0.1f, duration);
            zq.Go.SetActive(true);
        }

        private void HideByTag(string tag)
        {
            string full = "TelegraphZone:" + tag;
            for (int i = 0; i < _pool.Count; i++)
                if (_pool[i].Go.activeSelf && _pool[i].Go.name == full)
                    _pool[i].Go.SetActive(false);
        }

        private void HideAll()
        {
            for (int i = 0; i < _pool.Count; i++) _pool[i].Go.SetActive(false);
        }

        private void Update()
        {
            float now = Time.time;
            for (int i = 0; i < _pool.Count; i++)
                if (_pool[i].Go.activeSelf && now >= _pool[i].HideAt)
                    _pool[i].Go.SetActive(false);
        }

        private static Mesh CreateQuadMesh()
        {
            // Квад 1×1 в плоскости XZ (нормаль +Y).
            var mesh = new Mesh { name = "TelegraphQuad" };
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
