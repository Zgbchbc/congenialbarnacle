using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace LastFrontier.Weapons
{
    /// <summary>
    /// Визуал гильзы одного калибра для CasingEjector: меш + материал
    /// модельера боеприпасов (гильзы 9×19 / .357 / 12 кал. / 5,45 по
    /// рецепту критика патронов, латунь по фото brass-casings.jpg).
    /// Длина меша — по локальной оси Z. Если запись не задана, эжектор
    /// использует процедурный фолбэк (цилиндр + закраина, цвет калибра).
    /// </summary>
    [Serializable]
    public sealed class CasingVisualEntry
    {
        public CasingType Type = CasingType.None;
        public Mesh Mesh;
        public Material Material;
        public Vector3 Scale = Vector3.one;
    }

    /// <summary>
    /// Одна выброшенная гильза из пула: упрощённая кинематика без
    /// Rigidbody — вылет из порта, падение, отскок от земли, лежание
    /// 2–3 с, возврат в пул (рецепт критика патронов). Мировых
    /// коллайдеров не трогает: земля — плоскость y=0 поля.
    /// </summary>
    public sealed class CasingBody : MonoBehaviour
    {
        public bool IsActive { get; private set; }
        /// <summary>Время с выброса (для рецикла самой старой при переполнении пула).</summary>
        public float Age { get; private set; }

        private Vector3 _velocity;
        private Vector3 _angularVelocity;
        private float _groundTimer = -1f; // <0 — ещё не касалась земли
        private float _groundLife;
        private Quaternion _lyingRotation;
        private Action<CasingBody> _onRelease;

        private const float Gravity = 12f; // как у дуговых снарядов проекта — падение не «плавает»
        private const float RestHeight = 0.025f;

        public void Fly(Vector3 position, Quaternion rotation, Vector3 velocity,
            float groundLife, Action<CasingBody> onRelease)
        {
            transform.position = position;
            transform.rotation = rotation;
            _velocity = velocity;
            _angularVelocity = new Vector3(
                UnityEngine.Random.Range(-720f, 720f),
                UnityEngine.Random.Range(-720f, 720f),
                UnityEngine.Random.Range(-720f, 720f));
            _groundTimer = -1f;
            _groundLife = groundLife;
            _onRelease = onRelease;
            Age = 0f;
            IsActive = true;
            gameObject.SetActive(true);
        }

        private void Update()
        {
            if (!IsActive) return;
            float dt = Time.deltaTime;
            Age += dt;

            // Лежание 2–3 с считается от первого касания земли.
            if (_groundTimer >= 0f)
            {
                _groundTimer += dt;
                if (_groundTimer >= _groundLife)
                {
                    Release();
                    return;
                }
            }

            bool settled = _velocity.y == 0f
                && transform.position.y <= RestHeight + 0.001f
                && _velocity.x * _velocity.x + _velocity.z * _velocity.z < 0.0025f;
            if (settled)
            {
                // Лежит: доворачиваемся в позу «на боку» и ждём возврата в пул.
                transform.rotation = Quaternion.Slerp(transform.rotation, _lyingRotation,
                    1f - Mathf.Exp(-10f * dt));
                return;
            }

            _velocity.y -= Gravity * dt;
            transform.position += _velocity * dt;
            transform.Rotate(_angularVelocity * dt, Space.World);

            if (transform.position.y <= RestHeight)
            {
                Vector3 pos = transform.position;
                pos.y = RestHeight;
                transform.position = pos;

                if (_groundTimer < 0f)
                {
                    _groundTimer = 0f;
                    _lyingRotation = Quaternion.Euler(0f, UnityEngine.Random.Range(0f, 360f), 0f);
                }

                if (_velocity.y < 0f)
                {
                    _velocity.y = -_velocity.y * 0.35f; // отскок
                    if (_velocity.y < 0.6f) _velocity.y = 0f;
                }
                _velocity.x *= 0.65f;
                _velocity.z *= 0.65f;
                _angularVelocity *= 0.5f;
            }
        }

        public void Release()
        {
            if (!IsActive) return;
            IsActive = false;
            gameObject.SetActive(false);
            _onRelease?.Invoke(this);
        }
    }

    /// <summary>
    /// Выброс гильз стрелка (ammo-critic, раздел гильз): вешается рядом
    /// с WeaponController на героя/помощника. Подписывается на события
    /// контроллера: выстрел — гильза калибра ствола (WeaponData.Casing),
    /// револьверы — только при перезарядке звёздочкой (CasingsOnReloadOnly,
    /// пачка до 6), подствольник «Ключа» — гильза 12 кал. (SubCasing).
    /// Пул свой на стрелка, объектов на выстрел не создаётся после
    /// прогрева пула; кап MaxCasings рециклит самую старую гильзу.
    /// </summary>
    public sealed class CasingEjector : MonoBehaviour
    {
        [Tooltip("Контроллер стрелка; пусто = искать на этом же объекте")]
        public WeaponController Controller;
        [Tooltip("Точка выброса; пусто = дуло контроллера, затем его трансформ")]
        public Transform EjectPort;
        [Tooltip("Визуалы гильз по калибрам от модельера боеприпасов; пусто = процедурный фолбэк")]
        public List<CasingVisualEntry> Casings = new List<CasingVisualEntry>();
        public int MaxCasings = 40;
        public float MinGroundLife = 2f;
        public float MaxGroundLife = 3f;

        private readonly List<CasingBody> _pool = new List<CasingBody>();

        private void Awake()
        {
            if (Controller == null)
                Controller = GetComponent<WeaponController>();
        }

        private void OnEnable()
        {
            if (Controller == null) return;
            Controller.OnShotFired += HandleShotFired;
            Controller.OnReloadStarted += HandleReloadStarted;
            Controller.OnSubBarrelFired += HandleSubBarrelFired;
        }

        private void OnDisable()
        {
            if (Controller == null) return;
            Controller.OnShotFired -= HandleShotFired;
            Controller.OnReloadStarted -= HandleReloadStarted;
            Controller.OnSubBarrelFired -= HandleSubBarrelFired;
        }

        private void HandleShotFired()
        {
            WeaponData data = Controller != null ? Controller.CurrentWeapon : null;
            if (data == null || data.Casing == CasingType.None || data.CasingsOnReloadOnly)
                return;
            Eject(data.Casing, 1);
        }

        private void HandleReloadStarted()
        {
            WeaponData data = Controller != null ? Controller.CurrentWeapon : null;
            if (data == null || !data.CasingsOnReloadOnly || data.Casing == CasingType.None)
                return;
            // Револьверы: звёздочка выбивает весь барабан разом (до 6 гильз).
            Eject(data.Casing, Mathf.Clamp(data.MagazineSize, 1, 6));
        }

        private void HandleSubBarrelFired()
        {
            WeaponData data = Controller != null ? Controller.CurrentWeapon : null;
            if (data == null || data.SubCasing == CasingType.None)
                return;
            Eject(data.SubCasing, 1);
        }

        /// <summary>Выбросить count гильз калибра из порта выброса.</summary>
        public void Eject(CasingType type, int count)
        {
            if (type == CasingType.None || count <= 0) return;
            Transform port = EjectPort != null ? EjectPort
                : (Controller != null && Controller.Muzzle != null ? Controller.Muzzle
                : (Controller != null ? Controller.transform : transform));

            Vector3 right = port.right;
            Vector3 forward = port.forward;
            for (int i = 0; i < count; i++)
            {
                CasingBody body = GetBody();
                ApplyVisual(body, type);
                Vector3 velocity = right * UnityEngine.Random.Range(0.7f, 1.4f)
                    + Vector3.up * UnityEngine.Random.Range(1.3f, 2.2f)
                    - forward * 0.25f;
                Vector3 pos = port.position + right * 0.05f
                    + new Vector3(UnityEngine.Random.Range(-0.02f, 0.02f), 0f,
                        UnityEngine.Random.Range(-0.02f, 0.02f));
                body.Fly(pos, port.rotation, velocity,
                    UnityEngine.Random.Range(MinGroundLife, MaxGroundLife), null);
            }
        }

        private CasingBody GetBody()
        {
            CasingBody oldest = null;
            for (int i = 0; i < _pool.Count; i++)
            {
                if (!_pool[i].IsActive) return _pool[i];
                if (oldest == null || _pool[i].Age > oldest.Age) oldest = _pool[i];
            }
            if (_pool.Count >= MaxCasings && oldest != null)
            {
                oldest.Release(); // переполнение: самая старая уходит в пул досрочно
                return oldest;
            }
            var go = new GameObject("Casing");
            var visual = new GameObject("Visual");
            visual.transform.SetParent(go.transform, false);
            var filter = visual.AddComponent<MeshFilter>();
            var renderer = visual.AddComponent<MeshRenderer>();
            renderer.shadowCastingMode = ShadowCastingMode.Off;
            renderer.receiveShadows = false;
            renderer.lightProbeUsage = LightProbeUsage.Off;
            var body = go.AddComponent<CasingBody>();
            go.SetActive(false); // в пул — неактивной (IsActive и так false)
            _pool.Add(body);
            return body;
        }

        private void ApplyVisual(CasingBody body, CasingType type)
        {
            Transform visual = body.transform.Find("Visual");
            var filter = visual.GetComponent<MeshFilter>();
            var renderer = visual.GetComponent<MeshRenderer>();

            CasingVisualEntry entry = FindEntry(type);
            if (entry != null && entry.Mesh != null)
            {
                visual.localRotation = Quaternion.identity;
                visual.localScale = entry.Scale == Vector3.zero ? Vector3.one : entry.Scale;
                filter.sharedMesh = entry.Mesh;
                if (entry.Material != null)
                    renderer.sharedMaterial = entry.Material;
                return;
            }

            // Процедурный фолбэк до поставки модельера: цилиндр вдоль Z
            // (встроенный Cylinder повёрнут Y→Z), длина ~0,07 (гильза 9×19
            // в масштабе читаемости ×4 по рецепту критика), цвет калибра.
            visual.localRotation = Quaternion.Euler(90f, 0f, 0f);
            float s = FallbackScale(type);
            visual.localScale = new Vector3(0.04f * s, 0.035f * s, 0.04f * s);
            filter.sharedMesh = FallbackMesh;
            renderer.sharedMaterial = GetFallbackMaterial(type);
        }

        private CasingVisualEntry FindEntry(CasingType type)
        {
            for (int i = 0; i < Casings.Count; i++)
                if (Casings[i] != null && Casings[i].Type == type)
                    return Casings[i];
            return null;
        }

        private static float FallbackScale(CasingType type)
        {
            switch (type)
            {
                case CasingType.Magnum357: return 1.15f;
                case CasingType.Shotgun12: return 1.6f;
                case CasingType.Rifle545: return 1.1f;
                case CasingType.Carbine: return 0.95f;
                default: return 1f;
            }
        }

        private static Mesh _fallbackMesh;
        private static Mesh FallbackMesh
        {
            get
            {
                if (_fallbackMesh == null)
                    _fallbackMesh = Resources.GetBuiltinResource<Mesh>("Cylinder.fbx");
                return _fallbackMesh;
            }
        }

        private static readonly Dictionary<CasingType, Material> FallbackMaterials
            = new Dictionary<CasingType, Material>();

        private static Material GetFallbackMaterial(CasingType type)
        {
            if (FallbackMaterials.TryGetValue(type, out Material cached) && cached != null)
                return cached;
            Color color;
            switch (type)
            {
                case CasingType.Magnum357: color = new Color(0.72f, 0.45f, 0.20f); break; // медь #B87333
                case CasingType.Shotgun12: color = new Color(0.66f, 0.20f, 0.15f); break; // красная трубка #A83226
                case CasingType.Rifle545: color = new Color(0.55f, 0.48f, 0.25f); break;  // лакированная сталь 5,45
                case CasingType.Carbine: color = new Color(0.75f, 0.60f, 0.29f); break;   // светлая латунь #C09A4A
                default: color = new Color(0.65f, 0.49f, 0.23f); break;                   // латунь #A67C3A
            }
            Shader shader = Shader.Find("Universal Render Pipeline/Lit");
            if (shader == null) shader = Shader.Find("Standard");
            var mat = new Material(shader) { name = "CasingFallback_" + type };
            if (mat.HasProperty("_BaseColor")) mat.SetColor("_BaseColor", color);
            if (mat.HasProperty("_Color")) mat.SetColor("_Color", color);
            if (mat.HasProperty("_Metallic")) mat.SetFloat("_Metallic", 0.9f);
            if (mat.HasProperty("_Smoothness")) mat.SetFloat("_Smoothness", 0.65f); // roughness ~0,35
            FallbackMaterials[type] = mat;
            return mat;
        }
    }
}
