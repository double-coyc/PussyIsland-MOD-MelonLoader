using System;
using MelonLoader;
using UnityEngine;
using Il2CppBalancy.Models;
using Il2CppDG.Tweening;
using Il2CppPussyIsland.Screens.Main;
using Il2CppPussyIsland.Screens.MergeBoard;
using Il2CppPussyIsland.Services;
using Il2CppPussyIsland.World;

namespace AutoMergePlugin
{
    // Safe building auto-upgrade and optional animation completion.
    public partial class AutoMergeMod
    {
        private const float BuildingEffectFastDuration = 0.05f;

        private float nextBuildingCheckTime = 0f;
        private float nextBuildingDiagTime = 0f;
        private bool buildingSkipLogged = false;
        private bool tweenForceLogged = false;

        private void TryAutoUpgradeBuildings()
        {
            if (!settings.autoUpgradeBuildings)
                return;

            float now = Time.unscaledTime;
            if (now < nextBuildingCheckTime)
                return;
            nextBuildingCheckTime = now + ScaledDelay(0.8f, 0.4f);

            try
            {
                MainScreen[] screens = UnityEngine.Object.FindObjectsOfType<MainScreen>(true);
                if (screens == null || screens.Length == 0)
                    return;

                for (int s = 0; s < screens.Length; s++)
                {
                    MainScreen screen = screens[s];
                    if (screen == null || !screen.gameObject.activeInHierarchy)
                        continue;

                    // Wait until any completion / level-up sequence is finished.
                    if (screen.isCompletion)
                        continue;

                    Il2CppSystem.Threading.Tasks.TaskCompletionSource<bool> animCs = screen.comletionOrLevelUpCS;
                    if (animCs != null)
                    {
                        Il2CppSystem.Threading.Tasks.Task animTask = animCs.Task;
                        if (animTask != null && !animTask.IsCompleted)
                            continue;
                    }

                    LocationsService svc = screen.locationsService;
                    if (svc == null)
                        continue;

                    bool canAny;
                    try
                    {
                        canAny = svc.CanAnyUpgrade();
                    }
                    catch
                    {
                        continue;
                    }
                    if (!canAny)
                        continue;

                    BuildingView target = FindUpgradeTarget(svc);
                    if (target == null)
                        continue;

                    Player player = null;
                    try
                    {
                        player = svc.player;
                    }
                    catch
                    {
                    }
                    if (player == null)
                        player = FindPlayer();

                    if (!CanAffordUpgradeTarget(target, player, out string reason))
                    {
                        if (!buildingSkipLogged || now >= nextBuildingDiagTime)
                        {
                            buildingSkipLogged = true;
                            nextBuildingDiagTime = now + 10f;
                            MelonLogger.Msg("building upgrade skipped (" + target.Id + "): " + reason);
                        }
                        continue;
                    }

                    bool ok = false;
                    try
                    {
                        ok = svc.CompleteSubstage(target);
                    }
                    catch (Exception ex)
                    {
                        LogWarningThrottled("building_upgrade", "building upgrade error (" + target.Id + "): " +
                            ex.GetType().Name + ": " + ex.Message);
                        continue;
                    }

                    if (ok)
                    {
                        buildingSkipLogged = false;
                        SetStatus("Здание улучшено: " + target.LocalizedName);
                        MelonLogger.Msg("building upgraded: id=" + target.Id +
                            " completedInx=" + SafeBuildingCompletedInx(target) +
                            " stage=" + SafeBuildingStageText(target));
                    }
                    else if (now >= nextBuildingDiagTime)
                    {
                        nextBuildingDiagTime = now + 10f;
                        MelonLogger.Msg("building CompleteSubstage returned false (" + target.Id + ")");
                    }
                }
            }
            catch (Exception ex)
            {
                LogWarningThrottled("buildings_auto", "building automation error: " +
                    ex.GetType().Name + ": " + ex.Message);
            }
        }

        private static BuildingView FindUpgradeTarget(LocationsService svc)
        {
            if (svc == null)
                return null;

            BuildingView ready = null;
            try
            {
                ready = svc.SomeUpgradeReady;
            }
            catch
            {
            }
            if (IsBuildingUpgradeable(ready))
                return ready;

            try
            {
                var dict = svc.buildingsById;
                if (dict != null)
                {
                    foreach (var pair in dict)
                    {
                        BuildingView view = pair.Value;
                        if (IsBuildingUpgradeable(view))
                            return view;
                    }
                }
            }
            catch (Exception ex)
            {
                MelonLogger.Warning("building list error: " + ex.GetType().Name + ": " + ex.Message);
            }
            return null;
        }

