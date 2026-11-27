using HarmonyLib;
using Opsive.Shared.Input;
using Opsive.UltimateCharacterController.Character;
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Reflection;
using System.Text.Json;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.HighDefinition;
using WalesInteractive.Game;
using WalesInteractive.Game.Actions;
using WalesInteractive.Game.AI;
using WalesInteractive.Game.Items;
using WalesInteractive.Game.UI;
using WalesInteractive.UI;
using UnityEngine.SceneManagement;

namespace SkerRitualMapEditor
{
    public static class MapEditorPlugin
    {
        internal static StandaloneLogSource Logger => StandaloneBootstrap.Log;

        public static void InitializeStandalone()
        {
            RuntimeMapEditor.Initialize();
            new Harmony("com.antigravity.skercatacombs.standalone").PatchAll(typeof(MapEditorPlugin).Assembly);
            Logger.LogInfo("Sker Catacombs Standalone Engine 1.6.0 loaded (Play-Only Mode).");
        }
    }

    internal sealed class MapDocument
    {
        public int Version { get; set; } = 2;
        public string Name { get; set; } = "NewMap";
        public string HostScene { get; set; } = string.Empty;
        public float OriginX { get; set; }
        public float OriginY { get; set; }
        public float OriginZ { get; set; }
        public List<MapPieceData> Pieces { get; set; } = new List<MapPieceData>();
    }

    internal sealed class MapPieceData
    {
        public string Id { get; set; } = string.Empty;
        public string Name { get; set; } = string.Empty;
        public string Kind { get; set; } = "Cube";
        public float Px { get; set; }
        public float Py { get; set; }
        public float Pz { get; set; }
        public float Rx { get; set; }
        public float Ry { get; set; }
        public float Rz { get; set; }
        public float Sx { get; set; } = 1f;
        public float Sy { get; set; } = 1f;
        public float Sz { get; set; } = 1f;
        public float R { get; set; } = 0.65f;
        public float G { get; set; } = 0.70f;
        public float B { get; set; } = 0.75f;
        public float A { get; set; } = 1f;
        public string AssetKey { get; set; } = string.Empty;
    }

    internal sealed class PrefabDescriptor
    {
        internal string Key;
        internal string Name;
        internal GameObject Source;
        internal int MeshCount;
    }

    internal static class RuntimeMapEditor
    {
        private const float WindowWidth = 1060f;
        private const float WindowHeight = 740f;
        private const int MaxPieces = 3000;

        private static readonly Dictionary<string, GameObject> Objects = new Dictionary<string, GameObject>();
        private static readonly List<MapPieceData> Pieces = new List<MapPieceData>();
        private static readonly Stack<string> UndoStack = new Stack<string>();
        private static readonly Stack<string> RedoStack = new Stack<string>();
        private static readonly List<PrefabDescriptor> Prefabs = new List<PrefabDescriptor>();
        private static readonly Dictionary<string, PrefabDescriptor> PrefabsByKey = new Dictionary<string, PrefabDescriptor>(StringComparer.OrdinalIgnoreCase);
        private static readonly HashSet<string> PrefabKeys = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        private static readonly List<Material> TrackedMaterials = new List<Material>();
        private static readonly Dictionary<string, List<ImportedPart>> ImportCache = new Dictionary<string, List<ImportedPart>>(StringComparer.OrdinalIgnoreCase);
        private static readonly List<GameObject> SuspendedNpcs = new List<GameObject>();
        private static readonly JsonSerializerOptions JsonOptions = new JsonSerializerOptions { WriteIndented = true };
        private static readonly string[] Kinds = { 
            "Floor", "Wall", "Cube", "Ramp", "Cylinder", "Sphere", "Light", "PlayerSpawn", "EnemyMarker",
            "Door", "WeaponBuy", "Perk", "PerkStation", "WeaponCache", "MysteryBox", "LifeToken", "AmmoCrate", "PowerSwitch", "Supercharger", "EnemySpawner"
        };

        private static bool _visible;
        private static bool _playMode;
        private static bool _gameplayControlActive;
        private static bool _confirmClear;
        private static bool _blankWorkspaceActive;
        private static bool _wavePausedByEditor;
        private static bool _oldCanStartWaves;
        private static bool _oldSpawnStandardEnemies;
        private static bool _oldSpawnEliteEnemies;
        private static bool _pendingBlankOnLoad;
        private static string _pendingMapToLoadOnLoad;
        private static string _pendingCustomDisplayName;
        private static string _selectedFrontendMapPath;
        private static Vector2 _frontendMapScroll;
        private static SceneId _pendingHostScene = SceneId.Castle;
        private static bool _initialized;
        private static int _lastInputFrame = -1;
        private static int _teleportEnforceFrames;
        private static GameObject _guiHost;
        private static GameObject _root;
        private static GameObject _workspaceLighting;
        private static GameObject _workspaceFoundation;
        private static GameObject _workspaceVolumeObj;
        private static Exposure _activeExposureComponent;
        private const float BaseGlowNits = 220f;
        private static float _exposureValue = 6.0f;
        private static bool _oldFogState;
        private static float _sunlightIntensity = 5000f;
        private static Material _hdrpTemplateMaterial;
        private static AssetBundle _loadedMapBundle;
        private static bool _bundleSceneMode;
        private static string _pendingBundleActivatePath;
        private static bool _cachedFrontendConnected;
        private static int _lastFrontendConnectCheckFrame = -999;
        private static Vector3 _bundleSpawnPosition = new Vector3(0f, 1.4f, -7f);
        private static Quaternion _bundleSpawnRotation = Quaternion.Euler(0f, 180f, 0f);
        private static float _hostReadySettleTimer = 0f;
        private static Vector3 _origin;
        private static Vector3 _returnPosition;
        private static string _selectedId;
        private static string _hoveredPieceName;
        private static string _mapName = "NewMap";
        private static string _status = "Press F6 to open editor, or Tab to toggle Build Mode.";
        private static string _gridText = "0.5";
        private static float _grid = 0.5f;
        private static Vector2 _pieceScroll;
        private static Vector2 _fileScroll;
        private static Vector2 _prefabScroll;
        private static GameObject[] _prefabScanCandidates;
        private static int _prefabScanIndex;
        private static bool _prefabScanActive;
        private static string _prefabSearch = string.Empty;
        private static string _px = "0", _py = "0", _pz = "0";
        private static string _rx = "0", _ry = "0", _rz = "0";
        private static string _sx = "1", _sy = "1", _sz = "1";
        private static string _r = "0.65", _g = "0.70", _b = "0.75";

        internal static void Initialize()
        {
            if (_initialized) {
                return;
            }

            _initialized = true;
            try {
                Directory.CreateDirectory(MapDirectory);
                ScanImports();
            } catch (Exception ex) {
                MapEditorPlugin.Logger.LogWarning($"Failed to create map directory: {ex.Message}");
            }
        }

        // Creates an Import_<name>.json launcher for every OBJ dropped into SkerRitualCustomMaps/Imports.
        private static void ScanImports()
        {
            var dir = ObjImporter.ImportDirectory(MapDirectory);
            Directory.CreateDirectory(dir);
            foreach (var objPath in Directory.GetFiles(dir, "*.obj")) {
                var name = Path.GetFileNameWithoutExtension(objPath);
                var jsonPath = Path.Combine(MapDirectory, "Import_" + SafeMapName(name) + ".json");
                if (File.Exists(jsonPath)) {
                    continue;
                }
                var doc = new MapDocument { Name = "Import_" + SafeMapName(name), HostScene = "House", OriginY = 1000f };
                doc.Pieces.Add(new MapPieceData {
                    Id = Guid.NewGuid().ToString("N"), Name = name, Kind = "Obj",
                    AssetKey = Path.GetFileName(objPath) + "|auto|yup"
                });
                doc.Pieces.Add(new MapPieceData {
                    Id = Guid.NewGuid().ToString("N"), Name = "Import Spawn", Kind = "PlayerSpawn",
                    Py = 3f, Sx = 0.85f, Sy = 0.2f, Sz = 0.85f, R = 0.2f, G = 1f, B = 0.4f
                });
                File.WriteAllText(jsonPath, JsonSerializer.Serialize(doc, JsonOptions));
                MapEditorPlugin.Logger.LogInfo($"[MapEditor] Created import launcher {jsonPath} for {objPath}. Edit AssetKey 'file.obj|scale|zup' to change units/axis.");
            }
        }

        private static string MapDirectory => string.IsNullOrEmpty(StandaloneBootstrap.PortableRootDir)
            ? Path.Combine(AppContext.BaseDirectory, "Maps")
            : Path.Combine(StandaloneBootstrap.PortableRootDir, "Maps");
        private static string BundleDirectory => (!string.IsNullOrEmpty(StandaloneBootstrap.ForcedBundlePath) && Directory.Exists(Path.GetDirectoryName(StandaloneBootstrap.ForcedBundlePath)))
            ? Path.GetDirectoryName(StandaloneBootstrap.ForcedBundlePath)
            : Path.Combine(string.IsNullOrEmpty(StandaloneBootstrap.PortableRootDir) ? AppContext.BaseDirectory : StandaloneBootstrap.PortableRootDir, "Bundles");

        private static string ResolvePrimaryBundlePath()
        {
            CustomMapPackageManager.RefreshInstalledMaps();
            if (CustomMapPackageManager.InstalledMaps.Count > 0) {
                return CustomMapPackageManager.InstalledMaps[0].ExtractedBundlePath;
            }
            return null;
        }

        private static void ResetCustomMapOnFrontendReturn()
        {
            if (!ZombiesController.Active && !_bundleSceneMode && !_blankWorkspaceActive && !_playMode &&
                _loadedMapBundle == null && string.IsNullOrEmpty(_pendingBundleActivatePath) &&
                string.IsNullOrEmpty(_activeBundleScenePath)) {
                return;
            }
            MapEditorPlugin.Logger.LogInfo("[MapEditor] Returned to Frontend Main Menu — tearing down custom map state.");
            _pendingBlankOnLoad = false;
            _pendingMapToLoadOnLoad = null;
            _pendingBundleActivatePath = null;
            _activeBundleScenePath = null;
            _bundleSceneMode = false;
            _blankWorkspaceActive = false;
            _playMode = false;
            _suppressedHostSceneHandles.Clear();
            SuspendedNpcs.Clear();
            try {
                ZombiesController.ResetGame();
                ZombiesController.ClearTemplates();
            } catch (Exception ex) {
                MapEditorPlugin.Logger.LogWarning($"[MapEditor] ZombiesController.ResetGame error on Frontend return: {ex.Message}");
            }
            if (_loadedMapBundle != null) {
                try { _loadedMapBundle.Unload(true); } catch { }
                _loadedMapBundle = null;
            }
            if (_root != null) { UnityEngine.Object.Destroy(_root); _root = null; }
            if (_workspaceLighting != null) { UnityEngine.Object.Destroy(_workspaceLighting); _workspaceLighting = null; }
            if (_workspaceFoundation != null) { UnityEngine.Object.Destroy(_workspaceFoundation); _workspaceFoundation = null; }
            if (_workspaceVolumeObj != null) { UnityEngine.Object.Destroy(_workspaceVolumeObj); _workspaceVolumeObj = null; }
            _activeExposureComponent = null;
            CleanupAllResources();
            Objects.Clear();
            Pieces.Clear();
        }

        private static bool IsFrontendReadyAndConnected()
        {
            if (!IsInFrontend()) {
                _cachedFrontendConnected = false;
                return false;
            }
            if (Time.frameCount - _lastFrontendConnectCheckFrame < 15) {
                return _cachedFrontendConnected;
            }
            _lastFrontendConnectCheckFrame = Time.frameCount;

            try {
                if (WalesInteractive.Game.SceneManager.IsLoading ||
                    WalesInteractive.Game.SceneManager.InLoadingSequence ||
                    WalesInteractive.Game.SceneManager.InLoadingTransition ||
                    WalesInteractive.Game.SceneManager.InLoadingOperation) {
                    _cachedFrontendConnected = false;
                    return false;
                }

                var mainMenu = UnityEngine.Object.FindObjectOfType<MainMenuPanel>();
                if (mainMenu == null || mainMenu.gameObject == null || !mainMenu.gameObject.activeInHierarchy || !mainMenu.m_Active) {
                    _cachedFrontendConnected = false;
                    return false;
                }

                var pms = PlayModeSelectPanel.Instance;
                if (pms != null && pms.m_Active) {
                    _cachedFrontendConnected = false;
                    return false;
                }

                var nm = WalesInteractive.Networking.NetworkingManager.Instance;
                if (nm != null && (nm._IsConnecting_k__BackingField ||
                    nm._IsConnectingToMaster_k__BackingField ||
                    nm._IsReceivingRegionList_k__BackingField)) {
                    _cachedFrontendConnected = false;
                    return false;
                }

                _cachedFrontendConnected = true;
                return true;
            } catch {
                _cachedFrontendConnected = false;
                return false;
            }
        }

        internal static void Tick()
        {
            EnsureGuiHost();
            if (IsInFrontend()) {
                ResetCustomMapOnFrontendReturn();
            }
            CheckPendingBlankLoad();
            CheckPendingBundleActivation();
            MaintainSafetyLimits();
            ProcessPrefabScan();

            if (ZombiesController.Active) {
                ZombiesController.Update();
            }

            if (Time.frameCount % 60 == 0 && _bundleSceneMode && string.IsNullOrEmpty(_pendingBundleActivatePath)) {
                if (Time.realtimeSinceStartup - _bundleHostUnloadAfterTime < 4.0f) {
                    MaintainBundleSceneIsolation();
                }
            }

            if (Time.frameCount % 120 == 0 && (_blankWorkspaceActive || _playMode) && !_bundleSceneMode) {
                IsolateCustomMap(true);
                HideBaseObjectives();
            }

            if (Time.frameCount == _lastInputFrame) {
                return;
            }
            _lastInputFrame = Time.frameCount;

            // Play-Only Mode: F5 instant launch & F6 toggles Custom Map Browser in the Frontend Main Menu (after server connect)
            bool frontendReady = IsFrontendReadyAndConnected();
            if (frontendReady && Input.GetKeyDown(KeyCode.F5)) {
                string quickBundle = ResolvePrimaryBundlePath();
                if (!string.IsNullOrEmpty(quickBundle)) {
                    LaunchMapFromMenu(quickBundle, _pendingHostScene);
                }
            }

            if (Input.GetKeyDown(KeyCode.F6) && frontendReady) {
                SetVisible(!_visible);
                SetGameControl(false);
            }

            if (_visible && !frontendReady) {
                SetVisible(false);
            }

            ApplyCursorState();
        }

        private static void CheckBuildModeHotkeys()
        {
            // Live brightness tuning: [ ] = exposure darker/brighter, - = sun down, = sun up
            if (Input.GetKeyDown(KeyCode.LeftBracket)) AdjustExposure(0.5f);
            if (Input.GetKeyDown(KeyCode.RightBracket)) AdjustExposure(-0.5f);
            if (Input.GetKeyDown(KeyCode.Minus)) AdjustSunlight(-_sunlightIntensity * 0.25f);
            if (Input.GetKeyDown(KeyCode.Equals)) AdjustSunlight(_sunlightIntensity * 0.33f);
            // Number keys 1-9 for instant placement at crosshair
            if (Input.GetKeyDown(KeyCode.Alpha1) || Input.GetKeyDown(KeyCode.Keypad1)) AddPiece("Floor");
            else if (Input.GetKeyDown(KeyCode.Alpha2) || Input.GetKeyDown(KeyCode.Keypad2)) AddPiece("Wall");
            else if (Input.GetKeyDown(KeyCode.Alpha3) || Input.GetKeyDown(KeyCode.Keypad3)) AddPiece("Cube");
            else if (Input.GetKeyDown(KeyCode.Alpha4) || Input.GetKeyDown(KeyCode.Keypad4)) AddPiece("Ramp");
            else if (Input.GetKeyDown(KeyCode.Alpha5) || Input.GetKeyDown(KeyCode.Keypad5)) AddPiece("Cylinder");
            else if (Input.GetKeyDown(KeyCode.Alpha6) || Input.GetKeyDown(KeyCode.Keypad6)) AddPiece("Sphere");
            else if (Input.GetKeyDown(KeyCode.Alpha7) || Input.GetKeyDown(KeyCode.Keypad7)) AddPiece("Light");
            else if (Input.GetKeyDown(KeyCode.Alpha8) || Input.GetKeyDown(KeyCode.Keypad8)) AddPiece("PlayerSpawn");
            else if (Input.GetKeyDown(KeyCode.Alpha9) || Input.GetKeyDown(KeyCode.Keypad9)) AddPiece("EnemyMarker");
        }

        private static void UpdateCrosshairHover()
        {
            var camera = GetActiveCamera();
            if (camera == null) {
                _hoveredPieceName = null;
                return;
            }

            RaycastHit hit;
            if (Physics.Raycast(camera.transform.position, camera.transform.forward, out hit, 150f) && hit.collider != null) {
                foreach (var pair in Objects) {
                    var obj = pair.Value;
                    if (obj != null && (hit.collider.gameObject == obj || hit.collider.transform.IsChildOf(obj.transform))) {
                        _hoveredPieceName = obj.name;
                        return;
                    }
                }
            }
            _hoveredPieceName = null;
        }

        private static void ApplyCursorState()
        {
            if (!_visible || _playMode || _gameplayControlActive) {
                // Game has control or editor is closed
                return;
            }

            // Editor menu has full takeover
            Cursor.lockState = CursorLockMode.None;
            Cursor.visible = true;
        }

        private static void SetVisible(bool visible)
        {
            _visible = visible;
            if (visible) {
                SetInputTakeover(!_gameplayControlActive);
            } else {
                _gameplayControlActive = false;
                SetInputTakeover(false);
            }
        }

        private static void SetGameControl(bool gameHasControl)
        {
            _gameplayControlActive = gameHasControl;
            SetInputTakeover(!gameHasControl);

            if (gameHasControl) {
                _status = "Build Mode: Aim and press 1-9 to place pieces, E to select piece, Tab/F6 for Edit Menu.";
                MapEditorPlugin.Logger.LogInfo("[MapEditor] Control handed to game player (Build Mode).");
            } else {
                _status = "Edit Menu Takeover: Mouse active. Adjust transform/color or browse prefabs.";
                MapEditorPlugin.Logger.LogInfo("[MapEditor] Control returned to editor menu.");
            }
        }

