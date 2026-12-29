using System;
using System.Collections.Generic;
using MelonLoader;
using UnityEngine;
using UnityEngine.InputSystem;
using Il2CppBalancy.Models;
using Il2CppPussyIsland.Popups;
using Il2CppPussyIsland.Services.Characters;

namespace AutoMergePlugin
{
    public partial class AutoMergeMod
    {
        private const float OverlayBaseWidth = 620f;
        private const float CollapsedBaseHeight = 100f;
        private const float HeaderBaseHeight = 132f;
        private const float FooterBaseHeight = 24f;
        private const int MaxCardDisplayInput = 20;
        private const float MinOverlayScale = 0.8f;
        private const float MaxOverlayScale = 2.0f;
        private const int MinUiFontSize = 8;
        private const int MaxUiFontSize = 16;
        private const int MaxOpacityPercent = 99;
        private const float MinUiOpacity = 0.01f;
        private const string DefaultColorBackground = "#121724";
        private const string DefaultColorText = "#FFFFFF";
        private const string DefaultColorToggleOn = "#409E61";
        private const string DefaultColorToggleOff = "#9E5454";
        private const string DefaultColorAccent = "#408CF2";
        private const string LightColorBackground = "#F2F4F8";
        private const string LightColorText = "#161A22";
        private const string LightColorToggleOn = "#2E9E5B";
        private const string LightColorToggleOff = "#C25E5E";
        private const string LightColorAccent = "#2F7FE0";

        private static readonly string[] TabNames = { "Основное", "Ресурсы", "Карточки", "Инвентарь", "Читы", "Внешний вид" };

        private bool overlayCollapsed = false;
        private int activeTab = 0;
        private int cardPage = 0;
        private bool draftDirty = false;
        private string statusText = string.Empty;
        private float statusUntil = 0f;

        private string cardDefaultTargetBuffer = "0";
        private readonly Dictionary<string, string> cardTargetBuffers = new Dictionary<string, string>();

        private string activeInfoKey = null;
        private float infoUntil = 0f;
        private Rect infoAnchorRect = new Rect();
        private Rect activeTooltipRect = new Rect();

        private bool resizingOverlay = false;
        private bool resizeHorizontal = false;
        private bool resizeVertical = false;

        // Hidden settings row, revealed by 5 quick clicks on the version label
        // and visible until the game is restarted (not persisted).
        private bool showEasterEggToggle = false;
        private float lastVersionClickTime = -10f;
        private int versionClickCount = 0;

        private string opacityBuffer = "8";
        private string fontSizeBuffer = "12";
        private string colorBackgroundBuffer = DefaultColorBackground;
        private string colorTextBuffer = DefaultColorText;
        private string colorToggleOnBuffer = DefaultColorToggleOn;
        private string colorToggleOffBuffer = DefaultColorToggleOff;
        private string colorAccentBuffer = DefaultColorAccent;

        private static readonly Color FallbackEnabledToggleColor = new Color(0.25f, 0.62f, 0.38f, 1f);
        private static readonly Color FallbackDisabledToggleColor = new Color(0.62f, 0.33f, 0.33f, 1f);
        private static readonly Color FallbackTextColor = new Color(1f, 1f, 1f, 1f);

        private static readonly Color[] AccentColors =
        {
            new Color(0.25f, 0.55f, 0.95f, 1f),
            new Color(0.22f, 0.78f, 0.45f, 1f),
            new Color(0.62f, 0.36f, 0.95f, 1f),
            new Color(1.00f, 0.58f, 0.18f, 1f),
            new Color(0.92f, 0.25f, 0.30f, 1f),
            new Color(0.15f, 0.78f, 0.82f, 1f)
        };

        private static readonly Color[] WindowBgColors =
        {
            new Color(0.07f, 0.09f, 0.14f, 1f),
            new Color(0.06f, 0.12f, 0.09f, 1f),
            new Color(0.10f, 0.07f, 0.16f, 1f),
            new Color(0.14f, 0.09f, 0.05f, 1f),
            new Color(0.14f, 0.06f, 0.07f, 1f),
            new Color(0.05f, 0.12f, 0.13f, 1f)
        };

        private GUIStyle uiButtonStyle;
        private GUIStyle uiTinyButtonStyle;
        private GUIStyle uiTabButtonStyle;
        private GUIStyle uiInfoButtonStyle;
        private GUIStyle uiLabelStyle;
        private GUIStyle uiSmallStyle;
        private GUIStyle uiSmallWrapStyle;
        private GUIStyle uiTitleStyle;
        private GUIStyle uiTextFieldStyle;
        private GUIStyle uiTextFieldErrorStyle;
        private GUIStyle uiTooltipTextStyle;
        private GUIStyle uiTabActiveStyle;
        private GUIStyle uiRainbowButtonStyle;
        private GUIStyle uiSliderStyle;
        private GUIStyle uiSliderThumbStyle;
        private float uiStylesScale = -1f;
        private int uiStylesFontSize = -1;
        private string uiStylesTextHex = string.Empty;
        private string uiStylesBgHex = string.Empty;
        private string uiStylesAccentHex = string.Empty;

        private Texture2D flatWhiteTexture;
        private Texture2D rainbowGradientTexture;
        private readonly Dictionary<string, Texture2D> borderedTextureCache = new Dictionary<string, Texture2D>();

        private static int HexDigitValue(char c)
        {
            if (c >= '0' && c <= '9')
                return c - '0';
            if (c >= 'a' && c <= 'f')
                return c - 'a' + 10;
            if (c >= 'A' && c <= 'F')
                return c - 'A' + 10;
            return -1;
        }

        private static bool TryParseHexColor(string text, out Color color)
        {
            color = Color.white;
            if (string.IsNullOrEmpty(text))
                return false;
            string s = text.Trim();
            if (s.Length != 7 || s[0] != '#')
                return false;

            int r = HexPart(s, 1);
            int g = HexPart(s, 3);
            int b = HexPart(s, 5);
            if (r < 0 || g < 0 || b < 0)
                return false;

            color = new Color(r / 255f, g / 255f, b / 255f, 1f);
            return true;
        }

        private static int HexPart(string s, int start)
        {
            int hi = HexDigitValue(s[start]);
            int lo = HexDigitValue(s[start + 1]);
            if (hi < 0 || lo < 0)
                return -1;
            return hi * 16 + lo;
        }

        private static string ColorToHex(Color c)
        {
            int r = Mathf.Clamp(Mathf.RoundToInt(c.r * 255f), 0, 255);
            int g = Mathf.Clamp(Mathf.RoundToInt(c.g * 255f), 0, 255);
            int b = Mathf.Clamp(Mathf.RoundToInt(c.b * 255f), 0, 255);
            return "#" + r.ToString("X2") + g.ToString("X2") + b.ToString("X2");
        }

        private static string NormalizeHexColor(string text, string fallback)
        {
            Color c;
            if (TryParseHexColor(text, out c))
                return ColorToHex(c);
            return fallback;
        }

        private static bool TryParseIntRange(string text, int min, int max, out int value)
        {
            value = 0;
            if (string.IsNullOrEmpty(text))
                return false;
            if (!int.TryParse(text.Trim(), out value))
                return false;
            return value >= min && value <= max;
        }

        private float GetOverlayScale()
        {
            if (draftSettings == null)
                return 1f;
            float s = draftSettings.uiScale;
            if (float.IsNaN(s) || float.IsInfinity(s))
                s = 1f;
            return Mathf.Clamp(s, MinOverlayScale, MaxOverlayScale);
        }

        private int GetUiFontSize()
        {
            if (draftSettings == null)
                return 12;
            return Mathf.Clamp(draftSettings.uiFontSize, MinUiFontSize, MaxUiFontSize);
        }

        // uiOpacity stores alpha (1.0 = opaque, 0.01 = almost transparent).
        // The UI exposes intuitive transparency percent: 0% opaque .. 99% transparent.
        private int GetOpacityPercent()
        {
            if (draftSettings == null)
                return 8;
            float alpha = Mathf.Clamp(draftSettings.uiOpacity, MinUiOpacity, 1f);
            return Mathf.Clamp(Mathf.RoundToInt((1f - alpha) * 100f), 0, MaxOpacityPercent);
        }

        private float GetOpacityAlpha()
        {
            if (draftSettings == null)
                return 0.92f;
            float alpha = draftSettings.uiOpacity;
            if (float.IsNaN(alpha) || float.IsInfinity(alpha))
                alpha = 0.92f;
            return Mathf.Clamp(alpha, MinUiOpacity, 1f);
        }

        private float OpacityPercentToAlpha(int percent)
        {
            percent = Mathf.Clamp(percent, 0, MaxOpacityPercent);
            return Mathf.Clamp((100 - percent) / 100f, MinUiOpacity, 1f);
        }

        private Color GetDefaultButtonColor()
        {
            Color bg = GetWindowBgColor();
            bg.a = 1f;
            return bg;
        }

        private Color GetDimmedButtonColor()
        {
            Color c = GetDisabledToggleColor();
            c.a = 0.45f;
            return c;
        }

        private Color UiBaseColor()
        {
            return new Color(1f, 1f, 1f, GetOpacityAlpha());
        }

        private Color WithOverlayOpacity(Color c, float extraAlpha = 1f)
        {
            return new Color(c.r, c.g, c.b, c.a * extraAlpha * GetOpacityAlpha());
        }

        private bool IsLightThemeActive()
        {
            if (draftSettings == null)
                return false;
            return string.Equals(NormalizeHexColor(draftSettings.colorBackground, DefaultColorBackground), LightColorBackground, StringComparison.OrdinalIgnoreCase) &&
                string.Equals(NormalizeHexColor(draftSettings.colorText, DefaultColorText), LightColorText, StringComparison.OrdinalIgnoreCase) &&
                string.Equals(NormalizeHexColor(draftSettings.colorToggleOn, DefaultColorToggleOn), LightColorToggleOn, StringComparison.OrdinalIgnoreCase) &&
                string.Equals(NormalizeHexColor(draftSettings.colorToggleOff, DefaultColorToggleOff), LightColorToggleOff, StringComparison.OrdinalIgnoreCase) &&
                string.Equals(NormalizeHexColor(draftSettings.colorAccent, DefaultColorAccent), LightColorAccent, StringComparison.OrdinalIgnoreCase);
        }

        private void ToggleTheme()
        {
            if (draftSettings == null)
                return;

            bool toLight = !IsLightThemeActive();
            if (toLight)
            {
                draftSettings.colorBackground = LightColorBackground;
                draftSettings.colorText = LightColorText;
                draftSettings.colorToggleOn = LightColorToggleOn;
                draftSettings.colorToggleOff = LightColorToggleOff;
                draftSettings.colorAccent = LightColorAccent;
            }
            else
            {
                draftSettings.colorBackground = DefaultColorBackground;
                draftSettings.colorText = DefaultColorText;
                draftSettings.colorToggleOn = DefaultColorToggleOn;
                draftSettings.colorToggleOff = DefaultColorToggleOff;
                draftSettings.colorAccent = DefaultColorAccent;
            }
            draftSettings.accentPreset = 0;
            SyncAppearanceBuffersFromDraft();
            ApplyDraftFromUi();
            RebuildUiStyles(GetOverlayScale());
            SetStatus(toLight ? "Тема: светлая" : "Тема: тёмная");
        }

