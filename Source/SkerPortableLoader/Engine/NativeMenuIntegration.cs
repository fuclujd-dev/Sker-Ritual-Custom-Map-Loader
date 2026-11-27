using HarmonyLib;
using System;
using System.Collections.Generic;
using System.Diagnostics;
using UnityEngine;
using UnityEngine.UI;
using WalesInteractive.Game;
using WalesInteractive.Game.UI;
using WalesInteractive.UI;

namespace SkerRitualMapEditor
{
    internal static class NativeMenuIntegration
    {
        private static readonly List<GameObject> _injectedButtons = new List<GameObject>();
        private static readonly List<(MapSelectionButton btn, string label)> _injectedButtonLabels = new List<(MapSelectionButton, string)>();
        private static readonly HashSet<IntPtr> _protectedLabelPtrs = new HashSet<IntPtr>();
        private static readonly List<SceneSystemConfiguration> _keepAliveConfigs = new List<SceneSystemConfiguration>();
        private static readonly Dictionary<IntPtr, CustomMapEntry> _configToMap = new Dictionary<IntPtr, CustomMapEntry>();
        private static SceneSystemConfiguration _browserConfig;
        private static MapSelectionPanel _activePanel;

        private static string _searchQuery = string.Empty;
        private static string _directUrl = string.Empty;
        private static Vector2 _scrollPos;
        private static bool _needsPanelRefresh;

        internal static bool CommunityBrowserVisible { get; set; }

        internal static void RequestPanelRefresh()
        {
            _needsPanelRefresh = true;
        }

        internal static void InjectCustomMaps(MapSelectionPanel panel)
        {
            if (panel == null || panel.ButtonPrefab == null || panel.ControlListParent == null) return;
            _activePanel = panel;

            try
            {
                ClearInjectedButtons();
                CustomMapPackageManager.RefreshInstalledMaps();

                var maps = CustomMapPackageManager.InstalledMaps;
                for (int i = 0; i < maps.Count; i++)
                {
                    var entry = maps[i];
                    var config = ScriptableObject.CreateInstance<SceneSystemConfiguration>();
                    config.hideFlags = HideFlags.HideAndDontSave;
                    config.ID = -100 - i;
                    config.InternalName = "CustomMap:" + entry.Id;
                    config.Name = entry.Name;
                    config.LocalizedName = entry.Name;
                    config.Description = BuildDescription(entry);
                    config.LocalizedDescriptionId = string.Empty;
                    config.MapSelectionSprite = entry.PreviewSprite;
                    config.MapSelectionBackgroundSprite = entry.PreviewSprite;
                    config.LoadingScreenSprite = entry.PreviewSprite;
                    config.Locked = false;
                    config.Development = false;
                    config.ExcludeFromDemo = false;

                    _keepAliveConfigs.Add(config);
                    _configToMap[config.Pointer] = entry;

                    SpawnNativeButton(panel, config, $"[CUSTOM] {entry.Name}");
                }

                // Add Community Maps (mod.io) button at the bottom of the native map list
                _browserConfig = ScriptableObject.CreateInstance<SceneSystemConfiguration>();
                _browserConfig.hideFlags = HideFlags.HideAndDontSave;
                _browserConfig.ID = -999;
                _browserConfig.InternalName = "__COMMUNITY_BROWSER__";
                _browserConfig.Name = "Community Maps (mod.io)";
                _browserConfig.LocalizedName = "Community Maps (mod.io)";
                _browserConfig.Description = "Browse & download community .skermap packages from mod.io or direct URLs, or open your CustomMaps/ folder.";
                _browserConfig.LocalizedDescriptionId = string.Empty;
                _browserConfig.Locked = false;
                _keepAliveConfigs.Add(_browserConfig);

                SpawnNativeButton(panel, _browserConfig, "[+] COMMUNITY MAPS (MOD.IO)");
                EnsureControlListScrollable(panel, maps.Count);
                _needsPanelRefresh = false;

                MapEditorPlugin.Logger.LogInfo($"[NativeMenu] Injected {maps.Count} custom map(s) + Community Browser into MapSelectionPanel.");
            }
            catch (Exception ex)
            {
                MapEditorPlugin.Logger.LogError($"[NativeMenu] InjectCustomMaps failed: {ex}");
            }
        }

