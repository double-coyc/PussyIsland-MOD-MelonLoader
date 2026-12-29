using System;
using System.Collections.Generic;
using MelonLoader;
using UnityEngine;
using Il2CppBalancy.Models;
using Il2CppPussyIsland.Core.Level_A;
using Il2CppPussyIsland.Core.ServerData;
using Il2CppPussyIsland.Items;
using Il2CppPussyIsland.Popups;
using Il2CppPussyIsland.Screens.MergeBoard;
using Il2CppPussyIsland.Services;

namespace AutoMergePlugin
{
    public partial class AutoMergeMod
    {
        private readonly Il2CppSystem.Collections.Generic.List<ItemDtoWrapper> commonWrappersBuffer =
            new Il2CppSystem.Collections.Generic.List<ItemDtoWrapper>();
        private readonly Dictionary<string, float> sellFailUntil = new Dictionary<string, float>();
        private float nextInventoryTime = 0f;
        private float nextPullWarnTime = 0f;
        private float nextGenPullWarnTime = 0f;
        private float nextExpandLogTime = 0f;

        private bool pendingSell = false;
        private GridItemView pendingSellView = null;
        private string pendingSellId = string.Empty;
        private int pendingSellCountBefore = 0;
        private ResourceType pendingSellCurrency = ResourceType.None;
        private int pendingSellBalanceBefore = 0;
        private float pendingSellAt = 0f;

        private int GetQuestNeedCount(string id)
        {
            if (string.IsNullOrEmpty(id))
                return 0;
            int need;
            return questNeedCounts.TryGetValue(id, out need) ? need : 0;
        }

        private int CountBoardItemId(string id)
        {
            if (string.IsNullOrEmpty(id) || cachedBoard == null)
                return 0;

            try
            {
                var slots = cachedBoard.slots;
                if (slots == null)
                    return 0;

                int count = 0;
                foreach (var slot in slots)
                {
                    if (slot == null)
                        continue;
                    GridItemView view = slot.ItemView;
                    if (view == null)
                        continue;
                    Item item = view.Item;
                    if (item != null && item.Id == id)
                        count++;
                }
                return count;
            }
            catch
            {
                return 0;
            }
        }

        private int CountCommonItemId(BoardHandler bh, string id)
        {
            if (string.IsNullOrEmpty(id) || bh == null)
                return 0;

            try
            {
                var common = bh.commonInventorySlots;
                if (common == null)
                    return 0;

                int count = 0;
                for (int i = 0; i < common.Count; i++)
                {
                    var dto = common[i];
                    if (dto != null && dto.Id == id && !string.IsNullOrEmpty(dto.Id))
                        count++;
                }
                return count;
            }
            catch
            {
                return 0;
            }
        }

        private int GetBoardFreeSlotCount()
        {
            if (cachedBoard == null)
                return 0;

            try
            {
                var slots = cachedBoard.slots;
                if (slots == null)
                    return 0;

                int free = 0;
                foreach (var slot in slots)
                {
                    if (slot == null || slot.isClosed)
                        continue;

                    GridItemView view = slot.ItemView;
                    if (view == null || view.Item == null)
                        free++;
                }
                return free;
            }
            catch
            {
                return 0;
            }
        }

        private Il2CppSystem.Collections.Generic.List<ItemDtoWrapper> GetCommonWrappers(BoardHandler bh)
        {
            commonWrappersBuffer.Clear();
            try
            {
                bh.GetCommonInventorySlots(commonWrappersBuffer);
            }
            catch (Exception ex)
            {
                LogWarningThrottled("inv_wrappers", "GetCommonInventorySlots error: " + ex.GetType().Name + ": " + ex.Message);
            }
            return commonWrappersBuffer;
        }

        private Vector3 GetBoardDropPosition()
        {
            try
            {
                if (cachedBoard != null && cachedBoard.itemsParent != null)
                    return cachedBoard.itemsParent.position;
            }
            catch
            {
            }
            return Vector3.zero;
        }

        private GridItemView FindBoardViewByWrapper(ItemDtoWrapper dto)
        {
            if (cachedBoard == null || dto == null)
                return null;

            try
            {
                var slots = cachedBoard.slots;
                if (slots == null)
                    return null;

                foreach (var slot in slots)
                {
                    if (slot == null)
                        continue;
                    GridItemView view = slot.ItemView;
                    if (view == null)
                        continue;
                    Item item = view.Item;
                    if (item == null || item.dataW == null)
                        continue;
                    if (item.dataW.Pointer == dto.Pointer)
                        return view;
                }
            }
            catch
            {
            }
            return null;
        }

