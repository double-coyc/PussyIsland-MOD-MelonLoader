using System;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using System.Text.Json;
using MelonLoader;
using UnityEngine;

namespace AutoMergePlugin
{
    [Serializable]
    public class ResourceSetting
    {
        public int amount = 0;
        public bool keep = false;
    }

    [Serializable]
    public class ModSettings
    {
        public int schemaVersion = 1;

        // Original 8 toggles (all ON by default).
        public bool autoMerge = true;
        public bool autoCollect = true;
        public bool autoOpenChests = true;
        public bool autoBubble = true;
        public bool autoClaim = true;
        public bool instantReveal = true;
        public bool autoSkipDialogs = true;
        public bool questProtection = true;

        // 2.0.0 features.
        public bool autoClaimQuests = true;
        public bool freePurchases = true;
        public bool autoResources = true;

        public bool autoUpgradeCards = true;
        public int cardMode = 1;
        public int cardTargetDefault = 0;
        public Dictionary<string, int> cardTargets = new Dictionary<string, int>();

        public bool autoInventory = true;
        public bool autoSell = true;
        public bool autoExpandInventory = true;

        public bool autoUpgradeBuildings = true;

        // Automatically closes paid/advertising offer popups that block the game.
        public bool autoCloseOffers = true;

        // Idle easter egg overlay (hidden toggle revealed by 5 version clicks).
        public bool enableEasterEggs = true;

        // Action delay preset: 2 = 2x, 3 = 3x, 4 = Max (per-action floors).
        public int speedPreset = 2;
        // Experimental: force-complete DOTween move animations / skip fly-in.
        public bool disableAnimations = false;

        public bool autoApply = true;
        public Dictionary<string, ResourceSetting> resources = new Dictionary<string, ResourceSetting>();

        // UI state and appearance (persisted).
        public float overlayX = 16f;
        public float overlayY = 16f;
        public bool overlayVisible = false;
        public bool collapsed = false;
        public int activeTab = 0;
        public int cardPage = 0;
        public int accentPreset = 0;
        public float uiOpacity = 0.92f;
        public float uiScale = 1.0f;
        public int uiFontSize = 12;
        public string colorBackground = "#121724";
        public string colorText = "#FFFFFF";
        public string colorToggleOn = "#409E61";
        public string colorToggleOff = "#9E5454";
        public string colorAccent = "#408CF2";
    }

    public partial class AutoMergeMod
    {
        private const int CardMaxDisplayFallback = 20;
        private const int CardTabPageSize = 8;

        private static readonly JsonSerializerOptions SettingsJsonOptions = new JsonSerializerOptions
        {
            IncludeFields = true,
            WriteIndented = true,
            PropertyNameCaseInsensitive = true
        };

        private string settingsPath = string.Empty;
        private string legacySettingsPath = string.Empty;
        private ModSettings draftSettings = new ModSettings();
        private ModSettings settings = new ModSettings();
        private DateTime lastSettingsWriteUtc = DateTime.MinValue;
        private float nextSettingsWatchTime = 0f;

