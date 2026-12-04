using UnityEngine;
using LastFrontier.Combat;
using LastFrontier.Core;
using LastFrontier.Entities;

namespace LastFrontier.Animation
{
    /// <summary>
    /// Процедурный аниматор зомби (animation-spec.md §§2–8): походка по типам,
    /// увечья, атака у рубежа, флинч, каноническая смерть «назад + лёжка»,
    /// цепочка падения безногого в Ползуна, цикл ползания.
    ///
    /// Источники истины, из которых драйвер только ЧИТАЕТ:
    ///  - ZombieAgent: Kind, Mutilation, MissingArms, IsAttacking/AttackPhase01,
    ///    IsAirborne, IsFallenTransition, DeathFallProgress, CurrentHp (флинч по падению HP);
    ///  - ZombieStats: StrikeMoment / AttackCycleDuration (момент урона не сдвигать!);
    ///  - скорость особи — из фактического смещения root (геймплей владеет root,
    ///    анимация root НЕ двигает никогда).
    /// Поза = rest пивотов (ProceduralRig) + аддитивные смещения каналов в градусах.
    /// Положительный pitch канала = вперёд (к герою). Rest-поза моделей уже содержит
    /// статичную позу анатомии (руки вперёд, провис запястий, кифоз) — драйвер её не дублирует.
    ///
    /// Гигант с машиной этим драйвером НЕ анимируется (см. GiantCarryDriver):
    /// при наличии Bosses.GiantZombie на объекте драйвер самовыключается.
    /// </summary>
    [RequireComponent(typeof(ZombieAgent))]
    [RequireComponent(typeof(ProceduralRig))]
    public sealed class ZombiePoseDriver : MonoBehaviour
    {
        public enum StumpSide { None, Left, Right }

        [Header("Вариант модели на этом префабе (ставит модельер/спавнер)")]
        [Tooltip("Сторона отсутствующей руки у варианта модели. None = обе руки целы.")]
        public StumpSide ArmStump = StumpSide.None;
        [Tooltip("Сторона отсутствующей ноги у варианта модели.")]
        public StumpSide LegStump = StumpSide.None;
        [Tooltip("Модель — гигантский Толстяк потока (FattyGiant): походка Толстяка тяжелее и медленнее.")]
        public bool IsFattyGiantModel;

        private ZombieAgent _agent;
        private ProceduralRig _rig;

        // --- состояние цикла ---
        private float _phase;            // фаза ходьбы, рад (продвигается по ДИСТАНЦИИ, не по времени)
        private Vector3 _lastPos;
        private float _speedSm;          // сглаженная фактическая скорость, м/с
        private float _headPitchSm, _headYawSm, _headRollSm;   // запаздывающие каналы головы
        private float _attackBlend;      // 0 = ходьба, 1 = атака
        private float _idleBlend;        // 0 = движение, 1 = стойка/idle

        // --- флинч (по падению HP) ---
        private float _lastHp = -1f;
        private float _flinchT = 99f;    // время с начала флинча
        private float _flinchDur = 0.16f;
        private float _flinchAmp = 1f;   // 1 = лёгкий, ~1.8 = тяжёлый
        private float _flinchCooldown;

        // --- особь ---
        private float _vPh, _vAmp, _vSpd, _vRoll;
        private float _stumbleT;         // таймер микрозапинки обычного/Прыгуна
        private float _dozeT;            // таймер дремы Сонника
        private float _jumpT = -1f;      // таймер позы прыжка Прыгуна
        private bool _wasAirborne;

        // --- одноразовые позы по явным вызовам геймплея (хуки спеки §5) ---
        private float _throwT = -1f;     // бросок Метателя, 1.05 с
        private float _signalT = -1f;    // крик Гудка, 1.30 с

        // --- цепочка падения безногого (константы ZombieAgent: 0.42 / 0.50 / 1.05) ---
        private float _fallT = -1f;

        private const float TwoPi = 6.2831853f;

        private void Awake()
        {
            _agent = GetComponent<ZombieAgent>();
            _rig = GetComponent<ProceduralRig>();
            if (GetComponent<LastFrontier.Bosses.GiantZombie>() != null)
            {
                enabled = false; // Гигант с машиной — зона GiantCarryDriver
                return;
            }
            int seed = GetInstanceID();
            _vPh = PoseMath.Hash01(seed) * TwoPi;
            _vAmp = 0.85f + 0.30f * PoseMath.Hash01(seed + 7);
            _vSpd = 0.92f + 0.16f * PoseMath.Hash01(seed + 13);
            _vRoll = -2f + 4f * PoseMath.Hash01(seed + 29);
            _stumbleT = 5f + 4f * PoseMath.Hash01(seed + 31);
            _dozeT = 6f + 4f * PoseMath.Hash01(seed + 37);
        }