        private bool TryMoveWrapperFromInventory(BoardHandler bh, ItemDtoWrapper wrapper, int commonIndex, string reason,
            out GridItemView movedView)
        {
            movedView = null;
            if (!EnsureBoard() || bh == null || wrapper == null || !HasFreeBoardSlot())
                return false;

            string id = wrapper.Id;
            if (string.IsNullOrEmpty(id))
                return false;

            int beforeBoard = CountBoardItemId(id);
            bool primaryOk = false;
            try
            {
                primaryOk = cachedBoard.TryMoveFromInventory(wrapper, GetBoardDropPosition());
            }
            catch (Exception ex)
            {
                LogWarningThrottled("inv_move_from_" + id,
                    "TryMoveFromInventory(" + id + ") error: " + ex.GetType().Name + ": " + ex.Message);
            }

            movedView = FindBoardViewByWrapper(wrapper);
            int afterBoard = CountBoardItemId(id);
            if (movedView != null || afterBoard > beforeBoard)
            {
                if (movedView == null)
                {
                    // Resolve the view by id among board slots.
                    try
                    {
                        foreach (var slot in cachedBoard.slots)
                        {
                            var v = slot == null ? null : slot.ItemView;
                            if (v != null && v.Item != null && v.Item.Id == id)
                            {
                                movedView = v;
                                break;
                            }
                        }
                    }
                    catch
                    {
                    }
                }
                MelonLogger.Msg("inventory: pulled " + id + " to board (" + reason + ", board " + beforeBoard + "->" + afterBoard + ")");
                return true;
            }

            if (commonIndex >= 0)
            {
                try
                {
                    SpawnData spawn;
                    if (bh.TryAddFromInventory(wrapper, commonIndex, out spawn))
                    {
                        try
                        {
                            cachedBoard.RefreshBoard();
                        }
                        catch
                        {
                        }

                        movedView = FindBoardViewByWrapper(wrapper);
                        afterBoard = CountBoardItemId(id);
                        if (movedView != null || afterBoard > beforeBoard)
                        {
                            MelonLogger.Msg("inventory: pulled " + id + " to board via TryAddFromInventory (" +
                                reason + ", board " + beforeBoard + "->" + afterBoard + ")");
                            return true;
                        }
                    }
                }
                catch (Exception ex)
                {
                    LogWarningThrottled("inv_add_from_" + id,
                        "TryAddFromInventory(" + id + ") error: " + ex.GetType().Name + ": " + ex.Message);
                }
            }

            if (Time.unscaledTime >= nextPullWarnTime)
            {
                nextPullWarnTime = Time.unscaledTime + 5f;
                MelonLogger.Warning("inventory: could not pull " + id + " to board (" + reason +
                    ", primary=" + primaryOk + ", board " + beforeBoard + "->" + afterBoard + ")");
            }
            return false;
        }