        private void EnsureFlatTexture()
        {
            if (flatWhiteTexture != null)
                return;
            flatWhiteTexture = new Texture2D(1, 1, TextureFormat.RGBA32, false);
            flatWhiteTexture.SetPixel(0, 0, Color.white);
            flatWhiteTexture.Apply();
            flatWhiteTexture.wrapMode = TextureWrapMode.Clamp;
            flatWhiteTexture.filterMode = FilterMode.Point;
            flatWhiteTexture.hideFlags = HideFlags.HideAndDontSave;
        }

        // Static horizontal rainbow gradient (pastel saturation keeps dark text readable).
        private void EnsureRainbowGradientTexture()
        {
            if (rainbowGradientTexture != null)
                return;
            const int width = 256;
            rainbowGradientTexture = new Texture2D(width, 1, TextureFormat.RGBA32, false);
            Color[] pixels = new Color[width];
            for (int i = 0; i < width; i++)
            {
                float hue = (float)i / (float)(width - 1);
                Color c = Color.HSVToRGB(hue, 0.55f, 1f);
                c.a = 1f;
                pixels[i] = c;
            }
            rainbowGradientTexture.SetPixels(pixels);
            rainbowGradientTexture.Apply();
            rainbowGradientTexture.wrapMode = TextureWrapMode.Clamp;
            rainbowGradientTexture.filterMode = FilterMode.Bilinear;
            rainbowGradientTexture.hideFlags = HideFlags.HideAndDontSave;
        }

        private void DrawRainbowGradientRect(Rect rect)
        {
            if (rect.width <= 0f || rect.height <= 0f)
                return;
            EnsureRainbowGradientTexture();
            Color prev = GUI.color;
            GUI.color = new Color(1f, 1f, 1f, GetOpacityAlpha());
            GUI.DrawTexture(rect, rainbowGradientTexture, ScaleMode.StretchToFill, true);
            GUI.color = prev;
        }

        // 3x3 texture: 1px black border + solid inner fill, stretched with
        // GUIStyle.border = (1,1,1,1) so the border stays exactly 1px.
        private Texture2D GetBorderedTexture(Color color)
        {
            string key = ColorToHex(color);
            Texture2D tex;
            if (borderedTextureCache.TryGetValue(key, out tex) && tex != null)
                return tex;
            tex = new Texture2D(3, 3, TextureFormat.RGBA32, false);
            Color fill = new Color(color.r, color.g, color.b, 1f);
            Color[] pixels = new Color[9];
            for (int i = 0; i < pixels.Length; i++)
                pixels[i] = fill;
            pixels[0] = Color.black;
            pixels[1] = Color.black;
            pixels[2] = Color.black;
            pixels[3] = Color.black;
            pixels[5] = Color.black;
            pixels[6] = Color.black;
            pixels[7] = Color.black;
            pixels[8] = Color.black;
            tex.SetPixels(pixels);
            tex.Apply();
            tex.wrapMode = TextureWrapMode.Clamp;
            tex.filterMode = FilterMode.Point;
            tex.hideFlags = HideFlags.HideAndDontSave;
            borderedTextureCache[key] = tex;
            return tex;
        }

        private void DrawFlatRect(Rect rect, Color color)
        {
            if (rect.width <= 0f || rect.height <= 0f)
                return;
            EnsureFlatTexture();
            Color prev = GUI.color;
            Color faded = new Color(color.r, color.g, color.b, color.a * GetOpacityAlpha());
            GUI.color = faded;
            GUI.DrawTexture(rect, flatWhiteTexture, ScaleMode.StretchToFill, true);
            GUI.color = prev;
        }

        private void DrawFlatBorder(Rect rect, Color color)
        {
            if (rect.width <= 0f || rect.height <= 0f)
                return;
            float th = 1f;
            float hh = Mathf.Min(th, rect.height);
            float vw = Mathf.Min(th, rect.width);
            DrawFlatRect(new Rect(rect.x, rect.y, rect.width, hh), color);
            DrawFlatRect(new Rect(rect.x, rect.yMax - hh, rect.width, hh), color);
            DrawFlatRect(new Rect(rect.x, rect.y, vw, rect.height), color);
            DrawFlatRect(new Rect(rect.xMax - vw, rect.y, vw, rect.height), color);
        }

        private int FindFitFontSize(GUIStyle style, string text, float rectWidth, float rectHeight, bool wrap)
        {
            if (style == null)
                return 12;
            int baseSize = style.fontSize;
            if (string.IsNullOrEmpty(text) || baseSize <= 1)
                return baseSize;

            int minSize = Mathf.Max(6, Mathf.RoundToInt(6f * GetOverlayScale()));
            if (minSize > baseSize)
                minSize = baseSize;

            float padX = style.padding != null ? style.padding.left + style.padding.right : 0f;
            float padY = style.padding != null ? style.padding.top + style.padding.bottom : 0f;
            float innerMargin = Mathf.Max(2f, 2f * GetOverlayScale());
            float maxW = Mathf.Max(1f, rectWidth - padX - innerMargin);
            float maxH = Mathf.Max(1f, rectHeight - padY);
            GUIContent content = new GUIContent(text);
            int size = baseSize;
            try
            {
                while (size > minSize)
                {
                    style.fontSize = size;
                    if (wrap)
                    {
                        float h = style.CalcHeight(content, Mathf.Max(1f, rectWidth - padX - innerMargin));
                        if (h <= maxH + 0.5f)
                            break;
                    }
                    else
                    {
                        Vector2 sz = style.CalcSize(content);
                        if (sz.x <= maxW && sz.y <= maxH + 0.5f)
                            break;
                    }
                    size--;
                }
            }
            finally
            {
                style.fontSize = baseSize;
            }
            return size;
        }

        private void DrawFittedLabel(Rect rect, string text, GUIStyle style)
        {
            if (style == null)
            {
                GUI.Label(rect, text ?? string.Empty);
                return;
            }
            string s = text ?? string.Empty;
            int baseSize = style.fontSize;
            int fit = FindFitFontSize(style, s, rect.width, rect.height, style.wordWrap);
            if (fit != baseSize)
                style.fontSize = fit;
            Color prevColor = GUI.color;
            GUI.color = new Color(prevColor.r, prevColor.g, prevColor.b, prevColor.a * GetOpacityAlpha());
            try
            {
                GUI.Label(rect, s, style);
            }
            finally
            {
                GUI.color = prevColor;
                if (fit != baseSize)
                    style.fontSize = baseSize;
            }
        }

        private bool DrawFlatButton(Rect rect, string text, GUIStyle style)
        {
            int baseSize = style != null ? style.fontSize : 0;
            int fit = style != null ? FindFitFontSize(style, text, rect.width, rect.height, false) : baseSize;
            if (style != null && fit != baseSize)
                style.fontSize = fit;

            Color fill = GUI.backgroundColor;
            if (fill.r >= 0.999f && fill.g >= 0.999f && fill.b >= 0.999f && fill.a >= 0.999f)
                fill = GetDefaultButtonColor();

            DrawFlatRect(rect, fill);
            DrawFlatBorder(rect, Color.black);

            Color prevColor = GUI.color;
            GUI.color = UiBaseColor();
            bool clicked;
            try
            {
                clicked = GUI.Button(rect, text, style);
            }
            finally
            {
                GUI.color = prevColor;
                if (style != null && fit != baseSize)
                    style.fontSize = baseSize;
            }
            return clicked;
        }

        private bool DrawRainbowButton(Rect rect, string text, GUIStyle style)
        {
            int baseSize = style != null ? style.fontSize : 0;
            int fit = style != null ? FindFitFontSize(style, text, rect.width, rect.height, false) : baseSize;
            if (style != null && fit != baseSize)
                style.fontSize = fit;

            DrawRainbowGradientRect(rect);
            DrawFlatBorder(rect, Color.black);

            Color prevColor = GUI.color;
            GUI.color = UiBaseColor();
            bool clicked;
            try
            {
                clicked = GUI.Button(rect, text, style);
            }
            finally
            {
                GUI.color = prevColor;
                if (style != null && fit != baseSize)
                    style.fontSize = baseSize;
            }
            return clicked;
        }

        private string DrawFlatTextField(Rect rect, string text, int maxLength, GUIStyle style)
        {
            bool error = style == uiTextFieldErrorStyle;
            Color fill = error ? new Color(0.75f, 0.22f, 0.22f, 1f) : GetWindowBgColor();
            DrawFlatRect(rect, fill);
            DrawFlatBorder(rect, Color.black);

            Color prevColor = GUI.color;
            GUI.color = UiBaseColor();
            try
            {
                return GUI.TextField(rect, text, maxLength, style);
            }
            finally
            {
                GUI.color = prevColor;
            }
        }

        private float DrawFlatSlider(Rect rect, float value, float min, float max)
        {
            Color prevColor = GUI.color;
            GUI.color = UiBaseColor();
            try
            {
                return GUI.HorizontalSlider(rect, value, min, max, uiSliderStyle, uiSliderThumbStyle);
            }
            finally
            {
                GUI.color = prevColor;
            }
        }

        private float Px(float value)
        {
            return value * GetOverlayScale();
        }

        private static Color ParseHexOrFallback(string hex, Color fallback)
        {
            Color c;
            if (TryParseHexColor(hex, out c))
                return new Color(c.r, c.g, c.b, 1f);
            return fallback;
        }

        private Color GetAccentColor()
        {
            int idx = draftSettings != null ? draftSettings.accentPreset : 0;
            if (idx < 0 || idx >= AccentColors.Length)
                idx = 0;
            string hex = draftSettings != null ? draftSettings.colorAccent : null;
            return ParseHexOrFallback(hex, AccentColors[idx]);
        }

        private Color GetWindowBgColor()
        {
            int idx = draftSettings != null ? draftSettings.accentPreset : 0;
            if (idx < 0 || idx >= WindowBgColors.Length)
                idx = 0;
            string hex = draftSettings != null ? draftSettings.colorBackground : null;
            return ParseHexOrFallback(hex, WindowBgColors[idx]);
        }

        private Color GetTextColor()
        {
            string hex = draftSettings != null ? draftSettings.colorText : null;
            return ParseHexOrFallback(hex, FallbackTextColor);
        }

        private Color GetEnabledToggleColor()
        {
            string hex = draftSettings != null ? draftSettings.colorToggleOn : null;
            return ParseHexOrFallback(hex, FallbackEnabledToggleColor);
        }

        private Color GetDisabledToggleColor()
        {
            string hex = draftSettings != null ? draftSettings.colorToggleOff : null;
            return ParseHexOrFallback(hex, FallbackDisabledToggleColor);
        }

        private Color GetKeepOnColor()
        {
            return GetEnabledToggleColor();
        }