        private void InitializeSettings()
        {
            try
            {
                string dir = Path.GetDirectoryName(Assembly.GetExecutingAssembly().Location);
                if (string.IsNullOrEmpty(dir))
                    dir = Directory.GetCurrentDirectory();
                settingsPath = Path.Combine(dir, "UltimatePIMOD.settings.json");
                legacySettingsPath = Path.Combine(dir, "AutoMerge.settings.json");
            }
            catch (Exception ex)
            {
                settingsPath = "UltimatePIMOD.settings.json";
                legacySettingsPath = "AutoMerge.settings.json";
                MelonLogger.Warning("settings path error: " + ex.GetType().Name + ": " + ex.Message);
            }

            draftSettings = new ModSettings();
            bool loaded = false;
            bool migrated = false;
            if (!string.IsNullOrEmpty(settingsPath) && File.Exists(settingsPath))
            {
                loaded = TryLoadSettingsFromDisk(applyUiFields: true);
            }
            else if (!string.IsNullOrEmpty(legacySettingsPath) && File.Exists(legacySettingsPath))
            {
                string resolvedPath = settingsPath;
                settingsPath = legacySettingsPath;
                loaded = TryLoadSettingsFromDisk(applyUiFields: true);
                settingsPath = resolvedPath;
                migrated = loaded;
            }

            if (!loaded)
            {
                draftSettings = new ModSettings();
                lastSettingsWriteUtc = DateTime.MinValue;
            }

            EnsureResourceDefaults(draftSettings);
            EnsureResourceDefaults(settings);
            RebuildInputBuffers();
            if (!loaded)
                ApplyUiFieldsFromDraft();
            else if (migrated)
                SaveDraftSettingsToDisk();

            MelonLogger.Msg("settings loaded=" + loaded + " migrated=" + migrated +
                " path=" + settingsPath);
        }

        private static float GetSpeedDivisor(int preset)
        {
            return preset == 3 ? 3f : 2f;
        }

        private static float ScaleDelayForSettings(ModSettings s, float baseDelay, float minDelay)
        {
            if (s == null)
                return baseDelay;
            if (s.speedPreset >= 4)
                return minDelay;
            float scaled = baseDelay / GetSpeedDivisor(s.speedPreset);
            return scaled < minDelay ? minDelay : scaled;
        }

        private float ScaledDelay(float baseDelay, float minDelay)
        {
            return ScaleDelayForSettings(settings, baseDelay, minDelay);
        }

        private static string GetSpeedPresetLabel(int preset)
        {
            if (preset >= 4)
                return "Макс";
            if (preset == 3)
                return "3x";
            return "2x";
        }

        private bool TryLoadSettingsFromDisk(bool applyUiFields)
        {
            try
            {
                if (string.IsNullOrEmpty(settingsPath) || !File.Exists(settingsPath))
                    return false;

                DateTime mtime = File.GetLastWriteTimeUtc(settingsPath);
                string json = File.ReadAllText(settingsPath);
                if (string.IsNullOrWhiteSpace(json))
                    return false;

                bool hasUiFields = false;
                try
                {
                    using (JsonDocument doc = JsonDocument.Parse(json))
                    {
                        if (doc.RootElement.ValueKind == JsonValueKind.Object)
                            hasUiFields = JsonHasUiFields(doc.RootElement);
                    }
                }
                catch
                {
                }

                ModSettings loaded = new ModSettings();
                using (JsonDocument doc = JsonDocument.Parse(json))
                {
                    ApplyJsonToSettings(loaded, doc);
                    MigrateLegacyColors(loaded, doc.RootElement);
                }

                EnsureResourceDefaults(loaded);
                draftSettings = loaded;
                draftDirty = false;
                lastSettingsWriteUtc = mtime;
                if (applyUiFields && hasUiFields)
                    ApplyUiFieldsFromDraft();
                else if (applyUiFields)
                    SyncUiFieldsToDraft();
                return true;
            }
            catch (Exception ex)
            {
                MelonLogger.Warning("settings load error: " + ex.GetType().Name + ": " + ex.Message);
                return false;
            }
        }

