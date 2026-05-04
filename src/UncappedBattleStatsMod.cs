using System.Collections.Generic;
using BepInEx;
using BepInEx.Unity.IL2CPP;
using HarmonyLib;
using Il2CppInterop.Runtime.Injection;
using Il2CppInterop.Runtime.InteropTypes;
using Nosebleed.Library.Tweens.RunTime;
using Nosebleed.Pancake.GameConfig;
using Nosebleed.Pancake.GameConfig.Accessors;
using Nosebleed.Pancake.GameConfig.ShopConfigs.Arcana;
using Nosebleed.Pancake.GameLogic;
using Nosebleed.Pancake.Models;
using Nosebleed.Pancake.RuntimeData;
using Nosebleed.Pancake.Shops.Arcana;
using Nosebleed.Pancake.View;
using Nosebleed.Pancake.View.UI;
using TMPro;
using UnityEngine;
using UnityEngine.Events;
using UnityEngine.UI;

namespace VampireCreeperMod
{
    [BepInPlugin("com.vampire.creeper.uncappedbattlestats", "Uncapped Battle Stats Mod", "1.0.0")]
    public class UncappedBattleStatsMod : BasePlugin
    {
        internal static UncappedBattleStatsMod Instance { get; private set; }
        private static readonly HashSet<string> LoggedKeys = new HashSet<string>();

        // Village Arcana "Add To Team" button state
        internal static readonly Dictionary<int, AddToTeamButtonRefs> AddToTeamButtons = new Dictionary<int, AddToTeamButtonRefs>();
        internal static PlayerRunSettings LastRunSettings;

        public override void Load()
        {
            Instance = this;
            var harmony = new Harmony("com.vampire.creeper.uncappedbattlestats");
            harmony.PatchAll();

            ClassInjector.RegisterTypeInIl2Cpp<UncappedBattleStatsRunner>();
            var go = new GameObject("UncappedBattleStatsRunner");
            UnityEngine.Object.DontDestroyOnLoad(go);
            go.hideFlags = HideFlags.HideAndDontSave;
            go.AddComponent<UncappedBattleStatsRunner>();

            Log.LogInfo("Uncapped Battle Stats Mod loaded.");
        }

        // ── Battle stats uncap ──────────────────────────────────────────

        internal static void TryApplyToPlayer(PlayerModel player)
        {
            if (player == null) return;
            try { TryApplyToStats(player.PlayerStats); } catch { }
        }

        internal static void TryApplyToStats(PlayerStats stats)
        {
            if (stats == null) return;
            TryUncap(stats.Greed, "Greed");
            TryUncap(stats.Growth, "Growth");
            TryUncap(stats.Magnet, "Magnet");
            TryUncap(stats.RevivalCharge, "RevivalCharge");
            TryUncap(stats.RevivalStacks, "RevivalStacks");
        }

        private static void TryUncap(SimpleStat stat, string name)
        {
            if (stat == null) return;
            try
            {
                stat.Uncap();
                if (LoggedKeys.Add("Uncap:" + name))
                    Instance?.Log?.LogInfo("Removed in-run cap for " + name);
            }
            catch { }
        }

        // ── Village ArcanaShop helpers ──────────────────────────────────

        internal static ArcanaConfig GetSelectedArcana(ArcanaShop shop)
        {
            try
            {
                var item = shop._selectedShopItem;
                if (item == null) return null;
                return item.GetScriptableObject()?.TryCast<ArcanaConfig>();
            }
            catch { return null; }
        }

        internal static PlayerRunSettings GetRunSettings()
        {
            try
            {
                var s = Globals.PlayerRunSettings;
                if (s != null) { LastRunSettings = s; return s; }
            }
            catch { }
            return LastRunSettings; // fallback if Globals not ready yet
        }

        internal static bool IsArcanaEquipped(PlayerRunSettings settings, ArcanaConfig arcana)
        {
            if (settings == null || arcana == null) return false;
            try
            {
                var list = settings._equippedArcanas;
                if (list == null) return false;
                for (int i = 0; i < list.Count; i++)
                {
                    var item = list[i];
                    if (item is Il2CppObjectBase a && arcana is Il2CppObjectBase b && a.Pointer == b.Pointer)
                        return true;
                }
            }
            catch { }
            return false;
        }

