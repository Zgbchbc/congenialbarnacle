using UnityEngine;
using LastFrontier.Bosses;
using LastFrontier.Combat;
using LastFrontier.UI;

namespace LastFrontier.Animation
{
    /// <summary>
    /// Процедурный аниматор Гиганта с машиной (animation-spec.md §4;
    /// числа — спека специалиста по зомби §2.3–§2.7).
    ///
    /// Гигант — отдельный компонент Bosses.GiantZombie (не ZombieAgent):
    /// геймплей владеет фазами броска и публикует их в GameUiEvents.GiantPhaseChanged
    /// (Appeared/Carrying/Telegraph/Thrown) — драйвер подписывается и играет позы
    /// по таймингам из публичных полей GiantZombie (TelegraphLiftSeconds и др.).
    /// Машина (GiantZombie.CarGroup) — ребёнок корпуса: драйвер пишет только её
    /// локальные лаги/покачивание; отрыв, полёт, обломок — геймплей.
    /// </summary>
    [RequireComponent(typeof(GiantZombie))]
    [RequireComponent(typeof(ProceduralRig))]
    public sealed class GiantCarryDriver : MonoBehaviour
    {
        [Header("Поза несения (дельты к rest, градусы; калибровать на префабе)")]
        [Tooltip("Подъём рук из rest «руки вперёд» в «машина над головой» (плечи почти вертикально вверх).")]
        public float CarryShoulderPitch = -95f;
        public float CarryElbow = 8f;
        [Tooltip("Голова из-под кузова смотрит вверх: дельта pitch головы.")]
        public float CarryHeadPitch = -22f;

        private GiantZombie _giant;
        private ProceduralRig _rig;
        private Transform _car;
        private Vector3 _carRestPos;
        private Quaternion _carRestRot;

        private float _phase;
        private Vector3 _lastPos;
        private float _speedSm;
        private float _carRollSm, _carPitchSm;
        private float _regripT;
        private float _throwT = -1f;    // телеграф+бросок по фазам GiantZombie
        private float _recoverT = -1f;  // восстановление после Thrown
        private float _deathT = -1f;
        // Локального цикла атаки здесь больше нет: фаза — GiantZombie.AttackPhase01.
        private float _headPitchSm;

        private const float TwoPi = 6.2831853f;

        private void Awake()
        {
            _giant = GetComponent<GiantZombie>();
            _rig = GetComponent<ProceduralRig>();
            _regripT = 4.5f;
        }

        private void OnEnable()
        {
            if (_rig != null && !_rig.IsBound) _rig.Bind();
            _car = _giant != null ? _giant.CarGroup : null;
            if (_car != null)
            {
                _carRestPos = _car.localPosition;
                _carRestRot = _car.localRotation;
            }
            _lastPos = transform.position;
            _throwT = -1f; _recoverT = -1f; _deathT = -1f;
            GameUiEvents.GiantPhaseChanged += OnGiantPhase;
        }

        private void OnDisable()
        {
            GameUiEvents.GiantPhaseChanged -= OnGiantPhase;
            if (_rig != null && _rig.IsBound) _rig.ResetPose();
            if (_car != null)
            {
                _car.localPosition = _carRestPos;
                _car.localRotation = _carRestRot;
            }
        }

        private void OnGiantPhase(GiantPhase phase)
        {
            if (phase == GiantPhase.Telegraph && _throwT < 0f) _throwT = 0f;
            if (phase == GiantPhase.Thrown && _recoverT < 0f) { _recoverT = 0f; _throwT = -1f; }
        }

        private void Update()
        {
            if (_giant == null || _rig == null || !_rig.IsBound) return;
            float dt = Time.deltaTime;
            if (dt <= 0f) return;

            // ---------- смерть: замедленное падение назад; с машиной кузов падает за тело ----------
            if (!_giant.IsAlive)
            {
                if (_deathT < 0f) _deathT = 0f;
                _deathT += dt;
                float u = Mathf.Clamp01(_deathT / 1.1f); // вариант A ×1.3 от базы (спека §2.7)
                _headPitchSm = PoseMath.Damp(_headPitchSm, -25f, 0.10f, dt);
                DeathPose.ApplyBackwardFall(_rig, u, 0.42f, _headPitchSm);
                if (_car != null && _giant.HasCar)
                {
                    // кузов сначала «держится» руками, затем уходит назад за тело с лагом
                    float carU = Mathf.Clamp01(Mathf.Max(0f, u - 0.25f) / 0.75f);
                    _car.localRotation = _carRestRot * Quaternion.Euler(-30f * carU * carU, 0f, 0f);
                }
                return;
            }

            Vector3 pos = transform.position;
            Vector3 delta = pos - _lastPos; delta.y = 0f;
            _lastPos = pos;
            _speedSm = PoseMath.Damp(_speedSm, delta.magnitude / dt, 0.12f, dt);

            if (_throwT >= 0f)
            {
                _throwT += dt;
                PoseThrow(_throwT);
                return;
            }
            if (_recoverT >= 0f)
            {
                _recoverT += dt;
                PoseRecovery(_recoverT);
                if (_recoverT >= _giant.RecoverySeconds) _recoverT = -1f;
                return;
            }

            if (_giant.HasCar) PoseCarryWalk(dt);
            else PoseFreeWalk(dt);
        }

