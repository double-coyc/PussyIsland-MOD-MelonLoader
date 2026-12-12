using System;
using System.Collections.Generic;
using System.Reflection;
using MelonLoader;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UI;
using Il2CppBalancy.Models;
using Il2CppPussyIsland;
using Il2CppPussyIsland.Characters;
using Il2CppPussyIsland.Core.ServerData;
using Il2CppPussyIsland.Items;
using Il2CppPussyIsland.Popups;
using Il2CppPussyIsland.Popups.Chest;
using Il2CppPussyIsland.Screens.MergeBoard;
using Il2CppPussyIsland.Screens.Story;
using Il2CppPussyIsland.Services;
using Il2CppTMPro;

[assembly: MelonInfo(typeof(AutoMergePlugin.AutoMergeMod), "Pussy Island AutoMerge", "1.7.6", "Custom")]
[assembly: MelonGame("Bulkagames", "PussyIsland")]

namespace AutoMergePlugin
{
    public class AutoMergeMod : MelonMod
    {
        private const int CrystalSafeThreshold = 150;
        private const float QuestRefreshInterval = 3f;
        private const float BubbleAttemptInterval = 0.7f;
        private const float InstantRevealTimeScale = 8f;
        private const float InstantRevealMaxSeconds = 2f;
        private const float FastFlyDuration = 0.05f;
        private const float ChestAttemptInterval = 0.1f;
        private const float ChestOpenTimeout = 25f;
        private const int ChestMaxTaps = 60;
        private const float ChestRetryCooldown = 4f;

        // Keeps the periodic state dump out of the release console; set to true
        // while investigating a dialog that does not advance.
        private static readonly bool VerboseDiagnostics = false;

        private static readonly string[] NextLabels = { "Далее", "Дальше", "Next" };
        private static readonly string[] SkipAllLabels = { "Пропустить всё", "Пропустить все", "Skip all" };

        private bool autoMergeEnabled = true;
        private bool autoCollectEnabled = true;
        private bool autoBubbleEnabled = true;
        private bool autoOpenChestsEnabled = true;
        private bool autoClaimEnabled = true;
        private bool instantRevealEnabled = true;
        private bool autoSkipDialogsEnabled = true;
        private bool questProtectionEnabled = true;

        private bool overlayVisible = false;
        private Rect overlayRect = new Rect(16f, 16f, 300f, 325f);
        private bool draggingOverlay = false;
        private Vector2 dragOffset = Vector2.zero;

        private float nextActionTime = 0f;
        private float nextBubbleTime = 0f;
        private float nextChestTime = 0f;
        private GridItemView chestTargetView = null;
        private int chestTargetTaps = 0;
        private float chestTargetDeadline = 0f;
        private float nextQuestRefreshTime = 0f;
        private float nextGuiErrorLogTime = 0f;
        private float nextClaimScanTime = 0f;
        private float nextRevealScanTime = 0f;
        private float nextDialogScanTime = 0f;
        private float nextAnswerClickTime = 0f;
        private float nextDialogNextTime = 0f;

        private int handledDialogId = 0;
        private bool dialogSkipPressed = false;
        private float dialogSkipPressedAt = 0f;
        private float dialogOpenedAt = 0f;
        private int handledDialog2Id = 0;
        private bool dialog2SkipPressed = false;
        private float dialog2SkipPressedAt = 0f;
        private float dialog2OpenedAt = 0f;
        private bool previewLogPending = true;
        private float nextPreviewActionTime = 0f;
        private float nextPopupDiagTime = 0f;
        private float nextChatDiagTime = 0f;
        private float nextLabelMissLogTime = 0f;
        private float nextAnswerEnergyLogTime = 0f;
        private bool answerWaitingForEnergy = false;

        private bool timeScaleBoosted = false;
        private bool revealBoostLocked = false;
        private float originalTimeScale = 1f;
        private float boostStartedAt = 0f;

        private readonly Dictionary<int, float> claimCooldowns = new Dictionary<int, float>();
        private readonly Dictionary<int, float> chestCooldowns = new Dictionary<int, float>();

        private BoardManager cachedBoard = null;
        private QuestsService cachedQuests = null;

        private CameraMoveStandalone cachedCameraMove = null;
        private BoardDragManager cachedBoardDrag = null;
        private bool gameInputSuppressed = false;

        private readonly Dictionary<string, int> questNeedCounts = new Dictionary<string, int>();
        private readonly HashSet<string> questProtectedIds = new HashSet<string>();

        private static readonly PropertyInfo MoveTweenProp =
            typeof(GridItemView).GetProperty("moveTween", BindingFlags.Instance | BindingFlags.Public);

        public override void OnDeinitializeMelon()
        {
            RestoreTimeScale();
        }

        public override void OnUpdate()
        {
            Keyboard keyboard = Keyboard.current;
            if (keyboard != null && keyboard.f8Key.wasPressedThisFrame)
                overlayVisible = !overlayVisible;

            UpdateGameInputGuard();
            TrySpeedUpRewardReveal();
            TryAutoSkipDialogs();
            TryAutoClaim();

            Mouse mouse = Mouse.current;
            if (mouse != null && (mouse.leftButton.isPressed || mouse.leftButton.wasReleasedThisFrame))
            {
                nextActionTime = Math.Max(nextActionTime, Time.unscaledTime + 0.6f);
                return;
            }

            if ((!autoMergeEnabled && !autoCollectEnabled && !autoBubbleEnabled && !autoOpenChestsEnabled) ||
                Time.unscaledTime < nextActionTime)
                return;

            if (!EnsureBoard())
                return;

            // Chests (and similar tap-to-drain items) can be clicked quickly,
            // so they get a much shorter rhythm than merge/collect actions.
            bool chestTapped = autoOpenChestsEnabled && TryOpenOneChest();
            nextActionTime = Time.unscaledTime + (chestTapped ? 0.12f : 0.45f);

            if (chestTapped)
                return;

            if (autoBubbleEnabled && TryUnlockOneBubble())
                return;

            if (autoMergeEnabled && TryMergeOnePair())
                return;

            if (autoCollectEnabled)
                TryCollectOneResource();
        }