        internal static bool IsArcanaActive(PlayerRunSettings settings, ArcanaConfig arcana)
        {
            if (settings == null || arcana == null) return false;
            try
            {
                var list = settings._activeArcanas;
                if (list == null) return false;
                for (int i = 0; i < list.Count; i++)
                {
                    var item = list[i];
                    if (item is Il2CppObjectBase a && arcana is Il2CppObjectBase b && a.Pointer == b.Pointer)
                        return true;
                }
            }
            catch { }
            return false;
        }

        // ── ArcanaShop "Add To Team" button ────────────────────────────

        internal static void RefreshAddToTeamButton(ArcanaShop shop)
        {
            if (shop == null) return;
            try
            {
                EnsureAddToTeamButton(shop);

                int shopId = shop.GetInstanceID();
                if (!AddToTeamButtons.TryGetValue(shopId, out var refs) || refs == null) return;
                if (refs.Container == null || refs.Button == null) { AddToTeamButtons.Remove(shopId); return; }

                ArcanaConfig selected = GetSelectedArcana(shop);
                bool hasSelection = selected != null;
                refs.Container.SetActive(hasSelection);

                if (hasSelection)
                {
                var settings = GetRunSettings();
                bool alreadyIn = settings != null && IsArcanaEquipped(settings, selected);
                refs.SetAllLabels(alreadyIn ? L10n.Remove : L10n.Add);
                    refs.Button.interactable = true;
                }
            }
            catch { }
        }

        private static void EnsureAddToTeamButton(ArcanaShop shop)
        {
            int shopId = shop.GetInstanceID();
            if (AddToTeamButtons.TryGetValue(shopId, out var existing)
                && existing?.Container != null && existing.Button != null)
                return;

            if (existing != null) AddToTeamButtons.Remove(shopId);

            try
            {
                var equipBtn = shop._equipButton;
                if (equipBtn == null) return;

                var parent = equipBtn.transform.parent;
                if (parent == null) return;

                // Clone for visual consistency
                var clone = UnityEngine.Object.Instantiate(equipBtn.gameObject, parent);
                clone.name = "ModAddToTeamButton";

                // Position to the LEFT of the equip button
                var srcRect = equipBtn.GetComponent<RectTransform>();
                var dstRect = clone.GetComponent<RectTransform>();
                if (srcRect != null && dstRect != null)
                    dstRect.anchoredPosition = srcRect.anchoredPosition + new Vector2(-(srcRect.sizeDelta.x + 8f), 0f);

                // Clear ALL onClick listeners from the clone
                var btn = clone.GetComponent<Button>();
                if (btn == null) { UnityEngine.Object.Destroy(clone); return; }
                btn.onClick = new Button.ButtonClickedEvent();
                btn.onClick.AddListener((UnityAction)(() => OnAddToTeamClicked(shop)));

                // Fix double-label issue:
                // The equip button has two child label GameObjects (_equipButtonLabel / _swapButtonLabel).
                // Both have TMP_Text. We must keep exactly ONE visible.
                // Find all TMP_Text children, keep only the first active, deactivate the rest.
                var allTexts = clone.GetComponentsInChildren<TMP_Text>(true);
                for (int i = 0; i < allTexts.Length; i++)
                {
                    var t = allTexts[i];
                    t.text = L10n.Add;
                    bool keep = (i == 0);
                    // Activate/deactivate the label's immediate container (e.g. _equipButtonLabel GO)
                    var container = t.transform.parent?.gameObject;
                    if (container != null && container != clone)
                        container.SetActive(keep);
                    // Also control the TMP_Text GO itself (in case it's a direct child)
                    t.gameObject.SetActive(keep);
                }

                AddToTeamButtons[shopId] = new AddToTeamButtonRefs
                {
                    Container = clone,
                    Button    = btn,
                    AllLabels = allTexts
                };

                Instance?.Log?.LogInfo("Add To Team button created for ArcanaShop.");
            }
            catch (System.Exception ex)
            {
                Instance?.Log?.LogError("Failed to create Add To Team button: " + ex.Message);
            }
        }