        private static void EnsureControlListScrollable(MapSelectionPanel panel, int customMapCount)
        {
            if (panel == null || panel.ControlListParent == null || customMapCount <= 2) return;
            try
            {
                if (panel.ControlListParent.GetComponentInParent<ScrollRect>() != null) return;

                var contentRt = panel.ControlListParent.GetComponent<RectTransform>();
                if (contentRt == null || contentRt.parent == null) return;

                var viewportGo = contentRt.parent.gameObject;
                if (viewportGo.GetComponent<RectMask2D>() == null)
                {
                    viewportGo.AddComponent<RectMask2D>();
                }

                var fitter = panel.ControlListParent.GetComponent<ContentSizeFitter>();
                if (fitter == null)
                {
                    fitter = panel.ControlListParent.AddComponent<ContentSizeFitter>();
                }
                fitter.verticalFit = ContentSizeFitter.FitMode.PreferredSize;

                var sr = viewportGo.GetComponent<ScrollRect>();
                if (sr == null)
                {
                    sr = viewportGo.AddComponent<ScrollRect>();
                }
                sr.content = contentRt;
                sr.viewport = viewportGo.GetComponent<RectTransform>();
                sr.horizontal = false;
                sr.vertical = true;
                sr.movementType = ScrollRect.MovementType.Clamped;
                sr.scrollSensitivity = 32f;
            }
            catch (Exception ex)
            {
                MapEditorPlugin.Logger.LogWarning($"[NativeMenu] EnsureControlListScrollable note: {ex.Message}");
            }
        }

        private static void SpawnNativeButton(MapSelectionPanel panel, SceneSystemConfiguration config, string labelText)
        {
            var btnObj = UnityEngine.Object.Instantiate(panel.ButtonPrefab.gameObject, panel.ControlListParent.transform, false);
            btnObj.name = "CustomMapBtn_" + config.InternalName;
            _injectedButtons.Add(btnObj);

            var btn = btnObj.GetComponent<MapSelectionButton>();
            if (btn != null)
            {
                if (btn.ItemLabel != null)
                {
                    _protectedLabelPtrs.Add(btn.ItemLabel.Pointer);
                    btn.ItemLabel.LocalizationId = string.Empty;
                    btn.ItemLabel.text = labelText;
                }

                btnObj.SetActive(true);
                try
                {
                    btn.Setup(config, panel);
                }
                catch
                {
                    btn.m_Config = config;
                    btn.m_Panel = panel;
                }
                ForceUnlockAndLabel(btn, labelText);
                _injectedButtonLabels.Add((btn, labelText));
            }
            else
            {
                btnObj.SetActive(true);
            }
        }

        private static void ForceUnlockAndLabel(MapSelectionButton btn, string labelText)
        {
            if (btn == null) return;
            try
            {
                if (btn.LockedGroup != null && btn.LockedGroup.activeSelf)
                    btn.LockedGroup.SetActive(false);

                var children = btn.GetComponentsInChildren<Transform>(true);
                for (int i = 0; i < children.Length; i++)
                {
                    var t = children[i];
                    if (t != null && t.gameObject != btn.gameObject &&
                        t.name.IndexOf("Lock", StringComparison.OrdinalIgnoreCase) >= 0 &&
                        t.gameObject.activeSelf)
                    {
                        t.gameObject.SetActive(false);
                    }
                }

                if (btn.ItemLabel != null)
                {
                    _protectedLabelPtrs.Add(btn.ItemLabel.Pointer);
                    btn.ItemLabel.LocalizationId = string.Empty;
                    if (btn.ItemLabel.text != labelText)
                        btn.ItemLabel.text = labelText;
                }
            }
            catch { }
        }

