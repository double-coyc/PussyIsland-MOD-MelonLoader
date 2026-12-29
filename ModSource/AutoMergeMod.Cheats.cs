using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using HarmonyLib;
using MelonLoader;
using UnityEngine;
using Il2CppBalancy;
using Il2CppBalancy.Core;
using Il2CppBalancy.Models;
using Il2CppPussyIsland.Core;
using Il2CppPussyIsland.Popups;
using Il2CppPussyIsland.Screens.MergeBoard;
using Il2CppPussyIsland.Services;
using Il2CppPussyIsland.Services.Analytics;

namespace AutoMergePlugin
{
    internal static class AnalyticsBlockPatch
    {
        public static bool BlockAndReturn()
        {
            return false;
        }
    }

    internal static class PlayerCachePatch
    {
        public static void Postfix(Player __instance)
        {
            if (__instance != null)
                AutoMergeMod.StorePlayerFromPatch(__instance);
        }
    }

    internal static class FreePurchaseBypass
    {
        public static bool Enabled;
        private static HarmonyLib.Harmony harmony;
        private const string HarmonyId = "pis.automerge.purchasebypass";

        public static void Init()
        {
            if (harmony == null)
                harmony = new HarmonyLib.Harmony(HarmonyId);
        }

        public static void SetEnabled(bool enabled)
        {
            try
            {
                if (enabled == Enabled)
                    return;

                if (harmony == null)
                    harmony = new HarmonyLib.Harmony(HarmonyId);

                if (enabled)
                {
                    Enabled = true;
                    harmony.PatchAll(typeof(FreePurchaseBypass));
                    MelonLogger.Msg("[PurchaseBypass] enabled");
                }
                else
                {
                    Enabled = false;
                    try
                    {
                        harmony.UnpatchSelf();
                    }
                    catch (Exception ex)
                    {
                        MelonLogger.Warning("[PurchaseBypass] unpatch error: " + ex.Message);
                    }
                    MelonLogger.Msg("[PurchaseBypass] disabled");
                }
            }
            catch (Exception ex)
            {
                MelonLogger.Error("[PurchaseBypass] toggle error: " + ex);
            }
        }

        [HarmonyPatch(typeof(API), "HardPurchase", new Type[]
        {
            typeof(Il2CppBalancy.Actions.BalancyProductInfo),
            typeof(Il2CppSystem.Action<bool, string>)
        })]
        [HarmonyPrefix]
        private static bool HardPurchase_Prefix(Il2CppBalancy.Actions.BalancyProductInfo productInfo,
            Il2CppSystem.Action<bool, string> callback)
        {
            if (!Enabled || productInfo == null)
                return true;

            try
            {
                string productId = productInfo.ProductId ?? "unknown";
                string receipt = "automerge_free_" + Guid.NewGuid().ToString("N");
                MelonLogger.Msg("[PurchaseBypass] free purchase: " + productId);

                PaymentInfo payment = new PaymentInfo
                {
                    ProductId = productId,
                    OrderId = receipt,
                    Receipt = receipt,
                    Currency = "USD",
                    Price = 0f,
                    PriceUSD = 0f
                };

                API.FinalizedHardPurchase((Il2CppBalancy.Actions.PurchaseResult)0, productInfo, payment,
                    (Il2CppSystem.Action<bool, bool>)null, false);

                if (callback != null)
                    callback.Invoke(true, string.Empty);

                return false;
            }
            catch (Exception ex)
            {
                MelonLogger.Error("[PurchaseBypass] error: " + ex);
                return true;
            }
        }
    }

    public partial class AutoMergeMod
    {
        private static AutoMergeMod instance;
        private static HarmonyLib.Harmony coreHarmony;
        private static Player cachedPlayer;

        private readonly Dictionary<int, float> questClaimCooldowns = new Dictionary<int, float>();
        private readonly Dictionary<int, int> questClaimAttempts = new Dictionary<int, int>();
        private float nextQuestClaimTime = 0f;

        public static void StorePlayerFromPatch(Player player)
        {
            if (player != null)
                cachedPlayer = player;
        }