        private static void OnAddToTeamClicked(ArcanaShop shop)
        {
            try
            {
                Instance?.Log?.LogInfo("Add To Team clicked.");

                var settings = GetRunSettings();
                if (settings == null) { Instance?.Log?.LogWarning("PlayerRunSettings not found."); return; }

                ArcanaConfig selected = GetSelectedArcana(shop);
                if (selected == null) { Instance?.Log?.LogWarning("No Arcana selected."); return; }

                bool alreadyIn = IsArcanaEquipped(settings, selected);
                if (alreadyIn)
                {
                    RemoveOneFromList(settings._equippedArcanas, selected);
                    RemoveOneFromList(settings._activeArcanas,   selected);
                    Instance?.Log?.LogInfo("Removed Arcana: " + selected.Name);
                }
                else
                {
                    try { settings._activeArcanas?.Add(selected); }   catch { }
                    try { settings._equippedArcanas?.Add(selected); } catch { }
                    Instance?.Log?.LogInfo("Added Arcana: " + selected.Name);
                }

                try { settings.SetSettingsDirty(); } catch { }

                ArcanaListPanelHelper.Refresh(settings);
                RefreshAddToTeamButton(shop);
            }
            catch (System.Exception ex)
            {
                Instance?.Log?.LogError("OnAddToTeamClicked error: " + ex.Message);
            }
        }

        private static void RemoveOneFromList(
            Il2CppSystem.Collections.Generic.List<ArcanaConfig> list, ArcanaConfig arcana)
        {
            if (list == null || arcana == null) return;
            var ptr = ((Il2CppObjectBase)arcana).Pointer;
            for (int i = 0; i < list.Count; i++)
            {
                var item = list[i];
                if (item != null && ((Il2CppObjectBase)item).Pointer == ptr)
                { list.RemoveAt(i); return; }
            }
        }

        internal static void DestroyAddToTeamButton(ArcanaShop shop)
        {
            if (shop == null) return;
            int shopId = shop.GetInstanceID();
            if (AddToTeamButtons.TryGetValue(shopId, out var refs))
            {
                AddToTeamButtons.Remove(shopId);
                if (refs?.Container != null)
                    UnityEngine.Object.Destroy(refs.Container);
            }
        }
    }

    internal sealed class AddToTeamButtonRefs
    {
        public GameObject Container { get; set; }
        public Button Button { get; set; }
        public TMP_Text[] AllLabels { get; set; }

        public void SetAllLabels(string text)
        {
            if (AllLabels == null) return;
            foreach (var t in AllLabels)
                try { if (t != null) t.text = text; } catch { }
        }
    }

    // ── Arcana list panel (below coin panel in ArcanaShop) ──────────────

    internal static class ArcanaListPanelHelper
    {
        private static GameObject    _root;
        private static Transform     _rowContainer;
        private static RectTransform _borderRT;   // kept for height updates in Refresh
        private static float         _rowFontSz;  // matches coin-panel font

        // Layout constants
        private const float kRowH    = 28f;  // height per arcana row
        private const float kSpacing =  3f;  // VLG spacing between rows
        // Title area above rows: top-gap(4) + title-h(22) + div-gap(2) + div(1) + rows-gap(4) = 33
        private const float kTitleArea = 33f;

        // Total panel height = 2*bi (border) + title area + VLG-pad(4+4) + n rows + (n-1) gaps + buffer(6)
        private static float CalcPanelH(int n, float bi)
        {
            int count      = System.Math.Max(1, n);
            float rowsArea = 8f + count * kRowH + System.Math.Max(0, count - 1) * kSpacing + 6f;
            return 2f * bi + kTitleArea + rowsArea;
        }