        private static void SetInputTakeover(bool menuActive)
        {
            try {
                InputSystem.Enabled = true;
                InputSystem.MenuActive = menuActive;
                InputSystem.DebugMenuActive = false;
            } catch { }

            if (!menuActive) {
                try {
                    AudioListener.pause = false;
                    AudioListener.volume = 1f;
                    Time.timeScale = 1f;
                } catch { }
            }

            try {
                UnitPlayer player;
                if (IsPlayerReady(out player) && player != null) {
                    var input = player.GetPlayerInput() ?? player.GetComponent<CharacterPlayerInput>() ?? player.GetComponentInChildren<CharacterPlayerInput>();
                    if (input != null) {
                        input.EnableGameplayInput(!menuActive);
                        input.DisableCursor = !menuActive;
                        input.m_LockLook = menuActive;
                    }
                    if (!menuActive) {
                        var loco = player.GetComponent<UltimateCharacterLocomotion>();
                        if (loco != null && !loco.enabled) loco.enabled = true;
                    }
                }
            } catch (Exception ex) {
                MapEditorPlugin.Logger.LogDebug($"[MapEditor] SetInputTakeover notice: {ex.Message}");
            }

            if (IsInFrontend() || menuActive) {
                Cursor.lockState = CursorLockMode.None;
                Cursor.visible = true;
            } else {
                Cursor.lockState = CursorLockMode.Locked;
                Cursor.visible = false;
            }
        }

        private static bool IsInFrontend()
        {
            try {
                var scene = UnityEngine.SceneManagement.SceneManager.GetActiveScene();
                if (!scene.isLoaded) return true;
                var name = scene.name;
                return string.IsNullOrEmpty(name) ||
                       name.IndexOf("Frontend", StringComparison.OrdinalIgnoreCase) >= 0 ||
                       name.IndexOf("Menu", StringComparison.OrdinalIgnoreCase) >= 0 ||
                       name.IndexOf("Splash", StringComparison.OrdinalIgnoreCase) >= 0;
            } catch {
                return true;
            }
        }

        private static UnitPlayer _cachedPlayer;
        private static int _lastPlayerSearchFrame = -999;

        internal static bool IsPlayerReady(out UnitPlayer player)
        {
            player = null;
            try {
                if (_cachedPlayer != null && _cachedPlayer.Pointer != IntPtr.Zero &&
                    _cachedPlayer.gameObject != null && _cachedPlayer.gameObject.activeInHierarchy) {
                    player = _cachedPlayer;
                    return true;
                }
                if (Time.frameCount - _lastPlayerSearchFrame < 30) return false;
                _lastPlayerSearchFrame = Time.frameCount;
                if (IsInFrontend()) return false;

                _cachedPlayer = UnityEngine.Object.FindObjectOfType<UnitPlayer>();
                if (_cachedPlayer == null && UnitManager.Instance != null) {
                    _cachedPlayer = UnitManager.Instance.GetLocalUnit();
                }
                player = _cachedPlayer;
                return player != null && player.gameObject != null && player.gameObject.activeInHierarchy;
            } catch {
                _cachedPlayer = null;
                return false;
            }
        }

        private static bool IsHostGameplaySceneLoaded()
        {
            for (int i = 0; i < UnityEngine.SceneManagement.SceneManager.sceneCount; i++) {
                var s = UnityEngine.SceneManagement.SceneManager.GetSceneAt(i);
                if (s.IsValid() && s.isLoaded && s.name.EndsWith("_Gameplay", StringComparison.OrdinalIgnoreCase)) {
                    return true;
                }
            }
            return false;
        }

        private static void CheckPendingBlankLoad()
        {
            if (!_pendingBlankOnLoad) {
                return;
            }
            DisableConflictingModsForCustomMap();
            if (IsInFrontend()) {
                _hostReadySettleTimer = 0f;
                return;
            }
            try {
                if (WalesInteractive.Game.SceneManager.IsLoading ||
                    WalesInteractive.Game.SceneManager.InLoadingSequence ||
                    WalesInteractive.Game.SceneManager.InLoadingTransition ||
                    WalesInteractive.Game.SceneManager.InLoadingOperation) {
                    _hostReadySettleTimer = 0f;
                    return;
                }
            } catch { }

            UnitPlayer player;
            if (!IsHostGameplaySceneLoaded() || !IsPlayerReady(out player) || player == null) {
                _hostReadySettleTimer = 0f;
                return;
            }

            _hostReadySettleTimer += Time.unscaledDeltaTime;
            if (_hostReadySettleTimer < 1.5f) {
                return;
            }
            _hostReadySettleTimer = 0f;
            _pendingBlankOnLoad = false;

            if (!string.IsNullOrEmpty(_pendingMapToLoadOnLoad) &&
                _pendingMapToLoadOnLoad.EndsWith(".bundle", StringComparison.OrdinalIgnoreCase) &&
                File.Exists(_pendingMapToLoadOnLoad)) {
                var bundlePath = _pendingMapToLoadOnLoad;
                _pendingMapToLoadOnLoad = null;
                MapEditorPlugin.Logger.LogInfo($"[MapEditor] Auto-loading Unity AssetBundle scene: {bundlePath}");
                LoadBundleMap(bundlePath);
                return;
            }

            MapEditorPlugin.Logger.LogInfo("[MapEditor] Player ready in host level! Constructing Blank Workspace immediately...");
            CreateBlankWorkspace();

            if (!string.IsNullOrEmpty(_pendingMapToLoadOnLoad) && File.Exists(_pendingMapToLoadOnLoad)) {
                var mapPath = _pendingMapToLoadOnLoad;
                _pendingMapToLoadOnLoad = null;
                MapEditorPlugin.Logger.LogInfo($"[MapEditor] Auto-loading selected map: {mapPath}");
                LoadMap(mapPath);
                MovePlayerToSpawn();
                IsolateCustomMap(true);
                SetPlayMode(true);
            } else {
                IsolateCustomMap(true);
                SetVisible(true);
                SetGameControl(true);
            }
        }

        private static bool IsTorchOrElectricNpc(UnitNPC npc)
        {
            if (npc == null || npc.gameObject == null) return false;
            string n = npc.gameObject.name ?? string.Empty;
            return n.IndexOf("Torch", StringComparison.OrdinalIgnoreCase) >= 0 ||
                   n.IndexOf("Electric", StringComparison.OrdinalIgnoreCase) >= 0;
        }

        private static readonly string[] ForbiddenNpcTokens = {
            "Tentacle", "Kraken", "Tendril", "Dummy", "Target", "Turret", "Trap", "Pod",
            "Elisabeth", "Lamb", "Sheep", "Goat", "Cutscene", "Friendly", "Quest",
            "Passive", "Idle", "Static", "Corpse"
        };

        private static bool ContainsAnyToken(string value, string[] tokens)
        {
            if (string.IsNullOrEmpty(value)) return false;
            for (int i = 0; i < tokens.Length; i++) {
                if (value.IndexOf(tokens[i], StringComparison.OrdinalIgnoreCase) >= 0) {
                    return true;
                }
            }
            return false;
        }

        internal static bool IsBossOrSpecialNpc(UnitNPC npc)
        {
            if (npc == null || npc.gameObject == null) return false;
            try {
                if (npc.Data != null) {
                    if (npc.Data.Rank != Ranks.Normal) return true;
                    string dn = npc.Data.Name ?? string.Empty;
                    string din = npc.Data.InternalName ?? string.Empty;
                    if (dn.IndexOf("Abraham", StringComparison.OrdinalIgnoreCase) >= 0 ||
                        din.IndexOf("Abraham", StringComparison.OrdinalIgnoreCase) >= 0 ||
                        dn.IndexOf("BowlerHat", StringComparison.OrdinalIgnoreCase) >= 0 ||
                        din.IndexOf("BowlerHat", StringComparison.OrdinalIgnoreCase) >= 0 ||
                        dn.IndexOf("Isaac", StringComparison.OrdinalIgnoreCase) >= 0 ||
                        din.IndexOf("Isaac", StringComparison.OrdinalIgnoreCase) >= 0 ||
                        dn.IndexOf("Balor", StringComparison.OrdinalIgnoreCase) >= 0 ||
                        din.IndexOf("Balor", StringComparison.OrdinalIgnoreCase) >= 0 ||
                        dn.IndexOf("Elisabeth", StringComparison.OrdinalIgnoreCase) >= 0 ||
                        din.IndexOf("Elisabeth", StringComparison.OrdinalIgnoreCase) >= 0 ||
                        dn.IndexOf("Boss", StringComparison.OrdinalIgnoreCase) >= 0 ||
                        din.IndexOf("Boss", StringComparison.OrdinalIgnoreCase) >= 0 ||
                        dn.IndexOf("Elite", StringComparison.OrdinalIgnoreCase) >= 0 ||
                        din.IndexOf("Elite", StringComparison.OrdinalIgnoreCase) >= 0 ||
                        dn.IndexOf("Stranger", StringComparison.OrdinalIgnoreCase) >= 0 ||
                        din.IndexOf("Stranger", StringComparison.OrdinalIgnoreCase) >= 0 ||
                        dn.IndexOf("Matron", StringComparison.OrdinalIgnoreCase) >= 0 ||
                        din.IndexOf("Matron", StringComparison.OrdinalIgnoreCase) >= 0 ||
                        dn.IndexOf("Phantom", StringComparison.OrdinalIgnoreCase) >= 0 ||
                        din.IndexOf("Phantom", StringComparison.OrdinalIgnoreCase) >= 0) {
                        return true;
                    }
                }
            } catch { }
            string n = npc.gameObject.name ?? string.Empty;
            return n.IndexOf("BowlerHat", StringComparison.OrdinalIgnoreCase) >= 0 ||
                   n.IndexOf("Angry", StringComparison.OrdinalIgnoreCase) >= 0 ||
                   n.IndexOf("TopHat", StringComparison.OrdinalIgnoreCase) >= 0 ||
                   n.IndexOf("Isaac", StringComparison.OrdinalIgnoreCase) >= 0 ||
                   n.IndexOf("Abraham", StringComparison.OrdinalIgnoreCase) >= 0 ||
                   n.IndexOf("Boss", StringComparison.OrdinalIgnoreCase) >= 0 ||
                   n.IndexOf("Elite", StringComparison.OrdinalIgnoreCase) >= 0 ||
                   n.IndexOf("Stranger", StringComparison.OrdinalIgnoreCase) >= 0 ||
                   n.IndexOf("Executioner", StringComparison.OrdinalIgnoreCase) >= 0 ||
                   n.IndexOf("Blunderbuss", StringComparison.OrdinalIgnoreCase) >= 0 ||
                   n.IndexOf("Destroyer", StringComparison.OrdinalIgnoreCase) >= 0 ||
                   n.IndexOf("Matron", StringComparison.OrdinalIgnoreCase) >= 0 ||
                   n.IndexOf("Balor", StringComparison.OrdinalIgnoreCase) >= 0 ||
                   n.IndexOf("Phantom", StringComparison.OrdinalIgnoreCase) >= 0 ||
                   n.IndexOf("Hound", StringComparison.OrdinalIgnoreCase) >= 0 ||
                   n.IndexOf("Dog", StringComparison.OrdinalIgnoreCase) >= 0 ||
                   n.IndexOf("Tentacle", StringComparison.OrdinalIgnoreCase) >= 0 ||
                   n.IndexOf("Kraken", StringComparison.OrdinalIgnoreCase) >= 0 ||
                   n.IndexOf("Banshee", StringComparison.OrdinalIgnoreCase) >= 0 ||
                   n.IndexOf("Screamer", StringComparison.OrdinalIgnoreCase) >= 0 ||
                   n.IndexOf("Siren", StringComparison.OrdinalIgnoreCase) >= 0 ||
                   n.IndexOf("Mariner", StringComparison.OrdinalIgnoreCase) >= 0 ||
                   n.IndexOf("Ignis", StringComparison.OrdinalIgnoreCase) >= 0;
        }

        internal static bool IsForbiddenHazardOrStationaryNpc(UnitNPC npc)
        {
            if (npc == null || npc.gameObject == null) return true;
            if (ContainsAnyToken(npc.gameObject.name, ForbiddenNpcTokens)) {
                return true;
            }
            if (npc.GetComponent<UnityEngine.AI.NavMeshAgent>() == null) {
                return true;
            }
            var smrs = npc.GetComponentsInChildren<SkinnedMeshRenderer>(true);
            if (smrs != null) {
                for (int i = 0; i < smrs.Length; i++) {
                    var smr = smrs[i];
                    if (smr == null) continue;
                    string sn = smr.gameObject != null ? smr.gameObject.name : null;
                    string mn = smr.sharedMesh != null ? smr.sharedMesh.name : null;
                    if (ContainsAnyToken(sn, ForbiddenNpcTokens) || ContainsAnyToken(mn, ForbiddenNpcTokens)) {
                        return true;
                    }
                }
            }
            return false;
        }

        internal static void DeactivateForbiddenNpc(UnitNPC npc)
        {
            if (npc == null || npc.gameObject == null) return;
            try {
                var rs = npc.GetComponentsInChildren<Renderer>(true);
                for (int i = 0; i < rs.Length; i++) {
                    if (rs[i] != null) rs[i].enabled = false;
                }
                var cols = npc.GetComponentsInChildren<Collider>(true);
                for (int i = 0; i < cols.Length; i++) {
                    if (cols[i] != null) cols[i].enabled = false;
                }
                var drs = npc.GetComponentsInChildren<DamageReceiver>(true);
                for (int i = 0; i < drs.Length; i++) {
                    if (drs[i] != null) {
                        drs[i].ReceiveDamage = false;
                        drs[i].Active = false;
                        drs[i].enabled = false;
                    }
                }
                if (UnitManager.Instance != null) {
                    try { UnitManager.Instance.UnregisterUnit(npc); } catch { }
                }
            } catch { }
            npc.gameObject.SetActive(false);
        }

        internal static bool IsValidWalkingZombieTemplate(UnitNPC npc, bool allowTorchAndElectric = false)
        {
            if (npc == null || npc.gameObject == null) return false;
            string n = npc.gameObject.name ?? string.Empty;
            if (n.IndexOf("Template", StringComparison.OrdinalIgnoreCase) >= 0) return false;
            if (n.IndexOf("(Clone) (Clone)", StringComparison.OrdinalIgnoreCase) >= 0) return false;
            if (n.IndexOf("Passive", StringComparison.OrdinalIgnoreCase) >= 0) return false;
            try {
                if (npc.IsDead()) return false;
                if (npc.Data != null && npc.Data.Rank != Ranks.Normal) return false;
            } catch { }
            if (IsForbiddenHazardOrStationaryNpc(npc)) return false;
            if (IsBossOrSpecialNpc(npc)) return false;
            if (!allowTorchAndElectric && IsTorchOrElectricNpc(npc)) return false;
            var smrs = npc.GetComponentsInChildren<SkinnedMeshRenderer>(true);
            return smrs != null && smrs.Length > 0;
        }

        internal static bool TryCacheWalkingZombie(UnitNPC npc, bool allowTorchAndElectric = false)
        {
            if (ZombiesController.ZombieTemplate != null) return false;
            if (!IsValidWalkingZombieTemplate(npc, allowTorchAndElectric)) return false;
            try {
                var cacheObj = UnityEngine.Object.Instantiate(npc.gameObject);
                cacheObj.name = "Zombies_EnemyTemplate";
                cacheObj.SetActive(false);
                UnityEngine.Object.DontDestroyOnLoad(cacheObj);
                var ls = cacheObj.GetComponentsInChildren<Light>(true);
                for (int i = 0; i < ls.Length; i++) {
                    if (ls[i] != null) ls[i].enabled = false;
                }
                var rs = cacheObj.GetComponentsInChildren<Renderer>(true);
                for (int i = 0; i < rs.Length; i++) {
                    if (rs[i] != null) {
                        rs[i].enabled = true;
                        rs[i].lightProbeUsage = LightProbeUsage.Off;
                        rs[i].reflectionProbeUsage = ReflectionProbeUsage.Off;
                    }
                }
                var cols = cacheObj.GetComponentsInChildren<Collider>(true);
                for (int i = 0; i < cols.Length; i++) {
                    if (cols[i] != null) cols[i].enabled = true;
                }
                try {
                    var cacheNpc = cacheObj.GetComponent<UnitNPC>();
                    if (cacheNpc != null && UnitManager.Instance != null) {
                        UnitManager.Instance.UnregisterUnit(cacheNpc);
                    }
                } catch { }
                ZombiesController.ZombieTemplate = cacheObj;
                MapEditorPlugin.Logger.LogInfo($"[MapEditor] Cached walking Sker enemy template ({npc.gameObject.name}).");
                return true;
            } catch (Exception ex) {
                MapEditorPlugin.Logger.LogWarning($"[MapEditor] TryCacheWalkingZombie note: {ex.Message}");
                return false;
            }
        }

        internal static bool TryCacheBossTemplate(UnitNPC npc)
        {
            if (ZombiesController.BossTemplate != null || npc == null || npc.Pointer == IntPtr.Zero) return false;
            if (!IsBossOrSpecialNpc(npc) || IsForbiddenHazardOrStationaryNpc(npc)) return false;
            var smrs = npc.GetComponentsInChildren<SkinnedMeshRenderer>(true);
            if (smrs == null || smrs.Length == 0) return false;
            try {
                var cacheObj = UnityEngine.Object.Instantiate(npc.gameObject);
                cacheObj.name = "Zombies_BossTemplate";
                cacheObj.SetActive(false);
                UnityEngine.Object.DontDestroyOnLoad(cacheObj);
                var rs = cacheObj.GetComponentsInChildren<Renderer>(true);
                for (int i = 0; i < rs.Length; i++) {
                    if (rs[i] != null) {
                        rs[i].enabled = true;
                        rs[i].lightProbeUsage = LightProbeUsage.Off;
                        rs[i].reflectionProbeUsage = ReflectionProbeUsage.Off;
                    }
                }
                var cols = cacheObj.GetComponentsInChildren<Collider>(true);
                for (int i = 0; i < cols.Length; i++) {
                    if (cols[i] != null) cols[i].enabled = true;
                }
                try {
                    var cacheNpc = cacheObj.GetComponent<UnitNPC>();
                    if (cacheNpc != null && UnitManager.Instance != null) {
                        UnitManager.Instance.UnregisterUnit(cacheNpc);
                    }
                } catch { }
                ZombiesController.BossTemplate = cacheObj;
                MapEditorPlugin.Logger.LogInfo($"[MapEditor] Cached Sker boss enemy template ({npc.gameObject.name}).");
                return true;
            } catch (Exception ex) {
                MapEditorPlugin.Logger.LogWarning($"[MapEditor] TryCacheBossTemplate note: {ex.Message}");
                return false;
            }
        }

