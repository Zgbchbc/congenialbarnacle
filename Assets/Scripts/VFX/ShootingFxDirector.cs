using System;
using System.Collections.Generic;
using LastFrontier.Destruction;
using LastFrontier.Weapons;
using UnityEngine;
using UnityEngine.Rendering;

namespace LastFrontier.VFX
{
    /// <summary>Поверхность попадания — профиль эффекта (пыль/искры по материалу).</summary>
    public enum ImpactSurface
    {
        Stone,  // римская колонна, бетон, стена-разделитель
        Metal,  // ворота, замок, стальные конструкции
        Flesh,  // зомби и персонажи
        Ground, // земля/асфальт поля
        Wood    // дерево, кейсы, приклады окружения
    }

    /// <summary>
    /// Эффекты стрельбы и попаданий (VFX-художник №2): дульные вспышки по
    /// классам оружия (vfx-spec §2) и пыль/искры попаданий по материалу
    /// поверхности. До этой системы вспышек в проекте не существовало
    /// вообще, а события HitFeedback колонны/ворот не имели ни одного
    /// подписчика — попадания визуально не отвечали ничем.
    ///
    /// Устройство — как ExplosionFxDirector: эмиттеры и текстуры строятся
    /// в рантайме (процедурные плейсхолдеры до поставки текстурных
    /// агентов), эмиссия только EmitParams, пул квадов вспышек —
    /// фиксированный массив, аллокаций в кадре нет. Источников света —
    /// НОЛЬ (правило §4 vfx-tech: вспышка — спрайт, не Light).
    ///
    /// Подключение: компонент на сцене боя; стрелков регистрирует
    /// интегратор (Register) — авторегистрация в Start покрывает
    /// расставленных в сцене; точки попаданий снарядный стек зовёт
    /// через I.PlayImpact (контракт — vfx-artist-2-report.md §5).
    /// </summary>
    public sealed class ShootingFxDirector : MonoBehaviour
    {
        public static ShootingFxDirector I { get; private set; }

        // ---------------------------------------------------------------
        // Профили вспышек по стволам (vfx-spec §2, конденсированная таблица)
        // ---------------------------------------------------------------
        private struct FlashProfile
        {
            public float Size;        // размер квада вспышки, м (0 = вспышки нет)
            public Color Core;        // цвет ядра/спрайта
            public float Brightness;  // множитель яркости (темп «Жала» — 0,7)
            public int Sparks;        // искр из FxImpactSpark
            public Color SparkColor;
            public int Smoke;         // дымков/пыли из FxImpactDust
            public Color SmokeColor;
            public float BackOffset;  // сдвиг вспышки назад от дула (выхлоп «Кометы»/«Пекла»)
        }

        private static readonly Color WarmCore = new Color(1f, 0.85f, 0.54f, 1f);   // #FFD98A
        private static readonly Color WarmSpark = new Color(1f, 0.72f, 0.30f, 1f);  // #FFB84D
        private static readonly Color ColdCore = new Color(0.75f, 0.91f, 1f, 1f);    // #BFE8FF
        private static readonly Color ColdSpark = new Color(0.48f, 0.88f, 1f, 1f);  // #7AE0FF
        private static readonly Color SmokeGrey = new Color(0.42f, 0.43f, 0.45f, 0.5f); // #6A6E72
        private static readonly Color DustPale = new Color(0.73f, 0.70f, 0.64f, 0.55f); // #B9B2A4

