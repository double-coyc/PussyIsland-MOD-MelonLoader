using System;
using System.IO;
using System.Reflection;
using MelonLoader;
using UnityEngine;
using UnityEngine.InputSystem;
using Il2CppPussyIsland.Screens;
using Il2CppPussyIsland.Screens.EventGame;
using Il2CppPussyIsland.Screens.Story;
using Il2CppPussyIsland.Screens.VideoGallery;

namespace AutoMergePlugin
{
    // Easter egg overlay: an embedded picture that may appear over the game
    // (even when the F8 menu is hidden) after 10 seconds of real player
    // inactivity in one of the registered target windows.
    public partial class AutoMergeMod
    {
        private const float EasterEggIdleSeconds = 10f;
        private const float EasterEggCooldownSeconds = 60f;
        private const float EasterEggFadeInSeconds = 0.6f;
        private const float EasterEggMinAlpha = 0.5f;
        private const float EasterEggWindowScanInterval = 1.5f;
        private const string EasterEggResourceName = "AutoMergePlugin.Assets.ui_cache.dat";

        private sealed class EasterEggTrigger
        {
            public string Id;
            public Func<bool> IsOpen;
        }

        private EasterEggTrigger[] easterEggTriggers;
        private Texture2D easterEggTexture;
        private bool easterEggTextureAttempted;
        private bool easterEggVisible;
        private float easterEggShownAt;
        private bool easterEggWindowOpen;
        private string easterEggWindowId;
        private float easterEggIdleStart;
        private bool easterEggDismissedForWindow;
        private float easterEggCooldownUntil;
        private float nextEasterEggWindowScanTime;
        private string easterEggScannedWindowId;

        private void EnsureEasterEggTriggers()
        {
            if (easterEggTriggers != null)
                return;

            easterEggTriggers = new[]
            {
                new EasterEggTrigger { Id = "dates_screen", IsOpen = IsDatesScreenOpen },
                new EasterEggTrigger { Id = "event_game_screen", IsOpen = IsEventGameScreenOpen },
                new EasterEggTrigger { Id = "gallery_screen", IsOpen = IsGalleryScreenOpen },
                new EasterEggTrigger { Id = "gallery_viewer", IsOpen = IsGalleryViewerOpen }
            };
        }

        private static bool IsDatesScreenOpen()
        {
            return HasActiveBehaviour<StoryScreen>();
        }

        private static bool IsEventGameScreenOpen()
        {
            return HasActiveBehaviour<EventGameScreen>();
        }

        private static bool IsGalleryScreenOpen()
        {
            return HasActiveBehaviour<GalleryScreen>();
        }

        private static bool IsGalleryViewerOpen()
        {
            GalleryViewerAnimator[] viewers = UnityEngine.Object.FindObjectsOfType<GalleryViewerAnimator>();
            if (viewers == null)
                return false;

            for (int i = 0; i < viewers.Length; i++)
            {
                GalleryViewerAnimator viewer = viewers[i];
                if (viewer == null || !viewer.isActiveAndEnabled || !viewer.gameObject.activeInHierarchy)
                    continue;
                try
                {
                    if (viewer.IsOpen)
                        return true;
                }
                catch
                {
                }
            }

            return false;
        }

        private static bool HasActiveBehaviour<T>() where T : UnityEngine.Behaviour
        {
            T[] items = UnityEngine.Object.FindObjectsOfType<T>();
            if (items == null)
                return false;

            for (int i = 0; i < items.Length; i++)
            {
                T item = items[i];
                if (item != null && item.isActiveAndEnabled && item.gameObject.activeInHierarchy)
                    return true;
            }

            return false;
        }

        private string FindOpenEasterEggWindow()
        {
            EnsureEasterEggTriggers();
            for (int i = 0; i < easterEggTriggers.Length; i++)
            {
                EasterEggTrigger trigger = easterEggTriggers[i];
                if (trigger == null || trigger.IsOpen == null)
                    continue;

                bool open = false;
                try
                {
                    open = trigger.IsOpen();
                }
                catch (Exception ex)
                {
                    LogWarningThrottled("ui_trigger", "trigger '" + trigger.Id +
                        "' error: " + ex.GetType().Name + ": " + ex.Message);
                }

                if (open)
                    return trigger.Id;
            }

            return null;
        }