        public override void OnGUI()
        {
            try
            {
                if (!overlayVisible)
                    return;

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

                Rect titleRect = new Rect(overlayRect.x, overlayRect.y, overlayRect.width, 22f);

                if (pressed && titleRect.Contains(guiMouse))
                {
                    draggingOverlay = true;
                    dragOffset = guiMouse - new Vector2(overlayRect.x, overlayRect.y);
                }
                else if (draggingOverlay && held)
                {
                    overlayRect.x = guiMouse.x - dragOffset.x;
                    overlayRect.y = guiMouse.y - dragOffset.y;
                }

                if (released || !held)
                    draggingOverlay = false;

                if (hasMouse && overlayRect.Contains(guiMouse) && (pressed || held || released))
                    nextActionTime = Math.Max(nextActionTime, Time.unscaledTime + 0.5f);

                GUI.Box(overlayRect, "Pussy Island AutoMerge 1.7.6");

                float x = overlayRect.x + 8f;
                float width = overlayRect.width - 16f;
                float y = overlayRect.y + 26f;

                if (GUI.Button(new Rect(x, y, width, 26f), "Auto-Merge: " + (autoMergeEnabled ? "ON" : "OFF")))
                    autoMergeEnabled = !autoMergeEnabled;
                y += 30f;

                if (GUI.Button(new Rect(x, y, width, 26f), "Auto-Collect: " + (autoCollectEnabled ? "ON" : "OFF")))
                    autoCollectEnabled = !autoCollectEnabled;
                y += 30f;

                if (GUI.Button(new Rect(x, y, width, 26f), "Auto-Bubble: " + (autoBubbleEnabled ? "ON" : "OFF")))
                    autoBubbleEnabled = !autoBubbleEnabled;
                y += 30f;

                if (GUI.Button(new Rect(x, y, width, 26f), "Auto-Open chests: " + (autoOpenChestsEnabled ? "ON" : "OFF")))
                    autoOpenChestsEnabled = !autoOpenChestsEnabled;
                y += 30f;

                if (GUI.Button(new Rect(x, y, width, 26f), "Auto-Claim: " + (autoClaimEnabled ? "ON" : "OFF")))
                    autoClaimEnabled = !autoClaimEnabled;
                y += 30f;

                if (GUI.Button(new Rect(x, y, width, 26f), "Instant reveal: " + (instantRevealEnabled ? "ON" : "OFF")))
                {
                    instantRevealEnabled = !instantRevealEnabled;
                    if (!instantRevealEnabled)
                        RestoreTimeScale();
                }
                y += 30f;

                if (GUI.Button(new Rect(x, y, width, 26f), "Auto-skip dialogs: " + (autoSkipDialogsEnabled ? "ON" : "OFF")))
                    autoSkipDialogsEnabled = !autoSkipDialogsEnabled;
                y += 30f;

                if (GUI.Button(new Rect(x, y, width, 26f), "Quest protection: " + (questProtectionEnabled ? "ON" : "OFF")))
                    questProtectionEnabled = !questProtectionEnabled;
                y += 30f;

                GUI.Label(new Rect(x, y, width, 20f), "Bubble reserve: " + CrystalSafeThreshold + " crystals");
                y += 20f;

                GUI.Label(new Rect(x, y, width, 20f), "F8 - show/hide overlay");
            }
            catch (Exception ex)
            {
                LogGuiErrorThrottled(ex);
            }
        }

        private void LogGuiErrorThrottled(Exception ex)
        {
            float now = Time.unscaledTime;
            if (now < nextGuiErrorLogTime)
                return;

            nextGuiErrorLogTime = now + 5f;
            MelonLogger.Warning("[AutoMerge] GUI error: " + ex.GetType().Name + ": " + ex.Message);
        }

        private bool IsPointerOverOverlay()
        {
            if (!overlayVisible)
                return false;

            Mouse mouse = Mouse.current;
            if (mouse == null)
                return false;

            Vector2 pointer = mouse.position.ReadValue();
            Vector2 guiPoint = new Vector2(pointer.x, Screen.height - pointer.y);
            return overlayRect.Contains(guiPoint);
        }

        private bool IsRewardClaimLabel(string label, out int priority)
        {
            priority = int.MaxValue;
            if (string.IsNullOrEmpty(label))
                return false;

            string text = label.Trim().ToLowerInvariant();
            if (text.Length == 0)
                return false;

            if (text.StartsWith("забрать") || text.StartsWith("claim") || text.StartsWith("collect") || text.StartsWith("take"))
            {
                priority = text.Contains("все") || text.Contains("all") ? 0 : 1;
                return true;
            }

            if (text.StartsWith("получить"))
            {
                priority = text.Contains("все") ? 2 : 3;
                return true;
            }

            return false;
        }

        private static string GetButtonLabel(Button button)
        {
            if (button == null)
                return null;

            try
            {
                TMP_Text[] tmpTexts = button.GetComponentsInChildren<TMP_Text>(true);
                if (tmpTexts != null)
                {
                    foreach (TMP_Text t in tmpTexts)
                    {
                        if (t != null && !string.IsNullOrEmpty(t.text))
                            return t.text;
                    }
                }

                Text[] legacyTexts = button.GetComponentsInChildren<Text>(true);
                if (legacyTexts != null)
                {
                    foreach (Text t in legacyTexts)
                    {
                        if (t != null && !string.IsNullOrEmpty(t.text))
                            return t.text;
                    }
                }
            }
            catch
            {
            }

            return null;
        }

        private void TrySpeedUpRewardReveal()
        {
            if (!instantRevealEnabled)
            {
                RestoreTimeScale();
                revealBoostLocked = false;
                return;
            }

            if (Time.unscaledTime < nextRevealScanTime)
                return;

            nextRevealScanTime = Time.unscaledTime + 0.1f;

            bool animating = false;

            try
            {
                ChestAnimator[] chests = UnityEngine.Object.FindObjectsOfType<ChestAnimator>();
                if (chests != null)
                {
                    foreach (ChestAnimator chest in chests)
                    {
                        if (chest == null || !chest.isActiveAndEnabled)
                            continue;

                        Il2CppSystem.Threading.Tasks.TaskCompletionSource<bool> cs = chest.chestAnimCS;
                        if (cs == null)
                            continue;

                        if (!cs.Task.IsCompleted)
                            animating = true;
                    }
                }

                RewardSlotsAnimator[] animators = UnityEngine.Object.FindObjectsOfType<RewardSlotsAnimator>();
                if (animators != null)
                {
                    foreach (RewardSlotsAnimator animator in animators)
                    {
                        if (animator == null || !animator.isActiveAndEnabled)
                            continue;

                        if (animator.delayBetweenRewards > 0f)
                            animator.delayBetweenRewards = 0f;

                        Il2CppSystem.Collections.Generic.List<RewardSlot> slots = animator.rewardSlots;
                        if (slots == null)
                            continue;

                        for (int i = 0; i < slots.Count; i++)
                        {
                            RewardSlot slot = slots[i];
                            if (slot != null && slot.flyDuration > FastFlyDuration)
                                slot.flyDuration = FastFlyDuration;
                        }
                    }
                }
            }
            catch (Exception ex)
            {
                LogGuiErrorThrottled(ex);
            }

            if (!animating)
                revealBoostLocked = false;

            if (animating)
                BoostTimeScale();
            else
                RestoreTimeScale();
        }

