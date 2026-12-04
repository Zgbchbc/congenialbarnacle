// Дирижёр боссов: цикл БТС, ручной вызов кнопками, материализация босса в конце
// подъёма арены (~1.3 с после вызова), возврат улицы после победы.
//
// Цикл БТС (база знаний §5): 50 с обычной волны + окно 50 с, босс появляется в случайный
// момент окна; один босс на цикл — если окно занято/пропущено, bossAt уезжает в следующий цикл.
// Прерывание: новый вызов во время подъёма арены отменяет ожидающего босса (поколение),
// арены дочищает ArenaManager — полуподнятой арены и «висячего» босса не остаётся.
//
// ЕДИНЫЙ ИСТОЧНИК ЦИКЛА: этот класс — единственный владелец БТС в игре.
// Фазы цикла публикуются в GameUiEvents.BtsChanged (HUD + AudioDirector:
// BossWarning за 5 с до момента босса — оттуда bts_warning). Дублирующий
// Core.BtsCycle в GameManager удалён интегратором.
using System.Collections.Generic;
using LastFrontier.Core;
using LastFrontier.UI;
using UnityEngine;

namespace LastFrontier.Bosses
{
    [DisallowMultipleComponent]
    public class BossManager : MonoBehaviour
    {
        [Tooltip("Префабы/экземпляры боссов по одному на BossId (выключены до спавна).")]
        public BossBase[] BossPrefabs;
        public ArenaManager Arenas;

        [Header("Цикл БТС")]
        public float WavePhaseSeconds = 50f;
        public float BossWindowSeconds = 50f;
        [Tooltip("Задержка материализации босса после готовности арены, с (спека: ~1.3 с от вызова суммарно).")]
        public float SpawnSettleSeconds = 0.2f;

        public BossBase ActiveBoss { get; private set; }
        public bool BossFightInProgress => ActiveBoss != null && ActiveBoss.IsAlive;
        /// <summary>Идёт вызов: арена поднимается или босс уже в бою. Гиганту спавн запрещён во всех этих состояниях.</summary>
        public bool AnyBossActivity => BossFightInProgress || _summonInProgress;

        readonly Dictionary<BossId, BossBase> _byId = new Dictionary<BossId, BossBase>();
        IBossWorld _world;
        BossDeck _deck;
        System.Random _rng = new System.Random();

        float _cycleT;          // время внутри текущего 100-с цикла
        float _bossAtInWindow;  // момент появления босса внутри окна текущего цикла
        bool _bossSpawnedThisCycle;
        bool _summonInProgress;
        int _summonGeneration;
        BossId? _pendingBoss;

        public void Initialize(IBossWorld world)
        {
            _world = world;
            _deck = new BossDeck();
            _byId.Clear();
            if (BossPrefabs != null)
                foreach (var b in BossPrefabs)
                    if (b != null) { _byId[b.Id] = b; b.gameObject.SetActive(false); }
            _cycleT = 0f;
            _bossSpawnedThisCycle = false;
            _bossAtInWindow = RollBossMoment();
        }

        float RollBossMoment() => (float)(_rng.NextDouble() * BossWindowSeconds);

        // ---------- Вызов ----------

        /// <summary>Ручной вызов кнопкой (🎭 🔨 🌱 🚒 🥩 ⚡ 💉). Очередь БТС не сдвигает.</summary>
        public void SummonManual(BossId id) => Summon(id);

        /// <summary>Общий путь вызова: арена поднимается → босс материализуется в конце подъёма.</summary>
        public void Summon(BossId id)
        {
            if (_world == null) return;
            if (!_byId.TryGetValue(id, out var prefab) || prefab == null) return;

            // Прерываем предыдущий бой/вызов честно: старый босс исчезает без «смерти»,
            // арены принудительно гасит ArenaManager в начале нового перехода.
            if (ActiveBoss != null) { ActiveBoss.Despawn(); ActiveBoss = null; }

            int gen = ++_summonGeneration;
            _summonInProgress = true;
            _pendingBoss = id;
            BossEvents.RaiseBossSummoned(id);
            // Зеркало активности для RunDirector (темп толпы ×0.55, запрет Гиганта).
            if (GameManager.Instance != null) GameManager.Instance.SetBossActive(true);

            Arenas.ShowBossArena(id, () =>
            {
                if (gen != _summonGeneration) return; // вызов перебит другим — этот босс не появляется
                StartCoroutine(SpawnAfterSettle(id, gen));
            });
        }

        System.Collections.IEnumerator SpawnAfterSettle(BossId id, int gen)
        {
            if (SpawnSettleSeconds > 0f) yield return new WaitForSeconds(SpawnSettleSeconds);
            if (gen != _summonGeneration) yield break;
            if (!_byId.TryGetValue(id, out var boss) || boss == null) yield break;

            _summonInProgress = false;
            _pendingBoss = null;
            ActiveBoss = boss;
            int lane = _world.Player != null ? _world.Player.CurrentLane : 1;
            // HP: индивидуальный множитель босса × рост текущей колоды (§3.3).
            boss.Spawn(_world, lane, _deck.HpGrowthFactor);
            boss.Died += OnBossDied;
            BossEvents.RaiseBossSpawned(boss);
        }