        private static FlashProfile ProfileFor(WeaponId id)
        {
            switch (id)
            {
                case WeaponId.Zhalo: // игла пламени, темп 10/с — яркость 0,7 против стробоскопа
                    return new FlashProfile { Size = 0.14f, Core = WarmCore, Brightness = 0.7f, Sparks = 1, SparkColor = WarmSpark, Smoke = 0, SmokeColor = SmokeGrey };
                case WeaponId.Grom: // самый широкий и дымный веер
                    return new FlashProfile { Size = 0.30f, Core = WarmCore, Brightness = 1f, Sparks = 4, SparkColor = WarmSpark, Smoke = 2, SmokeColor = SmokeGrey };
                case WeaponId.QuietTooth: // арбалет: вспышки НЕТ — пылевой штрих у плеч
                    return new FlashProfile { Size = 0f, Sparks = 0, Smoke = 1, SmokeColor = DustPale };
                case WeaponId.Fakel: // не вспышка, а искры запальника
                    return new FlashProfile { Size = 0f, Sparks = 2, SparkColor = WarmSpark, Smoke = 0 };
                case WeaponId.Iskra: // единственная холодная вспышка-разряд (кроме «Мороза»)
                    return new FlashProfile { Size = 0.18f, Core = ColdCore, Brightness = 1f, Sparks = 2, SparkColor = ColdSpark, Smoke = 0 };
                case WeaponId.Kometa: // выстрел читается выхлопом СЗАДИ трубы
                    return new FlashProfile { Size = 0.28f, Core = WarmCore, Brightness = 0.9f, Sparks = 2, SparkColor = WarmSpark, Smoke = 3, SmokeColor = SmokeGrey, BackOffset = 0.35f };
                case WeaponId.Polaris: // разряд вдоль шин, голубой
                    return new FlashProfile { Size = 0.24f, Core = ColdCore, Brightness = 1f, Sparks = 4, SparkColor = ColdSpark, Smoke = 0 };
                case WeaponId.Prygun: // «пых»: дым важнее пламени
                    return new FlashProfile { Size = 0.24f, Core = WarmCore, Brightness = 0.85f, Sparks = 1, SparkColor = WarmSpark, Smoke = 3, SmokeColor = SmokeGrey };
                case WeaponId.Moroz: // холодная вспышка по аналогии с «Искрой» (сверить с полной §2)
                    return new FlashProfile { Size = 0.16f, Core = ColdCore, Brightness = 0.9f, Sparks = 1, SparkColor = ColdSpark, Smoke = 1, SmokeColor = ColdCore };
                case WeaponId.Circular: // вспышки нет — металлические искры от диска
                    return new FlashProfile { Size = 0f, Sparks = 2, SparkColor = new Color(0.79f, 0.80f, 0.82f, 1f), Smoke = 0 };
                case WeaponId.Shveyka: // микро-вспышка-точка + хлопок пыли
                    return new FlashProfile { Size = 0.07f, Core = WarmCore, Brightness = 1f, Sparks = 0, Smoke = 1, SmokeColor = DustPale };
                case WeaponId.Stupa: // вспышка вверх + кольцо пыли у плиты (пыль даёт PlayImpact по земле у дула)
                    return new FlashProfile { Size = 0.22f, Core = WarmCore, Brightness = 0.9f, Sparks = 1, SparkColor = WarmSpark, Smoke = 2, SmokeColor = DustPale };
                case WeaponId.Igla: // вспышки нет: разгорание линзы — зона визуала ствола
                    return new FlashProfile { Size = 0f, Sparks = 0, Smoke = 0 };
                case WeaponId.Rust: // вспышки нет: пшик зелёного пара
                    return new FlashProfile { Size = 0f, Sparks = 0, Smoke = 1, SmokeColor = new Color(0.60f, 0.78f, 0.23f, 0.4f) };
                case WeaponId.Yakir: // вспышка линемёта + пыль вышибного заряда
                    return new FlashProfile { Size = 0.16f, Core = WarmCore, Brightness = 1f, Sparks = 1, SparkColor = WarmSpark, Smoke = 2, SmokeColor = DustPale };
                case WeaponId.Teneta: // тупой хлопок вышибного заряда + дым
                    return new FlashProfile { Size = 0.18f, Core = WarmCore, Brightness = 0.9f, Sparks = 1, SparkColor = WarmSpark, Smoke = 2, SmokeColor = SmokeGrey };
                case WeaponId.Peklo: // тяжёлый выброс назад-вбок + плотный дым
                    return new FlashProfile { Size = 0.26f, Core = WarmCore, Brightness = 1f, Sparks = 2, SparkColor = WarmSpark, Smoke = 3, SmokeColor = SmokeGrey, BackOffset = 0.2f };
                default: // пистолеты, револьверы, «Барьер», «Ключ» (основной ствол)
                    return new FlashProfile { Size = 0.20f, Core = WarmCore, Brightness = 1f, Sparks = 2, SparkColor = WarmSpark, Smoke = 1, SmokeColor = SmokeGrey };
            }
        }