        private void BoostTimeScale()
        {
            if (revealBoostLocked)
                return;

            if (!timeScaleBoosted)
            {
                float current = Time.timeScale;
                if (current <= 0.01f)
                    return;

                originalTimeScale = current;
                boostStartedAt = Time.unscaledTime;
                timeScaleBoosted = true;

                if (current < InstantRevealTimeScale)
                    Time.timeScale = InstantRevealTimeScale;
                return;
            }

            if (Time.unscaledTime - boostStartedAt > InstantRevealMaxSeconds)
            {
                RestoreTimeScale();
                revealBoostLocked = true;
            }
        }

        private void RestoreTimeScale()
        {
            if (!timeScaleBoosted)
                return;

            timeScaleBoosted = false;
            Time.timeScale = originalTimeScale;
        }

        private void TryAutoSkipDialogs()
        {
            if (!autoSkipDialogsEnabled)
            {
                handledDialogId = 0;
                handledDialog2Id = 0;
                dialogSkipPressed = false;
                dialog2SkipPressed = false;
                return;
            }

            if (Time.unscaledTime < nextDialogScanTime)
                return;

            nextDialogScanTime = Time.unscaledTime + 0.2f;

            try
            {
                SkipStoryChat();
                SkipDialogPopups();
            }
            catch (Exception ex)
            {
                LogGuiErrorThrottled(ex);
            }
        }

        private void SkipStoryChat()
        {
            // The game keeps several ChatPanel instances alive (main story, dates,
            // character screens), so every active one must be handled.
            ChatPanel[] chats = UnityEngine.Object.FindObjectsOfType<ChatPanel>();
            if (chats == null)
                return;

            bool previewSeen = false;
            bool acted = false;

            if (VerboseDiagnostics && Time.unscaledTime >= nextChatDiagTime)
            {
                nextChatDiagTime = Time.unscaledTime + 2f;
                LogChatPanels(chats);
            }

            for (int i = 0; i < chats.Length; i++)
            {
                ChatPanel chat = chats[i];
                if (chat == null || !chat.gameObject.activeInHierarchy)
                    continue;

                if (TryClickAnswer(chat))
                {
                    acted = true;
                    continue;
                }

                GameObject preview = chat.printPreview;
                if (preview == null || !preview.activeInHierarchy)
                    continue;

                previewSeen = true;

                if (VerboseDiagnostics && previewLogPending)
                {
                    previewLogPending = false;
                    LogPreviewState(chat, preview);
                }

                if (Time.unscaledTime < nextPreviewActionTime)
                    continue;

                nextPreviewActionTime = Time.unscaledTime + 0.3f;
                acted = true;
                AdvanceStoryChat(chat, preview);
            }

            if (!previewSeen)
                previewLogPending = true;

            // Some screens do not expose the "next" hint through printPreview,
            // so match the label itself as a last resort.
            if (!acted && Time.unscaledTime >= nextPreviewActionTime &&
                TryPressLabelButton(NextLabels, "story next"))
            {
                nextPreviewActionTime = Time.unscaledTime + 0.3f;
            }
        }

        private void LogChatPanels(ChatPanel[] chats)
        {
            if (chats == null || chats.Length == 0)
                return;

            try
            {
                string text = "count=" + chats.Length;

                for (int i = 0; i < chats.Length && i < 4; i++)
                {
                    ChatPanel chat = chats[i];
                    if (chat == null)
                    {
                        text += " #" + i + "(null)";
                        continue;
                    }

                    GameObject preview = null;
                    try
                    {
                        preview = chat.printPreview;
                    }
                    catch
                    {
                    }

                    int answers = 0;
                    try
                    {
                        var panels = chat.answerPanels;
                        if (panels != null)
                        {
                            for (int p = 0; p < panels.Length; p++)
                            {
                                AnswerPanel panel = panels[p];
                                if (panel != null && panel.gameObject.activeInHierarchy)
                                    answers++;
                            }
                        }
                    }
                    catch
                    {
                    }

                    text += " #" + i + "(act=" + chat.gameObject.activeInHierarchy +
                        " prev=" + (preview != null && preview.activeInHierarchy) +
                        " ans=" + answers +
                        " has=" + SafeBool(delegate { return chat.chatHasMessage; }) +
                        " lastChar=" + SafeBool(delegate { return chat.lastMessageWasChar; }) +
                        " block=" + (SafeObject(delegate { return chat.answerBlock; }) != null) +
                        " energy=" + SafeEnergy(chat) + ")";
                }

                MelonLogger.Msg("[AutoMerge] chat: " + text);
            }
            catch (Exception ex)
            {
                LogGuiErrorThrottled(ex);
            }
        }

        private static bool SafeBool(Func<bool> getter)
        {
            try
            {
                return getter();
            }
            catch
            {
                return false;
            }
        }

        private static object SafeObject(Func<object> getter)
        {
            try
            {
                return getter();
            }
            catch
            {
                return null;
            }
        }

        private static string SafeEnergy(ChatPanel chat)
        {
            try
            {
                Player player = chat.player;
                if (player == null)
                    return "?";

                EnergyRestoreHandler handler = player.ChatEnergyRestoreHandler;
                return handler == null ? "?" : handler.Energy.ToString();
            }
            catch
            {
                return "?";
            }
        }

        private void AdvanceStoryChat(ChatPanel chat, GameObject preview)
        {
            // The game's own tap handler: starts/skips the message print and
            // advances to the next line.
            try
            {
                chat.PreviewOrSkipProcess();
            }
            catch (Exception ex)
            {
                LogGuiErrorThrottled(ex);
            }

            // If the game is still waiting for the tap, complete its wait source.
            TryCompleteWait(chat.printPreviewCS);

            // Direct click as a fallback: some screens only react to the button
            // that owns the "next" hint.
            TryPressButtonIn(preview);
        }