        private void OnEnable()
        {
            if (_rig != null && !_rig.IsBound) _rig.Bind();
            _lastPos = transform.position;
            _lastHp = -1f;
            _phase = _vPh;
            _flinchT = 99f;
            _fallT = -1f;
            _throwT = -1f;
            _signalT = -1f;
            _jumpT = -1f;
        }

        private void OnDisable()
        {
            if (_rig != null && _rig.IsBound) _rig.ResetPose();
        }

        /// <summary>Хук геймплея: поза броска Метателя (спека §5.3). Вызывать в момент
        /// начала игрового цикла броска; release снаряда геймплей держит на 0.53 с —
        /// поза сверена с этой точкой.</summary>
        public void PlayThrowPose() { if (_throwT < 0f) _throwT = 0f; }

        /// <summary>Хук геймплея: поза крика Гудка (спека §5.4), 1.30 с.</summary>
        public void PlaySignalPose() { if (_signalT < 0f) _signalT = 0f; }

        private void Update()
        {
            if (_agent == null || _rig == null || !_rig.IsBound) return;
            float dt = Time.deltaTime;
            if (dt <= 0f) return;

            // ---------- смерть: канон «назад + лёжка» ----------
            if (!_agent.IsAlive)
            {
                float u = Mathf.Clamp01(_agent.DeathFallProgress);
                _headPitchSm = PoseMath.Damp(_headPitchSm, -25f, 0.08f, dt);
                if (_agent.Kind == ZombieKind.Crawler)
                {
                    // Ползун уже у земли: оседание на месте (mutilation-spec §5.3).
                    _rig.SetBody(6f * u, 0f, 8f * u);
                    _rig.SetBodyDrop(0.10f * u);
                    _rig.SetHead(_headPitchSm * 0.5f, 0f, 25f * u);
                    _rig.SetShL(0f, 0f, 30f * u);
                    _rig.SetShR(0f, 0f, -30f * u);
                }
                else
                {
                    float drop = _agent.Kind == ZombieKind.Fatty ? 0.38f : 0.35f;
                    DeathPose.ApplyBackwardFall(_rig, u, drop, _headPitchSm);
                    ApplyStumpDeathExtras(u);
                }
                return;
            }

            // ---------- фактическая скорость из смещения root ----------
            Vector3 pos = transform.position;
            Vector3 delta = pos - _lastPos;
            delta.y = 0f;
            _lastPos = pos;
            float rawSpeed = delta.magnitude / dt;
            _speedSm = PoseMath.Damp(_speedSm, rawSpeed, 0.10f, dt);

            // ---------- флинч по падению HP ----------
            if (_lastHp < 0f) _lastHp = _agent.CurrentHp;
            _flinchCooldown -= dt;
            if (_agent.CurrentHp < _lastHp - 0.01f && _flinchCooldown <= 0f)
            {
                float frac = (_lastHp - _agent.CurrentHp) / Mathf.Max(1f, _agent.MaxHp);
                bool heavy = frac >= 0.12f;
                _flinchDur = heavy ? 0.30f : 0.16f;
                _flinchAmp = heavy ? 1.8f : 1f;
                _flinchT = Mathf.Min(_flinchT, 0.04f); // мягкий рестарт без дёргания (спека §6)
                _flinchCooldown = 0.10f;
            }
            _lastHp = _agent.CurrentHp;
            _flinchT += dt;
            float flinch = PoseMath.FlinchCurve(_flinchT / _flinchDur) * _flinchAmp;

            // ---------- цепочка падения безногого → Ползун ----------
            if (_agent.IsFallenTransition)
            {
                if (_fallT < 0f) _fallT = 0f;
                _fallT += dt;
                PoseFallTransition(_fallT);
                return;
            }
            _fallT = -1f;

            // ---------- фаза ходьбы по дистанции ----------
            PoseParams p = GetParams(_agent.Kind);
            float stride = p.StrideLen * (LegStump != StumpSide.None ? 0.67f : 1f); // безногий: 0.70 против 1.05
            _phase += (_speedSm * _vSpd / Mathf.Max(0.1f, stride)) * TwoPi * dt;
            float ph = _phase;

            // ---------- одноразовые позы ----------
            if (_throwT >= 0f) { _throwT += dt; if (_throwT > 1.05f) _throwT = -1f; }
            if (_signalT >= 0f) { _signalT += dt; if (_signalT > 1.30f) _signalT = -1f; }

            // ---------- Прыгун: поза прыжка по IsAirborne ----------
            if (_agent.Kind == ZombieKind.Jumper)
            {
                bool air = _agent.IsAirborne;
                if (air && !_wasAirborne) _jumpT = 0f;
                if (_jumpT >= 0f)
                {
                    _jumpT += dt;
                    if (_jumpT > 0.55f && !air) _jumpT = -1f;
                }
                _wasAirborne = air;
            }

            // ---------- атака ----------
            float attackTarget = _agent.IsAttacking ? 1f : 0f;
            _attackBlend = PoseMath.Damp(_attackBlend, attackTarget, 0.07f, dt);
            float idleTarget = (_speedSm < 0.05f && !_agent.IsAttacking) ? 1f : 0f;
            _idleBlend = PoseMath.Damp(_idleBlend, idleTarget, 0.25f, dt);

            if (_agent.Kind == ZombieKind.Crawler)
            {
                PoseCrawler(ph, dt, flinch);
                return;
            }

            PoseStanding(ph, p, dt, flinch);
        }

