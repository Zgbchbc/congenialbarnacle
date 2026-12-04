using LastFrontier.Destruction;
using LastFrontier.Gameplay;
using LastFrontier.Weapons;
using UnityEngine;

namespace LastFrontier.UI
{
    /// <summary>
    /// Знак награды колонны (v3-ui-tech §3): мировой билборд над капителью, без текста.
    /// Техника — от HelperReloadArc: разворот к камере в LateUpdate, перестройка только
    /// при смене состояния, ноль аллокаций в кадре.
    /// Содержимое по RewardOffer: Weapon — силуэт конкретного ствола (WeaponIconSet,
    /// фолбэк — сериализованный массив по порядку WeaponId); Helpers — ряд процедурных
    /// человечков по HelperCount (до 5); BuffHeal — сердце; BuffAttackSpeed — молния;
    /// BuffDamage — звёздный всполох. Нимб — тот же спрайт, scale ×1.18, пульс alpha
    /// 0.55–0.9; ЦВЕТ нимба = стадия разрушения колонны (Q1: цифр прочности нет):
    /// S0 — Gold, S1 — ReloadAmber (#E8A33D), S2 — HeatMid (#E06A1F), S3 — Danger (#C0392B).
    /// Парение sin ±0.06 м, период ~2 с. У активной колонны нимб ярче.
    /// При Destroyed колонны — вспышка и гашение знака.
    /// </summary>
    public class ColumnRewardSign : MonoBehaviour
    {
        [Header("Источник силуэтов оружия (ассет может быть не создан — тогда фолбэк)")]
        [SerializeField] private WeaponIconSet iconSet;
        [Tooltip("Фолбэк-силуэты по порядку WeaponId: индекс = (int)WeaponId − 1.")]
        [SerializeField] private Sprite[] weaponFallbackIcons;

        [Header("Размеры (м мира)")]
        [SerializeField] private float weaponSize = 1.0f;
        [SerializeField] private float buffSize = 0.7f;
        [SerializeField] private float figureSize = 0.55f;

        private const int MaxFigures = 5;

        private SpriteRenderer _halo;
        private SpriteRenderer _icon;
        private SpriteRenderer[] _figures;
        private Camera _cam;
        private Vector3 _baseLocalPos;
        private float _phase;               // фаза парения/пульса, сдвиг на знак
        private bool _shown = true;
        private bool _isCurrent;            // активная (ближняя) колонна — нимб ярче
        private GateDamageStage _stage = GateDamageStage.S0;
        private RewardKind _kind = (RewardKind)(-1);
        private float _flashT = -1f;        // вспышка при Destroyed, затем гашение
        private float _fade = 1f;
        private RewardColumn _boundColumn;

        // ---------- Процедурные силуэты усилений/человечков (кэш, строятся один раз) ----------
        private static Sprite _personSprite, _heartSprite, _boltSprite, _burstSprite;

        private void Awake()
        {
            _baseLocalPos = transform.localPosition;
            _phase = Random.value * Mathf.PI * 2f;
            BuildRenderers();
            ApplyStageColor();
            SetRenderersVisible(false);
        }

        private void BuildRenderers()
        {
            _halo = MakeRenderer("Halo", -1);
            _icon = MakeRenderer("Icon", 0);
            _figures = new SpriteRenderer[MaxFigures];
            for (int i = 0; i < MaxFigures; i++)
                _figures[i] = MakeRenderer("Figure" + i, 0);
        }

        private SpriteRenderer MakeRenderer(string name, int orderDelta)
        {
            var go = new GameObject(name);
            go.transform.SetParent(transform, false);
            var sr = go.AddComponent<SpriteRenderer>();
            sr.sortingOrder = 100 + orderDelta;
            return sr;
        }

        // ---------- Публичный контракт знака ----------