        // ---------------------------------------------------------------
        // Вспышки: пул квадов
        // ---------------------------------------------------------------
        private const int FlashCap = 10;
        private const float FlashLife = 0.07f; // жизнь вспышки 0,05–0,09 с (vfx-spec §2)

        private struct FlashSlot
        {
            public MeshRenderer Renderer;
            public Material Mat;
            public float Age;
            public float BaseScale;
            public bool Active;
        }

        private readonly FlashSlot[] _flashes = new FlashSlot[FlashCap];
        private int _flashCursor;

        // ---------------------------------------------------------------
        // Эмиттеры попаданий/искр/дыма выстрела
        // ---------------------------------------------------------------
        private ParticleSystem _dust;   // alpha-blend: пыль, дымки, пар
        private ParticleSystem _spark;  // additive: искры

        private Mesh _quadMesh;
        private Texture2D _flashTex;
        private Texture2D _dotTex;
        private bool _built;

        private readonly Dictionary<WeaponController, Action> _shotHandlers
            = new Dictionary<WeaponController, Action>();
        private readonly Dictionary<WeaponController, Action> _subHandlers
            = new Dictionary<WeaponController, Action>();
        private readonly HashSet<RewardColumn> _attachedColumns = new HashSet<RewardColumn>();
        private readonly HashSet<GateDestruction> _attachedGates = new HashSet<GateDestruction>();

        private void Awake()
        {
            if (I != null && I != this) { Destroy(gameObject); return; }
            I = this;
            BuildResources();
            BuildEmitters();
            BuildFlashPool();
            _built = true;
        }

        private void Start()
        {
            // Авторегистрация расставленных в сцене стрелков и конструкций;
            // спавнящихся в рантайме интегратор регистрирует явно (Register/Attach*).
            var controllers = FindObjectsOfType<WeaponController>();
            for (int i = 0; i < controllers.Length; i++) Register(controllers[i]);
            var columns = FindObjectsOfType<RewardColumn>();
            for (int i = 0; i < columns.Length; i++) AttachColumn(columns[i]);
            var gates = FindObjectsOfType<GateDestruction>();
            for (int i = 0; i < gates.Length; i++) AttachGate(gates[i]);
        }

        private void OnDestroy()
        {
            if (I == this) I = null;
            foreach (var kv in _shotHandlers)
                if (kv.Key != null) kv.Key.OnShotFired -= kv.Value;
            foreach (var kv in _subHandlers)
                if (kv.Key != null) kv.Key.OnSubBarrelFired -= kv.Value;
            _shotHandlers.Clear();
            _subHandlers.Clear();
            for (int i = 0; i < FlashCap; i++)
                if (_flashes[i].Mat != null) Destroy(_flashes[i].Mat);
            DestroyMaterialOf(_dust);
            DestroyMaterialOf(_spark);
            if (_quadMesh != null) Destroy(_quadMesh);
            if (_flashTex != null) Destroy(_flashTex);
            if (_dotTex != null) Destroy(_dotTex);
        }

        private void Update()
        {
            // Таймеры вспышек — одним Update по фиксированному массиву (паттерн директора взрывов).
            for (int i = 0; i < FlashCap; i++)
            {
                if (!_flashes[i].Active) continue;
                _flashes[i].Age += Time.deltaTime;
                float k = _flashes[i].Age / FlashLife;
                if (k >= 1f)
                {
                    _flashes[i].Active = false;
                    if (_flashes[i].Renderer != null) _flashes[i].Renderer.enabled = false;
                    continue;
                }
                // Спад: масштаб чуть растёт, альфа уходит в ноль к концу жизни.
                _flashes[i].Renderer.transform.localScale =
                    Vector3.one * (_flashes[i].BaseScale * (1f + 0.3f * k));
                _flashes[i].Mat.SetColor("_BaseColor",
                    WithAlpha(_flashes[i].Mat.GetColor("_BaseColor"), 1f - k));
            }
        }