        private void SyncAppearanceBuffersFromDraft()
        {
            if (draftSettings == null)
                return;
            draftSettings.uiOpacity = Mathf.Clamp(draftSettings.uiOpacity, MinUiOpacity, 1f);
            draftSettings.uiFontSize = Mathf.Clamp(draftSettings.uiFontSize, MinUiFontSize, MaxUiFontSize);
            draftSettings.colorBackground = NormalizeHexColor(draftSettings.colorBackground, DefaultColorBackground);
            draftSettings.colorText = NormalizeHexColor(draftSettings.colorText, DefaultColorText);
            draftSettings.colorToggleOn = NormalizeHexColor(draftSettings.colorToggleOn, DefaultColorToggleOn);
            draftSettings.colorToggleOff = NormalizeHexColor(draftSettings.colorToggleOff, DefaultColorToggleOff);
            draftSettings.colorAccent = NormalizeHexColor(draftSettings.colorAccent, DefaultColorAccent);

            opacityBuffer = GetOpacityPercent().ToString();
            fontSizeBuffer = GetUiFontSize().ToString();
            colorBackgroundBuffer = draftSettings.colorBackground;
            colorTextBuffer = draftSettings.colorText;
            colorToggleOnBuffer = draftSettings.colorToggleOn;
            colorToggleOffBuffer = draftSettings.colorToggleOff;
            colorAccentBuffer = draftSettings.colorAccent;
        }

        private void SetStatus(string text)
        {
            statusText = text ?? string.Empty;
            statusUntil = Time.unscaledTime + 5f;
        }

        private void RebuildInputBuffers()
        {
            RebuildResourceBuffers();
            RebuildCardInputBuffers();
            SyncAppearanceBuffersFromDraft();
        }

        private void CommitInputBuffers()
        {
            CommitResourceBuffers();
            CommitCardInputBuffers();
        }

        private void RebuildCardInputBuffers()
        {
            cardDefaultTargetBuffer = Math.Max(0, Math.Min(MaxCardDisplayInput, draftSettings.cardTargetDefault)).ToString();
            cardTargetBuffers.Clear();
            if (draftSettings.cardTargets != null)
            {
                foreach (KeyValuePair<string, int> pair in draftSettings.cardTargets)
                {
                    if (!string.IsNullOrEmpty(pair.Key))
                        cardTargetBuffers[pair.Key] = pair.Value.ToString();
                }
            }
        }

        private void CommitCardInputBuffers()
        {
            int value;
            if (TryParseNonNegativeInt(cardDefaultTargetBuffer, out value))
            {
                if (value > MaxCardDisplayInput)
                    value = MaxCardDisplayInput;
                draftSettings.cardTargetDefault = value;
            }
            cardDefaultTargetBuffer = Math.Max(0, Math.Min(MaxCardDisplayInput, draftSettings.cardTargetDefault)).ToString();
        }

        private float GetTabContentHeight(int tab)
        {
            switch (tab)
            {
                case 0: return showEasterEggToggle ? 396f : 370f; // 12 toggles + speed row (+ hidden Easter egg row)
                case 1: return 276f; // note + master toggle + 2 columns x 8 rows
                case 2: return 336f; // toggle + mode + target + paging + 8 rows
                case 3: return 236f; // 3 toggles + info rows
                case 4: return 152f; // cheat toggles + labels
                case 5: return 300f; // appearance: opacity, font, size hint, 5 HEX colors, reset
                default: return 200f;
            }
        }

        private float GetOverlayHeight()
        {
            float u = GetOverlayScale();
            if (overlayCollapsed)
                return Mathf.Round(CollapsedBaseHeight * u);
            return Mathf.Round((HeaderBaseHeight + GetTabContentHeight(activeTab) + FooterBaseHeight) * u);
        }

        private void UpdateOverlaySize()
        {
            float u = GetOverlayScale();
            overlayRect.width = Mathf.Round(OverlayBaseWidth * u);
            overlayRect.height = GetOverlayHeight();
            if (Screen.width > 0 && Screen.height > 0)
            {
                overlayRect.x = Mathf.Clamp(overlayRect.x, 0f, Mathf.Max(0f, Screen.width - overlayRect.width));
                overlayRect.y = Mathf.Clamp(overlayRect.y, 0f, Mathf.Max(0f, Screen.height - overlayRect.height));
            }
        }

        private void RebuildUiStyles(float u)
        {
            EnsureFlatTexture();
            uiStylesScale = u;
            int baseFontSetting = GetUiFontSize();
            uiStylesFontSize = baseFontSetting;
            Color textColor = GetTextColor();
            Color accent = GetAccentColor();
            Color bg = GetWindowBgColor();
            uiStylesTextHex = NormalizeHexColor(draftSettings != null ? draftSettings.colorText : null, DefaultColorText);
            uiStylesBgHex = NormalizeHexColor(draftSettings != null ? draftSettings.colorBackground : null, DefaultColorBackground);
            uiStylesAccentHex = NormalizeHexColor(draftSettings != null ? draftSettings.colorAccent : null, DefaultColorAccent);

            // All font sizes scale proportionally with both base fontSize and uiScale.
            int baseFont = Mathf.Max(1, Mathf.RoundToInt(baseFontSetting * u));
            int smallFont = Mathf.Max(1, Mathf.RoundToInt(baseFontSetting * 0.84f * u));
            int tinyFont = Mathf.Max(1, Mathf.RoundToInt(baseFontSetting * 0.76f * u));
            int tabFont = smallFont;
            int infoFont = Mathf.Max(1, Mathf.RoundToInt(baseFontSetting * 0.92f * u));
            int titleFont = Mathf.Max(1, Mathf.RoundToInt((baseFontSetting + 3f) * u));

            uiButtonStyle = CreateFlatControlStyle(baseFont, textColor, new RectOffset(4, 4, 2, 2));
            uiRainbowButtonStyle = CreateFlatControlStyle(baseFont, Color.black, new RectOffset(4, 4, 2, 2));
            uiTinyButtonStyle = CreateFlatControlStyle(tinyFont, textColor, new RectOffset(2, 2, 1, 1));
            uiTabButtonStyle = CreateFlatControlStyle(tabFont, textColor, new RectOffset(1, 1, 1, 1));
            uiTabActiveStyle = CreateFlatControlStyle(tabFont, textColor, new RectOffset(1, 1, 1, 1));
            uiTabActiveStyle.fontStyle = FontStyle.Bold;
            uiInfoButtonStyle = CreateFlatControlStyle(infoFont, textColor, new RectOffset(0, 0, 0, 0));

            uiLabelStyle = CreateFlatLabelStyle(baseFont, textColor, false);
            uiLabelStyle.padding = new RectOffset(2, 2, 0, 0);

            uiSmallStyle = CreateFlatLabelStyle(smallFont, textColor, false);
            uiSmallStyle.padding = new RectOffset(2, 2, 0, 0);

            uiSmallWrapStyle = CreateFlatLabelStyle(smallFont, textColor, true);
            uiSmallWrapStyle.alignment = TextAnchor.UpperLeft;

            uiTitleStyle = CreateFlatLabelStyle(titleFont, textColor, false);
            uiTitleStyle.fontStyle = FontStyle.Bold;
            uiTitleStyle.padding = new RectOffset(0, 0, 0, 0);

            uiTextFieldStyle = CreateFlatTextFieldStyle(smallFont, textColor);
            uiTextFieldErrorStyle = CreateFlatTextFieldStyle(smallFont, textColor);

            uiTooltipTextStyle = CreateFlatLabelStyle(infoFont, textColor, true);
            uiTooltipTextStyle.alignment = TextAnchor.UpperLeft;
            uiTooltipTextStyle.padding = new RectOffset(0, 0, 0, 0);

            // Flat slider: bordered 1px black track and thumb.
            Texture2D trackTex = GetBorderedTexture(GetDefaultButtonColor());
            Texture2D thumbTex = GetBorderedTexture(accent);
            uiSliderStyle = new GUIStyle();
            uiSliderStyle.font = GUI.skin != null ? GUI.skin.font : null;
            uiSliderStyle.border = new RectOffset(1, 1, 1, 1);
            uiSliderStyle.margin = new RectOffset(0, 0, 0, 0);
            uiSliderStyle.padding = new RectOffset(0, 0, 0, 0);
            uiSliderStyle.fixedHeight = Mathf.Max(6f, 6f * u);
            uiSliderStyle.normal.background = trackTex;
            uiSliderStyle.hover.background = trackTex;
            uiSliderStyle.active.background = trackTex;
            uiSliderStyle.focused.background = trackTex;

            uiSliderThumbStyle = new GUIStyle();
            uiSliderThumbStyle.font = GUI.skin != null ? GUI.skin.font : null;
            uiSliderThumbStyle.border = new RectOffset(1, 1, 1, 1);
            uiSliderThumbStyle.margin = new RectOffset(0, 0, 0, 0);
            uiSliderThumbStyle.padding = new RectOffset(0, 0, 0, 0);
            uiSliderThumbStyle.fixedWidth = Mathf.Max(10f, 10f * u);
            uiSliderThumbStyle.fixedHeight = Mathf.Max(14f, 14f * u);
            uiSliderThumbStyle.normal.background = thumbTex;
            uiSliderThumbStyle.hover.background = thumbTex;
            uiSliderThumbStyle.active.background = thumbTex;
            uiSliderThumbStyle.focused.background = thumbTex;
        }

        private GUIStyle CreateFlatControlStyle(int fontSize, Color textColor, RectOffset padding)
        {
            GUIStyle style = new GUIStyle();
            style.font = GUI.skin != null ? GUI.skin.font : null;
            style.fontSize = fontSize;
            style.fontStyle = FontStyle.Normal;
            style.wordWrap = false;
            style.richText = false;
            style.alignment = TextAnchor.MiddleCenter;
            style.padding = padding;
            style.margin = new RectOffset(0, 0, 0, 0);
            style.border = new RectOffset(0, 0, 0, 0);
            style.clipping = TextClipping.Clip;
            style.normal.background = null;
            style.hover.background = null;
            style.active.background = null;
            style.focused.background = null;
            ApplyStyleTextColor(style, textColor);
            return style;
        }

        private GUIStyle CreateFlatTextFieldStyle(int fontSize, Color textColor)
        {
            GUIStyle style = new GUIStyle();
            style.font = GUI.skin != null ? GUI.skin.font : null;
            style.fontSize = fontSize;
            style.fontStyle = FontStyle.Normal;
            style.wordWrap = false;
            style.richText = false;
            style.alignment = TextAnchor.MiddleLeft;
            style.padding = new RectOffset(4, 4, 1, 1);
            style.margin = new RectOffset(0, 0, 0, 0);
            style.border = new RectOffset(0, 0, 0, 0);
            style.clipping = TextClipping.Clip;
            style.normal.background = null;
            style.hover.background = null;
            style.active.background = null;
            style.focused.background = null;
            ApplyStyleTextColor(style, textColor);
            return style;
        }

        private GUIStyle CreateFlatLabelStyle(int fontSize, Color textColor, bool wordWrap)
        {
            GUIStyle style = new GUIStyle();
            style.font = GUI.skin != null ? GUI.skin.font : null;
            style.fontSize = fontSize;
            style.fontStyle = FontStyle.Normal;
            style.wordWrap = wordWrap;
            style.richText = false;
            style.alignment = wordWrap ? TextAnchor.UpperLeft : TextAnchor.MiddleLeft;
            style.padding = new RectOffset(0, 0, 0, 0);
            style.margin = new RectOffset(0, 0, 0, 0);
            style.border = new RectOffset(0, 0, 0, 0);
            style.normal.textColor = textColor;
            return style;
        }

        private static void ApplyStyleTextColor(GUIStyle style, Color color)
        {
            if (style == null)
                return;
            style.normal.textColor = color;
            style.hover.textColor = color;
            style.active.textColor = color;
            style.focused.textColor = color;
            style.onNormal.textColor = color;
            style.onHover.textColor = color;
            style.onActive.textColor = color;
            style.onFocused.textColor = color;
        }

