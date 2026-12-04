using System;
using System.Collections.Generic;
using UnityEngine;
using LastFrontier.Combat;
using LastFrontier.Weapons;

namespace LastFrontier.Entities
{
    /// <summary>
    /// ИИ-прицел помощника (v3, план баллистики §2.4). Реализует IAimSource:
    /// WeaponController спрашивает направление один раз в момент выстрела —
    /// дальше снаряд летит строго прямо (snapshot, без магнита).
    ///
    /// Правила выбора цели (переоценка — НЕ каждый кадр):
    ///  - основная линия = ближайшая к текущей позиции (слоту строя) помощника;
    ///  - конус ведения огня ±16° от −Z (CombatConfig.HelperConeHalfAngleDeg),
    ///    тело цели засчитывается с поправкой на её радиус;
    ///  - приоритет: передний (max z) живой зомби основной линии в конусе,
    ///    затем передний зомби соседней линии в конусе;
    ///  - fallback при пустом конусе — по флагу CombatConfig.HelperShootColumnsWhenIdle
    ///    (Q8 открыт, дефолт true): огонь по активной колонне наград, если она
    ///    в конусе. Колонна получается ТОЛЬКО через ActiveColumnProvider —
    ///    прямой ссылки на классы геймплея нет, провайдер выставляет интеграция.
    ///
    /// Точка прицела на выстрел: текущая позиция закешированной цели + джиттер
    /// (±0.6·BodyRadius по x, кламп абсолютом 0.35 м для крупных целей; по высоте
    /// середина корпуса ±0.2 м). Упреждение НЕ считается. Поверх — личная ошибка
    /// помощника: yaw ±(1.5–3.0)°, pitch ±(0.5–1.0)° (персональные значения из
    /// Initialize по индексу/seed).
    ///
    /// Расписание переоценок: статическое кольцо — не более
    /// CombatConfig.HelperAimReevalsPerFrame (4) помощников за кадр на всех,
    /// плюс внеочередная переоценка при смерти текущей цели (проверка IsAlive
    /// каждый кадр — O(1)). В момент выстрела — только чтение позиции
    /// закешированной цели и проверка IsAlive (O(1)); мёртвая цель → fallback
    /// без поиска в том же тике. Ноль аллокаций в горячем пути.
    /// </summary>
    public sealed class HelperAimBrain : MonoBehaviour, IAimSource
    {
        /// <summary>
        /// Провайдер активной колонны наград для idle-fallback (Q8): возвращает
        /// Transform активной колонны или null. Выставляет интеграция геймплея;
        /// null = провайдер не подключён, fallback недоступен.
        /// </summary>
        public static Func<Transform> ActiveColumnProvider;

        private IWeaponTarget _target;       // закешированная цель (зомби/босс)
        private Transform _columnFallback;   // закешированная колонна наград
        private IDamageable _columnFallbackHealth; // IsAlive колонны: финал колонны = IsAlive false при выключенном коллайдере
        private float _yawErrorDeg;          // персональная ошибка, градусы
        private float _pitchErrorDeg;
        private bool _evalDue = true;

        // --- Статическое кольцевое расписание переоценок на всех помощников ---
        private static readonly List<HelperAimBrain> AllBrains = new List<HelperAimBrain>(20);
        private static int _ringCursor;
        private static int _ringFrame = -1;

        /// <summary>Инициализация при спавне: персональная ошибка из индекса помощника (детерминированно).</summary>
        public void Initialize(int helperIndex)
        {
            var rng = new System.Random(1000 + helperIndex * 131);
            _yawErrorDeg = Mathf.Lerp(CombatConfig.HelperYawErrorMinDeg,
                CombatConfig.HelperYawErrorMaxDeg, (float)rng.NextDouble());
            _pitchErrorDeg = Mathf.Lerp(CombatConfig.HelperPitchErrorMinDeg,
                CombatConfig.HelperPitchErrorMaxDeg, (float)rng.NextDouble());
            _target = null;
            _columnFallback = null;
            _columnFallbackHealth = null;
            _evalDue = true;
        }