        private static Color WithAlpha(Color c, float a) { c.a = a; return c; }

        // ---------------------------------------------------------------
        // Регистрация стрелков и конструкций (контракт интегратора)
        // ---------------------------------------------------------------
        public void Register(WeaponController controller)
        {
            if (controller == null || _shotHandlers.ContainsKey(controller)) return;
            Action shot = () => OnShot(controller, false);
            Action sub = () => OnShot(controller, true);
            _shotHandlers[controller] = shot;
            _subHandlers[controller] = sub;
            controller.OnShotFired += shot;
            controller.OnSubBarrelFired += sub;
        }

        public void Unregister(WeaponController controller)
        {
            if (controller == null) return;
            if (_shotHandlers.TryGetValue(controller, out Action shot))
            {
                controller.OnShotFired -= shot;
                _shotHandlers.Remove(controller);
            }
            if (_subHandlers.TryGetValue(controller, out Action sub))
            {
                controller.OnSubBarrelFired -= sub;
                _subHandlers.Remove(controller);
            }
        }

        public void AttachColumn(RewardColumn column)
        {
            if (column == null || !_attachedColumns.Add(column)) return;
            column.HitFeedback += (point, stage) => PlayImpact(point, Vector3.up, ImpactSurface.Stone);
        }

        public void AttachGate(GateDestruction gate)
        {
            if (gate == null || !_attachedGates.Add(gate)) return;
            gate.HitFeedback += (point, stage) => PlayImpact(point, Vector3.up, ImpactSurface.Metal);
        }

        // ---------------------------------------------------------------
        // Выстрел → вспышка + искры/дым профиля ствола
        // ---------------------------------------------------------------
        private void OnShot(WeaponController controller, bool subBarrel)
        {
            if (!_built || controller == null) return;
            WeaponData data = controller.CurrentWeapon;
            if (data == null) return;

            Transform muzzle = subBarrel && controller.Muzzle2 != null
                ? controller.Muzzle2 : controller.Muzzle;
            Vector3 origin = muzzle != null ? muzzle.position : controller.MuzzlePosition;
            Vector3 forward = muzzle != null ? muzzle.forward
                : (controller.Muzzle != null ? controller.Muzzle.forward : controller.transform.forward);

            FlashProfile p = subBarrel
                ? new FlashProfile { Size = 0.30f, Core = WarmCore, Brightness = 1f, Sparks = 4, SparkColor = WarmSpark, Smoke = 2, SmokeColor = SmokeGrey } // подствольник «Ключа» — класс дробовика, ниже/шире даёт позиция Muzzle2
                : ProfileFor(data.Id);

            Vector3 flashPos = origin + forward * 0.05f - forward * p.BackOffset;
            if (p.Size > 0f) ShowFlash(flashPos, forward, p);
            if (p.Sparks > 0) EmitSparks(origin, forward, p.Sparks, p.SparkColor, 2.2f, 0.45f);
            if (p.Smoke > 0) EmitDust(origin, forward, p.Smoke, p.SmokeColor, 0.5f, 0.30f, 0.7f);
            if (data.Id == WeaponId.Stupa)
                PlayImpact(origin + Vector3.down * 0f, Vector3.up, ImpactSurface.Ground); // кольцо пыли у плиты — по земле под дулом
        }