        private void TryPressButtonIn(GameObject root)
        {
            if (root == null)
                return;

            try
            {
                Button[] buttons = root.GetComponentsInChildren<Button>(true);
                if (buttons == null)
                    return;

                for (int i = 0; i < buttons.Length; i++)
                {
                    Button button = buttons[i];
                    if (button == null || !button.isActiveAndEnabled || !button.interactable)
                        continue;

                    button.onClick.Invoke();
                    return;
                }
            }
            catch (Exception ex)
            {
                LogGuiErrorThrottled(ex);
            }
        }

        private bool TryPressLabelButton(string[] needles, string source)
        {
            try
            {
                TextMeshProUGUI[] texts = UnityEngine.Object.FindObjectsOfType<TextMeshProUGUI>();
                if (texts == null)
                    return false;

                for (int i = 0; i < texts.Length; i++)
                {
                    TextMeshProUGUI text = texts[i];
                    if (text == null || !text.gameObject.activeInHierarchy)
                        continue;

                    string value = text.text;
                    if (string.IsNullOrEmpty(value) || !ContainsLabel(value, needles))
                        continue;

                    Button button = text.GetComponentInParent<Button>();
                    if (button == null || !button.isActiveAndEnabled || !button.interactable)
                    {
                        if (VerboseDiagnostics && Time.unscaledTime >= nextLabelMissLogTime)
                        {
                            nextLabelMissLogTime = Time.unscaledTime + 2f;
                            MelonLogger.Msg("[AutoMerge] label '" + value + "' without active button (" + source + ")");
                        }

                        continue;
                    }

                    button.onClick.Invoke();
                    MelonLogger.Msg("[AutoMerge] pressed '" + value + "' (" + source + ")");
                    return true;
                }
            }
            catch (Exception ex)
            {
                LogGuiErrorThrottled(ex);
            }

            return false;
        }

        private static bool ContainsLabel(string value, string[] needles)
        {
            for (int i = 0; i < needles.Length; i++)
            {
                if (value.IndexOf(needles[i], StringComparison.OrdinalIgnoreCase) >= 0)
                    return true;
            }

            return false;
        }

        private void LogPreviewState(ChatPanel chat, GameObject preview)
        {
            try
            {
                Button[] buttons = preview.GetComponentsInChildren<Button>(true);
                int active = 0;
                string names = string.Empty;

                if (buttons != null)
                {
                    foreach (Button b in buttons)
                    {
                        if (b == null || !b.isActiveAndEnabled || !b.interactable)
                            continue;

                        active++;
                        if (names.Length < 200)
                            names += " '" + b.gameObject.name + "'";
                    }
                }

                MelonLogger.Msg("[AutoMerge] story preview: buttons=" + active + names + " wait=" + DescribePreviewWait(chat));
            }
            catch (Exception ex)
            {
                LogGuiErrorThrottled(ex);
            }
        }

        private static string DescribePreviewWait(ChatPanel chat)
        {
            try
            {
                Il2CppSystem.Threading.Tasks.TaskCompletionSource<bool> cs = chat.printPreviewCS;
                if (cs == null)
                    return "none";

                Il2CppSystem.Threading.Tasks.Task task = cs.Task;
                if (task == null || task.IsCompleted)
                    return "done";

                return "pending";
            }
            catch (Exception ex)
            {
                return "error:" + ex.GetType().Name;
            }
        }

        private bool TryClickAnswer(ChatPanel chat)
        {
            if (Time.unscaledTime < nextAnswerClickTime)
                return false;

            var panels = chat.answerPanels;
            if (panels == null)
                return false;

            // Answer only when the game is really waiting for it: a message is
            // on screen, the last printed line is the character's, and the
            // current block still expects a variant. Pressing answers on an
            // answered/finished chat used to burn the whole "answers" supply
            // and pop up "Пополнить запас ответов".
            if (!IsWaitingForAnswer(chat))
                return false;

            // Dates spend one "answer" (chat energy) per choice. Without it
            // the game just opens the refill popup, so keep quiet until the
            // supply is restored instead of retrying every click.
            if (!HasAnswerEnergy(chat))
            {
                if (!answerWaitingForEnergy || Time.unscaledTime >= nextAnswerEnergyLogTime)
                {
                    answerWaitingForEnergy = true;
                    nextAnswerEnergyLogTime = Time.unscaledTime + 10f;
                    MelonLogger.Msg("[AutoMerge] answers: 0 left, waiting for restore");
                }

                return false;
            }

            if (answerWaitingForEnergy)
            {
                answerWaitingForEnergy = false;
                MelonLogger.Msg("[AutoMerge] answers: restored, resuming");
            }

            int wrong = GetWrongVariant(chat);
            AnswerPanel best = null;

            for (int i = 0; i < panels.Length; i++)
            {
                AnswerPanel panel = panels[i];
                if (panel == null || !panel.gameObject.activeInHierarchy)
                    continue;

                Button button = panel.btn;
                if (button == null || !button.interactable)
                    continue;

                if (best == null)
                    best = panel;

                if (wrong >= 0 && panel.inx == wrong)
                    continue;

                best = panel;
                break;
            }

            if (best == null)
                return false;

            nextAnswerClickTime = Time.unscaledTime + 0.4f;
            MelonLogger.Msg("[AutoMerge] answer: inx=" + best.inx + " wrong=" + wrong + " panels=" + DescribeAnswerPanels(chat));
            best.OnClicked();
            return true;
        }

        private bool IsWaitingForAnswer(ChatPanel chat)
        {
            try
            {
                // The chat is idle (she has not sent a message) or the player
                // has already replied and her next line is still printing.
                if (!chat.chatHasMessage || !chat.lastMessageWasChar)
                    return false;

                StoryHandler story = chat.shownStory;
                if (story != null && story.IsCompleted)
                    return false;

                // "Try again" / failed date screen: the story is over, do not
                // answer into it.
                GameObject resetPanel = chat.resetPanel;
                if (resetPanel != null && resetPanel.activeInHierarchy)
                    return false;

                // The game keeps the block that is currently being answered;
                // it is null between questions.
                return chat.answerBlock != null;
            }
            catch (Exception ex)
            {
                LogGuiErrorThrottled(ex);
                return false;
            }
        }

        private bool HasAnswerEnergy(ChatPanel chat)
        {
            try
            {
                Player player = chat.player;
                if (player == null)
                    return true;

                EnergyRestoreHandler handler = player.ChatEnergyRestoreHandler;
                if (handler == null)
                    return true;

                return handler.Energy > 0;
            }
            catch (Exception ex)
            {
                LogGuiErrorThrottled(ex);
                return true;
            }
        }

