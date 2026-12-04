using UnityEngine;
using LastFrontier.Entities;
using LastFrontier.Weapons;

namespace LastFrontier.Animation
{
    /// <summary>
    /// Процедурная поза стрелка (герой и помощники; animation-spec.md §8):
    /// прицельная стойка по хватам ANATOMY-HANDS-GRIP, отдача по классам оружия,
    /// поза перезарядки, смерть помощника каноническим падением назад.
    ///
    /// Источники событий — WeaponController: OnShotFired (импульс отдачи),
    /// OnReloadStarted (поза на ReloadTime), OnStreamTick (вибрация потоков/лучей),
    /// OnEquipped (сброс отдачи). Отдача — пружина с затуханием на пивотах руки
    /// и корпуса рига; оружие-визуал — ребёнок кисти, отдельно не анимируется.
    ///
    /// «Без слипания» выстрелов отряда: у каждой особи свои параметры пружины
    /// (±15% импульс, ±10% жёсткость из хэша экземпляра) и своя фаза вибрации —
    /// залп отряда не выглядит синхронным роботом. Тайминг самих выстрелов —
    /// зона баллистики (HelperAimBrain/WeaponController), здесь только поза.
    /// </summary>
    [RequireComponent(typeof(ProceduralRig))]
    public sealed class ShooterPoseDriver : MonoBehaviour
    {
        [Header("Прицельная стойка (дельты к rest, градусы)")]
        [Tooltip("Подъём рабочей руки в стойку прицеливания.")]
        public float AimShoulderPitch = -12f;
        public float AimElbow = 6f;
        [Tooltip("Поддерживающая рука под цевьё (двуручный хват).")]
        public float SupportShoulderPitch = -20f;
        public float SupportElbow = 24f;

        private ProceduralRig _rig;
        private WeaponController _weapon;
        private HeroAgent _hero;
        private HelperAgent _helper;

        // пружина отдачи: угол (град) и скорость
        private float _recoil, _recoilVel;
        private float _kickScale = 1f, _springScale = 1f, _vPh;
        private float _streamT = -1f;   // последний тик потока/луча
        private float _reloadT = -1f;   // поза перезарядки
        private float _flinchT = 99f;   // флинч героя от урона
        private float _headPitchSm;

        private void Awake()
        {
            _rig = GetComponent<ProceduralRig>();
            _hero = GetComponent<HeroAgent>();
            _helper = GetComponent<HelperAgent>();
            int seed = GetInstanceID();
            _kickScale = 0.85f + 0.30f * PoseMath.Hash01(seed + 41);
            _springScale = 0.90f + 0.20f * PoseMath.Hash01(seed + 43);
            _vPh = PoseMath.Hash01(seed + 47) * 6.2831853f;
        }

        private void OnEnable()
        {
            if (_rig != null && !_rig.IsBound) _rig.Bind();
            TryHookWeapon();
            if (_hero != null) _hero.Damaged += OnHeroDamaged;
        }

        private void OnDisable()
        {
            UnhookWeapon();
            if (_hero != null) _hero.Damaged -= OnHeroDamaged;
            if (_rig != null && _rig.IsBound) _rig.ResetPose();
        }

        private void TryHookWeapon()
        {
            if (_weapon != null) return;
            _weapon = GetComponentInChildren<WeaponController>(true);
            if (_weapon == null) return;
            _weapon.OnShotFired += OnShot;
            _weapon.OnReloadStarted += OnReload;
            _weapon.OnStreamTick += OnStream;
            _weapon.OnEquipped += OnEquipped;
        }

        private void UnhookWeapon()
        {
            if (_weapon == null) return;
            _weapon.OnShotFired -= OnShot;
            _weapon.OnReloadStarted -= OnReload;
            _weapon.OnStreamTick -= OnStream;
            _weapon.OnEquipped -= OnEquipped;
            _weapon = null;
        }

        private void OnEquipped(WeaponData data)
        {
            _recoil = 0f; _recoilVel = 0f; _reloadT = -1f;
        }

        /// <summary>Класс отдачи по данным оружия (animation-spec.md §8.2).
        /// Возвращает импульс скорости пружины, град/с.</summary>
        private float RecoilImpulse(WeaponData d)
        {
            if (d == null) return 260f;
            if (d.PelletCountNear > 0 || d.ProjectilesPerShot > 1) return 620f;  // дробовик: сильный редкий толчок
            if (d.ExplosionDamage > 0f) return 700f;                             // тяжёлое/взрывное (РПГ, мортиры)
            if (d.FireRate >= 6f) return 130f;                                   // автоматическое: мало, но накапливается
            if (d.FireRate >= 2.5f) return 230f;                                 // быстрое одиночное (ПП, карабин)
            if (d.Damage >= 25f) return 420f;                                    // тяжёлый пистолет/револьвер
            return 300f;                                                         // пистолет и прочее
        }