        private static Player FindPlayer()
        {
            if (cachedPlayer != null)
                return cachedPlayer;

            try
            {
                CardPopup[] popups = UnityEngine.Object.FindObjectsOfType<CardPopup>(true);
                if (popups != null)
                {
                    for (int i = 0; i < popups.Length; i++)
                    {
                        CardPopup p = popups[i];
                        if (p != null && p.player != null)
                        {
                            cachedPlayer = p.player;
                            return cachedPlayer;
                        }
                    }
                }
            }
            catch
            {
            }

            try
            {
                BoardManager[] boards = UnityEngine.Object.FindObjectsOfType<BoardManager>(true);
                if (boards != null)
                {
                    for (int i = 0; i < boards.Length; i++)
                    {
                        BoardManager b = boards[i];
                        if (b != null && b.player != null)
                        {
                            cachedPlayer = b.player;
                            return cachedPlayer;
                        }
                    }
                }
            }
            catch
            {
            }

            try
            {
                QuestsPanel[] panels = UnityEngine.Object.FindObjectsOfType<QuestsPanel>(true);
                if (panels != null)
                {
                    for (int i = 0; i < panels.Length; i++)
                    {
                        QuestsPanel p = panels[i];
                        if (p != null && p.player != null)
                        {
                            cachedPlayer = p.player;
                            return cachedPlayer;
                        }
                    }
                }
            }
            catch
            {
            }

            return null;
        }

        private void InitializeHarmonyCheats()
        {
            instance = this;
            cachedPlayer = null;

            try
            {
                FreePurchaseBypass.Init();
                coreHarmony = new HarmonyLib.Harmony("pis.automerge.v2");

                int analyticsPatched = 0;
                analyticsPatched += PatchAnalyticsMethods(typeof(AnalyticsService), true);
                analyticsPatched += PatchAnalyticsMethods(typeof(Dev2devService), false);
                analyticsPatched += PatchAnalyticsMethods(typeof(SteamAnalytics), false);
                MelonLogger.Msg("Analytics blocked: " + analyticsPatched + " methods patched");

                try
                {
                    MethodInfo initMethod = AccessTools.Method(typeof(Player), "InitAsync");
                    if (initMethod != null)
                    {
                        coreHarmony.Patch(initMethod, postfix: new HarmonyMethod(typeof(PlayerCachePatch), nameof(PlayerCachePatch.Postfix)));
                        MelonLogger.Msg("player cache patch applied");
                    }
                    else
                    {
                        MelonLogger.Warning("player cache patch: Player.InitAsync not found");
                    }
                }
                catch (Exception ex)
                {
                    MelonLogger.Warning("player cache patch error: " + ex.Message);
                }
            }
            catch (Exception ex)
            {
                MelonLogger.Error("harmony init error: " + ex);
            }
        }

        private void UnpatchHarmonyCheats()
        {
            try
            {
                FreePurchaseBypass.SetEnabled(false);
            }
            catch (Exception ex)
            {
                MelonLogger.Warning("purchase unpatch error: " + ex.Message);
            }

            try
            {
                if (coreHarmony != null)
                    coreHarmony.UnpatchSelf();
            }
            catch (Exception ex)
            {
                MelonLogger.Warning("core unpatch error: " + ex.Message);
            }
        }

        private static int PatchAnalyticsMethods(Type type, bool analyticsService)
        {
            int patched = 0;
            if (type == null || coreHarmony == null)
                return 0;

            try
            {
                MethodInfo prefix = typeof(AnalyticsBlockPatch).GetMethod(nameof(AnalyticsBlockPatch.BlockAndReturn),
                    BindingFlags.Static | BindingFlags.Public);
                HarmonyMethod prefixMethod = new HarmonyMethod(prefix);
                MethodInfo[] methods = type.GetMethods(BindingFlags.DeclaredOnly | BindingFlags.Instance |
                    BindingFlags.Static | BindingFlags.Public);

                foreach (MethodInfo method in methods)
                {
                    if (method == null || method.IsSpecialName || method.ReturnType != typeof(void))
                        continue;

                    bool startsSend = method.Name.StartsWith("Send", StringComparison.Ordinal);
                    bool initOrSet = method.Name == "Init" || method.Name == "Set";
                    // AnalyticsService: only Send* methods (never Init/lifecycle).
                    // Dev2dev/SteamAnalytics: Send*, Init and Set.
                    if (analyticsService ? !startsSend : !(startsSend || initOrSet))
                        continue;

                    ParameterInfo[] parameters = method.GetParameters();
                    bool skip = false;
                    for (int i = 0; i < parameters.Length; i++)
                    {
                        if (SkipAnalyticsParam(parameters[i]))
                        {
                            skip = true;
                            break;
                        }
                    }
                    if (skip)
                        continue;

                    try
                    {
                        coreHarmony.Patch(method, prefix: prefixMethod);
                        patched++;
                    }
                    catch (Exception ex)
                    {
                        MelonLogger.Warning("Analytics patch fail " + type.Name + "." + method.Name + ": " + ex.Message);
                    }
                }
            }
            catch (Exception ex)
            {
                MelonLogger.Warning("Analytics patch error for " + type.Name + ": " + ex.Message);
            }

            return patched;
        }