        /// <summary>Показать награду. Перестройка — только при фактической смене содержимого.</summary>
        public void SetOffer(RewardOffer offer)
        {
            _kind = offer.Kind;
            _flashT = -1f;
            _fade = 1f;
            HideAllSprites();

            switch (offer.Kind)
            {
                case RewardKind.Weapon:
                    _icon.sprite = ResolveWeaponSprite(offer.Weapon);
                    _icon.transform.localScale = Vector3.one * weaponSize;
                    _halo.sprite = _icon.sprite;
                    break;
                case RewardKind.Helpers:
                    int n = Mathf.Clamp(offer.HelperCount, 1, MaxFigures);
                    float step = figureSize * 0.85f;
                    for (int i = 0; i < n; i++)
                    {
                        var f = _figures[i];
                        f.sprite = BonusSprite(RewardKind.Helpers, PersonSprite);
                        f.transform.localPosition = new Vector3((i - (n - 1) * 0.5f) * step, 0f, 0f);
                        f.transform.localScale = Vector3.one * figureSize;
                        f.color = Color.white;
                    }
                    _halo.sprite = BonusSprite(RewardKind.Helpers, PersonSprite); // нимб — за центральной фигуркой
                    _halo.transform.localPosition = n > 1 ? _figures[n / 2].transform.localPosition : Vector3.zero;
                    break;
                case RewardKind.BuffHeal:
                    SetBuffIcon(BonusSprite(RewardKind.BuffHeal, HeartSprite));
                    break;
                case RewardKind.BuffAttackSpeed:
                    SetBuffIcon(BonusSprite(RewardKind.BuffAttackSpeed, BoltSprite));
                    break;
                case RewardKind.BuffDamage:
                    SetBuffIcon(BonusSprite(RewardKind.BuffDamage, BurstSprite));
                    break;
            }
            if (_kind != RewardKind.Helpers) _halo.transform.localPosition = Vector3.zero;
            _halo.transform.localScale = (_kind == RewardKind.Weapon
                ? Vector3.one * weaponSize
                : Vector3.one * buffSize) * 1.18f;
            ApplyStageColor();
            SetRenderersVisible(_shown);
        }

        private void SetBuffIcon(Sprite s)
        {
            _icon.sprite = s;
            _icon.transform.localScale = Vector3.one * buffSize;
            _halo.sprite = s;
        }

        private Sprite ResolveWeaponSprite(WeaponData weapon)
        {
            if (weapon == null) return null;
            if (iconSet != null)
            {
                var s = iconSet.Get(weapon.Id);
                if (s != null) return s;
            }
            int idx = (int)weapon.Id - 1;
            if (weaponFallbackIcons != null && idx >= 0 && idx < weaponFallbackIcons.Length)
                return weaponFallbackIcons[idx];
            return null; // пустой нимб: знак не падает, силуэта просто нет
        }

        /// <summary>Иконка бонуса: приоритет — WeaponIconSet (ассет художника иконок),
        /// фолбэк — процедурный спрайт в той же метафоре.</summary>
        private Sprite BonusSprite(RewardKind kind, Sprite procedural)
        {
            if (iconSet != null)
            {
                var s = iconSet.GetBonus(kind);
                if (s != null) return s;
            }
            return procedural;
        }

        /// <summary>Стадия разрушения колонны: цвет нимба (цифр прочности нет — Q1).</summary>
        public void SetStage(GateDamageStage stage)
        {
            if (stage == _stage) return;
            _stage = stage;
            ApplyStageColor();
        }

        /// <summary>Активная (ближняя) колонна ряда. По v3-ui-tech §3.1 знаки
        /// видны у ВСЕХ колонн ряда — очередь наград читается наперёд; активность
        /// меняет ТОЛЬКО яркость и пульс нимба, знак не гаснет и не включается.
        /// (Прежний SetActive прятал знаки неактивных колонн целиком — конфликт
        /// со спекой §3.1, закрыт этой правкой.) Видимостью управляют Bind
        /// (награда назначена) и вспышка финала колонны.</summary>
        public void SetCurrent(bool current)
        {
            _isCurrent = current;
            if (_flashT < 0f) SetRenderersVisible(_shown);
        }

        /// <summary>Подписка на колонну контракта: стадии и финал приходят сами.</summary>
        public void Bind(RewardColumn column)
        {
            Unbind();
            _boundColumn = column;
            if (column == null) return;
            column.StageChanged += SetStage;
            column.Destroyed += OnColumnDestroyed;
            // Стадия синхронизируется напрямую: Setup() колонны сбрасывает
            // Stage в S0 без события StageChanged, а у переиспользованной
            // колонны ряда знак мог остаться на S3 прошлого финала.
            _stage = column.Stage;
            SetOffer(column.Offer);
        }

        public void Unbind()
        {
            if (_boundColumn == null) return;
            _boundColumn.StageChanged -= SetStage;
            _boundColumn.Destroyed -= OnColumnDestroyed;
            _boundColumn = null;
        }

        private void OnColumnDestroyed(RewardColumn column)
        {
            _flashT = 0f; // вспышка и гашение — в LateUpdate
        }

        private void OnDestroy() => Unbind();

        // ---------- Внутреннее ----------

        private Color StageColor()
        {
            switch (_stage)
            {
                case GateDamageStage.S1: return UiTokens.ReloadAmber; // #E8A33D
                case GateDamageStage.S2: return UiTokens.HeatMid;     // #E06A1F
                case GateDamageStage.S3: return UiTokens.Danger;      // #C0392B
                default: return UiTokens.Gold;                        // S0 золото/белый
            }
        }

        private void ApplyStageColor()
        {
            if (_halo != null) _halo.color = StageColor();
        }

        private void HideAllSprites()
        {
            if (_icon != null) _icon.sprite = null;
            if (_halo != null) _halo.sprite = null;
            if (_figures != null)
                foreach (var f in _figures) if (f != null) f.sprite = null;
        }