        private string GetInfoText(string key)
        {
            if (string.IsNullOrEmpty(key))
                return string.Empty;

            if (key.StartsWith("res:", StringComparison.Ordinal))
            {
                string resKey = key.Substring(4);
                for (int i = 0; i < ResourceDefs.Length; i++)
                {
                    ResourceDef def = ResourceDefs[i];
                    if (def.Key == resKey)
                        return def.Label + " — лимит через мод " + def.Cap + ". «Выдать» начисляет указанное количество (если не превышен лимит). «Держ» включает автоматическое поддержание этого ресурса на заданном уровне.";
                }
                return "Ресурс: лимит и поддержание значения.";
            }

            switch (key)
            {
                case "save":
                    return "Сохраняет настройки в UltimatePIMOD.settings.json и сразу применяет их в игре.";
                case "autoApply":
                    return "Если включено, любые изменения сразу применяются и сохраняются. Если выключено — меняйте настройки и нажимайте «Сохранить настройки».";
                case "autoMerge":
                    return "Автоматически объединяет одинаковые предметы на доске, когда есть свободные клетки и нет активных перетаскиваний.";
                case "autoCollect":
                    return "Автоматически собирает накопленные ресурсы с генераторов на доске.";
                case "autoBubble":
                    return "Разблокирует пузырьки на доске за кристаллы, если хватает баланса.";
                case "autoOpenChests":
                    return "Открывает сундуки на доске тапами до опустошения; не тратит заряды, если доска заполнена.";
                case "autoClaim":
                    return "Нажимает кнопки «Забрать» у наград и ящиков. Не трогает кнопки внутри панели квестов — для них есть отдельный автосбор квестов.";
                case "instantReveal":
                    return "Ускоряет показ наград, сундуков и анимации завершения/прокачки зданий: кратковременно повышает скорость игры и сокращает задержки.";
                case "autoSkipDialogs":
                    return "Автоматически пролистывает сюжетные диалоги и попапы, выбирает правильные ответы.";
                case "questProtection":
                    return "Защищает предметы, которые нужны активным квестам: мод не продаёт и не тратит их.";
                case "autoClaimQuests":
                    return "Автоматически забирает выполненные квесты (кнопка в панели квестов, включая UpgradeCards) — это отдельная функция, не Auto-Claim.";
                case "autoUpgradeBuildings":
                    return "Автоматически улучшает здания на карте, когда выполнены требования и хватает ресурсов. Не допускает ухода валют в минус.";
                case "autoCloseOffers":
                    return "Автоматически закрывает всплывающие окна с платными предложениями (офферы, стартовые паки, колесо и т.п.), которые блокируют игру. Если клики блокирует зависшая блокировка UI — снимает её принудительно.";
                case "enableEasterEggs":
                    return "Скрытая пасхалка: после 10 секунд бездействия в окнах свиданий, галереи и событий поверх игры появляется картинка. Закрывается кликом по ней; повторно — не раньше чем через 60 секунд с последнего закрытия и только в другом или переоткрытом окне.";
                case "disableAnimations":
                    return "Экспериментально: принудительно завершает анимации перемещения предметов (DOTween) и сокращает эффекты, чтобы действия срабатывали быстрее.";
                case "speedPreset":
                    return "Скорость действий мода: 2x, 3x или Макс. «Макс» использует индивидуальные минимальные безопасные задержки для каждой операции.";
                case "autoResources":
                    return "Автоматически поддерживает выбранные ресурсы на заданном уровне (строки с «Держ: ON»).";
                case "resLimits":
                    return "Лимиты мода: доллары — 1 000 000 (больше можно получить только квестами), остальные валюты — 100 000, базовые ресурсы — 10 (выше только слиянием).";
                case "cardAuto":
                    return "Автоматически прокачивает карточки до целевого уровня выбранным режимом.";
                case "cardMode1":
                    return "Режим 1: докупает недостающие копии и вызывает игровое Upgrade(), расходуя монеты и копии по правилам игры.";
                case "cardMode2":
                    return "Режим 2: мгновенно устанавливает уровень карточки и синхронизирует копии. Целевой уровень абсолютный и ограничен максимумом (20).";
                case "cardTarget":
                    return "Общий целевой уровень для всех карточек (1–20, 0 — не трогать). Абсолютный: выше максимума не поднимается.";
                case "cardList":
                    return "Индивидуальные цели по карточкам. Пустое поле или 0 — использовать общий уровень; «×» сбрасывает индивидуальную цель.";
                case "invAuto":
                    return "Автоматически вытаскивает из инвентаря нужные квестам предметы и генераторы; при заполненной доске убирает наименее нужное.";
                case "invSell":
                    return "Продаёт ненужные по квестам предметы из инвентаря. Исключение: предметы, для которых ещё нет существующего генератора, не продаются.";
                case "invExpand":
                    return "Покупает дополнительные слоты общего инвентаря за кристаллы, только когда инвентарь полностью заполнен.";
                case "freePurchases":
                    return "Бесплатные покупки в магазине: покупка подтверждается без списания средств.";
                case "appColors":
                    return "Цвета элементов окна в формате #RRGGBB: фон (окно, кнопки, неактивные вкладки, поля ввода), текст, тумблеры ON/OFF и акцент (активная вкладка, активные кнопки, маркер ресайза). Кнопка «Тема» в шапке переключает светлую и тёмную палитры. Неверный формат не применяется.";
                case "appOpacity":
                    return "Единая прозрачность всего интерфейса (0–99%): 0% — полностью непрозрачный (alpha 1.0), 99% — почти прозрачный (alpha 0.01). Применяется к фону окна, кнопкам, вкладкам, полям ввода, слайдерам, обводкам и тексту. Слайдер и поле ввода синхронизированы.";
                case "appScale":
                    return "Размер окна и всех элементов (80–200%). Тяните правый или нижний край либо правый нижний угол окна мышью; меньше 80% окно не станет.";
                case "appFont":
                    return "Базовый размер текста в стилях окна (8–16). Шрифт пропорционально масштабируется вместе с размером окна. Слайдер и поле ввода синхронизированы.";
                default:
                    return "Краткая справка по пункту.";
            }
        }

        private void DrawInfoButton(Rect rect, string key)
        {
            bool active = activeInfoKey == key && Time.unscaledTime < infoUntil;
            Color accent = GetAccentColor();
            GUI.backgroundColor = active ? new Color(accent.r, accent.g, accent.b, 1f) : new Color(accent.r * 0.8f, accent.g * 0.8f, accent.b * 0.8f, 0.95f);
            GUI.color = Color.white;
            bool clicked = DrawFlatButton(rect, "ⓘ", uiInfoButtonStyle);
            GUI.backgroundColor = Color.white;
            if (clicked)
            {
                if (active)
                {
                    activeInfoKey = null;
                    infoUntil = 0f;
                }
                else
                {
                    activeInfoKey = key;
                    infoUntil = Time.unscaledTime + 12f;
                    infoAnchorRect = rect;
                }
            }
        }

        private bool DrawToggleButton(Rect rect, string label, bool value, GUIStyle style = null)
        {
            GUI.backgroundColor = value ? GetEnabledToggleColor() : GetDisabledToggleColor();
            bool clicked = DrawFlatButton(rect, label + ": " + (value ? "ON" : "OFF"), style ?? uiButtonStyle);
            GUI.backgroundColor = Color.white;
            return clicked;
        }

        private bool DrawToggleRow(float x, float y, float width, float rowH, string label, bool value, string infoKey)
        {
            float infoW = Px(22f);
            float gap = Px(4f);
            Rect btnRect = new Rect(x, y, width - infoW - gap, rowH);
            Rect infoRect = new Rect(x + width - infoW, y, infoW, rowH);
            bool clicked = DrawToggleButton(btnRect, label, value);
            DrawInfoButton(infoRect, infoKey);
            return clicked;
        }

        private bool DrawRainbowToggleRow(float x, float y, float width, float rowH, string label, bool value, string infoKey)
        {
            float infoW = Px(22f);
            float gap = Px(4f);
            Rect btnRect = new Rect(x, y, width - infoW - gap, rowH);
            Rect infoRect = new Rect(x + width - infoW, y, infoW, rowH);
            bool clicked = DrawRainbowButton(btnRect, label + ": " + (value ? "ON" : "OFF"),
                uiRainbowButtonStyle ?? uiButtonStyle);
            DrawInfoButton(infoRect, infoKey);
            return clicked;
        }

        private bool DrawDimmedButton(Rect rect, string label, bool enabled, GUIStyle style = null)
        {
            if (!enabled)
                GUI.backgroundColor = GetDimmedButtonColor();
            bool clicked = DrawFlatButton(rect, label, style ?? uiButtonStyle);
            GUI.backgroundColor = Color.white;
            return enabled && clicked;
        }