        private void ShowFlash(Vector3 pos, Vector3 forward, FlashProfile p)
        {
            int idx = _flashCursor;
            _flashCursor = (_flashCursor + 1) % FlashCap;
            var slot = _flashes[idx];
            if (slot.Renderer == null) return;
            slot.Renderer.transform.position = pos;
            slot.Renderer.transform.rotation =
                Quaternion.LookRotation(forward) * Quaternion.Euler(0f, 0f, UnityEngine.Random.Range(0f, 360f));
            float s = p.Size * UnityEngine.Random.Range(0.9f, 1.15f);
            slot.Renderer.transform.localScale = new Vector3(s, s, s);
            Color c = p.Core * p.Brightness;
            c.a = 1f;
            slot.Mat.SetColor("_BaseColor", c);
            slot.Renderer.enabled = true;
            slot.Age = 0f;
            slot.BaseScale = s;
            slot.Active = true;
            _flashes[idx] = slot;
        }

        // ---------------------------------------------------------------
        // Попадания: пыль/искры по материалу поверхности
        // ---------------------------------------------------------------
        /// <summary>Точка попадания снаряда/удара: профиль по поверхности.
        /// Вызывает снарядный стек в точке контакта (контракт §5 отчёта) и
        /// подписки HitFeedback колонны/ворот внутри этого компонента.</summary>
        public void PlayImpact(Vector3 point, Vector3 normal, ImpactSurface surface)
        {
            if (!_built) return;
            Vector3 n = normal.sqrMagnitude > 0.001f ? normal.normalized : Vector3.up;
            switch (surface)
            {
                case ImpactSurface.Stone:
                    EmitDust(point, n, 5, DustPale, 0.8f, 0.22f, 0.55f);
                    EmitSparks(point, n, 2, new Color(0.80f, 0.79f, 0.75f, 1f), 1.4f, 0.3f);
                    break;
                case ImpactSurface.Metal:
                    EmitSparks(point, n, 5, WarmSpark, 2.6f, 0.4f);
                    EmitDust(point, n, 2, SmokeGrey, 0.5f, 0.18f, 0.45f);
                    break;
                case ImpactSurface.Flesh:
                    // Приглушённый тёмный пuff: восковая кожа + тёмная одежда зомби,
                    // без «аркадной» крови — читаемость попадания, не gore-акцент.
                    EmitDust(point, n, 3, new Color(0.36f, 0.29f, 0.24f, 0.5f), 0.6f, 0.16f, 0.4f);
                    break;
                case ImpactSurface.Ground:
                    EmitDust(point, n, 6, DustPale, 0.7f, 0.28f, 0.7f);
                    break;
                case ImpactSurface.Wood:
                    EmitDust(point, n, 4, new Color(0.62f, 0.50f, 0.36f, 0.55f), 0.7f, 0.2f, 0.5f);
                    EmitSparks(point, n, 2, new Color(0.72f, 0.60f, 0.42f, 1f), 1.2f, 0.3f);
                    break;
            }
        }

        private void EmitDust(Vector3 pos, Vector3 dir, int count, Color color, float speed, float size, float life)
        {
            if (_dust == null) return;
            for (int i = 0; i < count; i++)
            {
                Vector3 v = (dir + UnityEngine.Random.insideUnitSphere * 0.7f).normalized
                    * speed * UnityEngine.Random.Range(0.6f, 1.3f);
                var ep = new ParticleSystem.EmitParams
                {
                    position = pos,
                    velocity = v,
                    startLifetime = life * UnityEngine.Random.Range(0.8f, 1.3f),
                    startSize = size * UnityEngine.Random.Range(0.8f, 1.4f),
                    startColor = color,
                    angularVelocity = UnityEngine.Random.Range(-90f, 90f)
                };
                _dust.Emit(ep, 1);
            }
        }

        private void EmitSparks(Vector3 pos, Vector3 dir, int count, Color color, float speed, float life)
        {
            if (_spark == null) return;
            for (int i = 0; i < count; i++)
            {
                Vector3 v = (dir + UnityEngine.Random.insideUnitSphere * 0.9f).normalized
                    * speed * UnityEngine.Random.Range(0.6f, 1.4f);
                var ep = new ParticleSystem.EmitParams
                {
                    position = pos,
                    velocity = v,
                    startLifetime = life * UnityEngine.Random.Range(0.7f, 1.3f),
                    startSize = UnityEngine.Random.Range(0.015f, 0.035f),
                    startColor = color
                };
                _spark.Emit(ep, 1);
            }
        }