        // ==================================================================
        // Несение: походка под нагрузкой (strideLen 0.62, скорость 0.50 — геймплей)
        // ==================================================================
        private void PoseCarryWalk(float dt)
        {
            _phase += (_speedSm / 0.62f) * TwoPi * dt;
            float ph = PoseMath.SettleWarp(_phase, 0.25f); // падение 40% / подъём 60%
            float amp = 1f;

            // плоские тяжёлые шаги: голень почти не машет, ступня ставится всей подошвой
            float hipL = -14f * Mathf.Sin(ph) * amp;
            float hipR = -14f * Mathf.Sin(ph + Mathf.PI) * amp;
            float kneeL = 8f * Mathf.Max(0f, -Mathf.Sin(ph - 0.5f)) * amp + 4f;
            float kneeR = 8f * Mathf.Max(0f, -Mathf.Sin(ph + Mathf.PI - 0.5f)) * amp + 4f;
            float bob = -0.05f * (0.5f - 0.5f * Mathf.Cos(2f * ph));
            float bodyRoll = 5f * Mathf.Sin(ph) * amp; // жёсткий лимит: большой крен = уронит машину

            // руки держат машину: без качания; микродрожь нагрузки + редкие перехваты
            _regripT -= dt;
            float regrip = 0f;
            if (_regripT < 0f) _regripT = 4f + 2f * PoseMath.Hash01((int)(Time.time * 7f) + GetInstanceID());
            if (_regripT < 0.3f) regrip = Mathf.Sin((_regripT / 0.3f) * Mathf.PI); // проседание и выжим
            float tremor = 1.5f * Mathf.Sin(Time.time * 31f);
            float shPitch = CarryShoulderPitch + tremor + 4f * regrip;

            _rig.SetHipL(hipL, 0f, 5f);   // стойка шире плеч, ступни наружу — геометрией rest/разводом бёдер
            _rig.SetHipR(hipR, 0f, -5f);
            _rig.SetKneeL(kneeL, 0f, 0f);
            _rig.SetKneeR(kneeR, 0f, 0f);
            _rig.SetBody(-2f, 0f, bodyRoll); // поясница −6° и наклон +4° уже в rest модели; здесь — живой остаток
            _rig.SetBodyDrop(-bob - 0.03f * regrip);
            _rig.SetShL(shPitch, 0f, -10f);
            _rig.SetShR(shPitch, 0f, 10f);
            _rig.SetElL(CarryElbow, 0f, 0f);
            _rig.SetElR(CarryElbow, 0f, 0f);
            _headPitchSm = PoseMath.Damp(_headPitchSm, CarryHeadPitch, 0.16f, dt);
            _rig.SetHead(_headPitchSm, 0f, 0f);

            // машина — вторичная масса: roll корпуса ×0.8 с лагом τ≈0.15 + свой pitch ±2°
            if (_car != null)
            {
                _carRollSm = PoseMath.Damp(_carRollSm, -bodyRoll * 0.8f, 0.15f, dt);
                _carPitchSm = PoseMath.Damp(_carPitchSm, 2f * Mathf.Sin(ph * 0.5f), 0.15f, dt);
                _car.localRotation = _carRestRot * Quaternion.Euler(_carPitchSm, 0f, _carRollSm);
                Vector3 cp = _carRestPos;
                cp.y += 0.03f * regrip; // выжим кузова рывком при перехвате
                _car.localPosition = cp;
            }
        }