        void OnBossDied(BossBase boss)
        {
            boss.Died -= OnBossDied;
            if (ActiveBoss == boss) ActiveBoss = null;
            if (GameManager.Instance != null)
            {
                GameManager.Instance.SetBossActive(false);
                GameManager.Instance.NotifyBossDefeated();
            }
            // Победа: арена уходит в обратном порядке, улица возвращается.
            Arenas.ReturnToStreet();
        }

        /// <summary>Аварийная отмена всего (рестарт забега): босс убран, арены сброшены, цикл с нуля.</summary>
        public void ResetAll()
        {
            _summonGeneration++;
            _summonInProgress = false;
            _pendingBoss = null;
            if (ActiveBoss != null) { ActiveBoss.Despawn(); ActiveBoss = null; }
            if (GameManager.Instance != null) GameManager.Instance.SetBossActive(false);
            Arenas.ForceResetToStreet();
            _deck?.Reset();
            _cycleT = 0f;
            _bossSpawnedThisCycle = false;
            _bossAtInWindow = RollBossMoment();
        }

        // ---------- Цикл БТС ----------

        void Update()
        {
            if (_world == null) return;
            float cycleLen = WavePhaseSeconds + BossWindowSeconds;
            _cycleT += Time.deltaTime;
            if (_cycleT >= cycleLen)
            {
                _cycleT -= cycleLen;
                _bossSpawnedThisCycle = false;
                _bossAtInWindow = RollBossMoment();
            }

            bool inWindow = _cycleT >= WavePhaseSeconds;
            if (inWindow && !_bossSpawnedThisCycle && !AnyBossActivity)
            {
                float windowT = _cycleT - WavePhaseSeconds;
                if (windowT >= _bossAtInWindow)
                {
                    _bossSpawnedThisCycle = true; // один босс на цикл, даже если вызов не удался
                    Summon(_deck.DrawNext());
                }
            }

            PublishBtsPhase(inWindow);
        }

        // ---------- Публикация фазы БТС (HUD + звук) ----------

        BtsPhase _lastPhase = (BtsPhase)(-1);

        // Троттлинг BossHealthChanged (v3-ui-tech §5): изменение ≥0,5% max ИЛИ раз в 100 мс.
        BossBase _hpPublishedBoss;
        float _hpPublishedValue = -1f;
        float _hpPublishedAt = -1f;

        void PublishBossHealthThrottled()
        {
            var boss = ActiveBoss;
            if (boss == null || boss.MaxHp <= 0f) return;
            float now = Time.unscaledTime;
            bool bossChanged = boss != _hpPublishedBoss;
            bool bigDelta = Mathf.Abs(boss.Hp - _hpPublishedValue) >= boss.MaxHp * 0.005f;
            bool due = now - _hpPublishedAt >= 0.1f;
            if (!bossChanged && !bigDelta && !due) return;
            _hpPublishedBoss = boss;
            _hpPublishedValue = boss.Hp;
            _hpPublishedAt = now;
            GameUiEvents.PublishBossHealth(boss.Id.ToString(), boss.Hp, boss.MaxHp);
        }

        /// <summary>
        /// Фаза цикла для GameUiEvents.BtsChanged. BossWarning — последние 5 с
        /// перед моментом босса в окне (AudioDirector играет bts_warning на
        /// переходе Wave→BossWarning; HUD показывает ⚠ с пульсацией 2 Гц).
        /// Публикуем при смене фазы и раз в ~0.25 с для прогресса.
        /// </summary>
        void PublishBtsPhase(bool inWindow)
        {
            BtsPhase phase;
            float progress;
            if (BossFightInProgress)
            {
                phase = BtsPhase.BossActive;
                progress = ActiveBoss.MaxHp > 0f ? 1f - Mathf.Clamp01(ActiveBoss.Hp / ActiveBoss.MaxHp) : 0f;
                PublishBossHealthThrottled(); // абсолютные числа HP для BossHealthBar (v3 §2)
            }
            else if (!inWindow)
            {
                phase = BtsPhase.Wave;
                progress = Mathf.Clamp01(_cycleT / Mathf.Max(1f, WavePhaseSeconds));
            }
            else
            {
                float windowT = _cycleT - WavePhaseSeconds;
                progress = Mathf.Clamp01(windowT / Mathf.Max(1f, BossWindowSeconds));
                bool warning = !_bossSpawnedThisCycle && !AnyBossActivity
                               && windowT >= _bossAtInWindow - 5f && windowT < _bossAtInWindow;
                phase = warning ? BtsPhase.BossWarning : BtsPhase.BossWindow;
            }

            if (phase != _lastPhase || Time.frameCount % 15 == 0)
            {
                _lastPhase = phase;
                GameUiEvents.PublishBts(phase, progress);
            }
        }
    }
}