        private void EnsureEasterEggTexture()
        {
            if (easterEggTextureAttempted)
                return;
            easterEggTextureAttempted = true;

            try
            {
                Assembly assembly = Assembly.GetExecutingAssembly();
                byte[] data;
                using (Stream stream = assembly.GetManifestResourceStream(EasterEggResourceName))
                {
                    if (stream == null)
                    {
                        LogWarningThrottled("ui_asset", "embedded asset load failed (missing)");
                        return;
                    }

                    using (MemoryStream ms = new MemoryStream())
                    {
                        stream.CopyTo(ms);
                        data = ms.ToArray();
                    }
                }

                if (data == null || data.Length == 0)
                {
                    LogWarningThrottled("ui_asset", "embedded asset load failed (empty)");
                    return;
                }

                Texture2D tex = new Texture2D(2, 2, TextureFormat.RGBA32, false);
                if (!ImageConversion.LoadImage(tex, data, false))
                {
                    LogWarningThrottled("ui_asset", "embedded asset decode failed");
                    return;
                }

                tex.wrapMode = TextureWrapMode.Clamp;
                tex.filterMode = FilterMode.Bilinear;
                tex.hideFlags = HideFlags.HideAndDontSave;
                easterEggTexture = tex;
            }
            catch (Exception ex)
            {
                LogWarningThrottled("ui_asset", "embedded asset load error: " + ex.GetType().Name + ": " + ex.Message);
            }
        }

        private Rect GetEasterEggAreaRect()
        {
            if (overlayEverShown)
                return overlayRect;

            // The menu was never opened in this session: show the picture centered.
            float u = GetOverlayScale();
            float w = Mathf.Round(OverlayBaseWidth * u);
            float h = Mathf.Round((HeaderBaseHeight + GetTabContentHeight(activeTab) + FooterBaseHeight) * u);
            return new Rect((Screen.width - w) * 0.5f, (Screen.height - h) * 0.5f, w, h);
        }

        private Rect GetEasterEggScreenRect()
        {
            Rect area = GetEasterEggAreaRect();
            Texture2D tex = easterEggTexture;
            if (tex == null || tex.width <= 0 || tex.height <= 0 || area.width <= 0f || area.height <= 0f)
                return area;

            // Preserve the picture aspect ratio inside the menu area.
            float texAspect = (float)tex.width / (float)tex.height;
            float areaAspect = area.width / area.height;
            if (areaAspect > texAspect)
            {
                float w = area.height * texAspect;
                return new Rect(area.x + (area.width - w) * 0.5f, area.y, w, area.height);
            }

            float h = area.width / texAspect;
            return new Rect(area.x, area.y + (area.height - h) * 0.5f, area.width, h);
        }

        private static bool HasPlayerInputThisFrame()
        {
            Mouse mouse = Mouse.current;
            if (mouse != null)
            {
                if (mouse.leftButton.isPressed || mouse.rightButton.isPressed || mouse.middleButton.isPressed)
                    return true;
                if (mouse.leftButton.wasPressedThisFrame || mouse.rightButton.wasPressedThisFrame ||
                    mouse.middleButton.wasPressedThisFrame)
                    return true;
                if (mouse.delta.ReadValue().sqrMagnitude > 0.0001f)
                    return true;
                if (Mathf.Abs(mouse.scroll.ReadValue().y) > 0.01f)
                    return true;
            }

            Keyboard keyboard = Keyboard.current;
            if (keyboard != null && keyboard.anyKey.isPressed)
                return true;

            Gamepad gamepad = Gamepad.current;
            if (gamepad != null)
            {
                if (gamepad.buttonSouth.isPressed || gamepad.buttonNorth.isPressed ||
                    gamepad.buttonEast.isPressed || gamepad.buttonWest.isPressed ||
                    gamepad.leftShoulder.isPressed || gamepad.rightShoulder.isPressed ||
                    gamepad.leftStickButton.isPressed || gamepad.rightStickButton.isPressed ||
                    gamepad.startButton.isPressed || gamepad.selectButton.isPressed ||
                    gamepad.leftTrigger.isPressed || gamepad.rightTrigger.isPressed)
                    return true;
                if (gamepad.leftStick.ReadValue().sqrMagnitude > 0.04f ||
                    gamepad.rightStick.ReadValue().sqrMagnitude > 0.04f ||
                    gamepad.dpad.ReadValue().sqrMagnitude > 0.04f)
                    return true;
            }

            return false;
        }

        private void ResetEasterEggWindowState()
        {
            easterEggWindowOpen = false;
            easterEggWindowId = null;
            easterEggDismissedForWindow = false;
        }

        private void HideEasterEggSilently()
        {
            easterEggVisible = false;
        }

