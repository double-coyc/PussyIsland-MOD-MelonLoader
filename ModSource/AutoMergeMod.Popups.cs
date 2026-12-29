using System;
using System.Collections.Generic;
using MelonLoader;
using UnityEngine;
using Il2CppPussyIsland.Game.Popups;
using Il2CppPussyIsland.Popups;
using Il2CppPussyIsland.Services.UI;

namespace AutoMergePlugin
{
    // Automatic closing of paid/advertising offer popups that block the game.
    public partial class AutoMergeMod
    {
        private const float OfferPopupRetryBaseDelay = 1.2f;
        private const float OfferPopupRetryMinDelay = 0.5f;
        private const float UiBlockerStuckBaseSeconds = 2.0f;
        private const float UiBlockerStuckMinSeconds = 0.8f;

        private float nextPopupScanTime = 0f;
        private readonly Dictionary<int, int> popupCloseAttempts = new Dictionary<int, int>();
        private readonly Dictionary<int, float> popupCloseNextTime = new Dictionary<int, float>();
        private float blockerBlockedSince = -1f;
        private float lastOfferPopupSeenTime = -1f;
        private bool uiBlockerUnblockLogged = false;

        private void TryAutoCloseOfferPopups()
        {
            if (settings == null || !settings.autoCloseOffers)
            {
                if (popupCloseAttempts.Count > 0)
                {
                    popupCloseAttempts.Clear();
                    popupCloseNextTime.Clear();
                }
                blockerBlockedSince = -1f;
                lastOfferPopupSeenTime = -1f;
                uiBlockerUnblockLogged = false;
                return;
            }

            float now = Time.unscaledTime;
            if (now < nextPopupScanTime)
                return;
            nextPopupScanTime = now + ScaledDelay(0.8f, 0.4f);

            try
            {
                PopupBase[] popups = UnityEngine.Object.FindObjectsOfType<PopupBase>(true);
                bool anyOfferPopup = false;
                HashSet<int> seenIds = null;

                if (popups != null && popups.Length > 0)
                {
                    for (int i = 0; i < popups.Length; i++)
                    {
                        PopupBase popup = popups[i];
                        if (!IsAutoCloseOfferPopup(popup))
                            continue;

                        anyOfferPopup = true;
                        int id;
                        try
                        {
                            id = popup.GetInstanceID();
                        }
                        catch
                        {
                            continue;
                        }

                        if (seenIds == null)
                            seenIds = new HashSet<int>();
                        seenIds.Add(id);

                        int attempts;
                        if (!popupCloseAttempts.TryGetValue(id, out attempts))
                        {
                            attempts = 0;
                            popupCloseAttempts[id] = 0;
                            // Let the popup finish its open animation before closing.
                            popupCloseNextTime[id] = now + ScaledDelay(0.8f, 0.25f);
                        }

                        float nextAt;
                        if (!popupCloseNextTime.TryGetValue(id, out nextAt))
                            nextAt = now;
                        if (now < nextAt)
                            continue;

                        attempts++;
                        popupCloseAttempts[id] = attempts;
                        popupCloseNextTime[id] = now + ScaledDelay(OfferPopupRetryBaseDelay, OfferPopupRetryMinDelay);

                        string name = SafePopupName(popup);
                        string type = SafePopupTypeName(popup);
                        string action;
                        bool ok;
                        try
                        {
                            ok = TryCloseOfferPopup(popup, id, attempts, out action);
                        }
                        catch (Exception ex)
                        {
                            action = "error:" + ex.GetType().Name;
                            ok = false;
                            LogWarningThrottled("offer_popup_close_" + id,
                                "offer popup close error (" + name + "): " + ex.GetType().Name + ": " + ex.Message);
                        }

                        MelonLogger.Msg("offer popup auto-close: " + name + " type=" + type +
                            " attempt=" + attempts + " action=" + action + " ok=" + ok +
                            " uiBlocked=" + SafeIsUiBlocked() + " screensBusy=" + SafeBusyScreens());

                        if (ok)
                            SetStatus("Закрыто окно-оффер: " + name);
                    }
                }

                // A stuck global UI blocker makes every raycast fail, so the popup can
                // neither be closed nor bought by normal clicks. Detect that deadlock
                // while an offer popup is on screen and drop the blocker.
                try
                {
                    if (anyOfferPopup)
                        lastOfferPopupSeenTime = now;
                    // While an offer popup is genuinely on screen the game may block
                    // the background UI on purpose. Only drop the blocker when the
                    // popup is already gone but the blocker stayed behind.
                    bool blockerRelevant = !anyOfferPopup &&
                        (lastOfferPopupSeenTime > 0f && now - lastOfferPopupSeenTime <= 5f);
                    UIBlocker blocker = UIBlocker.Instance;
                    if (blocker != null && blockerRelevant && blocker.IsUIBlocked)
                    {
                        if (blockerBlockedSince < 0f)
                            blockerBlockedSince = now;
                        else if (now - blockerBlockedSince >= ScaledDelay(UiBlockerStuckBaseSeconds, UiBlockerStuckMinSeconds))
                        {
                            blockerBlockedSince = -1f;
                            MelonLogger.Msg("UIBlocker stuck with offer popup -> UnblockUI()");
                            blocker.UnblockUI();
                            if (!uiBlockerUnblockLogged)
                            {
                                uiBlockerUnblockLogged = true;
                                SetStatus("Снята блокировка UI (зависший попап)");
                            }
                        }
                    }
                    else
                    {
                        blockerBlockedSince = -1f;
                    }
                }
                catch (Exception ex)
                {
                    LogWarningThrottled("offer_popup_blocker",
                        "UIBlocker check error: " + ex.GetType().Name + ": " + ex.Message);
                }

                // Forget popups that are no longer on screen.
                if (popupCloseAttempts.Count > 0)
                {
                    List<int> stale = null;
                    foreach (KeyValuePair<int, int> pair in popupCloseAttempts)
                    {
                        if (seenIds == null || !seenIds.Contains(pair.Key))
                        {
                            if (stale == null)
                                stale = new List<int>();
                            stale.Add(pair.Key);
                        }
                    }
                    if (stale != null)
                    {
                        for (int i = 0; i < stale.Count; i++)
                        {
                            popupCloseAttempts.Remove(stale[i]);
                            popupCloseNextTime.Remove(stale[i]);
                        }
                    }
                }
            }
            catch (Exception ex)
            {
                LogWarningThrottled("offer_popup_auto", "offer popup automation error: " +
                    ex.GetType().Name + ": " + ex.Message);
            }
        }