        // ==================================================================
        // Параметры типов (animation-spec.md §3; наследуют базовую походку §2)
        // ==================================================================
        private struct PoseParams
        {
            public float StrideLen;    // длина полного цикла (2 шага), м
            public float HipAmp;       // амплитуда маха бедра «здоровой» ноги, град
            public float HipAmpDrag;   // амплитуда волочащейся ноги
            public float KneeAmp;      // сгиб колена в переносе
            public float BobDepth;     // глубина Down, м
            public float SettleK;      // фазовая деформация settle (0 = чистый синус)
            public float RollAmp;      // переваливание корпуса
            public float ShAmp;        // качание плеч поверх rest-позы
            public float HeadTau;      // запаздывание головы, с
        }

        private PoseParams GetParams(ZombieKind kind)
        {
            PoseParams p;
            p.StrideLen = 1.05f; p.HipAmp = 26f; p.HipAmpDrag = 13f; p.KneeAmp = 38f;
            p.BobDepth = 0.028f; p.SettleK = 0f; p.RollAmp = 3.5f; p.ShAmp = 7f; p.HeadTau = 0.12f;
            switch (kind)
            {
                case ZombieKind.Fatty:
                    p.StrideLen = 0.78f; p.HipAmp = 15f; p.HipAmpDrag = 15f; p.KneeAmp = 22f;
                    p.BobDepth = IsFattyGiantModel ? 0.055f : 0.045f;
                    p.SettleK = 0.25f; p.RollAmp = IsFattyGiantModel ? 8f : 7f;
                    p.ShAmp = 4f; p.HeadTau = 0.16f;
                    break;
                case ZombieKind.Jumper:
                    p.StrideLen = 1.15f; p.HipAmpDrag = 22f; p.ShAmp = 10f;
                    break;
                case ZombieKind.Sleeper:
                    p.StrideLen = 0.85f; p.HipAmp = 18f; p.HipAmpDrag = 9f;
                    p.BobDepth = 0.04f; p.SettleK = 0.30f; p.ShAmp = 4f; p.HeadTau = 0.15f;
                    break;
                case ZombieKind.Giant:
                    // Без машины (Гигант-носитель анимируется GiantCarryDriver;
                    // сюда попадаем только если компонента босса нет — страховка).
                    p.StrideLen = 0.95f; p.HipAmp = 20f; p.HipAmpDrag = 20f;
                    p.BobDepth = 0.04f; p.SettleK = 0.2f; p.RollAmp = 4f; p.ShAmp = 6f;
                    break;
            }
            return p;
        }