        private void UpdateEasterEggState()
        {
            try
            {
                bool enabled = settings != null && settings.enableEasterEggs;
                if (!enabled)
                {
                    if (easterEggVisible)
                        easterEggVisible = false;
                    ResetEasterEggWindowState();
                    nextEasterEggWindowScanTime = 0f;
                    easterEggScannedWindowId = null;
                    return;
                }

                EnsureEasterEggTexture();
                if (easterEggTexture == null)
                {
                    if (easterEggVisible)
                        easterEggVisible = false;
                    ResetEasterEggWindowState();
                    nextEasterEggWindowScanTime = 0f;
                    easterEggScannedWindowId = null;
                    return;
                }

                // Scene-wide FindObjectsOfType scans are expensive, so poll the
                // target windows at most once per 1.5 seconds and reuse the result.
                if (Time.unscaledTime >= nextEasterEggWindowScanTime)
                {
                    nextEasterEggWindowScanTime = Time.unscaledTime + EasterEggWindowScanInterval;
                    easterEggScannedWindowId = FindOpenEasterEggWindow();
                }

                string windowId = easterEggScannedWindowId;
                if (string.IsNullOrEmpty(windowId))
                {
                    if (easterEggVisible)
                    {
                        // The window closed while the picture was visible: start the
                        // cooldown from this moment; reopening the window must not
                        // reset it.
                        easterEggVisible = false;
                        easterEggCooldownUntil = Time.unscaledTime + EasterEggCooldownSeconds;
                    }
                    ResetEasterEggWindowState();
                    return;
                }

                if (!easterEggWindowOpen || !string.Equals(windowId, easterEggWindowId, StringComparison.Ordinal))
                {
                    if (easterEggVisible)
                    {
                        easterEggCooldownUntil = Time.unscaledTime + EasterEggCooldownSeconds;
                    }
                    easterEggWindowOpen = true;
                    easterEggWindowId = windowId;
                    easterEggIdleStart = Time.unscaledTime;
                    easterEggDismissedForWindow = false;
                    easterEggVisible = false;
                }

                if (easterEggVisible)
                {
                    // The picture stays until the player clicks its area; that click
                    // is absorbed by the input guard and starts the cooldown.
                    Mouse mouse = Mouse.current;
                    if (mouse != null && mouse.leftButton.wasPressedThisFrame)
                    {
                        Vector2 pointer = mouse.position.ReadValue();
                        Vector2 guiPoint = new Vector2(pointer.x, Screen.height - pointer.y);
                        if (GetEasterEggScreenRect().Contains(guiPoint))
                            DismissEasterEggByClick();
                    }
                    return;
                }

                // Already dismissed in this window instance: wait until the window is
                // closed and reopened (or until the next target window opens).
                if (easterEggDismissedForWindow)
                    return;

                if (HasPlayerInputThisFrame())
                    easterEggIdleStart = Time.unscaledTime;

                if (Time.unscaledTime - easterEggIdleStart >= EasterEggIdleSeconds &&
                    Time.unscaledTime >= easterEggCooldownUntil)
                {
                    ShowEasterEgg();
                }
            }
            catch (Exception ex)
            {
                LogGuiErrorThrottled(ex);
            }
        }

        private void ShowEasterEgg()
        {
            if (easterEggTexture == null)
                return;

            easterEggVisible = true;
            easterEggShownAt = Time.unscaledTime;
        }

        private void DismissEasterEggByClick()
        {
            easterEggVisible = false;
            easterEggDismissedForWindow = true;
            easterEggCooldownUntil = Time.unscaledTime + EasterEggCooldownSeconds;
        }

        private void DrawEasterEggOverlay()
        {
            if (!easterEggVisible || easterEggTexture == null)
                return;

            Event current = Event.current;
            if (current == null || current.type != EventType.Repaint)
                return;

            Rect rect = GetEasterEggScreenRect();
            if (rect.width <= 0f || rect.height <= 0f)
                return;

            // Synchronized with the menu transparency, but never more transparent
            // than 50% (alpha stays within 0.5..1.0).
            float targetAlpha = Mathf.Clamp(GetOpacityAlpha(), EasterEggMinAlpha, 1f);
            float elapsed = Mathf.Max(0f, Time.unscaledTime - easterEggShownAt);
            float progress = EasterEggFadeInSeconds <= 0f
                ? 1f
                : Mathf.Clamp01(elapsed / EasterEggFadeInSeconds);
            float alpha = targetAlpha * progress;

            Color prev = GUI.color;
            GUI.color = new Color(1f, 1f, 1f, alpha);
            try
            {
                GUI.DrawTexture(rect, easterEggTexture, ScaleMode.StretchToFill, true);
            }
            finally
            {
                GUI.color = prev;
            }
        }
    }
}