        private static void CacheZombieTemplate()
        {
            if (ZombiesController.ZombieTemplate != null) {
                var existingNpc = ZombiesController.ZombieTemplate.GetComponent<UnitNPC>();
                if (existingNpc != null && IsBossOrSpecialNpc(existingNpc)) {
                    try { UnityEngine.Object.Destroy(ZombiesController.ZombieTemplate); } catch { }
                    ZombiesController.ZombieTemplate = null;
                }
            }
            if (ZombiesController.ZombieTemplate != null && ZombiesController.BossTemplate != null) return;
            try {
                var npcs = UnityEngine.Object.FindObjectsOfType<UnitNPC>();
                if (npcs != null) {
                    for (int i = 0; i < npcs.Length; i++) {
                        if (ZombiesController.ZombieTemplate == null) TryCacheWalkingZombie(npcs[i], false);
                        if (ZombiesController.BossTemplate == null) TryCacheBossTemplate(npcs[i]);
                        if (ZombiesController.ZombieTemplate != null && ZombiesController.BossTemplate != null) return;
                    }
                }
                var allNpcs = Resources.FindObjectsOfTypeAll<UnitNPC>();
                if (allNpcs != null) {
                    for (int i = 0; i < allNpcs.Length; i++) {
                        if (ZombiesController.ZombieTemplate == null) TryCacheWalkingZombie(allNpcs[i], false);
                        if (ZombiesController.BossTemplate == null) TryCacheBossTemplate(allNpcs[i]);
                        if (ZombiesController.ZombieTemplate != null && ZombiesController.BossTemplate != null) return;
                    }
                }
                if (ZombiesController.ZombieTemplate == null) {
                    var allNpcData = Resources.FindObjectsOfTypeAll<NPCData>();
                    if (allNpcData != null) {
                        for (int i = 0; i < allNpcData.Length; i++) {
                            var data = allNpcData[i];
                            if (data == null || data.Rank != Ranks.Normal || data.Prefab == null) continue;
                            var prefabNpc = data.Prefab.GetComponent<UnitNPC>();
                            if (prefabNpc != null && TryCacheWalkingZombie(prefabNpc, false)) break;
                        }
                    }
                }
                if (ZombiesController.ZombieTemplate == null && npcs != null) {
                    for (int i = 0; i < npcs.Length; i++) {
                        if (TryCacheWalkingZombie(npcs[i], true)) break;
                    }
                }
                if (ZombiesController.ZombieTemplate == null && allNpcs != null) {
                    for (int i = 0; i < allNpcs.Length; i++) {
                        if (TryCacheWalkingZombie(allNpcs[i], true)) break;
                    }
                }
            } catch (Exception ex) {
                MapEditorPlugin.Logger.LogWarning($"[MapEditor] CacheZombieTemplate note: {ex.Message}");
            }
        }

        private static unsafe AssetBundle LoadAssetBundleFromFileSafe(string path)
        {
            if (string.IsNullOrEmpty(path)) return null;
            fixed (char* ptr = path) {
                var span = new UnityEngine.Bindings.ManagedSpanWrapper((void*)ptr, path.Length);
                IntPtr gcHandlePtr = AssetBundle.LoadFromFile_Internal_Injected(ref span, 0u, 0UL);
                return gcHandlePtr != IntPtr.Zero
                    ? UnityEngine.Bindings.Unmarshal.UnmarshalUnityObject<AssetBundle>(gcHandlePtr)
                    : null;
            }
        }

        private static void LoadBundleMap(string bundlePath)
        {
            try {
                _suppressedHostSceneHandles.Clear();
                DisableConflictingModsForCustomMap();
                CacheZombieTemplate();
                PauseWavesAndEnemies();
                HideBaseObjectives();
                ClearRuntime();

                if (_loadedMapBundle != null) {
                    try { _loadedMapBundle.Unload(true); } catch { }
                    _loadedMapBundle = null;
                }

                _loadedMapBundle = LoadAssetBundleFromFileSafe(bundlePath);
                if (_loadedMapBundle == null) {
                    _status = $"Failed to load AssetBundle: {Path.GetFileName(bundlePath)}";
                    MapEditorPlugin.Logger.LogError($"[MapEditor] {_status}");
                    return;
                }

                var scenePaths = _loadedMapBundle.GetAllScenePaths();
                if (scenePaths == null || scenePaths.Length == 0) {
                    _status = $"AssetBundle contains no scenes: {Path.GetFileName(bundlePath)}";
                    MapEditorPlugin.Logger.LogError($"[MapEditor] {_status}");
                    return;
                }

                _bundleSceneMode = true;
                _blankWorkspaceActive = true;
                _origin = Vector3.zero;
                _mapName = !string.IsNullOrWhiteSpace(_pendingCustomDisplayName)
                    ? _pendingCustomDisplayName
                    : Path.GetFileNameWithoutExtension(bundlePath);
                _pendingCustomDisplayName = null;
                _pendingBundleActivatePath = scenePaths[0];
                MapEditorPlugin.Logger.LogInfo($"[MapEditor] Loading native Unity scene '{scenePaths[0]}' additively from {Path.GetFileName(bundlePath)}...");
                UnityEngine.SceneManagement.SceneManager.LoadScene(scenePaths[0], LoadSceneMode.Additive);
            } catch (Exception ex) {
                _bundleSceneMode = false;
                _status = $"Bundle load failed: {ex.Message}";
                MapEditorPlugin.Logger.LogError($"[MapEditor] LoadBundleMap failed: {ex}");
            }
        }

        private static string _activeBundleScenePath;
        private static float _bundleHostUnloadAfterTime;
        private static readonly HashSet<int> _suppressedHostSceneHandles = new HashSet<int>();

        private static bool IsEssentialHostRoot(GameObject root)
        {
            if (root == null) return true;
            return root.GetComponentInChildren<UnitPlayer>(true) != null ||
                   root.GetComponentInChildren<Camera>(true) != null ||
                   root.GetComponentInChildren<GameModeManager>(true) != null ||
                   root.GetComponentInChildren<HordeGameModeManager>(true) != null ||
                   root.GetComponentInChildren<GlobalWaveManager>(true) != null ||
                   root.GetComponentInChildren<UnitManager>(true) != null;
        }

        internal static void DisableConflictingModsForCustomMap()
        {
            try {
                var assemblies = AppDomain.CurrentDomain.GetAssemblies();
                for (int i = 0; i < assemblies.Length; i++) {
                    var asm = assemblies[i];
                    var espType = asm.GetType("SkerRitualQuestESP.QuestEspPlugin", false);
                    if (espType != null) {
                        var field = espType.GetField("Enabled", BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static);
                        if (field != null && field.GetValue(null) is bool espEnabled && espEnabled) {
                            field.SetValue(null, false);
                            MapEditorPlugin.Logger.LogInfo("[MapEditor] Disabled SkerRitualQuestESP in custom map.");
                        }
                    }
                }
                var espCanvas = GameObject.Find("SkerRitualQuestESP_Canvas");
                if (espCanvas != null && espCanvas.activeSelf) {
                    espCanvas.SetActive(false);
                }
            } catch (Exception ex) {
                MapEditorPlugin.Logger.LogWarning($"[MapEditor] DisableConflictingModsForCustomMap note: {ex.Message}");
            }
        }

        internal static void ConfigurePlayerForCustomScene()
        {
            try {
                // Remove host outdoor LightProbes so SR_LVL_Castle daylight cannot wash out dynamic characters or weapons
                LightmapSettings.lightProbes = null;
            } catch { }

            try {
                UnitPlayer player;
                if (IsPlayerReady(out player) && player != null) {
                    Transform pTorch = player.transform.Find("Catacombs_PlayerTorch");
                    if (pTorch != null) UnityEngine.Object.Destroy(pTorch.gameObject);
                    var playerLights = player.GetComponentsInChildren<Light>(true);
                    for (int i = 0; i < playerLights.Length; i++) {
                        if (playerLights[i] != null && playerLights[i].intensity > 40f) {
                            playerLights[i].intensity = 40f;
                        }
                    }
                }
                var cam = Camera.main;
                if (cam != null) {
                    Transform cTorch = cam.transform.Find("Catacombs_PlayerTorch");
                    if (cTorch != null) UnityEngine.Object.Destroy(cTorch.gameObject);
                    var camLights = cam.GetComponentsInChildren<Light>(true);
                    for (int i = 0; i < camLights.Length; i++) {
                        if (camLights[i] != null && camLights[i].intensity > 40f) {
                            camLights[i].intensity = 40f;
                        }
                    }
                }

                // Keep only Catacombs_HDRP_GlobalVolume active (disable all host global and local volumes).
                var allVolumes = Resources.FindObjectsOfTypeAll<Volume>();
                if (allVolumes != null) {
                    for (int i = 0; i < allVolumes.Length; i++) {
                        var v = allVolumes[i];
                        if (v == null || v.gameObject == null || !v.gameObject.scene.IsValid()) continue;
                        if (v.gameObject.name == "Catacombs_HDRP_GlobalVolume" || v.gameObject.scene.path == _activeBundleScenePath) {
                            v.priority = 10000f;
                            v.weight = 1f;
                            v.enabled = true;
                        } else {
                            v.weight = 0f;
                            v.enabled = false;
                        }
                    }
                }
            } catch (Exception ex) {
                MapEditorPlugin.Logger.LogWarning($"[MapEditor] ConfigurePlayerForCustomScene note: {ex.Message}");
            }
        }

        private static void UnloadOtherHostScenes(Scene customScene, bool logAllScenes, bool allowSuppressAll)
        {
            try {
                UnitPlayer player;
                if (IsPlayerReady(out player) && player != null) {
                    var pScene = player.gameObject.scene;
                    if (pScene != customScene && pScene.name.IndexOf("Persistent", StringComparison.OrdinalIgnoreCase) < 0) {
                        var pRoot = player.transform.root.gameObject;
                        UnityEngine.SceneManagement.SceneManager.MoveGameObjectToScene(pRoot, customScene);
                        MapEditorPlugin.Logger.LogInfo($"[MapEditor] Moved player root '{pRoot.name}' from '{pScene.name}' into custom scene.");
                    }
                }

                if (logAllScenes) {
                    for (int i = 0; i < UnityEngine.SceneManagement.SceneManager.sceneCount; i++) {
                        var s = UnityEngine.SceneManagement.SceneManager.GetSceneAt(i);
                        MapEditorPlugin.Logger.LogInfo($"[MapEditor] Loaded scene[{i}]: name='{s.name}' path='{s.path}' valid={s.IsValid()} loaded={s.isLoaded} roots={s.rootCount}");
                    }
                }

                if (!allowSuppressAll) return;

                // Keep SR_LVL_Castle & SR_LVL_Castle_Gameplay loaded so native HordeGameModeManager/GlobalWaveManager remain alive,
                // and suppress their visuals, colliders, host NPCs, pickups, statues, lights, and volumes instead of unloading!
                for (int i = 0; i < UnityEngine.SceneManagement.SceneManager.sceneCount; i++) {
                    var s = UnityEngine.SceneManagement.SceneManager.GetSceneAt(i);
                    if (!s.IsValid() || !s.isLoaded || s == customScene) continue;
                    if (s.name.IndexOf("Persistent", StringComparison.OrdinalIgnoreCase) >= 0 ||
                        s.name.IndexOf("DontDestroy", StringComparison.OrdinalIgnoreCase) >= 0 ||
                        s.name.EndsWith("_Audio", StringComparison.OrdinalIgnoreCase)) {
                        continue;
                    }
                    if (!_suppressedHostSceneHandles.Contains(s.handle)) {
                        SuppressHostGameplayScene(s);
                        _suppressedHostSceneHandles.Add(s.handle);
                    }
                }
            } catch (Exception ex) {
                MapEditorPlugin.Logger.LogWarning($"[MapEditor] UnloadOtherHostScenes note: {ex.Message}");
            }
        }

        private static void SuppressHostGameplayScene(Scene hostScene)
        {
            try {
                ZombiesController.CacheHostShopAssets();
                CacheZombieTemplate();
                MapEditorPlugin.Logger.LogInfo($"[MapEditor] Non-destructively suppressing host scene '{hostScene.name}'...");
                var roots = hostScene.GetRootGameObjects();
                for (int i = 0; i < roots.Length; i++) {
                    var root = roots[i];
                    if (root == null) continue;

                    // Always disable host Lights, ReflectionProbes, and Volumes (Catacombs_HDRP_GlobalVolume stays enabled)
                    var lights = root.GetComponentsInChildren<Light>(true);
                    for (int j = 0; j < lights.Length; j++) {
                        if (lights[j] != null && lights[j].enabled && lights[j].GetComponentInParent<UnitPlayer>() == null) {
                            lights[j].enabled = false;
                        }
                    }

                    var volumes = root.GetComponentsInChildren<Volume>(true);
                    for (int j = 0; j < volumes.Length; j++) {
                        if (volumes[j] != null && volumes[j].gameObject.name != "Catacombs_HDRP_GlobalVolume") {
                            volumes[j].weight = 0f;
                            volumes[j].enabled = false;
                        }
                    }

                    var probes = root.GetComponentsInChildren<ReflectionProbe>(true);
                    for (int j = 0; j < probes.Length; j++) {
                        if (probes[j] != null && probes[j].enabled) probes[j].enabled = false;
                    }

                    if (IsEssentialHostRoot(root)) {
                        continue;
                    }

                    var npcs = root.GetComponentsInChildren<UnitNPC>(true);
                    for (int j = 0; j < npcs.Length; j++) {
                        if (npcs[j] == null || npcs[j].gameObject == null) continue;
                        if (IsForbiddenHazardOrStationaryNpc(npcs[j])) {
                            DeactivateForbiddenNpc(npcs[j]);
                            continue;
                        }
                        if (!SuspendedNpcs.Contains(npcs[j].gameObject) && npcs[j].gameObject.activeSelf) {
                            npcs[j].gameObject.SetActive(false);
                        }
                    }

                    var markers = root.GetComponentsInChildren<ObjectiveMarker>(true);
                    for (int j = 0; j < markers.Length; j++) {
                        if (markers[j] != null) markers[j].gameObject.SetActive(false);
                    }

                    var inters = root.GetComponentsInChildren<Opsive.UltimateCharacterController.Traits.Interactable>(true);
                    for (int j = 0; j < inters.Length; j++) {
                        if (inters[j] != null && inters[j].GetComponentInParent<UnitBase>() == null) inters[j].enabled = false;
                    }

                    var dmgReceivers = root.GetComponentsInChildren<DamageReceiver>(true);
                    for (int j = 0; j < dmgReceivers.Length; j++) {
                        var dr = dmgReceivers[j];
                        if (dr != null) {
                            if (dr.GetComponentInParent<UnitBase>() != null || dr.GetComponentInParent<UnitNPC>() != null) continue;
                            dr.ReceiveDamage = false;
                            dr.Active = false;
                            dr.enabled = false;
                        }
                    }

                    var pickups = root.GetComponentsInChildren<InteractivePickup>(true);
                    for (int j = 0; j < pickups.Length; j++) {
                        var ip = pickups[j];
                        if (ip != null) {
                            ip.ItemData = null;
                            ip.enabled = false;
                        }
                    }

                    var secrets = root.GetComponentsInChildren<InteractiveAddCosmeticItem>(true);
                    for (int j = 0; j < secrets.Length; j++) {
                        var sec = secrets[j];
                        if (sec != null) {
                            sec.Interactable = false;
                            sec.enabled = false;
                        }
                    }

                    var renderers = root.GetComponentsInChildren<Renderer>(true);
                    for (int j = 0; j < renderers.Length; j++) {
                        var r = renderers[j];
                        if (r != null && r.enabled) {
                            if (r.GetComponentInParent<UnitBase>() != null || r.GetComponentInParent<UnitNPC>() != null || r.GetComponentInParent<UnitPlayer>() != null) continue;
                            r.enabled = false;
                        }
                    }

                    var colliders = root.GetComponentsInChildren<Collider>(true);
                    for (int j = 0; j < colliders.Length; j++) {
                        var c = colliders[j];
                        if (c != null && c.enabled) {
                            if (c.GetComponentInParent<UnitBase>() != null || c.GetComponentInParent<UnitNPC>() != null || c.GetComponentInParent<UnitPlayer>() != null) continue;
                            c.enabled = false;
                        }
                    }

                    var audioSources = root.GetComponentsInChildren<AudioSource>(true);
                    for (int j = 0; j < audioSources.Length; j++) {
                        if (audioSources[j] != null) {
                            audioSources[j].Stop();
                            audioSources[j].enabled = false;
                        }
                    }
                }
            } catch (Exception ex) {
                MapEditorPlugin.Logger.LogWarning($"[MapEditor] SuppressHostGameplayScene note: {ex.Message}");
            }
        }

        private static void DismissLoadingScreen()
        {
            try {
                if (HUD.Instance != null) {
                    HUD.Instance.ShowLoadingScreen(false, true);
                    if (HUD.Instance.LoadingScreenPanel != null) {
                        HUD.Instance.LoadingScreenPanel.SetActive(false);
                    }
                    if (HUD.Instance.LoadingScreen != null) {
                        HUD.Instance.LoadingScreen.gameObject.SetActive(false);
                    }
                    if (HUD.Instance.SplashScreenPanel != null) {
                        HUD.Instance.SplashScreenPanel.SetActive(false);
                    }
                }
            } catch { }

            try {
                var panels = UnityEngine.Object.FindObjectsOfType<LoadingScreenPanel>();
                if (panels != null) {
                    for (int i = 0; i < panels.Length; i++) {
                        if (panels[i] != null) {
                            if (panels[i].GuideCanvasGroup != null) {
                                panels[i].GuideCanvasGroup.alpha = 0f;
                            }
                            if (panels[i].gameObject != null) {
                                panels[i].gameObject.SetActive(false);
                            }
                        }
                    }
                }
            } catch { }
        }

        private static void MaintainBundleSceneIsolation()
        {
            if (string.IsNullOrEmpty(_activeBundleScenePath)) return;
            try {
                DismissLoadingScreen();
                var customScene = UnityEngine.SceneManagement.SceneManager.GetSceneByPath(_activeBundleScenePath);
                if (!customScene.IsValid() || !customScene.isLoaded) return;
                if (UnityEngine.SceneManagement.SceneManager.GetActiveScene() != customScene) {
                    UnityEngine.SceneManagement.SceneManager.SetActiveScene(customScene);
                }
                bool canUnload = Time.realtimeSinceStartup >= _bundleHostUnloadAfterTime;
                UnloadOtherHostScenes(customScene, false, canUnload);
            } catch { }
        }