        private string DescribeAnswerPanels(ChatPanel chat)
        {
            var panels = chat.answerPanels;
            if (panels == null)
                return "none";

            string text = string.Empty;

            try
            {
                for (int i = 0; i < panels.Length; i++)
                {
                    AnswerPanel panel = panels[i];
                    if (panel == null)
                    {
                        text += " [null]";
                        continue;
                    }

                    string state = (panel.gameObject.activeInHierarchy ? "a" : "-");

                    Button button = panel.btn;
                    if (button != null && button.interactable)
                        state += "i";

                    text += " [" + panel.inx + " " + state + "]";
                }
            }
            catch (Exception ex)
            {
                text += " err:" + ex.GetType().Name;
            }

            return text;
        }

        private int GetWrongVariant(ChatPanel chat)
        {
            try
            {
                StoryHandler.Block block = chat.answerBlock;
                if (block != null)
                    return block.WrongVariant;
            }
            catch (Exception ex)
            {
                LogGuiErrorThrottled(ex);
            }

            return -1;
        }

        private void SkipDialogPopups()
        {
            if (timeScaleBoosted)
                return;

            DialogPopup popup = FindActivePopup<DialogPopup>();
            DialogPopup2 popup2 = FindActivePopup<DialogPopup2>();

            if (popup == null && popup2 == null)
            {
                handledDialogId = 0;
                handledDialog2Id = 0;
                dialogSkipPressed = false;
                dialog2SkipPressed = false;
                return;
            }

            if (popup != null)
                HandleDialogPopup(popup);

            if (popup2 != null)
                HandleDialogPopup2(popup2);
        }

        private static T FindActivePopup<T>() where T : UnityEngine.Object
        {
            T[] popups = UnityEngine.Object.FindObjectsOfType<T>();
            if (popups == null)
                return null;

            for (int i = 0; i < popups.Length; i++)
            {
                T item = popups[i];
                if (item == null)
                    continue;

                Behaviour behaviour = item as Behaviour;
                if (behaviour != null && !behaviour.isActiveAndEnabled)
                    continue;

                return item;
            }

            return null;
        }

        private void HandleDialogPopup(DialogPopup popup)
        {
            int id = popup.GetInstanceID();

            if (id != handledDialogId)
            {
                handledDialogId = id;
                dialogSkipPressed = false;
                dialogSkipPressedAt = 0f;
                dialogOpenedAt = Time.unscaledTime;
            }

            if (VerboseDiagnostics && Time.unscaledTime >= nextPopupDiagTime)
            {
                nextPopupDiagTime = Time.unscaledTime + 1f;
                LogPopupState("dialog", id, popup.skipAllBtn, popup.nextBtn,
                    popup.isSkipClicked, null, popup.openCloseCS, popup.currentPreviewCs);
            }

            // Never touch a dialog that is still opening or closing.
            if (!IsDialogStageReady(popup.openCloseCS) && Time.unscaledTime - dialogOpenedAt < 1.5f)
                return;

            if (!dialogSkipPressed)
            {
                if (popup.isSkipClicked)
                {
                    dialogSkipPressed = true;
                    dialogSkipPressedAt = Time.unscaledTime;
                    return;
                }

                // "Skip all" finishes the whole dialog in one press.
                if (TryPressButton(popup.skipAllBtn))
                {
                    dialogSkipPressed = true;
                    dialogSkipPressedAt = Time.unscaledTime;
                    MelonLogger.Msg("[AutoMerge] dialog: pressed skip-all");
                    return;
                }
            }
            else if (Time.unscaledTime - dialogSkipPressedAt < 1.5f)
            {
                // Give "skip all" time to finish; if it did nothing, fall back
                // to pressing "next" below.
                return;
            }

            if (Time.unscaledTime < nextDialogNextTime)
                return;

            nextDialogNextTime = Time.unscaledTime + 0.4f;

            // The visible "Далее >>" is not the nextBtn component (it is often
            // disabled); the game advances from its own handler/click zone.
            try
            {
                popup.PreviewOrSkipProcess();
                return;
            }
            catch (Exception ex)
            {
                LogGuiErrorThrottled(ex);
            }

            if (TryPressButton(popup.nextBtn))
                return;

            if (TryPressButton(popup.bg))
                return;

            if (TryPressLabelButton(NextLabels, "dialog next"))
                return;

            TryCompleteWait(popup.currentPreviewCs);
        }

        private void HandleDialogPopup2(DialogPopup2 popup)
        {
            int id = popup.GetInstanceID();

            if (id != handledDialog2Id)
            {
                handledDialog2Id = id;
                dialog2SkipPressed = false;
                dialog2SkipPressedAt = 0f;
                dialog2OpenedAt = Time.unscaledTime;
            }

            if (VerboseDiagnostics && Time.unscaledTime >= nextPopupDiagTime)
            {
                nextPopupDiagTime = Time.unscaledTime + 1f;
                LogPopupState("dialog2", id, popup.skipAllBtn, popup.nextBtn,
                    popup.isSkipClicked, popup.canAdvance, popup.openCloseCS, popup.currentPreviewCs);
            }

            if (!IsDialogStageReady(popup.openCloseCS) && Time.unscaledTime - dialog2OpenedAt < 1.5f)
                return;

            if (!dialog2SkipPressed)
            {
                if (popup.isSkipClicked)
                {
                    dialog2SkipPressed = true;
                    dialog2SkipPressedAt = Time.unscaledTime;
                    return;
                }

                if (TryPressButton(popup.skipAllBtn))
                {
                    dialog2SkipPressed = true;
                    dialog2SkipPressedAt = Time.unscaledTime;
                    MelonLogger.Msg("[AutoMerge] dialog2: pressed skip-all");
                    return;
                }
            }
            else if (Time.unscaledTime - dialog2SkipPressedAt < 1.5f)
            {
                return;
            }

            if (Time.unscaledTime < nextDialogNextTime)
                return;

            nextDialogNextTime = Time.unscaledTime + 0.4f;

            // OnNextBtn is exactly what the "Далее >>" tap runs.
            try
            {
                popup.OnNextBtn();
                return;
            }
            catch (Exception ex)
            {
                LogGuiErrorThrottled(ex);
            }

            if (TryPressButton(popup.nextBtn))
                return;

            if (TryPressButton(popup.bg))
                return;

            if (TryPressLabelButton(NextLabels, "dialog2 next"))
                return;

            TryCompleteWait(popup.currentPreviewCs);
        }