        private void OnShot()
        {
            if (_weapon == null) return;
            _recoilVel += RecoilImpulse(_weapon.CurrentWeapon) * _kickScale;
            _recoilVel = Mathf.Min(_recoilVel, 1400f); // потолок накопления автоматической очереди
        }

        private void OnStream(Vector3 origin, Vector3 dir, float dps)
        {
            _streamT = 0f; // поток активен, пока тики свежие
        }

        private void OnReload()
        {
            _reloadT = 0f;
        }

        private void OnHeroDamaged(float amount)
        {
            _flinchT = 0f;
        }

        private void Update()
        {
            if (_rig == null || !_rig.IsBound) return;
            float dt = Time.deltaTime;
            if (dt <= 0f) return;
            TryHookWeapon();

            // ---------- смерть помощника: канон «назад + лёжка» ----------
            if (_helper != null && !_helper.IsAlive)
            {
                float u = _helper.DeathFallProgress;
                if (u >= 0f)
                {
                    _headPitchSm = PoseMath.Damp(_headPitchSm, -25f, 0.09f, dt);
                    DeathPose.ApplyBackwardFall(_rig, Mathf.Clamp01(u), 0.33f, _headPitchSm);
                }
                return;
            }
            if (_hero != null && !_hero.IsAlive)
            {
                _headPitchSm = PoseMath.Damp(_headPitchSm, -25f, 0.09f, dt);
                DeathPose.ApplyBackwardFall(_rig, 1f, 0.33f, _headPitchSm);
                return;
            }

            // ---------- пружина отдачи ----------
            // accel = -k*x - c*v; k и c подобраны под возврат 0.12–0.25 с без болтанки
            float k = 260f * _springScale, c = 22f * _springScale;
            float acc = -k * _recoil - c * _recoilVel;
            _recoilVel += acc * dt;
            _recoil += _recoilVel * dt;
            _recoil = Mathf.Clamp(_recoil, -4f, 16f);

            // ---------- поток/луч: постоянная вибрация вместо импульсов ----------
            float streamPush = 0f;
            if (_streamT >= 0f)
            {
                _streamT += dt;
                if (_streamT > 0.12f) _streamT = -1f;
                else streamPush = 1.5f + 0.4f * Mathf.Sin(Time.time * 90f + _vPh);
            }

            // ---------- перезарядка: оружие вниз на ReloadTime ----------
            float reloadBlend = 0f;
            if (_reloadT >= 0f && _weapon != null && _weapon.CurrentWeapon != null)
            {
                _reloadT += dt;
                float dur = Mathf.Max(0.2f, _weapon.CurrentWeapon.ReloadTime);
                if (_reloadT >= dur) _reloadT = -1f;
                else
                {
                    float u = _reloadT / dur;
                    reloadBlend = Mathf.Sin(Mathf.Min(1f, u) * Mathf.PI); // вниз и обратно одной дугой
                }
            }

            // ---------- флинч героя ----------
            _flinchT += dt;
            float flinch = PoseMath.FlinchCurve(_flinchT / 0.22f);

            // ---------- сборка позы ----------
            // отдача: рука вверх (отрицательный pitch), корпус — 30% отдачи, голова — лаг
            float shPitch = AimShoulderPitch - _recoil - streamPush + reloadBlend * 26f;
            float elPitch = AimElbow + _recoil * 0.35f + reloadBlend * 18f;
            float bodyPitch = -_recoil * 0.30f - streamPush * 0.3f + reloadBlend * 4f + flinch * -6f;
            _headPitchSm = PoseMath.Damp(_headPitchSm, -_recoil * 0.45f + flinch * -8f, 0.07f, dt);

            _rig.SetShR(shPitch, 0f, 0f);
            _rig.SetElR(elPitch, 0f, 0f);
            _rig.SetShL(Mathf.Lerp(SupportShoulderPitch, 8f, reloadBlend), 0f, 4f); // поддержка уходит при перезарядке
            _rig.SetElL(SupportElbow * (1f - reloadBlend), 0f, 0f);
            _rig.SetBody(bodyPitch, 0f, 0f);
            _rig.SetHead(_headPitchSm, 0f, 0f);
        }
    }
}