        // ---------------------------------------------------------------
        // Сборка ресурсов (паттерн ExplosionFxDirector: всё в рантайме)
        // ---------------------------------------------------------------
        private void BuildResources()
        {
            // Квад в плоскости XY, лицо +Z.
            _quadMesh = new Mesh { name = "ShootingFxQuad" };
            _quadMesh.vertices = new[]
            {
                new Vector3(-0.5f, -0.5f, 0f), new Vector3(0.5f, -0.5f, 0f),
                new Vector3(0.5f, 0.5f, 0f), new Vector3(-0.5f, 0.5f, 0f)
            };
            _quadMesh.uv = new[]
            {
                new Vector2(0f, 0f), new Vector2(1f, 0f),
                new Vector2(1f, 1f), new Vector2(0f, 1f)
            };
            _quadMesh.triangles = new[] { 0, 2, 1, 0, 3, 2 };
            _quadMesh.RecalculateNormals();

            _flashTex = MakeFlashTexture();
            _dotTex = MakeDotTexture();
        }

        /// <summary>Процедурная «звезда» вспышки: тёплое ядро + 4 луча.
        /// Плейсхолдер до атласа текстурных агентов (vfx-tech §8).</summary>
        private static Texture2D MakeFlashTexture()
        {
            const int N = 128;
            var tex = new Texture2D(N, N, TextureFormat.RGBA32, false) { name = "MuzzleFlashStar" };
            var px = new Color[N * N];
            for (int y = 0; y < N; y++)
            {
                for (int x = 0; x < N; x++)
                {
                    float u = (x / (float)(N - 1)) * 2f - 1f;
                    float v = (y / (float)(N - 1)) * 2f - 1f;
                    float r = Mathf.Sqrt(u * u + v * v);
                    float core = Mathf.Clamp01(1f - r * 1.6f);
                    float spikes = Mathf.Pow(Mathf.Max(Mathf.Abs(u), Mathf.Abs(v)) < 0.16f ? 1f : 0f, 1f)
                        * Mathf.Clamp01(1f - r);
                    float a = Mathf.Clamp01(core * core * 1.4f + spikes * 0.8f * (1f - r));
                    px[y * N + x] = new Color(1f, 1f, 1f, a);
                }
            }
            tex.SetPixels(px);
            tex.Apply();
            return tex;
        }

        private static Texture2D MakeDotTexture()
        {
            const int N = 64;
            var tex = new Texture2D(N, N, TextureFormat.RGBA32, false) { name = "FxSoftDot" };
            var px = new Color[N * N];
            for (int y = 0; y < N; y++)
            {
                for (int x = 0; x < N; x++)
                {
                    float u = (x / (float)(N - 1)) * 2f - 1f;
                    float v = (y / (float)(N - 1)) * 2f - 1f;
                    float r = Mathf.Sqrt(u * u + v * v);
                    float a = Mathf.Clamp01(1f - r);
                    a *= a;
                    px[y * N + x] = new Color(1f, 1f, 1f, a);
                }
            }
            tex.SetPixels(px);
            tex.Apply();
            return tex;
        }

        private void BuildEmitters()
        {
            _dust = CreateEmitter("FxImpactDust", 600, additive: false, gravity: 0.25f);
            _spark = CreateEmitter("FxImpactSpark", 400, additive: true, gravity: 0.9f);
        }

