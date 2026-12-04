using UnityEngine;

namespace LastFrontier.Animation
{
    /// <summary>
    /// Привязка процедурной анимации к иерархии пивотов модели (animation-spec.md §1).
    ///
    /// Контракт модельеров: модель — иерархия пустых пивотов с ИМЕНАМИ
    /// body, head, shL, elL, shR, elR, hipL, kneeL, hipR, kneeR (как в
    /// modelling-v3/build_chars.py), меши — дети пивотов, REST-поза запечена
    /// в локальных поворотах пивотов (у зомби — поза «руки вперёд» ANATOMY-MARKUP §1.4).
    /// Скиннинг/кости НЕ нужны: драйверы пишут только localRotation/localPosition
    /// пивотов как rest * offset — поэтому знак осей импорта FBX не важен,
    /// калибровка — тремя знаками ниже на префабе.
    /// </summary>
    public sealed class ProceduralRig : MonoBehaviour
    {
        [Header("Имена пивотов (контракт build_chars.py)")]
        public string BodyName = "body";
        public string HeadName = "head";
        public string ShoulderLName = "shL";
        public string ElbowLName = "elL";
        public string ShoulderRName = "shR";
        public string ElbowRName = "elR";
        public string HipLName = "hipL";
        public string KneeLName = "kneeL";
        public string HipRName = "hipR";
        public string KneeRName = "kneeR";

        [Header("Калибровка знаков осей (под импорт FBX)")]
        [Tooltip("Положительный pitch канала = наклон вперёд. Если на модели наоборот — поставить -1.")]
        public float PitchSign = 1f;
        public float RollSign = 1f;
        public float YawSign = 1f;

        public Transform Body { get; private set; }
        public Transform Head { get; private set; }
        public Transform ShL { get; private set; }
        public Transform ElL { get; private set; }
        public Transform ShR { get; private set; }
        public Transform ElR { get; private set; }
        public Transform HipL { get; private set; }
        public Transform KneeL { get; private set; }
        public Transform HipR { get; private set; }
        public Transform KneeR { get; private set; }

        private Quaternion _bodyRest, _headRest, _shLRest, _elLRest, _shRRest, _elRRest;
        private Quaternion _hipLRest, _kneeLRest, _hipRRest, _kneeRRest;
        private Vector3 _bodyRestPos;

        private bool _bound;

        /// <summary>Найти пивоты и запомнить rest-позу. Вызывать после активации из пула.</summary>
        public void Bind()
        {
            Body = Find(BodyName);
            Head = Find(HeadName);
            ShL = Find(ShoulderLName);
            ElL = Find(ElbowLName);
            ShR = Find(ShoulderRName);
            ElR = Find(ElbowRName);
            HipL = Find(HipLName);
            KneeL = Find(KneeLName);
            HipR = Find(HipRName);
            KneeR = Find(KneeRName);

            _bodyRest = Rest(Body); _headRest = Rest(Head);
            _shLRest = Rest(ShL); _elLRest = Rest(ElL);
            _shRRest = Rest(ShR); _elRRest = Rest(ElR);
            _hipLRest = Rest(HipL); _kneeLRest = Rest(KneeL);
            _hipRRest = Rest(HipR); _kneeRRest = Rest(KneeR);
            _bodyRestPos = Body != null ? Body.localPosition : Vector3.zero;
            _bound = Body != null;
        }

        public bool IsBound { get { return _bound; } }

        private Transform Find(string pivotName)
        {
            if (string.IsNullOrEmpty(pivotName)) return null;
            Transform[] all = GetComponentsInChildren<Transform>(true);
            for (int i = 0; i < all.Length; i++)
                if (all[i].name == pivotName) return all[i];
            return null;
        }

        private static Quaternion Rest(Transform t)
        {
            return t != null ? t.localRotation : Quaternion.identity;
        }

        /// <summary>Задать смещение пивота от rest-позы, градусы: x — pitch
        /// (положительный = вперёд/вниз по PitchSign), y — yaw, z — roll.</summary>
        public void SetOffset(Transform pivot, Quaternion rest, float pitchDeg, float yawDeg, float rollDeg)
        {
            if (pivot == null) return;
            pivot.localRotation = rest * Quaternion.Euler(
                pitchDeg * PitchSign, yawDeg * YawSign, rollDeg * RollSign);
        }