        private static bool IsAutoCloseOfferPopup(PopupBase popup)
        {
            if (popup == null)
                return false;

            try
            {
                GameObject go = popup.gameObject;
                if (go == null || !go.activeInHierarchy)
                    return false;
            }
            catch
            {
                return false;
            }

            // OfferPopupRestoreBroken gives a free claim for a broken purchase; keep it.
            if (popup is OfferPopupRestoreBroken)
                return false;

            // Only popups with a real, native close handler (the same one bound to
            // the X button). Startup chain/clicker popups have no close handler and
            // are driven by their own ShowAndClose flow - forcing them closed breaks
            // the main screen input, so they must not be touched.
            return popup is OfferPopup || popup is FirstPurchasePopup || popup is OfferGroupOnePopup;
        }

        private static bool TryCloseOfferPopup(PopupBase popup, int id, int attempt, out string action)
        {
            action = "none";
            if (popup == null)
                return false;

            // Use only the game's own close handlers (the same ones bound to the
            // visible X button). Never bypass them with ScreenBase.ClosePopup(),
            // PopupBase.Close() or SetActive(false): that leaves the game's popup
            // flow stuck and blocks main-screen windows.
            OfferPopup offer = popup as OfferPopup;
            if (offer != null && !(offer is OfferPopupRestoreBroken))
            {
                if (attempt == 1)
                {
                    action = "OfferPopup.OnCloseBtn";
                    offer.OnCloseBtn();
                    return true;
                }
                ReleaseOfferWaiters(popup);
                action = "OfferPopup.OnCloseBtn(retry)";
                offer.OnCloseBtn();
                return true;
            }

            FirstPurchasePopup first = popup as FirstPurchasePopup;
            if (first != null)
            {
                action = attempt == 1 ? "FirstPurchasePopup.OnCloseBtn" : "FirstPurchasePopup.OnCloseBtn(retry)";
                first.OnCloseBtn();
                return true;
            }

            OfferGroupOnePopup group = popup as OfferGroupOnePopup;
            if (group != null)
            {
                if (attempt == 1)
                {
                    action = "OfferGroupOnePopup.ClosePopup";
                    group.ClosePopup();
                    return true;
                }
                ReleaseOfferWaiters(popup);
                action = "OfferGroupOnePopup.ClosePopup(retry)";
                group.ClosePopup();
                return true;
            }

            action = "skip:no-native-close";
            return false;
        }