        private void DrawOverlay()
        {
            overlayEverShown = true;
            GUI.color = Color.white;
            GUI.backgroundColor = Color.white;
            Mouse mouse = Mouse.current;
            bool hasMouse = mouse != null;
            Vector2 guiMouse = Vector2.zero;

            if (hasMouse)
            {
                Vector2 pointer = mouse.position.ReadValue();
                guiMouse = new Vector2(pointer.x, Screen.height - pointer.y);
            }

            bool pressed = hasMouse && mouse.leftButton.wasPressedThisFrame;
            bool held = hasMouse && mouse.leftButton.isPressed;
            bool released = hasMouse && mouse.leftButton.wasReleasedThisFrame;

            float u = GetOverlayScale();
            float targetW = Mathf.Round(OverlayBaseWidth * u);
            float targetH = GetOverlayHeight();
            if (Mathf.Abs(overlayRect.width - targetW) > 0.5f || Mathf.Abs(overlayRect.height - targetH) > 0.5f)
            {
                overlayRect.x = Mathf.Clamp(overlayRect.x, 0f, Mathf.Max(0f, Screen.width - targetW));
                overlayRect.y = Mathf.Clamp(overlayRect.y, 0f, Mathf.Max(0f, Screen.height - targetH));
                overlayRect.width = targetW;
                overlayRect.height = targetH;
            }

            string normalizedTextHex = NormalizeHexColor(draftSettings != null ? draftSettings.colorText : null, DefaultColorText);
            string normalizedBgHex = NormalizeHexColor(draftSettings != null ? draftSettings.colorBackground : null, DefaultColorBackground);
            string normalizedAccentHex = NormalizeHexColor(draftSettings != null ? draftSettings.colorAccent : null, DefaultColorAccent);
            if (uiButtonStyle == null ||
                Mathf.Abs(uiStylesScale - u) > 0.001f ||
                uiStylesFontSize != GetUiFontSize() ||
                !string.Equals(uiStylesTextHex, normalizedTextHex, StringComparison.Ordinal) ||
                !string.Equals(uiStylesBgHex, normalizedBgHex, StringComparison.Ordinal) ||
                !string.Equals(uiStylesAccentHex, normalizedAccentHex, StringComparison.Ordinal))
                RebuildUiStyles(u);

            Rect titleRect = new Rect(overlayRect.x, overlayRect.y, overlayRect.width, Px(24f));
            float verW = Px(52f);
            float themeW = Px(62f);
            Rect versionRect = new Rect(overlayRect.xMax - Px(8f) - verW, overlayRect.y + Px(3f), verW, Px(20f));
            Rect themeRect = new Rect(versionRect.x - Px(4f) - themeW, overlayRect.y + Px(2f), themeW, Px(20f));

            // Resize grips: right edge, bottom edge and the bottom-right corner.
            float grip = Px(7f);
            float cornerGrip = Px(16f);
            Rect resizeCornerRect = new Rect(overlayRect.xMax - cornerGrip, overlayRect.yMax - cornerGrip, cornerGrip, cornerGrip);
            Rect resizeRightRect = new Rect(overlayRect.xMax - grip, overlayRect.y + Px(24f), grip, Mathf.Max(0f, overlayRect.height - Px(24f)));
            Rect resizeBottomRect = new Rect(overlayRect.x + Px(8f), overlayRect.yMax - grip, Mathf.Max(0f, overlayRect.width - Px(24f)), grip);

            bool wasDragging = draggingOverlay;
            bool wasResizing = resizingOverlay;

            if (pressed && resizeCornerRect.Contains(guiMouse))
            {
                resizingOverlay = true;
                resizeHorizontal = true;
                resizeVertical = true;
                draggingOverlay = false;
            }
            else if (pressed && resizeRightRect.Contains(guiMouse))
            {
                resizingOverlay = true;
                resizeHorizontal = true;
                resizeVertical = false;
                draggingOverlay = false;
            }
            else if (pressed && resizeBottomRect.Contains(guiMouse))
            {
                resizingOverlay = true;
                resizeHorizontal = false;
                resizeVertical = true;
                draggingOverlay = false;
            }
            else if (pressed && titleRect.Contains(guiMouse) && !themeRect.Contains(guiMouse) &&
                !versionRect.Contains(guiMouse))
            {
                draggingOverlay = true;
                resizingOverlay = false;
                dragOffset = guiMouse - new Vector2(overlayRect.x, overlayRect.y);
            }

            if (resizingOverlay)
            {
                if (held)
                {
                    float currentScale = GetOverlayScale();
                    float newScale = currentScale;
                    float baseHeight = overlayCollapsed
                        ? CollapsedBaseHeight
                        : HeaderBaseHeight + GetTabContentHeight(activeTab) + FooterBaseHeight;
                    if (resizeHorizontal && resizeVertical)
                    {
                        float byWidth = (guiMouse.x - overlayRect.x) / OverlayBaseWidth;
                        float byHeight = (guiMouse.y - overlayRect.y) / Mathf.Max(1f, baseHeight);
                        newScale = Mathf.Max(byWidth, byHeight);
                    }
                    else if (resizeHorizontal)
                    {
                        newScale = (guiMouse.x - overlayRect.x) / OverlayBaseWidth;
                    }
                    else if (resizeVertical)
                    {
                        newScale = (guiMouse.y - overlayRect.y) / Mathf.Max(1f, baseHeight);
                    }
                    newScale = Mathf.Clamp(newScale, MinOverlayScale, MaxOverlayScale);
                    newScale = Mathf.Round(newScale * 100f) / 100f;
                    if (Mathf.Abs(newScale - draftSettings.uiScale) > 0.0001f)
                    {
                        draftSettings.uiScale = newScale;
                        UpdateOverlaySize();
                        RebuildUiStyles(GetOverlayScale());
                    }
                }
                else
                {
                    resizingOverlay = false;
                    overlayRect.x = Mathf.Clamp(overlayRect.x, 0f, Mathf.Max(0f, Screen.width - overlayRect.width));
                    overlayRect.y = Mathf.Clamp(overlayRect.y, 0f, Mathf.Max(0f, Screen.height - overlayRect.height));
                    SyncUiFieldsToDraft();
                    SaveDraftSettingsToDisk();
                    SetStatus("Размер окна: " + Mathf.RoundToInt(GetOverlayScale() * 100f) + "%");
                }
            }
            else if (draggingOverlay && held)
            {
                overlayRect.x = guiMouse.x - dragOffset.x;
                overlayRect.y = guiMouse.y - dragOffset.y;
            }

            if (released || !held)
            {
                draggingOverlay = false;
                resizingOverlay = false;
            }

            if (wasDragging && !draggingOverlay)
            {
                overlayRect.x = Mathf.Clamp(overlayRect.x, 0f, Mathf.Max(0f, Screen.width - overlayRect.width));
                overlayRect.y = Mathf.Clamp(overlayRect.y, 0f, Mathf.Max(0f, Screen.height - overlayRect.height));
                SyncUiFieldsToDraft();
                SaveDraftSettingsToDisk();
            }
            if (wasResizing && !resizingOverlay)
            {
                overlayRect.x = Mathf.Clamp(overlayRect.x, 0f, Mathf.Max(0f, Screen.width - overlayRect.width));
                overlayRect.y = Mathf.Clamp(overlayRect.y, 0f, Mathf.Max(0f, Screen.height - overlayRect.height));
                SyncUiFieldsToDraft();
                SaveDraftSettingsToDisk();
            }

            if (hasMouse && (overlayRect.Contains(guiMouse) || activeTooltipRect.Contains(guiMouse)) &&
                (pressed || held || released))
                nextActionTime = Math.Max(nextActionTime, Time.unscaledTime + 0.5f);

            if (!hasMouse || Time.unscaledTime > infoUntil)
            {
                activeInfoKey = null;
                activeTooltipRect = new Rect();
            }

            Color accent = GetAccentColor();
            Color bg = GetWindowBgColor();

            // Flat pure-color background (own 1x1 white texture, exact HEX color)
            // plus a thin 1px border; both are faded by the shared overlay opacity.
            GUI.color = Color.white;
            GUI.backgroundColor = Color.white;
            DrawFlatRect(overlayRect, new Color(bg.r, bg.g, bg.b, 1f));
            DrawFlatBorder(overlayRect, Color.black);

            // Resize handle marker in the bottom-right corner.
            float markUnit = 1f;
            for (int i = 0; i < 3; i++)
            {
                float len = Px(4f + i * 4f);
                DrawFlatRect(new Rect(overlayRect.xMax - Px(4f) - len, overlayRect.yMax - Px(4f) - markUnit, len, markUnit), accent);
                DrawFlatRect(new Rect(overlayRect.xMax - Px(4f) - markUnit, overlayRect.yMax - Px(4f) - len, markUnit, len), accent);
            }

            float x = overlayRect.x + Px(8f);
            float width = overlayRect.width - Px(16f);

            DrawFittedLabel(titleRect, "UltimatePIMOD 2.0.0", uiTitleStyle);
            GUI.color = new Color(1f, 1f, 1f, 0.75f);
            DrawFittedLabel(versionRect, "v2.0.0", uiSmallStyle);
            GUI.color = Color.white;

            if (pressed && !showEasterEggToggle && versionRect.Contains(guiMouse))
            {
                if (Time.unscaledTime - lastVersionClickTime <= 0.5f)
                    versionClickCount++;
                else
                    versionClickCount = 1;
                lastVersionClickTime = Time.unscaledTime;

                if (versionClickCount >= 5)
                {
                    versionClickCount = 0;
                    lastVersionClickTime = -10f;
                    showEasterEggToggle = true;
                    UpdateOverlaySize();
                    SetStatus("Скрытые настройки открыты");
                }
            }

            bool lightTheme = IsLightThemeActive();
            GUI.backgroundColor = lightTheme ? accent : GetWindowBgColor();
            if (DrawFlatButton(themeRect, "Тема", uiTinyButtonStyle))
                ToggleTheme();
            GUI.backgroundColor = Color.white;

            float y = overlayRect.y + Px(28f);
            float rowH = Px(26f);
            float gap4 = Px(4f);
            float infoW = Px(22f);

            float saveW = Px(206f);
            float autoW = Px(174f);
            float collapseW = width - saveW - infoW - autoW - infoW - gap4 * 4f;

            Rect saveRect = new Rect(x, y, saveW, rowH);
            Rect saveInfoRect = new Rect(saveRect.xMax + gap4, y, infoW, rowH);
            Rect autoRect = new Rect(saveInfoRect.xMax + gap4, y, autoW, rowH);
            Rect autoInfoRect = new Rect(autoRect.xMax + gap4, y, infoW, rowH);
            Rect collapseRect = new Rect(autoInfoRect.xMax + gap4, y, collapseW, rowH);

            GUI.backgroundColor = draftDirty ? new Color(1f, 0.85f, 0.35f, 1f) : Color.white;
            if (DrawFlatButton(saveRect, "Сохранить настройки", uiButtonStyle))
                ApplyActiveSettings(true);
            GUI.backgroundColor = Color.white;
            DrawInfoButton(saveInfoRect, "save");

            GUI.backgroundColor = draftSettings.autoApply ? GetEnabledToggleColor() : GetDisabledToggleColor();
            if (DrawFlatButton(autoRect, "Авто-прим.: " + (draftSettings.autoApply ? "ON" : "OFF"), uiButtonStyle))
            {
                draftSettings.autoApply = !draftSettings.autoApply;
                if (draftSettings.autoApply)
                    ApplyDraftFromUi();
                else
                {
                    SaveDraftSettingsToDisk();
                    SetStatus("Авто-применение выключено: меняйте настройки и жмите «Сохранить настройки»");
                }
            }
            GUI.backgroundColor = Color.white;
            DrawInfoButton(autoInfoRect, "autoApply");

            if (DrawFlatButton(collapseRect, overlayCollapsed ? "Развернуть" : "Свернуть", uiButtonStyle))
            {
                overlayCollapsed = !overlayCollapsed;
                SyncUiFieldsToDraft();
                SaveDraftSettingsToDisk();
                UpdateOverlaySize();
            }
            y += rowH + gap4;

            string status;
            Color statusColor = Color.white;
            if (draftDirty && !settings.autoApply)
            {
                status = "● Есть неприменённые изменения — нажмите «Сохранить настройки»";
                statusColor = new Color(1f, 0.85f, 0.35f, 1f);
            }
            else if (Time.unscaledTime < statusUntil && !string.IsNullOrEmpty(statusText))
            {
                status = statusText;
            }
            else
            {
                status = "F8 — показать/скрыть · UltimatePIMOD.settings.json";
            }

            GUI.color = statusColor;
            DrawFittedLabel(new Rect(x, y, width, Px(30f)), status, uiSmallWrapStyle);
            GUI.color = Color.white;
            y += Px(30f);

            if (overlayCollapsed)
                return;

            // Tabs.
            float tabGap = Px(3f);
            float tabH = Px(26f);
            float tabW = (width - tabGap * (TabNames.Length - 1)) / TabNames.Length;
            Color inactiveTabColor = GetWindowBgColor();
            for (int i = 0; i < TabNames.Length; i++)
            {
                Rect tabRect = new Rect(x + i * (tabW + tabGap), y, tabW, tabH);
                GUI.backgroundColor = i == activeTab ? accent : inactiveTabColor;
                if (DrawFlatButton(tabRect, TabNames[i], i == activeTab ? uiTabActiveStyle : uiTabButtonStyle) && i != activeTab)
                {
                    activeTab = i;
                    if (activeTab == 2)
                        UpdateCardListForUi();
                    UpdateOverlaySize();
                    SyncUiFieldsToDraft();
                    SaveDraftSettingsToDisk();
                }
                GUI.backgroundColor = Color.white;
            }
            y += tabH + gap4;

            switch (activeTab)
            {
                case 0: DrawMainTab(x, y, width); break;
                case 1: DrawResourcesTab(x, y, width); break;
                case 2: DrawCardsTab(x, y, width); break;
                case 3: DrawInventoryTab(x, y, width); break;
                case 4: DrawCheatsTab(x, y, width); break;
                case 5: DrawAppearanceTab(x, y, width); break;
            }

            float footerY = overlayRect.y + overlayRect.height - Px(20f);
            GUI.color = new Color(1f, 1f, 1f, 0.7f);
            DrawFittedLabel(new Rect(x, footerY, width - Px(18f), Px(18f)),
                "F8 — показать/скрыть · Тянуть за заголовок · Размер — за край/угол", uiSmallStyle);
            GUI.color = Color.white;

            DrawActiveTooltip();
        }