        private void OnEnable()
        {
            if (!AllBrains.Contains(this)) AllBrains.Add(this);
            _evalDue = true;
        }

        private void OnDisable()
        {
            AllBrains.Remove(this);
            _target = null;
            _columnFallback = null;
            _columnFallbackHealth = null;
        }

        private void Update()
        {
            // Кольцевой планировщик: первый проснувшийся мозг кадра сдвигает
            // кольцо на HelperAimReevalsPerFrame позиций и помечает очередных.
            int frame = Time.frameCount;
            if (_ringFrame != frame)
            {
                _ringFrame = frame;
                int budget = CombatConfig.HelperAimReevalsPerFrame;
                for (int k = 0; k < budget && AllBrains.Count > 0; k++)
                {
                    HelperAimBrain b = AllBrains[_ringCursor % AllBrains.Count];
                    _ringCursor++;
                    if (b != null) b._evalDue = true;
                }
            }

            // Внеочередная переоценка при смерти текущей цели.
            if (_target != null && !_target.IsAlive)
                _evalDue = true;

            // И при смерти закешированной колонны-fallback: во время её финала
            // GameObject ещё активен, но коллайдер уже выключен — целиться в
            // неё нельзя, переоценку не ждём по кольцу (аудит v3 §3.3).
            if (_columnFallbackHealth != null && !_columnFallbackHealth.IsAlive)
                _evalDue = true;

            if (_evalDue)
            {
                _evalDue = false;
                Reevaluate();
            }
        }

        // ------------------------------------------------------------------
        // IAimSource: снимок направления в момент выстрела (O(1), без поиска)
        // ------------------------------------------------------------------
        public bool TryGetShotDirection(Vector3 muzzlePos, out Vector3 direction)
        {
            direction = Vector3.zero;

            if (_target != null)
            {
                if (_target.IsAlive)
                {
                    float radius = BodyRadiusOf(_target);
                    float jitterX = UnityEngine.Random.Range(-1f, 1f)
                        * Mathf.Min(0.6f * radius, 0.35f);
                    float midBody = (_target.IsBoss || _target.IsGiant) ? 1.4f : 1.0f;
                    Vector3 aim = _target.Position
                        + new Vector3(jitterX, midBody + UnityEngine.Random.Range(-0.2f, 0.2f), 0f);
                    direction = ApplyPersonalError((aim - muzzlePos).normalized);
                    return direction.sqrMagnitude > 0.5f;
                }
                // Мёртвая цель: поиск в этом тике запрещён — только fallback.
                _target = null;
            }

            if (_columnFallback != null && _columnFallback.gameObject.activeInHierarchy)
            {
                if (_columnFallbackHealth != null && !_columnFallbackHealth.IsAlive)
                {
                    // Колонна умирает / идёт её финал: коллайдер уже выключен
                    // (RewardColumn.StartFinale → SetTargetable(false)), снаряды
                    // прошли бы сквозь неё. В этом тике не стрелять (аудит §3.3).
                    _columnFallback = null;
                    _columnFallbackHealth = null;
                    return false;
                }
                Vector3 aim = _columnFallback.position + Vector3.up * 2f;
                direction = ApplyPersonalError((aim - muzzlePos).normalized);
                return direction.sqrMagnitude > 0.5f;
            }

            return false; // не стрелять в этом тике
        }

        private Vector3 ApplyPersonalError(Vector3 dir)
        {
            if (dir.sqrMagnitude < 0.5f) return dir;
            Quaternion q = Quaternion.AngleAxis(
                UnityEngine.Random.Range(-_yawErrorDeg, _yawErrorDeg), Vector3.up);
            Vector3 right = Vector3.Cross(Vector3.up, dir);
            right = right.sqrMagnitude > 0.001f ? right.normalized : Vector3.right;
            q = Quaternion.AngleAxis(
                UnityEngine.Random.Range(-_pitchErrorDeg, _pitchErrorDeg), right) * q;
            return (q * dir).normalized;
        }