        private static void TryCompleteWait(Il2CppSystem.Threading.Tasks.TaskCompletionSource<bool> cs)
        {
            try
            {
                if (cs == null)
                    return;

                Il2CppSystem.Threading.Tasks.Task task = cs.Task;
                if (task != null && !task.IsCompleted)
                    cs.TrySetResult(true);
            }
            catch (Exception)
            {
            }
        }

        private void LogPopupState(string tag, int id, Button skip, Button next, bool isSkipClicked,
            bool? canAdvance, Il2CppSystem.Threading.Tasks.TaskCompletionSource<bool> openClose,
            Il2CppSystem.Threading.Tasks.TaskCompletionSource<bool> preview)
        {
            try
            {
                string text = "[AutoMerge] " + tag + " id=" + id +
                    " skip=" + DescribeButton(skip) +
                    " next=" + DescribeButton(next) +
                    " isSkip=" + isSkipClicked;

                if (canAdvance.HasValue)
                    text += " canAdv=" + canAdvance.Value;

                text += " open=" + DescribeWait(openClose) + " preview=" + DescribeWait(preview);
                MelonLogger.Msg(text);
            }
            catch (Exception ex)
            {
                LogGuiErrorThrottled(ex);
            }
        }

        private static string DescribeButton(Button button)
        {
            if (button == null)
                return "none";

            return (button.isActiveAndEnabled ? "on" : "off") + (button.interactable ? "+" : "-");
        }

        private static string DescribeWait(Il2CppSystem.Threading.Tasks.TaskCompletionSource<bool> cs)
        {
            try
            {
                if (cs == null)
                    return "none";

                Il2CppSystem.Threading.Tasks.Task task = cs.Task;
                if (task == null || task.IsCompleted)
                    return "done";

                return "pending";
            }
            catch (Exception ex)
            {
                return "err:" + ex.GetType().Name;
            }
        }

        private static bool IsDialogStageReady(Il2CppSystem.Threading.Tasks.TaskCompletionSource<bool> cs)
        {
            if (cs == null)
                return true;

            Il2CppSystem.Threading.Tasks.Task task = cs.Task;
            return task == null || task.IsCompleted;
        }

        private static bool TryPressButton(Button button)
        {
            if (button == null || !button.isActiveAndEnabled || !button.interactable)
                return false;

            button.onClick.Invoke();
            return true;
        }

        private void TryAutoClaim()
        {
            if (!autoClaimEnabled)
                return;
            if (Time.unscaledTime < nextClaimScanTime)
                return;

            nextClaimScanTime = Time.unscaledTime + 0.2f;

            try
            {
                Button[] buttons = UnityEngine.Object.FindObjectsOfType<Button>();
                if (buttons == null || buttons.Length == 0)
                    return;

                Button target = null;
                int targetPriority = int.MaxValue;

                foreach (Button button in buttons)
                {
                    if (button == null || !button.isActiveAndEnabled || !button.interactable)
                        continue;

                    int priority;
                    if (!IsRewardClaimLabel(GetButtonLabel(button), out priority))
                        continue;

                    int id = button.GetInstanceID();
                    float until;
                    if (claimCooldowns.TryGetValue(id, out until) && Time.unscaledTime < until)
                        continue;

                    if (priority < targetPriority)
                    {
                        targetPriority = priority;
                        target = button;
                    }
                }

                if (target != null)
                {
                    claimCooldowns[target.GetInstanceID()] = Time.unscaledTime + 0.5f;
                    target.onClick.Invoke();
                }

                if (claimCooldowns.Count > 300)
                    claimCooldowns.Clear();
            }
            catch (Exception ex)
            {
                LogGuiErrorThrottled(ex);
            }
        }

        private void UpdateGameInputGuard()
        {
            bool shouldSuppress = IsPointerOverOverlay();
            if (shouldSuppress == gameInputSuppressed)
                return;

            gameInputSuppressed = shouldSuppress;

            try
            {
                if (shouldSuppress)
                {
                    if (cachedCameraMove == null)
                        cachedCameraMove = UnityEngine.Object.FindObjectOfType<CameraMoveStandalone>();
                    if (cachedCameraMove != null)
                    {
                        cachedCameraMove.isMouseDrag = false;
                        cachedCameraMove.enabled = false;
                    }

                    if (cachedBoardDrag == null)
                        cachedBoardDrag = UnityEngine.Object.FindObjectOfType<BoardDragManager>();
                    if (cachedBoardDrag != null)
                    {
                        cachedBoardDrag.isDrag = false;
                        cachedBoardDrag.enabled = false;
                    }
                }
                else
                {
                    if (cachedCameraMove != null)
                    {
                        cachedCameraMove.isMouseDrag = false;
                        cachedCameraMove.enabled = true;
                    }
                    if (cachedBoardDrag != null)
                    {
                        cachedBoardDrag.isDrag = false;
                        cachedBoardDrag.enabled = true;
                    }
                }
            }
            catch (Exception ex)
            {
                MelonLogger.Warning("[AutoMerge] Input guard error: " + ex.GetType().Name + ": " + ex.Message);
            }
        }

        private bool EnsureBoard()
        {
            if (cachedBoard != null && cachedBoard.isActiveAndEnabled)
                return true;

            BoardManager[] boards = UnityEngine.Object.FindObjectsOfType<BoardManager>();
            if (boards == null || boards.Length == 0) return false;

            foreach (BoardManager b in boards)
            {
                if (b != null && b.isActiveAndEnabled)
                {
                    cachedBoard = b;
                    return true;
                }
            }
            return false;
        }

        private static bool IsMoveTweenActive(GridItemView view)
        {
            if (view == null || MoveTweenProp == null) return false;
            try
            {
                object tweenObj = MoveTweenProp.GetValue(view, null);
                if (tweenObj == null) return false;

                PropertyInfo activeProp = tweenObj.GetType().GetProperty("active", BindingFlags.Instance | BindingFlags.Public);
                if (activeProp != null && activeProp.PropertyType == typeof(bool))
                    return (bool)activeProp.GetValue(tweenObj, null);
            }
            catch
            {
            }
            return false;
        }

        private static bool IsBubbleItem(Item item)
        {
            return item != null && item.Wrapper == ItemWrapperType.Bubble;
        }