        private void DrawActiveTooltip()
        {
            if (string.IsNullOrEmpty(activeInfoKey) || Time.unscaledTime > infoUntil)
                return;

            string text = GetInfoText(activeInfoKey);
            if (string.IsNullOrEmpty(text))
                return;

            float u = GetOverlayScale();
            float tipW = Px(300f);
            float pad = Px(8f);
            float textW = tipW - pad * 2f;
            float textH = uiTooltipTextStyle.CalcHeight(new GUIContent(text), Mathf.Max(40f, textW));
            float tipH = textH + pad * 2f;
            if (tipH < Px(34f))
                tipH = Px(34f);

            float tx = infoAnchorRect.x + infoAnchorRect.width - tipW;
            tx = Mathf.Clamp(tx, Px(4f), Mathf.Max(Px(4f), Screen.width - tipW - Px(4f)));
            float ty = infoAnchorRect.y + infoAnchorRect.height + Px(4f);
            if (ty + tipH > Screen.height - Px(4f))
                ty = infoAnchorRect.y - tipH - Px(4f);
            ty = Mathf.Max(Px(4f), ty);

            Rect tipRect = new Rect(tx, ty, tipW, tipH);
            activeTooltipRect = tipRect;

            Color bg = GetWindowBgColor();
            GUI.color = Color.white;
            GUI.backgroundColor = Color.white;
            DrawFlatRect(tipRect, new Color(bg.r * 0.8f, bg.g * 0.8f, bg.b * 0.8f, 1f));
            DrawFlatBorder(tipRect, Color.black);
            Rect inner = new Rect(tipRect.x + pad * 0.5f, tipRect.y + pad * 0.5f,
                tipRect.width - pad, tipRect.height - pad);
            DrawFittedLabel(new Rect(inner.x + pad * 0.5f, inner.y + pad * 0.3f, inner.width - pad, inner.height - pad * 0.6f),
                text, uiTooltipTextStyle);
        }

        private void DrawMainTab(float x, float y, float width)
        {
            float rowH = Px(26f);

            if (showEasterEggToggle)
            {
                if (DrawRainbowToggleRow(x, y, width, rowH, "Пасхалки", draftSettings.enableEasterEggs, "enableEasterEggs"))
                {
                    draftSettings.enableEasterEggs = !draftSettings.enableEasterEggs;
                    ApplyDraftFromUi();
                }
                y += rowH;
            }

            if (DrawToggleRow(x, y, width, rowH, "Auto-Merge", draftSettings.autoMerge, "autoMerge"))
            {
                draftSettings.autoMerge = !draftSettings.autoMerge;
                ApplyDraftFromUi();
            }
            y += rowH;

            if (DrawToggleRow(x, y, width, rowH, "Auto-Collect", draftSettings.autoCollect, "autoCollect"))
            {
                draftSettings.autoCollect = !draftSettings.autoCollect;
                ApplyDraftFromUi();
            }
            y += rowH;

            if (DrawToggleRow(x, y, width, rowH, "Auto-Bubble", draftSettings.autoBubble, "autoBubble"))
            {
                draftSettings.autoBubble = !draftSettings.autoBubble;
                ApplyDraftFromUi();
            }
            y += rowH;

            if (DrawToggleRow(x, y, width, rowH, "Auto-Open chests", draftSettings.autoOpenChests, "autoOpenChests"))
            {
                draftSettings.autoOpenChests = !draftSettings.autoOpenChests;
                ApplyDraftFromUi();
            }
            y += rowH;

            if (DrawToggleRow(x, y, width, rowH, "Auto-Claim (награды/ящики)", draftSettings.autoClaim, "autoClaim"))
            {
                draftSettings.autoClaim = !draftSettings.autoClaim;
                ApplyDraftFromUi();
            }
            y += rowH;

            if (DrawToggleRow(x, y, width, rowH, "Instant reveal", draftSettings.instantReveal, "instantReveal"))
            {
                draftSettings.instantReveal = !draftSettings.instantReveal;
                ApplyDraftFromUi();
            }
            y += rowH;

            if (DrawToggleRow(x, y, width, rowH, "Auto-skip dialogs", draftSettings.autoSkipDialogs, "autoSkipDialogs"))
            {
                draftSettings.autoSkipDialogs = !draftSettings.autoSkipDialogs;
                ApplyDraftFromUi();
            }
            y += rowH;

            if (DrawToggleRow(x, y, width, rowH, "Quest protection", draftSettings.questProtection, "questProtection"))
            {
                draftSettings.questProtection = !draftSettings.questProtection;
                ApplyDraftFromUi();
            }
            y += rowH;

            if (DrawToggleRow(x, y, width, rowH, "Автосбор квестов (вкл. UpgradeCards в меню карточек)",
                    draftSettings.autoClaimQuests, "autoClaimQuests"))
            {
                draftSettings.autoClaimQuests = !draftSettings.autoClaimQuests;
                ApplyDraftFromUi();
            }
            y += rowH;

            if (DrawToggleRow(x, y, width, rowH, "Авто-прокачка зданий", draftSettings.autoUpgradeBuildings, "autoUpgradeBuildings"))
            {
                draftSettings.autoUpgradeBuildings = !draftSettings.autoUpgradeBuildings;
                ApplyDraftFromUi();
            }
            y += rowH;

            if (DrawToggleRow(x, y, width, rowH, "Автозакрытие окон-офферов", draftSettings.autoCloseOffers, "autoCloseOffers"))
            {
                draftSettings.autoCloseOffers = !draftSettings.autoCloseOffers;
                ApplyDraftFromUi();
            }
            y += rowH;

            if (DrawToggleRow(x, y, width, rowH, "Отключать анимации (эксперим.)", draftSettings.disableAnimations, "disableAnimations"))
            {
                draftSettings.disableAnimations = !draftSettings.disableAnimations;
                ApplyDraftFromUi();
            }
            y += rowH;

            // Speed presets row: label + 3 buttons + info.
            float speedLabelW = Px(134f);
            float infoW = Px(22f);
            float gap = Px(4f);
            DrawFittedLabel(new Rect(x, y, speedLabelW, rowH), "Скорость действий:", uiSmallStyle);
            Rect speedInfoRect = new Rect(x + width - infoW, y, infoW, rowH);
            float presetsW = width - speedLabelW - infoW - gap * 2f;
            float presetGap = Px(4f);
            float presetW = (presetsW - presetGap * 2f) / 3f;
            int[] presets = { 2, 3, 4 };
            string[] presetLabels = { "2x", "3x", "Макс" };
            for (int i = 0; i < 3; i++)
            {
                Rect pRect = new Rect(x + speedLabelW + i * (presetW + presetGap), y, presetW, rowH);
                GUI.backgroundColor = draftSettings.speedPreset == presets[i] ? GetAccentColor() : Color.white;
                if (DrawFlatButton(pRect, presetLabels[i], uiButtonStyle) && draftSettings.speedPreset != presets[i])
                {
                    draftSettings.speedPreset = presets[i];
                    ApplyDraftFromUi();
                    SetStatus("Скорость действий: " + presetLabels[i]);
                }
                GUI.backgroundColor = Color.white;
            }
            DrawInfoButton(speedInfoRect, "speedPreset");
        }

        private static readonly string[] ResourceShortLabels = new string[]
        {
            "Доллары", "Кристаллы", "Энергия", "Монеты",
            "Энерг.отв", "Мон.каст", "Колесо", "Событие",
            "BattlePass", "Квест-вал", "Ивент-мон", "Ивент-оп.",
            "Доски", "Бетон", "Кирпичи", "Болты"
        };

        private void DrawResourcesTab(float x, float y, float width)
        {
            float rowH = Px(26f);
            float infoW = Px(22f);
            float gap = Px(4f);
            float noteH = Px(30f);

            GUI.color = new Color(1f, 1f, 1f, 0.9f);
            DrawFittedLabel(new Rect(x, y, width - infoW - gap, noteH),
                "Лимит: $ 1 000 000, валюты 100 000, ресурсы 10. «Держать» ↔ «Выдать»", uiSmallWrapStyle);
            GUI.color = Color.white;
            DrawInfoButton(new Rect(x + width - infoW, y, infoW, Px(22f)), "resLimits");
            y += noteH;

            if (DrawToggleRow(x, y, width, rowH, "Авто-поддержание ресурсов", draftSettings.autoResources, "autoResources"))
            {
                draftSettings.autoResources = !draftSettings.autoResources;
                ApplyDraftFromUi();
            }
            y += rowH;

            float colGap = Px(6f);
            float colW = (width - colGap) / 2f;
            float resRowH = Px(24f);
            float labelW = Px(78f);
            float fieldW = Px(42f);
            float grantW = Px(54f);
            float keepW = Px(64f);
            float resInfoW = Px(22f);
            float g = Px(3f);

            for (int i = 0; i < ResourceDefs.Length; i++)
            {
                ResourceDef def = ResourceDefs[i];
                int col = i / 8;
                int row = i % 8;
                float cx = x + col * (colW + colGap);
                float cy = y + row * resRowH;

                ResourceSetting rs = GetResourceSetting(draftSettings, def.Key);
                string label = i < ResourceShortLabels.Length ? ResourceShortLabels[i] : def.Label;

                DrawFittedLabel(new Rect(cx, cy + Px(2f), labelW, resRowH - Px(4f)), label, uiSmallStyle);

                string buf;
                if (!resourceAmountBuffers.TryGetValue(def.Key, out buf))
                    buf = "0";
                float fx = cx + labelW + g;
                string newBuf = DrawFlatTextField(new Rect(fx, cy + Px(2f), fieldW, resRowH - Px(4f)), buf, 10, uiTextFieldStyle);
                if (newBuf != buf)
                    resourceAmountBuffers[def.Key] = newBuf;

                int parsed;
                bool parsedOk = TryParseNonNegativeInt(resourceAmountBuffers[def.Key], out parsed) && parsed > 0;
                bool canGrant = !rs.keep && parsedOk;
                float gx = fx + fieldW + g;
                if (DrawDimmedButton(new Rect(gx, cy + Px(2f), grantW, resRowH - Px(4f)), "Выдать", canGrant, uiTinyButtonStyle))
                {
                    if (parsed > def.Cap)
                        parsed = def.Cap;
                    int granted = GrantResource(def, parsed);
                    if (granted > 0)
                        SetStatus("Выдано: " + label + " +" + granted);
                    else
                        SetStatus("Не выдано: " + label + " (лимит или ошибка)");
                }

                float kx = gx + grantW + g;
                bool keepActive = draftSettings.autoResources;
                if (!keepActive)
                    GUI.backgroundColor = GetDimmedButtonColor();
                else if (rs.keep)
                    GUI.backgroundColor = GetKeepOnColor();
                bool keepClicked = DrawFlatButton(new Rect(kx, cy + Px(2f), keepW, resRowH - Px(4f)),
                    rs.keep ? "Держ:ON" : "Держ:OFF", uiTinyButtonStyle);
                GUI.backgroundColor = Color.white;

                if (keepActive && keepClicked)
                {
                    rs.keep = !rs.keep;
                    ApplyDraftFromUi();
                }

                float ix = kx + keepW + g;
                DrawInfoButton(new Rect(ix, cy + Px(2f), resInfoW, resRowH - Px(4f)), "res:" + def.Key);
            }
        }