        private static void CheckPendingBundleActivation()
        {
            if (string.IsNullOrEmpty(_pendingBundleActivatePath)) {
                return;
            }

            try {
                var customScene = UnityEngine.SceneManagement.SceneManager.GetSceneByPath(_pendingBundleActivatePath);
                if (!customScene.IsValid() || !customScene.isLoaded) {
                    return;
                }

                _activeBundleScenePath = _pendingBundleActivatePath;
                _pendingBundleActivatePath = null;
                _bundleHostUnloadAfterTime = Time.realtimeSinceStartup;
                UnityEngine.SceneManagement.SceneManager.SetActiveScene(customScene);

                ZombiesController.CacheHostShopAssets();
                UnloadOtherHostScenes(customScene, true, true);

                RegisterBundleSceneAnchors(customScene);
                MapEditorPlugin.Logger.LogInfo("[MapEditor] Activation step: RegisterBundleSceneAnchors complete.");
                DisableConflictingModsForCustomMap();
                ConfigurePlayerForCustomScene();
                MapEditorPlugin.Logger.LogInfo("[MapEditor] Activation step: ConfigurePlayerForCustomScene complete.");
                HideBaseObjectives();
                MapEditorPlugin.Logger.LogInfo("[MapEditor] Activation step: HideBaseObjectives complete.");
                DismissLoadingScreen();
                _teleportEnforceFrames = 60;
                MovePlayerToSpawn();
                MapEditorPlugin.Logger.LogInfo("[MapEditor] Activation step: MovePlayerToSpawn complete.");
                ZombiesController.ActivateNativeWaves();
                _playMode = true;
                SetVisible(false);
                SetGameControl(true);
                _status = $"Native Unity scene '{_mapName}' active!";
                MapEditorPlugin.Logger.LogInfo($"[MapEditor] {_status}");
            } catch (Exception ex) {
                _pendingBundleActivatePath = null;
                MapEditorPlugin.Logger.LogError($"[MapEditor] Bundle scene activation error: {ex}");
            }
        }

        private static int ParseSpawnerZone(string name)
        {
            const string prefix = "Sker_EnemySpawner_";
            if (name != null && name.StartsWith(prefix, StringComparison.OrdinalIgnoreCase)) {
                string rest = name.Substring(prefix.Length);
                int idx;
                if (int.TryParse(rest, out idx) && idx >= 1) {
                    if (idx >= 17) return 8;
                    return (idx - 1) / 2;
                }
            }
            return 0;
        }

        private static void RegisterBundleSceneAnchors(Scene customScene)
        {
            ZombiesController.Initialize(_mapName);
            _bundleSpawnPosition = new Vector3(0f, 1.4f, -7f);

            var roots = customScene.GetRootGameObjects();
            for (int i = 0; i < roots.Length; i++) {
                var transforms = roots[i].GetComponentsInChildren<Transform>(true);
                for (int j = 0; j < transforms.Length; j++) {
                    var t = transforms[j];
                    if (t == null) continue;
                    var go = t.gameObject;
                    var n = go.name;
                    string parentName = t.parent != null ? t.parent.name : string.Empty;

                    if (n.EndsWith("_Glow", StringComparison.OrdinalIgnoreCase) ||
                        n.EndsWith("_AlertGlow", StringComparison.OrdinalIgnoreCase) ||
                        n.EndsWith("_FissureVoid", StringComparison.OrdinalIgnoreCase) ||
                        n.IndexOf("_Crack", StringComparison.OrdinalIgnoreCase) >= 0 ||
                        n.IndexOf("_Rubble", StringComparison.OrdinalIgnoreCase) >= 0) {
                        continue;
                    }

                    bool isSpawnerParent = parentName == "Spawners" || parentName == "Catacombs_Spawners";
                    bool isDoorParent = parentName == "BuyableDoors" || parentName == "Catacombs_Doors";
                    bool isInteractiveParent = parentName == "Interactives" || parentName == "Catacombs_Interactives";

                    if (isSpawnerParent && n.Equals("Sker_PlayerSpawn", StringComparison.OrdinalIgnoreCase)) {
                        _bundleSpawnPosition = t.position;
                        _bundleSpawnRotation = t.rotation;
                    } else if (isSpawnerParent && n.StartsWith("Sker_EnemySpawner_", StringComparison.OrdinalIgnoreCase)) {
                        ZombiesController.RegisterSpawner(go, ParseSpawnerZone(n));
                    } else if (isDoorParent && n.StartsWith("Sker_Door", StringComparison.OrdinalIgnoreCase)) {
                        ZombiesController.RegisterInteractive(go, "Door", ParseMarkerLabel(n, "Catacomb Gate"), ParseMarkerCost(n, 750), n);
                    } else if (isInteractiveParent && n.StartsWith("Sker_WallBuy", StringComparison.OrdinalIgnoreCase)) {
                        ZombiesController.RegisterInteractive(go, "WeaponBuy", ParseMarkerLabel(n, "Weapon"), ParseMarkerCost(n, 1000), ParseMarkerLabel(n, n));
                    } else if (isInteractiveParent && n.StartsWith("Sker_Perk", StringComparison.OrdinalIgnoreCase)) {
                        ZombiesController.RegisterInteractive(go, "PerkStation", ParseMarkerLabel(n, "Elixir"), ParseMarkerCost(n, 2000), n);
                    } else if (isInteractiveParent && n.StartsWith("Sker_LifeToken", StringComparison.OrdinalIgnoreCase)) {
                        ZombiesController.RegisterInteractive(go, "LifeToken", "Life Token Dispenser", ParseMarkerCost(n, 1500), n);
                    } else if (isInteractiveParent && n.StartsWith("Sker_AmmoCrate", StringComparison.OrdinalIgnoreCase)) {
                        ZombiesController.RegisterInteractive(go, "AmmoCrate", "Ammunition Crate", ParseMarkerCost(n, 750), n);
                    } else if (isInteractiveParent && (n.StartsWith("Sker_WeaponCache", StringComparison.OrdinalIgnoreCase) ||
                               n.StartsWith("Sker_MysteryBox", StringComparison.OrdinalIgnoreCase))) {
                        ZombiesController.RegisterInteractive(go, "WeaponCache", "Lucky's Weapon Cache", ParseMarkerCost(n, 950), n);
                    } else if (isInteractiveParent && n.StartsWith("Sker_PowerSwitch", StringComparison.OrdinalIgnoreCase)) {
                        ZombiesController.RegisterInteractive(go, "PowerSwitch", "Master Generator", 0, n);
                    } else if (isInteractiveParent && n.StartsWith("Sker_SuperCharger", StringComparison.OrdinalIgnoreCase)) {
                        ZombiesController.RegisterInteractive(go, "Supercharger", "The Laughing Policeman's Super Charger", ParseMarkerCost(n, 2500), n);
                    } else if (isInteractiveParent && n.StartsWith("Sker_Difficulty", StringComparison.OrdinalIgnoreCase)) {
                        ZombiesController.RegisterInteractive(go, "Difficulty", "Ritual Difficulty Altar", 0, n);
                    } else if (isInteractiveParent && n.StartsWith("Sker_EE_", StringComparison.OrdinalIgnoreCase)) {
                        // Doll #4 was authored inside a brick column at (-42,-44); relocate it into open air above the sanctum walkway.
                        if (string.Equals(n, "Sker_EE_Skull_4", StringComparison.OrdinalIgnoreCase)) {
                            go.transform.position += new Vector3(6.5f, 0f, 0.5f);
                        }
                        ZombiesController.RegisterInteractive(go, "EasterEgg", n, 0, n);
                    }
                }
            }
        }

        private static int ParseMarkerCost(string markerName, int fallback)
        {
            if (string.IsNullOrEmpty(markerName)) return fallback;
            var parts = markerName.Split('_');
            int val;
            if (parts.Length > 0 && int.TryParse(parts[parts.Length - 1], out val)) return val;
            return fallback;
        }

        private static string ParseMarkerLabel(string markerName, string fallback)
        {
            if (string.IsNullOrEmpty(markerName)) return fallback;
            var parts = markerName.Split('_');
            if (parts.Length >= 3) return parts[2];
            return fallback;
        }

        public static void LaunchBlankWorkspaceFromMenu(SceneId hostScene)
        {
            try {
                DisableConflictingModsForCustomMap();
                _visible = false;
                _gameplayControlActive = true;
                _hostReadySettleTimer = 0f;
                _pendingBlankOnLoad = true;
                _pendingHostScene = hostScene;
                _status = $"Loading host level {hostScene} into Blank Workspace ({ZombiesController.GetSelectedDifficultyLabel()}). Please wait...";
                MapEditorPlugin.Logger.LogInfo($"[MapEditor] Loading host {hostScene} ({ZombiesController.GetSelectedDifficultyLabel()}) via native SceneManager.LoadSceneById...");
                WalesInteractive.Game.SceneManager.LoadSceneById(
                    hostScene,
                    SceneLoadTypes.Default,
                    GameModes.Horde,
                    (GameModeDifficultyModes)Mathf.Clamp(ZombiesController.SelectedDifficultyModeValue, 1, 5),
                    0,
                    SceneLoadFlags.None,
                    SceneLoadDisplayError.None
                );
            } catch (Exception ex) {
                _pendingBlankOnLoad = false;
                _status = $"Failed to launch scene: {ex.Message}";
                MapEditorPlugin.Logger.LogError($"[MapEditor] Launch failed: {ex}");
            }
        }

        public static void LaunchMapFromMenu(string mapPath, SceneId hostScene)
        {
            _pendingCustomDisplayName = null;
            _pendingMapToLoadOnLoad = CustomMapPackageManager.ResolveBundlePath(mapPath);
            LaunchBlankWorkspaceFromMenu(hostScene);
        }

        public static void LaunchCustomBundleFromMenu(string mapPath, string displayName, SceneId hostScene)
        {
            _pendingCustomDisplayName = displayName;
            _pendingMapToLoadOnLoad = CustomMapPackageManager.ResolveBundlePath(mapPath);
            LaunchBlankWorkspaceFromMenu(hostScene);
        }

        private static void MaintainSafetyLimits()
        {
            if (_bundleSceneMode || _blankWorkspaceActive) {
                UnitPlayer player;
                if (IsPlayerReady(out player) && player != null) {
                    if (_bundleSceneMode) {
                        if (_teleportEnforceFrames > 0) {
                            _teleportEnforceFrames--;
                            if (Vector3.Distance(player.transform.position, _bundleSpawnPosition) > 15f || player.transform.position.y < -10f) {
                                MovePlayerToSpawn();
                            }
                        } else if (player.transform.position.y < -20f) {
                            MapEditorPlugin.Logger.LogInfo("[MapEditor] Void safety triggered: Restoring player to bundle spawn.");
                            MovePlayerToSpawn();
                        }
                    } else {
                        if (_teleportEnforceFrames > 0) {
                            _teleportEnforceFrames--;
                            if (Mathf.Abs(player.transform.position.y - _origin.y) > 20f) {
                                MovePlayerToSpawn();
                            }
                        } else if (player.transform.position.y < (_origin.y - 25f)) {
                            MapEditorPlugin.Logger.LogInfo("[MapEditor] Void safety triggered: Restoring player to workspace spawn.");
                            MovePlayerToSpawn();
                        }
                    }
                }
            }
        }

        private static bool CanEdit()
        {
            if (IsInFrontend()) {
                _status = "In Main Menu. Click 'Launch Blank Workspace' to enter the building arena.";
                return false;
            }
            if (_playMode) {
                _status = "Press F4 to leave play mode before editing.";
                return false;
            }
            return true;
        }

        private static void CleanupAllResources()
        {
            foreach (var pair in Objects) {
                if (pair.Value != null) {
                    UnityEngine.Object.Destroy(pair.Value);
                }
            }
            Objects.Clear();
            Pieces.Clear();
            UndoStack.Clear();
            RedoStack.Clear();

            for (var i = 0; i < TrackedMaterials.Count; i++) {
                if (TrackedMaterials[i] != null) {
                    UnityEngine.Object.Destroy(TrackedMaterials[i]);
                }
            }
            TrackedMaterials.Clear();
            ClearImportCache();
            _hdrpTemplateMaterial = null;
        }

        private static void ClearImportCache()
        {
            foreach (var pair in ImportCache) {
                ObjImporter.Destroy(pair.Value);
            }
            ImportCache.Clear();
        }

        private static void EnsureGuiHost()
        {
            if (_guiHost != null) {
                return;
            }

            try {
                _guiHost = new GameObject("SkerRitualMapEditor_NativeGuiHost");
                UnityEngine.Object.DontDestroyOnLoad(_guiHost);
                _guiHost.AddComponent<OnScreenDebugGUI>();
            } catch (Exception exception) {
                MapEditorPlugin.Logger.LogError($"Map editor GUI host failed: {exception}");
                _guiHost = null;
            }
        }

        internal static bool IsGuiHost(OnScreenDebugGUI instance)
        {
            return instance != null && _guiHost != null && instance.gameObject == _guiHost;
        }

        private static void EnsureRoot(bool resetOrigin = false)
        {
            if (_root != null && !resetOrigin) {
                return;
            }

            if (_root != null) {
                UnityEngine.Object.Destroy(_root);
            }

            _root = new GameObject("SkerRuntimeCustomMapRoot");
            if (!_blankWorkspaceActive && resetOrigin) {
                _origin = GetPlayerPosition();
            }
            _root.transform.position = _origin;
        }

        private static Vector3 GetPlayerPosition()
        {
            try {
                UnitPlayer player;
                if (IsPlayerReady(out player) && player != null) {
                    return player.transform.position;
                }
            } catch { }

            return Vector3.zero;
        }

        private static Camera GetActiveCamera()
        {
            try {
                if (ActiveCamera.Instance != null && ActiveCamera.Camera != null) {
                    return ActiveCamera.Camera;
                }
            } catch { }

            return Camera.main;
        }

        private static Vector3 GetPlacementPoint()
        {
            var camera = GetActiveCamera();
            if (camera == null) {
                return Snap(GetPlayerPosition() + Vector3.forward * 4f);
            }

            RaycastHit hit;
            if (Physics.Raycast(camera.transform.position, camera.transform.forward, out hit, 150f)) {
                return Snap(hit.point + hit.normal * 0.25f);
            }
            return Snap(camera.transform.position + camera.transform.forward * 6f);
        }

        private static Vector3 Snap(Vector3 value)
        {
            if (_grid <= 0.001f) {
                return value;
            }
            return new Vector3(
                Mathf.Round(value.x / _grid) * _grid,
                Mathf.Round(value.y / _grid) * _grid,
                Mathf.Round(value.z / _grid) * _grid);
        }

        private static void AddPiece(string kind)
        {
            if (!CanEdit() || Pieces.Count >= MaxPieces) {
                if (Pieces.Count >= MaxPieces) {
                    _status = $"Piece limit reached ({MaxPieces}).";
                }
                return;
            }

            RecordUndo();
            EnsureRoot();
            var worldPosition = GetPlacementPoint();
            var data = NewPiece(kind, worldPosition - _origin);
            Pieces.Add(data);
            CreateObject(data);
            Select(data.Id);
            _status = $"Placed {data.Name} at crosshair. Press E/Tab to edit.";
        }

        private static void StartPrefabScan()
        {
            if (_prefabScanActive) {
                return;
            }
            try {
                Prefabs.Clear();
                PrefabsByKey.Clear();
                PrefabKeys.Clear();
                _prefabScanCandidates = Resources.FindObjectsOfTypeAll<GameObject>();
                _prefabScanIndex = 0;
                _prefabScanActive = true;
                _status = $"Scanning {_prefabScanCandidates.Length} loaded Sker assets for safe visual prefabs...";
                MapEditorPlugin.Logger.LogInfo($"[MapEditor] Prefab scan started ({_prefabScanCandidates.Length} candidates).");
            } catch (Exception exception) {
                _status = $"Prefab scan failed: {exception.Message}";
                MapEditorPlugin.Logger.LogError($"Prefab scan failed: {exception}");
            }
        }

        private static void ProcessPrefabScan()
        {
            if (!_prefabScanActive || _prefabScanCandidates == null) {
                return;
            }

            var stopwatch = Stopwatch.StartNew();
            for (; _prefabScanIndex < _prefabScanCandidates.Length; _prefabScanIndex++) {
                if (stopwatch.ElapsedMilliseconds > 3) {
                    break;
                }

                try {
                    var candidate = _prefabScanCandidates[_prefabScanIndex];
                    if (candidate == null || candidate.scene.IsValid() || candidate.transform.parent != null ||
                        candidate.name.StartsWith("MapEditor_", StringComparison.OrdinalIgnoreCase) ||
                        candidate.name.StartsWith("SkerRitual", StringComparison.OrdinalIgnoreCase)) {
                        continue;
                    }

                    var filters = candidate.GetComponentsInChildren<MeshFilter>(true);
                    if (filters == null || filters.Length == 0 || filters.Length > 200) {
                        continue;
                    }

                    var firstFilter = filters[0];
                    var meshName = firstFilter != null && firstFilter.sharedMesh != null ? firstFilter.sharedMesh.name : "mesh";
                    var key = $"{candidate.name}|{meshName}|{filters.Length}";
                    if (!PrefabKeys.Add(key)) {
                        continue;
                    }

                    var descriptor = new PrefabDescriptor {
                        Key = key,
                        Name = candidate.name,
                        Source = candidate,
                        MeshCount = filters.Length
                    };
                    Prefabs.Add(descriptor);
                    PrefabsByKey[key] = descriptor;
                } catch { }
            }

            if (_prefabScanIndex < _prefabScanCandidates.Length) {
                return;
            }

            _prefabScanActive = false;
            _prefabScanCandidates = null;
            Prefabs.Sort((left, right) => string.Compare(left.Name, right.Name, StringComparison.OrdinalIgnoreCase));
            ResolveLoadedPrefabs();
            _status = $"Sker prefab scan complete: {Prefabs.Count} visual prefabs ready.";
            MapEditorPlugin.Logger.LogInfo($"[MapEditor] {_status}");
        }

