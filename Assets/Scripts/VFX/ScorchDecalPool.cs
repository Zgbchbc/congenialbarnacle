using UnityEngine;
using UnityEngine.Rendering;

namespace LastFrontier.VFX
{
    /// <summary>
    /// Пул декалей выжженной земли (v3-vfx-tech §5): плоские квады на земле,
    /// НЕ Decal Projector. 24 квада преаллочены в Initialize из процедурной
    /// текстуры гари 256×256 (радиальная, рваный край шумом, ядро #1F1D1B).
    ///
    /// Параметры: высота +0.02 м над землёй, depthWrite OFF, renderQueue 2990 —
    /// ниже LaneHighlight (2998) и телеграфов боссов (3000): гарь никогда не
    /// перекрывает игровую информацию. Один общий материал; alpha на экземпляр —
    /// через MaterialPropertyBlock, материалов-клонов нет.
    ///
    /// Жизнь пятна: появление scale-in 0.08 с + fade-in → плато ~60% жизни →
    /// fade-out. При исчерпании пула — steal-oldest: самая старая декаль уходит
    /// в ускоренный fade 0.15 с, после чего её слот занимает новое пятно.
    /// Отказа не бывает. Обновление — одним Tick(dt) от ExplosionFxDirector,
    /// без Update на каждую декаль и без корутин.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class ScorchDecalPool : MonoBehaviour
    {
        public const int PoolSize = 24;
        public const float GroundOffsetY = 0.02f;
        public const int Queue = 2990;

        private const float FadeInSeconds = 0.08f;
        private const float StealFadeSeconds = 0.15f;
        private const float PlateauFraction = 0.6f;

        private enum SlotState : byte
        {
            Inactive = 0,
            Active = 1,
            StealFading = 2 // ускоренный fade перед переиспользованием слота
        }

        private struct Slot
        {
            public GameObject Go;
            public MeshRenderer Renderer;
            public MaterialPropertyBlock Block;
            public SlotState State;
            public float Age;        // время с появления (для StealFading — время fade)
            public float Lifetime;   // полная жизнь пятна
            public float Diameter;   // итоговый диаметр с учётом ±15%
        }

        private readonly Slot[] _slots = new Slot[PoolSize];
        private Mesh _quadMesh;
        private Material _material;
        private Texture2D _texture;
        private bool _built;

        // Отложенный спавн, ждущий освобождения украденного слота (последний побеждает).
        private bool _hasPending;
        private int _pendingSlot = -1;
        private Vector3 _pendingPos;
        private float _pendingDiameter;
        private float _pendingLifetime;

        /// <summary>Преаллокация пула. Вызывается директором один раз в Awake; повторный вызов — no-op.</summary>
        public void Initialize()
        {
            if (_built) return;
            _built = true;

            _texture = CreateScorchTexture(256);
            _quadMesh = CreateGroundQuadMesh();
            _material = CreateScorchMaterial(_texture);

            for (int i = 0; i < PoolSize; i++)
            {
                var go = new GameObject("Scorch_" + i);
                go.transform.SetParent(transform, false);
                var mf = go.AddComponent<MeshFilter>();
                mf.sharedMesh = _quadMesh;
                var mr = go.AddComponent<MeshRenderer>();
                mr.sharedMaterial = _material;
                mr.shadowCastingMode = ShadowCastingMode.Off;
                mr.receiveShadows = false;
                go.SetActive(false);

                _slots[i].Go = go;
                _slots[i].Renderer = mr;
                _slots[i].Block = new MaterialPropertyBlock();
                _slots[i].State = SlotState.Inactive;
            }
        }

        /// <summary>
        /// Поставить пятно гари: центр на земле, диаметр и жизнь — из профиля ствола.
        /// Случайный поворот ±180° и диаметр ±15% — повторов «штампа» не видно (§5.2).
        /// </summary>
        public void Spawn(Vector3 center, float diameter, float lifetime)
        {
            if (!_built) Initialize();
            if (diameter <= 0f || lifetime <= 0f) return;

            int idx = FindFreeSlot();
            if (idx >= 0)
            {
                Activate(idx, center, diameter, lifetime);
                return;
            }

            // Пул исчерпан: steal-oldest (§5.2). Старейшее пятно — в ускоренный
            // fade 0.15 с; новый спавн встанет в его слот, как только fade кончится
            // (первые 0.15 с взрыва закрыты вспышкой/огнём/дымом — задержки не видно).
            int victim = FindOldestActiveSlot();
            if (victim < 0) return; // все слоты уже в steal-fade: новейший спавн просто ждёт ниже
            if (_slots[victim].State == SlotState.Active)
            {
                _slots[victim].State = SlotState.StealFading;
                _slots[victim].Age = 0f;
            }
            _hasPending = true;
            _pendingSlot = victim;
            _pendingPos = center;
            _pendingDiameter = diameter;
            _pendingLifetime = lifetime;
        }

        /// <summary>Единственное обновление пула: директор дёргает каждый кадр.</summary>
        public void Tick(float dt)
        {
            if (!_built || dt <= 0f) return;

            for (int i = 0; i < PoolSize; i++)
            {
                if (_slots[i].State == SlotState.Inactive) continue;
                _slots[i].Age += dt;

                if (_slots[i].State == SlotState.StealFading)
                {
                    float t = Mathf.Clamp01(_slots[i].Age / StealFadeSeconds);
                    SetAlpha(i, 1f - t);
                    if (t >= 1f)
                    {
                        Deactivate(i);
                        if (_hasPending && _pendingSlot == i)
                        {
                            _hasPending = false;
                            _pendingSlot = -1;
                            Activate(i, _pendingPos, _pendingDiameter, _pendingLifetime);
                        }
                    }
                    continue;
                }

                float life = Mathf.Max(0.01f, _slots[i].Lifetime);
                float age = _slots[i].Age;
                if (age >= life)
                {
                    Deactivate(i);
                    continue;
                }

                // Появление: scale-in 0.7→1.0 и fade-in за 0.08 с.
                float inT = Mathf.Clamp01(age / FadeInSeconds);
                float scale = _slots[i].Diameter * (0.7f + 0.3f * inT);
                _slots[i].Go.transform.localScale = new Vector3(scale, 1f, scale);

                // Плато ~60% жизни → плавный fade-out до конца жизни.
                float fadeOut = 1f;
                float plateauEnd = life * PlateauFraction;
                if (age > plateauEnd)
                    fadeOut = 1f - (age - plateauEnd) / Mathf.Max(0.01f, life - plateauEnd);
                SetInstance(i, inT * Mathf.Clamp01(fadeOut), EmberTint(age));
            }

            // Pending-спавн, чей слот освободился обычным fade-out (не steal):
            // занимаем любой свободный слот, как только он появился.
            if (_hasPending)
            {
                int free = FindFreeSlot();
                if (free >= 0)
                {
                    _hasPending = false;
                    _pendingSlot = -1;
                    Activate(free, _pendingPos, _pendingDiameter, _pendingLifetime);
                }
            }
        }

        private void Activate(int idx, Vector3 center, float diameter, float lifetime)
        {
            float varied = diameter * Random.Range(0.85f, 1.15f);
            _slots[idx].State = SlotState.Active;
            _slots[idx].Age = 0f;
            _slots[idx].Lifetime = lifetime;
            _slots[idx].Diameter = varied;

            var tr = _slots[idx].Go.transform;
            // Проекция на землю: точка взрыва приходит с высотой попадания
            // (~1 м по телу зомби) — пятно обязано лежать на поверхности
            // дороги, а не висеть на высоте попадания (аудит v3 §3.2).
            tr.position = new Vector3(center.x, GroundYAt(center) + GroundOffsetY, center.z);
            tr.rotation = Quaternion.Euler(0f, Random.Range(-180f, 180f), 0f);
            float startScale = varied * 0.7f;
            tr.localScale = new Vector3(startScale, 1f, startScale);
            _slots[idx].Go.SetActive(true);
            SetAlpha(idx, 0f);
        }

        /// <summary>
        /// Высота поверхности дороги под точкой взрыва: рейкаст вниз по слою
        /// World (коллайдеры дороги сцены). Пока слоя/коллайдеров в проекте
        /// нет — плоскость y=0, на которой стоит весь геймплей (колонны,
        /// LaneHighlight и телеграфы считают землю нулём). Параметры пятна
        /// (жизнь 2,0 с, Ø4,4 м) проекция не трогает — только высоту.
        /// </summary>
        private static float GroundYAt(Vector3 center)
        {
            int worldMask = LayerMask.GetMask("World");
            if (worldMask != 0)
            {
                RaycastHit hit;
                Vector3 origin = new Vector3(center.x, center.y + 5f, center.z);
                if (Physics.Raycast(origin, Vector3.down, out hit, 10f, worldMask))
                    return hit.point.y;
            }
            return 0f;
        }

        private void Deactivate(int idx)
        {
            _slots[idx].State = SlotState.Inactive;
            _slots[idx].Age = 0f;
            if (_slots[idx].Go != null) _slots[idx].Go.SetActive(false);
        }

        private void SetAlpha(int idx, float alpha)
        {
            SetInstance(idx, alpha, Color.white);
        }

        /// <summary>Alpha + RGB-тинт экземпляра одним блоком. Тинт — тлеющий край
        /// пятна в первые ~0.6 с жизни (концепт §7.1: пятно «с тлеющими краями»):
        /// тёплый тёмный (1, 0.55, 0.30) остывает к нейтральному белому множителю.</summary>
        private void SetInstance(int idx, float alpha, Color tint)
        {
            var block = _slots[idx].Block;
            var c = new Color(tint.r, tint.g, tint.b, Mathf.Clamp01(alpha));
            if (_material != null && _material.HasProperty("_BaseColor")) block.SetColor("_BaseColor", c);
            block.SetColor("_Color", c);
            _slots[idx].Renderer.SetPropertyBlock(block);
        }

        private static Color EmberTint(float age)
        {
            float heat = Mathf.Clamp01(1f - age / 0.6f);
            return Color.Lerp(Color.white, new Color(1f, 0.55f, 0.30f), heat * 0.85f);
        }

        private int FindFreeSlot()
        {
            for (int i = 0; i < PoolSize; i++)
                if (_slots[i].State == SlotState.Inactive) return i;
            return -1;
        }

        private int FindOldestActiveSlot()
        {
            int best = -1;
            float bestAge = -1f;
            for (int i = 0; i < PoolSize; i++)
            {
                if (_slots[i].State != SlotState.Active) continue;
                // «Самая старая» = наибольшая доля прожитой жизни.
                float frac = _slots[i].Age / Mathf.Max(0.01f, _slots[i].Lifetime);
                if (frac > bestAge)
                {
                    bestAge = frac;
                    best = i;
                }
            }
            return best;
        }

        private void OnDestroy()
        {
            if (_material != null) Destroy(_material);
            if (_quadMesh != null) Destroy(_quadMesh);
            if (_texture != null) Destroy(_texture);
        }

        // ---------------------------------------------------------------
        // Процедурные ресурсы (плейсхолдеры до текстурных агентов)
        // ---------------------------------------------------------------

        private static Material CreateScorchMaterial(Texture2D tex)
        {
            var shader = Shader.Find("Universal Render Pipeline/Unlit");
            if (shader == null) shader = Shader.Find("Unlit/Transparent");
            if (shader == null) shader = Shader.Find("Sprites/Default");
            var m = new Material(shader) { name = "ScorchDecal (runtime)" };
            if (m.HasProperty("_BaseMap")) m.SetTexture("_BaseMap", tex);
            if (m.HasProperty("_MainTex")) m.mainTexture = tex;
            if (m.HasProperty("_BaseColor")) m.SetColor("_BaseColor", Color.white);
            if (m.HasProperty("_Surface")) m.SetFloat("_Surface", 1f); // Transparent
            if (m.HasProperty("_Blend")) m.SetFloat("_Blend", 0f);     // Alpha
            if (m.HasProperty("_SrcBlend")) m.SetFloat("_SrcBlend", (float)BlendMode.SrcAlpha);
            if (m.HasProperty("_DstBlend")) m.SetFloat("_DstBlend", (float)BlendMode.OneMinusSrcAlpha);
            if (m.HasProperty("_ZWrite")) m.SetFloat("_ZWrite", 0f);
            m.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
            m.renderQueue = Queue;
            return m;
        }

        /// <summary>Квад 1×1 в плоскости XZ (паттерн LaneHighlight), нормаль вверх.</summary>
        private static Mesh CreateGroundQuadMesh()
        {
            var mesh = new Mesh { name = "ScorchQuad" };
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

        /// <summary>
        /// Процедурная гарь 256×256 по референсу scorched-earth-01 (реальная воронка
        /// в асфальте): НЕ ровный тёмный диск — обугленное пятнистое ядро #1F1D1B,
        /// пепельно-серые радиальные потёки-«звезда» от центра (выбитый пепел светлее
        /// гари), рваный край шумом и тёмные комки выброса, разбросанные ЗА краем
        /// пятна. Заменяется текстурой художников без изменения кода (материал один).
        /// </summary>
        private static Texture2D CreateScorchTexture(int size)
        {
            var tex = new Texture2D(size, size, TextureFormat.RGBA32, false) { name = "Scorch (procedural)" };
            var core = new Color(0.122f, 0.114f, 0.106f, 1f); // #1F1D1B
            var ash = new Color(0.46f, 0.45f, 0.42f, 1f);     // пепельный потёк
            float half = size * 0.5f;
            var pixels = new Color[size * size];
            for (int y = 0; y < size; y++)
            {
                for (int x = 0; x < size; x++)
                {
                    float dx = (x - half) / half;
                    float dy = (y - half) / half;
                    float r = Mathf.Sqrt(dx * dx + dy * dy);
                    float ang = Mathf.Atan2(dy, dx);

                    // Рваный край: шум по углу (несколько гармоник со случайными фазами).
                    float tear = 0.72f
                        + 0.10f * Mathf.Sin(ang * 5f + 1.7f)
                        + 0.07f * Mathf.Sin(ang * 11f + 4.2f)
                        + 0.05f * Mathf.Sin(ang * 23f + 0.6f)
                        + (ValueNoise(x * 0.05f, y * 0.05f) - 0.5f) * 0.22f;

                    if (r >= tear)
                    {
                        // Выброс за краем: редкие тёмные комки грунта, плотность и
                        // размер падают с расстоянием (на фото — до ~1.4 радиуса пятна).
                        float speck = ValueNoise(x * 0.55f, y * 0.55f);
                        float reach = Mathf.Clamp01(1f - (r - tear) / 0.30f);
                        float sa = speck > 0.86f ? (speck - 0.86f) * 6f * reach : 0f;
                        pixels[y * size + x] = new Color(core.r, core.g, core.b, Mathf.Clamp01(sa));
                        continue;
                    }

                    float edgeFade = Mathf.Clamp01((tear - r) / 0.25f);
                    float blotch = 0.82f + 0.18f * ValueNoise(x * 0.11f + 40f, y * 0.11f + 9f);
                    float alpha = edgeFade * blotch;
                    // Ядро плотнее: внутри 45% радиуса alpha почти 1.
                    if (r < 0.45f) alpha = Mathf.Max(alpha, 0.97f);

                    // Пятнистость ядра: тон гуляет шумом — обугленные комки, а не заливка.
                    float mottle = 0.85f + 0.30f * ValueNoise(x * 0.20f + 7f, y * 0.20f + 23f);
                    Color col = new Color(core.r * mottle, core.g * mottle, core.b * mottle, 1f);

                    // Пепельная «звезда»: радиальные потёки от центра к краю, сильнее
                    // в средней зоне; пепел светлее гари и чуть прозрачнее (порошок).
                    float streakPhase = ang * 14f + ValueNoise(x * 0.03f, y * 0.03f) * 9.0f;
                    float streak = Mathf.Pow(0.5f + 0.5f * Mathf.Sin(streakPhase), 3f);
                    float midMask = Mathf.Sin(Mathf.Clamp01(r / Mathf.Max(0.01f, tear)) * Mathf.PI);
                    float ashMix = streak * midMask * 0.55f;
                    col = Color.Lerp(col, ash, ashMix);
                    alpha *= 1f - ashMix * 0.25f;

                    // К краю пятно чуть светлее (пепельный ореол), ядро — #1F1D1B.
                    float lighten = Mathf.Clamp01(r / Mathf.Max(0.01f, tear)) * 0.10f;
                    pixels[y * size + x] = new Color(
                        col.r + lighten, col.g + lighten, col.b + lighten, alpha);
                }
            }
            tex.SetPixels(pixels);
            tex.Apply(false, false);
            tex.wrapMode = TextureWrapMode.Clamp;
            return tex;
        }

        /// <summary>Детерминированный value-noise 2D (без аллокаций, без Random).</summary>
        private static float ValueNoise(float x, float y)
        {
            int ix = Mathf.FloorToInt(x);
            int iy = Mathf.FloorToInt(y);
            float fx = x - ix;
            float fy = y - iy;
            float sx = fx * fx * (3f - 2f * fx);
            float sy = fy * fy * (3f - 2f * fy);
            float a = Hash(ix, iy);
            float b = Hash(ix + 1, iy);
            float c = Hash(ix, iy + 1);
            float d = Hash(ix + 1, iy + 1);
            return Mathf.Lerp(Mathf.Lerp(a, b, sx), Mathf.Lerp(c, d, sx), sy);
        }

        private static float Hash(int x, int y)
        {
            unchecked
            {
                int h = x * 374761393 + y * 668265263;
                h = (h ^ (h >> 13)) * 1274126177;
                return ((h ^ (h >> 16)) & 0xFFFF) / 65535f;
            }
        }
    }
}
