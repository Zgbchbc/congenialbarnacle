using UnityEngine;

namespace LastFrontier.Destruction
{
    /// <summary>
    /// Визуальный свитчер стадий разрушения колонны награды v3 (закрывает
    /// дыру волны интеграции №3, integration-manifest §9.3: пострадийной
    /// смены мешей в рантайме не было — RewardColumn.Stage потреблял только
    /// ColumnRewardSign).
    ///
    /// Канон Wright: цифр прочности на колонне НЕТ — стадия S0–S3 на самой
    /// геометрии является ЕДИНСТВЕННЫМ индикатором прочности. Пороги стадий
    /// считает RewardColumn (GateDestruction.StageFor: четверти HP —
    /// S0 > 75%, S1 > 50%, S2 > 25%, S3 ≤ 25%); этот компонент чисел не
    /// знает и не дублирует — только показывает RewardColumn.Stage геометрией:
    ///
    ///   Stage S0 -> RomanColumn_S0, S1 -> RomanColumn_S1,
    ///   Stage S2 -> RomanColumn_S2, S3 -> RomanColumn_S3.
    ///
    /// Как устроено (тот же паттерн, что MutilationVisualSwitcher):
    ///  - варианты — дети якоря VisualSlot_RomanColumnS0 под ColumnStatic;
    ///    активен ровно один. Инстансы создаются лениво из FBX-ассетов полей
    ///    ниже и кэшируются на жизнь инстанса префаба (ряд переиспользует
    ///    колонны между слотами); геометрия ассетов общая, не дублируется.
    ///  - Свап мгновенный, без анимации: финал-развал (крен группы, фрагменты,
    ///    ширды) — зона RewardColumn и DebrisPool, здесь не трогается.
    ///  - Источник истины — RewardColumn.Stage. Синхронизация — подписка на
    ///    StageChanged (смена в том же кадре, что и порог) + опрос в Update:
    ///    Setup() сбрасывает Stage в S0 БЕЗ события, и опрос — единственный
    ///    способ показать S0 на респавне следующей колонны ряда (разрушенная
    ///    колонна переезжает на дальний слот и поднимается уже целой).
    ///    В обычном кадре опрос — одно сравнение enum.
    ///  - Крены стадий S2/S3 заложены в сами FBX (сдвиг блока по шву, крен
    ///    корня) — кодом НЕ дублируются: инстансы ставятся под якорь с
    ///    тождественным локальным трансформом, как сажает визуал билдер.
    ///  - Коллайдер (BoxCollider корня префаба) и Socket_Reward (часть
    ///    каждого FBX, (0, 0, 3,85) во всех стадиях — паритет проверен по
    ///    файлам) от стадии не зависят: свитчер не трогает ни то, ни другое.
    ///  - Финал: RewardColumn гасит ColumnStatic целиком (фаза B) и включает
    ///    обратно в Setup — свитчер гасит/включает только детей якоря и с
    ///    ColumnStatic не спорит.
    ///  - Чужой ребёнок якоря (инстанс S0 «Visual» от шага билдера
    ///    EnsureColumnPrefab) свитчером гасится в Awake и не показывается
    ///    никогда; если StageS0Model не назначен, первый такой ребёнок
    ///    усыновляется как S0 — префаб остаётся рабочим и без полей свитчера.
    ///  - Не назначенный/не импортированный вариант стадии — честный откат
    ///    на S0 с одним предупреждением, а не невидимая колонна.
    ///
    /// Замена FBX поверх тех же GUID (S1_sculpt2 / S3_sculpt2 модельера)
    /// подхватывается автоматически: свитчер ссылается на ассеты, а не на
    /// копии геометрии.
    /// </summary>
    [RequireComponent(typeof(RewardColumn))]
    public sealed class ColumnStageVisualSwitcher : MonoBehaviour
    {
        [Header("Якорь визуала (VisualSlot_RomanColumnS0 под ColumnStatic; пусто = найти по имени)")]
        public Transform VisualAnchor;

        [Header("Модели стадий (FBX-ассеты RomanColumn_S0..S3; корень ассета = инстанс под якорем)")]
        public GameObject StageS0Model;  // Assets/Art/Models/RomanColumn_S0.fbx
        public GameObject StageS1Model;  // Assets/Art/Models/RomanColumn_S1.fbx
        public GameObject StageS2Model;  // Assets/Art/Models/RomanColumn_S2.fbx
        public GameObject StageS3Model;  // Assets/Art/Models/RomanColumn_S3.fbx

        private RewardColumn _column;

        private GameObject _instS0, _instS1, _instS2, _instS3;
        private GameObject _foreignChild; // ребёнок якоря не от свитчера (инстанс билдера)
        private GateDamageStage _shown;
        private bool _hasShown;
        private bool _warnedMissing;