        private static void PlacePrefab(PrefabDescriptor descriptor)
        {
            if (descriptor == null || !CanEdit() || Pieces.Count >= MaxPieces) {
                return;
            }
            if (descriptor.Source == null) {
                _status = "That prefab belonged to an unloaded host asset. Scan Sker Visual Prefabs again.";
                return;
            }
            RecordUndo();
            EnsureRoot();
            var localPosition = GetPlacementPoint() - _origin;
            var data = NewPiece("Cube", localPosition);
            data.Kind = "Prefab";
            data.Name = descriptor.Name;
            data.AssetKey = descriptor.Key;
            data.Sx = 1f; data.Sy = 1f; data.Sz = 1f;
            Pieces.Add(data);
            CreateObject(data);
            Select(data.Id);
            _status = $"Placed visual prefab {descriptor.Name} ({descriptor.MeshCount} meshes).";
        }

        private static void ResolveLoadedPrefabs()
        {
            for (var index = 0; index < Pieces.Count; index++) {
                var data = Pieces[index];
                if (data.Kind != "Prefab" || !PrefabsByKey.ContainsKey(data.AssetKey ?? string.Empty)) {
                    continue;
                }
                GameObject oldObject;
                if (Objects.TryGetValue(data.Id, out oldObject) && oldObject != null) {
                    UnityEngine.Object.Destroy(oldObject);
                }
                CreateObject(data);
            }
        }

        private static MapPieceData NewPiece(string kind, Vector3 localPosition)
        {
            var count = 1;
            for (var index = 0; index < Pieces.Count; index++) {
                if (string.Equals(Pieces[index].Kind, kind, StringComparison.OrdinalIgnoreCase)) {
                    count++;
                }
            }

            var data = new MapPieceData {
                Id = Guid.NewGuid().ToString("N"),
                Name = $"{kind} {count}",
                Kind = kind,
                Px = localPosition.x,
                Py = localPosition.y,
                Pz = localPosition.z
            };

            switch (kind) {
                case "Floor": data.Sx = 8f; data.Sy = 0.5f; data.Sz = 8f; break;
                case "Wall": data.Sx = 8f; data.Sy = 4f; data.Sz = 0.5f; break;
                case "Cube": data.Sx = 2f; data.Sy = 2f; data.Sz = 2f; break;
                case "Ramp": data.Sx = 6f; data.Sy = 0.5f; data.Sz = 8f; data.Rx = 20f; break;
                case "Cylinder": data.Sx = 2f; data.Sy = 2f; data.Sz = 2f; break;
                case "Sphere": data.Sx = 2f; data.Sy = 2f; data.Sz = 2f; break;
                case "Light": data.Sx = 0.5f; data.Sy = 0.5f; data.Sz = 0.5f; data.R = 1f; data.G = 0.85f; data.B = 0.55f; break;
                case "PlayerSpawn": data.Sx = 0.85f; data.Sy = 0.2f; data.Sz = 0.85f; data.R = 0.2f; data.G = 1f; data.B = 0.4f; break;
                case "EnemyMarker": data.Sx = 0.65f; data.Sy = 1.9f; data.Sz = 0.65f; data.R = 1f; data.G = 0.25f; data.B = 0.25f; break;
            }
            return data;
        }

        private static void CreateObject(MapPieceData data)
        {
            if (_root == null || data == null) {
                return;
            }

            GameObject gameObject;
            if (data.Kind == "Obj") {
                gameObject = CreateObjImport(data);
            } else if (data.Kind == "Prefab") {
                PrefabDescriptor descriptor;
                gameObject = PrefabsByKey.TryGetValue(data.AssetKey ?? string.Empty, out descriptor) && descriptor.Source != null
                    ? CreateVisualPrefab(descriptor, data)
                    : CreateMissingPrefabPlaceholder(data);
            } else {
                gameObject = CreatePrimitiveObject(data);
            }

            gameObject.name = $"MapEditor_{data.Id}_{data.Name}";
            gameObject.transform.SetParent(_root.transform, false);
            ApplyDataToObject(data, gameObject);

            if (data.Kind == "Light") {
                var light = gameObject.GetComponent<Light>();
                if (light == null) {
                    light = gameObject.AddComponent<Light>();
                }
                light.type = LightType.Point;
                light.range = 22f;
                light.intensity = 60000f;
                light.color = new Color(data.R, data.G, data.B, 1f);
                light.shadows = LightShadows.Soft;
            }

            if (data.Kind == "Door" || data.Kind == "WeaponBuy" || data.Kind == "Perk" || 
                data.Kind == "PerkStation" || data.Kind == "WeaponCache" || data.Kind == "MysteryBox" ||
                data.Kind == "LifeToken" || data.Kind == "AmmoCrate" || data.Kind == "Supercharger" || 
                data.Kind == "PowerSwitch") {
                int cost = 0;
                if (!string.IsNullOrEmpty(data.AssetKey)) {
                    var match = System.Text.RegularExpressions.Regex.Match(data.AssetKey, @"(\d+)");
                    if (match.Success) int.TryParse(match.Groups[1].Value, out cost);
                }
                ZombiesController.RegisterInteractive(gameObject, data.Kind, data.Name, cost, data.AssetKey);
            } else if (data.Kind == "EnemyMarker" || data.Kind == "EnemySpawner") {
                ZombiesController.RegisterSpawner(gameObject.transform.position);
            }

            Objects[data.Id] = gameObject;
        }

        private static GameObject CreateObjImport(MapPieceData data)
        {
            string file, scaleText;
            bool zUp;
            ObjImporter.ParseKey(data.AssetKey, out file, out scaleText, out zUp);
            var safeName = Path.GetFileName(file ?? string.Empty);
            var path = Path.Combine(ObjImporter.ImportDirectory(MapDirectory), safeName);
            var cacheKey = data.AssetKey ?? string.Empty;

            List<ImportedPart> parts;
            if (!ImportCache.TryGetValue(cacheKey, out parts)) {
                string error;
                var sw = Stopwatch.StartNew();
                parts = ObjImporter.Load(path, scaleText, zUp, out error);
                if (error != null || parts.Count == 0) {
                    _status = error ?? "OBJ import produced no geometry.";
                    MapEditorPlugin.Logger.LogWarning($"[MapEditor] {_status} ({safeName})");
                    return CreateMissingPrefabPlaceholder(data);
                }
                ImportCache[cacheKey] = parts;
                MapEditorPlugin.Logger.LogInfo($"[MapEditor] Imported {safeName}: {parts.Count} part(s) in {sw.ElapsedMilliseconds} ms (scale '{scaleText}', {(zUp ? "Z-up" : "Y-up")}).");
            }

            var root = new GameObject("ObjImport_" + safeName);
            root.layer = 0;
            for (var i = 0; i < parts.Count; i++) {
                var part = parts[i];
                if (part.Mesh == null) continue;
                var child = new GameObject(part.Name);
                child.layer = 0;
                child.transform.SetParent(root.transform, false);
                child.AddComponent<MeshFilter>().sharedMesh = part.Mesh;
                var renderer = child.AddComponent<MeshRenderer>();
                var mat = CreateOpaqueHdrpMaterial(part.Color);
                if (part.Texture != null) {
                    mat.mainTexture = part.Texture;
                    if (mat.HasProperty("_BaseColorMap")) mat.SetTexture("_BaseColorMap", part.Texture);
                    if (mat.HasProperty("_MainTex")) mat.SetTexture("_MainTex", part.Texture);
                    if (mat.HasProperty("_BaseColor")) mat.SetColor("_BaseColor", Color.white);
                    if (mat.HasProperty("_Color")) mat.SetColor("_Color", Color.white);
                    if (mat.HasProperty("_Metallic")) mat.SetFloat("_Metallic", 0.05f);
                    if (mat.HasProperty("_Smoothness")) mat.SetFloat("_Smoothness", 0.25f);
                }
                renderer.material = mat;
                renderer.renderingLayerMask = 255;
                renderer.shadowCastingMode = ShadowCastingMode.On;
                renderer.receiveShadows = true;
                child.AddComponent<MeshCollider>().sharedMesh = part.Mesh;
            }
            return root;
        }

        private static GameObject CreatePrimitiveObject(MapPieceData data)
        {
            PrimitiveType primitive;
            switch (data.Kind) {
                case "Cylinder": primitive = PrimitiveType.Cylinder; break;
                case "Sphere":
                case "Light":
                case "PlayerSpawn": primitive = PrimitiveType.Sphere; break;
                case "EnemyMarker":
                case "EnemySpawner": primitive = PrimitiveType.Capsule; break;
                default: primitive = PrimitiveType.Cube; break;
            }

            var gameObject = GameObject.CreatePrimitive(primitive);
            gameObject.layer = 0;

            if (IsMarker(data.Kind)) {
                var col = gameObject.GetComponent<Collider>();
                if (col != null) {
                    UnityEngine.Object.Destroy(col);
                }
            }

            var renderer = gameObject.GetComponent<MeshRenderer>();
            if (renderer != null) {
                var mat = CreateOpaqueHdrpMaterial(new Color(data.R, data.G, data.B, data.A));
                renderer.material = mat;
                renderer.renderingLayerMask = 255;
                renderer.shadowCastingMode = ShadowCastingMode.On;
                renderer.receiveShadows = true;
            }

            return gameObject;
        }

        private static GameObject CreateMissingPrefabPlaceholder(MapPieceData data)
        {
            var gameObject = GameObject.CreatePrimitive(PrimitiveType.Cube);
            gameObject.layer = 0;

            var renderer = gameObject.GetComponent<MeshRenderer>();
            if (renderer != null) {
                renderer.material = CreateOpaqueHdrpMaterial(new Color(1f, 0.15f, 0.15f, 1f));
                renderer.renderingLayerMask = 255;
            }
            data.R = 1f; data.G = 0.15f; data.B = 0.15f;
            return gameObject;
        }

        private static Material GetHdrpTemplateMaterial()
        {
            if (_hdrpTemplateMaterial != null) {
                return _hdrpTemplateMaterial;
            }

            try {
                var renderers = UnityEngine.Object.FindObjectsOfType<MeshRenderer>();
                for (var i = 0; i < renderers.Length; i++) {
                    var r = renderers[i];
                    if (r == null || r.sharedMaterial == null || r.sharedMaterial.shader == null) continue;
                    var sName = r.sharedMaterial.shader.name;
                    if (sName.IndexOf("Lit", StringComparison.OrdinalIgnoreCase) >= 0 ||
                        sName.IndexOf("HDRP", StringComparison.OrdinalIgnoreCase) >= 0 ||
                        sName.IndexOf("Wales", StringComparison.OrdinalIgnoreCase) >= 0) {
                        _hdrpTemplateMaterial = new Material(r.sharedMaterial);
                        _hdrpTemplateMaterial.name = "MapEditor_TemplateHdrp";
                        CleanMaterialTextures(_hdrpTemplateMaterial);
                        MapEditorPlugin.Logger.LogInfo($"[MapEditor] Acquired HDRP template material from scene renderer ({sName}).");
                        return _hdrpTemplateMaterial;
                    }
                }
            } catch (Exception ex) {
                MapEditorPlugin.Logger.LogWarning($"[MapEditor] Scene material probe note: {ex.Message}");
            }

            try {
                var mats = Resources.FindObjectsOfTypeAll<Material>();
                for (var i = 0; i < mats.Length; i++) {
                    var m = mats[i];
                    if (m == null || m.shader == null) continue;
                    var sName = m.shader.name;
                    if (sName.IndexOf("Lit", StringComparison.OrdinalIgnoreCase) >= 0 ||
                        sName.IndexOf("HDRP", StringComparison.OrdinalIgnoreCase) >= 0) {
                        _hdrpTemplateMaterial = new Material(m);
                        _hdrpTemplateMaterial.name = "MapEditor_TemplateHdrp";
                        CleanMaterialTextures(_hdrpTemplateMaterial);
                        MapEditorPlugin.Logger.LogInfo($"[MapEditor] Acquired HDRP template material from Resources ({sName}).");
                        return _hdrpTemplateMaterial;
                    }
                }
            } catch (Exception ex) {
                MapEditorPlugin.Logger.LogWarning($"[MapEditor] Resource material probe note: {ex.Message}");
            }

            var shader = Shader.Find("HDRP/Lit") ??
                         Shader.Find("Universal Render Pipeline/Lit") ??
                         Shader.Find("Standard") ??
                         Shader.Find("Sprites/Default");
            if (shader != null) {
                _hdrpTemplateMaterial = new Material(shader);
                _hdrpTemplateMaterial.name = "MapEditor_TemplateHdrp";
                CleanMaterialTextures(_hdrpTemplateMaterial);
                MapEditorPlugin.Logger.LogInfo($"[MapEditor] Created fallback template material from Shader.Find({shader.name}).");
                return _hdrpTemplateMaterial;
            }

            return null;
        }

        private static void CleanMaterialTextures(Material mat)
        {
            if (mat == null) return;
            if (mat.HasProperty("_BaseColorMap")) mat.SetTexture("_BaseColorMap", null);
            if (mat.HasProperty("_MainTex")) mat.SetTexture("_MainTex", null);
            if (mat.HasProperty("_NormalMap")) mat.SetTexture("_NormalMap", null);
            if (mat.HasProperty("_MaskMap")) mat.SetTexture("_MaskMap", null);
            if (mat.HasProperty("_EmissiveColorMap")) mat.SetTexture("_EmissiveColorMap", null);
            if (mat.HasProperty("_Metallic")) mat.SetFloat("_Metallic", 0.0f);
            if (mat.HasProperty("_Smoothness")) mat.SetFloat("_Smoothness", 0.2f);
        }

        private static Material CreateOpaqueHdrpMaterial(Color color)
        {
            Material material;
            var template = GetHdrpTemplateMaterial();
            if (template != null) {
                material = new Material(template);
            } else {
                var shader = Shader.Find("HDRP/Lit") ?? Shader.Find("Standard");
                material = shader != null ? new Material(shader) : new Material(Shader.Find("Sprites/Default"));
            }

            material.name = $"MapEditor_Mat_{TrackedMaterials.Count}";
            material.color = color;
            if (material.HasProperty("_BaseColor")) {
                material.SetColor("_BaseColor", color);
            }
            if (material.HasProperty("_Color")) {
                material.SetColor("_Color", color);
            }
            if (material.HasProperty("_EmissiveColor")) {
                material.SetColor("_EmissiveColor", color * BaseGlowNits);
            }

            TrackedMaterials.Add(material);
            return material;
        }

        private static GameObject CreateVisualPrefab(PrefabDescriptor descriptor, MapPieceData data)
        {
            var gameObject = new GameObject($"VisualPrefab_{descriptor.Name}");
            gameObject.layer = 0;
            var nodeCount = 0;
            CopyVisualHierarchy(descriptor.Source.transform, gameObject.transform, true, ref nodeCount);
            AddVisualBoundsCollider(gameObject);
            return gameObject;
        }

        private static void CopyVisualHierarchy(Transform source, Transform target, bool rootNode, ref int nodeCount)
        {
            nodeCount++;
            if (nodeCount > 1000) {
                return;
            }
            if (!rootNode) {
                target.localPosition = source.localPosition;
                target.localRotation = source.localRotation;
                target.localScale = source.localScale;
            }

            var sourceFilter = source.GetComponent<MeshFilter>();
            var sourceRenderer = source.GetComponent<MeshRenderer>();
            if (sourceFilter != null && sourceFilter.sharedMesh != null && sourceRenderer != null) {
                var targetFilter = target.gameObject.AddComponent<MeshFilter>();
                targetFilter.sharedMesh = sourceFilter.sharedMesh;
                var targetRenderer = target.gameObject.AddComponent<MeshRenderer>();
                targetRenderer.sharedMaterials = sourceRenderer.sharedMaterials;
                targetRenderer.shadowCastingMode = sourceRenderer.shadowCastingMode;
                targetRenderer.receiveShadows = sourceRenderer.receiveShadows;
                targetRenderer.renderingLayerMask = 255;
                target.gameObject.layer = 0;
            }

            for (var index = 0; index < source.childCount; index++) {
                var sourceChild = source.GetChild(index);
                var targetChild = new GameObject(sourceChild.name);
                targetChild.transform.SetParent(target, false);
                CopyVisualHierarchy(sourceChild, targetChild.transform, false, ref nodeCount);
            }
        }

        private static void AddVisualBoundsCollider(GameObject rootObject)
        {
            var filters = rootObject.GetComponentsInChildren<MeshFilter>(true);
            if (filters == null || filters.Length == 0) {
                var boxFallback = rootObject.AddComponent<BoxCollider>();
                boxFallback.size = Vector3.one;
                return;
            }

            Bounds localBounds = new Bounds();
            bool initialized = false;

            for (var i = 0; i < filters.Length; i++) {
                var filter = filters[i];
                if (filter == null || filter.sharedMesh == null) continue;

                var mesh = filter.sharedMesh;
                var childTransform = filter.transform;
                var meshBounds = mesh.bounds;

                Vector3 min = meshBounds.min;
                Vector3 max = meshBounds.max;
                Vector3[] corners = {
                    new Vector3(min.x, min.y, min.z),
                    new Vector3(max.x, min.y, min.z),
                    new Vector3(min.x, max.y, min.z),
                    new Vector3(max.x, max.y, min.z),
                    new Vector3(min.x, min.y, max.z),
                    new Vector3(max.x, min.y, max.z),
                    new Vector3(min.x, max.y, max.z),
                    new Vector3(max.x, max.y, max.z)
                };

                for (var c = 0; c < corners.Length; c++) {
                    Vector3 worldCorner = childTransform.TransformPoint(corners[c]);
                    Vector3 rootLocalCorner = rootObject.transform.InverseTransformPoint(worldCorner);

                    if (!initialized) {
                        localBounds = new Bounds(rootLocalCorner, Vector3.zero);
                        initialized = true;
                    } else {
                        localBounds.Encapsulate(rootLocalCorner);
                    }
                }
            }

            var collider = rootObject.AddComponent<BoxCollider>();
            if (initialized && localBounds.size.sqrMagnitude > 0.0001f) {
                collider.center = localBounds.center;
                collider.size = new Vector3(
                    Mathf.Max(0.2f, localBounds.size.x),
                    Mathf.Max(0.2f, localBounds.size.y),
                    Mathf.Max(0.2f, localBounds.size.z)
                );
            } else {
                collider.center = Vector3.zero;
                collider.size = Vector3.one;
            }
        }