        private void DrawCardsTab(float x, float y, float width)
        {
            float rowH = Px(26f);

            if (DrawToggleRow(x, y, width, rowH, "Авто-прокачка карточек", draftSettings.autoUpgradeCards, "cardAuto"))
            {
                draftSettings.autoUpgradeCards = !draftSettings.autoUpgradeCards;
                ApplyDraftFromUi();
            }
            y += rowH;

            float infoW = Px(22f);
            float gap = Px(4f);
            float modeW = (width - infoW * 2f - gap * 3f) / 2f;
            Rect m1Rect = new Rect(x, y, modeW, Px(24f));
            Rect m1InfoRect = new Rect(m1Rect.xMax + gap, y, infoW, Px(24f));
            Rect m2Rect = new Rect(m1InfoRect.xMax + gap, y, modeW, Px(24f));
            Rect m2InfoRect = new Rect(m2Rect.xMax + gap, y, infoW, Px(24f));

            Color accent = GetAccentColor();
            GUI.backgroundColor = draftSettings.cardMode == 1 ? accent : Color.white;
            bool mode1 = DrawFlatButton(m1Rect, "Режим 1: копии + Upgrade()", uiTinyButtonStyle);
            GUI.backgroundColor = Color.white;
            DrawInfoButton(m1InfoRect, "cardMode1");
            GUI.backgroundColor = draftSettings.cardMode == 2 ? accent : Color.white;
            bool mode2 = DrawFlatButton(m2Rect, "Режим 2: мгновенно", uiTinyButtonStyle);
            GUI.backgroundColor = Color.white;
            DrawInfoButton(m2InfoRect, "cardMode2");
            if (mode1 && draftSettings.cardMode != 1)
            {
                draftSettings.cardMode = 1;
                ApplyDraftFromUi();
            }
            else if (mode2 && draftSettings.cardMode != 2)
            {
                draftSettings.cardMode = 2;
                ApplyDraftFromUi();
            }
            y += Px(26f);

            // Target row.
            float targetH = Px(24f);
            DrawFittedLabel(new Rect(x, y, Px(106f), targetH), "Цель (1-20):", uiSmallStyle);
            float keyFieldX = x + Px(108f);
            string newDefault = DrawFlatTextField(new Rect(keyFieldX, y + Px(1f), Px(48f), targetH - Px(2f)),
                cardDefaultTargetBuffer, 4, uiTextFieldStyle);
            if (newDefault != cardDefaultTargetBuffer)
                cardDefaultTargetBuffer = newDefault;
            float keyBtnX = keyFieldX + Px(52f);
            if (DrawFlatButton(new Rect(keyBtnX, y, Px(74f), targetH), "Задать", uiTinyButtonStyle))
            {
                int val;
                if (TryParseNonNegativeInt(cardDefaultTargetBuffer, out val))
                {
                    if (val > MaxCardDisplayInput)
                        val = MaxCardDisplayInput;
                    draftSettings.cardTargetDefault = val;
                    cardDefaultTargetBuffer = val.ToString();
                    ApplyDraftFromUi();
                    SetStatus("Общий целевой уровень карточек: " + val);
                }
                else
                {
                    SetStatus("Введите число от 0 до " + MaxCardDisplayInput);
                }
            }
            float targetInfoX = keyBtnX + Px(78f);
            DrawInfoButton(new Rect(targetInfoX, y, infoW, targetH), "cardTarget");
            float resetX = targetInfoX + infoW + gap;
            if (DrawFlatButton(new Rect(resetX, y, x + width - resetX, targetH), "Сбросить индивид.", uiTinyButtonStyle))
            {
                draftSettings.cardTargets.Clear();
                RebuildCardInputBuffers();
                ApplyDraftFromUi();
                SetStatus("Индивидуальные цели карточек сброшены");
            }
            y += Px(28f);

            int total = cardListEntries.Count;
            int pageSize = CardTabPageSize;
            int pages = total <= 0 ? 1 : (total + pageSize - 1) / pageSize;
            if (cardPage >= pages)
                cardPage = pages - 1;
            if (cardPage < 0)
                cardPage = 0;

            float pageH = Px(24f);
            if (DrawFlatButton(new Rect(x, y, Px(74f), pageH), "◀ Назад", uiTinyButtonStyle) && cardPage > 0)
            {
                cardPage--;
                SyncUiFieldsToDraft();
                SaveDraftSettingsToDisk();
            }
            DrawFittedLabel(new Rect(x + Px(78f), y, Px(92f), pageH), "Стр. " + (cardPage + 1) + " / " + pages, uiSmallStyle);
            if (DrawFlatButton(new Rect(x + Px(172f), y, Px(78f), pageH), "Вперёд ▶", uiTinyButtonStyle) && cardPage < pages - 1)
            {
                cardPage++;
                SyncUiFieldsToDraft();
                SaveDraftSettingsToDisk();
            }
            float listInfoX = x + width - infoW;
            DrawFittedLabel(new Rect(x + Px(254f), y, Mathf.Max(Px(40f), listInfoX - (x + Px(254f)) - gap), pageH),
                "Карточек: " + total, uiSmallStyle);
            DrawInfoButton(new Rect(listInfoX, y, infoW, pageH), "cardList");
            y += Px(26f);

            if (total == 0)
            {
                DrawFittedLabel(new Rect(x, y, width, Px(20f)), "Карточки не найдены (нужен активный BoardManager)", uiSmallWrapStyle);
                return;
            }

            int start = cardPage * pageSize;
            for (int i = 0; i < pageSize; i++)
            {
                int idx = start + i;
                if (idx >= total)
                    break;

                CardListEntry entry = cardListEntries[idx];
                Character ch = GetCharacterById(entry.Id);
                float cy = y + i * Px(25f);
                float chH = Px(21f);

                string name = entry.DisplayName ?? entry.Id;
                if (name.Length > 26)
                    name = name.Substring(0, 25) + "…";
                DrawFittedLabel(new Rect(x, cy + Px(2f), Px(205f), Px(20f)), name, uiSmallStyle);

                int curDisplay = 0;
                int maxDisplay = MaxCardDisplayInput;
                if (ch != null)
                {
                    try
                    {
                        curDisplay = ch.CurrentLevel;
                    }
                    catch
                    {
                    }
                    maxDisplay = GetMaxDisplayLevel(ch);
                }

                int effTarget = GetEffectiveCardTarget(draftSettings, entry.Id);
                if (effTarget > maxDisplay)
                    effTarget = maxDisplay;
                string targetText = effTarget > 0 ? effTarget.ToString() : "-";
                DrawFittedLabel(new Rect(x + Px(208f), cy + Px(2f), Px(76f), Px(20f)),
                    "Ур." + curDisplay + "→" + targetText, uiSmallStyle);

                string buf;
                if (!cardTargetBuffers.TryGetValue(entry.Id, out buf))
                    buf = string.Empty;
                string newBuf = DrawFlatTextField(new Rect(x + Px(288f), cy + Px(1f), Px(40f), chH),
                    buf, 3, uiTextFieldStyle);
                if (newBuf != buf)
                    cardTargetBuffers[entry.Id] = newBuf;

                if (DrawFlatButton(new Rect(x + Px(332f), cy + Px(1f), Px(36f), chH), "OK", uiTinyButtonStyle))
                {
                    int val;
                    if (TryParseNonNegativeInt(cardTargetBuffers[entry.Id], out val))
                    {
                        if (val > maxDisplay)
                            val = maxDisplay;
                        if (val <= 0)
                        {
                            draftSettings.cardTargets.Remove(entry.Id);
                            cardTargetBuffers[entry.Id] = string.Empty;
                        }
                        else
                        {
                            draftSettings.cardTargets[entry.Id] = val;
                            cardTargetBuffers[entry.Id] = val.ToString();
                        }
                        ApplyDraftFromUi();
                        SetStatus("Цель " + entry.Id + ": " + (val <= 0 ? "общая" : val.ToString()));
                    }
                    else
                    {
                        SetStatus("Введите число от 0 до " + maxDisplay);
                    }
                }

                if (DrawFlatButton(new Rect(x + Px(372f), cy + Px(1f), Px(24f), chH), "×", uiTinyButtonStyle))
                {
                    if (draftSettings.cardTargets.Remove(entry.Id))
                    {
                        cardTargetBuffers[entry.Id] = string.Empty;
                        ApplyDraftFromUi();
                        SetStatus("Цель " + entry.Id + ": общая");
                    }
                    else
                    {
                        cardTargetBuffers[entry.Id] = string.Empty;
                    }
                }
            }
        }

        private void DrawInventoryTab(float x, float y, float width)
        {
            float rowH = Px(26f);

            if (DrawToggleRow(x, y, width, rowH, "Авто-инвентарь", draftSettings.autoInventory, "invAuto"))
            {
                draftSettings.autoInventory = !draftSettings.autoInventory;
                ApplyDraftFromUi();
            }
            y += rowH;

            if (DrawToggleRow(x, y, width, rowH, "Авто-продажа из инвентаря", draftSettings.autoSell, "invSell"))
            {
                draftSettings.autoSell = !draftSettings.autoSell;
                ApplyDraftFromUi();
            }
            y += rowH;

            if (DrawToggleRow(x, y, width, rowH, "Авто-расширение инвентаря (кристаллы)", draftSettings.autoExpandInventory, "invExpand"))
            {
                draftSettings.autoExpandInventory = !draftSettings.autoExpandInventory;
                ApplyDraftFromUi();
            }
            y += rowH;

            int slotPrice;
            ResourceType priceCurrency;
            int crystalBalance;
            int commonSlots;
            int commonUsed;
            int genSlots;
            int genUsed;
            if (TryCollectResourceInfo(out slotPrice, out priceCurrency, out crystalBalance,
                    out commonSlots, out commonUsed, out genSlots, out genUsed))
            {
                bool full = commonSlots > 0 && commonUsed >= commonSlots;
                DrawFittedLabel(new Rect(x, y, width, Px(20f)), "Общий инвентарь: " + commonUsed + " / " + commonSlots +
                    (full ? "  (ПОЛОН)" : "") + "   Генераторы: " + genUsed + " / " + genSlots, uiSmallStyle);
                y += Px(20f);
                DrawFittedLabel(new Rect(x, y, width, Px(20f)), "Цена слота: " + slotPrice + " " + priceCurrency +
                    "   Кристаллы: " + crystalBalance, uiSmallStyle);
                y += Px(20f);
            }
            else
            {
                DrawFittedLabel(new Rect(x, y, width, Px(20f)), "Инвентарь недоступен (нужен активный BoardManager)", uiSmallStyle);
                y += Px(20f);
            }

            DrawFittedLabel(new Rect(x, y, width, Px(20f)), "Квестовых позиций (нужно держать): " + questNeedCounts.Count, uiSmallStyle);
            y += Px(20f);
            DrawFittedLabel(new Rect(x, y, width, Px(28f)), "Авто-продажа не продаёт предметы, у которых ещё нет генератора.", uiSmallWrapStyle);
            y += Px(28f);
            DrawFittedLabel(new Rect(x, y, width, Px(28f)), "Расширение срабатывает только при полностью заполненном инвентаре.", uiSmallWrapStyle);
        }