        // ------------------------------------------------------------------
        // Переоценка цели (по расписанию; линейный проход по реестру)
        // ------------------------------------------------------------------
        private void Reevaluate()
        {
            _target = null;
            _columnFallback = null;
            _columnFallbackHealth = null;

            Vector3 myPos = transform.position;
            int mainLane = NearestLane(myPos.x);
            float coneDeg = CombatConfig.HelperConeHalfAngleDeg;

            IWeaponTarget bestMain = null;
            float bestMainZ = float.MinValue;
            IWeaponTarget bestNeighbour = null;
            float bestNeighbourZ = float.MinValue;

            for (int i = 0; i < TargetRegistry.All.Count; i++)
            {
                IWeaponTarget t = TargetRegistry.All[i];
                if (t == null || !t.IsAlive) continue;

                Vector3 to = t.Position - myPos;
                to.y = 0f;
                float dist = to.magnitude;
                if (dist < 0.1f || to.z >= 0f) continue; // цель только впереди (−Z)

                float radius = BodyRadiusOf(t);
                float angleDeg = Mathf.Atan2(Mathf.Abs(to.x), -to.z) * Mathf.Rad2Deg;
                float allowedDeg = coneDeg + Mathf.Atan(radius / dist) * Mathf.Rad2Deg;
                if (angleDeg > allowedDeg) continue;

                int lane = LaneOf(t);
                if (lane == mainLane)
                {
                    if (t.Position.z > bestMainZ) { bestMainZ = t.Position.z; bestMain = t; }
                }
                else if (Mathf.Abs(lane - mainLane) == 1)
                {
                    if (t.Position.z > bestNeighbourZ) { bestNeighbourZ = t.Position.z; bestNeighbour = t; }
                }
            }

            _target = bestMain != null ? bestMain : bestNeighbour;
            if (_target != null) return;

            // Fallback Q8: активная колонна наград, если она в конусе.
            if (CombatConfig.HelperShootColumnsWhenIdle && ActiveColumnProvider != null)
            {
                Transform col = ActiveColumnProvider();
                if (col != null)
                {
                    Vector3 to = col.position - myPos;
                    to.y = 0f;
                    if (to.z < 0f && to.magnitude > 0.1f &&
                        Mathf.Atan2(Mathf.Abs(to.x), -to.z) * Mathf.Rad2Deg <= coneDeg)
                    {
                        // Живость — уже при ВЫБОРЕ цели: провайдер во время
                        // финала ещё возвращает умирающую колонну (ряд
                        // продвигается только по Destroyed в конце развала).
                        IDamageable health = col.GetComponent<IDamageable>();
                        if (health == null || health.IsAlive)
                        {
                            _columnFallback = col;
                            _columnFallbackHealth = health;
                        }
                    }
                }
            }
        }

        private static int NearestLane(float x)
        {
            int best = 0;
            float bestD = float.MaxValue;
            for (int i = 0; i < CombatConfig.LanesX.Length; i++)
            {
                float d = Mathf.Abs(x - CombatConfig.LanesX[i]);
                if (d < bestD) { bestD = d; best = i; }
            }
            return best;
        }

        private static int LaneOf(IWeaponTarget t)
        {
            IZombieAgent zombie = t as IZombieAgent;
            if (zombie != null) return Mathf.Clamp(zombie.Lane, 0, CombatConfig.LaneCount - 1);
            return NearestLane(t.Position.x); // боссы/Гигант: линия по позиции
        }

        private static float BodyRadiusOf(IWeaponTarget t)
        {
            IZombieAgent zombie = t as IZombieAgent;
            if (zombie != null) return zombie.BodyRadius;
            if (t.IsBoss || t.IsGiant) return 1.0f;
            if (t.IsFatty) return 0.6f;
            return CombatConfig.DefaultBodyRadius;
        }
    }
}