        private static void ApplyDataToObject(MapPieceData data, GameObject gameObject)
        {
            gameObject.transform.localPosition = new Vector3(data.Px, data.Py, data.Pz);
            gameObject.transform.localEulerAngles = new Vector3(data.Rx, data.Ry, data.Rz);
            gameObject.transform.localScale = new Vector3(Mathf.Max(0.05f, data.Sx), Mathf.Max(0.05f, data.Sy), Mathf.Max(0.05f, data.Sz));

            var renderer = gameObject.GetComponent<MeshRenderer>();
            if (renderer != null && data.Kind != "Prefab") {
                var color = new Color(data.R, data.G, data.B, data.A);
                var material = renderer.material;
                if (material != null) {
                    material.color = color;
                    if (material.HasProperty("_BaseColor")) {
                        material.SetColor("_BaseColor", color);
                    }
                    if (material.HasProperty("_EmissiveColor")) {
                        material.SetColor("_EmissiveColor", color * BaseGlowNits);
                    }
                }
                renderer.enabled = !_playMode || !IsMarker(data.Kind);
            }

            var light = gameObject.GetComponent<Light>();
            if (light != null) {
                light.color = new Color(data.R, data.G, data.B, 1f);
            }
        }

        private static bool IsMarker(string kind)
        {
            return kind == "PlayerSpawn" || kind == "EnemyMarker" || kind == "EnemySpawner" || kind == "Light";
        }

        private static MapPieceData SelectedData
        {
            get {
                if (string.IsNullOrWhiteSpace(_selectedId)) {
                    return null;
                }
                for (var index = 0; index < Pieces.Count; index++) {
                    if (Pieces[index].Id == _selectedId) {
                        return Pieces[index];
                    }
                }
                return null;
            }
        }

        private static void Select(string id)
        {
            _selectedId = id;
            var data = SelectedData;
            if (data == null) {
                return;
            }
            _px = F(data.Px); _py = F(data.Py); _pz = F(data.Pz);
            _rx = F(data.Rx); _ry = F(data.Ry); _rz = F(data.Rz);
            _sx = F(data.Sx); _sy = F(data.Sy); _sz = F(data.Sz);
            _r = F(data.R); _g = F(data.G); _b = F(data.B);
        }

        private static void SelectAtCrosshair()
        {
            var camera = GetActiveCamera();
            if (camera == null) {
                _status = "No active camera is available for selection.";
                return;
            }

            RaycastHit hit;
            if (!Physics.Raycast(camera.transform.position, camera.transform.forward, out hit, 150f) || hit.collider == null) {
                _status = "No map piece under the crosshair.";
                return;
            }

            foreach (var pair in Objects) {
                var gameObject = pair.Value;
                if (gameObject != null &&
                    (hit.collider.gameObject == gameObject || hit.collider.transform.IsChildOf(gameObject.transform))) {
                    Select(pair.Key);
                    _status = $"Selected {SelectedData?.Name ?? "map piece"}. Opening Edit Menu...";
                    // Hand control to Edit Menu so user can immediately adjust properties
                    SetVisible(true);
                    SetGameControl(false);
                    return;
                }
            }
            _status = "The object under the crosshair is part of the host level, not this custom map.";
        }

        private static string F(float value) => value.ToString("0.###", CultureInfo.InvariantCulture);

        private static bool TryFloat(string text, out float value)
        {
            return float.TryParse(text, NumberStyles.Float, CultureInfo.InvariantCulture, out value);
        }

        private static void ApplySelectedFields()
        {
            var data = SelectedData;
            if (data == null || !CanEdit()) {
                return;
            }
            float px, py, pz, rx, ry, rz, sx, sy, sz, r, g, b;
            if (!TryFloat(_px, out px) || !TryFloat(_py, out py) || !TryFloat(_pz, out pz) ||
                !TryFloat(_rx, out rx) || !TryFloat(_ry, out ry) || !TryFloat(_rz, out rz) ||
                !TryFloat(_sx, out sx) || !TryFloat(_sy, out sy) || !TryFloat(_sz, out sz) ||
                !TryFloat(_r, out r) || !TryFloat(_g, out g) || !TryFloat(_b, out b)) {
                _status = "Transform values must be valid numbers.";
                return;
            }

            RecordUndo();
            data.Px = Snap(new Vector3(px, py, pz)).x;
            data.Py = Snap(new Vector3(px, py, pz)).y;
            data.Pz = Snap(new Vector3(px, py, pz)).z;
            data.Rx = rx; data.Ry = ry; data.Rz = rz;
            data.Sx = Mathf.Clamp(sx, 0.05f, 500f); data.Sy = Mathf.Clamp(sy, 0.05f, 500f); data.Sz = Mathf.Clamp(sz, 0.05f, 500f);
            data.R = Mathf.Clamp01(r); data.G = Mathf.Clamp01(g); data.B = Mathf.Clamp01(b);
            GameObject gameObject;
            if (Objects.TryGetValue(data.Id, out gameObject) && gameObject != null) {
                ApplyDataToObject(data, gameObject);
            }
            Select(data.Id);
            _status = $"Applied transform to {data.Name}.";
        }

        private static void NudgeSelected(Vector3 amount)
        {
            var data = SelectedData;
            if (data == null || !CanEdit()) {
                return;
            }
            RecordUndo();
            data.Px += amount.x; data.Py += amount.y; data.Pz += amount.z;
            GameObject gameObject;
            if (Objects.TryGetValue(data.Id, out gameObject) && gameObject != null) {
                ApplyDataToObject(data, gameObject);
            }
            Select(data.Id);
        }

        private static void DeleteSelected()
        {
            var data = SelectedData;
            if (data == null || !CanEdit()) {
                return;
            }
            RecordUndo();
            GameObject gameObject;
            if (Objects.TryGetValue(data.Id, out gameObject) && gameObject != null) {
                var renderer = gameObject.GetComponent<MeshRenderer>();
                if (renderer != null && renderer.material != null) {
                    TrackedMaterials.Remove(renderer.material);
                    UnityEngine.Object.Destroy(renderer.material);
                }
                UnityEngine.Object.Destroy(gameObject);
            }
            Objects.Remove(data.Id);
            Pieces.Remove(data);
            _selectedId = null;
            _status = $"Deleted {data.Name}.";
        }

        private static void DuplicateSelected()
        {
            var source = SelectedData;
            if (source == null || !CanEdit() || Pieces.Count >= MaxPieces) {
                return;
            }
            RecordUndo();
            var copy = Clone(source);
            copy.Id = Guid.NewGuid().ToString("N");
            copy.Name = source.Name + " Copy";
            copy.Px += _grid;
            copy.Pz += _grid;
            Pieces.Add(copy);
            CreateObject(copy);
            Select(copy.Id);
            _status = $"Duplicated {source.Name}.";
        }

        private static MapPieceData Clone(MapPieceData source)
        {
            return JsonSerializer.Deserialize<MapPieceData>(JsonSerializer.Serialize(source, JsonOptions), JsonOptions);
        }

        private static void SetPlayMode(bool enabled)
        {
            if (enabled && !_bundleSceneMode && (_root == null || Pieces.Count == 0)) {
                _status = "Create or load a map before entering play mode.";
                return;
            }
            _playMode = enabled;
            foreach (var data in Pieces) {
                GameObject gameObject;
                if (Objects.TryGetValue(data.Id, out gameObject) && gameObject != null) {
                    var renderer = gameObject.GetComponent<MeshRenderer>();
                    if (renderer != null && IsMarker(data.Kind)) {
                        renderer.enabled = !enabled;
                    }
                }
            }

            if (enabled) {
                MovePlayerToSpawn();
                SetVisible(false);
                SetGameControl(true);
                if (_bundleSceneMode) {
                    HideBaseObjectives();
                    RegisterBundleSceneAnchors(UnityEngine.SceneManagement.SceneManager.GetActiveScene());
                } else {
                    IsolateCustomMap(true);
                    ZombiesController.Initialize(_mapName);
                }
                _status = "Play mode active. Press F4 to return to editing.";
            } else {
                SetVisible(true);
                SetGameControl(true);
                ZombiesController.ResetGame();
                _status = "Build mode active.";
            }
            MapEditorPlugin.Logger.LogInfo($"[MapEditor] {_status}");
        }

        private static void MovePlayerToSpawn()
        {
            try {
                if (_bundleSceneMode) {
                    TeleportPlayer(_bundleSpawnPosition);
                    return;
                }
                MapPieceData spawn = null;
                for (var index = 0; index < Pieces.Count; index++) {
                    if (Pieces[index].Kind == "PlayerSpawn") {
                        spawn = Pieces[index];
                        break;
                    }
                }
                if (spawn != null) {
                    TeleportPlayer(_origin + new Vector3(spawn.Px, spawn.Py + 1.2f, spawn.Pz));
                } else {
                    TeleportPlayer(_origin + new Vector3(0f, 1.5f, -30f));
                }
            } catch (Exception exception) {
                MapEditorPlugin.Logger.LogWarning($"Player spawn move skipped: {exception.Message}");
            }
        }

        private static void NewMap()
        {
            if (!CanEdit()) {
                return;
            }
            ClearRuntime();
            EnsureRoot(true);
            _mapName = "NewMap";
            _status = "New empty map created at the player's position.";
        }

        public static void CreateBlankWorkspace()
        {
            _returnPosition = GetPlayerPosition();
            ClearRuntime();

            // Anchored directly at world ground level (no offset, no native map underneath)
            _origin = Vector3.zero;
            _blankWorkspaceActive = true;
            EnsureRoot(false);
            _mapName = "BlankWorkspace";

            // Dedicated Workspace Lighting (Balanced Sun + Fill + Accent), Safety Foundation & HDRP Volume
            CreateWorkspaceLighting();
            CreateWorkspaceFoundation();
            CreateWorkspaceVolume();

            // Large 80x80 Platform Floor & Boundary Enclosure
            AddWorkspacePiece("Floor", "Workspace Floor", new Vector3(0f, 0f, 0f), Vector3.zero, new Vector3(80f, 0.5f, 80f), new Color(0.35f, 0.40f, 0.48f, 1f));
            AddWorkspacePiece("Wall", "North Boundary", new Vector3(0f, 5f, 40f), Vector3.zero, new Vector3(80f, 10f, 0.5f), new Color(0.20f, 0.24f, 0.28f, 1f));
            AddWorkspacePiece("Wall", "South Boundary", new Vector3(0f, 5f, -40f), Vector3.zero, new Vector3(80f, 10f, 0.5f), new Color(0.20f, 0.24f, 0.28f, 1f));
            AddWorkspacePiece("Wall", "East Boundary", new Vector3(40f, 5f, 0f), new Vector3(0f, 90f, 0f), new Vector3(80f, 10f, 0.5f), new Color(0.20f, 0.24f, 0.28f, 1f));
            AddWorkspacePiece("Wall", "West Boundary", new Vector3(-40f, 5f, 0f), new Vector3(0f, 90f, 0f), new Vector3(80f, 10f, 0.5f), new Color(0.20f, 0.24f, 0.28f, 1f));
            AddWorkspacePiece("PlayerSpawn", "Workspace Spawn", new Vector3(0f, 0.5f, -30f), Vector3.zero, new Vector3(0.85f, 0.2f, 0.85f), new Color(0.2f, 1f, 0.4f, 1f));

            // Stop enemy wave spawning and suspend existing NPCs
            PauseWavesAndEnemies();
            IsolateCustomMap(true);

            // Teleport player directly onto the blank workspace platform
            _teleportEnforceFrames = 60;
            TeleportPlayer(_origin + new Vector3(0f, 1.5f, -30f));

            _status = "Blank Workspace active! 1,000m high in the sky. Enemy waves suspended. Aim and press 1-9 to build!";
            MapEditorPlugin.Logger.LogInfo($"[MapEditor] {_status}");
        }

        private static void CreateWorkspaceLighting()
        {
            if (_workspaceLighting != null) {
                UnityEngine.Object.Destroy(_workspaceLighting);
            }

            _workspaceLighting = new GameObject("SkerRuntimeWorkspaceLighting");
            _workspaceLighting.transform.position = _origin;

            // Primary Sun (Directional Light - clean illumination)
            var sunObj = new GameObject("Workspace_Sun");
            sunObj.transform.SetParent(_workspaceLighting.transform, false);
            sunObj.transform.localPosition = new Vector3(0f, 40f, 0f);
            sunObj.transform.localRotation = Quaternion.Euler(50f, -30f, 0f);
            var sun = sunObj.AddComponent<Light>();
            sun.type = LightType.Directional;
            sun.intensity = _sunlightIntensity;
            sun.color = new Color(1f, 0.97f, 0.94f);
            sun.shadows = LightShadows.Soft;

            // Opposing Fill Sun (Directional Light - ensures shadows and unlit sides are clearly textured)
            var fillObj = new GameObject("Workspace_FillLight");
            fillObj.transform.SetParent(_workspaceLighting.transform, false);
            fillObj.transform.localPosition = new Vector3(0f, 40f, 0f);
            fillObj.transform.localRotation = Quaternion.Euler(60f, 150f, 0f);
            var fill = fillObj.AddComponent<Light>();
            fill.type = LightType.Directional;
            fill.intensity = 2500f;
            fill.color = new Color(0.72f, 0.78f, 0.88f);
            fill.shadows = LightShadows.None;
        }

        private static void DestroyWorkspaceLighting()
        {
            if (_workspaceLighting != null) {
                UnityEngine.Object.Destroy(_workspaceLighting);
                _workspaceLighting = null;
            }
        }

        private static void CreateWorkspaceFoundation()
        {
            if (_workspaceFoundation != null) {
                UnityEngine.Object.Destroy(_workspaceFoundation);
            }

            _workspaceFoundation = GameObject.CreatePrimitive(PrimitiveType.Cube);
            _workspaceFoundation.name = "SkerRuntimeWorkspaceFoundation";
            _workspaceFoundation.transform.position = _origin + new Vector3(0f, -20.0f, 0f);
            _workspaceFoundation.transform.localScale = new Vector3(250f, 1.0f, 250f);
            _workspaceFoundation.layer = 0;

            var renderer = _workspaceFoundation.GetComponent<MeshRenderer>();
            if (renderer != null) {
                renderer.material = CreateOpaqueHdrpMaterial(new Color(0.08f, 0.08f, 0.10f, 1f));
                renderer.renderingLayerMask = 255;
                renderer.shadowCastingMode = ShadowCastingMode.Off;
                renderer.receiveShadows = false;
            }
        }

        private static void DestroyWorkspaceFoundation()
        {
            if (_workspaceFoundation != null) {
                UnityEngine.Object.Destroy(_workspaceFoundation);
                _workspaceFoundation = null;
            }
        }

        private static void CreateWorkspaceVolume()
        {
            if (_workspaceVolumeObj != null) {
                UnityEngine.Object.Destroy(_workspaceVolumeObj);
            }

            try {
                _oldFogState = RenderSettings.fog;
                RenderSettings.fog = false;
            } catch { }

            _workspaceVolumeObj = new GameObject("SkerRuntimeWorkspaceVolume");
            _workspaceVolumeObj.transform.position = _origin;
            var volume = _workspaceVolumeObj.AddComponent<Volume>();
            volume.isGlobal = true;
            volume.priority = 1000f;

            var profile = ScriptableObject.CreateInstance<VolumeProfile>();
            profile.name = "Workspace_HDRP_Profile";
            volume.profile = profile;

            try {
                _activeExposureComponent = profile.Add<Exposure>(true);
                if (_activeExposureComponent != null) {
                    _activeExposureComponent.mode.Override(ExposureMode.Fixed);
                    _activeExposureComponent.fixedExposure.Override(_exposureValue);
                    MapEditorPlugin.Logger.LogInfo($"[MapEditor] HDRP Fixed Exposure locked at {_exposureValue:0.0} EV.");
                }
            } catch (Exception ex) {
                MapEditorPlugin.Logger.LogWarning($"[MapEditor] Exposure setup note: {ex.Message}");
            }

            try {
                var fog = profile.Add<Fog>(true);
                if (fog != null) {
                    fog.active = false;
                    MapEditorPlugin.Logger.LogInfo("[MapEditor] HDRP Fog explicitly deactivated.");
                }
            } catch (Exception ex) {
                MapEditorPlugin.Logger.LogWarning($"[MapEditor] Fog setup note: {ex.Message}");
            }

            try {
                var localFogs = UnityEngine.Object.FindObjectsOfType<LocalVolumetricFog>();
                if (localFogs != null) {
                    for (int i = 0; i < localFogs.Length; i++) {
                        if (localFogs[i] != null) localFogs[i].enabled = false;
                    }
                }
            } catch { }

            try {
                var visualEnv = profile.Add<VisualEnvironment>(true);
                if (visualEnv != null) {
                    visualEnv.skyType.Override(0);
                }
            } catch { }
        }

        private static void DestroyWorkspaceVolume()
        {
            _activeExposureComponent = null;
            try {
                RenderSettings.fog = _oldFogState;
            } catch { }

            if (_workspaceVolumeObj != null) {
                UnityEngine.Object.Destroy(_workspaceVolumeObj);
                _workspaceVolumeObj = null;
            }
        }

        private static void AdjustExposure(float delta)
        {
            _exposureValue = Mathf.Clamp(_exposureValue + delta, 4f, 16f);
            if (_activeExposureComponent != null) {
                _activeExposureComponent.fixedExposure.Override(_exposureValue);
            }
            _status = $"Camera exposure locked to EV {_exposureValue:0.0}";
        }

        private static void AdjustSunlight(float delta)
        {
            _sunlightIntensity = Mathf.Clamp(_sunlightIntensity + delta, 100f, 60000f);
            if (_workspaceLighting != null) {
                var sunTransform = _workspaceLighting.transform.Find("Workspace_Sun");
                if (sunTransform != null) {
                    var sun = sunTransform.GetComponent<Light>();
                    if (sun != null) sun.intensity = _sunlightIntensity;
                }
            }
            _status = $"Sunlight intensity set to {_sunlightIntensity:0.0}";
        }

        private static void AddWorkspacePiece(string kind, string name, Vector3 position, Vector3 rotation, Vector3 scale, Color color)
        {
            var data = NewPiece(kind, position);
            data.Name = name;
            data.Rx = rotation.x; data.Ry = rotation.y; data.Rz = rotation.z;
            data.Sx = scale.x; data.Sy = scale.y; data.Sz = scale.z;
            data.R = color.r; data.G = color.g; data.B = color.b; data.A = color.a;
            Pieces.Add(data);
            CreateObject(data);
        }

        private static void ExitBlankWorkspace()
        {
            if (!_blankWorkspaceActive) {
                _status = "No blank workspace is active.";
                return;
            }

            DestroyWorkspaceLighting();
            DestroyWorkspaceFoundation();
            DestroyWorkspaceVolume();
            IsolateCustomMap(false);
            ClearRuntime();
            _blankWorkspaceActive = false;
            _teleportEnforceFrames = 0;
            TeleportPlayer(_returnPosition + Vector3.up * 0.5f);
            ResumeWavesAndEnemies();
            _status = "Returned to the host level. Restored wave spawning.";
            MapEditorPlugin.Logger.LogInfo($"[MapEditor] {_status}");
        }