        // ==================================================================
        // Телеграф и бросок: фазы по публичным таймингам GiantZombie (сумма 1.2 с)
        // ==================================================================
        private void PoseThrow(float t)
        {
            float lift = _giant.TelegraphLiftSeconds;   // 0.45: остановка, присед, выжим
            float swing = _giant.TelegraphSwingSeconds; // 0.35: замах назад
            float release = _giant.ThrowReleaseSeconds; // 0.40: хлест и отпускание (release — внутри, по геймплею)
            float shPitch, bodyPitch, drop, carPitch = 0f, carBack = 0f;

            if (t < lift)
            {
                float k = PoseMath.Smooth01(t / lift);
                drop = 0.14f * k;                        // присед с кузовом
                bodyPitch = 8f * k;
                shPitch = CarryShoulderPitch - 6f * k;   // руки полностью прямые, машина ещё выше
                carPitch = -4f * k;
                _rig.SetKneeL(45f * k, 0f, 0f);
                _rig.SetKneeR(45f * k, 0f, 0f);
                _rig.SetHipL(-20f * k, 0f, 5f);
                _rig.SetHipR(-20f * k, 0f, -5f);
            }
            else if (t < lift + swing)
            {
                float k = PoseMath.Smooth01((t - lift) / swing);
                drop = 0.14f - 0.04f * k;
                bodyPitch = Mathf.Lerp(8f, -8f, k);       // корпус отклоняется назад
                shPitch = CarryShoulderPitch - 6f + 10f * k;
                carPitch = Mathf.Lerp(-4f, 15f, k);      // кузов носом вверх за голову
                carBack = 0.35f * k;                     // кузов уходит назад на 0.35 м (локальный +Z рига — калибровать знаком)
                float tremor = 1.5f * Mathf.Sin(t * 47f); // дрожь напряжения
                shPitch += tremor;
                _rig.SetKneeL(45f - 15f * k, 0f, 0f);
                _rig.SetKneeR(45f - 30f * k, 0f, 0f);
                _rig.SetHipL(-20f + 8f * k, 0f, 5f);
                _rig.SetHipR(-20f - 18f * k, 0f, -5f);    // шаг назад в упор
            }
            else if (t < lift + swing + release)
            {
                float k = PoseMath.Smooth01((t - lift - swing) / release);
                drop = 0.10f + 0.06f * k;
                bodyPitch = Mathf.Lerp(-8f, 18f, k);     // резкий наклон вперёд
                shPitch = Mathf.Lerp(CarryShoulderPitch + 4f, CarryShoulderPitch + 95f, k); // руки хлещут вперёд-вниз через верх
                carPitch = Mathf.Lerp(15f, 30f, k);
                carBack = 0.35f * (1f - k);
            }
            else
            {
                // геймплей публикует Thrown — дальше PoseRecovery; здесь просто держим крайнюю позу
                drop = 0.16f; bodyPitch = 18f;
                shPitch = CarryShoulderPitch + 95f;
            }

            _rig.SetBody(bodyPitch, 0f, 0f);
            _rig.SetBodyDrop(drop);
            _rig.SetShL(shPitch, 0f, -10f);
            _rig.SetShR(shPitch, 0f, 10f);
            _rig.SetElL(CarryElbow, 0f, 0f);
            _rig.SetElR(CarryElbow, 0f, 0f);
            _headPitchSm = PoseMath.Damp(_headPitchSm, -10f, 0.10f, Time.deltaTime);
            _rig.SetHead(_headPitchSm, 0f, 0f);

            if (_car != null && _giant.HasCar)
            {
                _car.localRotation = _carRestRot * Quaternion.Euler(carPitch, 0f, 0f);
                Vector3 cp = _carRestPos;
                cp.z += carBack;
                cp.y += (t < _giant.TelegraphLiftSeconds) ? 0.12f * PoseMath.Smooth01(t / _giant.TelegraphLiftSeconds) : 0.12f;
                _car.localPosition = cp;
            }
        }

        /// <summary>Восстановление 0.5 с: руки из бросковой позы — в обычную зомби-позу,
        /// плечи ниже обычного на 0.03 (руки «отходят») — спад позы к rest походки без груза.</summary>
        private void PoseRecovery(float t)
        {
            float k = PoseMath.Smooth01(t / Mathf.Max(0.05f, _giant.RecoverySeconds));
            float shPitch = Mathf.Lerp(CarryShoulderPitch + 95f, 20f, k); // к «руки вперёд» rest: остаток даёт PoseFreeWalk
            _rig.SetBody(Mathf.Lerp(18f, 0f, k), 0f, 0f);
            _rig.SetBodyDrop(Mathf.Lerp(0.16f, 0.03f, k));
            _rig.SetShL(shPitch, 0f, -6f);
            _rig.SetShR(shPitch, 0f, 6f);
            _rig.SetElL(Mathf.Lerp(CarryElbow, 0f, k), 0f, 0f);
            _rig.SetElR(Mathf.Lerp(CarryElbow, 0f, k), 0f, 0f);
            _rig.SetKneeL(0f, 0f, 0f);
            _rig.SetKneeR(0f, 0f, 0f);
            _rig.SetHipL(0f, 0f, 0f);
            _rig.SetHipR(0f, 0f, 0f);
            _headPitchSm = PoseMath.Damp(_headPitchSm, 0f, 0.12f, Time.deltaTime);
            _rig.SetHead(_headPitchSm, 0f, 0f);
        }

