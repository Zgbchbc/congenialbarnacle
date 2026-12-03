using UnityEngine;

namespace LastFrontier.UI
{
    /// <summary>
    /// Мини-дуга перезарядки над головой помощника в 3D-сцене (ux-spec §4.3).
    /// Видна только пока помощник перезаряжается (янтарная, заполняется за его перезарядку)
    /// или 200 мс зелёной вспышкой при получении ствола/усиления. В обычном огне дуги нет.
    /// Реализация: веерный меш на 24 сегмента, перестраивается только при смене шага прогресса —
    /// без света, без аллокаций в кадре. Размер: 0,5 юнита; при 4+ помощниках геймплей ставит 0,38 (SetSize).
    /// </summary>
    public class HelperReloadArc : MonoBehaviour
    {
        private const int Segments = 24;
        private const float InnerR = 0.82f; // в долях внешнего радиуса

        private Mesh _mesh;
        private MeshRenderer _renderer;
        private Material _material;
        private int _lastStep = -1;
        private float _flashT = -1f;
        private Camera _cam;

        private void Awake()
        {
            _mesh = new Mesh { name = "HelperReloadArc" };
            var mf = gameObject.AddComponent<MeshFilter>();
            mf.sharedMesh = _mesh;
            _renderer = gameObject.AddComponent<MeshRenderer>();
            _material = new Material(Shader.Find("Sprites/Default"));
            _renderer.sharedMaterial = _material;
            _renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            _renderer.receiveShadows = false;
            SetColor(UiTokens.ReloadAmber);
            gameObject.SetActive(false);
        }

        /// <summary>Размер дуги в юнитах мира (0,5; 0,38 при 4+ помощниках).</summary>
        public void SetSize(float worldWidth) => transform.localScale = Vector3.one * (worldWidth * 0.5f);

        private void SetColor(Color c)
        {
            c.a = 0.95f;
            if (_material != null) _material.color = c;
        }

        /// <summary>Геймплей зовёт каждый кадр для каждого помощника. progress 0..1; active=false прячет дугу.</summary>
        public void SetReloading(bool active, float progress)
        {
            if (_flashT >= 0f) return; // вспышка получения важнее дуги
            if (!active)
            {
                if (gameObject.activeSelf) gameObject.SetActive(false);
                _lastStep = -1;
                return;
            }
            if (!gameObject.activeSelf) { gameObject.SetActive(true); SetColor(UiTokens.ReloadAmber); }
            int step = Mathf.Clamp(Mathf.RoundToInt(Mathf.Clamp01(progress) * Segments), 0, Segments);
            if (step != _lastStep)
            {
                _lastStep = step;
                BuildArc(step);
            }
        }

        /// <summary>Зелёная вспышка 200 мс: помощник получил ствол/усиление.</summary>
        public void FlashReceived()
        {
            gameObject.SetActive(true);
            SetColor(UiTokens.HpOk);
            BuildArc(Segments);
            _flashT = 0f;
        }

        private void BuildArc(int filledSegments)
        {
            // Веер кольца: от верха (12 часов) по часовой стрелке, как кольцо героя.
            var verts = new Vector3[Segments * 6];
            var idx = new int[Segments * 6];
            int v = 0;
            for (int i = 0; i < Segments; i++)
            {
                float a0 = Mathf.PI * 0.5f - (i / (float)Segments) * Mathf.PI * 2f;
                float a1 = Mathf.PI * 0.5f - ((i + 1) / (float)Segments) * Mathf.PI * 2f;
                Vector3 o0 = new Vector3(Mathf.Cos(a0), Mathf.Sin(a0), 0f);
                Vector3 o1 = new Vector3(Mathf.Cos(a1), Mathf.Sin(a1), 0f);
                verts[v + 0] = o0 * InnerR; verts[v + 1] = o0; verts[v + 2] = o1;
                verts[v + 3] = o0 * InnerR; verts[v + 4] = o1; verts[v + 5] = o1 * InnerR;
                for (int k = 0; k < 6; k++) idx[v + k] = v + k;
                v += 6;
            }
            _mesh.Clear();
            _mesh.vertices = verts;
            // Рисуем только заполненные сегменты — через индексный диапазон.
            var filled = new int[filledSegments * 6];
            System.Array.Copy(idx, filled, filled.Length);
            _mesh.triangles = filled;
            _mesh.RecalculateBounds();
        }

        private void LateUpdate()
        {
            // Билборд к камере: дуга всегда лицом к игроку.
            if (_cam == null) _cam = Camera.main;
            if (_cam != null) transform.rotation = _cam.transform.rotation;

            if (_flashT >= 0f)
            {
                _flashT += Time.deltaTime;
                if (_flashT >= 0.2f)
                {
                    _flashT = -1f;
                    _lastStep = -1;
                    gameObject.SetActive(false);
                }
            }
        }

        private void OnDestroy()
        {
            if (_mesh != null) Destroy(_mesh);
            if (_material != null) Destroy(_material);
        }
    }
}