        private static void TeleportPlayer(Vector3 targetPosition)
        {
            try {
                UnitPlayer player;
                if (!IsPlayerReady(out player) || player == null) {
                    MapEditorPlugin.Logger.LogWarning("[MapEditor] Teleport failed: Player not found or inactive.");
                    return;
                }

                Quaternion targetRotation = _bundleSceneMode ? _bundleSpawnRotation : Quaternion.Euler(0f, 180f, 0f);
                var locomotion = player.GetComponent<UltimateCharacterLocomotion>();
                if (locomotion != null) {
                    locomotion.SetPositionAndRotation(targetPosition, targetRotation);
                }

                player.SetPositionAndRotation(targetPosition, targetRotation, false);
                player.transform.position = targetPosition;

                var rb = player.GetComponent<Rigidbody>();
                if (rb != null) {
                    rb.position = targetPosition;
                    rb.velocity = Vector3.zero;
                }

                MapEditorPlugin.Logger.LogInfo($"[MapEditor] Teleported player successfully to {targetPosition}");
            } catch (Exception ex) {
                MapEditorPlugin.Logger.LogError($"[MapEditor] Teleport error: {ex}");
            }
        }

        private static readonly List<GameObject> _suppressedHostRoots = new List<GameObject>();

        public static void IsolateCustomMap(bool isolate)
        {
            if (_bundleSceneMode) {
                HideBaseObjectives();
                return;
            }
            if (isolate) {
                try {
                    var activeScene = UnityEngine.SceneManagement.SceneManager.GetActiveScene();
                    var roots = activeScene.GetRootGameObjects();
                    _suppressedHostRoots.Clear();

                    for (int i = 0; i < roots.Length; i++) {
                        var root = roots[i];
                        if (root == null) continue;
                        var name = root.name;

                        // Never disable our custom map objects, lighting, volume, GUI host, or player
                        if (root == _root || root == _workspaceLighting || root == _workspaceVolumeObj || root == _workspaceFoundation || root == _guiHost) continue;
                        if (name.IndexOf("MapEditor", StringComparison.OrdinalIgnoreCase) >= 0 ||
                            name.IndexOf("Workspace", StringComparison.OrdinalIgnoreCase) >= 0 ||
                            name.IndexOf("Zombies", StringComparison.OrdinalIgnoreCase) >= 0 ||
                            name.IndexOf("ObjImport", StringComparison.OrdinalIgnoreCase) >= 0) continue;

                        // Check if this root contains the player, cameras, or UI canvases
                        if (root.GetComponentInChildren<UnitPlayer>() != null) continue;
                        if (root.GetComponentInChildren<Camera>() != null) continue;
                        if (root.GetComponentInChildren<Canvas>() != null) continue;

                        // Cache native zombie template for custom spawning before destroying
                        var npc = root.GetComponentInChildren<UnitNPC>();
                        if (npc != null && ZombiesController.ZombieTemplate == null) {
                            TryCacheWalkingZombie(npc, false);
                        }

                        // Destroy the host level root completely so it does not exist under or around the map!
                        UnityEngine.Object.Destroy(root);
                    }
                    if (_suppressedHostRoots.Count > 0) {
                        MapEditorPlugin.Logger.LogInfo($"[MapEditor] Isolated custom map: suppressed {_suppressedHostRoots.Count} host scene root GameObjects.");
                    }
                } catch (Exception ex) {
                    MapEditorPlugin.Logger.LogWarning($"[MapEditor] IsolateCustomMap note: {ex.Message}");
                }

                HideBaseObjectives();
            } else {
                for (int i = 0; i < _suppressedHostRoots.Count; i++) {
                    if (_suppressedHostRoots[i] != null) {
                        _suppressedHostRoots[i].SetActive(true);
                    }
                }
                _suppressedHostRoots.Clear();
            }
        }

        public static void HideBaseObjectives()
        {
            DisableConflictingModsForCustomMap();
            try {
                var objPanels = UnityEngine.Object.FindObjectsOfType<ObjectivePanelHUD>();
                for (int i = 0; i < objPanels.Length; i++) {
                    if (objPanels[i] != null && objPanels[i].gameObject != null && objPanels[i].gameObject.activeSelf) {
                        objPanels[i].gameObject.SetActive(false);
                    }
                }

                var areaPanels = Resources.FindObjectsOfTypeAll<AreaPanelHUD>();
                for (int i = 0; i < areaPanels.Length; i++) {
                    if (areaPanels[i] != null && areaPanels[i].gameObject != null && areaPanels[i].gameObject.scene.IsValid() && areaPanels[i].gameObject.activeSelf) {
                        areaPanels[i].gameObject.SetActive(false);
                    }
                }

                var areaTriggers = Resources.FindObjectsOfTypeAll<AreaTrigger>();
                for (int i = 0; i < areaTriggers.Length; i++) {
                    if (areaTriggers[i] != null && areaTriggers[i].gameObject != null && areaTriggers[i].gameObject.scene.IsValid() && areaTriggers[i].gameObject.activeSelf) {
                        areaTriggers[i].enabled = false;
                        areaTriggers[i].gameObject.SetActive(false);
                    }
                }

                var wpPanels = Resources.FindObjectsOfTypeAll<WaypointsPanel>();
                for (int i = 0; i < wpPanels.Length; i++) {
                    var wp = wpPanels[i];
                    if (wp != null && wp.gameObject != null && wp.gameObject.scene.IsValid()) {
                        wp.m_ShowWaypoints = false;
                        if (wp.m_CanvasGroup != null) wp.m_CanvasGroup.alpha = 0f;
                        if (wp.gameObject.activeSelf) wp.gameObject.SetActive(false);
                    }
                }

                var wpElements = Resources.FindObjectsOfTypeAll<WaypointElement>();
                for (int i = 0; i < wpElements.Length; i++) {
                    if (wpElements[i] != null && wpElements[i].gameObject != null && wpElements[i].gameObject.scene.IsValid() && wpElements[i].gameObject.activeSelf) {
                        wpElements[i].gameObject.SetActive(false);
                    }
                }

                var markers = Resources.FindObjectsOfTypeAll<ObjectiveMarker>();
                for (int i = 0; i < markers.Length; i++) {
                    if (markers[i] != null && markers[i].gameObject != null && markers[i].gameObject.scene.IsValid() && markers[i].gameObject.activeSelf) {
                        markers[i].gameObject.SetActive(false);
                    }
                }

                var markerTransforms = Resources.FindObjectsOfTypeAll<ObjectiveMarkerTransform>();
                for (int i = 0; i < markerTransforms.Length; i++) {
                    if (markerTransforms[i] != null && markerTransforms[i].gameObject != null && markerTransforms[i].gameObject.scene.IsValid() && markerTransforms[i].gameObject.activeSelf) {
                        markerTransforms[i].gameObject.SetActive(false);
                    }
                }

                var waypoints = Resources.FindObjectsOfTypeAll<ObjectiveWaypointElement>();
                for (int i = 0; i < waypoints.Length; i++) {
                    if (waypoints[i] != null && waypoints[i].gameObject != null && waypoints[i].gameObject.scene.IsValid() && waypoints[i].gameObject.activeSelf) {
                        waypoints[i].gameObject.SetActive(false);
                    }
                }

                var goms = UnityEngine.Object.FindObjectsOfType<GlobalObjectiveManager>();
                for (int i = 0; i < goms.Length; i++) {
                    if (goms[i] != null && goms[i].enabled) goms[i].enabled = false;
                }

                var gmoms = UnityEngine.Object.FindObjectsOfType<GameModeObjectiveManager>();
                for (int i = 0; i < gmoms.Length; i++) {
                    if (gmoms[i] != null && gmoms[i].enabled) gmoms[i].enabled = false;
                }

                var homs = UnityEngine.Object.FindObjectsOfType<HordeModeObjectiveManager>();
                for (int i = 0; i < homs.Length; i++) {
                    if (homs[i] != null && homs[i].enabled) homs[i].enabled = false;
                }

                var hgms = UnityEngine.Object.FindObjectsOfType<HordeGameModeManager>();
                for (int i = 0; i < hgms.Length; i++) {
                    if (hgms[i] != null) {
                        hgms[i].StartMainObjective = false;
                        hgms[i].CanStartTrials = false;
                    }
                }

                if (_bundleSceneMode && !string.IsNullOrEmpty(_activeBundleScenePath)) {
                    var dmgReceivers = UnityEngine.Object.FindObjectsOfType<DamageReceiver>();
                    for (int i = 0; i < dmgReceivers.Length; i++) {
                        var dr = dmgReceivers[i];
                        if (dr == null || dr.gameObject == null) continue;
                        if (dr.gameObject.scene.path == _activeBundleScenePath) continue;
                        if (dr.GetComponentInParent<UnitNPC>() != null || dr.GetComponentInParent<UnitPlayer>() != null) continue;
                        dr.ReceiveDamage = false;
                        dr.Active = false;
                        dr.enabled = false;
                    }

                    var pickups = Resources.FindObjectsOfTypeAll<InteractivePickup>();
                    for (int i = 0; i < pickups.Length; i++) {
                        var ip = pickups[i];
                        if (ip == null || ip.gameObject == null || !ip.gameObject.scene.IsValid()) continue;
                        if (ip.gameObject.scene.path == _activeBundleScenePath) continue;
                        ip.ItemData = null;
                        ip.enabled = false;
                    }

                    var secrets = UnityEngine.Object.FindObjectsOfType<InteractiveAddCosmeticItem>();
                    for (int i = 0; i < secrets.Length; i++) {
                        var sec = secrets[i];
                        if (sec == null || sec.gameObject == null) continue;
                        if (sec.gameObject.scene.path == _activeBundleScenePath) continue;
                        sec.Interactable = false;
                        sec.enabled = false;
                    }
                }
            } catch { }
        }

        private static void PauseWavesAndEnemies()
        {
            try {
                var waves = GlobalWaveManager.Instance;
                if (waves != null) {
                    if (!_wavePausedByEditor) {
                        _oldCanStartWaves = waves.CanStartWaves;
                        _oldSpawnStandardEnemies = waves.SpawnStandardEnemies;
                        _oldSpawnEliteEnemies = waves.SpawnEliteEnemies;
                        _wavePausedByEditor = true;
                    }
                    waves.PauseSpawn(true);
                    waves.CanStartWaves = false;
                    waves.SpawnStandardEnemies = false;
                    waves.SpawnEliteEnemies = false;
                    MapEditorPlugin.Logger.LogInfo("[MapEditor] Enemy wave spawning paused via GlobalWaveManager.PauseSpawn(true).");
                }
            } catch (Exception ex) {
                MapEditorPlugin.Logger.LogWarning($"[MapEditor] Wave pause skipped: {ex.Message}");
            }

            // Suspend existing enemies so they do not wander into the blank area or make noise
            try {
                SuspendedNpcs.Clear();
                var npcs = UnityEngine.Object.FindObjectsOfType<UnitNPC>();
                for (var i = 0; i < npcs.Length; i++) {
                    if (npcs[i] == null || npcs[i].gameObject == null) continue;
                    if (IsForbiddenHazardOrStationaryNpc(npcs[i])) {
                        DeactivateForbiddenNpc(npcs[i]);
                        continue;
                    }
                    if (npcs[i].gameObject.activeInHierarchy) {
                        npcs[i].gameObject.SetActive(false);
                        SuspendedNpcs.Add(npcs[i].gameObject);
                    }
                }
                if (SuspendedNpcs.Count > 0) {
                    MapEditorPlugin.Logger.LogInfo($"[MapEditor] Suspended {SuspendedNpcs.Count} existing host NPCs.");
                }
            } catch (Exception ex) {
                MapEditorPlugin.Logger.LogWarning($"[MapEditor] NPC suspend skipped: {ex.Message}");
            }
        }

        private static void ResumeWavesAndEnemies()
        {
            if (_wavePausedByEditor) {
                try {
                    var waves = GlobalWaveManager.Instance;
                    if (waves != null) {
                        waves.PauseSpawn(false);
                        waves.CanStartWaves = _oldCanStartWaves;
                        waves.SpawnStandardEnemies = _oldSpawnStandardEnemies;
                        waves.SpawnEliteEnemies = _oldSpawnEliteEnemies;
                        MapEditorPlugin.Logger.LogInfo("[MapEditor] Enemy waves resumed cleanly via GlobalWaveManager.PauseSpawn(false).");
                    }
                } catch (Exception ex) {
                    MapEditorPlugin.Logger.LogWarning($"[MapEditor] Wave restore skipped: {ex.Message}");
                }
                _wavePausedByEditor = false;
            }

            // Reactivate suspended NPCs
            try {
                for (var i = 0; i < SuspendedNpcs.Count; i++) {
                    if (SuspendedNpcs[i] != null) {
                        SuspendedNpcs[i].SetActive(true);
                    }
                }
                SuspendedNpcs.Clear();
            } catch { }
        }

        internal static List<GameObject> ConsumeSuspendedNpcs()
        {
            var copy = new List<GameObject>(SuspendedNpcs);
            SuspendedNpcs.Clear();
            return copy;
        }

        private static void ClearMapPieces()
        {
            foreach (var pair in Objects) {
                if (pair.Value != null) {
                    UnityEngine.Object.Destroy(pair.Value);
                }
            }
            Objects.Clear();
            Pieces.Clear();
            UndoStack.Clear();
            RedoStack.Clear();
            ClearImportCache();
            _selectedId = null;
        }

        private static void ClearRuntime()
        {
            _bundleSceneMode = false;
            _pendingBundleActivatePath = null;
            _activeBundleScenePath = null;
            if (_root != null) {
                UnityEngine.Object.Destroy(_root);
            }
            _root = null;
            CleanupAllResources();
            _selectedId = null;
            _playMode = false;
            ZombiesController.ResetGame();
        }

        private static string SafeMapName(string value)
        {
            var name = string.IsNullOrWhiteSpace(value) ? "NewMap" : value.Trim();
            foreach (var invalid in Path.GetInvalidFileNameChars()) {
                name = name.Replace(invalid, '_');
            }
            return name;
        }

        private static MapDocument CaptureDocument()
        {
            var document = new MapDocument {
                Version = 2,
                Name = SafeMapName(_mapName),
                HostScene = UnityEngine.SceneManagement.SceneManager.GetActiveScene().name,
                OriginX = _origin.x,
                OriginY = _origin.y,
                OriginZ = _origin.z
            };
            for (var index = 0; index < Pieces.Count; index++) {
                document.Pieces.Add(Clone(Pieces[index]));
            }
            return document;
        }

        private static void SaveMap()
        {
            try {
                if (_root == null || Pieces.Count == 0) {
                    _status = "Nothing to save.";
                    return;
                }
                Directory.CreateDirectory(MapDirectory);
                _mapName = SafeMapName(_mapName);
                var path = Path.Combine(MapDirectory, _mapName + ".json");
                File.WriteAllText(path, JsonSerializer.Serialize(CaptureDocument(), JsonOptions));
                _status = $"Saved {_mapName}.json ({Pieces.Count} pieces).";
                MapEditorPlugin.Logger.LogInfo($"[MapEditor] {_status} Path: {path}");
            } catch (Exception exception) {
                _status = $"Save failed: {exception.Message}";
                MapEditorPlugin.Logger.LogError($"Map save failed: {exception}");
            }
        }

        private static void LoadMap(string path)
        {
            if (!CanEdit()) {
                return;
            }
            try {
                var document = JsonSerializer.Deserialize<MapDocument>(File.ReadAllText(path), JsonOptions);
                if (document == null || document.Pieces == null) {
                    _status = "Unsupported or invalid map file.";
                    return;
                }
                if (document.Pieces.Count > MaxPieces) {
                    _status = $"Map exceeds the {MaxPieces} piece safety limit.";
                    return;
                }

                ClearMapPieces();
                _origin = new Vector3(document.OriginX, document.OriginY, document.OriginZ);
                EnsureRoot(true);
                if (_blankWorkspaceActive) {
                    CreateWorkspaceLighting();
                    CreateWorkspaceFoundation();
                    CreateWorkspaceVolume();
                }
                _mapName = SafeMapName(document.Name);
                for (var index = 0; index < document.Pieces.Count; index++) {
                    var data = document.Pieces[index];
                    if (data == null || (data.Kind != "Prefab" && data.Kind != "Obj" && Array.IndexOf(Kinds, data.Kind) < 0)) {
                        continue;
                    }
                    if (string.IsNullOrWhiteSpace(data.Id) || Objects.ContainsKey(data.Id)) {
                        data.Id = Guid.NewGuid().ToString("N");
                    }
                    Sanitize(data);
                    Pieces.Add(data);
                    CreateObject(data);
                }
                MovePlayerToSpawn();
                IsolateCustomMap(true);
                ZombiesController.Initialize(_mapName);
                _status = $"Loaded {_mapName} ({Pieces.Count} pieces).";
                MapEditorPlugin.Logger.LogInfo($"[MapEditor] {_status}");
            } catch (Exception exception) {
                _status = $"Load failed: {exception.Message}";
                MapEditorPlugin.Logger.LogError($"Map load failed: {exception}");
            }
        }

        private static void RecordUndo()
        {
            UndoStack.Push(JsonSerializer.Serialize(CaptureDocument(), JsonOptions));
            while (UndoStack.Count > 50) {
                var keep = UndoStack.ToArray();
                UndoStack.Clear();
                for (var index = Math.Min(49, keep.Length - 1); index >= 0; index--) {
                    UndoStack.Push(keep[index]);
                }
            }
            RedoStack.Clear();
        }

        private static void Sanitize(MapPieceData data)
        {
            data.Name = string.IsNullOrWhiteSpace(data.Name) ? data.Kind : data.Name.Trim();
            if (data.Name.Length > 80) data.Name = data.Name.Substring(0, 80);
            data.Px = Mathf.Clamp(data.Px, -10000f, 10000f);
            data.Py = Mathf.Clamp(data.Py, -10000f, 10000f);
            data.Pz = Mathf.Clamp(data.Pz, -10000f, 10000f);
            data.Rx = Mathf.Repeat(data.Rx, 360f);
            data.Ry = Mathf.Repeat(data.Ry, 360f);
            data.Rz = Mathf.Repeat(data.Rz, 360f);
            data.Sx = Mathf.Clamp(data.Sx, 0.05f, 500f);
            data.Sy = Mathf.Clamp(data.Sy, 0.05f, 500f);
            data.Sz = Mathf.Clamp(data.Sz, 0.05f, 500f);
            data.R = Mathf.Clamp01(data.R);
            data.G = Mathf.Clamp01(data.G);
            data.B = Mathf.Clamp01(data.B);
            data.A = Mathf.Clamp01(data.A);
            if (data.AssetKey == null) data.AssetKey = string.Empty;
            if (data.AssetKey.Length > 240) data.AssetKey = data.AssetKey.Substring(0, 240);
        }

