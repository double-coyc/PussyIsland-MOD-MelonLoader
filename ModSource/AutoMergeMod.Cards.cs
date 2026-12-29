using System;
using System.Collections.Generic;
using MelonLoader;
using UnityEngine;
using Il2CppBalancy.Models;
using Il2CppInterop.Runtime.InteropTypes.Arrays;
using Il2CppPussyIsland.Popups;
using Il2CppPussyIsland.Screens.MergeBoard;
using Il2CppPussyIsland.Services;
using Il2CppPussyIsland.Services.Characters;

namespace AutoMergePlugin
{
    public partial class AutoMergeMod
    {
        public sealed class CardListEntry
        {
            public string Id;
            public string DisplayName;
        }

        private readonly List<CardListEntry> cardListEntries = new List<CardListEntry>();
        private Il2CppSystem.Collections.Generic.Dictionary<string, Character> cachedCharactersDict;
        private readonly Dictionary<string, float> cardBackoffUntil = new Dictionary<string, float>();
        private float nextCardCheckTime = 0f;
        private float nextCardCacheTime = 0f;

        private CharactersService GetCharactersService()
        {
            try
            {
                if (cachedBoard != null && cachedBoard.charactersService != null)
                    return cachedBoard.charactersService;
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
                        if (b != null && b.charactersService != null)
                            return b.charactersService;
                    }
                }
            }
            catch (Exception ex)
            {
                LogWarningThrottled("cards_svc", "characters service lookup error: " + ex.GetType().Name + ": " + ex.Message);
            }