        private static void ReleaseOfferWaiters(PopupBase popup)
        {
            try
            {
                OfferPopup offer = popup as OfferPopup;
                if (offer != null)
                {
                    offer.isBuying = false;
                    offer.releaseShowAndClose = true;
                    if (offer.doneCS != null)
                        offer.doneCS.TrySetResult(false);
                }
            }
            catch
            {
            }

            try
            {
                OfferGroupOnePopup group = popup as OfferGroupOnePopup;
                if (group != null)
                {
                    group.closing = true;
                    if (group.done != null)
                        group.done.TrySetResult(false);
                }
            }
            catch
            {
            }
        }

        private static ScreenBase FindScreenOwningPopup(int popupId)
        {
            try
            {
                ScreenBase[] screens = UnityEngine.Object.FindObjectsOfType<ScreenBase>(true);
                if (screens == null)
                    return null;

                for (int i = 0; i < screens.Length; i++)
                {
                    ScreenBase screen = screens[i];
                    if (screen == null || !screen.gameObject.activeInHierarchy)
                        continue;

                    PopupBase shown = null;
                    try
                    {
                        shown = screen.shownPopup;
                    }
                    catch
                    {
                    }
                    if (shown == null)
                        continue;

                    try
                    {
                        if (shown.GetInstanceID() == popupId)
                            return screen;
                    }
                    catch
                    {
                    }
                }
            }
            catch
            {
            }
            return null;
        }

        private static string SafePopupName(PopupBase popup)
        {
            try
            {
                return popup.GetType().Name;
            }
            catch
            {
                return "?";
            }
        }

        private static string SafePopupTypeName(PopupBase popup)
        {
            try
            {
                return popup.Type.ToString();
            }
            catch
            {
                return "?";
            }
        }

        private static string SafeBusyScreens()
        {
            try
            {
                ScreenBase[] screens = UnityEngine.Object.FindObjectsOfType<ScreenBase>(true);
                if (screens == null || screens.Length == 0)
                    return "none";

                string busy = "";
                for (int i = 0; i < screens.Length; i++)
                {
                    ScreenBase screen = screens[i];
                    if (screen == null || !screen.gameObject.activeInHierarchy)
                        continue;

                    bool isBusy = false;
                    try
                    {
                        isBusy = screen.IsAnyPopupShown || screen.shownPopup != null;
                    }
                    catch
                    {
                    }
                    if (!isBusy)
                        continue;

                    if (busy.Length > 0)
                        busy += ",";
                    try
                    {
                        busy += screen.GetType().Name;
                    }
                    catch
                    {
                        busy += "?";
                    }
                }
                return busy.Length > 0 ? busy : "none";
            }
            catch
            {
                return "err";
            }
        }

        private static string SafeIsUiBlocked()
        {
            try
            {
                UIBlocker blocker = UIBlocker.Instance;
                return blocker != null ? blocker.IsUIBlocked.ToString() : "n/a";
            }
            catch
            {
                return "err";
            }
        }
    }
}
