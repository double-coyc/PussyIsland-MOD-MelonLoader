using System;
using System.Collections.Generic;
using MelonLoader;
using UnityEngine;
using Il2CppBalancy.Models;
using Il2CppPussyIsland.Popups;
using Il2CppPussyIsland.Services;
using Il2CppPussyIsland.Services.Analytics;

namespace AutoMergePlugin
{
    public partial class AutoMergeMod
    {
        public sealed class ResourceDef
        {
            public readonly ResourceType Type;
            public readonly string Key;
            public readonly string Label;
            public readonly int Cap;

            public ResourceDef(ResourceType type, string label, int cap)
            {
                Type = type;
                Key = type.ToString();
                Label = label;
                Cap = cap;
            }
        }

        public const int DollarsCap = 1000000;
        public const int CurrencyCap = 100000;
        public const int BasicResourceCap = 10;

        private static readonly ResourceDef[] ResourceDefs = new ResourceDef[]
        {
            new ResourceDef(ResourceType.Dollars, "Доллары", DollarsCap),
            new ResourceDef(ResourceType.Crystal, "Кристаллы", CurrencyCap),
            new ResourceDef(ResourceType.Energy, "Энергия", CurrencyCap),
            new ResourceDef(ResourceType.Coins, "Монеты", CurrencyCap),
            new ResourceDef(ResourceType.ChatEnergy, "Энергия ответов", CurrencyCap),
            new ResourceDef(ResourceType.CastingCoins, "Монеты кастинга", CurrencyCap),
            new ResourceDef(ResourceType.WheelPoints, "Очки колеса", CurrencyCap),
            new ResourceDef(ResourceType.EventCurrency, "Валюта события", CurrencyCap),
            new ResourceDef(ResourceType.BattlePassPoints, "Очки Battle Pass", CurrencyCap),
            new ResourceDef(ResourceType.QuestEventCurrency, "Квест-валюта", CurrencyCap),
            new ResourceDef(ResourceType.MergeEventCoins, "Монеты ивента", CurrencyCap),
            new ResourceDef(ResourceType.MergeEventExp, "Опыт ивента", CurrencyCap),
            new ResourceDef(ResourceType.Wood, "Доски", BasicResourceCap),
            new ResourceDef(ResourceType.Concrete, "Бетон", BasicResourceCap),
            new ResourceDef(ResourceType.Bricks, "Кирпичи", BasicResourceCap),
            new ResourceDef(ResourceType.Screws, "Болты", BasicResourceCap)
        };

        private readonly Dictionary<string, string> resourceAmountBuffers = new Dictionary<string, string>();
        private readonly Dictionary<string, float> nextResourceWarnTimes = new Dictionary<string, float>();
        private float nextResourcesTime = 0f;

        private void RebuildResourceBuffers()
        {
            resourceAmountBuffers.Clear();
            for (int i = 0; i < ResourceDefs.Length; i++)
            {
                ResourceDef def = ResourceDefs[i];
                ResourceSetting rs = GetResourceSetting(draftSettings, def.Key);
                int amount = Math.Max(0, Math.Min(rs.amount, def.Cap));
                resourceAmountBuffers[def.Key] = amount.ToString();
            }
        }

        private static bool TryParseNonNegativeInt(string text, out int value)
        {
            value = 0;
            if (string.IsNullOrEmpty(text))
                return false;
            return int.TryParse(text.Trim(), out value) && value >= 0;
        }

        private void CommitResourceBuffers()
        {
            for (int i = 0; i < ResourceDefs.Length; i++)
            {
                ResourceDef def = ResourceDefs[i];
                string text;
                if (!resourceAmountBuffers.TryGetValue(def.Key, out text))
                    continue;

                int value;
                if (!TryParseNonNegativeInt(text, out value))
                    continue;

                if (value > def.Cap)
                    value = def.Cap;

                ResourceSetting rs = GetResourceSetting(draftSettings, def.Key);
                rs.amount = value;
            }
        }

        private int GetResourceAmountFromBuffer(ResourceDef def, out bool valid)
        {
            string text;
            if (!resourceAmountBuffers.TryGetValue(def.Key, out text))
            {
                valid = false;
                return 0;
            }

            int value;
            valid = TryParseNonNegativeInt(text, out value);
            if (!valid)
                return 0;
            if (value > def.Cap)
                value = def.Cap;
            return value;
        }