        internal static bool IsProtectedLabel(LocalizedTextMeshProUGUI label)
        {
            return label != null && _protectedLabelPtrs.Contains(label.Pointer);
        }

        internal static bool IsCustomConfig(SceneSystemConfiguration config)
        {
            if (config == null) return false;
            if (_browserConfig != null && config.Pointer == _browserConfig.Pointer) return true;
            return _configToMap.ContainsKey(config.Pointer);
        }

        private static void ClearInjectedButtons()
        {
            for (int i = 0; i < _injectedButtons.Count; i++)
            {
                if (_injectedButtons[i] != null)
                {
                    try { UnityEngine.Object.Destroy(_injectedButtons[i]); } catch { }
                }
            }
            _injectedButtons.Clear();
            _injectedButtonLabels.Clear();
            _protectedLabelPtrs.Clear();
            _configToMap.Clear();
            _browserConfig = null;
        }

        internal static bool HandleOnSelect(MapSelectionPanel panel, SceneSystemConfiguration config)
        {
            if (panel == null || config == null) return true;

            if (_browserConfig != null && config.Pointer == _browserConfig.Pointer)
            {
                ApplyPanelPreview(panel, "COMMUNITY MAPS (MOD.IO)",
                    "Browse & download community custom maps from mod.io or paste a direct .skermap URL.\n\n" +
                    $"Local folder: {CustomMapPackageManager.CustomMapsDir}", null);
                return false;
            }

            if (_configToMap.TryGetValue(config.Pointer, out var entry))
            {
                ApplyPanelPreview(panel, entry.Name, BuildDescription(entry), entry.PreviewSprite);
                return false;
            }

            return true;
        }

        internal static bool HandleSubmit(MapSelectionPanel panel, SceneSystemConfiguration config)
        {
            if (config == null) return true;

            if (_browserConfig != null && config.Pointer == _browserConfig.Pointer)
            {
                CommunityBrowserVisible = true;
                return false;
            }

            if (_configToMap.TryGetValue(config.Pointer, out var entry))
            {
                CommunityBrowserVisible = false;
                RuntimeMapEditor.LaunchCustomBundleFromMenu(entry.ExtractedBundlePath, entry.Name, entry.HostScene);
                return false;
            }

            return true;
        }

        private static void ApplyPanelPreview(MapSelectionPanel panel, string title, string description, Sprite preview)
        {
            try
            {
                if (panel.LockedGroup != null) panel.LockedGroup.SetActive(false);
                if (panel.DescriptionGroup != null) panel.DescriptionGroup.SetActive(true);
                if (panel.DescriptionText != null)
                {
                    _protectedLabelPtrs.Add(panel.DescriptionText.Pointer);
                    panel.DescriptionText.LocalizationId = string.Empty;
                    panel.DescriptionText.text = $"{title}\n\n{description}";
                }
                if (preview != null)
                {
                    if (panel.MapImage != null) panel.MapImage.sprite = preview;
                    if (panel.MapImageBackground != null) panel.MapImageBackground.sprite = preview;
                }
            }
            catch { }
        }

        private static string BuildDescription(CustomMapEntry entry)
        {
            string source = entry.IsBuiltIn ? "Built-In" : "Custom Package";
            return $"{entry.Description}\n\nAuthor: {entry.Author}  |  v{entry.Version}  |  {source}  |  Host: {entry.HostScene}";
        }