            return null;
        }

        private void UpdateCardCache(bool force)
        {
            float now = Time.unscaledTime;
            if (!force && now < nextCardCacheTime)
                return;
            nextCardCacheTime = now + 3f;

            try
            {
                CharactersService svc = GetCharactersService();
                if (svc == null)
                {
                    cachedCharactersDict = null;
                    cardListEntries.Clear();
                    return;
                }

                var dict = svc.charactersById;
                if (dict == null)
                {
                    cachedCharactersDict = null;
                    cardListEntries.Clear();
                    return;
                }

                if (!force && cachedCharactersDict != null && cachedCharactersDict.Pointer == dict.Pointer &&
                    cardListEntries.Count == dict.Count)
                    return;

                cachedCharactersDict = dict;
                cardListEntries.Clear();
                foreach (var pair in dict)
                {
                    if (string.IsNullOrEmpty(pair.Key))
                        continue;

                    Character ch = pair.Value;
                    if (ch == null)
                        continue;

                    string display = pair.Key;
                    try
                    {
                        string localized = ch.LocalizedName;
                        if (!string.IsNullOrEmpty(localized))
                            display = localized + " (" + pair.Key + ")";
                    }
                    catch
                    {
                    }

                    CardListEntry entry = new CardListEntry();
                    entry.Id = pair.Key;
                    entry.DisplayName = display;
                    cardListEntries.Add(entry);
                }

                cardListEntries.Sort(delegate (CardListEntry a, CardListEntry b)
                {
                    return string.Compare(a.DisplayName, b.DisplayName, StringComparison.OrdinalIgnoreCase);
                });
            }
            catch (Exception ex)
            {
                LogWarningThrottled("cards_cache", "card cache error: " + ex.GetType().Name + ": " + ex.Message);
            }
        }

        private Character GetCharacterById(string id)
        {
            if (string.IsNullOrEmpty(id) || cachedCharactersDict == null)
                return null;
            try
            {
                if (cachedCharactersDict.ContainsKey(id))
                    return cachedCharactersDict[id];
            }
            catch
            {
            }
            return null;
        }

        private static int GetMaxDisplayLevel(Character ch)
        {
            try
            {
                if (ch != null)
                {
                    var cfg = ch.balancyConfig;
                    if (cfg != null)
                    {
                        Il2CppStructArray<int> arr = cfg.LevelUpCopies;
                        if (arr != null && arr.Length > 0)
                            return arr.Length;
                    }
                }
            }
            catch
            {
            }
            return CardMaxDisplayFallback;
        }

        private static int GetEffectiveCardTarget(ModSettings s, string id)
        {
            if (s == null)
                return 0;
            int t;
            if (s.cardTargets != null && !string.IsNullOrEmpty(id) && s.cardTargets.TryGetValue(id, out t))
                return t;
            return s.cardTargetDefault;
        }

        private void UpdateCardListForUi()
        {
            UpdateCardCache(false);
        }

        private void TryAutoUpgradeCards()
        {
            float now = Time.unscaledTime;
            if (now < nextCardCheckTime)
                return;
            nextCardCheckTime = now + ScaledDelay(0.4f, 0.15f);

            UpdateCardCache(false);

            if (!settings.autoUpgradeCards)
                return;

            var dict = cachedCharactersDict;
            if (dict == null)
                return;

            Player player = FindPlayer();
            if (player == null)
                return;

            int processed = 0;
            bool changed = false;

            try
            {
                foreach (var pair in dict)
                {
                    Character ch = pair.Value;
                    if (ch == null)
                        continue;

                    string id = pair.Key;
                    if (string.IsNullOrEmpty(id))
                    {
                        try
                        {
                            id = ch.Id;
                        }
                        catch
                        {
                        }
                    }
                    if (string.IsNullOrEmpty(id))
                        continue;

                    int targetDisplay = GetEffectiveCardTarget(settings, id);
                    if (targetDisplay <= 0)
                        continue;

                    float backoff;
                    if (cardBackoffUntil.TryGetValue(id, out backoff) && now < backoff)
                        continue;

                    int maxDisplay = GetMaxDisplayLevel(ch);
                    if (targetDisplay > maxDisplay)
                        targetDisplay = maxDisplay;
                    if (targetDisplay <= 0)
                        continue;

                    int curDisplay = 0;
                    try
                    {
                        curDisplay = ch.CurrentLevel;
                    }
                    catch
                    {
                        continue;
                    }

                    if (targetDisplay <= curDisplay)
                    {
                        cardBackoffUntil.Remove(id);
                        continue;
                    }

                    bool cardChanged;
                    if (settings.cardMode == 2)
                        cardChanged = ApplyCardInstant(ch, id, targetDisplay);
                    else
                        cardChanged = ApplyCardWithUpgrade(ch, id, targetDisplay, player);

                    if (cardChanged)
                    {
                        changed = true;
                        processed++;
                        cardBackoffUntil.Remove(id);
                    }
                }
            }
            catch (Exception ex)
            {
                LogWarningThrottled("cards_iter", "cards iter error: " + ex.GetType().Name + ": " + ex.Message);
            }

            if (changed)
            {
                try
                {
                    if (cachedBoard != null && cachedBoard.isActiveAndEnabled)
                        cachedBoard.CalculateCardEffects();
                }
                catch (Exception ex)
                {
                    LogWarningThrottled("cards_effects", "card effects error: " + ex.GetType().Name + ": " + ex.Message);
                }

                RefreshOpenCardPopups();
                MelonLogger.Msg("cards updated: count=" + processed + " mode=" + settings.cardMode);
            }
        }

        // Mode 1: give missing copies for the levels we can afford, then call
        // Character.Upgrade() step by step while coins/copies allow.
        private bool ApplyCardWithUpgrade(Character ch, string id, int targetDisplay, Player player)
        {
            try
            {
                var cfg = ch.balancyConfig;
                if (cfg == null)
                    return false;

                Il2CppStructArray<int> copiesArr = cfg.LevelUpCopies;
                Il2CppStructArray<int> coinsArr = cfg.LevelUpCoins;
                if (copiesArr == null || coinsArr == null)
                    return false;

                int curData = ch.data.Level;
                int targetData = targetDisplay - 1;
                if (targetData > copiesArr.Length - 1)
                    targetData = copiesArr.Length - 1;
                if (targetData > coinsArr.Length - 1)
                    targetData = coinsArr.Length - 1;
                if (curData < 0 || curData >= targetData)
                    return false;

                int coins = player.GetResourceCount(ResourceType.Coins);
                long sumCoins = 0;
                int affordable = curData;
                for (int d = curData + 1; d <= targetData; d++)
                {
                    int c = coinsArr[d];
                    if (c < 0)
                        c = 0;
                    if (sumCoins + c > coins)
                        break;
                    sumCoins += c;
                    affordable = d;
                }

                if (affordable <= curData)
                {
                    int nextPrice = coinsArr[curData + 1];
                    LogThrottled("card_coins_" + id,
                        "card " + id + ": not enough coins for next level (have " + coins + ", price " + nextPrice + ")",
                        15f);
                    cardBackoffUntil[id] = Time.unscaledTime + 2f;
                    return false;
                }

                long needCopies = 0;
                for (int d = curData + 1; d <= affordable; d++)
                    needCopies += Math.Max(0, copiesArr[d]);

                int have = ch.CurrentLevelCopies;
                if (have < 0)
                    have = 0;
                long missing = needCopies - have;
                if (missing > 0)
                {
                    ch.AddCopy((int)Math.Min(missing, int.MaxValue));
                    try
                    {
                        ch.Refresh();
                    }
                    catch
                    {
                    }
                }

                bool any = false;
                int guard = 0;
                while (guard++ < 32)
                {
                    int cur = ch.data.Level;
                    if (cur >= affordable || cur >= targetData)
                        break;
                    if (!ch.HasNextLevel)
                        break;

                    int haveNow = ch.CurrentLevelCopies;
                    int needNow = ch.CopiesToLevelUp;
                    if (haveNow < needNow)
                        break;

                    int price = ch.CurrentLevelUpPrice;
                    if (price < 0)
                        price = 0;
                    int coinsBefore = player.GetResourceCount(ResourceType.Coins);
                    if (price > 0 && coinsBefore < price)
                        break;

                    int before = cur;
                    try
                    {
                        ch.Upgrade();
                    }
                    catch (Exception ex)
                    {
                        LogWarningThrottled("card_upgrade_" + id,
                            "card Upgrade() error " + id + ": " + ex.GetType().Name + ": " + ex.Message);
                        break;
                    }

                    int after = before;
                    try
                    {
                        after = ch.data.Level;
                    }
                    catch
                    {
                    }

                    int coinsAfter = player.GetResourceCount(ResourceType.Coins);
                    if (price > 0 && coinsAfter == coinsBefore)
                    {
                        try
                        {
                            if (player.CanSpend(ResourceType.Coins, price))
                                player.Spend(ResourceType.Coins, price);
                        }
                        catch (Exception ex)
                        {
                            LogWarningThrottled("card_spend_" + id,
                                "card coin spend error " + id + ": " + ex.GetType().Name + ": " + ex.Message);
                        }
                    }

                    if (after <= before)
                        break;

                    any = true;

                    try
                    {
                        if (ch.CurrentLevelCopies < 0)
                        {
                            ch.AddCopy(-ch.CurrentLevelCopies);
                            ch.Refresh();
                        }
                    }
                    catch
                    {
                    }
                }

                if (any)
                {
                    try
                    {
                        ch.RefreshProgress();
                    }
                    catch
                    {
                    }

                    int copiesNow = -1;
                    try
                    {
                        copiesNow = ch.CurrentLevelCopies;
                    }
                    catch
                    {
                    }

                    MelonLogger.Msg("card " + id + " upgraded -> display " + ch.CurrentLevel +
                        " (data " + ch.data.Level + ", copies " + copiesNow +
                        ", coins " + player.GetResourceCount(ResourceType.Coins) + ", mode=1)");
                    NotifyBoardCardChanged(id);
                    return true;
                }

                cardBackoffUntil[id] = Time.unscaledTime + 2f;
                LogThrottled("card_nochange_" + id,
                    "card " + id + ": mode1 target=" + targetDisplay + " no level change (have=" + have +
                    " missing=" + missing + " coins=" + coins + ")", 10f);
                return false;
            }
            catch (Exception ex)
            {
                cardBackoffUntil[id] = Time.unscaledTime + 2f;
                LogWarningThrottled("card_m1_" + id,
                    "card mode1 error " + id + ": " + ex.GetType().Name + ": " + ex.Message);
                return false;
            }
        }

        // Mode 2: set the level directly through CardDto.Level with copy sync.
        private bool ApplyCardInstant(Character ch, string id, int targetDisplay)
        {
            try
            {
                var cfg = ch.balancyConfig;
                if (cfg == null)
                    return false;

                Il2CppStructArray<int> copiesArr = cfg.LevelUpCopies;
                if (copiesArr == null)
                    return false;

                int curData = ch.data.Level;
                int targetData = targetDisplay - 1;
                if (targetData > copiesArr.Length - 1)
                    targetData = copiesArr.Length - 1;
                if (curData < 0 || curData >= targetData)
                    return false;

                long needCopies = 0;
                for (int d = curData + 1; d <= targetData; d++)
                    needCopies += Math.Max(0, copiesArr[d]);

                int have = ch.CurrentLevelCopies;
                if (have < 0)
                    have = 0;
                long missing = needCopies - have;
                if (missing > 0)
                {
                    ch.AddCopy((int)Math.Min(missing, int.MaxValue));
                    try
                    {
                        ch.Refresh();
                    }
                    catch
                    {
                    }
                }

                ch.data.Level = targetData;
                try
                {
                    ch.Refresh();
                }
                catch
                {
                }
                try
                {
                    ch.RefreshProgress();
                }
                catch
                {
                }

                int copiesAfter = -1;
                try
                {
                    copiesAfter = ch.CurrentLevelCopies;
                }
                catch
                {
                }

                if (copiesAfter < 0)
                {
                    try
                    {
                        ch.AddCopy(-copiesAfter);
                        ch.Refresh();
                        ch.RefreshProgress();
                        copiesAfter = ch.CurrentLevelCopies;
                    }
                    catch (Exception ex)
                    {
                        LogWarningThrottled("card_sync_" + id,
                            "card copy sync error " + id + ": " + ex.GetType().Name + ": " + ex.Message);
                    }
                }

                int displayAfter = targetDisplay;
                try
                {
                    displayAfter = ch.CurrentLevel;
                }
                catch
                {
                }

                MelonLogger.Msg("card " + id + " set instant -> display " + displayAfter +
                    " (data " + targetData + ", copies " + copiesAfter + ", mode=2)");
                NotifyBoardCardChanged(id);
                return true;
            }
            catch (Exception ex)
            {
                cardBackoffUntil[id] = Time.unscaledTime + 2f;
                LogWarningThrottled("card_m2_" + id,
                    "card mode2 error " + id + ": " + ex.GetType().Name + ": " + ex.Message);
                return false;
            }
        }

        private void NotifyBoardCardChanged(string id)
        {
            try
            {
                if (cachedBoard == null)
                {
                    BoardManager[] boards = UnityEngine.Object.FindObjectsOfType<BoardManager>(true);
                    if (boards != null)
                    {
                        for (int i = 0; i < boards.Length; i++)
                        {
                            if (boards[i] != null)
                            {
                                cachedBoard = boards[i];
                                break;
                            }
                        }
                    }
                }

                if (cachedBoard != null)
                    cachedBoard.HandleCardProgressChanged(id);
            }
            catch (Exception ex)
            {
                LogWarningThrottled("card_notify_" + id,
                    "card notify error " + id + ": " + ex.GetType().Name + ": " + ex.Message);
            }
        }

        private void RefreshOpenCardPopups()
        {
            try
            {
                CardPopup[] popups = UnityEngine.Object.FindObjectsOfType<CardPopup>(true);
                if (popups == null)
                    return;

                for (int i = 0; i < popups.Length; i++)
                {
                    CardPopup popup = popups[i];
                    if (popup == null || popup.shownCard == null)
                        continue;
                    if (!popup.isActiveAndEnabled)
                        continue;

                    try
                    {
                        popup.RefreshLevelData();
                        popup.CheckUpgradeState();
                    }
                    catch (Exception ex)
                    {
                        LogWarningThrottled("card_popup_" + popup.GetInstanceID(),
                            "card popup refresh error: " + ex.GetType().Name + ": " + ex.Message);
                    }
                }
            }
            catch (Exception ex)
            {
                LogWarningThrottled("card_popups", "card popups refresh error: " + ex.GetType().Name + ": " + ex.Message);
            }
        }
    }
}