        private int GrantResource(ResourceDef def, int amount)
        {
            if (def == null || amount <= 0)
                return 0;

            Player player = FindPlayer();
            if (player == null)
                return 0;

            try
            {
                int current = player.GetResourceCount(def.Type);
                int allowed = def.Cap - current;
                if (allowed <= 0)
                    return 0;

                int add = Math.Min(amount, allowed);
                if (add <= 0)
                    return 0;

                bool ok = false;
                try
                {
                    player.AddResourcesDebug(def.Type, add, (CurrencyAccrualSourceType)100);
                    ok = true;
                }
                catch (Exception ex)
                {
                    LogWarningThrottled("grant_debug_" + def.Key,
                        "AddResourcesDebug(" + def.Key + ") error: " + ex.GetType().Name + ": " + ex.Message);
                }

                if (!ok)
                {
                    try
                    {
                        player.AddCurrencySilently(def.Type, add, (CurrencyAccrualSourceType)100);
                        ok = true;
                    }
                    catch (Exception ex)
                    {
                        LogWarningThrottled("grant_silent_" + def.Key,
                            "AddCurrencySilently(" + def.Key + ") error: " + ex.GetType().Name + ": " + ex.Message);
                    }
                }

                if (!ok)
                    return 0;

                int now = player.GetResourceCount(def.Type);
                MelonLogger.Msg("grant " + def.Key + " +" + add + " (" + current + " -> " + now + ", cap " + def.Cap + ")");
                return now - current;
            }
            catch (Exception ex)
            {
                LogWarningThrottled("grant_" + def.Key,
                    "grant " + def.Key + " error: " + ex.GetType().Name + ": " + ex.Message);
                return 0;
            }
        }

        private void TryMaintainResources()
        {
            float now = Time.unscaledTime;
            if (now < nextResourcesTime)
                return;
            nextResourcesTime = now + ScaledDelay(0.5f, 0.1f);

            if (!settings.autoResources)
                return;

            Player player = FindPlayer();
            if (player == null)
                return;

            for (int i = 0; i < ResourceDefs.Length; i++)
            {
                ResourceDef def = ResourceDefs[i];
                ResourceSetting rs;
                if (settings.resources == null || !settings.resources.TryGetValue(def.Key, out rs) || rs == null || !rs.keep)
                    continue;

                int target = Math.Max(0, Math.Min(rs.amount, def.Cap));
                if (target <= 0)
                    continue;

                int current = 0;
                try
                {
                    current = player.GetResourceCount(def.Type);
                }
                catch (Exception ex)
                {
                    LogWarningThrottled("res_count_" + def.Key,
                        "GetResourceCount(" + def.Key + ") error: " + ex.GetType().Name + ": " + ex.Message);
                    continue;
                }

                if (current >= target)
                    continue;

                int before = current;
                int added = GrantResource(def, target - current);
                if (added <= 0)
                {
                    float warnAt;
                    if (!nextResourceWarnTimes.TryGetValue(def.Key, out warnAt) || now >= warnAt)
                    {
                        nextResourceWarnTimes[def.Key] = now + 10f;
                        MelonLogger.Warning("maintain " + def.Key + " failed: current=" + before + " target=" + target);
                    }
                    continue;
                }

                int after = before + added;
                if (after < target)
                {
                    // Balance did not reach the target in one call; retry next tick.
                    continue;
                }
            }
        }

        private bool TryCollectResourceInfo(out int slotPrice, out ResourceType priceCurrency, out int crystalBalance,
            out int commonSlots, out int commonUsed, out int genSlots, out int genUsed)
        {
            slotPrice = 0;
            priceCurrency = ResourceType.Crystal;
            crystalBalance = 0;
            commonSlots = 0;
            commonUsed = 0;
            genSlots = 0;
            genUsed = 0;

            try
            {
                if (!EnsureBoard() || cachedBoard.boardHandler == null)
                    return false;

                var bh = cachedBoard.boardHandler;
                slotPrice = bh.GetSlotPrice();
                priceCurrency = InventoryItemsTab.SlotPriceCurrency;

                Player player = FindPlayer();
                if (player != null)
                    crystalBalance = player.GetResourceCount(priceCurrency);

                var common = bh.commonInventorySlots;
                if (common != null)
                {
                    commonSlots = common.Count;
                    for (int i = 0; i < common.Count; i++)
                    {
                        var dto = common[i];
                        if (dto != null && !string.IsNullOrEmpty(dto.Id))
                            commonUsed++;
                    }
                }

                var gens = bh.generatorInventorySlots;
                if (gens != null)
                {
                    genSlots = gens.Count;
                    for (int i = 0; i < gens.Count; i++)
                    {
                        var dto = gens[i];
                        if (dto != null && !string.IsNullOrEmpty(dto.Id))
                            genUsed++;
                    }
                }

                return true;
            }
            catch (Exception ex)
            {
                LogWarningThrottled("res_info", "inventory info error: " + ex.GetType().Name + ": " + ex.Message);
                return false;
            }
        }
    }
}