        internal static void DrawCommunityBrowserOverlay()
        {
            if (_activePanel != null && _activePanel.gameObject != null && _activePanel.gameObject.activeInHierarchy)
            {
                if (_needsPanelRefresh)
                {
                    InjectCustomMaps(_activePanel);
                }
                else
                {
                    for (int i = 0; i < _injectedButtonLabels.Count; i++)
                    {
                        ForceUnlockAndLabel(_injectedButtonLabels[i].btn, _injectedButtonLabels[i].label);
                    }
                }
            }

            if (!CommunityBrowserVisible) return;

            float w = Mathf.Min(780f, Screen.width - 40f);
            float h = Mathf.Min(560f, Screen.height - 40f);
            var win = new Rect((Screen.width - w) * 0.5f, (Screen.height - h) * 0.5f, w, h);

            var oldColor = GUI.color;
            GUI.color = new Color(0.08f, 0.08f, 0.11f, 0.97f);
            GUI.Box(win, string.Empty);
            GUI.color = oldColor;

            float x = win.x + 16f;
            float y = win.y + 12f;

            GUI.Label(new Rect(x, y, w - 120f, 26f), "SKER COMMUNITY MAPS — MOD.IO & PACKAGE BROWSER");
            if (GUI.Button(new Rect(win.xMax - 84f, y, 70f, 24f), "Close"))
            {
                CommunityBrowserVisible = false;
                return;
            }
            y += 32f;

            // Search + Refresh mod.io
            GUI.Label(new Rect(x, y + 3f, 65f, 22f), "Search:");
            _searchQuery = GUI.TextField(new Rect(x + 68f, y, 270f, 24f), _searchQuery ?? string.Empty);
            if (GUI.Button(new Rect(x + 346f, y, 130f, 24f), CustomMapPackageManager.ModIoBusy ? "Working..." : "Fetch mod.io"))
            {
                CustomMapPackageManager.FetchModIoCatalog(_searchQuery);
            }
            if (GUI.Button(new Rect(x + 484f, y, 150f, 24f), "Open CustomMaps"))
            {
                try { Process.Start("explorer.exe", CustomMapPackageManager.CustomMapsDir); } catch { }
            }
            if (GUI.Button(new Rect(x + 642f, y, 106f, 24f), "Reload List"))
            {
                CustomMapPackageManager.RefreshInstalledMaps();
                if (_activePanel != null) InjectCustomMaps(_activePanel);
            }
            y += 30f;

            // Direct .skermap URL installer
            GUI.Label(new Rect(x, y + 3f, 85f, 22f), "Direct URL:");
            _directUrl = GUI.TextField(new Rect(x + 88f, y, w - 250f, 24f), _directUrl ?? string.Empty);
            if (GUI.Button(new Rect(win.xMax - 150f, y, 134f, 24f), "Download .skermap"))
            {
                CustomMapPackageManager.DownloadPackageFromUrl(_directUrl, null, () =>
                {
                    CustomMapPackageManager.RefreshInstalledMaps();
                    RequestPanelRefresh();
                });
            }
            y += 28f;

            GUI.Label(new Rect(x, y, w - 32f, 22f), $"Status: {CustomMapPackageManager.ModIoStatus}");
            y += 26f;

            // Installed + mod.io list
            var listRect = new Rect(x, y, w - 32f, win.yMax - y - 16f);
            GUI.Box(listRect, string.Empty);

            var modList = new List<ModIoListing>();
            lock (CustomMapPackageManager.ModIoListings)
            {
                modList.AddRange(CustomMapPackageManager.ModIoListings);
            }

            var installed = CustomMapPackageManager.InstalledMaps;
            float contentH = Mathf.Max(listRect.height - 8f, (modList.Count + installed.Count + 2) * 38f);
            _scrollPos = GUI.BeginScrollView(listRect, _scrollPos, new Rect(0f, 0f, listRect.width - 20f, contentH));

            float rowY = 6f;
            GUI.Label(new Rect(8f, rowY, 400f, 22f), $"INSTALLED MAPS ({installed.Count}):");
            rowY += 24f;
            for (int i = 0; i < installed.Count; i++)
            {
                var m = installed[i];
                GUI.Label(new Rect(12f, rowY + 4f, listRect.width - 170f, 24f),
                    $"{m.Name}  (by {m.Author} v{m.Version})");
                if (GUI.Button(new Rect(listRect.width - 140f, rowY, 110f, 26f), "Play Now"))
                {
                    CommunityBrowserVisible = false;
                    RuntimeMapEditor.LaunchCustomBundleFromMenu(m.ExtractedBundlePath, m.Name, m.HostScene);
                }
                rowY += 32f;
            }

            rowY += 8f;
            GUI.Label(new Rect(8f, rowY, 400f, 22f), $"MOD.IO CATALOG ({modList.Count}):");
            rowY += 24f;
            for (int i = 0; i < modList.Count; i++)
            {
                var item = modList[i];
                float mb = item.FileSizeBytes / (1024f * 1024f);
                GUI.Label(new Rect(12f, rowY + 4f, listRect.width - 170f, 24f),
                    $"{item.Name}  by {item.Author} ({mb:F1} MB)");
                if (GUI.Button(new Rect(listRect.width - 140f, rowY, 110f, 26f), "Install"))
                {
                    CustomMapPackageManager.DownloadPackageFromUrl(item.DownloadUrl, item.FileName, () =>
                    {
                        CustomMapPackageManager.RefreshInstalledMaps();
                        RequestPanelRefresh();
                    });
                }
                rowY += 32f;
            }

            GUI.EndScrollView();
        }
    }