        private static void EnsureResourceDefaults(ModSettings s)
        {
            if (s == null)
                return;

            if (s.resources == null)
                s.resources = new Dictionary<string, ResourceSetting>();

            if (ResourceDefs != null)
            {
                for (int i = 0; i < ResourceDefs.Length; i++)
                {
                    ResourceDef def = ResourceDefs[i];
                    ResourceSetting rs;
                    if (!s.resources.TryGetValue(def.Key, out rs) || rs == null)
                    {
                        rs = new ResourceSetting();
                        s.resources[def.Key] = rs;
                    }
                }
            }

            if (s.cardTargets == null)
                s.cardTargets = new Dictionary<string, int>();

            if (s.cardMode != 1 && s.cardMode != 2)
                s.cardMode = 1;
            if (s.activeTab < 0 || s.activeTab > 5)
                s.activeTab = 0;
            if (s.cardPage < 0)
                s.cardPage = 0;
            if (s.cardTargetDefault < 0)
                s.cardTargetDefault = 0;
            if (s.cardTargetDefault > CardMaxDisplayFallback)
                s.cardTargetDefault = CardMaxDisplayFallback;
            if (s.speedPreset != 2 && s.speedPreset != 3 && s.speedPreset != 4)
                s.speedPreset = 2;
            if (s.accentPreset < 0 || s.accentPreset > 5)
                s.accentPreset = 0;
            if (float.IsNaN(s.uiOpacity) || float.IsInfinity(s.uiOpacity))
                s.uiOpacity = 0.92f;
            if (s.uiOpacity < MinUiOpacity)
                s.uiOpacity = MinUiOpacity;
            if (s.uiOpacity > 1f)
                s.uiOpacity = 1f;
            if (float.IsNaN(s.uiScale) || float.IsInfinity(s.uiScale))
                s.uiScale = 1f;
            if (s.uiScale < MinOverlayScale)
                s.uiScale = MinOverlayScale;
            if (s.uiScale > MaxOverlayScale)
                s.uiScale = MaxOverlayScale;
            if (s.uiFontSize < MinUiFontSize)
                s.uiFontSize = MinUiFontSize;
            if (s.uiFontSize > MaxUiFontSize)
                s.uiFontSize = MaxUiFontSize;
            s.colorBackground = NormalizeHexColor(s.colorBackground, DefaultColorBackground);
            s.colorText = NormalizeHexColor(s.colorText, DefaultColorText);
            s.colorToggleOn = NormalizeHexColor(s.colorToggleOn, DefaultColorToggleOn);
            s.colorToggleOff = NormalizeHexColor(s.colorToggleOff, DefaultColorToggleOff);
            s.colorAccent = NormalizeHexColor(s.colorAccent, DefaultColorAccent);
        }

        private static bool JsonHasUiFields(JsonElement root)
        {
            if (root.ValueKind != JsonValueKind.Object)
                return false;

            JsonElement tmp;
            return root.TryGetProperty("overlayX", out tmp) ||
                root.TryGetProperty("overlayY", out tmp) ||
                root.TryGetProperty("overlayVisible", out tmp) ||
                root.TryGetProperty("collapsed", out tmp) ||
                root.TryGetProperty("activeTab", out tmp) ||
                root.TryGetProperty("cardPage", out tmp) ||
                root.TryGetProperty("accentPreset", out tmp) ||
                root.TryGetProperty("uiOpacity", out tmp) ||
                root.TryGetProperty("uiScale", out tmp) ||
                root.TryGetProperty("uiFontSize", out tmp) ||
                root.TryGetProperty("colorBackground", out tmp) ||
                root.TryGetProperty("colorText", out tmp) ||
                root.TryGetProperty("colorToggleOn", out tmp) ||
                root.TryGetProperty("colorToggleOff", out tmp) ||
                root.TryGetProperty("colorAccent", out tmp);
        }

        // Older settings only stored accentPreset; keep the chosen preset
        // colors when the HEX color fields are missing from the file.
        private static void MigrateLegacyColors(ModSettings s, JsonElement root)
        {
            if (s == null || root.ValueKind != JsonValueKind.Object)
                return;

            int preset = s.accentPreset;
            if (preset < 0 || preset >= AccentColors.Length)
                preset = 0;

            JsonElement tmp;
            if (!root.TryGetProperty("colorAccent", out tmp) && root.TryGetProperty("accentPreset", out tmp))
                s.colorAccent = ColorToHex(AccentColors[preset]);
            if (!root.TryGetProperty("colorBackground", out tmp) && root.TryGetProperty("accentPreset", out tmp))
                s.colorBackground = ColorToHex(WindowBgColors[preset]);
        }