        public void SetBody(float p, float y, float r) { SetOffset(Body, _bodyRest, p, y, r); }
        public void SetHead(float p, float y, float r) { SetOffset(Head, _headRest, p, y, r); }
        public void SetShL(float p, float y, float r) { SetOffset(ShL, _shLRest, p, y, r); }
        public void SetElL(float p, float y, float r) { SetOffset(ElL, _elLRest, p, y, r); }
        public void SetShR(float p, float y, float r) { SetOffset(ShR, _shRRest, p, y, r); }
        public void SetElR(float p, float y, float r) { SetOffset(ElR, _elRRest, p, y, r); }
        public void SetHipL(float p, float y, float r) { SetOffset(HipL, _hipLRest, p, y, r); }
        public void SetKneeL(float p, float y, float r) { SetOffset(KneeL, _kneeLRest, p, y, r); }
        public void SetHipR(float p, float y, float r) { SetOffset(HipR, _hipRRest, p, y, r); }
        public void SetKneeR(float p, float y, float r) { SetOffset(KneeR, _kneeRRest, p, y, r); }

        /// <summary>Вертикальное смещение пивота body от rest (bob, приседы, падения). Метры.</summary>
        public void SetBodyDrop(float dropMeters)
        {
            if (Body == null) return;
            Vector3 p = _bodyRestPos;
            p.y -= dropMeters;
            Body.localPosition = p;
        }

        /// <summary>Полный сброс позы к rest (возврат в пул).</summary>
        public void ResetPose()
        {
            SetBody(0f, 0f, 0f); SetHead(0f, 0f, 0f);
            SetShL(0f, 0f, 0f); SetElL(0f, 0f, 0f);
            SetShR(0f, 0f, 0f); SetElR(0f, 0f, 0f);
            SetHipL(0f, 0f, 0f); SetKneeL(0f, 0f, 0f);
            SetHipR(0f, 0f, 0f); SetKneeR(0f, 0f, 0f);
            SetBodyDrop(0f);
        }
    }

    /// <summary>
    /// Каноническая смерть Wright: падение НАЗАД + лёжка (animation-spec.md §7).
    /// Общий код для зомби и помощников: u — прогресс падения 0..1
    /// (ZombieAgent.DeathFallProgress / HelperAgent.DeathFallProgress),
    /// после u=1 поза удерживается как есть до деспавна (лёжка).
    /// </summary>
    public static class DeathPose
    {
        /// <param name="rig">Риг модели.</param>
        /// <param name="u">Прогресс падения 0..1 (ease-in внутри).</param>
        /// <param name="bodyDrop">Полное проседание пивота body к финальной позе, м
        /// (база 0.35; Гигант 0.42; помощник 0.33).</param>
        /// <param name="headLaggedPitch">Запаздывающий pitch головы (считает драйвер, τ≈0.08–0.16).</param>
        public static void ApplyBackwardFall(ProceduralRig rig, float u, float bodyDrop, float headLaggedPitch)
        {
            if (rig == null) return;
            float e = u * u; // ease-in: падение ускоряется
            rig.SetBody(-38f * e, 0f, 0f);                    // корпус запрокидывается назад
            rig.SetBodyDrop(bodyDrop * e);
            float knees = 45f * Mathf.Clamp01(u * 2.2f) * (1f - 0.55f * e); // подгиб → распрямление в падении
            rig.SetKneeL(knees, 0f, 0f);
            rig.SetKneeR(knees * 0.9f, 0f, 0f);
            rig.SetHipL(-18f * e, 0f, 0f);
            rig.SetHipR(-15f * e, 0f, 0f);
            float flail = Mathf.Sin(Mathf.Min(1f, u * 1.15f) * Mathf.PI);   // взлёт рук и безвольное опадание
            rig.SetShL(-55f * flail - 20f * e, 0f, 18f * e);
            rig.SetShR(-55f * flail - 20f * e, 0f, -18f * e);
            rig.SetElL(25f * e, 0f, 0f);
            rig.SetElR(25f * e, 0f, 0f);
            rig.SetHead(headLaggedPitch, 0f, 10f * e);        // голова запрокинута, набок
        }
    }
}
