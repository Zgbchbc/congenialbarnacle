// Управление аренами: улица ↔ арена босса, перекраска тумана/света в палитру локации,
// активация интерактива арены (трансформаторы, туши, канистры, лужи — объекты с HP, не декор).
//
// ФИКС ИЗВЕСТНОГО БАГА HTML-ВЕРСИИ: прерывание перехода (вызов другого босса или смерть босса
// во время ~1.5 с подъёма) оставляло наполовину поднятую арену висеть до рестарта.
// Здесь каждый переход помечен поколением (generation). Любой новый запрос:
//   1) увеличивает поколение — все старые корутины молча умирают;
//   2) ПРИНУДИТЕЛЬНО гасит обе группы (SnapHidden) перед стартом нового перехода,
//      поэтому «зависшей» полуподнятой арены не существует ни в одном кадре после запроса;
//   3) CurrentArena честно сбрасывается в улицу на время перехода.
using System.Collections;
using System.Collections.Generic;
using UnityEngine;

namespace LastFrontier.Bosses
{
    [DisallowMultipleComponent]
    public class ArenaManager : MonoBehaviour
    {
        [Tooltip("Группа улицы (базовая локация).")]
        public ArenaGroup Street;
        [Tooltip("Группы арен боссов (по одной на BossId).")]
        public ArenaGroup[] BossArenas;
        [Tooltip("Интерактив арен: объекты с WeakPoint/HP, ключ — имя объекта weak_* или тег зоны.")]
        public ArenaInteractives Interactives;

        [Tooltip("Свет сцены для перекраски палитры.")]
        public Light Sun;
        [Tooltip("Reflection Probe локаций: перерендер при завершении смены арены (§6.2 арт-дирекшна — свой отпечаток на арену, не каждый кадр).")]
        public ReflectionProbe ArenaProbe;
        [Tooltip("Скорость перекраски тумана/света, с.")]
        public float PaletteBlendSeconds = 1.0f;

        /// <summary>Какая арена сейчас полностью поднята. null = улица. Во время перехода — тоже улица.</summary>
        public BossId? CurrentArena { get; private set; }
        public bool TransitionInProgress { get; private set; }

        readonly Dictionary<BossId, ArenaGroup> _byBoss = new Dictionary<BossId, ArenaGroup>();
        int _generation;
        Coroutine _paletteRoutine;

        void Awake()
        {
            _byBoss.Clear();
            if (BossArenas != null)
                foreach (var g in BossArenas)
                    if (g != null) _byBoss[g.Boss] = g;

            // Старт забега: улица показана, все арены боссов — под землёй.
            foreach (var g in _byBoss.Values) g.SnapHidden();
            if (Street != null) Street.SnapShown();
            CurrentArena = null;
            ApplyPaletteImmediate(Street);
        }

        public ArenaGroup GroupFor(BossId id) => _byBoss.TryGetValue(id, out var g) ? g : null;

        /// <summary>
        /// Поднять арену босса. onReady вызывается, когда арена полностью поднялась
        /// (момент материализации босса, ~1.3 с после вызова). При прерывании onReady НЕ вызывается.
        /// </summary>
        public void ShowBossArena(BossId id, System.Action onReady)
        {
            var target = GroupFor(id);
            if (target == null) { onReady?.Invoke(); return; }

            int gen = BeginTransition();
            BossEvents.RaiseArenaTransitionStarted(id);

            // Улица уходит вниз, арена босса поднимается; палитра едет к палитре арены.
            if (Street != null) Street.Lower(null);
            BlendPalette(target);
            target.Rise(() =>
            {
                if (gen != _generation) return; // прервано другим запросом
                TransitionInProgress = false;
                CurrentArena = id;
                RefreshArenaProbe();
                Interactives?.ActivateFor(id);
                BossEvents.RaiseArenaReady(id);
                onReady?.Invoke();
            });
        }

        /// <summary>Вернуть улицу (победа над боссом, конец забега, прерывание).</summary>
        public void ReturnToStreet(System.Action onDone = null)
        {
            int gen = BeginTransition();
            Interactives?.DeactivateAll();
            foreach (var g in _byBoss.Values)
                if (g.State == ArenaState.Shown || g.State == ArenaState.Rising) g.Lower(null);
            BlendPalette(Street);
            if (Street != null)
            {
                Street.Rise(() =>
                {
                    if (gen != _generation) return;
                    TransitionInProgress = false;
                    CurrentArena = null;
                    RefreshArenaProbe();
                    BossEvents.RaiseArenaReturned();
                    onDone?.Invoke();
                });
            }
            else
            {
                TransitionInProgress = false;
                CurrentArena = null;
                onDone?.Invoke();
            }
        }

        /// <summary>
        /// Жёсткий сброс без анимации: обе группы гасятся, улица показана.
        /// Рестарт забега и аварийное восстановление.
        /// </summary>
        public void ForceResetToStreet()
        {
            _generation++;
            StopPaletteBlend();
            foreach (var g in _byBoss.Values) g.SnapHidden();
            Interactives?.DeactivateAll();
            if (Street != null) Street.SnapShown();
            ApplyPaletteImmediate(Street);
            RefreshArenaProbe();
            TransitionInProgress = false;
            CurrentArena = null;
        }