        // ==================================================================
        // Без машины: тяжёлая походка (strideLen 0.95) + атака двумя руками (цикл 1.1, удар 0.50)
        // ==================================================================
        private void PoseFreeWalk(float dt)
        {
            _phase += (_speedSm / 0.95f) * TwoPi * dt;
            float ph = PoseMath.SettleWarp(_phase, 0.2f);
            float hipL = -20f * Mathf.Sin(ph);
            float hipR = -20f * Mathf.Sin(ph + Mathf.PI);
            float kneeL = 26f * Mathf.Max(0f, -Mathf.Sin(ph - 0.6f)) + 4f;
            float kneeR = 26f * Mathf.Max(0f, -Mathf.Sin(ph + Mathf.PI - 0.6f)) + 4f;
            float bob = -0.04f * (0.5f - 0.5f * Mathf.Cos(2f * ph));
            float roll = 4f * Mathf.Sin(ph);
            float shL = 6f * Mathf.Sin(ph + 0.35f);
            float shR = 6f * Mathf.Sin(ph + Mathf.PI + 0.55f);
            float drop = -bob + 0.03f; // плечи после броска опущены: корпус в целом ниже
            float bodyPitch = 2.5f * Mathf.Sin(2f * ph - 0.5f);

            // атака у рубежа: фаза публикуется геймплеем (GiantZombie.AttackPhase01) —
            // поза синхронна с реальным моментом урона. Локального цикла больше нет:
            // он давал рассинхрон ±0,1 с (animation-spec §11 п.3).
            float attackPhase = _giant.AttackPhase01;
            if (attackPhase >= 0f)
            {
                float cycle = _giant.AttackCycleSeconds;
                float t = attackPhase * cycle;
                float strike = _giant.AttackHitMoment;
                float aPitch, aSh, aDrop;
                if (t < strike - 0.10f)
                {
                    float k = PoseMath.Smooth01(t / (strike - 0.10f));
                    aPitch = Mathf.Lerp(0f, -12f, k); aSh = Mathf.Lerp(0f, -30f, k); aDrop = 0f;
                }
                else if (t < strike + 0.12f)
                {
                    float k = PoseMath.Smooth01((t - strike + 0.10f) / 0.22f);
                    aPitch = Mathf.Lerp(-12f, 18f, k); aSh = Mathf.Lerp(-30f, 38f, k); aDrop = 0.10f * k; // удар двумя руками сверху вниз
                }
                else
                {
                    float k = PoseMath.Smooth01((t - strike - 0.12f) / Mathf.Max(0.05f, cycle - strike - 0.12f));
                    aPitch = Mathf.Lerp(18f, 0f, k); aSh = Mathf.Lerp(38f, 0f, k); aDrop = 0.10f * (1f - k);
                }
                bodyPitch = aPitch; shL = aSh; shR = aSh * 0.95f; drop = aDrop + 0.03f;
                hipL *= 0.2f; hipR *= 0.2f; kneeL *= 0.2f; kneeR *= 0.2f;
            }

            _rig.SetHipL(hipL, 0f, 0f);
            _rig.SetHipR(hipR, 0f, 0f);
            _rig.SetKneeL(kneeL, 0f, 0f);
            _rig.SetKneeR(kneeR, 0f, 0f);
            _rig.SetBody(bodyPitch, 0f, roll);
            _rig.SetBodyDrop(drop);
            _rig.SetShL(shL, 0f, 6f);
            _rig.SetShR(shR, 0f, -6f);
            _rig.SetElL(5f * Mathf.Sin(ph), 0f, 0f);
            _rig.SetElR(5f * Mathf.Sin(ph + Mathf.PI), 0f, 0f);
            _headPitchSm = PoseMath.Damp(_headPitchSm, 4f * Mathf.Sin(2f * ph - 1f), 0.14f, dt);
            _rig.SetHead(_headPitchSm, 0f, 0f);
        }
    }
}