        internal static void CreatePanel(ArcanaShop shop)
        {
            DestroyPanel();
            try
            {
                var psv = shop._partySummaryView;
                if (psv == null) return;

                var canvas = psv.GetComponentInParent<Canvas>();
                if (canvas == null) return;

                // ── Locate coin panel ───────────────────────────────────
                RectTransform coinRT    = null;
                float         coinFontSz = 13f;

                try
                {
                    var townVC = shop.GetComponentInParent<TownViewController>();
                    if (townVC == null)
                        townVC = UnityEngine.Object.FindFirstObjectByType<TownViewController>();
                    if (townVC != null)
                    {
                        var coinT = townVC._coinPanelTweener?._transform;
                        if (coinT != null)
                        {
                            coinRT = coinT.GetComponent<RectTransform>();
                            var coinTxt = coinT.GetComponentInChildren<TextMeshProUGUI>();
                            if (coinTxt != null) coinFontSz = coinTxt.fontSize;
                        }
                    }
                }
                catch { }

                _rowFontSz = coinFontSz;

                var settings    = UncappedBattleStatsMod.GetRunSettings();
                int arcanaCount = settings?._equippedArcanas?.Count ?? 0;

                // ── Determine parent & border inset ─────────────────────
                // Parent = coinRT when found → auto-matches width, follows animation
                // Fallback = canvas root
                float bi = 6f; // border inset (pixels)

                _root = new GameObject("ModArcanaListPanel");

                if (coinRT != null)
                {
                    _root.transform.SetParent(coinRT, false);

                    float panelH = CalcPanelH(arcanaCount, bi);
                    _borderRT           = _root.AddComponent<RectTransform>();
                    // Anchor to coin panel's bottom, stretch full width, grow downward
                    _borderRT.anchorMin = new Vector2(0f, 0f);
                    _borderRT.anchorMax = new Vector2(1f, 0f);
                    _borderRT.pivot     = new Vector2(0.5f, 1f);
                    _borderRT.anchoredPosition = new Vector2(0f, -4f); // 4 px gap below coin panel
                    _borderRT.sizeDelta = new Vector2(0f, panelH);

                    // Copy coin panel border image exactly for visual consistency
                    var coinImg  = coinRT.GetComponent<UnityEngine.UI.Image>();
                    var bdrImg   = _root.AddComponent<UnityEngine.UI.Image>();
                    if (coinImg != null && coinImg.sprite != null)
                    {
                        bdrImg.sprite = coinImg.sprite;
                        bdrImg.type   = coinImg.type;
                        bdrImg.color  = coinImg.color;
                        try { bdrImg.pixelsPerUnitMultiplier = coinImg.pixelsPerUnitMultiplier; } catch { }
                        float sb = coinImg.sprite.border.x; // sprite left border, use as inset
                        if (sb > 1f) bi = sb;
                    }
                    else if (coinImg != null)
                    {
                        bdrImg.color = coinImg.color;
                    }
                    else
                    {
                        bdrImg.color = new Color(0.8f, 0.65f, 0.1f, 0.9f);
                    }

                    // Re-apply height with corrected bi
                    _borderRT.sizeDelta = new Vector2(0f, CalcPanelH(arcanaCount, bi));
                }
                else
                {
                    // Fallback: top-left of canvas
                    _root.transform.SetParent(canvas.transform, false);
                    _borderRT           = _root.AddComponent<RectTransform>();
                    _borderRT.anchorMin = new Vector2(0f, 1f);
                    _borderRT.anchorMax = new Vector2(0f, 1f);
                    _borderRT.pivot     = new Vector2(0f, 1f);
                    _borderRT.anchoredPosition = new Vector2(8f, -80f);
                    _borderRT.sizeDelta = new Vector2(195f, CalcPanelH(arcanaCount, bi));
                    _root.AddComponent<UnityEngine.UI.Image>().color =
                        new Color(0.8f, 0.65f, 0.1f, 0.9f);
                }

                // ── Inner panel (dark background, inset by bi on all sides) ─
                var inner   = new GameObject("Inner");
                inner.transform.SetParent(_root.transform, false);
                var innerRT = inner.AddComponent<RectTransform>();
                innerRT.anchorMin = Vector2.zero;
                innerRT.anchorMax = Vector2.one;
                innerRT.offsetMin = new Vector2( bi,  bi);
                innerRT.offsetMax = new Vector2(-bi, -bi);
                inner.AddComponent<UnityEngine.UI.Image>().color =
                    new Color(75f / 255f, 79f / 255f, 115f / 255f, 1f);

                // ── Title ────────────────────────────────────────────────
                var titleGo = new GameObject("Title");
                titleGo.transform.SetParent(inner.transform, false);
                var titleRt = titleGo.AddComponent<RectTransform>();
                titleRt.anchorMin        = new Vector2(0f, 1f);
                titleRt.anchorMax        = new Vector2(1f, 1f);
                titleRt.pivot            = new Vector2(0.5f, 1f);
                titleRt.anchoredPosition = new Vector2(0f, -4f);
                titleRt.sizeDelta        = new Vector2(0f, 22f);
                var titleTxt = titleGo.AddComponent<TextMeshProUGUI>();
                titleTxt.text      = L10n.MyArcanas;
                titleTxt.fontSize  = coinFontSz;
                titleTxt.fontStyle = TMPro.FontStyles.Bold;
                titleTxt.color     = new Color(1f, 0.85f, 0.35f);
                titleTxt.alignment = TMPro.TextAlignmentOptions.Center;
                TryApplyFont(titleTxt);

                // ── Divider ──────────────────────────────────────────────
                var divGo = new GameObject("Divider");
                divGo.transform.SetParent(inner.transform, false);
                var divRt = divGo.AddComponent<RectTransform>();
                divRt.anchorMin        = new Vector2(0f, 1f);
                divRt.anchorMax        = new Vector2(1f, 1f);
                divRt.pivot            = new Vector2(0.5f, 1f);
                divRt.anchoredPosition = new Vector2(0f, -(4f + 22f + 2f));
                divRt.sizeDelta        = new Vector2(-8f, 1f);
                divGo.AddComponent<UnityEngine.UI.Image>().color =
                    new Color(0.6f, 0.45f, 0.1f, 0.9f);

                // ── Row container ────────────────────────────────────────
                // Starts just below the divider, fills the rest of inner
                var rowsGo = new GameObject("Rows");
                rowsGo.transform.SetParent(inner.transform, false);
                var rowsRt = rowsGo.AddComponent<RectTransform>();
                rowsRt.anchorMin  = new Vector2(0f, 0f);
                rowsRt.anchorMax  = new Vector2(1f, 1f);
                rowsRt.offsetMin  = new Vector2(0f, 0f);
                // offsetMax.y = -(title area): 4+22+2+1+4 = 33
                rowsRt.offsetMax  = new Vector2(0f, -(4f + 22f + 2f + 1f + 4f));

                var vlg = rowsGo.AddComponent<UnityEngine.UI.VerticalLayoutGroup>();
                vlg.spacing              = kSpacing;
                vlg.childAlignment       = TextAnchor.UpperLeft;
                vlg.childForceExpandWidth  = true;
                vlg.childForceExpandHeight = false;
                vlg.childControlWidth    = true;
                vlg.childControlHeight   = true;
                vlg.padding              = new RectOffset(4, 4, 4, 4);

                _rowContainer = rowsGo.transform;
                Refresh(settings);
            }
            catch (System.Exception ex)
            {
                UncappedBattleStatsMod.Instance?.Log?.LogError("ArcanaListPanel.Create: " + ex.Message);
            }
        }

