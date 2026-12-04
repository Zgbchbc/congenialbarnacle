using System;
using System.Collections;
using LastFrontier.Audio;
using LastFrontier.Weapons;
using UnityEngine;

namespace LastFrontier.Destruction
{
    /// <summary>
    /// Колонна-стенд: боевое разрушение — развал на куски от нагруженной стороны
    /// (models-props-rebuild §6.1). Состав: ровно 18 фрагментов + 4–6 ширд из общего пула.
    /// Погружение при EXHAUSTED 21/21 — НЕ разрушение: целая колонна уходит под землю (SinkExhausted).
    ///
    /// Цель оружейного стека (фикс блокера v2): HP-модель и IWeaponTarget живут
    /// здесь, симметрично GateDestruction (Setup/ApplyHit): раньше HP у колонны
    /// не было вовсе, а Collapse не вызывал НИКТО — колонну было нельзя разбить.
    /// Прочность поколения задаёт геймплей (ColumnGateLink) по difficulty-spec:
    /// 130×(1+t/1000). IHeroOnlyTarget: по колонне работает только герой.
    /// В TargetRegistry колонна не входит, для потоков — DestructibleRegistry.
    /// </summary>
    public class ColumnCollapse : MonoBehaviour, IWeaponTarget, IHeroOnlyTarget
    {
        [Header("Стенд")]
        [SerializeField] private GameObject columnStatic;   // merged-группа собранного стенда
        [SerializeField] private Transform columnGroup;     // группа для погружения/регенерации
        [SerializeField] private Light showcaseGlow;        // подсветка витрины (emissive-точка по спеке; гаснет при развале)
        [SerializeField] private Transform showcaseSocket;  // гнездо-держатель ствола на вершине (y=5,32)

        [Header("Фрагменты развала: префабы по составу §6.1")]
        [SerializeField] private GameObject postPrefab;      // стойки ×4 — тяжёлые
        [SerializeField] private GameObject crossbarPrefab;  // поперечины ярусов ×4 — средние
        [SerializeField] private GameObject shelfPrefab;     // полки ×3 — средние
        [SerializeField] private GameObject pegboardPrefab;  // панель-пегборд ×1 — тяжёлая, плоская
        [SerializeField] private GameObject socketPrefab;    // гнездо-держатель ×1 — среднее
        [SerializeField] private GameObject casePrefab;      // кейсы/ящики фонда ×5 — средние/лёгкие
        [SerializeField] private GameObject shardPrefab;     // мелкие ширды ×4–6 из пула

        [Header("Точки фрагментов в собранном стенде (локальные позиции)")]
        [SerializeField] private Transform[] postPoints;     // 4
        [SerializeField] private Transform[] crossbarPoints; // 4
        [SerializeField] private Transform[] shelfPoints;    // 3
        [SerializeField] private Transform pegboardPoint;    // 1
        [SerializeField] private Transform[] casePoints;     // 5

        [SerializeField] private DebrisPool debrisPool;

        /// <summary>Начало фазы B: ствол-витрина взлетает к герою с вершины ДО падения гнезда.
        /// Геймплей запускает свою механику полёта ствола по этому событию.</summary>
        public event Action WeaponLaunchStarted;
        /// <summary>Развал завершён и убран: геймплей регенерирует новую колонну («центр чинит стенд»).</summary>
        public event Action CollapseFinished;

        public bool IsCollapsed { get; private set; }

        /// <summary>Прочность текущего поколения стенда (задаёт геймплей через Setup).</summary>
        public float MaxHp { get; private set; }
        public float Hp { get; private set; }

        /// <summary>Задать прочность поколения (как GateDestruction.Setup): полный HP.</summary>
        public void Setup(float maxHp)
        {
            MaxHp = maxHp;
            Hp = maxHp;
        }

        /// <summary>
        /// Попадание по стенду — HP-путь к развалу. damageSideX — мировая x
        /// стороны урона для Collapse (развал идёт от нагруженной стороны).
        /// </summary>
        public void ApplyHit(float damage, float damageSideX)
        {
            if (IsCollapsed || ExhaustedLock || Hp <= 0f || damage <= 0f) return;
            Hp -= damage;
            if (Hp <= 0f)
            {
                Hp = 0f;
                Collapse(damageSideX);
            }
        }

        // ================= Цель оружейного стека (IWeaponTarget) =================

        public Vector3 Position => transform.position;
        public bool IsAlive => !IsCollapsed && !ExhaustedLock && Hp > 0f;
        bool IWeaponTarget.IsBoss => false;
        bool IWeaponTarget.IsGiant => false;
        bool IWeaponTarget.IsFatty => false;
        bool IWeaponTarget.IsAirborne => false;

        /// <summary>Попадание оружейного стека: только прямой урон контекста
        /// (контроль/ДоТ по стенду не действуют). HitContext точки не несёт —
        /// сторона урона = сторона игрока: герой всегда правее колонны
        /// (x героя ≥ −2,3 против x колонны −3,8), что совпадает с fallback
        /// «при неоднозначности — сторона игрока» из спеки развала.</summary>
        public void ReceiveHit(in HitContext hit)
        {
            if (hit.Damage <= 0f) return;
            ApplyHit(hit.Damage, transform.position.x + 1f);
        }