        private bool TryMoveBoardItemToInventory(GridItemView view)
        {
            if (!EnsureBoard() || view == null || view.Item == null)
                return false;

            BoardHandler bh = cachedBoard.boardHandler;
            if (bh == null)
                return false;

            if (bh.IsCommonInventoryFull())
                return false;

            Item item = view.Item;
            ItemDtoWrapper dto = item.dataW;
            if (dto == null)
                return false;

            string id = item.Id;
            if (string.IsNullOrEmpty(id))
                return false;

            int boardBefore = CountBoardItemId(id);
            int invBefore = CountCommonItemId(bh, id);
            bool primaryCalled = false;
            try
            {
                primaryCalled = cachedBoard.TryMoveToInventory(view);
            }
            catch (Exception ex)
            {
                LogWarningThrottled("inv_move_to_" + id,
                    "TryMoveToInventory(" + id + ") error: " + ex.GetType().Name + ": " + ex.Message);
            }

            int boardAfter = CountBoardItemId(id);
            int invAfter = CountCommonItemId(bh, id);
            bool stillOnBoard = FindBoardViewByWrapper(dto) != null || view.Item != null && CountBoardItemId(id) >= boardBefore;
            if (boardAfter < boardBefore && !stillOnBoard)
            {
                MelonLogger.Msg("inventory: moved " + id + " to inventory (board " + boardBefore + "->" +
                    boardAfter + ", inv " + invBefore + "->" + invAfter + ", primary=" + primaryCalled + ")");
                return true;
            }

            bool invIncreased = invAfter > invBefore;
            if (!invIncreased)
            {
                try
                {
                    bh.PutCommonInventoryItem(dto);
                }
                catch (Exception ex)
                {
                    LogWarningThrottled("inv_put_" + id,
                        "PutCommonInventoryItem(" + id + ") error: " + ex.GetType().Name + ": " + ex.Message);
                }
                invAfter = CountCommonItemId(bh, id);
                invIncreased = invAfter > invBefore;
            }

            if (invIncreased)
            {
                try
                {
                    if (bh.FindDtoByInx(dto.Inx) != null)
                        bh.RemoveItem(dto.Inx);
                }
                catch (Exception ex)
                {
                    LogWarningThrottled("inv_remove_" + id,
                        "RemoveItem(" + id + ") error: " + ex.GetType().Name + ": " + ex.Message);
                }

                try
                {
                    cachedBoard.RefreshBoard();
                }
                catch
                {
                }

                boardAfter = CountBoardItemId(id);
                invAfter = CountCommonItemId(bh, id);
                if (boardAfter < boardBefore)
                {
                    MelonLogger.Msg("inventory: moved " + id + " to inventory via fallback (board " +
                        boardBefore + "->" + boardAfter + ", inv " + invBefore + "->" + invAfter + ")");
                    return true;
                }
            }

            if (Time.unscaledTime >= nextPullWarnTime)
            {
                nextPullWarnTime = Time.unscaledTime + 5f;
                MelonLogger.Warning("inventory: could not move " + id + " to inventory (board " +
                    boardBefore + "->" + boardAfter + ", inv " + invBefore + "->" + invAfter + ")");
            }
            return false;
        }

        private bool TryPullQuestItemFromInventory(BoardHandler bh)
        {
            if (!HasFreeBoardSlot())
                return false;

            var wrappers = GetCommonWrappers(bh);
            for (int i = 0; i < wrappers.Count; i++)
            {
                ItemDtoWrapper wrapper = wrappers[i];
                if (wrapper == null || string.IsNullOrEmpty(wrapper.Id))
                    continue;

                string id = wrapper.Id;
                int need = GetQuestNeedCount(id);
                if (need <= 0)
                    continue;

                int onBoard = CountBoardItemId(id);
                if (onBoard >= need)
                    continue;

                GridItemView movedView;
                if (TryMoveWrapperFromInventory(bh, wrapper, i, "quest item " + id + " " + onBoard + "/" + need, out movedView))
                    return true;
            }
            return false;
        }

        private bool TryPullGeneratorFromInventory(BoardHandler bh)
        {
            // Keep at least two free cells so merges and chests still have room.
            if (GetBoardFreeSlotCount() < 2)
                return false;

            Il2CppSystem.Collections.Generic.List<ItemDtoWrapper> gens;
            try
            {
                gens = bh.GetGeneratorInventorySlots();
            }
            catch (Exception ex)
            {
                LogWarningThrottled("inv_gen_list", "GetGeneratorInventorySlots error: " + ex.GetType().Name + ": " + ex.Message);
                return false;
            }

            if (gens == null || gens.Count == 0)
                return false;

            // Pass 1: generators explicitly required by quests.
            for (int i = 0; i < gens.Count; i++)
            {
                ItemDtoWrapper wrapper = gens[i];
                if (wrapper == null || string.IsNullOrEmpty(wrapper.Id))
                    continue;

                string id = wrapper.Id;
                int need = GetQuestNeedCount(id);
                if (need <= 0)
                    continue;

                int onBoard = CountBoardItemId(id);
                if (onBoard >= need)
                    continue;

                GridItemView movedView;
                if (TryMoveWrapperFromInventory(bh, wrapper, -1, "quest generator " + id + " " + onBoard + "/" + need, out movedView))
                    return true;
            }

            // Pass 2: one best generator for families that are not on the board yet.
            Dictionary<string, ItemDtoWrapper> bestByFamily = new Dictionary<string, ItemDtoWrapper>();
            List<string> familyOrder = new List<string>();
            for (int i = 0; i < gens.Count; i++)
            {
                ItemDtoWrapper wrapper = gens[i];
                if (wrapper == null || string.IsNullOrEmpty(wrapper.Id))
                    continue;

                string family = GetItemFamily(bh, wrapper.Id);
                if (string.IsNullOrEmpty(family))
                    continue;

                ItemDtoWrapper existing;
                if (!bestByFamily.TryGetValue(family, out existing))
                {
                    bestByFamily[family] = wrapper;
                    familyOrder.Add(family);
                }
                else
                {
                    int existingLevel = 0;
                    int candidateLevel = 0;
                    try
                    {
                        existingLevel = existing.WrapperLevel;
                        candidateLevel = wrapper.WrapperLevel;
                    }
                    catch
                    {
                    }
                    if (candidateLevel > existingLevel)
                        bestByFamily[family] = wrapper;
                }
            }

            for (int f = 0; f < familyOrder.Count; f++)
            {
                if (GetBoardFreeSlotCount() < 2)
                    break;

                string family = familyOrder[f];
                string onBoardGen = null;
                try
                {
                    onBoardGen = cachedBoard.FindMaxOwnedGeneratorsOnBoard(family);
                }
                catch
                {
                }
                if (!string.IsNullOrEmpty(onBoardGen))
                    continue;

                ItemDtoWrapper wrapper = bestByFamily[family];
                GridItemView movedView;
                if (TryMoveWrapperFromInventory(bh, wrapper, -1, "generator family " + family, out movedView))
                    return true;
            }

            return false;
        }

