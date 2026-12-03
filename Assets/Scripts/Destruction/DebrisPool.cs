using System.Collections.Generic;
using UnityEngine;

namespace LastFrontier.Destruction
{
    /// <summary>
    /// Один фрагмент обломка: собственная лёгкая физика по §6.0 (не Rigidbody — детерминированность
    /// и ноль аллокаций важнее; Rigidbody на 24 фрагментах дал бы непредсказуемые отскоки).
    /// Состояние: позиция/скорость/угловая скорость/класс массы/таймер возврата.
    /// </summary>
    public class DebrisFragment : MonoBehaviour
    {
        public FragmentMassClass Mass { get; private set; }
        public bool IsActiveFragment { get; private set; }
        public float ActivatedAt { get; private set; }

        private Vector3 _velocity;
        private Vector3 _angularVelocity;
        private float _supportRadius;   // опорный радиус в текущей ориентации: земля твёрдая (§6.0 п.5)
        private float _lifeTime;        // сколько жить до возврата в пул после покоя
        private float _restTimer = -1f;
        private int _bounces;
        private DebrisPool _pool;

        internal void Init(DebrisPool pool) { _pool = pool; }

        /// <summary>Активация = взять из пула и выставить transform. Начальная вертикальная скорость ≈ 0:
        /// сначала проседание, потом разгон — обломки не «выстреливают» (§6.0 п.2).</summary>
        public void Activate(Vector3 position, Quaternion rotation, FragmentMassClass mass,
                             float supportRadius, Vector3 initialVelocity, Vector3 angularVelocityDeg, float lifeTime)
        {
            transform.SetPositionAndRotation(position, rotation);
            Mass = mass;
            _supportRadius = supportRadius;
            _velocity = initialVelocity;
            _angularVelocity = angularVelocityDeg;
            _lifeTime = lifeTime;
            _restTimer = -1f;
            _bounces = 0;
            ActivatedAt = Time.time;
            IsActiveFragment = true;
            gameObject.SetActive(true);
        }

        public void Deactivate()
        {
            IsActiveFragment = false;
            gameObject.SetActive(false);
        }

        private void Update()
        {
            if (!IsActiveFragment) return;
            float dt = Time.deltaTime;

            if (_restTimer >= 0f)
            {
                _restTimer += dt;
                if (_restTimer >= _lifeTime) _pool.Return(this);
                return;
            }

            _velocity.y -= DestructionPhysics.Gravity * dt;
            Vector3 pos = transform.position + _velocity * dt;

            float groundY = _supportRadius;
            if (pos.y <= groundY)
            {
                pos.y = groundY;
                // Пыль строго в точке контакта, не в центре детали (§6.0 п.4)
                _pool.EmitDust(new Vector3(pos.x, 0.02f, pos.z), DestructionPhysics.DustCount(Mass));
                float impact = -_velocity.y;
                float rest = DestructionPhysics.Restitution(Mass);
                if (_bounces >= 1) rest *= DestructionPhysics.SecondBounceFactor(Mass);
                _velocity.y = impact * rest;
                _velocity.x *= 0.6f;
                _velocity.z *= 0.6f;
                _angularVelocity *= 0.5f;
                _bounces++;
                if (_velocity.y < DestructionPhysics.RestVelocityThreshold)
                {
                    _velocity = Vector3.zero;
                    _angularVelocity = Vector3.zero;
                    _restTimer = 0f; // покой: вращение затухло, ждём возврата в пул
                }
            }
            transform.position = pos;
            if (_angularVelocity != Vector3.zero)
                transform.Rotate(_angularVelocity * dt, Space.World);
        }
    }

    /// <summary>
    /// Общий пул обломков для ворот и колонны (models-props-rebuild §6.0): отдельных пулов не заводить.
    /// Кап активных — 24; при исчерпании принудительно возвращаются самые старые ЛЁГКИЕ фрагменты
    /// (тяжёлые не трогать — они якорят картинку). Пыль — один ParticleSystem на весь пул, Emit в точке удара.
    /// </summary>
    public class DebrisPool : MonoBehaviour
    {
        [SerializeField] private ParticleSystem dustParticles; // белая/серо-пыльная пыль по палитрам §5 спеки пропсов
        private readonly List<DebrisFragment> _all = new List<DebrisFragment>();
        private readonly Queue<DebrisFragment> _free = new Queue<DebrisFragment>();

        /// <summary>Предсоздание фрагментов при старте сцены: в кадре разрушения аллокаций нет.</summary>
        public void Prewarm(GameObject[] fragmentPrefabs, int[] counts)
        {
            for (int p = 0; p < fragmentPrefabs.Length; p++)
            {
                for (int i = 0; i < counts[p]; i++)
                {
                    var go = Instantiate(fragmentPrefabs[p], transform);
                    var frag = go.GetComponent<DebrisFragment>();
                    if (frag == null) frag = go.AddComponent<DebrisFragment>();
                    frag.Init(this);
                    frag.Deactivate();
                    _all.Add(frag);
                    _free.Enqueue(frag);
                }
            }
        }

        public int ActiveCount
        {
            get { int n = 0; foreach (var f in _all) if (f.IsActiveFragment) n++; return n; }
        }

        /// <summary>Взять фрагмент по префабу-индексу группы (префабы различаются геометрией: стойка/створка/кейс/…).</summary>
        public DebrisFragment Take(GameObject prefab, Vector3 position, Quaternion rotation, FragmentMassClass mass,
                                   float supportRadius, Vector3 initialVelocity, Vector3 angularVelocityDeg, float lifeTime = 1.6f)
        {
            EnsureCapacity();
            DebrisFragment frag = null;
            // Ищем свободный фрагмент именно этого префаба по имени источника
            var spare = new Queue<DebrisFragment>();
            while (_free.Count > 0)
            {
                var f = _free.Dequeue();
                if (frag == null && f.gameObject.name.StartsWith(prefab.name)) frag = f;
                else spare.Enqueue(f);
            }
            while (spare.Count > 0) _free.Enqueue(spare.Dequeue());
            if (frag == null) return null; // пул по этому типу исчерпан — разрушение идёт без этого фрагмента
            frag.Activate(position, rotation, mass, supportRadius, initialVelocity, angularVelocityDeg, lifeTime);
            return frag;
        }

        private void EnsureCapacity()
        {
            if (ActiveCount < DestructionPhysics.MaxActiveFragments) return;
            // Принудительный возврат самого старого лёгкого фрагмента (спека §6.0)
            DebrisFragment oldest = null;
            foreach (var f in _all)
            {
                if (!f.IsActiveFragment || f.Mass != FragmentMassClass.Light) continue;
                if (oldest == null || f.ActivatedAt < oldest.ActivatedAt) oldest = f;
            }
            if (oldest != null) Return(oldest);
        }

        public void Return(DebrisFragment frag)
        {
            if (frag == null || !frag.IsActiveFragment && !_all.Contains(frag)) return;
            frag.Deactivate();
            if (!_free.Contains(frag)) _free.Enqueue(frag);
        }

        public void ReturnAll()
        {
            foreach (var f in _all) if (f.IsActiveFragment) Return(f);
        }

        internal void EmitDust(Vector3 point, int count)
        {
            if (dustParticles == null) return;
            var emitParams = new ParticleSystem.EmitParams { position = point };
            dustParticles.Emit(emitParams, count);
        }
    }
}