        // Отпечаток окружения — по одному перерендеру на завершённую смену локации
        // (арт-дирекшн §6.2: проба своя на арену, обновление при смене, не каждый кадр).
        void RefreshArenaProbe()
        {
            if (ArenaProbe != null) ArenaProbe.RenderProbe();
        }

        // Начало любого перехода: старое поколение умирает, полуподнятых групп не остаётся.
        int BeginTransition()
        {
            _generation++;
            TransitionInProgress = true;
            CurrentArena = null; // честно: пока переход не завершён, «текущей арены босса» нет
            return _generation;
        }

        // ---------- Палитра ----------

        void BlendPalette(ArenaGroup target)
        {
            if (target == null) return;
            StopPaletteBlend();
            _paletteRoutine = StartCoroutine(PaletteRoutine(target));
        }

        void StopPaletteBlend()
        {
            if (_paletteRoutine != null) { StopCoroutine(_paletteRoutine); _paletteRoutine = null; }
        }

        IEnumerator PaletteRoutine(ArenaGroup target)
        {
            // Затемнение туманом при переходах ЗАПРЕЩЕНО (game-design-v2): только цвет и
            // near/far едут к палитре цели, множитель яркости не опускается ниже 0.85.
            Color fogFrom = RenderSettings.fogColor;
            float nearFrom = RenderSettings.fogStartDistance, farFrom = RenderSettings.fogEndDistance;
            Color skyFrom = RenderSettings.ambientSkyColor, equatorFrom = RenderSettings.ambientEquatorColor, groundFrom = RenderSettings.ambientGroundColor;
            float ambFrom = RenderSettings.ambientIntensity;
            Color sunFrom = Sun != null ? Sun.color : target.SunColor;
            float sunIntFrom = Sun != null ? Sun.intensity : target.SunIntensity;

            float t = 0f;
            while (t < 1f)
            {
                t += Time.deltaTime / Mathf.Max(0.01f, PaletteBlendSeconds);
                float k = Mathf.SmoothStep(0f, 1f, Mathf.Clamp01(t));
                RenderSettings.fogColor = Color.Lerp(fogFrom, target.FogColor, k);
                RenderSettings.fogStartDistance = Mathf.Lerp(nearFrom, target.FogNear, k);
                RenderSettings.fogEndDistance = Mathf.Lerp(farFrom, target.FogFar, k);
                RenderSettings.ambientSkyColor = Color.Lerp(skyFrom, target.HemisphereSky, k);
                RenderSettings.ambientEquatorColor = Color.Lerp(equatorFrom, target.HemisphereEquator, k);
                RenderSettings.ambientGroundColor = Color.Lerp(groundFrom, target.HemisphereGround, k);
                RenderSettings.ambientIntensity = Mathf.Lerp(ambFrom, target.HemisphereIntensity, k);
                if (Sun != null)
                {
                    Sun.color = Color.Lerp(sunFrom, target.SunColor, k);
                    Sun.intensity = Mathf.Lerp(sunIntFrom, target.SunIntensity, k);
                }
                yield return null;
            }
            _paletteRoutine = null;
        }

        void ApplyPaletteImmediate(ArenaGroup g)
        {
            if (g == null) return;
            RenderSettings.fog = true;
            RenderSettings.fogMode = FogMode.Linear;
            RenderSettings.fogColor = g.FogColor;
            RenderSettings.fogStartDistance = g.FogNear;
            RenderSettings.fogEndDistance = g.FogFar;
            RenderSettings.ambientMode = UnityEngine.Rendering.AmbientMode.Trilight;
            RenderSettings.ambientSkyColor = g.HemisphereSky;
            RenderSettings.ambientEquatorColor = g.HemisphereEquator;
            RenderSettings.ambientGroundColor = g.HemisphereGround;
            RenderSettings.ambientIntensity = g.HemisphereIntensity;
            if (Sun != null) { Sun.color = g.SunColor; Sun.intensity = g.SunIntensity; }
        }
    }

    /// <summary>
    /// Интерактивные объекты арен: слабые места и зоны с собственным жизненным циклом боя.
    /// Включаются, когда арена поднялась; выключаются и сбрасываются при уходе/прерывании.
    /// </summary>
    [System.Serializable]
    public class ArenaInteractives
    {
        [System.Serializable]
        public class Entry
        {
            public BossId Boss;
            [Tooltip("Объекты: weak_transformer_L/R, weak_carcass_1..4, канистры, лужи Фазана и т.п.")]
            public GameObject[] Objects;
        }

        public Entry[] Entries;

        public void ActivateFor(BossId id)
        {
            DeactivateAll();
            if (Entries == null) return;
            foreach (var e in Entries)
                if (e != null && e.Boss == id && e.Objects != null)
                    foreach (var o in e.Objects)
                        if (o != null) o.SetActive(true);
        }

        public void DeactivateAll()
        {
            if (Entries == null) return;
            foreach (var e in Entries)
                if (e != null && e.Objects != null)
                    foreach (var o in e.Objects)
                        if (o != null) o.SetActive(false);
        }
    }
}