        private static ModSettings CloneSettings(ModSettings src)
        {
            ModSettings dst = new ModSettings();
            if (src == null)
                return dst;

            dst.schemaVersion = src.schemaVersion;
            dst.autoMerge = src.autoMerge;
            dst.autoCollect = src.autoCollect;
            dst.autoOpenChests = src.autoOpenChests;
            dst.autoBubble = src.autoBubble;
            dst.autoClaim = src.autoClaim;
            dst.instantReveal = src.instantReveal;
            dst.autoSkipDialogs = src.autoSkipDialogs;
            dst.questProtection = src.questProtection;
            dst.autoClaimQuests = src.autoClaimQuests;
            dst.freePurchases = src.freePurchases;
            dst.autoResources = src.autoResources;
            dst.autoUpgradeCards = src.autoUpgradeCards;
            dst.cardMode = src.cardMode;
            dst.cardTargetDefault = src.cardTargetDefault;
            dst.cardTargets = new Dictionary<string, int>();
            if (src.cardTargets != null)
            {
                foreach (KeyValuePair<string, int> pair in src.cardTargets)
                {
                    if (!string.IsNullOrEmpty(pair.Key))
                        dst.cardTargets[pair.Key] = pair.Value;
                }
            }

            dst.autoInventory = src.autoInventory;
            dst.autoSell = src.autoSell;
            dst.autoExpandInventory = src.autoExpandInventory;
            dst.autoUpgradeBuildings = src.autoUpgradeBuildings;
            dst.autoCloseOffers = src.autoCloseOffers;
            dst.enableEasterEggs = src.enableEasterEggs;
            dst.speedPreset = src.speedPreset;
            dst.disableAnimations = src.disableAnimations;
            dst.autoApply = src.autoApply;
            dst.resources = new Dictionary<string, ResourceSetting>();
            if (src.resources != null)
            {
                foreach (KeyValuePair<string, ResourceSetting> pair in src.resources)
                {
                    ResourceSetting rs = pair.Value ?? new ResourceSetting();
                    dst.resources[pair.Key] = new ResourceSetting { amount = rs.amount, keep = rs.keep };
                }
            }

            dst.overlayX = src.overlayX;
            dst.overlayY = src.overlayY;
            dst.overlayVisible = src.overlayVisible;
            dst.collapsed = src.collapsed;
            dst.activeTab = src.activeTab;
            dst.cardPage = src.cardPage;
            dst.accentPreset = src.accentPreset;
            dst.uiOpacity = src.uiOpacity;
            dst.uiScale = src.uiScale;
            dst.uiFontSize = src.uiFontSize;
            dst.colorBackground = src.colorBackground;
            dst.colorText = src.colorText;
            dst.colorToggleOn = src.colorToggleOn;
            dst.colorToggleOff = src.colorToggleOff;
            dst.colorAccent = src.colorAccent;
            return dst;
        }

        private ResourceSetting GetResourceSetting(ModSettings s, string key)
        {
            if (s == null)
                return null;

            if (s.resources == null)
                s.resources = new Dictionary<string, ResourceSetting>();

            ResourceSetting rs;
            if (!s.resources.TryGetValue(key, out rs) || rs == null)
            {
                rs = new ResourceSetting();
                s.resources[key] = rs;
            }
            return rs;
        }

        private static void ApplyJsonToSettings(ModSettings target, JsonDocument doc)
        {
            if (target == null || doc == null || doc.RootElement.ValueKind != JsonValueKind.Object)
                return;

            FieldInfo[] fields = typeof(ModSettings).GetFields(BindingFlags.Public | BindingFlags.Instance);
            for (int i = 0; i < fields.Length; i++)
            {
                FieldInfo field = fields[i];
                JsonElement element;
                if (!doc.RootElement.TryGetProperty(field.Name, out element))
                    continue;
                if (element.ValueKind == JsonValueKind.Null)
                    continue;
                try
                {
                    object value = JsonSerializer.Deserialize(element.GetRawText(), field.FieldType, SettingsJsonOptions);
                    if (value != null || !field.FieldType.IsValueType)
                        field.SetValue(target, value);
                }
                catch (Exception ex)
                {
                    MelonLogger.Warning("settings field '" + field.Name + "' parse error: " + ex.Message);
                }
            }
        }