        // ==================================================================
        // Стоячая походка + слои (атака / бросок / крик / прыжок / флинч / idle)
        // ==================================================================
        private void PoseStanding(float ph, PoseParams p, float dt, float flinch)
        {
            float amp = Mathf.Clamp(_speedSm / 1.14f, 0.8f, 1.35f) * _vAmp;
            float walkW = (1f - _attackBlend) * (1f - _idleBlend);
            float phW = PoseMath.SettleWarp(ph, p.SettleK);

            // микрозапинка обычного/Прыгуна: раз в 5–9 с на 0.25 с ноги «подкашиваются»
            float stumble = 1f;
            if (_agent.Kind == ZombieKind.Normal || _agent.Kind == ZombieKind.Jumper)
            {
                _stumbleT -= dt;
                if (_stumbleT < 0f) _stumbleT = 5f + 4f * PoseMath.Hash01((int)(Time.time * 10f) + GetInstanceID());
                if (_stumbleT < 0.25f) stumble = 0.5f;
            }
            // дрема Сонника
            float doze = 1f;
            if (_agent.Kind == ZombieKind.Sleeper)
            {
                _dozeT -= dt;
                if (_dozeT < 0f) _dozeT = 6f + 4f * PoseMath.Hash01((int)(Time.time * 10f) + GetInstanceID() + 3);
                if (_dozeT < 0.5f) doze = 0.35f;
            }
            amp *= stumble * doze;

            bool legL = LegStump == StumpSide.Left;
            bool legR = LegStump == StumpSide.Right;
            bool legless = legL || legR;
            // безногий: неравномерный цикл 65/35 (деформация фазы mutilation-spec §1.2)
            float phLeg = legless ? ph + 0.45f * Mathf.Sin(ph) : phW;

            float hipAmpL = p.HipAmp * (legL ? 0.3f : 1f);
            float hipAmpR = p.HipAmp * (legR ? 0.3f : 1f);
            // волочащаяся нога базового цикла: правая у Normal (или по культе)
            float dragL = legL ? 1f : 0f;
            float dragR = (!legless && _agent.Kind == ZombieKind.Normal) ? 1f : 0f;
            if (legR) dragL = 1f;

            float hipL = -Mathf.Sin(phLeg) * Mathf.Lerp(p.HipAmp, p.HipAmpDrag, dragL) * amp * walkW;
            float hipR = -Mathf.Sin(phLeg + Mathf.PI) * Mathf.Lerp(p.HipAmp, p.HipAmpDrag, dragR) * amp * walkW;
            if (legless) { hipL *= legL ? 0.35f : 1.15f; hipR *= legR ? 0.35f : 1.15f; }

            float kneeL = Mathf.Max(0f, -Mathf.Sin(phLeg - 0.6f)) * p.KneeAmp * amp * walkW + (dragL > 0f ? 18f : 4f);
            float kneeR = Mathf.Max(0f, -Mathf.Sin(phLeg + Mathf.PI - 0.6f)) * p.KneeAmp * amp * walkW + (dragR > 0f ? 18f : 4f);
            if (legL) kneeL = 6f;
            if (legR) kneeR = 6f;

            // корпус: bob (глубже на волочащейся стороне), roll, кивок
            float bob = -p.BobDepth * (0.5f - 0.5f * Mathf.Cos(2f * phW)) * walkW;
            if (dragR > 0f || legR) bob -= 0.014f * Mathf.Max(0f, Mathf.Sin(phW)) * walkW;
            if (legless) bob -= 0.05f * Mathf.Max(0f, Mathf.Sin(phLeg)) * walkW; // провал в сторону культи
            float bodyRoll = p.RollAmp * Mathf.Sin(phW) * amp * walkW + _vRoll
                             + (legless ? (legL ? -5f : 5f) * Mathf.Max(0f, Mathf.Sin(phLeg)) * walkW + (legL ? -3f : 3f) : 0f)
                             + (ArmStump != StumpSide.None ? (ArmStump == StumpSide.Left ? -2f : 2f) : 0f);
            float bodyPitch = 2.5f * Mathf.Sin(2f * phW - 0.5f) * amp * walkW
                              + (legless ? 6f : 0f)
                              + flinch * -5f * _flinchAmp
                              + _idleBlend * 1.5f * Mathf.Sin(Time.time * 1.6f + _vPh); // дыхание стойки

            // руки: качание НЕ в противофазе ногам (асимметрия зомби), предплечье запаздывает на 0.5 рад
            float shAmpL = p.ShAmp * (ArmStump == StumpSide.Left ? 1.3f : 1f);
            float shAmpR = p.ShAmp * (ArmStump == StumpSide.Right ? 1.3f : 1f);
            if (legless) { shAmpL *= 1.25f; shAmpR *= 1.25f; }
            float shL = Mathf.Sin(ph + 0.35f) * shAmpL * amp * walkW;
            float shR = Mathf.Sin(ph + Mathf.PI + 0.55f) * shAmpR * 0.75f * amp * walkW;
            float elL = Mathf.Sin(ph + 0.35f - 0.5f) * shAmpL * 1.1f * amp * walkW;
            float elR = Mathf.Sin(ph + Mathf.PI + 0.55f - 0.5f) * shAmpR * 0.85f * amp * walkW;
            float shAbdL = 6f + 2f * Mathf.Sin(ph * 0.5f + _vPh) + (legless ? 8f : 0f);
            float shAbdR = -(6f + 2f * Mathf.Sin(ph * 0.5f + _vPh + 1.3f)) - (legless ? 8f : 0f);
            if (_agent.Kind == ZombieKind.Fatty) { shAbdL += 8f; shAbdR -= 8f; } // руки разведены массой торса

            // Сонник: голова клюёт не в такт шагам
            float headPitchTarget = 5f * Mathf.Sin(2f * ph - 1.1f) * amp * walkW + flinch * -10f * _flinchAmp;
            float headYawTarget = 7f * Mathf.Sin(0.5f * ph + _vPh) * walkW;
            float headRollTarget = 4f * Mathf.Sin(ph - 0.8f) * amp * walkW;
            if (_agent.Kind == ZombieKind.Sleeper)
            {
                headPitchTarget += 22f * walkW + (doze < 1f ? 10f : 0f); // подбородок к груди поверх rest
                headYawTarget = 9f * Mathf.Sin(0.33f * ph + _vPh);
            }
            if (legless) headRollTarget -= (legL ? -4f : 4f) * Mathf.Max(0f, Mathf.Sin(phLeg)) * walkW; // голова держит горизонт
            _headPitchSm = PoseMath.Damp(_headPitchSm, headPitchTarget, p.HeadTau, dt);
            _headYawSm = PoseMath.Damp(_headYawSm, headYawTarget, p.HeadTau, dt);
            _headRollSm = PoseMath.Damp(_headRollSm, headRollTarget, p.HeadTau, dt);

            // ---------- слой атаки (перебивает руки и корпус, ноги затухают) ----------
            if (_attackBlend > 0.01f)
            {
                float cycle = ZombieStats.AttackCycleDuration(_agent.Kind);
                float t = _agent.AttackPhase01 * cycle;
                float strike = ZombieStats.StrikeMoment(_agent.Kind);
                float aPitch, aSh, aEl, aDrop;
                AttackPose(t, strike, cycle, out aPitch, out aSh, out aEl, out aDrop);
                float w = _attackBlend;
                bodyPitch = Mathf.Lerp(bodyPitch, aPitch, w);
                shL = Mathf.Lerp(shL, aSh, w);
                shR = Mathf.Lerp(shR, aSh * 0.92f, w);
                elL = Mathf.Lerp(elL, aEl, w);
                elR = Mathf.Lerp(elR, aEl * 0.9f, w);
                bob = Mathf.Lerp(bob, aDrop, w);
                hipL *= 1f - w; hipR *= 1f - w; kneeL *= 1f - w; kneeR *= 1f - w;
            }

            // ---------- однорукая/безрукая атака и поза ----------
            if (ArmStump == StumpSide.Left) { shL *= 1.3f; }
            if (ArmStump == StumpSide.Right) { shR *= 1.3f; }
            if (_agent.MissingArms >= 2)
            {
                // без обеих рук: культи болтаются синфазно с bob, атака — выпад головой (спека §6.3)
                shL = 5f * Mathf.Sin(2f * phW) * walkW;
                shR = 5f * Mathf.Sin(2f * phW + 0.4f) * walkW;
                elL = elR = 0f;
                if (_attackBlend > 0.01f)
                {
                    float cycle = ZombieStats.AttackCycleDuration(_agent.Kind);
                    float t = _agent.AttackPhase01 * cycle;
                    float strike = ZombieStats.StrikeMoment(_agent.Kind);
                    float k = HeadbuttCurve(t, strike, cycle);
                    bodyPitch = Mathf.Lerp(bodyPitch, 26f * k, _attackBlend);
                    _headPitchSm = Mathf.Lerp(_headPitchSm, 30f * k, _attackBlend);
                }
            }

            // ---------- бросок Метателя / крик Гудка (одноразовые позы поверх) ----------
            if (_throwT >= 0f && _agent.Kind == ZombieKind.Thrower)
            {
                float sPitch, sEl, sYaw;
                ThrowPose(_throwT, out sPitch, out sEl, out sYaw);
                shR = sPitch; elR = sEl;
                _rig.SetBody(bodyPitch, sYaw, bodyRoll);
            }
            else if (_signalT >= 0f && _agent.Kind == ZombieKind.Honker)
            {
                float sPitch, sHead;
                SignalPose(_signalT, out sPitch, out sHead);
                shL = sPitch; shR = sPitch * 0.95f;
                _headPitchSm = Mathf.Lerp(_headPitchSm, sHead, 0.5f);
                _rig.SetBody(bodyPitch * 0.4f, 0f, bodyRoll);
            }
            else
            {
                _rig.SetBody(bodyPitch, 2f * Mathf.Sin(phW) * amp * walkW, bodyRoll);
            }

            // ---------- прыжок Прыгуна ----------
            if (_jumpT >= 0f && _agent.Kind == ZombieKind.Jumper)
            {
                float u = Mathf.Clamp01(_jumpT / 0.55f);
                float tuck = Mathf.Sin(u * Mathf.PI);
                hipL = Mathf.Lerp(hipL, -45f * tuck, 0.8f);
                hipR = Mathf.Lerp(hipR, -45f * tuck, 0.8f);
                kneeL = Mathf.Lerp(kneeL, 70f * tuck, 0.8f);
                kneeR = Mathf.Lerp(kneeR, 70f * tuck, 0.8f);
                shL = Mathf.Lerp(shL, -35f * tuck, 0.6f);
                shR = Mathf.Lerp(shR, -35f * tuck, 0.6f);
            }

            _rig.SetHipL(hipL, 0f, _agent.Kind == ZombieKind.Fatty ? 7f : 0f);
            _rig.SetHipR(hipR, 0f, _agent.Kind == ZombieKind.Fatty ? -7f : 0f);
            _rig.SetKneeL(kneeL, 0f, 0f);
            _rig.SetKneeR(kneeR, 0f, 0f);
            _rig.SetBodyDrop(-bob);
            _rig.SetShL(shL, 0f, shAbdL);
            _rig.SetShR(shR, 0f, shAbdR);
            _rig.SetElL(elL, 0f, 0f);
            _rig.SetElR(elR, 0f, 0f);
            _rig.SetHead(_headPitchSm, _headYawSm, _headRollSm);
        }