        /// <summary>
        /// EXHAUSTED 21/21: колонна ушла окончательно до конца забега.
        /// В v2 флаг ставила связка ColumnExhaustedLink по событию
        /// WeaponCollection.OnExhausted — компонент удалён из проекта
        /// (в v3 EXHAUSTED обрабатывают WeaponDeck/RewardQueue: оружейные
        /// слоты заменяются людьми/усилениями, ряд колонн не тонет), поэтому
        /// флаг никем не взводится и остаётся false; проверки ниже — инертны.
        /// </summary>
        public bool ExhaustedLock { get; set; }

        private Vector3 _groupHome;
        private bool _homeCached;

        private void Awake()
        {
            CacheHome();
            EnsureHitCollider();
            DestructibleRegistry.Register(this);
        }

        private void OnEnable() => DestructibleRegistry.Register(this);
        private void OnDisable() => DestructibleRegistry.Unregister(this);
        private void OnDestroy() => DestructibleRegistry.Unregister(this);

        /// <summary>Снарядам нужен коллайдер на объекте: визуальные боксы стенда
        /// коллайдеров не имеют (MaterialIntegration их сносит), поэтому хитбокс
        /// ставит сам компонент — по габаритам стенда (1,7 × 3,6 × 1,0).</summary>
        private void EnsureHitCollider()
        {
            if (GetComponent<Collider>() != null) return;
            var box = gameObject.AddComponent<BoxCollider>();
            box.center = new Vector3(0f, 1.8f, 0f);
            box.size = new Vector3(1.7f, 3.6f, 1.0f);
        }

        private void CacheHome()
        {
            if (_homeCached || columnGroup == null) return;
            _groupHome = columnGroup.localPosition;
            _homeCached = true;
        }

        /// <summary>
        /// Боевое разрушение. damageSideX — мировая x последних попаданий: развал идёт от нагруженной
        /// стороны к остальной; при неоднозначности — сторона игрока.
        /// </summary>
        public void Collapse(float damageSideX)
        {
            if (IsCollapsed || ExhaustedLock) return;
            IsCollapsed = true;
            StartCoroutine(CollapseRoutine(damageSideX));
        }

        private IEnumerator CollapseRoutine(float damageSideX)
        {
            // 0,00: подсветка гаснет, merged-стенд скрывается, фрагменты активируются в тех же позициях
            if (showcaseGlow != null) showcaseGlow.enabled = false;
            Vector3 center = columnGroup != null ? columnGroup.position : transform.position;
            // Звук развала — кульминация цикла награды (ревью AV §1.6: метод был без вызывающих).
            if (AudioDirector.I != null) AudioDirector.I.PlayColumnCollapse(center);
            float dirX = Mathf.Sign(damageSideX - center.x); // сторона урона: -1 слева, +1 справа
            if (columnStatic != null) columnStatic.SetActive(false);

            // --- Фаза A (0,00–0,18): стойки со стороны урона подламываются в нижнем узле,
            //     каркас кренится на 4–8° в сторону урона; дальние стойки ещё держат.
            SpawnPosts(dirX, nearSideOnly: true);
            SpawnShards(2, center);
            yield return new WaitForSeconds(0.10f);

            // --- Фаза B (0,10–0,50): полки наклоняются, фонд соскальзывает и падает;
            //     ствол-витрина взлетает к герою в начале фазы, до падения гнезда.
            WeaponLaunchStarted?.Invoke();
            if (AudioDirector.I != null) AudioDirector.I.PlayWeaponFly(); // свист полёта ствола к герою
            SpawnShelvesAndCases(dirX);
            yield return new WaitForSeconds(0.20f);

            // --- Фаза C (0,30–0,95): рушится остальной каркас: дальние стойки, поперечины, пегборд, гнездо.
            SpawnPosts(dirX, nearSideOnly: false);
            SpawnCrossbars(dirX);
            SpawnPegboard(dirX);
            SpawnSocket();
            SpawnShards(3, center);
            yield return new WaitForSeconds(0.65f);

            // --- Фаза D (0,95–1,60): покой и уборка — фрагменты возвращаются в пул их собственным таймером;
            //     здесь только финальная зачистка и сигнал регенерации.
            yield return new WaitForSeconds(0.65f);
            if (debrisPool != null) debrisPool.ReturnAll();
            CollapseFinished?.Invoke();
        }

        private void SpawnPosts(float dirX, bool nearSideOnly)
        {
            if (debrisPool == null || postPrefab == null || postPoints == null) return;
            foreach (var p in postPoints)
            {
                if (p == null) continue;
                bool nearSide = Mathf.Sign(p.position.x - transform.position.x) == dirX || Mathf.Approximately(p.position.x, transform.position.x);
                if (nearSideOnly != nearSide) continue;
                // Подлом в нижнем узле: начальный наклон вокруг основания + лёгкий толчок в сторону урона
                var rot = Quaternion.Euler(0f, 0f, -dirX * 6f);
                debrisPool.Take(postPrefab, p.position, rot, FragmentMassClass.Heavy,
                    1.3f, new Vector3(dirX * 0.25f, 0f, 0f), new Vector3(0f, 0f, -dirX * 55f), 1.5f);
            }
        }