        internal static void Refresh(PlayerRunSettings settings)
        {
            if (_rowContainer == null) return;

            // Clear existing rows
            for (int i = _rowContainer.childCount - 1; i >= 0; i--)
                UnityEngine.Object.Destroy(_rowContainer.GetChild(i).gameObject);

            var list = settings?._equippedArcanas;
            if (list == null || list.Count == 0)
            {
                AddRow(null, "—");
                if (_borderRT != null)
                {
                    float bi0 = 6f;
                    try { var inn = _borderRT.GetChild(0)?.GetComponent<RectTransform>(); if (inn != null) bi0 = inn.offsetMin.x; } catch { }
                    _borderRT.sizeDelta = new Vector2(_borderRT.sizeDelta.x, CalcPanelH(1, bi0));
                }
                return;
            }

            // Deduplicate by pointer, preserve insertion order
            var seen    = new System.Collections.Generic.Dictionary<System.IntPtr, int>();
            var ordered = new System.Collections.Generic.List<ArcanaConfig>();
            for (int i = 0; i < list.Count; i++)
            {
                var a = list[i];
                if (a == null) continue;
                var ptr = ((Il2CppObjectBase)a).Pointer;
                if (!seen.ContainsKey(ptr)) { seen[ptr] = 0; ordered.Add(a); }
                seen[ptr]++;
            }

            foreach (var arcana in ordered)
            {
                int cnt = seen[((Il2CppObjectBase)arcana).Pointer];
                string display = cnt > 1
                    ? (arcana.Name ?? "?") + " ×" + cnt
                    : (arcana.Name ?? "?");
                AddRow(arcana.IconSprite, display);
            }

            // Resize panel height to fit all rows
            if (_borderRT != null)
            {
                // Re-read current bi from offsetMin (inner panel was inset by bi)
                float bi = 6f;
                try
                {
                    var inner = _borderRT.GetChild(0)?.GetComponent<RectTransform>();
                    if (inner != null) bi = inner.offsetMin.x;
                }
                catch { }
                float newH = CalcPanelH(ordered.Count, bi);
                _borderRT.sizeDelta = new Vector2(_borderRT.sizeDelta.x, newH);
            }
        }