        /// <summary>Поза атаки по времени цикла: anticipation → strike (снап) → hold → recovery.
        /// Точка урона strikeMoment — из ZombieStats, поза обязана достичь крайней точки
        /// точно к ней (animation-spec.md §6.1).</summary>
        private void AttackPose(float t, float strike, float cycle, out float bodyPitch, out float sh, out float el, out float drop)
        {
            float antEnd = Mathf.Max(0.05f, strike - 0.08f);
            if (t < antEnd)
            {
                float k = PoseMath.Smooth01(t / antEnd);
                bodyPitch = Mathf.Lerp(0f, -10f, k);       // корпус отклоняется назад
                sh = Mathf.Lerp(0f, -25f, k);              // руки поднимаются и отводятся назад (дельта к rest «руки вперёд»)
                el = Mathf.Lerp(0f, 10f, k);
                drop = 0f;
            }
            else if (t < strike + 0.10f)
            {
                float k = PoseMath.Smooth01((t - antEnd) / Mathf.Max(0.03f, strike + 0.10f - antEnd));
                bodyPitch = Mathf.Lerp(-10f, 14f, k);      // резкий выпад вперёд
                sh = Mathf.Lerp(-25f, 30f, k);             // руки хлещут вниз-вперёд (царапание)
                el = Mathf.Lerp(10f, -8f, k);
                drop = 0.05f * k;
            }
            else
            {
                float k = PoseMath.Smooth01((t - strike - 0.10f) / Mathf.Max(0.05f, cycle - strike - 0.10f));
                bodyPitch = Mathf.Lerp(14f, 0f, k);
                sh = Mathf.Lerp(30f, 0f, k);
                el = Mathf.Lerp(-8f, 0f, k);
                drop = 0.05f * (1f - k);
            }
            // Тяжёлая атака Толстяка/Гиганта: глубже выпад (StrikeDamage читается из ZombieStats)
            if (_agent.Kind == ZombieKind.Fatty || _agent.Kind == ZombieKind.Giant)
            {
                bodyPitch *= 1.25f;
                drop *= 1.8f;
            }
            if (ArmStump != StumpSide.None) bodyPitch *= 1.15f; // однорукий бьёт всем телом
        }