        private void ApplyDraftFromUi()
        {
            CommitInputBuffers();
            if (draftSettings.autoApply)
                ApplyActiveSettings(true);
            else
            {
                draftDirty = true;
                SaveDraftSettingsToDisk();
            }
        }

        private void ApplyActiveSettings(bool save)
        {
            EnsureResourceDefaults(draftSettings);
            settings = CloneSettings(draftSettings);
            EnsureResourceDefaults(settings);
            draftDirty = false;

            if (!settings.instantReveal)
                RestoreTimeScale();

            FreePurchaseBypass.SetEnabled(settings.freePurchases);

            nextCardCheckTime = 0f;
            nextResourcesTime = 0f;
            nextInventoryTime = 0f;
            nextQuestClaimTime = 0f;
            nextBuildingCheckTime = 0f;
            nextPopupScanTime = 0f;

            if (save)
                SaveDraftSettingsToDisk();

            SetStatus(save ? "Настройки сохранены и применены" : "Настройки применены");
            MelonLogger.Msg("settings applied: merge=" + settings.autoMerge +
                " collect=" + settings.autoCollect + " chests=" + settings.autoOpenChests +
                " bubble=" + settings.autoBubble + " claim=" + settings.autoClaim +
                " reveal=" + settings.instantReveal + " dialogs=" + settings.autoSkipDialogs +
                " qprot=" + settings.questProtection + " qclaim=" + settings.autoClaimQuests +
                " free=" + settings.freePurchases + " res=" + settings.autoResources +
                " cards=" + settings.autoUpgradeCards + "/" + settings.cardMode +
                " inv=" + settings.autoInventory + " sell=" + settings.autoSell +
                " expand=" + settings.autoExpandInventory +
                " buildings=" + settings.autoUpgradeBuildings +
                " offersAuto=" + settings.autoCloseOffers +
                " easterEggs=" + settings.enableEasterEggs +
                " speed=" + GetSpeedPresetLabel(settings.speedPreset) +
                " noAnim=" + settings.disableAnimations + " autoApply=" + settings.autoApply);
        }

        private void SaveDraftSettingsToDisk()
        {
            try
            {
                if (string.IsNullOrEmpty(settingsPath))
                    return;

                SyncUiFieldsToDraft();
                string json = JsonSerializer.Serialize(draftSettings, SettingsJsonOptions);
                File.WriteAllText(settingsPath, json);
                lastSettingsWriteUtc = File.GetLastWriteTimeUtc(settingsPath);
            }
            catch (Exception ex)
            {
                LogWarningThrottled("settings_save", "settings save error: " + ex.GetType().Name + ": " + ex.Message);
            }
        }