        /// <summary>Текущая показанная стадия (диагностика/тесты).</summary>
        public GateDamageStage Shown { get { return _shown; } }

        private void Awake()
        {
            _column = GetComponent<RewardColumn>();

            if (VisualAnchor == null) VisualAnchor = FindAnchor();
            if (VisualAnchor != null)
            {
                // Чужой инстанс билдера: гасим раз и навсегда — якорем
                // владеет свитчер. Первый ребёнок запоминаем как fallback S0.
                for (int i = 0; i < VisualAnchor.childCount; i++)
                {
                    GameObject child = VisualAnchor.GetChild(i).gameObject;
                    if (_foreignChild == null) _foreignChild = child;
                    child.SetActive(false);
                }
            }
        }

        private void OnEnable()
        {
            if (_column != null) _column.StageChanged += HandleStageChanged;
            Refresh();
        }

        private void OnDisable()
        {
            if (_column != null) _column.StageChanged -= HandleStageChanged;
        }

        private void Update()
        {
            Refresh();
        }

        /// <summary>Принудительная синхронизация визуала со стадией колонны
        /// (Update зовёт каждый кадр; смена — только при расхождении).</summary>
        public void Refresh()
        {
            if (_column == null || VisualAnchor == null) return;
            GateDamageStage desired = _column.Stage;
            if (!_hasShown || desired != _shown) ApplyStage(desired);
        }

        private void HandleStageChanged(GateDamageStage stage)
        {
            // Stage уже выставлен в RewardColumn до события — Refresh даст то
            // же, но событие гарантирует смену в этом же кадре, без ожидания
            // следующего Update (важно для кадра попадания, перешагнувшего порог).
            Refresh();
        }

        private void ApplyStage(GateDamageStage stage)
        {
            GameObject inst = EnsureInstance(stage);
            if (inst == null && stage != GateDamageStage.S0)
            {
                // Вариант не назначен/не импортирован — честный откат на S0,
                // а не невидимая колонна.
                if (!_warnedMissing)
                {
                    _warnedMissing = true;
                    Debug.LogWarning("[ColumnStageVisualSwitcher] модель стадии " + stage +
                        " не назначена на " + name + " — показываю S0.", this);
                }
                stage = GateDamageStage.S0;
                inst = EnsureInstance(stage);
            }

            GameObject prev = _hasShown ? InstanceOf(_shown) : null;
            if (prev != null && prev != inst) prev.SetActive(false);
            if (inst != null) inst.SetActive(true);

            _shown = stage;
            _hasShown = true;
        }

        private GameObject InstanceOf(GateDamageStage stage)
        {
            switch (stage)
            {
                case GateDamageStage.S1: return _instS1;
                case GateDamageStage.S2: return _instS2;
                case GateDamageStage.S3: return _instS3;
                default: return _instS0;
            }
        }

        private GameObject EnsureInstance(GateDamageStage stage)
        {
            switch (stage)
            {
                case GateDamageStage.S1:
                    if (_instS1 == null) _instS1 = CreateInstance(StageS1Model);
                    return _instS1;
                case GateDamageStage.S2:
                    if (_instS2 == null) _instS2 = CreateInstance(StageS2Model);
                    return _instS2;
                case GateDamageStage.S3:
                    if (_instS3 == null) _instS3 = CreateInstance(StageS3Model);
                    return _instS3;
                default:
                    if (_instS0 == null)
                    {
                        _instS0 = CreateInstance(StageS0Model);
                        // Fallback без назначенной S0: усыновить инстанс билдера.
                        if (_instS0 == null) _instS0 = _foreignChild;
                    }
                    return _instS0;
            }
        }

        private GameObject CreateInstance(GameObject model)
        {
            if (model == null || VisualAnchor == null) return null;
            GameObject inst = Object.Instantiate(model, VisualAnchor);
            inst.name = model.name; // без "(Clone)": стабильные имена детей якоря
            // Тождественный локальный трансформ: крены/сдвиги стадий живут в
            // самих FBX, код их не добавляет и не компенсирует.
            inst.transform.localPosition = Vector3.zero;
            inst.transform.localRotation = Quaternion.identity;
            inst.transform.localScale = Vector3.one;
            inst.SetActive(false);
            return inst;
        }

        private Transform FindAnchor()
        {
            // Якорь — VisualSlot_RomanColumnS0 в глубине ColumnStatic.
            Transform[] all = GetComponentsInChildren<Transform>(true);
            for (int i = 0; i < all.Length; i++)
                if (all[i].name == "VisualSlot_RomanColumnS0") return all[i];
            return null;
        }
    }
}