        private static bool SkipAnalyticsParam(ParameterInfo parameter)
        {
            if (parameter == null)
                return false;

            Type pt = parameter.ParameterType;
            if (IsSkippedAnalyticsType(pt))
                return true;

            if (pt.IsGenericType)
            {
                Type[] args = pt.GetGenericArguments();
                for (int i = 0; i < args.Length; i++)
                {
                    if (IsSkippedAnalyticsType(args[i]))
                        return true;
                }
            }

            return false;
        }

        private static bool IsSkippedAnalyticsType(Type t)
        {
            if (t == null)
                return false;
            if (t.IsArray)
                return true;

            string full = t.FullName ?? string.Empty;
            return full.Contains("Il2CppInterop.Runtime.InteropTypes.Arrays") ||
                full.Contains("Il2CppReferenceArray") ||
                full.Contains("Il2CppStructArray") ||
                full.Contains("KeyValuePair");
        }

        private void TryAutoClaimQuests()
        {
            if (!settings.autoClaimQuests)
            {
                questClaimCooldowns.Clear();
                questClaimAttempts.Clear();
                nextQuestClaimTime = 0f;
                return;
            }

            float now = Time.unscaledTime;
            if (now < nextQuestClaimTime)
                return;
            nextQuestClaimTime = now + ScaledDelay(0.6f, 0.3f);

            try
            {
                QuestsPanel[] panels = UnityEngine.Object.FindObjectsOfType<QuestsPanel>(true);
                if (panels != null)
                {
                    for (int p = 0; p < panels.Length; p++)
                    {
                        QuestsPanel panel = panels[p];
                        if (panel == null)
                            continue;

                        var views = panel.shownViews;
                        if (views == null)
                            continue;

                        for (int i = 0; i < views.Count; i++)
                        {
                            QuestView view = views[i];
                            if (view == null)
                                continue;

                            Quest quest = view.quest;
                            if (quest == null)
                                continue;

                            bool canComplete = false;
                            try
                            {
                                canComplete = quest.CanComplete;
                            }
                            catch
                            {
                            }
                            if (!canComplete)
                                continue;

                            int viewId = view.GetInstanceID();
                            float cooldownUntil;
                            if (questClaimCooldowns.TryGetValue(viewId, out cooldownUntil) && now < cooldownUntil)
                                continue;

                            string difficulty = "?";
                            try
                            {
                                difficulty = quest.Difficulty.ToString();
                            }
                            catch
                            {
                            }

                            int attempts = 0;
                            questClaimAttempts.TryGetValue(viewId, out attempts);
                            attempts++;
                            questClaimAttempts[viewId] = attempts;
                            if (attempts > 6)
                            {
                                questClaimCooldowns[viewId] = now + 30f;
                                LogWarningThrottled("quest_claim_stuck_" + viewId,
                                    "quest claim stuck (" + difficulty + "), backing off 30s");
                                continue;
                            }

                            try
                            {
                                panel.OnCompleteClicked(view);
                                questClaimCooldowns[viewId] = now + ScaledDelay(0.4f, 0.2f);
                                nextQuestClaimTime = now + ScaledDelay(0.15f, 0.06f);
                                MelonLogger.Msg("quest claimed: " + difficulty +
                                    " panelActive=" + SafeActive(panel) + " attempt=" + attempts);
                            }
                            catch (Exception ex)
                            {
                                questClaimCooldowns[viewId] = now + 1f;
                                LogWarningThrottled("quest_claim_err_" + viewId,
                                    "quest claim error: " + ex.GetType().Name + ": " + ex.Message);
                            }

                            if (questClaimCooldowns.Count > 200)
                                questClaimCooldowns.Clear();
                            if (questClaimAttempts.Count > 200)
                                questClaimAttempts.Clear();
                            return;
                        }
                    }
                }

                TryClaimQuestsWithoutView();
            }
            catch (Exception ex)
            {
                LogWarningThrottled("quest_claim_scan",
                    "quest claim scan error: " + ex.GetType().Name + ": " + ex.Message);
            }
        }