        private void DrawCheatsTab(float x, float y, float width)
        {
            float rowH = Px(26f);

            if (DrawToggleRow(x, y, width, rowH, "Бесплатные покупки", draftSettings.freePurchases, "freePurchases"))
            {
                draftSettings.freePurchases = !draftSettings.freePurchases;
                ApplyDraftFromUi();
            }
            y += rowH + Px(2f);

            GUI.color = new Color(0.7f, 1f, 0.7f, 0.95f);
            DrawFittedLabel(new Rect(x, y, width, Px(20f)), "Блокировка аналитики: ВКЛЮЧЕНА (всегда)", uiSmallStyle);
            y += Px(20f);
            DrawFittedLabel(new Rect(x, y, width, Px(20f)), "Кеш игрока: ВКЛЮЧЁН (всегда)", uiSmallStyle);
            y += Px(22f);
            GUI.color = Color.white;
            DrawFittedLabel(new Rect(x, y, width, Px(28f)), "Автосбор квестов — тумблер во вкладке «Основное» (отдельно от Auto-Claim).", uiSmallWrapStyle);
            y += Px(28f);
            DrawFittedLabel(new Rect(x, y, width, Px(28f)), "Auto-Claim (награды/ящики) не трогает кнопки внутри панели квестов.", uiSmallWrapStyle);
        }

        private void DrawAppearanceTab(float x, float y, float width)
        {
            float infoW = Px(22f);
            float gap = Px(4f);
            float rowH = Px(24f);
            float labelW = Px(118f);
            float fieldW = Px(44f);

            // Opacity: slider + text field (0..99 %), mutually synchronized.
            DrawFittedLabel(new Rect(x, y, labelW, rowH), "Прозрачность:", uiSmallStyle);
            float curX = x + labelW;
            DrawInfoButton(new Rect(curX, y, infoW, rowH), "appOpacity");
            float sliderX = curX + infoW + gap;
            float fieldX = x + width - fieldW;
            float sliderW = Mathf.Max(Px(30f), fieldX - gap - sliderX);

            int oldOpacity = GetOpacityPercent();
            float sliderOpacity = DrawFlatSlider(
                new Rect(sliderX, y + Px(4f), sliderW, rowH - Px(8f)),
                oldOpacity, 0f, MaxOpacityPercent);
            int sliderOpacityPct = Mathf.Clamp(Mathf.RoundToInt(sliderOpacity), 0, MaxOpacityPercent);
            string newOpacityText = DrawFlatTextField(new Rect(fieldX, y + Px(1f), fieldW, rowH - Px(2f)),
                opacityBuffer ?? string.Empty, 3, uiTextFieldStyle);
            if (newOpacityText != opacityBuffer)
            {
                opacityBuffer = newOpacityText;
                int parsed;
                if (TryParseIntRange(newOpacityText, 0, MaxOpacityPercent, out parsed))
                {
                    if (parsed != oldOpacity)
                    {
                        draftSettings.uiOpacity = OpacityPercentToAlpha(parsed);
                        ApplyDraftFromUi();
                    }
                }
                else
                {
                    SetStatus("Прозрачность: целое число от 0 до " + MaxOpacityPercent);
                }
            }
            else if (sliderOpacityPct != oldOpacity)
            {
                draftSettings.uiOpacity = OpacityPercentToAlpha(sliderOpacityPct);
                opacityBuffer = sliderOpacityPct.ToString();
                ApplyDraftFromUi();
            }
            y += rowH + Px(2f);

            // Base text size: slider + text field (8..16 px).
            DrawFittedLabel(new Rect(x, y, labelW, rowH), "Размер текста:", uiSmallStyle);
            curX = x + labelW;
            DrawInfoButton(new Rect(curX, y, infoW, rowH), "appFont");
            sliderX = curX + infoW + gap;
            fieldX = x + width - fieldW;
            sliderW = Mathf.Max(Px(30f), fieldX - gap - sliderX);

            int oldFontSize = GetUiFontSize();
            float sliderFont = DrawFlatSlider(
                new Rect(sliderX, y + Px(4f), sliderW, rowH - Px(8f)),
                oldFontSize, MinUiFontSize, MaxUiFontSize);
            int sliderFontSize = Mathf.Clamp(Mathf.RoundToInt(sliderFont), MinUiFontSize, MaxUiFontSize);
            string newFontText = DrawFlatTextField(new Rect(fieldX, y + Px(1f), fieldW, rowH - Px(2f)),
                fontSizeBuffer ?? string.Empty, 2, uiTextFieldStyle);
            if (newFontText != fontSizeBuffer)
            {
                fontSizeBuffer = newFontText;
                int parsed;
                if (TryParseIntRange(newFontText, MinUiFontSize, MaxUiFontSize, out parsed))
                {
                    if (parsed != oldFontSize)
                    {
                        draftSettings.uiFontSize = parsed;
                        ApplyDraftFromUi();
                        RebuildUiStyles(GetOverlayScale());
                    }
                }
                else
                {
                    SetStatus("Размер текста: целое число от " + MinUiFontSize + " до " + MaxUiFontSize);
                }
            }
            else if (sliderFontSize != oldFontSize)
            {
                draftSettings.uiFontSize = sliderFontSize;
                fontSizeBuffer = sliderFontSize.ToString();
                ApplyDraftFromUi();
                RebuildUiStyles(GetOverlayScale());
            }
            y += rowH + Px(2f);

            // Window size is changed by dragging an edge or the corner grip.
            int scalePct = Mathf.RoundToInt(GetOverlayScale() * 100f);
            DrawFittedLabel(new Rect(x, y, width - infoW - gap, rowH),
                "Размер окна: " + scalePct + "% (тяните край или угол)", uiSmallStyle);
            DrawInfoButton(new Rect(x + width - infoW, y, infoW, rowH), "appScale");
            y += rowH + Px(6f);

            // HEX colors (#RRGGBB) for the main UI elements.
            DrawFittedLabel(new Rect(x, y, width - infoW - gap, Px(20f)), "Цвета (HEX #RRGGBB):", uiSmallStyle);
            DrawInfoButton(new Rect(x + width - infoW, y, infoW, Px(20f)), "appColors");
            y += Px(20f);

            DrawHexColorRow(x, y, width, rowH, "Фон", ref colorBackgroundBuffer, "colorBackground");
            y += rowH;
            DrawHexColorRow(x, y, width, rowH, "Текст", ref colorTextBuffer, "colorText");
            y += rowH;
            DrawHexColorRow(x, y, width, rowH, "Тумблер ON", ref colorToggleOnBuffer, "colorToggleOn");
            y += rowH;
            DrawHexColorRow(x, y, width, rowH, "Тумблер OFF", ref colorToggleOffBuffer, "colorToggleOff");
            y += rowH;
            DrawHexColorRow(x, y, width, rowH, "Акцент", ref colorAccentBuffer, "colorAccent");
            y += rowH + Px(2f);

            if (DrawFlatButton(new Rect(x, y, Px(190f), rowH), "Сбросить оформление", uiTinyButtonStyle))
            {
                draftSettings.accentPreset = 0;
                draftSettings.uiOpacity = 0.92f;
                draftSettings.uiScale = 1f;
                draftSettings.uiFontSize = 12;
                draftSettings.colorBackground = DefaultColorBackground;
                draftSettings.colorText = DefaultColorText;
                draftSettings.colorToggleOn = DefaultColorToggleOn;
                draftSettings.colorToggleOff = DefaultColorToggleOff;
                draftSettings.colorAccent = DefaultColorAccent;
                SyncAppearanceBuffersFromDraft();
                ApplyDraftFromUi();
                UpdateOverlaySize();
                RebuildUiStyles(GetOverlayScale());
                SetStatus("Оформление сброшено");
            }
        }

        private void DrawHexColorRow(float x, float y, float width, float rowH,
            string label, ref string buffer, string settingKey)
        {
            float gap = Px(4f);
            float labelW = Px(118f);
            float swatchW = Px(20f);
            DrawFittedLabel(new Rect(x, y, labelW, rowH), label, uiSmallStyle);

            float fieldX = x + labelW;
            float fieldW = Mathf.Max(Px(60f), width - labelW - swatchW - gap * 2f);
            Color parsed;
            bool valid = TryParseHexColor(buffer, out parsed);
            string newBuf = DrawFlatTextField(new Rect(fieldX, y + Px(1f), fieldW, rowH - Px(2f)),
                buffer ?? string.Empty, 7, valid ? uiTextFieldStyle : uiTextFieldErrorStyle);

            if (newBuf != buffer)
            {
                buffer = newBuf;
                Color c;
                if (TryParseHexColor(newBuf, out c))
                {
                    SetColorSetting(settingKey, ColorToHex(c));
                    ApplyDraftFromUi();
                }
                else
                {
                    SetStatus("Цвет «" + label + "»: введите #RRGGBB");
                }
            }

            Color swatchColor;
            if (!TryParseHexColor(GetColorSetting(settingKey), out swatchColor))
                swatchColor = new Color(0.3f, 0.3f, 0.3f, 1f);
            Rect swatchRect = new Rect(fieldX + fieldW + gap, y + Px(3f), swatchW, rowH - Px(6f));
            DrawFlatRect(swatchRect, new Color(swatchColor.r, swatchColor.g, swatchColor.b, 1f));
            DrawFlatBorder(swatchRect, Color.black);
        }

        private void SetColorSetting(string key, string hex)
        {
            switch (key)
            {
                case "colorBackground":
                    draftSettings.colorBackground = hex;
                    break;
                case "colorText":
                    draftSettings.colorText = hex;
                    break;
                case "colorToggleOn":
                    draftSettings.colorToggleOn = hex;
                    break;
                case "colorToggleOff":
                    draftSettings.colorToggleOff = hex;
                    break;
                case "colorAccent":
                    draftSettings.colorAccent = hex;
                    break;
            }
        }

        private string GetColorSetting(string key)
        {
            switch (key)
            {
                case "colorBackground":
                    return NormalizeHexColor(draftSettings.colorBackground, DefaultColorBackground);
                case "colorText":
                    return NormalizeHexColor(draftSettings.colorText, DefaultColorText);
                case "colorToggleOn":
                    return NormalizeHexColor(draftSettings.colorToggleOn, DefaultColorToggleOn);
                case "colorToggleOff":
                    return NormalizeHexColor(draftSettings.colorToggleOff, DefaultColorToggleOff);
                case "colorAccent":
                    return NormalizeHexColor(draftSettings.colorAccent, DefaultColorAccent);
                default:
                    return DefaultColorText;
            }
        }
    }
}