        private static bool IsBuildingUpgradeable(BuildingView view)
        {
            if (view == null)
                return false;
            try
            {
                if (view.gameObject == null || !view.gameObject.activeInHierarchy)
                    return false;
                if (view.IsLocked || view.IsCompleted)
                    return false;
                return view.CanAnyUpgrade;
            }
            catch
            {
                return false;
            }
        }

        private static bool CanAffordUpgradeTarget(BuildingView target, Player player, out string reason)
        {
            reason = string.Empty;
            if (target == null)
            {
                reason = "target==null";
                return false;
            }
            if (player == null)
                return true;

            try
            {
                BuildingStageInfo info = target.CurrentStageInfo;
                var reqs = info.Requirements;
                if (reqs == null)
                    return true;

                var collected = info.CollectedRequirementsCounts;
                for (int i = 0; i < reqs.Length; i++)
                {
                    Il2CppPussyIsland.Core.RewardInfo req = reqs[i];
                    if (req == null)
                        continue;
                    ResourceType currency = req.CurrencyType;
                    if (currency == ResourceType.None || currency == ResourceType.Item)
                        continue;

                    int needed = req.Count;
                    if (collected != null && i < collected.Length)
                        needed -= collected[i];
                    if (needed <= 0)
                        continue;

                    int balance = player.GetResourceCount(currency);
                    if (balance < needed)
                    {
                        reason = currency + " balance " + balance + " < " + needed;
                        return false;
                    }
                }
            }
            catch (Exception ex)
            {
                reason = "resource check error: " + ex.GetType().Name + ": " + ex.Message;
                return false;
            }
            return true;
        }

        private static int SafeBuildingCompletedInx(BuildingView view)
        {
            try
            {
                return view.CompletedInx;
            }
            catch
            {
                return -1;
            }
        }

        private static string SafeBuildingStageText(BuildingView view)
        {
            try
            {
                BuildingStageInfo info = view.CurrentStageInfo;
                return info.completedSubStagesCount + "/" + info.allSubStagesCount;
            }
            catch
            {
                return "?";
            }
        }

        private void TryDisableAnimations()
        {
            if (!settings.disableAnimations)
            {
                tweenForceLogged = false;
                return;
            }

            float now = Time.unscaledTime;
            if (now < nextAnimationForceTime)
                return;
            nextAnimationForceTime = now + 0.05f;

            try
            {
                int completed = 0;
                GridItemView[] views = UnityEngine.Object.FindObjectsOfType<GridItemView>();
                if (views != null)
                {
                    for (int i = 0; i < views.Length; i++)
                    {
                        GridItemView view = views[i];
                        if (view == null)
                            continue;

                        Tween tween = null;
                        try
                        {
                            tween = view.moveTween;
                        }
                        catch
                        {
                        }
                        if (tween == null)
                            continue;

                        try
                        {
                            if (TweenExtensions.IsActive(tween))
                            {
                                TweenExtensions.Complete(tween, true);
                                completed++;
                            }
                        }
                        catch (Exception ex)
                        {
                            LogWarningThrottled("tween_force_item", "tween complete error: " +
                                ex.GetType().Name + ": " + ex.Message);
                        }
                    }
                }

                CompletionEffectsView[] effects = UnityEngine.Object.FindObjectsOfType<CompletionEffectsView>(true);
                if (effects != null)
                {
                    for (int i = 0; i < effects.Length; i++)
                    {
                        CompletionEffectsView effect = effects[i];
                        if (effect != null && effect.effectDurationSec > BuildingEffectFastDuration)
                            effect.effectDurationSec = BuildingEffectFastDuration;
                    }
                }

                if (completed > 0 && !tweenForceLogged)
                {
                    tweenForceLogged = true;
                    MelonLogger.Msg("animations: completed " + completed + " move tween(s)");
                }
            }
            catch (Exception ex)
            {
                LogWarningThrottled("anim_force", "animation force error: " +
                    ex.GetType().Name + ": " + ex.Message);
            }
        }
    }
}