        private string GetInvalidReason(GridItemView view)
        {
            if (view == null) return "view==null";
            if (!view.isActiveAndEnabled) return "!isActiveAndEnabled";
            if (!view.gameObject.activeInHierarchy) return "!activeInHierarchy";
            if (view.isReleaseProcess) return "isReleaseProcess";
            if (view.isDragging) return "isDragging";
            if (IsMoveTweenActive(view)) return "moveTween.active";
            if (view.Slot == null) return "Slot==null";
            if (view.Slot.ItemView != view) return "Slot.ItemView!=view";
            if (view.Item == null) return "Item==null";
            if (view.Item.IsWrappedBoxOrWeb) return "IsWrappedBoxOrWeb";
            return null;
        }

        private bool IsValidBoardItem(GridItemView view)
        {
            return GetInvalidReason(view) == null;
        }

        private bool TryUnlockOneBubble()
        {
            if (Time.unscaledTime < nextBubbleTime)
                return false;
            nextBubbleTime = Time.unscaledTime + BubbleAttemptInterval;

            try
            {
                var player = cachedBoard.player;
                if (player == null)
                    return false;

                var slots = cachedBoard.slots;
                if (slots == null)
                    return false;

                foreach (var slot in slots)
                {
                    if (slot == null) continue;

                    GridItemView view = slot.ItemView;
                    if (view == null) continue;

                    Item item = view.Item;
                    if (item == null || !IsBubbleItem(item)) continue;
                    if (!view.isActiveAndEnabled || !view.gameObject.activeInHierarchy) continue;
                    if (view.isDragging || view.isReleaseProcess || IsMoveTweenActive(view)) continue;

                    ItemPrice price = item.UnlockBubblePrice;
                    if (price.Type != ResourceType.Crystal)
                        continue;

                    int amount = price.Amount;
                    if (amount < 0) continue;

                    int balance = player.GetResourceCount(ResourceType.Crystal);
                    if (balance - amount < CrystalSafeThreshold)
                        continue;

                    if (cachedBoard.TryUnlockWrapper(view))
                        return true;
                }
            }
            catch (Exception ex)
            {
                MelonLogger.Warning("[AutoMerge] Bubble unlock error: " + ex.GetType().Name + ": " + ex.Message);
            }
            return false;
        }

        private bool TryOpenOneChest()
        {
            if (Time.unscaledTime < nextChestTime)
                return false;

            if (cachedBoard == null || !cachedBoard.isActiveAndEnabled)
                return false;

            // When the board has no free cell, opening a chest just shows
            // "Board is full" and wastes a charge. Merge/collect first.
            if (!HasFreeBoardSlot())
            {
                chestTargetView = null;
                chestTargetTaps = 0;
                chestTargetDeadline = 0f;
                return false;
            }

            nextChestTime = Time.unscaledTime + ChestAttemptInterval;

            try
            {
                // The game needs two taps on a chest: the first one selects it,
                // the second one actually opens it. Keep tapping the same chest
                // until its charges are gone, then move to the next one.
                if (chestTargetView != null && chestTargetTaps < ChestMaxTaps &&
                    Time.unscaledTime < chestTargetDeadline && IsChestView(chestTargetView))
                {
                    if (TryTapChest(chestTargetView, "repeat"))
                    {
                        chestTargetTaps++;
                        return true;
                    }
                }
                else
                {
                    ReleaseChestTarget();
                }

                var slots = cachedBoard.slots;
                if (slots == null)
                    return false;

                if (chestCooldowns.Count > 256)
                    chestCooldowns.Clear();

                foreach (var slot in slots)
                {
                    if (slot == null) continue;

                    GridItemView view = slot.ItemView;
                    if (view == null) continue;

                    Item item = view.Item;
                    if (item == null || item.ItemType != MergeItemType.Chest) continue;
                    if (item.IsWrappedBoxOrWeb) continue;

                    int id = view.GetInstanceID();
                    float until;
                    if (chestCooldowns.TryGetValue(id, out until) && Time.unscaledTime < until)
                        continue;

                    chestTargetView = view;
                    chestTargetTaps = 0;
                    chestTargetDeadline = Time.unscaledTime + ChestOpenTimeout;

                    if (TryTapChest(view, "start"))
                    {
                        chestTargetTaps = 1;
                        return true;
                    }
                }
            }
            catch (Exception ex)
            {
                MelonLogger.Warning("[AutoMerge] Chest open error: " + ex.GetType().Name + ": " + ex.Message);
                ReleaseChestTarget();
            }

            return false;
        }

        private bool HasFreeBoardSlot()
        {
            if (cachedBoard == null)
                return false;

            try
            {
                var slots = cachedBoard.slots;
                if (slots == null)
                    return false;

                foreach (var slot in slots)
                {
                    if (slot == null || slot.isClosed)
                        continue;

                    GridItemView view = slot.ItemView;
                    if (view == null)
                        return true;

                    if (view.Item == null)
                        return true;
                }
            }
            catch
            {
            }

            return false;
        }

        private static bool IsChestView(GridItemView view)
        {
            try
            {
                if (view == null)
                    return false;

                Item item = view.Item;
                return item != null && item.ItemType == MergeItemType.Chest;
            }
            catch
            {
                return false;
            }
        }

        private bool TryTapChest(GridItemView view, string phase)
        {
            if (view == null)
                return false;

            Item item = view.Item;
            if (item == null || item.ItemType != MergeItemType.Chest)
                return false;

            // A locked/wrapped chest must be unlocked by the player first.
            if (item.IsWrappedBoxOrWeb)
                return false;

            if (!view.isActiveAndEnabled || !view.gameObject.activeInHierarchy)
                return false;

            if (view.isDragging || view.isReleaseProcess || IsMoveTweenActive(view))
                return false;

            if (VerboseDiagnostics)
                MelonLogger.Msg("[AutoMerge] chest tap (" + phase + "): " + item.Id +
                    " taps=" + (chestTargetTaps + 1));

            // Exactly what a player tap does; the second tap opens the chest.
            cachedBoard.HandleClick(view);
            return true;
        }

        private void ReleaseChestTarget()
        {
            if (chestTargetView == null)
                return;

            try
            {
                chestCooldowns[chestTargetView.GetInstanceID()] = Time.unscaledTime + ChestRetryCooldown;
            }
            catch
            {
            }

            chestTargetView = null;
            chestTargetTaps = 0;
            chestTargetDeadline = 0f;
        }

        private bool TryMergeOnePair()
        {
            try
            {
                if (TryMergeInMergeableGroups())
                    return true;
                return TryMergeFromSlots();
            }
            catch (Exception ex)
            {
                MelonLogger.Warning("[AutoMerge] Merge error: " + ex.GetType().Name + ": " + ex.Message);
            }
            return false;
        }