        private ParticleSystem CreateEmitter(string emitterName, int maxParticles, bool additive, float gravity)
        {
            var go = new GameObject(emitterName);
            go.transform.SetParent(transform, false);
            var ps = go.AddComponent<ParticleSystem>();

            var main = ps.main;
            main.duration = 5f;
            main.loop = true;
            main.playOnAwake = false;
            main.startLifetime = 1f;
            main.startSpeed = 0f;
            main.startSize = 1f;
            main.maxParticles = maxParticles;
            main.simulationSpace = ParticleSystemSimulationSpace.World;
            main.gravityModifier = gravity;

            var emission = ps.emission;
            emission.enabled = true;
            emission.rateOverTime = 0f;

            var shape = ps.shape;
            shape.enabled = true;
            shape.shapeType = ParticleSystemShapeType.Sphere;
            shape.radius = 0.05f;

            var lights = ps.lights;     // Lights module ВЫКЛ — света в эффектах нет
            lights.enabled = false;
            var trails = ps.trails;
            trails.enabled = false;
            var collision = ps.collision;
            collision.enabled = false;

            var rot = ps.rotationOverLifetime;
            rot.enabled = true;
            rot.z = new ParticleSystem.MinMaxCurve(1f);

            var col = ps.colorOverLifetime;
            col.enabled = true;
            var grad = new Gradient();
            grad.SetKeys(
                new[] { new GradientColorKey(Color.white, 0f), new GradientColorKey(Color.white, 1f) },
                new[] { new GradientAlphaKey(1f, 0f), new GradientAlphaKey(0f, 1f) });
            col.color = grad;

            var size = ps.sizeOverLifetime;
            size.enabled = true;
            size.size = new ParticleSystem.MinMaxCurve(1f,
                AnimationCurve.Linear(0f, 0.7f, 1f, 1.6f));

            Shader shader = Shader.Find("Universal Render Pipeline/Particles/Unlit");
            if (shader == null) shader = Shader.Find("Particles/Standard Unlit");
            var mat = new Material(shader) { name = emitterName + "Mat" };
            if (mat.HasProperty("_BaseMap")) mat.SetTexture("_BaseMap", _dotTex);
            if (mat.HasProperty("_MainTex")) mat.SetTexture("_MainTex", _dotTex);
            if (additive && mat.HasProperty("_Surface")) mat.SetFloat("_Surface", 0f);
            if (additive && mat.HasProperty("_Blend")) mat.SetFloat("_Blend", 1f); // additive у URP Particles/Unlit

            var renderer = go.GetComponent<ParticleSystemRenderer>();
            renderer.renderMode = ParticleSystemRenderMode.Billboard;
            renderer.sharedMaterial = mat;
            renderer.shadowCastingMode = ShadowCastingMode.Off;
            renderer.receiveShadows = false;
            renderer.lightProbeUsage = LightProbeUsage.Off;
            return ps;
        }

        private void BuildFlashPool()
        {
            Shader shader = Shader.Find("Universal Render Pipeline/Unlit");
            if (shader == null) shader = Shader.Find("Unlit/Transparent");
            for (int i = 0; i < FlashCap; i++)
            {
                var go = new GameObject("MuzzleFlash_" + i);
                go.transform.SetParent(transform, false);
                var mf = go.AddComponent<MeshFilter>();
                mf.sharedMesh = _quadMesh;
                var mat = new Material(shader) { name = "MuzzleFlashMat_" + i };
                if (mat.HasProperty("_BaseMap")) mat.SetTexture("_BaseMap", _flashTex);
                if (mat.HasProperty("_MainTex")) mat.SetTexture("_MainTex", _flashTex);
                if (mat.HasProperty("_Surface")) mat.SetFloat("_Surface", 1f); // transparent
                mat.renderQueue = 3100;
                var mr = go.AddComponent<MeshRenderer>();
                mr.sharedMaterial = mat;
                mr.shadowCastingMode = ShadowCastingMode.Off;
                mr.receiveShadows = false;
                mr.lightProbeUsage = LightProbeUsage.Off;
                mr.enabled = false;
                _flashes[i] = new FlashSlot { Renderer = mr, Mat = mat, Active = false, Age = 0f };
            }
        }

        private static void DestroyMaterialOf(ParticleSystem ps)
        {
            if (ps == null) return;
            var r = ps.GetComponent<ParticleSystemRenderer>();
            if (r != null && r.sharedMaterial != null) Destroy(r.sharedMaterial);
        }
    }
}