        internal static void DestroyPanel()
        {
            if (_root != null)
            {
                UnityEngine.Object.Destroy(_root);
                _root         = null;
                _rowContainer = null;
                _borderRT     = null;
            }
        }

        private static void AddRow(Sprite icon, string label)
        {
            var row = new GameObject("Row");
            row.transform.SetParent(_rowContainer, false);

            var le = row.AddComponent<UnityEngine.UI.LayoutElement>();
            le.minHeight = kRowH; le.preferredHeight = kRowH;
            var hlg = row.AddComponent<UnityEngine.UI.HorizontalLayoutGroup>();
            hlg.spacing              = 6f;
            hlg.childAlignment       = TextAnchor.MiddleLeft;
            hlg.childForceExpandWidth  = false;
            hlg.childForceExpandHeight = true;
            hlg.childControlWidth    = true;
            hlg.childControlHeight   = true;
            hlg.padding              = new RectOffset(4, 4, 2, 2);

            // Icon (fixed 20×20)
            var iconGo  = new GameObject("Icon");
            iconGo.transform.SetParent(row.transform, false);
            iconGo.AddComponent<RectTransform>();
            var iconLE  = iconGo.AddComponent<UnityEngine.UI.LayoutElement>();
            iconLE.minWidth       = 20f;
            iconLE.preferredWidth = 20f;
            iconLE.flexibleWidth  = 0f;
            var iconImg = iconGo.AddComponent<UnityEngine.UI.Image>();
            if (icon != null) { iconImg.sprite = icon; iconImg.preserveAspect = true; }
            else iconImg.color = Color.clear;

            // Name label (fills remaining width)
            var lblGo = new GameObject("Label");
            lblGo.transform.SetParent(row.transform, false);
            lblGo.AddComponent<RectTransform>();
            var lblLE = lblGo.AddComponent<UnityEngine.UI.LayoutElement>();
            lblLE.flexibleWidth = 1f;
            var txt = lblGo.AddComponent<TextMeshProUGUI>();
            txt.text         = label;
            txt.fontSize     = Mathf.Max(18f, _rowFontSz);
            txt.color        = Color.white;
            txt.overflowMode = TMPro.TextOverflowModes.Ellipsis;
            txt.alignment    = TMPro.TextAlignmentOptions.MidlineLeft;
            TryApplyFont(txt);
        }

        private static void TryApplyFont(TextMeshProUGUI t)
        {
            try { var f = Globals.MainFontAsset; if (f != null) t.font = f; } catch { }
        }
    }

    // ── MonoBehaviour runner ────────────────────────────────────────────

    public class UncappedBattleStatsRunner : MonoBehaviour
    {
        private float _next;
        private void Update()
        {
            float now;
            try { now = Time.unscaledTime; } catch { now = Time.realtimeSinceStartup; }
            if (now < _next) return;
            _next = now + 1f;
            try
            {
                var player = UnityEngine.Object.FindFirstObjectByType<PlayerModel>();
                UncappedBattleStatsMod.TryApplyToPlayer(player);
            }
            catch { }
        }
    }

    // ── Battle stat patches ─────────────────────────────────────────────

    [HarmonyPatch(typeof(PlayerModel), nameof(PlayerModel.InitRunValues))]
    public static class Patch_InitRunValues
    {
        public static void Postfix(PlayerModel __instance) => UncappedBattleStatsMod.TryApplyToPlayer(__instance);
    }

    [HarmonyPatch(typeof(PlayerModel), nameof(PlayerModel.ResetRunValues))]
    public static class Patch_ResetRunValues
    {
        public static void Postfix(PlayerModel __instance) => UncappedBattleStatsMod.TryApplyToPlayer(__instance);
    }

    [HarmonyPatch(typeof(PlayerStats), nameof(PlayerStats.ResetValues))]
    public static class Patch_StatsResetValues
    {
        public static void Postfix(PlayerStats __instance) => UncappedBattleStatsMod.TryApplyToStats(__instance);
    }