        private void UpdateSettingsWatcher()
        {
            float now = Time.unscaledTime;
            if (now < nextSettingsWatchTime)
                return;
            nextSettingsWatchTime = now + 1f;

            try
            {
                if (string.IsNullOrEmpty(settingsPath) || !File.Exists(settingsPath))
                    return;

                DateTime mtime = File.GetLastWriteTimeUtc(settingsPath);
                if (mtime == lastSettingsWriteUtc)
                    return;

                lastSettingsWriteUtc = mtime;
                string json = File.ReadAllText(settingsPath);
                if (string.IsNullOrWhiteSpace(json))
                    return;

                ModSettings loaded = CloneSettings(draftSettings);
                bool hasUiFields = false;
                try
                {
                    using (JsonDocument doc = JsonDocument.Parse(json))
                    {
                        if (doc.RootElement.ValueKind == JsonValueKind.Object)
                            hasUiFields = JsonHasUiFields(doc.RootElement);
                        ApplyJsonToSettings(loaded, doc);
                    }
                }
                catch (Exception ex)
                {
                    LogWarningThrottled("settings_parse", "settings reload parse error: " + ex.Message);
                    return;
                }

                EnsureResourceDefaults(loaded);
                if (!hasUiFields)
                    CopyUiFieldsFromDraft(loaded);
                draftSettings = loaded;
                RebuildInputBuffers();
                if (hasUiFields)
                    ApplyUiFieldsFromDraft();

                MelonLogger.Msg("settings file changed externally; reloaded (autoApply=" + draftSettings.autoApply + ")");
                if (draftSettings.autoApply)
                    ApplyActiveSettings(false);
                else
                {
                    draftDirty = true;
                    SetStatus("Настройки перезагружены из файла (нажмите «Сохранить настройки»)");
                }
            }
            catch (Exception ex)
            {
                LogWarningThrottled("settings_watch", "settings watcher error: " + ex.GetType().Name + ": " + ex.Message);
            }
        }

        private void CopyUiFieldsFromDraft(ModSettings target)
        {
            if (target == null)
                return;

            target.overlayX = draftSettings != null ? draftSettings.overlayX : 16f;
            target.overlayY = draftSettings != null ? draftSettings.overlayY : 16f;
            target.overlayVisible = draftSettings != null && draftSettings.overlayVisible;
            target.collapsed = draftSettings != null && draftSettings.collapsed;
            target.activeTab = draftSettings != null ? draftSettings.activeTab : 0;
            target.cardPage = draftSettings != null ? draftSettings.cardPage : 0;
            SyncUiFieldsToDraft();
            target.overlayX = draftSettings.overlayX;
            target.overlayY = draftSettings.overlayY;
            target.overlayVisible = draftSettings.overlayVisible;
            target.collapsed = draftSettings.collapsed;
            target.activeTab = draftSettings.activeTab;
            target.cardPage = draftSettings.cardPage;
            target.accentPreset = draftSettings.accentPreset;
            target.uiOpacity = draftSettings.uiOpacity;
            target.uiScale = draftSettings.uiScale;
            target.uiFontSize = draftSettings.uiFontSize;
            target.colorBackground = draftSettings.colorBackground;
            target.colorText = draftSettings.colorText;
            target.colorToggleOn = draftSettings.colorToggleOn;
            target.colorToggleOff = draftSettings.colorToggleOff;
            target.colorAccent = draftSettings.colorAccent;
        }

        private void SyncUiFieldsToDraft()
        {
            if (draftSettings == null)
                return;

            draftSettings.overlayX = overlayRect.x;
            draftSettings.overlayY = overlayRect.y;
            draftSettings.overlayVisible = overlayVisible;
            draftSettings.collapsed = overlayCollapsed;
            draftSettings.activeTab = activeTab;
            draftSettings.cardPage = cardPage;
        }

        private void ApplyUiFieldsFromDraft()
        {
            EnsureResourceDefaults(draftSettings);
            float x = draftSettings.overlayX;
            float y = draftSettings.overlayY;
            if (float.IsNaN(x) || x < 0f || x > Math.Max(0f, Screen.width - 60f))
                x = 16f;
            if (float.IsNaN(y) || y < 0f || y > Math.Max(0f, Screen.height - 40f))
                y = 16f;
            overlayRect = new Rect(x, y, overlayRect.width > 0f ? overlayRect.width : 480f,
                overlayRect.height > 0f ? overlayRect.height : 100f);
            overlayVisible = draftSettings.overlayVisible;
            overlayCollapsed = draftSettings.collapsed;
            activeTab = draftSettings.activeTab < 0 || draftSettings.activeTab > 5 ? 0 : draftSettings.activeTab;
            cardPage = Math.Max(0, draftSettings.cardPage);
            UpdateOverlaySize();
        }
    }
}