        /// <summary>Выпад головой безрукого: anticipation назад → удар лбом к моменту урона.</summary>
        private float HeadbuttCurve(float t, float strike, float cycle)
        {
            float antEnd = Mathf.Max(0.05f, strike - 0.10f);
            if (t < antEnd) return -0.25f * PoseMath.Smooth01(t / antEnd);
            if (t < strike + 0.08f) return Mathf.Lerp(-0.25f, 1f, PoseMath.Smooth01((t - antEnd) / Mathf.Max(0.03f, strike + 0.08f - antEnd)));
            return Mathf.Lerp(1f, 0f, PoseMath.Smooth01((t - strike - 0.08f) / Mathf.Max(0.05f, cycle - strike - 0.08f)));
        }

        /// <summary>Бросок Метателя, 1.05 с: замах 0.45 (рука за голову, корпус скручен) →
        /// хлест 0.16 (release геймплея на 0.53 с суммарно) → follow-through → восстановление.</summary>
        private void ThrowPose(float t, out float shPitch, out float el, out float bodyYaw)
        {
            if (t < 0.45f)
            {
                float k = PoseMath.Smooth01(t / 0.45f);
                shPitch = Mathf.Lerp(-15f, 125f, k);   // рука уходит назад-вверх за голову (дельта к rest)
                el = Mathf.Lerp(0f, 70f, k);
                bodyYaw = Mathf.Lerp(0f, -14f, k);
            }
            else if (t < 0.61f)
            {
                float k = (t - 0.45f) / 0.16f;
                shPitch = Mathf.Lerp(125f, -30f, k);   // хлест вперёд-вниз через верх
                el = Mathf.Lerp(70f, -5f, k);
                bodyYaw = Mathf.Lerp(-14f, 8f, k);
            }
            else if (t < 0.86f)
            {
                float k = PoseMath.Smooth01((t - 0.61f) / 0.25f);
                shPitch = Mathf.Lerp(-30f, -15f, k);
                el = Mathf.Lerp(-5f, 0f, k);
                bodyYaw = Mathf.Lerp(8f, 0f, k);
            }
            else
            {
                float k = PoseMath.Smooth01((t - 0.86f) / 0.19f);
                shPitch = Mathf.Lerp(-15f, 0f, k);
                el = 0f;
                bodyYaw = 0f;
            }
        }