        private static string SafeActive(UnityEngine.Object obj)
        {
            try
            {
                Behaviour b = obj as Behaviour;
                return b != null && b.isActiveAndEnabled ? "1" : "0";
            }
            catch
            {
                return "?";
            }
        }

        // Fallback for quests that are CanComplete but have no QuestView in any
        // QuestsPanel (for example, if the panel was never populated).
        private void TryClaimQuestsWithoutView()
        {
            QuestsService[] services = UnityEngine.Object.FindObjectsOfType<QuestsService>(true);
            if (services == null)
                return;

            for (int s = 0; s < services.Length; s++)
            {
                QuestsService svc = services[s];
                if (svc == null)
                    continue;

                var active = svc.quests;
                if (active == null)
                    continue;

                try
                {
                    var enumerator = active.GetEnumerator();
                    while (enumerator.MoveNext())
                    {
                        Quest quest = enumerator.Current;
                        if (quest == null)
                            continue;

                        bool canComplete = false;
                        try
                        {
                            canComplete = quest.CanComplete;
                        }
                        catch
                        {
                        }
                        if (!canComplete)
                            continue;

                        if (IsQuestShownInAnyPanel(quest))
                            continue;

                        int questId = QuestIdOf(quest);
                        float cooldownUntil;
                        if (questClaimCooldowns.TryGetValue(questId, out cooldownUntil) && Time.unscaledTime < cooldownUntil)
                            continue;

                        string difficulty = "?";
                        try
                        {
                            difficulty = quest.Difficulty.ToString();
                        }
                        catch
                        {
                        }

                        try
                        {
                            questClaimCooldowns[questId] = Time.unscaledTime + 1f;
                            nextQuestClaimTime = Time.unscaledTime + ScaledDelay(0.25f, 0.1f);
                            svc.CompleteQuest(quest);
                            MelonLogger.Msg("quest claimed via fallback: " + difficulty);

                            Player player = svc.player;
                            if (player == null)
                                player = FindPlayer();
                            if (player != null)
                            {
                                var rewards = quest.Rewards;
                                if (rewards != null && rewards.Length > 0)
                                {
                                    for (int r = 0; r < rewards.Length; r++)
                                    {
                                        RewardInfo reward = rewards[r];
                                        if (reward == null || reward.Count <= 0)
                                            continue;
                                        try
                                        {
                                            if (reward.CurrencyType == ResourceType.Item)
                                            {
                                                if (!string.IsNullOrEmpty(reward.Id))
                                                    player.AddBoxedReward(reward.Id, reward.Count);
                                            }
                                            else if (reward.CurrencyType != ResourceType.None)
                                            {
                                                player.AddRewardSilently(reward.CurrencyType, reward.Count,
                                                    (CurrencyAccrualSourceType)100, null);
                                            }
                                        }
                                        catch (Exception rex)
                                        {
                                            LogWarningThrottled("quest_fb_reward",
                                                "quest fallback reward error: " + rex.GetType().Name + ": " + rex.Message);
                                        }
                                    }
                                }
                            }
                        }
                        catch (Exception ex)
                        {
                            LogWarningThrottled("quest_claim_fallback",
                                "quest fallback error: " + ex.GetType().Name + ": " + ex.Message);
                        }
                        return;
                    }
                }
                catch (Exception ex)
                {
                    LogWarningThrottled("quest_claim_fb_scan",
                        "quest fallback scan error: " + ex.GetType().Name + ": " + ex.Message);
                }
            }
        }

        private static bool IsQuestShownInAnyPanel(Quest quest)
        {
            try
            {
                QuestsPanel[] panels = UnityEngine.Object.FindObjectsOfType<QuestsPanel>(true);
                if (panels == null)
                    return false;

                for (int p = 0; p < panels.Length; p++)
                {
                    QuestsPanel panel = panels[p];
                    if (panel == null)
                        continue;

                    var views = panel.shownViews;
                    if (views == null)
                        continue;

                    for (int i = 0; i < views.Count; i++)
                    {
                        QuestView view = views[i];
                        if (view != null && view.quest != null && view.quest.Pointer == quest.Pointer)
                            return true;
                    }
                }
            }
            catch
            {
            }

            return false;
        }

        private static int QuestIdOf(Quest quest)
        {
            if (quest == null)
                return 0;
            try
            {
                return (int)(quest.Pointer.ToInt64() & 0x7fffffff);
            }
            catch
            {
                return 0;
            }
        }
    }
}