        private void SetRenderersVisible(bool v)
        {
            if (_halo != null) _halo.enabled = v;
            if (_icon != null) _icon.enabled = v;
            if (_figures != null)
                foreach (var f in _figures) if (f != null) f.enabled = v;
        }

        private void LateUpdate()
        {
            if (_cam == null) _cam = Camera.main;
            if (_cam != null) transform.rotation = _cam.transform.rotation;

            float t = Time.time + _phase;
            // Парение: ±0.06 м, период ~2 с.
            transform.localPosition = _baseLocalPos + new Vector3(0f, Mathf.Sin(t * Mathf.PI) * 0.06f, 0f);

            if (_flashT >= 0f)
            {
                _flashT += Time.deltaTime;
                float k = Mathf.Clamp01(_flashT / 0.3f);
                _fade = 1f - k;
                if (_halo != null)
                {
                    Color c = Color.white; // вспышка белым поверх цвета стадии
                    c.a = _fade;
                    _halo.color = c;
                }
                if (_icon != null) { Color c = Color.white; c.a = _fade; _icon.color = c; }
                if (k >= 1f) { _flashT = -1f; SetRenderersVisible(false); }
                return;
            }

            // Пульс нимба 0.55–0.9; у активной колонны — ярче (0.75–1.0).
            if (_halo != null && _shown)
            {
                float pulse = 0.5f + 0.5f * Mathf.Sin(t * Mathf.PI); // период ~2 с
                float a = _isCurrent ? Mathf.Lerp(0.75f, 1.0f, pulse) : Mathf.Lerp(0.55f, 0.9f, pulse);
                Color c = StageColor();
                c.a = a * _fade;
                _halo.color = c;
            }
        }

        // ---------- Процедурные спрайты (Texture2D → Sprite, статический кэш) ----------

        private static Sprite PersonSprite => _personSprite ?? (_personSprite = BuildSprite(DrawPerson));
        private static Sprite HeartSprite => _heartSprite ?? (_heartSprite = BuildSprite(DrawHeart));
        private static Sprite BoltSprite => _boltSprite ?? (_boltSprite = BuildSprite(DrawBolt));
        private static Sprite BurstSprite => _burstSprite ?? (_burstSprite = BuildSprite(DrawBurst));

        private delegate bool ShapeFn(float x, float y); // x,y в 0..1, центр 0.5

        private static Sprite BuildSprite(ShapeFn fn)
        {
            const int size = 64;
            var tex = new Texture2D(size, size, TextureFormat.RGBA32, false);
            for (int y = 0; y < size; y++)
                for (int x = 0; x < size; x++)
                    tex.SetPixel(x, y, fn((x + 0.5f) / size, (y + 0.5f) / size) ? Color.white : Color.clear);
            tex.Apply();
            return Sprite.Create(tex, new Rect(0, 0, size, size), new Vector2(0.5f, 0.5f), size);
        }

        private static bool DrawPerson(float x, float y)
        {
            // Голова — круг; корпус — скруглённый прямоугольник; ноги — прорезь снизу.
            float dx = x - 0.5f, dy = y - 0.80f;
            if (dx * dx + dy * dy < 0.11f * 0.11f) return true;
            if (y > 0.08f && y < 0.66f && Mathf.Abs(dx) < 0.16f)
            {
                if (y < 0.30f && Mathf.Abs(dx) < 0.035f) return false; // прорезь между ног
                return true;
            }
            return false;
        }

        private static bool DrawHeart(float x, float y)
        {
            // Неявное сердце: (x² + (y−|x|^0.66)² ... ) — классическая формула в локальных координатах.
            float a = (x - 0.5f) * 2.4f;
            float b = (0.52f - y) * 2.4f;
            float v = a * a + b * b - 1f;
            return v * v * v - a * a * b * b * b < 0f;
        }

        private static bool DrawBolt(float x, float y)
        {
            // Молния: два ломаных отрезка (полигон по барицентрике полос).
            if (y > 0.52f)
            {
                float cx = 0.58f - (y - 0.52f) * 0.55f;
                return Mathf.Abs(x - cx) < 0.13f && y < 0.97f;
            }
            float cx2 = 0.42f + (0.52f - y) * 0.55f;
            return Mathf.Abs(x - cx2) < 0.13f && y > 0.04f;
        }

        private static bool DrawBurst(float x, float y)
        {
            // Звёздный всполох: радиус модулируется 8 лучами.
            float dx = x - 0.5f, dy = y - 0.5f;
            float r = Mathf.Sqrt(dx * dx + dy * dy);
            float ang = Mathf.Atan2(dy, dx);
            float spike = 0.30f + 0.18f * Mathf.Abs(Mathf.Cos(ang * 4f));
            return r < spike;
        }
    }
}