    [System.Reflection.Obfuscation(Exclude = true, ApplyToMembers = true)]
    [HarmonyPatch(typeof(MapSelectionPanel), nameof(MapSelectionPanel.Initialize))]
    internal static class Patch_MapSelectionPanel_Initialize
    {
        private static void Postfix(MapSelectionPanel __instance)
        {
            NativeMenuIntegration.InjectCustomMaps(__instance);
        }
    }

    [System.Reflection.Obfuscation(Exclude = true, ApplyToMembers = true)]
    [HarmonyPatch(typeof(MapSelectionPanel), nameof(MapSelectionPanel.Activate))]
    internal static class Patch_MapSelectionPanel_Activate
    {
        private static void Postfix(MapSelectionPanel __instance)
        {
            NativeMenuIntegration.InjectCustomMaps(__instance);
        }
    }

    [System.Reflection.Obfuscation(Exclude = true, ApplyToMembers = true)]
    [HarmonyPatch(typeof(MapSelectionPanel), nameof(MapSelectionPanel.OnSelect))]
    internal static class Patch_MapSelectionPanel_OnSelect
    {
        private static bool Prefix(MapSelectionPanel __instance, SceneSystemConfiguration config)
        {
            return NativeMenuIntegration.HandleOnSelect(__instance, config);
        }
    }

    [System.Reflection.Obfuscation(Exclude = true, ApplyToMembers = true)]
    [HarmonyPatch(typeof(MapSelectionPanel), nameof(MapSelectionPanel.Submit))]
    internal static class Patch_MapSelectionPanel_Submit
    {
        private static bool Prefix(MapSelectionPanel __instance, SceneSystemConfiguration config)
        {
            return NativeMenuIntegration.HandleSubmit(__instance, config);
        }
    }

    [System.Reflection.Obfuscation(Exclude = true, ApplyToMembers = true)]
    [HarmonyPatch(typeof(WalesInteractive.Game.SceneManager), nameof(WalesInteractive.Game.SceneManager.CanLoadScene))]
    internal static class Patch_SceneManager_CanLoadScene
    {
        private static bool Prefix(SceneSystemConfiguration scene, ref bool __result)
        {
            if (NativeMenuIntegration.IsCustomConfig(scene))
            {
                __result = true;
                return false;
            }
            return true;
        }
    }

    [System.Reflection.Obfuscation(Exclude = true, ApplyToMembers = true)]
    [HarmonyPatch(typeof(LocalizedTextMeshProUGUI), nameof(LocalizedTextMeshProUGUI.Refresh))]
    internal static class Patch_LocalizedTextMeshProUGUI_Refresh
    {
        private static bool Prefix(LocalizedTextMeshProUGUI __instance)
        {
            return !NativeMenuIntegration.IsProtectedLabel(__instance);
        }
    }
}