    [HarmonyPatch(typeof(PlayerStats), nameof(PlayerStats.Load))]
    public static class Patch_StatsLoad
    {
        public static void Postfix(PlayerStats __instance) => UncappedBattleStatsMod.TryApplyToStats(__instance);
    }

    // ── Track RunSettings ───────────────────────────────────────────────

    [HarmonyPatch(typeof(PlayerRunSettings), nameof(PlayerRunSettings.AddArcana))]
    public static class Patch_AddArcana
    {
        public static void Prefix(PlayerRunSettings __instance) => UncappedBattleStatsMod.LastRunSettings = __instance;
    }

    [HarmonyPatch(typeof(PlayerRunSettings), nameof(PlayerRunSettings.EquipArcana))]
    public static class Patch_EquipArcana
    {
        public static void Prefix(PlayerRunSettings __instance) => UncappedBattleStatsMod.LastRunSettings = __instance;
    }

    // ── ArcanaShop button patches ───────────────────────────────────────

    [HarmonyPatch(typeof(ArcanaShop), nameof(ArcanaShop.SetMainButtonState))]
    public static class Patch_ArcanaShop_SetMainButtonState
    {
        public static void Postfix(ArcanaShop __instance) => UncappedBattleStatsMod.RefreshAddToTeamButton(__instance);
    }

    [HarmonyPatch(typeof(ArcanaShop), nameof(ArcanaShop.OnEnable))]
    public static class Patch_ArcanaShop_OnEnable
    {
        public static void Postfix(ArcanaShop __instance)
        {
            UncappedBattleStatsMod.RefreshAddToTeamButton(__instance);
            ArcanaListPanelHelper.CreatePanel(__instance);
        }
    }

    [HarmonyPatch(typeof(ArcanaShop), nameof(ArcanaShop.OnDisable))]
    public static class Patch_ArcanaShop_OnDisable
    {
        public static void Postfix(ArcanaShop __instance)
        {
            UncappedBattleStatsMod.DestroyAddToTeamButton(__instance);
            ArcanaListPanelHelper.DestroyPanel();
        }
    }

    // ── Fix PartySummaryView crash when arcana count exceeds UI slot count ──

    [HarmonyPatch(typeof(PartySummaryView), nameof(PartySummaryView.RefreshArcanas))]
    public static class Patch_PartySummaryView_RefreshArcanas
    {
        // Return false = skip original method entirely; we provide a safe replacement
        public static bool Prefix(PartySummaryView __instance)
        {
            try
            {
                var slots   = __instance._arcanaCardImages;
                var arcanas = Globals.PlayerRunSettings?._equippedArcanas;

                if (slots == null) return false;

                int slotCount   = slots.Count;
                int arcanaCount = arcanas != null ? arcanas.Count : 0;
                int showCount   = System.Math.Min(arcanaCount, slotCount);

                for (int i = 0; i < slotCount; i++)
                {
                    var slot = slots[i];
                    if (slot == null) continue;

                    bool active = i < showCount;
                    slot.GameObject?.SetActive(active);

                    if (active && arcanas != null)
                    {
                        var arcana = arcanas[i];
                        if (arcana == null) continue;
                        try { if (slot.TarotImage  != null) slot.TarotImage.sprite  = arcana.IconSprite; } catch { }
                        try { if (slot.NameLabel    != null) slot.NameLabel.text     = arcana.Name;       } catch { }
                        try { if (slot.DescriptionLabel != null) slot.DescriptionLabel.text = string.Empty; } catch { }
                    }
                }
            }
            catch (System.Exception ex)
            {
                UncappedBattleStatsMod.Instance?.Log?.LogWarning("RefreshArcanas safe patch error: " + ex.Message);
            }

            return false; // always skip original
        }
    }

    // ── Localisation ────────────────────────────────────────────────────

    internal static class L10n
    {
        private static bool IsChinese()
        {
            try
            {
                var lang = Application.systemLanguage;
                return lang == SystemLanguage.ChineseSimplified
                    || lang == SystemLanguage.ChineseTraditional
                    || lang == SystemLanguage.Chinese;
            }
            catch { return false; }
        }

        internal static string Add       => IsChinese() ? "加入" : "Add";
        internal static string Remove    => IsChinese() ? "移除" : "Remove";
        internal static string MyArcanas => IsChinese() ? "我的秘能" : "My Arcanas";
    }
}