        /// <summary>Крик Гудка, 1.30 с: вдох (голова назад) → крик (голова вперёд, дрожь) → выдох.</summary>
        private void SignalPose(float t, out float shPitch, out float headPitch)
        {
            if (t < 0.35f)
            {
                float k = PoseMath.Smooth01(t / 0.35f);
                shPitch = Mathf.Lerp(0f, 20f, k);       // руки опускаются и разводятся
                headPitch = Mathf.Lerp(0f, -24f, k);    // голова запрокидывается
            }
            else if (t < 0.90f)
            {
                float tremor = 1.5f * Mathf.Sin(t * 43f + _vPh);
                shPitch = -15f + tremor;                // руки вытянуты вперёд, мелкая тряска
                headPitch = 6f + tremor;
            }
            else
            {
                float k = PoseMath.Smooth01((t - 0.90f) / 0.40f);
                shPitch = Mathf.Lerp(-15f, 0f, k);
                headPitch = Mathf.Lerp(6f, 0f, k);
            }
        }

        // ==================================================================
        // Ползун: цикл из ANATOMY-FATTY-CRAWLER §3.3 (3 фазы, контрлатерально)
        // ==================================================================
        private void PoseCrawler(float ph, float dt, float flinch)
        {
            float amp = _vAmp;
            float w = 1f - _idleBlend;
            // Фаза гребка: захват (рука вперёд, локоть 25–35°) → тяга (локоть 70–85°) → перенос.
            // Канал плеча — синус фазы; локоть — та же фаза со сдвигом и положительной полуволной.
            float shL = 28f * Mathf.Sin(ph) * amp * w;
            float shR = 28f * Mathf.Sin(ph + Mathf.PI) * amp * w;
            float elL = 30f * Mathf.Max(0f, Mathf.Sin(ph - 0.7f)) * amp * w + 12f;
            float elR = 30f * Mathf.Max(0f, Mathf.Sin(ph + Mathf.PI - 0.7f)) * amp * w + 12f;

            float bodyYaw = 6f * Mathf.Sin(ph) * amp * w;                 // извивание за рабочей рукой
            float bodyRoll = 4f * Mathf.Sin(ph + 0.4f) * amp * w + flinch * 6f;
            float bob = -0.03f * (0.5f - 0.5f * Mathf.Cos(2f * ph)) * w;  // прижатие на тяге
            float bodyPitch = 3f * Mathf.Sin(2f * ph - 0.6f) * amp * w;

            // контрлатеральные ноги: толчок ногой, противоположной ведущей руке; волочение — остальное время
            float hipL = 8f * Mathf.Sin(ph + Mathf.PI) * amp * w;
            float hipR = 8f * Mathf.Sin(ph) * amp * w;

            // атака Ползуна: царапание снизу вверх одной рукой, вторая — упор (чередование по циклам)
            if (_attackBlend > 0.01f)
            {
                float cycle = ZombieStats.AttackCycleDuration(ZombieKind.Crawler);
                float t = _agent.AttackPhase01 * cycle;
                float strike = ZombieStats.StrikeMoment(ZombieKind.Crawler);
                float k;
                if (t < strike - 0.05f) k = -0.3f * PoseMath.Smooth01(t / Mathf.Max(0.05f, strike - 0.05f));
                else if (t < strike + 0.07f) k = Mathf.Lerp(-0.3f, 1f, (t - (strike - 0.05f)) / 0.12f);
                else k = Mathf.Lerp(1f, 0f, PoseMath.Smooth01((t - strike - 0.07f) / Mathf.Max(0.05f, cycle - strike - 0.07f)));
                bool leftWorking = ((int)(Time.time / cycle) % 2) == 0;
                if (leftWorking) shL = Mathf.Lerp(shL, -70f * k, _attackBlend);
                else shR = Mathf.Lerp(shR, -70f * k, _attackBlend);
                bodyPitch = Mathf.Lerp(bodyPitch, -6f * k, _attackBlend); // приподнимается на упоре рабочей стороны
            }

            float headPitch = 8f * Mathf.Sin(2f * ph - 0.9f) * amp * w + flinch * -10f;
            _headPitchSm = PoseMath.Damp(_headPitchSm, headPitch, 0.12f, dt);
            _headYawSm = PoseMath.Damp(_headYawSm, 10f * Mathf.Sin(0.5f * ph + _vPh) * w, 0.12f, dt);

            _rig.SetBody(bodyPitch, bodyYaw, bodyRoll);
            _rig.SetBodyDrop(-bob);
            _rig.SetShL(shL, 0f, 0f);
            _rig.SetShR(shR, 0f, 0f);
            _rig.SetElL(elL, 0f, 0f);
            _rig.SetElR(elR, 0f, 0f);
            _rig.SetHipL(hipL, 0f, 0f);
            _rig.SetHipR(hipR, 0f, 0f);
            _rig.SetKneeL(10f, 0f, 0f);
            _rig.SetKneeR(13f, 0f, 0f); // асимметрия позы (разметка №1 §5.2)
            _rig.SetHead(_headPitchSm, _headYawSm, 0f);
        }