        private bool TryMoveLeastNeededToInventory(BoardHandler bh)
        {
            if (bh == null || bh.IsCommonInventoryFull())
                return false;
            if (cachedBoard == null || cachedBoard.slots == null)
                return false;

            GridItemView best = null;
            int bestScore = int.MinValue;

            try
            {
                foreach (var slot in cachedBoard.slots)
                {
                    if (slot == null)
                        continue;

                    GridItemView view = slot.ItemView;
                    if (view == null)
                        continue;
                    if (!IsValidBoardItem(view))
                        continue;

                    Item item = view.Item;
                    if (item == null)
                        continue;
                    if (IsBubbleItem(item))
                        continue;
                    if (item.ItemType == MergeItemType.Chest)
                        continue;
                    if (item.IsGenerator)
                        continue;

                    string id = item.Id;
                    if (string.IsNullOrEmpty(id))
                        continue;

                    int need = GetQuestNeedCount(id);
                    int onBoard = CountBoardItemId(id);
                    int level = item.Level;
                    int score;

                    if (need == 0)
                        score = 1000000 - level;
                    else if (onBoard > need)
                        score = 500000 + (onBoard - need) * 100 - level;
                    else
                        score = 1000 - need * 10 - level;

                    if (best == null || score > bestScore)
                    {
                        best = view;
                        bestScore = score;
                    }
                }
            }
            catch (Exception ex)
            {
                LogWarningThrottled("inv_select", "board select error: " + ex.GetType().Name + ": " + ex.Message);
            }

            if (best == null)
                return false;

            return TryMoveBoardItemToInventory(best);
        }

        private string GetItemFamily(BoardHandler bh, string id)
        {
            if (string.IsNullOrEmpty(id))
                return string.Empty;

            try
            {
                if (cachedBoard != null && cachedBoard.itemsFactory != null)
                {
                    string family = cachedBoard.itemsFactory.GetFamily(id);
                    if (!string.IsNullOrEmpty(family))
                        return family;
                }
            }
            catch
            {
            }
            return string.Empty;
        }

        private bool IsGeneratorId(BoardHandler bh, string id)
        {
            if (string.IsNullOrEmpty(id))
                return false;

            try
            {
                if (bh != null && bh.IsGenerator(id))
                    return true;
            }
            catch
            {
            }

            try
            {
                if (cachedBoard != null && cachedBoard.itemsFactory != null && cachedBoard.itemsFactory.IsGenerator(id))
                    return true;
            }
            catch
            {
            }

            return false;
        }

        private bool HasOwnedGeneratorForFamily(BoardHandler bh, string family)
        {
            if (string.IsNullOrEmpty(family))
                return false;

            try
            {
                if (cachedBoard != null)
                {
                    string onBoard = cachedBoard.FindMaxOwnedGeneratorsOnBoard(family);
                    if (!string.IsNullOrEmpty(onBoard))
                        return true;
                }
            }
            catch
            {
            }

            try
            {
                if (bh != null)
                {
                    string inInventory = bh.FindMaxOwnedGeneratorsInInventory(family);
                    if (!string.IsNullOrEmpty(inInventory))
                        return true;
                }
            }
            catch
            {
            }

            return false;
        }