        private static void Undo()
        {
            if (!CanEdit() || UndoStack.Count == 0) {
                return;
            }
            RedoStack.Push(JsonSerializer.Serialize(CaptureDocument(), JsonOptions));
            RestoreSnapshot(UndoStack.Pop());
            _status = "Undo applied.";
        }

        private static void Redo()
        {
            if (!CanEdit() || RedoStack.Count == 0) {
                return;
            }
            UndoStack.Push(JsonSerializer.Serialize(CaptureDocument(), JsonOptions));
            RestoreSnapshot(RedoStack.Pop());
            _status = "Redo applied.";
        }

        private static void RestoreSnapshot(string json)
        {
            var document = JsonSerializer.Deserialize<MapDocument>(json, JsonOptions);
            if (document == null) {
                return;
            }
            if (_root != null) {
                for (var index = _root.transform.childCount - 1; index >= 0; index--) {
                    UnityEngine.Object.Destroy(_root.transform.GetChild(index).gameObject);
                }
            } else {
                EnsureRoot();
            }
            CleanupAllResources();
            _selectedId = null;
            _mapName = document.Name;
            foreach (var data in document.Pieces) {
                Pieces.Add(data);
                CreateObject(data);
            }
        }

        internal static void Draw()
        {
            if (IsInFrontend()) {
                ResetCustomMapOnFrontendReturn();
                NativeMenuIntegration.DrawCommunityBrowserOverlay();
                if (NativeMenuIntegration.CommunityBrowserVisible) {
                    return;
                }
                if (!IsFrontendReadyAndConnected()) {
                    return;
                }
            } else {
                if (ZombiesController.Active) {
                    ZombiesController.DrawHUD();
                }
                return;
            }

            if (!_visible) {
                return;
            }

            var width = Mathf.Min(680f, Screen.width - 24f);
            var height = Mathf.Min(520f, Screen.height - 24f);
            var window = new Rect((Screen.width - width) * 0.5f, (Screen.height - height) * 0.5f, width, height);
            GUI.Box(window, string.Empty);

            var x = window.x + 14f;
            var y = window.y + 10f;
            GUI.Label(new Rect(x, y, 480f, 28f), "Sker Ritual Custom Map Loader (Standalone Play-Only)");
            if (GUI.Button(new Rect(window.xMax - 80f, y, 66f, 26f), "Close")) {
                SetVisible(false);
                return;
            }

            y += 34f;
            DrawFrontendLaunchPanel(window, x, ref y);
        }

        private static void DrawBuildModeHotbar()
        {
            // Bottom Build Mode Hotbar Dock
            var barWidth = Mathf.Min(980f, Screen.width - 40f);
            var barHeight = 48f;
            var barRect = new Rect((Screen.width - barWidth) * 0.5f, Screen.height - barHeight - 12f, barWidth, barHeight);
            GUI.Box(barRect, string.Empty);

            var oldColor = GUI.color;
            var x = barRect.x + 8f;
            var buttonWidth = (barWidth - 110f) / 9f;

            for (var i = 0; i < Kinds.Length; i++) {
                var kind = Kinds[i];
                var keyNum = i + 1;
                if (GUI.Button(new Rect(x, barRect.y + 10f, buttonWidth - 4f, 28f), $"[{keyNum}] {kind}")) {
                    AddPiece(kind);
                }
                x += buttonWidth;
            }

            GUI.color = new Color(0.5f, 1f, 0.6f);
            if (GUI.Button(new Rect(barRect.xMax - 98f, barRect.y + 10f, 90f, 28f), "Menu (Tab)")) {
                SetGameControl(false);
            }
            GUI.color = oldColor;

            // Hover indicator at screen center
            if (!string.IsNullOrEmpty(_hoveredPieceName)) {
                var tipWidth = 320f;
                var tipRect = new Rect((Screen.width - tipWidth) * 0.5f, Screen.height * 0.5f + 25f, tipWidth, 26f);
                GUI.Box(tipRect, string.Empty);
                GUI.color = new Color(1f, 1f, 0.4f);
                GUI.Label(new Rect(tipRect.x + 8f, tipRect.y + 3f, tipWidth - 16f, 20f), $"[E] Select {_hoveredPieceName}");
                GUI.color = oldColor;
            }
        }

        private static void DrawFrontendLaunchPanel(Rect window, float x, ref float y)
        {
            var panelWidth = window.width - 28f;
            var panelHeight = window.height - (y - window.y) - 34f;

            var panelRect = new Rect(x, y, panelWidth, panelHeight);
            GUI.Box(panelRect, string.Empty);

            var c2Y = panelRect.y + 14f;
            GUI.Label(new Rect(panelRect.x + 14f, c2Y, panelWidth - 28f, 24f), "SELECT CUSTOM MAP TO PLAY:");
            c2Y += 28f;

            GUI.Label(new Rect(panelRect.x + 14f, c2Y, 100f, 24f), "Difficulty:");
            if (GUI.Button(new Rect(panelRect.x + 118f, c2Y - 2f, 180f, 28f), ZombiesController.GetSelectedDifficultyLabel())) {
                ZombiesController.CycleSelectedDifficultyMode(false);
            }
            c2Y += 34f;

            CustomMapPackageManager.RefreshInstalledMaps();
            var allMapFiles = new List<string>();
            for (int i = 0; i < CustomMapPackageManager.InstalledMaps.Count; i++) {
                allMapFiles.Add(CustomMapPackageManager.InstalledMaps[i].ExtractedBundlePath);
            }
            var mapFiles = allMapFiles.ToArray();

            if (string.IsNullOrEmpty(_selectedFrontendMapPath) && mapFiles.Length > 0) {
                _selectedFrontendMapPath = ResolvePrimaryBundlePath() ?? mapFiles[0];
            }

            var listHeight = panelRect.height - 175f;
            var listRect = new Rect(panelRect.x + 12f, c2Y, panelWidth - 24f, listHeight);
            var contentHeight = Mathf.Max(listRect.height, mapFiles.Length * 36f + 4f);
            _frontendMapScroll = GUI.BeginScrollView(listRect, _frontendMapScroll, new Rect(0f, 0f, listRect.width - 18f, contentHeight));
            var itemY = 2f;

            for (int i = 0; i < mapFiles.Length; i++) {
                var filePath = mapFiles[i];
                var fileName = Path.GetFileNameWithoutExtension(filePath);
                var isSelected = string.Equals(_selectedFrontendMapPath, filePath, StringComparison.OrdinalIgnoreCase);

                var itemColor = GUI.color;
                if (isSelected) {
                    GUI.color = new Color(0.35f, 1f, 0.85f, 1f);
                }

                if (GUI.Button(new Rect(2f, itemY, listRect.width - 24f, 32f), $"★ {fileName} [Custom Map]")) {
                    _selectedFrontendMapPath = filePath;
                }

                GUI.color = itemColor;
                itemY += 36f;
            }
            GUI.EndScrollView();

            c2Y = listRect.yMax + 10f;
            var selName = !string.IsNullOrEmpty(_selectedFrontendMapPath) ? Path.GetFileNameWithoutExtension(_selectedFrontendMapPath) : "(None)";
            GUI.Label(new Rect(panelRect.x + 14f, c2Y, panelWidth - 28f, 22f), $"Ready to play: {selName}");
            c2Y += 24f;

            var oldCol = GUI.color;
            GUI.color = new Color(0.2f, 1f, 0.5f);
            var launchText = !string.IsNullOrEmpty(_selectedFrontendMapPath)
                ? $"▶ LAUNCH MAP: {selName}"
                : "NO BUNDLE FOUND";

            if (GUI.Button(new Rect(panelRect.x + 14f, c2Y, panelWidth - 28f, 40f), launchText)) {
                if (!string.IsNullOrEmpty(_selectedFrontendMapPath) && File.Exists(_selectedFrontendMapPath)) {
                    LaunchMapFromMenu(_selectedFrontendMapPath, _pendingHostScene);
                }
            }
            GUI.color = oldCol;

            y += panelHeight + 8f;
            GUI.Label(new Rect(x, y, window.width - 28f, 24f), _status);
        }

        private static void DrawPalette(Rect rect)
        {
            GUI.Box(rect, string.Empty);
            GUI.Label(new Rect(rect.x + 10f, rect.y + 8f, rect.width - 20f, 24f), "Palette - place at crosshair");
            var y = rect.y + 38f;
            for (var index = 0; index < Kinds.Length; index++) {
                var kind = Kinds[index];
                var column = index % 2;
                var row = index / 2;
                var buttonWidth = (rect.width - 26f) * 0.5f;
                var buttonX = rect.x + 10f + column * (buttonWidth + 6f);
                var buttonY = y + row * 32f;
                if (GUI.Button(new Rect(buttonX, buttonY, buttonWidth, 28f), $"[{index + 1}] {kind}")) {
                    AddPiece(kind);
                }
            }
            y += 5f * 32f + 6f;
            if (GUI.Button(new Rect(rect.x + 10f, y, rect.width - 20f, 28f), _prefabScanActive ? "Scanning Sker prefabs..." : "Scan Sker Visual Prefabs")) {
                StartPrefabScan();
            }
            y += 34f;
            _prefabSearch = GUI.TextField(new Rect(rect.x + 10f, y, rect.width - 20f, 25f), _prefabSearch ?? string.Empty, 60);
            y += 30f;
            GUI.Label(new Rect(rect.x + 10f, y, rect.width - 20f, 22f), $"Visual prefabs: {Prefabs.Count}");
            y += 24f;

            var listRect = new Rect(rect.x + 8f, y, rect.width - 16f, rect.yMax - y - 8f);
            var visibleCount = 0;
            for (var index = 0; index < Prefabs.Count; index++) {
                if (string.IsNullOrWhiteSpace(_prefabSearch) || Prefabs[index].Name.IndexOf(_prefabSearch, StringComparison.OrdinalIgnoreCase) >= 0) {
                    visibleCount++;
                }
            }
            var viewHeight = Mathf.Max(listRect.height, visibleCount * 28f + 4f);
            _prefabScroll = GUI.BeginScrollView(listRect, _prefabScroll, new Rect(0f, 0f, listRect.width - 18f, viewHeight));
            var itemY = 2f;
            for (var index = 0; index < Prefabs.Count; index++) {
                var prefab = Prefabs[index];
                if (!string.IsNullOrWhiteSpace(_prefabSearch) && prefab.Name.IndexOf(_prefabSearch, StringComparison.OrdinalIgnoreCase) < 0) {
                    continue;
                }
                if (GUI.Button(new Rect(2f, itemY, listRect.width - 24f, 24f), $"{prefab.Name} [{prefab.MeshCount}]")) {
                    PlacePrefab(prefab);
                }
                itemY += 28f;
            }
            GUI.EndScrollView();
        }

        private static void DrawInspector(Rect rect)
        {
            GUI.Box(rect, string.Empty);
            var data = SelectedData;
            GUI.Label(new Rect(rect.x + 10f, rect.y + 8f, rect.width - 20f, 24f), data == null ? "Inspector - no selection" : $"Inspector - {data.Name}");
            if (data == null) {
                GUI.Label(new Rect(rect.x + 10f, rect.y + 40f, rect.width - 20f, 60f), "Select a piece from the object list, or press E while aiming at it in Build Mode.");
                return;
            }

            var y = rect.y + 40f;
            DrawVectorFields(rect.x + 10f, ref y, "Position (Snap: Grid)", ref _px, ref _py, ref _pz);
            DrawVectorFields(rect.x + 10f, ref y, "Rotation (Euler)", ref _rx, ref _ry, ref _rz);
            DrawVectorFields(rect.x + 10f, ref y, "Scale", ref _sx, ref _sy, ref _sz);
            DrawVectorFields(rect.x + 10f, ref y, "Color RGB (0.0 - 1.0)", ref _r, ref _g, ref _b);
            if (GUI.Button(new Rect(rect.x + 10f, y, rect.width - 20f, 30f), "Apply Transform / Color")) ApplySelectedFields();
            y += 38f;
            GUI.Label(new Rect(rect.x + 10f, y, rect.width - 20f, 22f), "Nudge by grid");
            y += 24f;
            var buttonWidth = (rect.width - 32f) / 3f;
            if (GUI.Button(new Rect(rect.x + 10f, y, buttonWidth, 26f), "-X")) NudgeSelected(Vector3.left * _grid);
            if (GUI.Button(new Rect(rect.x + 16f + buttonWidth, y, buttonWidth, 26f), "+Y")) NudgeSelected(Vector3.up * _grid);
            if (GUI.Button(new Rect(rect.x + 22f + buttonWidth * 2f, y, buttonWidth, 26f), "+X")) NudgeSelected(Vector3.right * _grid);
            y += 30f;
            if (GUI.Button(new Rect(rect.x + 10f, y, buttonWidth, 26f), "-Z")) NudgeSelected(Vector3.back * _grid);
            if (GUI.Button(new Rect(rect.x + 16f + buttonWidth, y, buttonWidth, 26f), "-Y")) NudgeSelected(Vector3.down * _grid);
            if (GUI.Button(new Rect(rect.x + 22f + buttonWidth * 2f, y, buttonWidth, 26f), "+Z")) NudgeSelected(Vector3.forward * _grid);
            y += 38f;
            if (GUI.Button(new Rect(rect.x + 10f, y, (rect.width - 26f) * 0.5f, 28f), "Duplicate")) DuplicateSelected();
            if (GUI.Button(new Rect(rect.x + 16f + (rect.width - 26f) * 0.5f, y, (rect.width - 26f) * 0.5f, 28f), "Delete")) DeleteSelected();
        }

        private static void DrawVectorFields(float x, ref float y, string label, ref string a, ref string b, ref string c)
        {
            GUI.Label(new Rect(x, y, 160f, 22f), label);
            y += 22f;
            a = GUI.TextField(new Rect(x, y, 82f, 25f), a, 12);
            b = GUI.TextField(new Rect(x + 88f, y, 82f, 25f), b, 12);
            c = GUI.TextField(new Rect(x + 176f, y, 82f, 25f), c, 12);
            y += 33f;
        }

        private static void DrawFiles(Rect rect)
        {
            GUI.Box(rect, string.Empty);
            GUI.Label(new Rect(rect.x + 10f, rect.y + 8f, rect.width - 20f, 24f), "Objects and saved maps");
            var objectRect = new Rect(rect.x + 8f, rect.y + 36f, rect.width - 16f, rect.height * 0.52f);
            var objectHeight = Mathf.Max(objectRect.height, Pieces.Count * 28f + 4f);
            _pieceScroll = GUI.BeginScrollView(objectRect, _pieceScroll, new Rect(0f, 0f, objectRect.width - 18f, objectHeight));
            var y = 2f;
            for (var index = 0; index < Pieces.Count; index++) {
                var data = Pieces[index];
                var old = GUI.color;
                if (data.Id == _selectedId) GUI.color = new Color(0.5f, 1f, 0.55f, 1f);
                if (GUI.Button(new Rect(2f, y, objectRect.width - 24f, 24f), data.Name)) Select(data.Id);
                GUI.color = old;
                y += 28f;
            }
            GUI.EndScrollView();

            var filesTop = objectRect.yMax + 8f;
            GUI.Label(new Rect(rect.x + 10f, filesTop, rect.width - 20f, 22f), "Saved JSON maps (load at player)");
            var fileRect = new Rect(rect.x + 8f, filesTop + 24f, rect.width - 16f, rect.yMax - filesTop - 32f);
            string[] files;
            try { files = Directory.GetFiles(MapDirectory, "*.json"); }
            catch { files = Array.Empty<string>(); }
            var fileHeight = Mathf.Max(fileRect.height, files.Length * 30f + 4f);
            _fileScroll = GUI.BeginScrollView(fileRect, _fileScroll, new Rect(0f, 0f, fileRect.width - 18f, fileHeight));
            y = 2f;
            for (var index = 0; index < files.Length; index++) {
                var path = files[index];
                if (GUI.Button(new Rect(2f, y, fileRect.width - 24f, 26f), Path.GetFileNameWithoutExtension(path))) LoadMap(path);
                y += 30f;
            }
            GUI.EndScrollView();
        }
    }

    [HarmonyPatch(typeof(InputSystem), nameof(InputSystem.Update), new Type[] { })]
    [Obfuscation(Exclude = true)]
    internal static class MapEditorInputPatch
    {
        [Obfuscation(Exclude = true)]
        private static void Postfix()
        {
            RuntimeMapEditor.Tick();
        }
    }

    [HarmonyPatch(typeof(OnScreenDebugGUI), nameof(OnScreenDebugGUI.OnGUI), new Type[] { })]
    [Obfuscation(Exclude = true)]
    internal static class MapEditorGuiPatch
    {
        [Obfuscation(Exclude = true)]
        private static bool Prefix(OnScreenDebugGUI __instance)
        {
            if (!RuntimeMapEditor.IsGuiHost(__instance)) {
                return true;
            }
            RuntimeMapEditor.Draw();
            return false;
        }
    }

    [HarmonyPatch(typeof(HordeGameModeManager), "OnUnitDeath")]
    [Obfuscation(Exclude = true)]
    internal static class HordeUnitDeathGuardPatch
    {
        [Obfuscation(Exclude = true)]
        private static bool Prefix(HordeGameModeManager __instance)
        {
            if (ZombiesController.Active) {
                try { ZombiesController.OnEnemyKilledForEasterEgg(); } catch { }
                if (ZombiesController.ShouldSuppressRoundWaveDeathCount()) {
                    try { ZombiesController.AddPoints(90); } catch { }
                    return false;
                }
            }
            if (__instance == null || __instance.Pointer == IntPtr.Zero || ((UnityEngine.Object)__instance) == null || !__instance.gameObject.activeInHierarchy) {
                if (ZombiesController.Active) {
                    try { ZombiesController.AddPoints(90); } catch { }
                }
                return false;
            }
            return true;
        }

        [Obfuscation(Exclude = true)]
        private static Exception Finalizer(Exception __exception)
        {
            if (__exception != null && ZombiesController.Active) {
                try { ZombiesController.AddPoints(90); } catch { }
            }
            return null;
        }
    }
}
