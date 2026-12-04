// Одна арена (или улица) как поднимающаяся группа декора.
// Группа предсобрана при старте и скрыта под землёй (HiddenY). Подъём/спуск — каскадом:
// дочерние элементы получают задержку по индексу, поэтому арена «вырастает» волной за 0.8–1.2 с.
// Интерактив арены (трансформаторы, туши, канистры, лужи) — НЕ дети декора: это игровые
// объекты с HP, их ArenaManager активирует отдельно через ArenaInteractives.
using System.Collections;
using UnityEngine;

namespace LastFrontier.Bosses
{
    public enum ArenaState { Hidden, Rising, Shown, Lowering }

    [DisallowMultipleComponent]
    public class ArenaGroup : MonoBehaviour
    {
        [Tooltip("Какому боссу принадлежит арена. Для улицы — StreetArena (отдельный флаг).")]
        public BossId Boss = BossId.Dancer;
        public bool IsStreet;

        [Tooltip("Глубина скрытого состояния (спека декора: y = -3.2).")]
        public float HiddenY = -3.2f;
        [Tooltip("Длительность полного подъёма/спуска, с.")]
        public float TransitionSeconds = 1.1f;
        [Tooltip("Каскад: задержка на каждый дочерний элемент, с.")]
        public float CascadeStep = 0.045f;

        [Header("Палитра локации (unity-art-direction §2.2; числа — ArenaLightingCatalog, env-lighting-2 §0.3)")]
        public Color FogColor = new Color(0.765f, 0.835f, 0.894f);       // #C3D5E4
        public float FogNear = 34f;
        public float FogFar = 95f;
        public Color HemisphereSky = new Color(0.498f, 0.698f, 0.878f);   // #7FB2E0
        public Color HemisphereEquator = new Color(0.737f, 0.796f, 0.847f); // #BCCBD8
        public Color HemisphereGround = new Color(0.541f, 0.498f, 0.439f);  // #8A7F70
        public float HemisphereIntensity = 1.0f;
        public Color SunColor = new Color(1f, 0.953f, 0.863f);            // #FFF3DC
        public float SunIntensity = 3.0f;

        public ArenaState State { get; private set; } = ArenaState.Hidden;

        Transform[] _parts;
        float[] _shownY;
        Coroutine _routine;
        int _generation; // прерывание: любой новый запрос обесценивает текущий корутинный переход

        void Awake()
        {
            int n = transform.childCount;
            _parts = new Transform[n];
            _shownY = new float[n];
            for (int i = 0; i < n; i++)
            {
                _parts[i] = transform.GetChild(i);
                _shownY[i] = _parts[i].localPosition.y;
            }
            SnapHidden();
        }

        /// <summary>Мгновенно под землю, без анимации. Используется при прерывании и ресете.</summary>
        public void SnapHidden()
        {
            _generation++;
            if (_routine != null) { StopCoroutine(_routine); _routine = null; }
            SetGroupY(HiddenY);
            State = ArenaState.Hidden;
            gameObject.SetActive(false);
        }

        /// <summary>Мгновенно в показанное состояние (отладка/восстановление).</summary>
        public void SnapShown()
        {
            _generation++;
            if (_routine != null) { StopCoroutine(_routine); _routine = null; }
            gameObject.SetActive(true);
            SetGroupY(0f);
            State = ArenaState.Shown;
        }

        /// <summary>Анимированный подъём. onDone может не вызваться при прерывании — вызывающий обязан это учитывать.</summary>
        public void Rise(System.Action onDone) => StartTransition(true, onDone);
        public void Lower(System.Action onDone) => StartTransition(false, onDone);

        void StartTransition(bool up, System.Action onDone)
        {
            _generation++;
            if (_routine != null) StopCoroutine(_routine);
            if (up) gameObject.SetActive(true);
            State = up ? ArenaState.Rising : ArenaState.Lowering;
            _routine = StartCoroutine(TransitionRoutine(up, _generation, onDone));
        }

        IEnumerator TransitionRoutine(bool up, int generation, System.Action onDone)
        {
            float from = CurrentGroupY();
            float to = up ? 0f : HiddenY;
            float t = 0f;
            while (t < 1f)
            {
                if (generation != _generation) yield break; // прервано: состояние дочистит вызвавший
                t += Time.deltaTime / Mathf.Max(0.01f, TransitionSeconds);
                float k = Mathf.Clamp01(t);
                float eased = 1f - Mathf.Pow(1f - k, 3f); // easeOutCubic
                // Каскад: каждый элемент идёт со своей фазой внутри общего окна.
                for (int i = 0; i < _parts.Length; i++)
                {
                    float local = Mathf.Clamp01(k * 1.35f - i * CascadeStep / TransitionSeconds);
                    float le = 1f - Mathf.Pow(1f - local, 3f);
                    Vector3 p = _parts[i].localPosition;
                    p.y = _shownY[i] + Mathf.Lerp(from, to, le);
                    _parts[i].localPosition = p;
                }
                yield return null;
            }
            if (generation != _generation) yield break;
            SetGroupY(to);
            State = up ? ArenaState.Shown : ArenaState.Hidden;
            if (!up) gameObject.SetActive(false);
            _routine = null;
            onDone?.Invoke();
        }

        float CurrentGroupY()
        {
            if (_parts.Length == 0) return HiddenY;
            return _parts[0].localPosition.y - _shownY[0];
        }

        void SetGroupY(float groupY)
        {
            for (int i = 0; i < _parts.Length; i++)
            {
                Vector3 p = _parts[i].localPosition;
                p.y = _shownY[i] + groupY;
                _parts[i].localPosition = p;
            }
        }
    }
}