        // ==================================================================
        // Цепочка падения безногого: телеграф 0.42 → падение 0.50 → подъём в ползун 1.05
        // (константы синхронизированы с ZombieAgent FallWobble/Fall/CrawlerRise)
        // ==================================================================
        private void PoseFallTransition(float t)
        {
            if (t < 0.42f)
            {
                // телеграф: нарастающее качание, руки-балансиры машут шире, корпус кренится к культе
                float k = t / 0.42f;
                float wob = Mathf.Sin(t * 18f) * 6f * k;
                _rig.SetBody(4f * k, 0f, wob + (LegStump == StumpSide.Left ? -6f * k : 6f * k));
                _rig.SetShL(-20f * k, 0f, 25f * k);
                _rig.SetShR(-20f * k, 0f, -25f * k);
                _rig.SetHead(0f, 0f, -wob * 0.6f);
            }
            else if (t < 0.92f)
            {
                // падение ВПЕРЁД лицом вниз (это не смерть — смерть всегда назад)
                float u = (t - 0.42f) / 0.50f;
                float e = u * u;
                _rig.SetBody(55f * e, 0f, 0f);
                _rig.SetBodyDrop(0.55f * e);
                _rig.SetShL(-50f * e, 0f, 15f * e);   // руки выбрасываются вперёд — ловить землю
                _rig.SetShR(-50f * e, 0f, -15f * e);
                _rig.SetElL(20f * e, 0f, 0f);
                _rig.SetElR(20f * e, 0f, 0f);
                _rig.SetHead(-15f * e, 0f, 0f);
            }
            else
            {
                // переход: тело перестраивается в позу ползка; финальный кроссфейд к rest
                // позе модели Ползуна делает смена Kind в ZombieAgent + обычный цикл PoseCrawler.
                float u = Mathf.Clamp01((t - 0.92f) / 1.05f);
                float e = 1f - PoseMath.Smooth01(u);
                _rig.SetBody(55f * e, 0f, 0f);
                _rig.SetBodyDrop(0.55f * e);
                _rig.SetShL(-50f * e, 0f, 15f * e);
                _rig.SetShR(-50f * e, 0f, -15f * e);
                _rig.SetElL(20f * e, 0f, 0f);
                _rig.SetElR(20f * e, 0f, 0f);
                _rig.SetHead(-15f * e, 0f, 0f);
            }
        }

        /// <summary>Смерть увечного: культя руки взлетает с телом с запаздыванием (mutilation-spec §5.2).</summary>
        private void ApplyStumpDeathExtras(float u)
        {
            // Базовая поза падения уже применена DeathPose; здесь — только асимметрия культи ноги.
            if (LegStump == StumpSide.Left)
            {
                _rig.SetHipL(-30f * u, 0f, 15f * u);  // культя повёрнута наружу и в финальной позе
                _rig.SetKneeL(0f, 0f, 0f);
            }
            else if (LegStump == StumpSide.Right)
            {
                _rig.SetHipR(-30f * u, 0f, -15f * u);
                _rig.SetKneeR(0f, 0f, 0f);
            }
        }
    }
}
