using LastFrontier.Bosses;
using LastFrontier.Combat;
using LastFrontier.Weapons;
using UnityEngine;
using UnityEngine.Rendering;

namespace LastFrontier.VFX
{
    /// <summary>
    /// Директор рантайм-VFX взрывов (v3-vfx-tech §2): единственная точка входа.
    /// Подписан на все три события взрывов проекта:
    ///  • E1 CombatEvents.Explosion        (Action&lt;Vector3,int&gt;, боевой стек Combat)
    ///  • E2 ExplosionUtility.Exploded     (Action&lt;Vector3,WeaponId&gt;, канонический стек Weapons)
    ///  • E3 BossEvents.CanisterExploded   (Action&lt;Vector3&gt;, канистра босса Комбата)
    /// На входе int нормализуется в WeaponId (приём AudioDirector.BoomSoundId);
    /// неизвестный Id → Generic-профиль. Вспышка ставится в ТОМ ЖЕ кадре, что и
    /// событие, — визуал не отстаёт от урона по площади (урон уже работает).
    ///
    /// Состав взрыва по профилю (§3): вспышка-билборд + аддитивный блик по земле
    /// (БЕЗ единого Light — §4), кольцо ударной волны до MaxRadius профиля,
    /// три общих эмиттера частиц (FxSmoke/FxFire/FxDebris — паттерн DebrisPool/
    /// GateDestruction: один ParticleSystem + EmitParams), декаль гари.
    ///
    /// Система полностью автономна: пулы преаллочены в Awake из примитивов,
    /// созданных кодом (квады из Mesh, материалы из Shader.Find URP Unlit,
    /// процедурные текстуры). Ни одного сценового объекта и ни одного ассета
    /// не требуется; Instantiate в рантайме нет. Активные вспышки/кольца ведём
    /// фиксированными массивами, обновляем одним Update, без корутин.
    ///
    /// Бюджеты (§7): maxParticles эмиттеров 320+220+220 = 760 (жёсткий кап);
    /// пулы вспышек/колец 4 prewarm / 6 cap; декалей — 24 (ScorchDecalPool).
    /// Приоритет P0 («Пекло») держит резерв по 1 слоту в пулах вспышек/колец.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class ExplosionFxDirector : MonoBehaviour
    {
        [Tooltip("Библиотека профилей (необязательно): пусто = встроенные дефолты §6 в коде.")]
        public ExplosionFxLibrary Library;

        [Tooltip("Масштаб деградации от системы производительности: count дыма и жизнь декалей. Вспышка/кольцо/гарь не отключаются никогда.")]
        [Range(0.35f, 1f)]
        public float QualityScale = 1f;

        // --- Пулы вспышек/колец (v3-vfx-tech §2.3: prewarm 4 / cap 6;
        //     здесь все cap-объекты преаллочены в Awake, активны не более cap) ---
        private const int FlashCap = 6;
        private const int RingCap = 6;

        // --- Капы частиц (§7.1: суммарно ≤ 760 — жёсткий кап) ---
        private const int SmokeMaxParticles = 320;
        private const int FireMaxParticles = 220;
        private const int DebrisMaxParticles = 220;

        private const float FlashFadeTime = 0.13f;  // затухание вспышки после роста/удержания (итог у дефолта: 0.03+0+0.13 = 0.16 с, §3)
        private const float GlintLife = 0.10f;      // аддитивный блик по земле (§3/§4), минимум; у «Пекла» — до конца удержания шара
        private const float RingStartRadius = 0.3f; // кольцо растёт от 0.3 м (§3)
        private const float RingAlpha = 0.45f;
        private static readonly Color RingColor = new Color(0.29f, 0.302f, 0.314f, 1f); // #4A4D50

        // ---------------------------------------------------------------
        // Фиксированные массивы активных объектов (без корутин, без Instantiate)
        // ---------------------------------------------------------------

        private struct FlashSlot
        {
            public GameObject Root;
            public MeshRenderer Billboard;
            public MeshRenderer Glint;
            public Material BillboardMat;
            public Material GlintMat;
            public bool Active;
            public bool IsP0;
            public float Age;
            public float Radius;
            public float GrowTime;   // рост вспышки из профиля («Пекло» 0.12 с)
            public float HoldTime;   // удержание на полном размере («Пекло» 0.10 с)
            public float Life;       // GrowTime + HoldTime + FlashFadeTime
            public float GlintLife;  // блик живёт не короче роста+удержания
        }

        private struct RingSlot
        {
            public GameObject Root;
            public MeshRenderer Renderer;
            public Material Mat;
            public bool Active;
            public bool IsP0;
            public float Age;
            public float GrowTime;
            public float TargetRadius;
            public bool Thick;
        }

        private readonly FlashSlot[] _flashes = new FlashSlot[FlashCap];
        private readonly RingSlot[] _rings = new RingSlot[RingCap];

        private ParticleSystem _smoke;
        private ParticleSystem _fire;
        private ParticleSystem _debris;
        private ScorchDecalPool _scorch;

        private Mesh _billboardQuad;
        private Mesh _groundQuad;
        private Mesh _ringMesh;
        private Mesh _ringMeshThick;
        private Texture2D _flashTex;
        private Texture2D _ringTex;
        private Texture2D _smokeTex;
        private Texture2D _fireTex;
        private Texture2D _debrisTex;
        private Camera _camera;
        private bool _built;

        // Разрешённые профили: дефолты §6, поверх — ассет библиотеки (если задан).
        private readonly ExplosionFxProfile[] _byWeapon = new ExplosionFxProfile[32];
        private ExplosionFxProfile _canisterProfile;
        private ExplosionFxProfile _genericProfile;

        // ---------------------------------------------------------------
        // Жизненный цикл
        // ---------------------------------------------------------------

        private void Awake()
        {
            BuildProfiles();
            BuildResources();
            BuildEmitters();
            BuildFlashPool();
            BuildRingPool();

            var scorchGo = new GameObject("ScorchDecals");
            scorchGo.transform.SetParent(transform, false);
            _scorch = scorchGo.AddComponent<ScorchDecalPool>();
            _scorch.Initialize();

            _camera = Camera.main;
            _built = true;
        }

        private void OnEnable()
        {
            CombatEvents.Explosion += OnCombatExplosion;
            ExplosionUtility.Exploded += OnUtilityExplosion;
            BossEvents.CanisterExploded += OnCanisterExploded;
        }

        private void OnDisable()
        {
            CombatEvents.Explosion -= OnCombatExplosion;
            ExplosionUtility.Exploded -= OnUtilityExplosion;
            BossEvents.CanisterExploded -= OnCanisterExploded;
        }

        private void OnDestroy()
        {
            for (int i = 0; i < FlashCap; i++)
            {
                if (_flashes[i].BillboardMat != null) Destroy(_flashes[i].BillboardMat);
                if (_flashes[i].GlintMat != null) Destroy(_flashes[i].GlintMat);
            }
            for (int i = 0; i < RingCap; i++)
                if (_rings[i].Mat != null) Destroy(_rings[i].Mat);
            DestroyMaterialOf(_smoke);
            DestroyMaterialOf(_fire);
            DestroyMaterialOf(_debris);
            if (_billboardQuad != null) Destroy(_billboardQuad);
            if (_groundQuad != null) Destroy(_groundQuad);
            if (_ringMesh != null) Destroy(_ringMesh);
            if (_ringMeshThick != null) Destroy(_ringMeshThick);
            if (_flashTex != null) Destroy(_flashTex);
            if (_ringTex != null) Destroy(_ringTex);
            if (_smokeTex != null) Destroy(_smokeTex);
            if (_fireTex != null) Destroy(_fireTex);
            if (_debrisTex != null) Destroy(_debrisTex);
        }

        private static void DestroyMaterialOf(ParticleSystem ps)
        {
            if (ps == null) return;
            var r = ps.GetComponent<ParticleSystemRenderer>();
            if (r != null && r.sharedMaterial != null) Destroy(r.sharedMaterial);
        }

        // ---------------------------------------------------------------
        // Подписки: нормализация входов (приём AudioDirector.BoomSoundId)
        // ---------------------------------------------------------------

        private void OnCombatExplosion(Vector3 pos, int weaponId) => PlayExplosion(pos, NormalizeId(weaponId));
        private void OnUtilityExplosion(Vector3 pos, WeaponId id) => PlayExplosion(pos, id);

        private void OnCanisterExploded(Vector3 pos)
        {
            if (!_built) return;
            PlayProfile(pos, _canisterProfile != null ? _canisterProfile : _genericProfile);
        }

        /// <summary>int → WeaponId: валидные значения enum проходят, остальное — None (→ Generic).</summary>
        private static WeaponId NormalizeId(int weaponId)
        {
            return System.Enum.IsDefined(typeof(WeaponId), weaponId) ? (WeaponId)weaponId : WeaponId.None;
        }

        private void PlayExplosion(Vector3 pos, WeaponId id)
        {
            if (!_built) return;
            PlayProfile(pos, ResolveProfile(id));
        }

        private ExplosionFxProfile ResolveProfile(WeaponId id)
        {
            int idx = (int)id;
            if (idx >= 0 && idx < _byWeapon.Length && _byWeapon[idx] != null) return _byWeapon[idx];
            return _genericProfile;
        }

        // ---------------------------------------------------------------
        // Состав взрыва (таймлайн §3: всё стартует в кадре события)
        // ---------------------------------------------------------------

        private void PlayProfile(Vector3 pos, ExplosionFxProfile p)
        {
            if (p == null) return;
            bool p0 = p.Priority == FxPriority.P0;

            SpawnFlash(pos, p, p0);
            SpawnRing(pos, p, p0);
            EmitFire(pos, p);
            EmitDebris(pos, p);
            EmitSmoke(pos, p);

            // Жизнь гари масштабируется QualityScale (2.0 → 1.2 → 0.8 с, §7.3);
            // сам факт пятна не отключается никогда.
            float scorchLife = p.ScorchLifetime * Mathf.Max(QualityScale, 0.4f);
            _scorch.Spawn(pos, p.ScorchDiameter, scorchLife);

            // hook: camera trauma — микро-импульс тряски на крупных взрывах
            // подключает владелец камеры отдельно (§3), две системы тряски не плодим.
        }

        /// <summary>
        /// Публичный API шлейфа ракеты «Кометы» (концепт §7.1, техпроект §8):
        /// программист снарядов дёргает раз в кадр полёта — одна эмиссия FxSmoke,
        /// дешевле отдельного трейла. Одна строка на стороне вызывающего.
        /// </summary>
        public void EmitSmokeTrail(Vector3 pos)
        {
            if (!_built || _smoke == null) return;
            var ep = new ParticleSystem.EmitParams
            {
                position = pos,
                velocity = new Vector3(Random.Range(-0.15f, 0.15f), 0.35f, Random.Range(-0.15f, 0.15f)),
                startLifetime = 0.5f,
                startSize = Random.Range(0.28f, 0.42f),
                startColor = new Color(0.337f, 0.353f, 0.369f, 0.35f), // #565A5E, alpha 0.35
                startRotation3D = new Vector3(0f, 0f, Random.Range(0f, Mathf.PI * 2f)),
                angularVelocity = Random.Range(-30f, 30f)
            };
            _smoke.Emit(ep, 1);
        }

        // ---------------------------------------------------------------
        // Вспышка: билборд + аддитивный блик по земле. Света НЕТ (§4).
        // ---------------------------------------------------------------

        private void SpawnFlash(Vector3 pos, ExplosionFxProfile p, bool p0)
        {
            float radius = p.FlashRadius;
            int idx = TakeSlot(FlashActiveFlags(), FlashP0Flags(), p0);
            if (idx < 0) return; // пул исчерпан и резерв не наш — взрыв без вспышки лучше просадки кадра
            _flashes[idx].Active = true;
            _flashes[idx].IsP0 = p0;
            _flashes[idx].Age = 0f;
            _flashes[idx].Radius = Mathf.Max(0.1f, radius);
            _flashes[idx].GrowTime = Mathf.Max(0.01f, p.FlashGrowTime);
            _flashes[idx].HoldTime = Mathf.Max(0f, p.FlashHoldTime);
            _flashes[idx].Life = _flashes[idx].GrowTime + _flashes[idx].HoldTime + FlashFadeTime;
            _flashes[idx].GlintLife = Mathf.Max(GlintLife, _flashes[idx].GrowTime + _flashes[idx].HoldTime);

            var tr = _flashes[idx].Root.transform;
            tr.position = pos + new Vector3(0f, _flashes[idx].Radius * 0.35f, 0f);
            // Блик — плашмя на земле (+0.015 над ней), root при этом поднят к центру билборда.
            _flashes[idx].Glint.transform.localPosition =
                new Vector3(0f, -_flashes[idx].Radius * 0.35f + 0.015f, 0f);
            _flashes[idx].Root.SetActive(true);
            ApplyFlashVisual(idx);
        }

        private void ApplyFlashVisual(int idx)
        {
            float age = _flashes[idx].Age;
            float radius = _flashes[idx].Radius;
            float growTime = _flashes[idx].GrowTime;
            float fullAt = growTime + _flashes[idx].HoldTime; // момент конца удержания
            float grow = Mathf.Clamp01(age / growTime);
            float d = radius * 2f * grow;

            var btr = _flashes[idx].Billboard.transform;
            btr.localScale = new Vector3(d, d, 1f);
            // Белый центр только первые 0.05 с (правило спеки §3), дальше — тёплый #FFB84D.
            float heat = age <= 0.05f ? 1f : Mathf.Clamp01(1f - (age - 0.05f) / 0.06f);
            Color tint = Color.Lerp(new Color(1f, 0.72f, 0.30f, 1f), Color.white, heat);
            // Альфа: 1 на росте и удержании (шар «Пекла» держит объём), затем fade за FlashFadeTime.
            tint.a = age <= fullAt ? 1f : Mathf.Clamp01(1f - (age - fullAt) / FlashFadeTime);
            SetMaterialColor(_flashes[idx].BillboardMat, tint);

            var gtr = _flashes[idx].Glint.transform;
            float gd = radius * 3.2f * grow;
            gtr.localScale = new Vector3(gd, 1f, gd);
            Color glint = tint;
            float glintLife = _flashes[idx].GlintLife;
            glint.a = Mathf.Clamp01(1f - age / glintLife) * 0.55f;
            SetMaterialColor(_flashes[idx].GlintMat, glint);
            _flashes[idx].Glint.gameObject.SetActive(age < glintLife);
        }

        // ---------------------------------------------------------------
        // Кольцо ударной волны: рост 0.3 м → MaxRadius профиля, alpha 0.45 → 0.
        // Кольцо честно показывает игроку радиус урона (§3/§5.3).
        // ---------------------------------------------------------------

        private void SpawnRing(Vector3 pos, ExplosionFxProfile p, bool p0)
        {
            int idx = TakeSlot(RingActiveFlags(), RingP0Flags(), p0);
            if (idx < 0) return;
            _rings[idx].Active = true;
            _rings[idx].IsP0 = p0;
            _rings[idx].Age = 0f;
            _rings[idx].GrowTime = Mathf.Max(0.05f, p.RingTime);
            _rings[idx].TargetRadius = Mathf.Max(0.3f, p.RingRadius);
            _rings[idx].Thick = p.ThickRing;

            var mf = _rings[idx].Root.GetComponent<MeshFilter>();
            mf.sharedMesh = p.ThickRing ? _ringMeshThick : _ringMesh;
            _rings[idx].Root.transform.position = pos + new Vector3(0f, 0.03f, 0f);
            _rings[idx].Root.SetActive(true);
            ApplyRingVisual(idx);
        }

        private void ApplyRingVisual(int idx)
        {
            float t = Mathf.Clamp01(_rings[idx].Age / _rings[idx].GrowTime);
            float ease = 1f - (1f - t) * (1f - t); // ease-out: быстрый старт, мягкий финиш
            float r = Mathf.Lerp(RingStartRadius, _rings[idx].TargetRadius, ease);
            _rings[idx].Root.transform.localScale = new Vector3(r * 2f, 1f, r * 2f);
            Color c = RingColor;
            c.a = RingAlpha * (1f - t);
            SetMaterialColor(_rings[idx].Mat, c);
        }

        // ---------------------------------------------------------------
        // Общие слоты вспышек/колец с резервом P0 (§7.4)
        // ---------------------------------------------------------------

        // Флаги читаются из живых массивов каждый вызов — аллокаций нет,
        // массивы bool ниже переиспользуются.
        private readonly bool[] _flagActive = new bool[FlashCap];
        private readonly bool[] _flagP0 = new bool[FlashCap];

        private bool[] FlashActiveFlags()
        {
            for (int i = 0; i < FlashCap; i++) _flagActive[i] = _flashes[i].Active;
            return _flagActive;
        }

        private bool[] FlashP0Flags()
        {
            for (int i = 0; i < FlashCap; i++) _flagP0[i] = _flashes[i].IsP0;
            return _flagP0;
        }

        private bool[] RingActiveFlags()
        {
            for (int i = 0; i < RingCap; i++) _flagActive[i] = _rings[i].Active;
            return _flagActive;
        }

        private bool[] RingP0Flags()
        {
            for (int i = 0; i < RingCap; i++) _flagP0[i] = _rings[i].IsP0;
            return _flagP0;
        }

        /// <summary>
        /// Взять слот пула (cap общий = длина массивов): свободный — сразу;
        /// P1 не трогает последний свободный слот (резерв P0);
        /// P0 при исчерпании вытесняет самый старый активный P1-слот.
        /// Возвращает -1, если слот недоступен (отказ молча, §7.4).
        /// </summary>
        private static int TakeSlot(bool[] active, bool[] isP0, bool wantP0)
        {
            int cap = active.Length;
            int freeCount = 0;
            int firstFree = -1;
            for (int i = 0; i < cap; i++)
            {
                if (!active[i])
                {
                    freeCount++;
                    if (firstFree < 0) firstFree = i;
                }
            }
            if (firstFree >= 0)
            {
                if (!wantP0 && freeCount <= 1) return -1; // последний слот — резерв «Пекла»
                return firstFree;
            }
            if (wantP0)
            {
                // Вытесняем P1-слот (первый попавшийся активный не-P0).
                for (int i = 0; i < cap; i++)
                    if (active[i] && !isP0[i]) return i;
            }
            return -1;
        }

        // ---------------------------------------------------------------
        // Частицы: три общих эмиттера, EmitParams на частицу (паттерн DebrisPool)
        // ---------------------------------------------------------------

        private void EmitFire(Vector3 pos, ExplosionFxProfile p)
        {
            if (_fire == null || p.FireCount <= 0) return;
            for (int i = 0; i < p.FireCount; i++)
            {
                float ang = Random.Range(0f, Mathf.PI * 2f);
                float speed = Random.Range(1.8f, 5.2f);
                var ep = new ParticleSystem.EmitParams
                {
                    position = pos + new Vector3(0f, 0.25f, 0f),
                    velocity = new Vector3(Mathf.Cos(ang) * speed, Random.Range(1.0f, 3.2f), Mathf.Sin(ang) * speed),
                    startLifetime = p.FireLifetime * Random.Range(0.6f, 1.1f),
                    startSize = Random.Range(0.10f, 0.30f) * (0.6f + p.FlashRadius * 0.4f),
                    startColor = p.FireColor
                };
                _fire.Emit(ep, 1);
            }
        }

        private void EmitDebris(Vector3 pos, ExplosionFxProfile p)
        {
            if (_debris == null || p.DebrisCount <= 0) return;
            for (int i = 0; i < p.DebrisCount; i++)
            {
                Vector3 vel;
                if (p.DebrisFountainUp)
                {
                    // «Ступа»: конус строго вверх (§6).
                    vel = new Vector3(Random.Range(-0.7f, 0.7f), Random.Range(4.5f, 7.5f), Random.Range(-0.7f, 0.7f));
                }
                else
                {
                    float ang = Random.Range(0f, Mathf.PI * 2f);
                    float speed = Random.Range(1.2f, 3.6f);
                    vel = new Vector3(Mathf.Cos(ang) * speed, Random.Range(1.5f, 4.0f), Mathf.Sin(ang) * speed);
                }
                var ep = new ParticleSystem.EmitParams
                {
                    position = pos + new Vector3(0f, 0.15f, 0f),
                    velocity = vel,
                    startLifetime = Random.Range(0.45f, 0.85f),
                    startSize = Random.Range(0.08f, 0.22f),
                    startColor = p.DebrisColor,
                    startRotation3D = new Vector3(0f, 0f, Random.Range(0f, Mathf.PI * 2f)),
                    angularVelocity = Random.Range(-260f, 260f) // кувырок осколка, а не полёт «монеты» лицом к камере
                };
                _debris.Emit(ep, 1);
            }
        }

        private void EmitSmoke(Vector3 pos, ExplosionFxProfile p)
        {
            if (_smoke == null || p.SmokeCount <= 0) return;
            // QualityScale режет только count дыма (§7.3), минимум 1 клуб.
            int count = Mathf.Max(1, Mathf.RoundToInt(p.SmokeCount * QualityScale));
            for (int i = 0; i < count; i++)
            {
                float life = Random.Range(p.SmokeLifetimeMin, Mathf.Max(p.SmokeLifetimeMin, p.SmokeLifetimeMax));
                Color c = p.SmokeColor;
                c.a = Random.Range(0.35f, 0.5f); // читаемость днём: alpha 0.35–0.5 (§7.2)
                var ep = new ParticleSystem.EmitParams
                {
                    position = pos + new Vector3(Random.Range(-0.4f, 0.4f), 0.35f, Random.Range(-0.4f, 0.4f)),
                    velocity = new Vector3(Random.Range(-0.3f, 0.3f), p.SmokeRiseSpeed * Random.Range(0.8f, 1.2f), Random.Range(-0.3f, 0.3f)),
                    startLifetime = life,
                    startSize = Random.Range(0.45f, 0.8f), // рост до ~2 м — sizeOverLifetime эмиттера
                    startColor = c,
                    startRotation3D = new Vector3(0f, 0f, Random.Range(0f, Mathf.PI * 2f)),
                    angularVelocity = Random.Range(-40f, 40f) // медленный перевал клуба, у каждого — свой
                };
                _smoke.Emit(ep, 1);
            }

            // Ударная пыль по земле: низкий радиальный веер мягких клубов тем же
            // эмиттером дыма (мягкая текстура, не осколочная). У реального взрыва
            // пыль стелется по поверхности и обгоняет дым; без неё взрыв «подвешен».
            int dustCount = Mathf.Max(2, Mathf.RoundToInt(p.DebrisCount * 0.5f * QualityScale));
            Color dustColor = Color.Lerp(p.SmokeColor, new Color(0.62f, 0.58f, 0.51f, 1f), 0.55f); // к пыли #B9B2A4
            dustColor.a = 0.30f;
            for (int i = 0; i < dustCount; i++)
            {
                float ang = Random.Range(0f, Mathf.PI * 2f);
                float speed = Random.Range(2.2f, 4.2f);
                var ep = new ParticleSystem.EmitParams
                {
                    position = pos + new Vector3(0f, 0.10f, 0f),
                    velocity = new Vector3(Mathf.Cos(ang) * speed, Random.Range(0.15f, 0.5f), Mathf.Sin(ang) * speed),
                    startLifetime = Random.Range(0.5f, 0.9f),
                    startSize = Random.Range(0.5f, 0.85f),
                    startColor = dustColor,
                    startRotation3D = new Vector3(0f, 0f, Random.Range(0f, Mathf.PI * 2f)),
                    angularVelocity = Random.Range(-30f, 30f)
                };
                _smoke.Emit(ep, 1);
            }
        }

        // ---------------------------------------------------------------
        // Единое обновление активных вспышек/колец/декалей
        // ---------------------------------------------------------------

        private void Update()
        {
            if (!_built) return;
            float dt = Time.deltaTime;
            if (_camera == null) _camera = Camera.main;
            Quaternion camRot = _camera != null ? _camera.transform.rotation : Quaternion.identity;

            for (int i = 0; i < FlashCap; i++)
            {
                if (!_flashes[i].Active) continue;
                _flashes[i].Age += dt;
                if (_flashes[i].Age >= _flashes[i].Life)
                {
                    _flashes[i].Active = false;
                    _flashes[i].Root.SetActive(false);
                    continue;
                }
                _flashes[i].Billboard.transform.rotation = camRot;
                ApplyFlashVisual(i);
            }

            for (int i = 0; i < RingCap; i++)
            {
                if (!_rings[i].Active) continue;
                _rings[i].Age += dt;
                if (_rings[i].Age >= _rings[i].GrowTime)
                {
                    _rings[i].Active = false;
                    _rings[i].Root.SetActive(false);
                    continue;
                }
                ApplyRingVisual(i);
            }

            _scorch.Tick(dt);
        }

        // ---------------------------------------------------------------
        // Сборка: профили
        // ---------------------------------------------------------------

        private void BuildProfiles()
        {
            var defaults = ExplosionFxLibrary.CreateDefaults();
            for (int i = 0; i < defaults.Count; i++) ApplyProfile(defaults[i]);
            if (Library != null && Library.Profiles != null)
            {
                for (int i = 0; i < Library.Profiles.Count; i++)
                {
                    var p = Library.Profiles[i];
                    if (p != null) ApplyProfile(p);
                }
            }
        }

        private void ApplyProfile(ExplosionFxProfile p)
        {
            if (p.IsCanisterProfile)
            {
                _canisterProfile = p;
                return;
            }
            if (p.Weapon == WeaponId.None)
            {
                _genericProfile = p;
                return;
            }
            int idx = (int)p.Weapon;
            if (idx >= 0 && idx < _byWeapon.Length) _byWeapon[idx] = p;
        }

        // ---------------------------------------------------------------
        // Сборка: ресурсы и пулы (всё кодом, ноль ассетов)
        // ---------------------------------------------------------------

        private void BuildResources()
        {
            _flashTex = CreateRadialTexture(128, 2.2f, true, "Flash (procedural)");
            _ringTex = CreateRingTexture();
            _smokeTex = CreateSmokeTexture(128);
            _fireTex = CreateRadialTexture(64, 1.6f, false, "Fire (procedural)");
            _debrisTex = CreateDebrisTexture(32);
            _billboardQuad = CreateBillboardQuadMesh();
            _groundQuad = CreateGroundQuadMesh();
            _ringMesh = CreateRingMesh(0.85f, "Ring");
            _ringMeshThick = CreateRingMesh(0.68f, "RingThick");
        }

        private void BuildFlashPool()
        {
            for (int i = 0; i < FlashCap; i++)
            {
                var root = new GameObject("FxFlash_" + i);
                root.transform.SetParent(transform, false);

                var bMat = MakeUnlitMaterial(_flashTex, true, 3005);
                var billboard = CreateQuadObject(root.transform, "Billboard", _billboardQuad, bMat);
                billboard.transform.localPosition = Vector3.zero;

                var gMat = MakeUnlitMaterial(_flashTex, true, 2995);
                var glint = CreateQuadObject(root.transform, "GroundGlint", _groundQuad, gMat);
                // Glint лежит на земле: root стоит на высоте центра билборда
                // (pos.y + radius*0.35), поэтому при спавне glint сдвигается вниз
                // на ту же величину + 0.015 — см. SpawnFlash.

                root.SetActive(false);
                _flashes[i].Root = root;
                _flashes[i].Billboard = billboard;
                _flashes[i].Glint = glint;
                _flashes[i].BillboardMat = bMat;
                _flashes[i].GlintMat = gMat;
                _flashes[i].Active = false;
            }
        }

        private void BuildRingPool()
        {
            for (int i = 0; i < RingCap; i++)
            {
                var mat = MakeUnlitMaterial(_ringTex, false, 2997);
                var root = new GameObject("FxRing_" + i);
                root.transform.SetParent(transform, false);
                var mf = root.AddComponent<MeshFilter>();
                mf.sharedMesh = _ringMesh;
                var mr = root.AddComponent<MeshRenderer>();
                mr.sharedMaterial = mat;
                mr.shadowCastingMode = ShadowCastingMode.Off;
                mr.receiveShadows = false;
                root.SetActive(false);

                _rings[i].Root = root;
                _rings[i].Renderer = mr;
                _rings[i].Mat = mat;
                _rings[i].Active = false;
            }
        }

        private MeshRenderer CreateQuadObject(Transform parent, string name, Mesh mesh, Material mat)
        {
            var go = new GameObject(name);
            go.transform.SetParent(parent, false);
            var mf = go.AddComponent<MeshFilter>();
            mf.sharedMesh = mesh;
            var mr = go.AddComponent<MeshRenderer>();
            mr.sharedMaterial = mat;
            mr.shadowCastingMode = ShadowCastingMode.Off;
            mr.receiveShadows = false;
            return mr;
        }

        // ---------------------------------------------------------------
        // Сборка: три общих эмиттера (суммарно maxParticles = 760, кап §7.1)
        // ---------------------------------------------------------------

        private void BuildEmitters()
        {
            _smoke = CreateEmitter("FxSmoke", SmokeMaxParticles, _smokeTex, false,
                gravity: -0.10f, sizeGrow: true, fadeOut: true, rotate: true, dampen: true);
            _fire = CreateEmitter("FxFire", FireMaxParticles, _fireTex, true,
                gravity: 0.25f, sizeGrow: false, fadeOut: true, rotate: false, dampen: false);
            _debris = CreateEmitter("FxDebris", DebrisMaxParticles, _debrisTex, false,
                gravity: 0.85f, sizeGrow: false, fadeOut: true, rotate: true, dampen: false);
        }

        private ParticleSystem CreateEmitter(string emitterName, int maxParticles, Texture2D tex,
            bool additive, float gravity, bool sizeGrow, bool fadeOut, bool rotate, bool dampen)
        {
            var go = new GameObject(emitterName);
            go.transform.SetParent(transform, false);
            var ps = go.AddComponent<ParticleSystem>();

            var main = ps.main;
            main.duration = 5f;
            main.loop = true;              // система живёт и симулирует; эмиссия — только вручную
            main.playOnAwake = false;
            main.startLifetime = 1f;       // перекрывается EmitParams на каждую частицу
            main.startSpeed = 0f;
            main.startSize = 1f;
            main.maxParticles = maxParticles;
            main.simulationSpace = ParticleSystemSimulationSpace.World;
            main.gravityModifier = gravity;

            var emission = ps.emission;
            emission.enabled = true;
            emission.rateOverTime = 0f;    // ноль фоновой эмиссии: только Emit()

            var shape = ps.shape;
            shape.enabled = true;
            shape.shapeType = ParticleSystemShapeType.Sphere;
            shape.radius = 0.15f;

            // Lights module ВЫКЛЮЧЕН везде — в системе нет ни одного Light (§4).
            var lights = ps.lights;
            lights.enabled = false;

            var trails = ps.trails;
            trails.enabled = false;

            var collision = ps.collision;
            collision.enabled = false;

            if (rotate)
            {
                // Вращение частиц: множитель 1 — фактическую угловую скорость
                // задаёт EmitParams.angularVelocity на каждую частицу (клубы дыма
                // и осколки не штампуются одним углом на всех).
                var rot = ps.rotationOverLifetime;
                rot.enabled = true;
                rot.x = new ParticleSystem.MinMaxCurve(1f); // в 2022.3 единая кривая задаётся через x (separateAxes=false)
            }

            if (dampen)
            {
                // Дым: скорость гаснет — клубы не разгоняются подъёмной «гравитацией»
                // как шарики, а тормозят, расплываются и висят (поведение реального дыма).
                var lv = ps.limitVelocityOverLifetime;
                lv.enabled = true;
                lv.limit = new ParticleSystem.MinMaxCurve(100f);
                lv.dampen = 0.55f;
            }

            if (fadeOut)
            {
                var col = ps.colorOverLifetime;
                col.enabled = true;
                var grad = new Gradient();
                grad.SetKeys(
                    new[] { new GradientColorKey(Color.white, 0f), new GradientColorKey(Color.white, 1f) },
                    new[] { new GradientAlphaKey(1f, 0f), new GradientAlphaKey(0f, 1f) });
                col.color = new ParticleSystem.MinMaxGradient(grad);
            }

            var size = ps.sizeOverLifetime;
            size.enabled = true;
            size.separateAxes = false;
            // Дым: рост 0.6→2.4 (клуб ≤1.2 м на старте, до ~2 м к концу жизни при падающей alpha, §7.2).
            // Огонь/осколки: сжатие к концу жизни.
            var curve = sizeGrow
                ? new AnimationCurve(new Keyframe(0f, 0.6f), new Keyframe(1f, 2.4f))
                : new AnimationCurve(new Keyframe(0f, 1f), new Keyframe(1f, 0.35f));
            size.size = new ParticleSystem.MinMaxCurve(1f, curve);

            var renderer = go.GetComponent<ParticleSystemRenderer>();
            renderer.renderMode = ParticleSystemRenderMode.Billboard;
            renderer.sharedMaterial = MakeParticleMaterial(tex, additive);
            renderer.shadowCastingMode = ShadowCastingMode.Off;
            renderer.receiveShadows = false;
            // Soft Particles не используем (дорого, требует depth texture — §7.2): материал без них.

            ps.Play();
            return ps;
        }

        // ---------------------------------------------------------------
        // Материалы и процедурные текстуры (плейсхолдеры текстурных агентов)
        // ---------------------------------------------------------------

        private static Material MakeUnlitMaterial(Texture2D tex, bool additive, int renderQueue)
        {
            var shader = Shader.Find("Universal Render Pipeline/Unlit");
            if (shader == null) shader = Shader.Find("Unlit/Transparent");
            if (shader == null) shader = Shader.Find("Sprites/Default");
            var m = new Material(shader);
            if (tex != null)
            {
                if (m.HasProperty("_BaseMap")) m.SetTexture("_BaseMap", tex);
                if (m.HasProperty("_MainTex")) m.mainTexture = tex;
            }
            if (m.HasProperty("_Surface")) m.SetFloat("_Surface", 1f); // Transparent
            if (m.HasProperty("_Blend")) m.SetFloat("_Blend", 0f);
            if (m.HasProperty("_SrcBlend")) m.SetFloat("_SrcBlend", (float)BlendMode.SrcAlpha);
            if (m.HasProperty("_DstBlend")) m.SetFloat("_DstBlend",
                additive ? (float)BlendMode.One : (float)BlendMode.OneMinusSrcAlpha);
            if (m.HasProperty("_ZWrite")) m.SetFloat("_ZWrite", 0f);
            m.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
            m.renderQueue = renderQueue;
            return m;
        }

        private static Material MakeParticleMaterial(Texture2D tex, bool additive)
        {
            var shader = Shader.Find("Universal Render Pipeline/Particles/Unlit");
            if (shader == null) shader = Shader.Find("Particles/Standard Unlit");
            if (shader == null) shader = Shader.Find("Universal Render Pipeline/Unlit");
            if (shader == null) shader = Shader.Find("Sprites/Default");
            var m = new Material(shader);
            if (m.HasProperty("_BaseMap")) m.SetTexture("_BaseMap", tex);
            if (m.HasProperty("_MainTex")) m.mainTexture = tex;
            if (m.HasProperty("_Surface")) m.SetFloat("_Surface", 1f);
            if (m.HasProperty("_Blend")) m.SetFloat("_Blend", additive ? 2f : 0f); // URP Particles: 0=Alpha, 2=Additive
            if (m.HasProperty("_SrcBlend")) m.SetFloat("_SrcBlend", (float)BlendMode.SrcAlpha);
            if (m.HasProperty("_DstBlend")) m.SetFloat("_DstBlend",
                additive ? (float)BlendMode.One : (float)BlendMode.OneMinusSrcAlpha);
            if (m.HasProperty("_ZWrite")) m.SetFloat("_ZWrite", 0f);
            m.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
            m.renderQueue = additive ? 3006 : 3004;
            return m;
        }

        private static void SetMaterialColor(Material m, Color c)
        {
            if (m == null) return;
            if (m.HasProperty("_BaseColor")) m.SetColor("_BaseColor", c);
            if (m.HasProperty("_Color")) m.SetColor("_Color", c);
        }

        /// <summary>Радиальный градиент: горячее ядро → прозрачный край (вспышка/огонь).</summary>
        private static Texture2D CreateRadialTexture(int size, float power, bool noisy, string texName)
        {
            var tex = new Texture2D(size, size, TextureFormat.RGBA32, false) { name = texName };
            float half = size * 0.5f;
            var pixels = new Color[size * size];
            for (int y = 0; y < size; y++)
            {
                for (int x = 0; x < size; x++)
                {
                    float dx = (x - half) / half;
                    float dy = (y - half) / half;
                    float r = Mathf.Clamp01(Mathf.Sqrt(dx * dx + dy * dy));
                    float a = Mathf.Pow(1f - r, power);
                    if (noisy)
                    {
                        // Нерегулярный «языкастый» шум: сумма гармоник с несоизмеримыми
                        // частотами вместо ровных лепестков одной синусоиды.
                        float ang = Mathf.Atan2(dy, dx);
                        float n = 0.82f
                            + 0.09f * Mathf.Sin(ang * 5f + r * 7f)
                            + 0.06f * Mathf.Sin(ang * 11f + 2.0f - r * 5f)
                            + 0.04f * Mathf.Sin(ang * 23f + 4.1f + r * 3f);
                        a *= n;
                    }
                    pixels[y * size + x] = new Color(1f, 1f, 1f, a);
                }
            }
            tex.SetPixels(pixels);
            tex.Apply(false, false);
            tex.wrapMode = TextureWrapMode.Clamp;
            return tex;
        }

        /// <summary>Мягкий клуб дыма: радиальный спад + пятна шума (не идеальный шар).</summary>
        private static Texture2D CreateSmokeTexture(int size)
        {
            var tex = new Texture2D(size, size, TextureFormat.RGBA32, false) { name = "Smoke (procedural)" };
            float half = size * 0.5f;
            var pixels = new Color[size * size];
            for (int y = 0; y < size; y++)
            {
                for (int x = 0; x < size; x++)
                {
                    float dx = (x - half) / half;
                    float dy = (y - half) / half;
                    float r = Mathf.Clamp01(Mathf.Sqrt(dx * dx + dy * dy));
                    float baseA = Mathf.Pow(Mathf.Clamp01(1f - r), 1.4f);
                    float blotch = 0.7f
                        + 0.18f * Mathf.Sin(x * 0.21f + y * 0.13f)
                        + 0.12f * Mathf.Sin(x * 0.07f - y * 0.19f + 2.1f);
                    pixels[y * size + x] = new Color(1f, 1f, 1f, Mathf.Clamp01(baseA * blotch));
                }
            }
            tex.SetPixels(pixels);
            tex.Apply(false, false);
            tex.wrapMode = TextureWrapMode.Clamp;
            return tex;
        }

        /// <summary>Твёрдый осколок: рваный многоугольный силуэт вместо круглой «монеты» —
        /// радиус границы гуляет по углу тремя гармониками, край мягкий на ~0.08 радиуса.
        /// Частицы дополнительно крутятся (startRotation/angularVelocity в EmitDebris).</summary>
        private static Texture2D CreateDebrisTexture(int size)
        {
            var tex = new Texture2D(size, size, TextureFormat.RGBA32, false) { name = "Debris (procedural)" };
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
                    float edge = 0.52f
                        + 0.16f * Mathf.Sin(ang * 3f + 1.3f)
                        + 0.11f * Mathf.Sin(ang * 7f + 4.0f)
                        + 0.07f * Mathf.Sin(ang * 13f + 0.5f);
                    float a = Mathf.Clamp01((edge - r) / 0.10f + 0.5f);
                    pixels[y * size + x] = new Color(1f, 1f, 1f, a);
                }
            }
            tex.SetPixels(pixels);
            tex.Apply(false, false);
            tex.wrapMode = TextureWrapMode.Clamp;
            return tex;
        }

        /// <summary>
        /// Альфа кольца волны: мягкий радиальный профиль (края растворены) × угловые
        /// полосы-потёки целыми гармониками (текстура бесшовна по окружности).
        /// Без неё кольцо — голая геометрическая полоса с жёсткими краями и читается
        /// как UI-телеграф, а не как пыль ударной волны.
        /// </summary>
        private static Texture2D CreateRingTexture()
        {
            const int w = 512, h = 64;
            var tex = new Texture2D(w, h, TextureFormat.RGBA32, false) { name = "Ring (procedural)" };
            var pixels = new Color[w * h];
            for (int y = 0; y < h; y++)
            {
                float v = y / (float)(h - 1); // 0 = внутренний край, 1 = внешний
                float radial = Mathf.Sin(v * Mathf.PI); // 0 на краях, 1 в середине полосы
                radial = Mathf.Pow(radial, 1.4f);
                for (int x = 0; x < w; x++)
                {
                    float ang = (x / (float)w) * Mathf.PI * 2f;
                    float streak = 0.68f
                        + 0.14f * Mathf.Sin(ang * 6f + 1.1f)
                        + 0.10f * Mathf.Sin(ang * 14f + 3.7f)
                        + 0.08f * Mathf.Sin(ang * 29f + 0.4f);
                    pixels[y * w + x] = new Color(1f, 1f, 1f, Mathf.Clamp01(radial * streak));
                }
            }
            tex.SetPixels(pixels);
            tex.Apply(false, false);
            tex.wrapMode = TextureWrapMode.Repeat;
            return tex;
        }

        // ---------------------------------------------------------------
        // Процедурная геометрия
        // ---------------------------------------------------------------

        /// <summary>Квад 1×1 в плоскости XY (билборд вспышки).</summary>
        private static Mesh CreateBillboardQuadMesh()
        {
            var mesh = new Mesh { name = "FxBillboardQuad" };
            mesh.vertices = new[]
            {
                new Vector3(-0.5f, -0.5f, 0f), new Vector3(0.5f, -0.5f, 0f),
                new Vector3(0.5f, 0.5f, 0f), new Vector3(-0.5f, 0.5f, 0f)
            };
            mesh.uv = new[] { new Vector2(0, 0), new Vector2(1, 0), new Vector2(1, 1), new Vector2(0, 1) };
            mesh.triangles = new[] { 0, 1, 2, 0, 2, 3 };
            mesh.RecalculateNormals();
            return mesh;
        }

        /// <summary>Квад 1×1 в плоскости XZ (блик по земле; паттерн LaneHighlight).</summary>
        private static Mesh CreateGroundQuadMesh()
        {
            var mesh = new Mesh { name = "FxGroundQuad" };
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

        /// <summary>Кольцо единичного внешнего радиуса в плоскости XZ; innerFraction — внутренний радиус.</summary>
        private static Mesh CreateRingMesh(float innerFraction, string meshName)
        {
            const int segments = 48;
            var verts = new Vector3[segments * 2];
            var uvs = new Vector2[segments * 2];
            var tris = new int[segments * 6];
            for (int i = 0; i < segments; i++)
            {
                float a = (i / (float)segments) * Mathf.PI * 2f;
                float ca = Mathf.Cos(a);
                float sa = Mathf.Sin(a);
                verts[i * 2] = new Vector3(ca * innerFraction, 0f, sa * innerFraction);
                verts[i * 2 + 1] = new Vector3(ca, 0f, sa);
                uvs[i * 2] = new Vector2(i / (float)segments, 0f);
                uvs[i * 2 + 1] = new Vector2(i / (float)segments, 1f);
                int next = (i + 1) % segments;
                int t = i * 6;
                tris[t] = i * 2;
                tris[t + 1] = next * 2 + 1;
                tris[t + 2] = next * 2;
                tris[t + 3] = i * 2;
                tris[t + 4] = i * 2 + 1;
                tris[t + 5] = next * 2 + 1;
            }
            var mesh = new Mesh { name = meshName };
            mesh.vertices = verts;
            mesh.uv = uvs;
            mesh.triangles = tris;
            mesh.RecalculateNormals();
            return mesh;
        }
    }
}