        private bool TrySellUnneededFromInventory(BoardHandler bh)
        {
            if (!HasFreeBoardSlot())
                return false;

            Player player = FindPlayer();
            if (player == null)
                return false;

            float now = Time.unscaledTime;
            var wrappers = GetCommonWrappers(bh);
            for (int i = 0; i < wrappers.Count; i++)
            {
                ItemDtoWrapper wrapper = wrappers[i];
                if (wrapper == null || string.IsNullOrEmpty(wrapper.Id))
                    continue;

                string id = wrapper.Id;
                float failUntil;
                if (sellFailUntil.TryGetValue(id, out failUntil) && now < failUntil)
                    continue;

                if (IsGeneratorId(bh, id))
                    continue;

                int need = GetQuestNeedCount(id);
                if (need > 0)
                {
                    int total = CountBoardItemId(id) + CountCommonItemId(bh, id);
                    if (total <= need)
                        continue;
                }

                string family = GetItemFamily(bh, id);
                if (string.IsNullOrEmpty(family))
                    continue;

                // Exception: do not sell items whose generator family is not owned yet.
                if (!HasOwnedGeneratorForFamily(bh, family))
                    continue;

                GridItemView movedView;
                if (!TryMoveWrapperFromInventory(bh, wrapper, i, "sell " + id, out movedView))
                {
                    sellFailUntil[id] = now + 10f;
                    continue;
                }

                if (movedView == null || movedView.Item == null)
                {
                    sellFailUntil[id] = now + 10f;
                    continue;
                }

                Item item = movedView.Item;
                bool canSell = false;
                try
                {
                    canSell = cachedBoard.CanSellItem(item);
                }
                catch (Exception ex)
                {
                    LogWarningThrottled("sell_can_" + id, "CanSellItem error " + id + ": " + ex.GetType().Name + ": " + ex.Message);
                }

                if (!canSell)
                {
                    sellFailUntil[id] = now + 30f;
                    LogThrottled("sell_not_allowed_" + id, "auto-sell: " + id + " is not sellable, skipping", 30f);
                    TryMoveBoardItemToInventory(movedView);
                    return true;
                }

                ItemPrice price = item.SellPrice;
                ResourceType priceType = price.Type;
                int balanceBefore = -1;
                try
                {
                    balanceBefore = player.GetResourceCount(priceType);
                }
                catch
                {
                }

                pendingSell = true;
                pendingSellView = movedView;
                pendingSellId = id;
                pendingSellCountBefore = CountBoardItemId(id);
                pendingSellCurrency = priceType;
                pendingSellBalanceBefore = balanceBefore;
                pendingSellAt = Time.unscaledTime;

                try
                {
                    cachedBoard.Select(movedView, true);
                }
                catch
                {
                }

                try
                {
                    cachedBoard.SellSelectedItem(movedView);
                }
                catch (Exception ex)
                {
                    LogWarningThrottled("sell_call_" + id, "SellSelectedItem error " + id + ": " + ex.GetType().Name + ": " + ex.Message);
                }

                MelonLogger.Msg("auto-sell: requested " + id + " price=" + price.Amount + " " + priceType +
                    " family=" + family + " balanceBefore=" + balanceBefore);
                return true;
            }

            return false;
        }

        private bool ResolvePendingSell(BoardHandler bh, Player player)
        {
            if (!pendingSell)
                return false;

            GridItemView view = pendingSellView;
            string id = pendingSellId;
            int countNow = CountBoardItemId(id);
            int balanceNow = pendingSellBalanceBefore;
            if (player != null && pendingSellCurrency != ResourceType.None)
            {
                try
                {
                    balanceNow = player.GetResourceCount(pendingSellCurrency);
                }
                catch
                {
                }
            }

            bool sold = countNow < pendingSellCountBefore || balanceNow > pendingSellBalanceBefore;
            if (!sold && view != null)
            {
                try
                {
                    if (view.Item == null || view.Slot == null)
                        sold = true;
                }
                catch
                {
                    sold = true;
                }
            }
            if (!sold && view == null)
                sold = true;

            pendingSell = false;
            pendingSellView = null;

            if (sold)
            {
                int gained = pendingSellBalanceBefore >= 0 ? balanceNow - pendingSellBalanceBefore : 0;
                MelonLogger.Msg("auto-sell: sold " + id + " (+" + gained + " " + pendingSellCurrency +
                    ", board " + pendingSellCountBefore + "->" + countNow + ")");
                return true;
            }

            sellFailUntil[id] = Time.unscaledTime + 30f;
            LogWarningThrottled("sell_failed_" + id,
                "auto-sell: " + id + " was not sold (board " + pendingSellCountBefore + "->" + countNow +
                ", balance " + pendingSellBalanceBefore + "->" + balanceNow + "), restoring to inventory");
            try
            {
                cachedBoard.UnSelect();
            }
            catch
            {
            }
            if (view != null)
                TryMoveBoardItemToInventory(view);
            return true;
        }