        private void SpawnShelvesAndCases(float dirX)
        {
            if (debrisPool == null) return;
            if (shelfPrefab != null && shelfPoints != null)
                foreach (var p in shelfPoints)
                {
                    if (p == null) continue;
                    debrisPool.Take(shelfPrefab, p.position, p.rotation, FragmentMassClass.Medium,
                        0.05f, new Vector3(dirX * 0.3f, 0f, 0.1f), new Vector3(18f, 0f, -dirX * 30f), 1.5f);
                }
            if (casePrefab != null && casePoints != null)
                foreach (var p in casePoints)
                {
                    if (p == null) continue;
                    // Кейсы соскальзывают с наклонных полок: стартовая скорость по наклону, отскок средний/лёгкий
                    debrisPool.Take(casePrefab, p.position, p.rotation, FragmentMassClass.Medium,
                        0.14f, new Vector3(dirX * 0.55f, 0f, 0.2f), new Vector3(40f, 25f, 0f), 1.5f);
                }
        }

        private void SpawnCrossbars(float dirX)
        {
            if (debrisPool == null || crossbarPrefab == null || crossbarPoints == null) return;
            foreach (var p in crossbarPoints)
            {
                if (p == null) continue;
                debrisPool.Take(crossbarPrefab, p.position, p.rotation, FragmentMassClass.Medium,
                    0.06f, new Vector3(dirX * 0.2f, 0f, 0f), new Vector3(0f, 0f, -dirX * 70f), 1.5f);
            }
        }

        private void SpawnPegboard(float dirX)
        {
            if (debrisPool == null || pegboardPrefab == null || pegboardPoint == null) return;
            // Тяжёлая плоская панель: падает плашмя, пыль по 2 углам даёт DebrisPool при контакте
            debrisPool.Take(pegboardPrefab, pegboardPoint.position, pegboardPoint.rotation, FragmentMassClass.Heavy,
                0.04f, new Vector3(dirX * 0.15f, 0f, -0.1f), new Vector3(-dirX * 35f, 0f, 0f), 1.5f);
        }

        private void SpawnSocket()
        {
            if (debrisPool == null || socketPrefab == null || showcaseSocket == null) return;
            // Кольцо держателя гаснет в момент активации фрагмента (ствол уже улетел)
            debrisPool.Take(socketPrefab, showcaseSocket.position, showcaseSocket.rotation, FragmentMassClass.Medium,
                0.08f, new Vector3(0.1f, 0f, 0.15f), new Vector3(50f, 30f, 20f), 1.5f);
        }

        private void SpawnShards(int count, Vector3 center)
        {
            if (debrisPool == null || shardPrefab == null) return;
            for (int i = 0; i < count; i++)
            {
                var pos = center + new Vector3(UnityEngine.Random.Range(-0.5f, 0.5f), UnityEngine.Random.Range(0.3f, 1.6f), UnityEngine.Random.Range(-0.3f, 0.3f));
                debrisPool.Take(shardPrefab, pos, Quaternion.identity, FragmentMassClass.Light,
                    0.05f, new Vector3(UnityEngine.Random.Range(-0.5f, 0.5f), 0.1f, UnityEngine.Random.Range(-0.3f, 0.5f)),
                    new Vector3(120f, 80f, 60f), 1.4f);
            }
        }

        /// <summary>EXHAUSTED 21/21: НЕ разрушение — подсветка гаснет, целая колонна уходит под землю (~0,6 с).</summary>
        public IEnumerator SinkExhausted()
        {
            CacheHome();
            if (showcaseGlow != null) showcaseGlow.enabled = false;
            if (columnGroup == null) yield break;
            float t = 0f;
            const float dur = 0.6f;
            var start = columnGroup.localPosition;
            while (t < dur)
            {
                t += Time.deltaTime;
                float k = Mathf.Clamp01(t / dur);
                var p = start;
                p.y = Mathf.Lerp(start.y, start.y - 5.6f, k * k);
                columnGroup.localPosition = p;
                yield return null;
            }
            if (columnStatic != null) columnStatic.SetActive(false);
        }

        /// <summary>Новая колонна после регенерации: вернуть группу и стенд, сбросить состояние.
        /// При ExhaustedLock — no-op: при 21/21 колонна не возвращается до конца забега.
        /// Позиция группы восстанавливается в домашнюю (SinkExhausted уводил её на −5,6).</summary>
        public void RestoreColumn()
        {
            if (ExhaustedLock) return;
            IsCollapsed = false;
            Hp = MaxHp; // новое поколение — полная прочность (MaxHp задал Setup связки)
            CacheHome();
            if (columnGroup != null) columnGroup.localPosition = _groupHome;
            if (columnStatic != null) columnStatic.SetActive(true);
            if (showcaseGlow != null) showcaseGlow.enabled = true;
        }
    }
}
