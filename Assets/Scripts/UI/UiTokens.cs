using UnityEngine;

namespace LastFrontier.UI
{
    /// <summary>
    /// Дизайн-токены интерфейса из ux-spec §0.1. Светлый дизайн: панели #F2F5F7 alpha 0.92,
    /// тёмный текст #23282E. UI НЕ меняет палитру при смене арены (ux-spec П5).
    /// </summary>
    public static class UiTokens
    {
        public static readonly Color PanelMain      = new Color32(0xF2, 0xF5, 0xF7, 235); // #F2F5F7 a0.92
        public static readonly Color PanelSecondary = new Color32(0xE4, 0xEA, 0xEE, 235); // #E4EAEE a0.92
        public static readonly Color TextDark       = new Color32(0x23, 0x28, 0x2E, 255); // #23282E
        public static readonly Color TextSecondary  = new Color32(0x5A, 0x64, 0x6E, 255); // #5A646E
        public static readonly Color Outline        = new Color32(0xB9, 0xC4, 0xCC, 255); // #B9C4CC
        public static readonly Color Gold           = new Color32(0xC9, 0xA4, 0x4A, 255); // #C9A44A акцент действия
        public static readonly Color HpOk           = new Color32(0x3E, 0x9B, 0x4F, 255); // #3E9B4F >50%
        public static readonly Color HpWarn         = new Color32(0xD8, 0xA0, 0x3C, 255); // #D8A03C 25–50%
        public static readonly Color HpCrit         = new Color32(0xC8, 0x40, 0x2E, 255); // #C8402E <25%
        public static readonly Color ReloadAmber    = new Color32(0xE8, 0xA3, 0x3D, 255); // #E8A33D перезарядка
        public static readonly Color HeatMid        = new Color32(0xE0, 0x6A, 0x1F, 255); // #E06A1F перегрев 50–80%
        public static readonly Color HeatMax        = new Color32(0xC8, 0x2E, 0x1E, 255); // #C82E1E перегрев >80%
        public static readonly Color Danger         = new Color32(0xC0, 0x39, 0x2B, 255); // #C0392B опасность
        public static readonly Color Unavailable    = new Color32(0x9A, 0xA4, 0xAC, 140); // #9AA4AC a0.55

        /// <summary>Цвет шкалы перегрева «Иглы» по доле тепла 0..1 (ux-spec §5).</summary>
        public static Color HeatColor(float t)
        {
            if (t < 0.5f) return Color.Lerp(ReloadAmber, HeatMid, t * 2f);
            return Color.Lerp(HeatMid, HeatMax, (t - 0.5f) * 2f);
        }

        /// <summary>Цвет полосы HP по доле 0..1 (ux-spec §2.1, пороги 50%/25%).</summary>
        public static Color HpColor(float t)
        {
            if (t > 0.5f) return HpOk;
            if (t > 0.25f) return HpWarn;
            return HpCrit;
        }
    }

    /// <summary>
    /// Процедурные спрайты UI (кольца, круги, скруглённые прямоугольники) — внешних файлов нет,
    /// всё генерируется один раз и кэшируется, в духе железного правила автономности проекта.
    /// </summary>
    public static class UiSprites
    {
        private static Sprite _ring;
        private static Sprite _disc;
        private static Sprite _rounded;

        /// <summary>Кольцо для Image.fillMethod = Radial360 (кольцо перезарядки, таймер БТС, кулдауны).</summary>
        public static Sprite Ring
        {
            get
            {
                if (_ring != null) return _ring;
                const int size = 128;
                const float outer = 62f, inner = 54f; // толщина кольца ~8px на 128
                var tex = new Texture2D(size, size, TextureFormat.RGBA32, false);
                var center = new Vector2(size / 2f, size / 2f);
                for (int y = 0; y < size; y++)
                for (int x = 0; x < size; x++)
                {
                    float d = Vector2.Distance(new Vector2(x, y), center);
                    tex.SetPixel(x, y, (d <= outer && d >= inner) ? Color.white : Color.clear);
                }
                tex.Apply();
                _ring = Sprite.Create(tex, new Rect(0, 0, size, size), new Vector2(0.5f, 0.5f));
                return _ring;
            }
        }

        /// <summary>Сплошной круг (фоны круглых индикаторов).</summary>
        public static Sprite Disc
        {
            get
            {
                if (_disc != null) return _disc;
                const int size = 128;
                var tex = new Texture2D(size, size, TextureFormat.RGBA32, false);
                var center = new Vector2(size / 2f, size / 2f);
                for (int y = 0; y < size; y++)
                for (int x = 0; x < size; x++)
                    tex.SetPixel(x, y, Vector2.Distance(new Vector2(x, y), center) <= 62f ? Color.white : Color.clear);
                tex.Apply();
                _disc = Sprite.Create(tex, new Rect(0, 0, size, size), new Vector2(0.5f, 0.5f));
                return _disc;
            }
        }

        /// <summary>Скруглённый прямоугольник для 9-slice панелей (радиус по ux-spec: панели 14, кнопки 12).</summary>
        public static Sprite Rounded
        {
            get
            {
                if (_rounded != null) return _rounded;
                const int size = 64, r = 16;
                var tex = new Texture2D(size, size, TextureFormat.RGBA32, false);
                for (int y = 0; y < size; y++)
                for (int x = 0; x < size; x++)
                {
                    int cx = Mathf.Clamp(x, r, size - r), cy = Mathf.Clamp(y, r, size - r);
                    float d = Vector2.Distance(new Vector2(x, y), new Vector2(cx, cy));
                    tex.SetPixel(x, y, d <= r ? Color.white : Color.clear);
                }
                tex.Apply();
                _rounded = Sprite.Create(tex, new Rect(0, 0, size, size), new Vector2(0.5f, 0.5f), 100f,
                    0u, SpriteMeshType.FullRect, new Vector4(r, r, r, r));
                return _rounded;
            }
        }
    }
}