        private bool TryExpandInventory(BoardHandler bh, Player player)
        {
            if (bh == null || player == null)
                return false;

            try
            {
                if (!bh.IsCommonInventoryFull())
                    return false;
                if (!bh.CanBuyCommonSlot())
                    return false;

                ResourceType currency = InventoryItemsTab.SlotPriceCurrency;
                int price = bh.GetSlotPrice();
                if (price <= 0)
                    return false;

                int balance = player.GetResourceCount(currency);
                if (balance < price)
                {
                    if (Time.unscaledTime >= nextExpandLogTime)
                    {
                        nextExpandLogTime = Time.unscaledTime + 15f;
                        MelonLogger.Msg("inventory expansion skipped: need " + price + " " + currency + ", have " + balance);
                    }
                    return false;
                }

                int beforeCount = bh.commonInventorySlots != null ? bh.commonInventorySlots.Count : 0;
                bh.AddSlot();
                int afterCount = bh.commonInventorySlots != null ? bh.commonInventorySlots.Count : 0;
                int balanceAfter = player.GetResourceCount(currency);

                if (afterCount > beforeCount && balanceAfter == balance && price > 0)
                {
                    try
                    {
                        if (player.CanSpend(currency, price))
                            player.Spend(currency, price);
                    }
                    catch (Exception ex)
                    {
                        LogWarningThrottled("expand_spend", "inventory slot spend error: " + ex.GetType().Name + ": " + ex.Message);
                    }
                    balanceAfter = player.GetResourceCount(currency);
                }

                MelonLogger.Msg("inventory expanded: slots " + beforeCount + "->" + afterCount +
                    " price=" + price + " " + currency + " balance " + balance + "->" + balanceAfter);
                SetStatus("Инвентарь расширен: слотов " + afterCount);
                return afterCount > beforeCount;
            }
            catch (Exception ex)
            {
                LogWarningThrottled("expand_err", "inventory expansion error: " + ex.GetType().Name + ": " + ex.Message);
                return false;
            }
        }

        private bool TryRunInventoryAutomation()
        {
            if (!settings.autoInventory && !settings.autoSell && !settings.autoExpandInventory)
            {
                if (pendingSell)
                {
                    pendingSell = false;
                    pendingSellView = null;
                }
                return false;
            }

            float now = Time.unscaledTime;
            if (now < nextInventoryTime)
                return false;
            nextInventoryTime = now + ScaledDelay(0.6f, 0.15f);

            if (!EnsureBoard())
                return false;

            BoardHandler bh = cachedBoard.boardHandler;
            if (bh == null)
                return false;

            try
            {
                Player player = FindPlayer();

                if (pendingSell)
                    return ResolvePendingSell(bh, player);

                RefreshQuestProtection(true);

                if (settings.autoExpandInventory && TryExpandInventory(bh, player))
                    return true;

                if (settings.autoInventory)
                {
                    if (HasFreeBoardSlot() && TryPullQuestItemFromInventory(bh))
                        return true;

                    if (HasFreeBoardSlot() && TryPullGeneratorFromInventory(bh))
                        return true;

                    if (!HasFreeBoardSlot() && !bh.IsCommonInventoryFull() && TryMoveLeastNeededToInventory(bh))
                        return true;
                }

                if (settings.autoSell && HasFreeBoardSlot() && TrySellUnneededFromInventory(bh))
                    return true;
            }
            catch (Exception ex)
            {
                LogWarningThrottled("inv_auto", "inventory automation error: " + ex.GetType().Name + ": " + ex.Message);
            }

            return false;
        }
    }
}
