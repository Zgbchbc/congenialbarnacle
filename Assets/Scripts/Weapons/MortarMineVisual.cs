using UnityEngine;
using UnityEngine.Rendering;

namespace LastFrontier.Weapons
{
    /// <summary>
    /// Визуал падающей мины «Ступы» (projectiles-spec §15): механика миномёта
    /// живёт в WeaponController (телеграф 0,8 с → взрыв), летящей мины как
    /// объекта там нет — этот компонент только РИСУЕТ падение по событию
    /// OnMortarTelegraph: мина появляется высоко над точкой, с наклоном
    /// уходит в вертикаль и падает носом вниз ровно за время телеграфа.
    /// Момент и урон взрыва не меняются.
    ///
    /// Меш/материал/масштаб — из WeaponData текущего ствола контроллера
    /// (ProjectileMesh «Ступы», шаблон модельера боеприпасов, нос −Z).
    /// Пока шаблон не поставлен — фолбэк: тёмная капля-сфера из встроенного
    /// меша. Вешается рядом с WeaponController носителя «Ступы».
    /// </summary>
    public sealed class MortarMineVisual : MonoBehaviour
    {
        [Tooltip("Контроллер стрелка; пусто = искать на этом же объекте")]
        public WeaponController Controller;
        [Tooltip("Высота появления мины над точкой удара, юниты")]
        public float StartHeight = 11f;
        [Tooltip("Начальный наклон мины от вертикали, градусы (дуга миномёта)")]
        public float StartTiltDeg = 35f;

        private GameObject _mine;
        private MeshFilter _filter;
        private MeshRenderer _renderer;
        private Vector3 _point;
        private float _duration;
        private float _timer = -1f;

        // Нос меша (−Z) смотрит вниз: +Z вверх.
        private static readonly Quaternion NoseDown = Quaternion.LookRotation(Vector3.up, Vector3.forward);

        private void Awake()
        {
            if (Controller == null)
                Controller = GetComponent<WeaponController>();

            _mine = new GameObject("MortarMine");
            _mine.transform.SetParent(transform, false);
            _filter = _mine.AddComponent<MeshFilter>();
            _renderer = _mine.AddComponent<MeshRenderer>();
            _renderer.shadowCastingMode = ShadowCastingMode.Off;
            _renderer.receiveShadows = false;
            _renderer.lightProbeUsage = LightProbeUsage.Off;
            _mine.SetActive(false);
        }

        private void OnEnable()
        {
            if (Controller != null)
                Controller.OnMortarTelegraph += HandleTelegraph;
        }

        private void OnDisable()
        {
            if (Controller != null)
                Controller.OnMortarTelegraph -= HandleTelegraph;
        }

        private void HandleTelegraph(Vector3 point, float radius, float duration)
        {
            WeaponData data = Controller != null ? Controller.CurrentWeapon : null;
            ApplyVisual(data);
            _point = point;
            _duration = Mathf.Max(0.05f, duration);
            _timer = 0f;
            _mine.SetActive(true);
            UpdateMine(0f);
        }

        private void ApplyVisual(WeaponData data)
        {
            if (data != null && data.ProjectileMesh != null)
            {
                _filter.sharedMesh = data.ProjectileMesh;
                if (data.ProjectileMaterials != null && data.ProjectileMaterials.Length > 0)
                    _renderer.sharedMaterials = data.ProjectileMaterials;
                else if (data.ProjectileMaterial != null)
                    _renderer.sharedMaterial = data.ProjectileMaterial;
                _mine.transform.localScale = data.ProjectileScale == Vector3.zero
                    ? Vector3.one : data.ProjectileScale;
                return;
            }
            // Фолбэк до поставки шаблона: тёмная капля (сфера, вытянутая по полёту).
            _filter.sharedMesh = Resources.GetBuiltinResource<Mesh>("Sphere.fbx");
            _mine.transform.localScale = new Vector3(0.09f, 0.09f, 0.144f);
        }

        private void Update()
        {
            if (_timer < 0f) return;
            _timer += Time.deltaTime;
            float t = Mathf.Clamp01(_timer / _duration);
            UpdateMine(t);
            if (t >= 1f)
            {
                _timer = -1f;
                _mine.SetActive(false); // дальше — взрыв VFX-отдела
            }
        }

        private void UpdateMine(float t)
        {
            // Падение с ускорением: высота по t², наклон сходит в вертикаль.
            float height = Mathf.Lerp(StartHeight, 0f, t * t);
            _mine.transform.position = _point + Vector3.up * height;
            Quaternion tilted = NoseDown * Quaternion.Euler(StartTiltDeg * (1f - t), 0f, 0f);
            _mine.transform.rotation = tilted;
        }
    }
}