        private bool TryMergeInMergeableGroups()
        {
            var mergeableDict = cachedBoard.mergeableItems;
            if (mergeableDict == null || mergeableDict.Count == 0)
                return false;

            RefreshQuestProtection();

            foreach (var entry in mergeableDict)
            {
                var itemsList = entry.Value;
                if (itemsList == null) continue;

                List<GridItemView> candidates = new List<GridItemView>();
                foreach (var candidate in itemsList)
                {
                    if (candidate == null) continue;
                    if (GetInvalidReason(candidate) != null) continue;
                    if (IsBubbleItem(candidate.Item)) continue;
                    candidates.Add(candidate);
                }

                if (candidates.Count < 2) continue;

                string itemId = candidates[0].Item.Id;
                int need = GetQuestNeed(itemId, candidates);
                if (candidates.Count - 2 < need) continue;

                GridItemView item1;
                GridItemView item2;
                if (!SelectPair(candidates, out item1, out item2))
                    continue;

                if (item1.Slot == null || item2.Slot == null || item1.Slot == item2.Slot)
                    continue;

                cachedBoard.HandleMove(item1, item2.Slot);
                return true;
            }

            return false;
        }

        private bool TryMergeFromSlots()
        {
            var slots = cachedBoard.slots;
            if (slots == null) return false;

            RefreshQuestProtection();

            Dictionary<string, List<GridItemView>> groups = new Dictionary<string, List<GridItemView>>();
            foreach (var slot in slots)
            {
                if (slot == null) continue;

                GridItemView view = slot.ItemView;
                if (view == null) continue;
                if (GetInvalidReason(view) != null) continue;
                if (IsBubbleItem(view.Item)) continue;
                if (!view.Item.CanMerge) continue;

                string key = view.Item.Id + "|" + view.Item.Level;
                List<GridItemView> list;
                if (!groups.TryGetValue(key, out list))
                {
                    list = new List<GridItemView>();
                    groups[key] = list;
                }
                list.Add(view);
            }

            foreach (var pair in groups)
            {
                List<GridItemView> candidates = pair.Value;
                if (candidates.Count < 2) continue;

                string itemId = candidates[0].Item.Id;
                int need = GetQuestNeed(itemId, candidates);
                if (candidates.Count - 2 < need) continue;

                GridItemView item1;
                GridItemView item2;
                if (!SelectPair(candidates, out item1, out item2)) continue;
                if (item1.Slot == null || item2.Slot == null || item1.Slot == item2.Slot) continue;

                cachedBoard.HandleMove(item1, item2.Slot);
                return true;
            }

            return false;
        }

        private bool SelectPair(List<GridItemView> candidates, out GridItemView first, out GridItemView second)
        {
            first = null;
            second = null;

            if (questProtectionEnabled)
            {
                for (int i = 0; i < candidates.Count; i++)
                {
                    for (int j = i + 1; j < candidates.Count; j++)
                    {
                        if (IsQuestProtected(candidates[i]) || IsQuestProtected(candidates[j]))
                            continue;
                        first = candidates[i];
                        second = candidates[j];
                        return true;
                    }
                }
            }

            if (candidates.Count >= 2)
            {
                first = candidates[0];
                second = candidates[1];
                return true;
            }
            return false;
        }

        private int GetQuestNeed(string itemId, List<GridItemView> candidates)
        {
            if (!questProtectionEnabled)
                return 0;

            int need = 0;
            if (!string.IsNullOrEmpty(itemId))
            {
                int questNeed;
                if (questNeedCounts.TryGetValue(itemId, out questNeed))
                    need = questNeed;
            }

            if (need == 0 && candidates != null && candidates.Exists(IsQuestProtected))
                need = 1;

            return need;
        }

        private bool IsQuestProtected(GridItemView view)
        {
            if (!questProtectionEnabled) return false;
            if (view == null || view.Item == null) return false;
            if (view.canBeUsedByQuests) return true;

            string id = view.Item.Id;
            return !string.IsNullOrEmpty(id) && questProtectedIds.Contains(id);
        }

        private void RefreshQuestProtection()
        {
            if (!questProtectionEnabled)
                return;

            if (Time.unscaledTime < nextQuestRefreshTime)
                return;
            nextQuestRefreshTime = Time.unscaledTime + QuestRefreshInterval;

            questNeedCounts.Clear();
            questProtectedIds.Clear();

            try
            {
                if (cachedQuests == null || !cachedQuests.isActiveAndEnabled)
                    cachedQuests = UnityEngine.Object.FindObjectOfType<QuestsService>();
                if (cachedQuests == null) return;

                var active = cachedQuests.quests;
                if (active == null) return;

                var questEnumerator = active.GetEnumerator();
                while (questEnumerator.MoveNext())
                {
                    var quest = questEnumerator.Current;
                    if (quest == null) continue;

                    var reqs = quest.RequirementData;
                    if (reqs == null) continue;

                    for (int i = 0; i < reqs.Length; i++)
                    {
                        var req = reqs[i];
                        if (req == null || req.IsCompleted) continue;

                        string id = req.Id;
                        if (string.IsNullOrEmpty(id)) continue;

                        int need = req.TargetCount > 0 ? req.TargetCount : 1;
                        int previous;
                        if (questNeedCounts.TryGetValue(id, out previous) && previous > need)
                            need = previous;

                        questNeedCounts[id] = need;
                        questProtectedIds.Add(id);
                    }
                }
            }
            catch (Exception ex)
            {
                MelonLogger.Warning("[AutoMerge] Quest scan error: " + ex.GetType().Name + ": " + ex.Message);
            }
        }

        private void TryCollectOneResource()
        {
            try
            {
                var items = cachedBoard.availableItems;
                if (items == null || items.Count == 0) return;

                foreach (GridItemView view in items)
                {
                    if (!IsValidBoardItem(view)) continue;
                    if (IsBubbleItem(view.Item)) continue;

                    Item item = view.Item;
                    if (item.IsMaxLevel && item.ItemType.ToString().IndexOf("Resource", StringComparison.OrdinalIgnoreCase) >= 0)
                    {
                        cachedBoard.CollectResource(view);
                        return;
                    }
                }
            }
            catch (Exception ex)
            {
                MelonLogger.Warning("[AutoMerge] Collect error: " + ex.Message);
            }
        }
    }
}
