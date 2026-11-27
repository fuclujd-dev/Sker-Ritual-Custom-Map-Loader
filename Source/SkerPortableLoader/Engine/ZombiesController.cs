using System;
using System.Collections.Generic;
using FMODUnity;
using Opsive.UltimateCharacterController.Traits;
using UnityEngine;
using UnityEngine.AI;
using UnityEngine.Rendering;
using UnityEngine.SceneManagement;
using WalesInteractive.Game;
using WalesInteractive.Game.Actions;
using WalesInteractive.Game.AI;
using WalesInteractive.Game.Items;
using WalesInteractive.Game.UI;
using WalesInteractive.UI;

namespace SkerRitualMapEditor
{
    /// <summary>
    /// Sker Ritual Native Round-Based Gameplay Engine.
    /// Integrates directly with Sker Ritual's CharacterPointsManager (currency),
    /// GlobalWaveManager &amp; WaveSpawnpoint (rounds &amp; spawning), InventoryManager,
    /// EquipmentManager, and CharacterPerksManager (Elixirs).
    /// </summary>
    internal static class ZombiesController
    {
        public static bool Active { get; private set; }
        public static int Points { get; private set; } = 1000;
        public static int Round { get; private set; } = 1;
        public static bool PowerOn { get; private set; } = false;

        // Sker Ritual native Elixirs active on player
        public static readonly HashSet<PerkData.PerkEntries> ActiveElixirs = new HashSet<PerkData.PerkEntries>();

        // Interactive Objects registered in the map
        private static readonly List<ZombiesInteractive> Interactives = new List<ZombiesInteractive>();
        private static ZombiesInteractive _currentHovered;
        private static string _bannerMessage = string.Empty;
        private static float _bannerTimer = 0f;

        // Native Wave & Spawner Tracking
        private static readonly List<Vector3> SpawnPoints = new List<Vector3>();
        private static readonly List<ZoneSpawner> ZoneSpawners = new List<ZoneSpawner>();
        private static readonly HashSet<int> UnlockedZones = new HashSet<int> { 0 };
        private static readonly List<WaveSpawnpoint> NativeSpawnpoints = new List<WaveSpawnpoint>();

        // Fallback & Navigation Tracking
        private static readonly List<GameObject> FallbackZombies = new List<GameObject>();
        private static float _noEnemyTimer = 0f;
        private static float _waveSyncTimer = 0f;
        private static float _spawnIntervalTimer = 0f;
        private static int _fallbackSpawnedThisRound = 0;
        private static int _fallbackTotalThisRound = 6;
        private static bool _fallbackWaveActive = false;
        private static float _fallbackIntermissionTimer = 0f;
        private static bool _wavesActivated = false;
        private static bool _round1HadLiveEnemy = false;
        private static int _lastLiveEnemyCount = 0;
        private static float _postActivateSetupTimer = 3.0f;
        private static CharacterPointsManager _cachedPointsManager;
        private static readonly HashSet<int> ConfiguredNpcIds = new HashSet<int>();
        private static GUIStyle _promptStyle;
        private static GUIStyle _bannerStyle;

        // Cached Native Host Weapon Mesh Parts & Weapon Data
        private sealed class WeaponMeshPart
        {
            public Mesh Mesh;
            public Material[] Materials;
            public Vector3 LocalPosition;
            public Quaternion LocalRotation;
            public Vector3 LocalScale;
        }

        private static bool _hostAssetsCached = false;
        public static int SelectedDifficultyModeValue = 3; // 1=Beginner, 2=Easy, 3=Normal, 4=Hard, 5=Nightmare
        private static readonly List<WeaponItemData> CachedWeaponItems = new List<WeaponItemData>();
        private static readonly Dictionary<string, List<WeaponMeshPart>> CachedWeaponVisuals = new Dictionary<string, List<WeaponMeshPart>>(StringComparer.OrdinalIgnoreCase);
        private static readonly Dictionary<PerkData.PerkEntries, List<WeaponMeshPart>> CachedPerkVisuals = new Dictionary<PerkData.PerkEntries, List<WeaponMeshPart>>();
        private static List<WeaponMeshPart> CachedDifficultyVisual = null;
        private static GameObject CachedLuckyDogTemplate = null;
        private static Vector3 CachedLuckyRelPos = new Vector3(0f, -0.74f, 0f);
        private static Quaternion CachedLuckyRelRot = Quaternion.identity;
        private static Vector3 CachedLuckyRelScale = Vector3.one;

        // Lucky's Weapon Cache state
        private static bool _boxRolling = false;
        private static float _boxRollTimer = 0f;
        private static float _boxRollCycleTimer = 0f;
        private static WeaponItemData _boxRolledItem = null;
        private static string _boxRolledKey = string.Empty;
        private static string _boxRolledDisplayName = string.Empty;
        private static float _boxPickupTimer = 0f;
        private static GameObject _boxPreviewObject = null;
        private static ZombiesInteractive _activeWeaponCacheBox = null;
        private static readonly List<ZombiesInteractive> WeaponCacheBoxes = new List<ZombiesInteractive>();
        private static int _activeWeaponCacheIndex = -1;
        private static int _boxUsesRemaining = 0;

        // Smooth door swing animation state
        private sealed class DoorSwingAnimation
        {
            public Transform Leaf;
            public Quaternion StartRotation;
            public Quaternion TargetRotation;
            public float Elapsed;
            public float Duration;
        }
        private static readonly List<DoorSwingAnimation> ActiveDoorSwings = new List<DoorSwingAnimation>();

        // Main Story Quest ("The First Choir of Saint Blodwen") & Hidden God Killer Easter Egg state
        private static int _mainQuestStage = 0; // 0=Thurible, 1=3 Siphons, 2=Mausoleum, 3=3 Crypt Relics, 4=Nave Boss, 5=Main Complete
        private static readonly HashSet<string> _chargedSiphons = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        private static readonly HashSet<string> _unlockedCryptCages = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        private static readonly HashSet<string> _collectedCryptRelics = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        private static string _activeSoulKey = string.Empty;
        private static int _activeSoulKillsCurrent = 0;
        private static int _activeSoulKillsNeeded = 0;
        private static bool _mausoleumLockdownActive = false;
        private static float _mausoleumLockdownTimer = 0f;
        private static float _cryptRelicAmbushTimer = 0f;
        private static bool _naveBossActive = false;
        private static int _naveBossPhasesRemaining = 0;
        private static int _naveBossMaxPhases = 3;
        private static float _currentBossPhaseHp = 550f;
        private static float _maxBossPhaseHp = 800f;
        private static float _lastObservedBossNativeHp = 0f;
        private static float _bossDirectHitCooldown = 0f;
        private static GameObject _activeEndBossObject = null;
        private static readonly List<GameObject> RitualAmbushZombies = new List<GameObject>();
        private static readonly HashSet<int> RitualAmbushNpcIds = new HashSet<int>();
        private static readonly HashSet<int> _creditedEasterEggDeadIds = new HashSet<int>();
        private static float _ambushSpawnTimer = 0f;
        private static readonly HashSet<string> _shotLambSkulls = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        private static readonly HashSet<string> _completedLowerTrials = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        private static bool _godKillerClaimed = false;
        private static GUIStyle _objectiveStyle;
        private static GUIStyle _objectiveHeaderStyle;
        private static GUIStyle _bossBarTitleStyle;

        // Audio
        private static AudioSource _audioSource;
        private static EventReference _sfxSubtaskComplete;
        private static EventReference _sfxObjectiveComplete;
        private static EventReference _sfxRoundComplete;
        private static EventReference _sfxPerkActivated;
        private static readonly Dictionary<string, float> _dollSecretLastPlay = new Dictionary<string, float>();
        private static EventReference _sfxFailure;
        private static bool _nativeAudioCached = false;

        public static GameObject ZombieTemplate;
        public static GameObject BossTemplate;

        private struct ZoneSpawner
        {
            public Vector3 Position;
            public int ZoneId;
            public GameObject GameObject;
        }

        private static readonly Dictionary<string, string[]> WeaponAliasMap = new Dictionary<string, string[]>(StringComparer.OrdinalIgnoreCase)
        {
            { "POSW", new[] { "MX1910", "POSW", "M1911", "Pistol" } },
            { "MX1910", new[] { "MX1910", "POSW", "M1911", "Pistol" } },
            { "CoachGun", new[] { "DoubleBarrel", "DoubleBarreled", "Coach" } },
            { "DoubleBarreled", new[] { "DoubleBarrel", "DoubleBarreled", "Coach" } },
            { "RS10", new[] { "MP5", "RS10", "RS-10", "SMG" } },
            { "MP5", new[] { "MP5", "RS10", "RS-10", "SMG" } },
            { "PumpShotgun", new[] { "R870", "Pump", "Trench", "Shotgun" } },
            { "R870", new[] { "R870", "Pump", "Trench", "Shotgun" } },
            { "M14", new[] { "M1A", "M14", "Carbine" } },
            { "M1A", new[] { "M1A", "M14", "Carbine" } },
            { "Joseph", new[] { "PPSH", "Joseph", "Thompson" } },
            { "PPSH", new[] { "PPSH", "Joseph", "Thompson" } },
            { "Stig", new[] { "AKM", "Stig", "Assault" } },
            { "AKM", new[] { "AKM", "Stig", "Assault" } },
            { "HuntingRifle", new[] { "HuntingRifle", "Hunting", "LeeEnfield", "Rifle" } },
            { "SiegeRig", new[] { "LMG", "Siege", "Lewis", "MachineGun" } },
            { "LMG", new[] { "LMG", "Siege", "Lewis", "MachineGun" } },
            { "Thunderbolt", new[] { "Thunderbolt", "Tesla", "SoundGun", "Howler", "GodKiller" } },
            { "Howler", new[] { "SoundGun", "Howler", "Thunderbolt" } }
        };

        private static readonly string[] FallbackWeaponKeys = {
            "CoachGun", "RS10", "PumpShotgun", "M14", "Joseph", "Stig", "HuntingRifle", "SiegeRig"
        };

        private static readonly string[] WonderWeaponTokens = {
            "GodKiller", "God Killer", "Thunderbolt", "ElectricGun", "Howler", "SoundGun", "Tesla", "Crossbow", "Sword"
        };

        private static bool IsWonderWeaponKey(string keyOrName)
        {
            if (string.IsNullOrEmpty(keyOrName)) return false;
            for (int i = 0; i < WonderWeaponTokens.Length; i++)
            {
                if (keyOrName.IndexOf(WonderWeaponTokens[i], StringComparison.OrdinalIgnoreCase) >= 0)
                {
                    return true;
                }
            }
            return false;
        }

        private static bool IsWonderWeapon(WeaponItemData w)
        {
            if (w == null) return false;
            if (IsWonderWeaponKey(w.name)) return true;
            return IsWonderWeaponKey(GetSafeLocalizedItemName(w, w.name));
        }

        public static void Initialize(string mapName)
        {
            ResetGame();
            Active = true;
            Points = GetPoints();
            Round = GetCurrentRound();
            CacheHostShopAssets();
            Log($"[ZombiesEngine] Initialized for map: {mapName} (Native Points: {Points}, Round: {Round})");
            ShowBanner("SKER CATACOMBS - SURVIVE THE NIGHT", 5f);
        }

        public static void ResetGame()
        {
            Points = 1000;
            Round = 1;
            PowerOn = false;
            ActiveElixirs.Clear();
            Interactives.Clear();
            SpawnPoints.Clear();
            ZoneSpawners.Clear();
            UnlockedZones.Clear();
            UnlockedZones.Add(0);
            NativeSpawnpoints.Clear();
            FallbackZombies.Clear();
            _currentHovered = null;
            _bannerMessage = string.Empty;
            _bannerTimer = 0f;
            _boxRolling = false;
            _boxRollTimer = 0f;
            _boxRollCycleTimer = 0f;
            _boxRolledItem = null;
            _boxRolledKey = string.Empty;
            _boxRolledDisplayName = string.Empty;
            _boxPickupTimer = 0f;
            DestroyBoxPreview();
            _activeWeaponCacheBox = null;
            WeaponCacheBoxes.Clear();
            _activeWeaponCacheIndex = -1;
            _boxUsesRemaining = 0;
            ActiveDoorSwings.Clear();
            _mainQuestStage = 0;
            _chargedSiphons.Clear();
            _unlockedCryptCages.Clear();
            _collectedCryptRelics.Clear();
            _activeSoulKey = string.Empty;
            _activeSoulKillsCurrent = 0;
            _activeSoulKillsNeeded = 0;
            _mausoleumLockdownActive = false;
            _mausoleumLockdownTimer = 0f;
            _cryptRelicAmbushTimer = 0f;
            _naveBossActive = false;
            _naveBossPhasesRemaining = 0;
            _naveBossMaxPhases = 3;
            _currentBossPhaseHp = _maxBossPhaseHp;
            _lastObservedBossNativeHp = 0f;
            _bossDirectHitCooldown = 0f;
            if (_activeEndBossObject != null)
            {
                try { UnityEngine.Object.Destroy(_activeEndBossObject); } catch { }
                _activeEndBossObject = null;
            }
            for (int i = 0; i < RitualAmbushZombies.Count; i++)
            {
                if (RitualAmbushZombies[i] != null)
                {
                    try { UnityEngine.Object.Destroy(RitualAmbushZombies[i]); } catch { }
                }
            }
            RitualAmbushZombies.Clear();
            RitualAmbushNpcIds.Clear();
            _creditedEasterEggDeadIds.Clear();
            _ambushSpawnTimer = 0f;
            _shotLambSkulls.Clear();
            _completedLowerTrials.Clear();
            _godKillerClaimed = false;
            _noEnemyTimer = 0f;
            _waveSyncTimer = 0f;
            _spawnIntervalTimer = 0f;
            _fallbackSpawnedThisRound = 0;
            _fallbackTotalThisRound = 6;
            _fallbackWaveActive = false;
            _fallbackIntermissionTimer = 0f;
            _wavesActivated = false;
            _round1HadLiveEnemy = false;
            _lastLiveEnemyCount = 0;
            _postActivateSetupTimer = 3.0f;
            _cachedPointsManager = null;
            ConfiguredNpcIds.Clear();
            Active = false;
        }

        public static void ClearTemplates()
        {
            if (ZombieTemplate != null)
            {
                try { UnityEngine.Object.Destroy(ZombieTemplate); } catch { }
                ZombieTemplate = null;
            }
            if (BossTemplate != null)
            {
                try { UnityEngine.Object.Destroy(BossTemplate); } catch { }
                BossTemplate = null;
            }
        }

        public static void CacheHostShopAssets()
        {
            try
            {
                if (CachedWeaponItems.Count == 0)
                {
                    var allWeapons = Resources.FindObjectsOfTypeAll<WeaponItemData>();
                    if (allWeapons != null)
                    {
                        var seen = new HashSet<int>();
                        for (int i = 0; i < allWeapons.Length; i++)
                        {
                            var w = allWeapons[i];
                            if (w == null || !seen.Add(w.GetInstanceID())) continue;
                            CachedWeaponItems.Add(w);

                            if (w.PickupPrefab != null)
                            {
                                RegisterWeaponVisualTemplate(w, w.PickupPrefab);
                            }
                            if (w.InspectPrefabOverride != null)
                            {
                                RegisterWeaponVisualTemplate(w, w.InspectPrefabOverride);
                            }
                        }
                    }

                    // Pull all global weapons (including all Wonder Weapons from every map) from ItemDatabase
                    var itemDbs = Resources.FindObjectsOfTypeAll<ItemDatabase>();
                    if (itemDbs != null)
                    {
                        for (int d = 0; d < itemDbs.Length; d++)
                        {
                            var db = itemDbs[d];
                            if (db == null || db.ItemList == null) continue;
                            for (int i = 0; i < db.ItemList.Count; i++)
                            {
                                var item = db.ItemList[i];
                                if (item == null) continue;
                                var w = item.TryCast<WeaponItemData>();
                                if (w == null || CachedWeaponItems.Contains(w)) continue;
                                CachedWeaponItems.Add(w);
                                if (w.PickupPrefab != null) RegisterWeaponVisualTemplate(w, w.PickupPrefab);
                                if (w.InspectPrefabOverride != null) RegisterWeaponVisualTemplate(w, w.InspectPrefabOverride);
                            }
                        }
                    }
                }

                // Host InteractiveWeaponShop instances for WeaponItemData references only (never instantiate shop.Renderers)
                var weaponShops = UnityEngine.Object.FindObjectsOfType<InteractiveWeaponShop>(true);
                if (weaponShops != null)
                {
                    for (int i = 0; i < weaponShops.Length; i++)
                    {
                        var shop = weaponShops[i];
                        if (shop == null || shop.Item == null) continue;
                        var w = shop.Item.TryCast<WeaponItemData>();
                        if (w != null && !CachedWeaponItems.Contains(w))
                        {
                            CachedWeaponItems.Add(w);
                        }
                        if (shop.Item.PickupPrefab != null)
                        {
                            RegisterWeaponVisualTemplate(shop.Item, shop.Item.PickupPrefab);
                        }
                        if (shop.Item.InspectPrefabOverride != null)
                        {
                            RegisterWeaponVisualTemplate(shop.Item, shop.Item.InspectPrefabOverride);
                        }
                    }
                }
                CacheNativeSkerAudioEvents();

                // Cache host InteractivePerkShop 3D mesh assemblies for Elixir stations
                var perkShops = UnityEngine.Object.FindObjectsOfType<InteractivePerkShop>(true);
                if (perkShops != null)
                {
                    for (int i = 0; i < perkShops.Length; i++)
                    {
                        var ps = perkShops[i];
                        if (ps == null || CachedPerkVisuals.ContainsKey(ps.Perk)) continue;
                        var perkParts = ExtractWeaponMeshParts(ps.gameObject, false);
                        if (perkParts != null && perkParts.Count > 0)
                        {
                            CachedPerkVisuals[ps.Perk] = perkParts;
                        }
                    }
                }

                // Cache host InteractiveDifficultyUpgrade 3D mesh assembly (Sker Ritual native difficulty stone)
                if (CachedDifficultyVisual == null || CachedDifficultyVisual.Count == 0)
                {
                    var diffInteractives = UnityEngine.Object.FindObjectsOfType<InteractiveDifficultyUpgrade>(true);
                    if (diffInteractives != null)
                    {
                        for (int i = 0; i < diffInteractives.Length; i++)
                        {
                            var du = diffInteractives[i];
                            if (du == null) continue;
                            Transform candidate = du.transform;
                            for (int up = 0; up < 3 && candidate != null; up++)
                            {
                                var diffParts = ExtractWeaponMeshParts(candidate.gameObject, false);
                                if (diffParts != null && diffParts.Count > 0)
                                {
                                    CachedDifficultyVisual = diffParts;
                                    Log($"[ZombiesEngine] Cached native Sker Difficulty Stone from '{candidate.gameObject.name}' ({diffParts.Count} mesh parts).");
                                    break;
                                }
                                candidate = candidate.parent;
                            }
                            if (CachedDifficultyVisual != null && CachedDifficultyVisual.Count > 0) break;
                        }
                    }
                }

                // Cache native animated Lucky the Dog from host InteractiveWeaponRandom
                if (CachedLuckyDogTemplate == null)
                {
                    var rwList = new List<InteractiveWeaponRandom>();
                    var sceneRw = UnityEngine.Object.FindObjectsOfType<InteractiveWeaponRandom>(true);
                    if (sceneRw != null)
                    {
                        for (int i = 0; i < sceneRw.Length; i++)
                        {
                            if (sceneRw[i] != null) rwList.Add(sceneRw[i]);
                        }
                    }
                    if (rwList.Count == 0)
                    {
                        var resRw = Resources.FindObjectsOfTypeAll<InteractiveWeaponRandom>();
                        if (resRw != null)
                        {
                            for (int i = 0; i < resRw.Length; i++)
                            {
                                if (resRw[i] != null) rwList.Add(resRw[i]);
                            }
                        }
                    }

                    for (int i = 0; i < rwList.Count; i++)
                    {
                        var rw = rwList[i];
                        if (rw == null || rw.gameObject == null) continue;

                        GameObject dogSrc = null;
                        if (rw.AnimatorObject != null && rw.AnimatorObject != rw.gameObject)
                        {
                            dogSrc = rw.AnimatorObject;
                        }
                        else if (rw.m_Animator != null && rw.m_Animator.gameObject != null && rw.m_Animator.gameObject != rw.gameObject)
                        {
                            dogSrc = rw.m_Animator.gameObject;
                        }

                        Transform searchRoot = rw.transform.parent != null ? rw.transform.parent : rw.transform;
                        if (dogSrc == null)
                        {
                            var smrs = searchRoot.GetComponentsInChildren<SkinnedMeshRenderer>(true);
                            if (smrs != null)
                            {
                                for (int s = 0; s < smrs.Length; s++)
                                {
                                    if (smrs[s] != null && smrs[s].sharedMesh != null)
                                    {
                                        string sn = smrs[s].gameObject.name ?? string.Empty;
                                        if (sn.IndexOf("Box", StringComparison.OrdinalIgnoreCase) < 0 &&
                                            sn.IndexOf("Chapel", StringComparison.OrdinalIgnoreCase) < 0)
                                        {
                                            dogSrc = smrs[s].transform.parent != null && smrs[s].transform.parent != searchRoot
                                                ? smrs[s].transform.parent.gameObject
                                                : smrs[s].gameObject;
                                            break;
                                        }
                                    }
                                }
                            }
                        }
                        if (dogSrc == null)
                        {
                            var anims = searchRoot.GetComponentsInChildren<Animator>(true);
                            if (anims != null)
                            {
                                for (int a = 0; a < anims.Length; a++)
                                {
                                    if (anims[a] != null && anims[a].gameObject != rw.gameObject && anims[a].gameObject != searchRoot.gameObject)
                                    {
                                        var r = anims[a].GetComponentInChildren<Renderer>(true);
                                        if (r != null)
                                        {
                                            dogSrc = anims[a].gameObject;
                                            break;
                                        }
                                    }
                                }
                            }
                        }

                        if (dogSrc == null) continue;

                        Transform refTf = rw.transform;
                        var boxMfs = searchRoot.GetComponentsInChildren<MeshFilter>(true);
                        if (boxMfs != null)
                        {
                            for (int m = 0; m < boxMfs.Length; m++)
                            {
                                var mf = boxMfs[m];
                                if (mf != null && mf.sharedMesh != null &&
                                    mf.sharedMesh.name.IndexOf("Lamb_Box_Chapel", StringComparison.OrdinalIgnoreCase) >= 0)
                                {
                                    refTf = mf.transform;
                                    break;
                                }
                            }
                        }

                        CachedLuckyRelPos = refTf.InverseTransformPoint(dogSrc.transform.position);
                        CachedLuckyRelRot = Quaternion.Inverse(refTf.rotation) * dogSrc.transform.rotation;
                        Vector3 refScale = refTf.lossyScale;
                        Vector3 dogScale = dogSrc.transform.lossyScale;
                        CachedLuckyRelScale = new Vector3(
                            Mathf.Abs(refScale.x) > 1e-4f ? dogScale.x / refScale.x : dogSrc.transform.localScale.x,
                            Mathf.Abs(refScale.y) > 1e-4f ? dogScale.y / refScale.y : dogSrc.transform.localScale.y,
                            Mathf.Abs(refScale.z) > 1e-4f ? dogScale.z / refScale.z : dogSrc.transform.localScale.z
                        );

                        var dogClone = UnityEngine.Object.Instantiate(dogSrc);
                        dogClone.name = "CachedLuckyDogTemplate";

                        var childAnims = dogClone.GetComponentsInChildren<Animator>(true);
                        for (int a = 0; a < childAnims.Length; a++)
                        {
                            if (childAnims[a] != null) childAnims[a].enabled = true;
                        }
                        var childRenderers = dogClone.GetComponentsInChildren<Renderer>(true);
                        for (int r = 0; r < childRenderers.Length; r++)
                        {
                            if (childRenderers[r] != null)
                            {
                                childRenderers[r].enabled = true;
                                childRenderers[r].lightProbeUsage = LightProbeUsage.Off;
                                childRenderers[r].reflectionProbeUsage = ReflectionProbeUsage.Off;
                            }
                        }
                        var childCols = dogClone.GetComponentsInChildren<Collider>(true);
                        for (int c = 0; c < childCols.Length; c++)
                        {
                            if (childCols[c] != null) childCols[c].enabled = false;
                        }
                        var childLights = dogClone.GetComponentsInChildren<Light>(true);
                        for (int l = 0; l < childLights.Length; l++)
                        {
                            if (childLights[l] != null) childLights[l].enabled = false;
                        }
                        var childActions = dogClone.GetComponentsInChildren<ActionBase>(true);
                        for (int act = 0; act < childActions.Length; act++)
                        {
                            if (childActions[act] != null) childActions[act].enabled = false;
                        }
                        var childTrigs = dogClone.GetComponentsInChildren<InteractableTrigger>(true);
                        for (int tr = 0; tr < childTrigs.Length; tr++)
                        {
                            if (childTrigs[tr] != null) childTrigs[tr].enabled = false;
                        }

                        dogClone.SetActive(false);
                        UnityEngine.Object.DontDestroyOnLoad(dogClone);
                        CachedLuckyDogTemplate = dogClone;
                        Log($"[ZombiesEngine] Cached native Lucky the Dog from '{dogSrc.name}' (ref='{refTf.name}', relPos={CachedLuckyRelPos}, relScale={CachedLuckyRelScale}).");
                        break;
                    }
                }

                if (!_hostAssetsCached)
                {
                    _hostAssetsCached = true;
                    Log($"[ZombiesEngine] Cached {CachedWeaponItems.Count} WeaponItemData assets, {CachedWeaponVisuals.Count} weapon 3D mesh keys, {CachedPerkVisuals.Count} Elixir machine 3D visuals.");
                }
            }
            catch (Exception ex)
            {
                Log($"[ZombiesEngine] CacheHostShopAssets note: {ex.Message}");
            }
        }

        private static void RegisterWeaponVisualTemplate(ItemData item, GameObject source, bool overwriteExisting = false)
        {
            if (item == null || source == null) return;
            string rawName = item.name ?? string.Empty;
            string shortName = StripInternalItemPrefixes(rawName);
            string locName = GetSafeLocalizedItemName(item, shortName);

            string[] keys = { rawName, shortName, locName };
            bool needExtract = overwriteExisting;
            if (!needExtract)
            {
                for (int k = 0; k < keys.Length; k++)
                {
                    if (!string.IsNullOrEmpty(keys[k]) && !CachedWeaponVisuals.ContainsKey(keys[k]))
                    {
                        needExtract = true;
                        break;
                    }
                }
            }
            if (!needExtract) return;

            var parts = ExtractWeaponMeshParts(source, true);
            if (parts == null || parts.Count == 0) return;

            for (int k = 0; k < keys.Length; k++)
            {
                if (!string.IsNullOrEmpty(keys[k]))
                {
                    CachedWeaponVisuals[keys[k]] = parts;
                }
            }
        }

        private static bool IsChildActiveInPrefab(Transform t, Transform root)
        {
            var cur = t;
            while (cur != null && cur != root)
            {
                if (!cur.gameObject.activeSelf) return false;
                cur = cur.parent;
            }
            return true;
        }

        private static bool ShouldSkipExtractedPart(string objName, string meshName, Material[] mats = null)
        {
            string combined = ((objName ?? string.Empty) + "|" + (meshName ?? string.Empty)).ToLowerInvariant();
            if (mats != null)
            {
                for (int i = 0; i < mats.Length; i++)
                {
                    if (mats[i] != null && !string.IsNullOrEmpty(mats[i].name))
                    {
                        combined += "|" + mats[i].name.ToLowerInvariant();
                    }
                }
            }
            string[] badTokens = {
                "arm", "hand", "glove", "sleeve", "wrist", "finger",
                "camera", "fx", "vfx", "particle", "muzzle", "flash", "flare",
                "casing", "shell", "eject", "col", "collider", "trigger",
                "socket", "attach", "reticle", "crosshair", "laser", "beam", "trail", "smoke", "spark",
                "_lod1", "_lod2", "_lod3", "tier", "upgrade", "mod_", "attachment", "alt_"
            };
            for (int i = 0; i < badTokens.Length; i++)
            {
                if (combined.Contains(badTokens[i])) return true;
            }
            return false;
        }

        private static List<WeaponMeshPart> ExtractWeaponMeshParts(GameObject source, bool filterArmsAndFx = true)
        {
            var parts = new List<WeaponMeshPart>();
            if (source == null) return parts;

            try
            {
                Matrix4x4 rootInv = source.transform.worldToLocalMatrix;

                void AddPart(Transform t, Mesh mesh, Material[] mats)
                {
                    if (t == null || mesh == null || mats == null || mats.Length == 0) return;
                    if (filterArmsAndFx && ShouldSkipExtractedPart(t.name, mesh.name, mats)) return;
                    Matrix4x4 m = t == source.transform ? Matrix4x4.identity : (rootInv * t.localToWorldMatrix);
                    Vector3 c0 = m.GetColumn(0);
                    Vector3 c1 = m.GetColumn(1);
                    Vector3 c2 = m.GetColumn(2);
                    Vector3 pos = m.GetColumn(3);
                    float sx = c0.magnitude;
                    float sy = c1.magnitude;
                    float sz = c2.magnitude;
                    if (sx < 1e-4f || sy < 1e-4f || sz < 1e-4f) return;
                    if (Vector3.Dot(Vector3.Cross(c0, c1), c2) < 0f) sx = -sx;

                    Vector3 fwd = c2 / sz;
                    Vector3 up = c1 / sy;
                    Quaternion rot = (fwd.sqrMagnitude > 1e-6f && up.sqrMagnitude > 1e-6f)
                        ? Quaternion.LookRotation(fwd.normalized, up.normalized)
                        : Quaternion.identity;

                    parts.Add(new WeaponMeshPart
                    {
                        Mesh = mesh,
                        Materials = mats,
                        LocalPosition = pos,
                        LocalRotation = rot,
                        LocalScale = new Vector3(sx, sy, sz)
                    });
                }

                var mfs = source.GetComponentsInChildren<MeshFilter>(true);
                if (mfs != null)
                {
                    for (int i = 0; i < mfs.Length; i++)
                    {
                        var mf = mfs[i];
                        if (mf == null || mf.sharedMesh == null) continue;
                        if (!IsChildActiveInPrefab(mf.transform, source.transform)) continue;
                        var mr = mf.GetComponent<MeshRenderer>();
                        if (mr == null || !mr.enabled || mr.sharedMaterials == null || mr.sharedMaterials.Length == 0) continue;
                        AddPart(mf.transform, mf.sharedMesh, mr.sharedMaterials);
                    }
                }

                var smrs = source.GetComponentsInChildren<SkinnedMeshRenderer>(true);
                if (smrs != null)
                {
                    for (int i = 0; i < smrs.Length; i++)
                    {
                        var smr = smrs[i];
                        if (smr == null || !smr.enabled || smr.sharedMesh == null || smr.sharedMaterials == null || smr.sharedMaterials.Length == 0) continue;
                        if (!IsChildActiveInPrefab(smr.transform, source.transform)) continue;
                        var baked = new Mesh();
                        baked.name = smr.sharedMesh.name + "_Baked";
                        smr.BakeMesh(baked);
                        AddPart(smr.transform, baked.vertexCount > 0 ? baked : smr.sharedMesh, smr.sharedMaterials);
                    }
                }
            }
            catch { }

            if (parts.Count == 0 && filterArmsAndFx)
            {
                return ExtractWeaponMeshParts(source, false);
            }

            return parts;
        }

        private static GameObject CreateWeaponVisualInstance(List<WeaponMeshPart> parts, Transform parent, string name)
        {
            if (parts == null || parts.Count == 0) return null;
            var model = new GameObject(name);
            if (parent != null)
            {
                model.transform.SetParent(parent, false);
            }
            model.transform.localPosition = Vector3.zero;
            model.transform.localRotation = Quaternion.identity;
            model.transform.localScale = Vector3.one;

            for (int i = 0; i < parts.Count; i++)
            {
                var p = parts[i];
                if (p == null || p.Mesh == null || p.Materials == null) continue;
                var partGo = new GameObject($"Part_{i}");
                partGo.transform.SetParent(model.transform, false);
                partGo.transform.localPosition = p.LocalPosition;
                partGo.transform.localRotation = p.LocalRotation;
                partGo.transform.localScale = p.LocalScale;

                var mf = partGo.AddComponent<MeshFilter>();
                mf.sharedMesh = p.Mesh;
                var mr = partGo.AddComponent<MeshRenderer>();
                mr.sharedMaterials = p.Materials;
                mr.enabled = true;
                mr.lightProbeUsage = LightProbeUsage.Off;
                mr.reflectionProbeUsage = ReflectionProbeUsage.Off;
            }
            return model;
        }

        public static CharacterPointsManager GetPointsManager()
        {
            try
            {
                if (_cachedPointsManager != null && _cachedPointsManager.Pointer != IntPtr.Zero)
                {
                    return _cachedPointsManager;
                }
                UnitPlayer player;
                if (RuntimeMapEditor.IsPlayerReady(out player) && player != null)
                {
                    _cachedPointsManager = player.GetComponent<CharacterPointsManager>();
                    if (_cachedPointsManager != null) return _cachedPointsManager;
                }
                _cachedPointsManager = UnityEngine.Object.FindObjectOfType<CharacterPointsManager>();
                return _cachedPointsManager;
            }
            catch
            {
                _cachedPointsManager = null;
                return null;
            }
        }

        public static int GetPoints()
        {
            try
            {
                var cpm = GetPointsManager();
                if (cpm != null && cpm.m_InventoryManager != null && cpm.CurrencyItemData != null)
                {
                    return cpm.m_InventoryManager.HasItemAmount(cpm.CurrencyItemData);
                }
            }
            catch { }
            return Points;
        }

        public static int GetCurrentRound()
        {
            try
            {
                if (GlobalWaveManager.Instance != null)
                {
                    int r = GlobalWaveManager.Instance.GetCurrentRound();
                    if (r > 0) return r;
                }
            }
            catch { }
            return Mathf.Max(1, Round);
        }

        public static void AddPoints(int amount)
        {
            if (amount <= 0) return;
            try
            {
                var cpm = GetPointsManager();
                if (cpm != null)
                {
                    cpm.AddPoints(amount, ItemAddedReasons.None);
                    Points = GetPoints();
                    PlaySound(1200f, 0.05f);
                    return;
                }
            }
            catch { }
            Points += amount;
            PlaySound(1200f, 0.05f);
        }

        public static bool TryDeductPoints(int cost)
        {
            int current = GetPoints();
            if (current >= cost)
            {
                try
                {
                    var cpm = GetPointsManager();
                    if (cpm != null)
                    {
                        cpm.RemovePoints(cost, ItemRemovedReasons.None);
                        Points = GetPoints();
                        PlaySound(600f, 0.12f);
                        return true;
                    }
                }
                catch { }
                Points -= cost;
                PlaySound(600f, 0.12f);
                return true;
            }
            PlaySound(220f, 0.2f);
            ShowBanner("NOT ENOUGH POINTS!", 1.5f);
            return false;
        }

        public static void RegisterInteractive(GameObject go, string kind, string name, int cost, string assetKey)
        {
            if (go == null) return;
            CacheHostShopAssets();

            string displayName = name;
            if (IsDoorKind(kind))
            {
                displayName = FormatPascalCaseLabel(displayName, "Catacomb Gate");
            }
            else if (string.Equals(kind, "WeaponBuy", StringComparison.OrdinalIgnoreCase))
            {
                string safeKey = assetKey;
                string safeName = name;
                if (IsWonderWeaponKey(safeKey) || IsWonderWeaponKey(safeName))
                {
                    safeKey = "HuntingRifle";
                    safeName = "Hunting Rifle";
                }
                var w = FindWeaponItemData(safeKey, safeName);
                if (w != null && IsWonderWeapon(w)) w = FindWeaponItemData("HuntingRifle", "Hunting Rifle");
                displayName = ResolveDisplayWeaponName(w, safeKey ?? safeName);
                AttachNativeWallWeaponVisual(go, w, safeKey ?? safeName);
            }
            else if (string.Equals(kind, "PerkStation", StringComparison.OrdinalIgnoreCase) ||
                     string.Equals(kind, "Perk", StringComparison.OrdinalIgnoreCase))
            {
                var entry = ResolvePerkEntry(assetKey ?? name);
                displayName = GetNativeElixirName(entry);
                TryAttachHostPerkVisual(go, entry);
            }
            else if (string.Equals(kind, "Difficulty", StringComparison.OrdinalIgnoreCase))
            {
                TryAttachHostDifficultyVisual(go);
            }
            else if (string.Equals(kind, "WeaponCache", StringComparison.OrdinalIgnoreCase) ||
                     string.Equals(kind, "MysteryBox", StringComparison.OrdinalIgnoreCase))
            {
                TryAttachHostLuckyDogVisual(go);
            }

            var item = new ZombiesInteractive
            {
                Object = go,
                Kind = kind,
                Name = displayName,
                Cost = cost,
                AssetKey = assetKey,
                Collider = go.GetComponent<Collider>()
            };
            Interactives.Add(item);
            if (string.Equals(kind, "WeaponCache", StringComparison.OrdinalIgnoreCase) ||
                string.Equals(kind, "MysteryBox", StringComparison.OrdinalIgnoreCase))
            {
                WeaponCacheBoxes.Add(item);
            }
        }

        private static readonly string[] InternalItemPrefixes = {
            "Item_Weapon_", "Item_MainHand_", "Item_Offhand_", "Item_Objective_", "Item_Name_", "Weapon_", "Item_"
        };

        private static readonly Dictionary<string, string> KnownSkerWeaponNames = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
        {
            { "PioneersAxe", "Pioneers Axe" },
            { "Axe", "Axe-Caliber" },
            { "OldFireAxe", "Old Fire Axe" },
            { "Revolver", "Revolver" },
            { "DoubleBarreledShotgun", "Double-Barreled Shotgun" },
            { "CoachGun", "Double-Barreled Shotgun" },
            { "HuntingRifle", "Hunting Rifle" },
            { "Crossbow", "Crossbow" },
            { "Balestra", "The Balestra" },
            { "AKM", "Pavlov Avtomat" },
            { "Stig", "Pavlov Avtomat" },
            { "M1A", "Sie Rogotti" },
            { "M14", "Sie Rogotti" },
            { "M1911", "MX1910" },
            { "POSW", "MX1910" },
            { "MX1910", "MX1910" },
            { "MP5", "MP18A" },
            { "R870", "RS10" },
            { "RS10", "RS10" },
            { "PumpShotgun", "RS10" },
            { "BaseballBat", "Baseball Bat" },
            { "CombatKnife", "Combat Knife" },
            { "ElectricGun", "Thunderbolt" },
            { "Thunderbolt", "Thunderbolt" },
            { "SoundGun", "Sound Gun" },
            { "FlareGun", "Polkadot Gun" },
            { "PhonicModulator", "Phonic Modulator" },
            { "Howler", "Howler" },
            { "ThePlague", "The Plague" },
            { "GrenadeGun", "The Plague" },
            { "Kerberos", "Kerberos" },
            { "Tombstone", "Tombstone" },
            { "HuntersLament", "Hunter's Lament" },
            { "SignorRisotto", "Signor Risotto" },
            { "PaleRider", "Pale Rider" },
            { "SirensCall", "Siren's Call" },
            { "Carnage", "Carnage" },
            { "LazySusan", "Lazy Susan" },
            { "Piecemaker", "Piecemaker" },
            { "DevastatingPiecemaker", "Devastating Piecemaker" },
            { "Sword", "Sword" },
            { "ShatteringEdge", "Shattering Edge" },
            { "F1", "Basil Automatic 1913" },
            { "LMG", "Joseph Heavy Automatic" },
            { "SiegeRig", "Joseph Heavy Automatic" },
            { "GodKiller", "God Killer" },
            { "PPSH", "Pistolet Stamped SMG" },
            { "Joseph", "Pistolet Stamped SMG" },
            { "TheRattler", "The Rattler" },
            { "CorpseGrinder", "Corpse Grinder" },
            { "Tidebreaker", "Tidebreaker" },
            { "AutoBlunder", "Auto Blunder" },
            { "Blunderbuss", "Auto Blunder" },
            { "Maelstrom", "Maelstrom" },
            { "Minigun", "Maelstrom" }
        };

        private static string FormatPascalCaseLabel(string raw, string fallback)
        {
            if (string.IsNullOrWhiteSpace(raw)) return fallback;
            string cleaned = raw.Replace("_", " ").Trim();
            if (!cleaned.Contains(" "))
            {
                cleaned = System.Text.RegularExpressions.Regex.Replace(cleaned, "([a-z])([A-Z0-9])", "$1 $2");
                cleaned = System.Text.RegularExpressions.Regex.Replace(cleaned, "([A-Z])([A-Z][a-z])", "$1 $2");
            }
            return string.IsNullOrWhiteSpace(cleaned) ? fallback : cleaned.Trim();
        }

        private static string StripInternalItemPrefixes(string raw)
        {
            if (string.IsNullOrWhiteSpace(raw)) return string.Empty;
            string s = raw.Trim();
            for (int i = 0; i < InternalItemPrefixes.Length; i++)
            {
                string prefix = InternalItemPrefixes[i];
                if (s.StartsWith(prefix, StringComparison.OrdinalIgnoreCase))
                {
                    s = s.Substring(prefix.Length);
                    break;
                }
            }
            return s.Trim();
        }

        private static string TryMapKnownSkerWeaponName(string raw)
        {
            if (string.IsNullOrWhiteSpace(raw)) return null;
            string stripped = StripInternalItemPrefixes(raw);
            if (string.IsNullOrEmpty(stripped)) return null;
            if (KnownSkerWeaponNames.TryGetValue(stripped, out string mapped))
            {
                return mapped;
            }
            string compact = stripped.Replace("_", string.Empty).Replace(" ", string.Empty).Replace("-", string.Empty);
            if (KnownSkerWeaponNames.TryGetValue(compact, out mapped))
            {
                return mapped;
            }
            return null;
        }

        private static bool IsCleanDisplayName(string candidate)
        {
            if (string.IsNullOrWhiteSpace(candidate)) return false;
            string s = candidate.Trim();
            if (s.Contains("_")) return false;
            if (s.StartsWith("LOC_", StringComparison.OrdinalIgnoreCase)) return false;
            if (s.StartsWith("ITEM", StringComparison.OrdinalIgnoreCase)) return false;
            if (s.StartsWith("WEAPON", StringComparison.OrdinalIgnoreCase)) return false;
            return true;
        }

        private static string GetSafeLocalizedItemName(ItemData item, string fallback)
        {
            if (item != null)
            {
                try
                {
                    string loc0 = item.GetLocalizedName(0);
                    if (IsCleanDisplayName(loc0))
                    {
                        return TryMapKnownSkerWeaponName(loc0) ?? loc0.Trim();
                    }
                }
                catch { }

                try
                {
                    string loc1 = item.GetLocalizedName(1);
                    if (IsCleanDisplayName(loc1))
                    {
                        return TryMapKnownSkerWeaponName(loc1) ?? loc1.Trim();
                    }
                }
                catch { }

                try
                {
                    var nameLoc = item.Name;
                    if (nameLoc != null)
                    {
                        string locId = nameLoc.LocalizationID;
                        string mapped = TryMapKnownSkerWeaponName(locId);
                        if (!string.IsNullOrEmpty(mapped)) return mapped;

                        string txt = nameLoc.Text;
                        if (IsCleanDisplayName(txt))
                        {
                            return TryMapKnownSkerWeaponName(txt) ?? txt.Trim();
                        }
                    }
                }
                catch { }

                try
                {
                    var itemTxt = item.ItemText;
                    if (itemTxt != null && IsCleanDisplayName(itemTxt.Text))
                    {
                        return TryMapKnownSkerWeaponName(itemTxt.Text) ?? itemTxt.Text.Trim();
                    }
                }
                catch { }

                if (!string.IsNullOrWhiteSpace(item.name))
                {
                    string mappedFromAsset = TryMapKnownSkerWeaponName(item.name);
                    if (!string.IsNullOrEmpty(mappedFromAsset)) return mappedFromAsset;
                    return GetSkerWeaponFallbackName(item.name);
                }
            }
            return GetSkerWeaponFallbackName(fallback);
        }

        private static string GetSkerWeaponFallbackName(string keyOrName)
        {
            string mapped = TryMapKnownSkerWeaponName(keyOrName);
            if (!string.IsNullOrEmpty(mapped)) return mapped;
            string stripped = StripInternalItemPrefixes(keyOrName);
            return FormatPascalCaseLabel(stripped, "Weapon");
        }

        private static string ResolveDisplayWeaponName(WeaponItemData w, string fallback)
        {
            return GetSafeLocalizedItemName(w, fallback);
        }

        private static WeaponItemData FindWeaponItemData(string assetKey, string fallbackName = null)
        {
            if (CachedWeaponItems.Count == 0) CacheHostShopAssets();

            var candidates = new List<string>();
            void AddTerms(string raw)
            {
                if (string.IsNullOrEmpty(raw)) return;
                string cleaned = StripInternalItemPrefixes(raw).Replace(" ", string.Empty).Trim();
                candidates.Add(cleaned);
                if (WeaponAliasMap.TryGetValue(cleaned, out var aliases))
                {
                    candidates.AddRange(aliases);
                }
            }
            AddTerms(assetKey);
            AddTerms(fallbackName);

            for (int c = 0; c < candidates.Count; c++)
            {
                string term = candidates[c];
                if (string.IsNullOrEmpty(term)) continue;
                for (int i = 0; i < CachedWeaponItems.Count; i++)
                {
                    var w = CachedWeaponItems[i];
                    if (w == null) continue;
                    string itemName = w.name ?? string.Empty;
                    if (itemName.IndexOf(term, StringComparison.OrdinalIgnoreCase) >= 0)
                    {
                        return w;
                    }
                    try
                    {
                        string loc = w.GetLocalizedName(0) ?? string.Empty;
                        if (loc.Replace(" ", string.Empty).IndexOf(term, StringComparison.OrdinalIgnoreCase) >= 0)
                        {
                            return w;
                        }
                    }
                    catch { }
                }
            }
            return null;
        }

        private static List<WeaponMeshPart> FindCachedWeaponVisualTemplate(WeaponItemData w, string keyOrName)
        {
            if (w != null)
            {
                string raw = w.name ?? string.Empty;
                string shortName = StripInternalItemPrefixes(raw);
                string loc = GetSafeLocalizedItemName(w, shortName);
                if (CachedWeaponVisuals.TryGetValue(raw, out var g1)) return g1;
                if (CachedWeaponVisuals.TryGetValue(shortName, out var g2)) return g2;
                if (CachedWeaponVisuals.TryGetValue(loc, out var g3)) return g3;
            }

            if (!string.IsNullOrEmpty(keyOrName))
            {
                string cleaned = StripInternalItemPrefixes(keyOrName).Replace(" ", string.Empty).Trim();
                if (CachedWeaponVisuals.TryGetValue(cleaned, out var g4)) return g4;
                if (WeaponAliasMap.TryGetValue(cleaned, out var aliases))
                {
                    for (int a = 0; a < aliases.Length; a++)
                    {
                        foreach (var kv in CachedWeaponVisuals)
                        {
                            if (kv.Key.IndexOf(aliases[a], StringComparison.OrdinalIgnoreCase) >= 0)
                            {
                                return kv.Value;
                            }
                        }
                    }
                }
            }

            foreach (var kv in CachedWeaponVisuals)
            {
                if (kv.Value != null && kv.Value.Count > 0) return kv.Value;
            }
            return null;
        }

        private static void AttachNativeWallWeaponVisual(GameObject wallBuyGo, WeaponItemData w, string keyOrName)
        {
            if (wallBuyGo == null) return;
            try
            {
                var mount = wallBuyGo.transform.Find("LambWallMount");
                if (mount != null)
                {
                    mount.localPosition = new Vector3(0f, 0.08f, 0.295f);
                    mount.localRotation = Quaternion.identity;
                    mount.localScale = new Vector3(1.55f, 1.55f, 1.55f);
                }

                var parts = FindCachedWeaponVisualTemplate(w, keyOrName);
                if (parts == null || parts.Count == 0) return;

                var existing = wallBuyGo.transform.Find("WallWeapon3D");
                if (existing != null) UnityEngine.Object.Destroy(existing.gameObject);

                var holder = new GameObject("WallWeapon3D");
                holder.transform.SetParent(wallBuyGo.transform, false);
                holder.transform.localPosition = new Vector3(0f, -0.22f, 0.36f);
                holder.transform.localRotation = Quaternion.identity;
                holder.transform.localScale = Vector3.one;

                var model = CreateWeaponVisualInstance(parts, holder.transform, "Model");
                if (model == null) return;

                // Compute bounds in model local space so wall world rotation (rotY) never swaps X and Z
                OrientAndScaleWeaponModel(model, parts, 1.00f);
            }
            catch (Exception ex)
            {
                Log($"[ZombiesEngine] AttachNativeWallWeaponVisual note for {keyOrName}: {ex.Message}");
            }
        }

        private static void OrientAndScaleWeaponModel(GameObject model, List<WeaponMeshPart> parts, float targetLen)
        {
            if (model == null || parts == null || parts.Count == 0) return;
            if (!TryComputeLocalPartsBounds(parts, out var localBounds)) return;

            Vector3 sz = localBounds.size;
            Quaternion orient = Quaternion.identity;
            if (sz.z > sz.x && sz.z >= sz.y)
            {
                // Barrel runs along local Z -> rotate -90 deg around Y so weapon lies horizontally along X
                orient = Quaternion.Euler(0f, -90f, 0f);
            }
            else if (sz.y > sz.x && sz.y > sz.z)
            {
                orient = Quaternion.Euler(0f, 0f, 90f);
            }
            model.transform.localRotation = orient;

            float maxDim = Mathf.Max(sz.x, Mathf.Max(sz.y, sz.z));
            float scaleFactor = 1f;
            if (maxDim > 0.001f)
            {
                scaleFactor = Mathf.Clamp(targetLen / maxDim, 0.25f, 2.5f);
                model.transform.localScale = Vector3.one * scaleFactor;
            }

            Vector3 rotatedCenter = orient * (localBounds.center * scaleFactor);
            model.transform.localPosition = -rotatedCenter;
        }

        private static void TryAttachHostPerkVisual(GameObject perkGo, PerkData.PerkEntries entry)
        {
            if (perkGo == null) return;
            try
            {
                if (!CachedPerkVisuals.TryGetValue(entry, out var parts) || parts == null || parts.Count == 0)
                    return;

                var existing = perkGo.transform.Find("HostPerkVisual");
                if (existing != null) return;

                var holder = new GameObject("HostPerkVisual");
                holder.transform.SetParent(perkGo.transform, false);
                holder.transform.localPosition = Vector3.zero;
                holder.transform.localRotation = Quaternion.identity;
                holder.transform.localScale = Vector3.one;

                var model = CreateWeaponVisualInstance(parts, holder.transform, "Model");
                if (model == null) return;

                if (TryComputeLocalPartsBounds(parts, out var perkBounds))
                {
                    float scaleFactor = 1.0f;
                    if (perkBounds.size.y > 0.05f && (perkBounds.size.y < 1.2f || perkBounds.size.y > 3.6f))
                    {
                        scaleFactor = Mathf.Clamp(2.2f / perkBounds.size.y, 0.5f, 2.0f);
                    }
                    model.transform.localScale = Vector3.one * scaleFactor;
                    model.transform.localPosition = new Vector3(
                        -perkBounds.center.x * scaleFactor,
                        -perkBounds.min.y * scaleFactor,
                        -perkBounds.min.z * scaleFactor + 0.02f
                    );

                    var solidBox = holder.AddComponent<BoxCollider>();
                    solidBox.center = new Vector3(0f, perkBounds.size.y * scaleFactor * 0.5f, perkBounds.size.z * scaleFactor * 0.5f + 0.02f);
                    solidBox.size = new Vector3(
                        Mathf.Max(0.8f, perkBounds.size.x * scaleFactor),
                        Mathf.Max(1.6f, perkBounds.size.y * scaleFactor),
                        Mathf.Max(0.6f, perkBounds.size.z * scaleFactor)
                    );
                }

                foreach (string fallbackChild in new[] { "ElixirCabinet", "ElixirTap", "PerkLogoSign", "ElixirBeaconOrb", "ElixirForgeBase", "ElixirChargers", "ElixirTeslaL", "ElixirTeslaR" })
                {
                    var child = perkGo.transform.Find(fallbackChild);
                    if (child != null) child.gameObject.SetActive(false);
                }
            }
            catch (Exception ex)
            {
                Log($"[ZombiesEngine] TryAttachHostPerkVisual note for {entry}: {ex.Message}");
            }
        }

        private static void TryAttachHostDifficultyVisual(GameObject diffGo)
        {
            if (diffGo == null) return;
            try
            {
                if (CachedDifficultyVisual == null || CachedDifficultyVisual.Count == 0)
                    return;

                var existing = diffGo.transform.Find("HostDifficultyVisual");
                if (existing != null) return;

                var holder = new GameObject("HostDifficultyVisual");
                holder.transform.SetParent(diffGo.transform, false);
                holder.transform.localPosition = Vector3.zero;
                holder.transform.localRotation = Quaternion.identity;
                holder.transform.localScale = Vector3.one;

                var model = CreateWeaponVisualInstance(CachedDifficultyVisual, holder.transform, "Model");
                if (model == null) return;

                if (TryComputeLocalPartsBounds(CachedDifficultyVisual, out var bounds))
                {
                    float scaleFactor = 1.0f;
                    if (bounds.size.y > 0.05f && (bounds.size.y < 1.2f || bounds.size.y > 3.2f))
                    {
                        scaleFactor = Mathf.Clamp(2.2f / bounds.size.y, 0.45f, 2.2f);
                    }
                    model.transform.localRotation = Quaternion.Euler(0f, 180f, 0f);
                    model.transform.localScale = Vector3.one * scaleFactor;
                    model.transform.localPosition = new Vector3(
                        bounds.center.x * scaleFactor,
                        -bounds.min.y * scaleFactor,
                        bounds.max.z * scaleFactor + 0.05f
                    );

                    var solidBox = holder.AddComponent<BoxCollider>();
                    solidBox.center = new Vector3(0f, bounds.size.y * scaleFactor * 0.5f, bounds.size.z * scaleFactor * 0.5f + 0.05f);
                    solidBox.size = new Vector3(
                        Mathf.Max(0.8f, bounds.size.x * scaleFactor),
                        Mathf.Max(1.6f, bounds.size.y * scaleFactor),
                        Mathf.Max(0.6f, bounds.size.z * scaleFactor)
                    );
                }

                foreach (string fallbackChild in new[] { "StoneRelief", "StonePlinth", "StoneAltarPedestal", "StoneLambCrest", "DifficultyStatue", "DifficultyOrb" })
                {
                    var child = diffGo.transform.Find(fallbackChild);
                    if (child != null) child.gameObject.SetActive(false);
                }
            }
            catch (Exception ex)
            {
                Log($"[ZombiesEngine] TryAttachHostDifficultyVisual note: {ex.Message}");
            }
        }

        private static void TryAttachHostLuckyDogVisual(GameObject boxGo)
        {
            if (boxGo == null) return;
            try
            {
                var oldLamb = boxGo.transform.Find("LuckyLamb");
                if (oldLamb != null)
                {
                    UnityEngine.Object.Destroy(oldLamb.gameObject);
                }

                if (CachedLuckyDogTemplate == null) return;

                Transform boxVis = boxGo.transform.Find("BoxVisual") ?? boxGo.transform;
                if (boxGo.transform.Find("LuckyDog") != null || boxVis.Find("LuckyDog") != null) return;

                var luckyDog = UnityEngine.Object.Instantiate(CachedLuckyDogTemplate, boxVis, false);
                luckyDog.name = "LuckyDog";
                luckyDog.transform.localPosition = CachedLuckyRelPos;
                luckyDog.transform.localRotation = CachedLuckyRelRot * Quaternion.Euler(0f, 180f, 0f);
                luckyDog.transform.localScale = CachedLuckyRelScale;
                luckyDog.SetActive(true);

                var childSmrs = luckyDog.GetComponentsInChildren<SkinnedMeshRenderer>(true);
                if (childSmrs != null)
                {
                    for (int s = 0; s < childSmrs.Length; s++)
                    {
                        if (childSmrs[s] != null) childSmrs[s].updateWhenOffscreen = true;
                    }
                }

                var rs = luckyDog.GetComponentsInChildren<Renderer>(true);
                if (rs != null && rs.Length > 0)
                {
                    Bounds dogBounds;
                    bool hasBounds = TryEncapsulateRenderers(rs, configureLuckyRenderer: true, out dogBounds);

                    if (hasBounds && dogBounds.size.y > 0.05f)
                    {
                        // Doghouse doorway (Sker_Prop_Lamb_Box_Chapel_Door) is 1.11m tall; scale Lucky to 0.86m so his head clears the lintel.
                        float scaleFactor = Mathf.Clamp(0.86f / dogBounds.size.y, 0.45f, 0.72f);
                        luckyDog.transform.localScale = CachedLuckyRelScale * scaleFactor;
                        hasBounds = TryEncapsulateRenderers(rs, configureLuckyRenderer: false, out dogBounds);
                    }

                    if (hasBounds)
                    {
                        Vector3 desiredCenter = boxGo.transform.position + boxGo.transform.forward * 1.65f;
                        float targetFloorY = boxGo.transform.position.y + 0.04f;
                        luckyDog.transform.position += new Vector3(
                            desiredCenter.x - dogBounds.center.x,
                            targetFloorY - dogBounds.min.y,
                            desiredCenter.z - dogBounds.center.z
                        );
                    }
                }
            }
            catch (Exception ex)
            {
                Log($"[ZombiesEngine] TryAttachHostLuckyDogVisual note: {ex.Message}");
            }
        }

        private static bool TryEncapsulateRenderers(Renderer[] renderers, bool configureLuckyRenderer, out Bounds bounds)
        {
            bounds = default;
            if (renderers == null || renderers.Length == 0) return false;
            bool hasBounds = false;
            for (int r = 0; r < renderers.Length; r++)
            {
                var rend = renderers[r];
                if (rend == null) continue;
                if (configureLuckyRenderer)
                {
                    rend.enabled = true;
                    rend.lightProbeUsage = LightProbeUsage.Off;
                    rend.reflectionProbeUsage = ReflectionProbeUsage.Off;
                }
                if (!hasBounds)
                {
                    bounds = rend.bounds;
                    hasBounds = true;
                }
                else
                {
                    bounds.Encapsulate(rend.bounds);
                }
            }
            return hasBounds;
        }

        private static bool TryComputeLocalPartsBounds(List<WeaponMeshPart> parts, out Bounds localBounds)
        {
            localBounds = default;
            if (parts == null || parts.Count == 0) return false;
            bool any = false;
            for (int i = 0; i < parts.Count; i++)
            {
                var p = parts[i];
                if (p == null || p.Mesh == null) continue;
                var mb = p.Mesh.bounds;
                Vector3 c = mb.center;
                Vector3 e = mb.extents;
                for (int ix = -1; ix <= 1; ix += 2)
                {
                    for (int iy = -1; iy <= 1; iy += 2)
                    {
                        for (int iz = -1; iz <= 1; iz += 2)
                        {
                            Vector3 corner = new Vector3(c.x + ix * e.x, c.y + iy * e.y, c.z + iz * e.z);
                            Vector3 scaled = Vector3.Scale(corner, p.LocalScale);
                            Vector3 pt = p.LocalPosition + (p.LocalRotation * scaled);
                            if (!any)
                            {
                                localBounds = new Bounds(pt, Vector3.zero);
                                any = true;
                            }
                            else
                            {
                                localBounds.Encapsulate(pt);
                            }
                        }
                    }
                }
            }
            return any;
        }

        public static void RegisterSpawner(Vector3 position)
        {
            SpawnPoints.Add(position);
            ZoneSpawners.Add(new ZoneSpawner { Position = position, ZoneId = 0, GameObject = null });
        }

        public static void RegisterSpawner(GameObject spawnerGo, int zoneId)
        {
            if (spawnerGo == null) return;
            SpawnPoints.Add(spawnerGo.transform.position);
            ZoneSpawners.Add(new ZoneSpawner
            {
                Position = spawnerGo.transform.position,
                ZoneId = zoneId,
                GameObject = spawnerGo
            });

            try
            {
                var wp = spawnerGo.GetComponent<WaveSpawnpoint>();
                if (wp == null) wp = spawnerGo.AddComponent<WaveSpawnpoint>();
                wp.AreaID = zoneId;
                wp.Active = UnlockedZones.Contains(zoneId);
                if (!NativeSpawnpoints.Contains(wp))
                {
                    NativeSpawnpoints.Add(wp);
                }
            }
            catch (Exception ex)
            {
                Log($"[ZombiesEngine] WaveSpawnpoint attach warning on {spawnerGo.name}: {ex.Message}");
            }
        }

        public static void ActivateNativeWaves()
        {
            _wavesActivated = true;
            _noEnemyTimer = 0f;
            _waveSyncTimer = 0f;

            try
            {
                var waves = GlobalWaveManager.Instance;
                if (waves == null)
                {
                    Log("[ZombiesEngine] GlobalWaveManager.Instance is null; fallback spawning will handle waves.");
                    return;
                }

                try { waves.ClearWaveAreas(); } catch { }

                for (int i = 0; i < NativeSpawnpoints.Count; i++)
                {
                    var wp = NativeSpawnpoints[i];
                    if (wp == null) continue;
                    wp.Active = UnlockedZones.Contains(wp.AreaID);
                    try { waves.AddSpawnpoint(wp); } catch { }
                }

                SyncPlayerWaveAreas();
                ApplyDifficultyToLiveGame();
                InitializeWeaponCacheRotation();

                waves.CanStartWaves = true;
                waves.SpawnStandardEnemies = true;
                waves.SpawnEliteEnemies = GetCurrentRound() >= 5;
                try { waves.PauseSpawn(false); } catch { }

                int curRound = waves.GetCurrentRound();
                if (curRound <= 0)
                {
                    try { waves.StartRound(1); } catch { }
                }

                var suspended = RuntimeMapEditor.ConsumeSuspendedNpcs();
                if (suspended != null && suspended.Count > 0)
                {
                    var activeScene = UnityEngine.SceneManagement.SceneManager.GetActiveScene();
                    int reactivated = 0;
                    for (int i = 0; i < suspended.Count; i++)
                    {
                        var npcGo = suspended[i];
                        if (npcGo == null) continue;
                        var npc = npcGo.GetComponent<UnitNPC>();
                        if (npc == null || npc.IsDead()) continue;
                        if (RuntimeMapEditor.IsBossOrSpecialNpc(npc) || RuntimeMapEditor.IsForbiddenHazardOrStationaryNpc(npc))
                        {
                            RuntimeMapEditor.DeactivateForbiddenNpc(npc);
                            continue;
                        }

                        Vector3 pt = PickUnlockedSpawnPoint();
                        NavMeshHit navHit;
                        if (NavMesh.SamplePosition(pt, out navHit, 8.0f, NavMesh.AllAreas))
                        {
                            pt = navHit.position;
                        }
                        try
                        {
                            if (npcGo.transform.parent != null)
                            {
                                npcGo.transform.SetParent(null, true);
                            }
                            if (activeScene.IsValid() && npcGo.scene != activeScene)
                            {
                                UnityEngine.SceneManagement.SceneManager.MoveGameObjectToScene(npcGo, activeScene);
                            }
                        }
                        catch { }
                        npcGo.transform.position = pt;
                        npcGo.SetActive(true);
                        var agent = npcGo.GetComponent<NavMeshAgent>();
                        if (agent != null && agent.enabled)
                        {
                            try { agent.Warp(pt); } catch { }
                        }
                        reactivated++;
                    }
                    if (reactivated > 0)
                    {
                        _round1HadLiveEnemy = true;
                        Log($"[ZombiesEngine] Reactivated and warped {reactivated} initial Round 1 NPC(s) to unlocked Zone 0 spawners.");
                    }
                }

                EnsureLiveNpcsVisibleAndInBounds();

                Round = GetCurrentRound();
                Log($"[ZombiesEngine] Native GlobalWaveManager activated! Round={Round}, Spawnpoints={NativeSpawnpoints.Count}, UnlockedZones={string.Join(",", UnlockedZones)}");
            }
            catch (Exception ex)
            {
                Log($"[ZombiesEngine] ActivateNativeWaves error: {ex.Message}");
            }
        }

        private static Vector3 GetPlayerOrSpawnPos(out UnitPlayer player, out GameObject playerGo)
        {
            player = null;
            playerGo = null;
            try
            {
                if (RuntimeMapEditor.IsPlayerReady(out player) && player != null)
                {
                    playerGo = player.gameObject;
                    return player.transform.position;
                }
            }
            catch { }
            return new Vector3(0f, 1.0f, 3.5f);
        }

        private static float ScoreSpawnerDistance(Vector3 spawnerPos, Vector3 refPos)
        {
            float dx = spawnerPos.x - refPos.x;
            float dz = spawnerPos.z - refPos.z;
            float horiz = Mathf.Sqrt(dx * dx + dz * dz);
            float vert = Mathf.Abs(spawnerPos.y - refPos.y) * 2.5f;
            return horiz + vert;
        }

        private static void SyncPlayerWaveAreas()
        {
            try
            {
                UnitPlayer player;
                GameObject playerGo;
                Vector3 playerPos = GetPlayerOrSpawnPos(out player, out playerGo);

                // Score all unlocked native spawnpoints by distance to the player
                var unlocked = new List<KeyValuePair<WaveSpawnpoint, float>>();
                for (int i = 0; i < NativeSpawnpoints.Count; i++)
                {
                    var wp = NativeSpawnpoints[i];
                    if (wp == null) continue;
                    if (!UnlockedZones.Contains(wp.AreaID))
                    {
                        wp.Active = false;
                        continue;
                    }
                    float score = ScoreSpawnerDistance(wp.transform.position, playerPos);
                    unlocked.Add(new KeyValuePair<WaveSpawnpoint, float>(wp, score));
                }

                unlocked.Sort((a, b) => a.Value.CompareTo(b.Value));

                var activeZones = new HashSet<int>();
                for (int i = 0; i < unlocked.Count; i++)
                {
                    var wp = unlocked[i].Key;
                    float score = unlocked[i].Value;
                    bool enable = (i < 4) && (i < 2 || score <= 34f);
                    wp.Active = enable;
                    if (enable)
                    {
                        activeZones.Add(wp.AreaID);
                    }
                }

                var waves = GlobalWaveManager.Instance;
                if (waves == null) return;

                if (activeZones.Count == 0 && unlocked.Count > 0)
                {
                    unlocked[0].Key.Active = true;
                    activeZones.Add(unlocked[0].Key.AreaID);
                }

                foreach (int z in UnlockedZones)
                {
                    if (activeZones.Contains(z))
                    {
                        if (playerGo != null)
                        {
                            try { waves.EnterAreaTrigger(z, playerGo); } catch { }
                        }
                        try { waves.EnterArea(z); } catch { }
                    }
                    else
                    {
                        if (playerGo != null)
                        {
                            try { waves.ExitAreaTrigger(z, playerGo); } catch { }
                        }
                        try { waves.ExitArea(z); } catch { }
                    }
                }
            }
            catch { }
        }

        public static void UnlockZone(int zoneId)
        {
            if (zoneId < 0) return;
            bool newlyUnlocked = UnlockedZones.Add(zoneId);
            SyncPlayerWaveAreas();
            if (newlyUnlocked)
            {
                Log($"[ZombiesEngine] Unlocked Zone {zoneId} for enemy spawning.");
            }
        }

        public static void ShowBanner(string text, float duration)
        {
            _bannerMessage = text;
            _bannerTimer = duration;
        }

        public static void Update()
        {
            if (!Active) return;

            if (_bannerTimer > 0f) _bannerTimer -= Time.deltaTime;

            if (Time.frameCount % 10 == 0)
            {
                Points = GetPoints();
                Round = GetCurrentRound();
            }

            CheckInteractionRaycast();
            UpdateDoorSwings();
            UpdateWeaponCache();
            UpdateEasterEgg();
            UpdateWaveSpawning();
        }

        private static Vector3 GetInteractiveTargetPoint(ZombiesInteractive item)
        {
            if (item == null || item.Object == null) return Vector3.zero;
            if (item.Collider != null)
            {
                return item.Collider.bounds.center;
            }
            if (string.Equals(item.Kind, "WeaponBuy", StringComparison.OrdinalIgnoreCase))
            {
                return item.Object.transform.position + item.Object.transform.forward * 0.25f;
            }
            return item.Object.transform.position + Vector3.up * 1.0f;
        }

        private static bool IsOnFrontSideOfStation(Vector3 eyePos, ZombiesInteractive item)
        {
            if (item == null || item.Object == null) return false;
            if (IsDoorKind(item.Kind) || string.Equals(item.Kind, "EasterEgg", StringComparison.OrdinalIgnoreCase))
            {
                return true;
            }

            Vector3 fwd = item.Object.transform.forward;
            fwd.y = 0f;
            if (fwd.sqrMagnitude <= 0.0001f) return true;
            fwd.Normalize();

            Vector3 toEye = eyePos - item.Object.transform.position;
            toEye.y = 0f;
            if (toEye.sqrMagnitude <= 0.0001f) return true;
            return Vector3.Dot(toEye.normalized, fwd) >= 0.02f;
        }

        private static bool HasUnobstructedLineOfSight(Vector3 eyePos, ZombiesInteractive item)
        {
            if (item == null || item.Object == null) return false;
            Vector3 targetPt = GetInteractiveTargetPoint(item);
            Vector3 delta = targetPt - eyePos;
            float dist = delta.magnitude;
            if (dist <= 0.15f) return true;

            Vector3 dir = delta / dist;
            UnitPlayer localPlayer;
            Transform playerTf = RuntimeMapEditor.IsPlayerReady(out localPlayer) && localPlayer != null ? localPlayer.transform : null;

            RaycastHit[] hits = Physics.RaycastAll(eyePos, dir, dist, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore);
            if (hits != null)
            {
                for (int i = 0; i < hits.Length; i++)
                {
                    var h = hits[i];
                    var col = h.collider;
                    if (col == null) continue;
                    if (col == item.Collider) continue;

                    Transform tf = col.transform;
                    if (tf == item.Object.transform || tf.IsChildOf(item.Object.transform) || item.Object.transform.IsChildOf(tf)) continue;
                    if (playerTf != null && (tf == playerTf || tf.IsChildOf(playerTf))) continue;
                    if (col.GetComponentInParent<UnitNPC>() != null) continue;

                    if (string.Equals(item.Kind, "EasterEgg", StringComparison.OrdinalIgnoreCase) &&
                        Vector3.Distance(h.point, targetPt) <= 1.6f)
                    {
                        continue;
                    }

                    if (h.distance < dist - 0.18f)
                    {
                        return false;
                    }
                }
            }
            return true;
        }

        private static void CheckInteractionRaycast()
        {
            Camera cam = Camera.main;
            if (cam == null) return;

            Vector3 eyePos = cam.transform.position;
            ZombiesInteractive nearest = null;
            float nearestDist = 3.6f;

            Ray ray = new Ray(eyePos, cam.transform.forward);
            RaycastHit hit;
            if (Physics.Raycast(ray, out hit, 3.8f, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore))
            {
                for (var i = 0; i < Interactives.Count; i++)
                {
                    var item = Interactives[i];
                    if (item.Object == null || item.Opened) continue;
                    if (ShouldSkipEasterEggHover(item)) continue;
                    if (hit.collider != null && (hit.collider == item.Collider || hit.collider.transform.IsChildOf(item.Object.transform)))
                    {
                        if (IsOnFrontSideOfStation(eyePos, item) && HasUnobstructedLineOfSight(eyePos, item))
                        {
                            nearest = item;
                            break;
                        }
                    }
                }
            }

            if (nearest == null)
            {
                for (var i = 0; i < Interactives.Count; i++)
                {
                    var item = Interactives[i];
                    if (item.Object == null || item.Opened) continue;
                    if (ShouldSkipEasterEggHover(item)) continue;
                    Vector3 targetPt = GetInteractiveTargetPoint(item);
                    float dist = Vector3.Distance(eyePos, targetPt);
                    if (dist < nearestDist)
                    {
                        Vector3 dir = (targetPt - eyePos).normalized;
                        if (Vector3.Dot(cam.transform.forward, dir) > 0.4f &&
                            IsOnFrontSideOfStation(eyePos, item) &&
                            HasUnobstructedLineOfSight(eyePos, item))
                        {
                            nearest = item;
                            nearestDist = dist;
                        }
                    }
                }
            }

            _currentHovered = nearest;

            if (_currentHovered != null)
            {
                if (Input.GetKeyDown(KeyCode.F))
                {
                    PerformInteraction(_currentHovered);
                }
            }
        }

        private static void PerformInteraction(ZombiesInteractive item)
        {
            if (item == null || item.Opened) return;

            switch (item.Kind.ToLowerInvariant())
            {
                case "door":
                case "debris":
                case "barrier":
                    if (IsMausoleumCryptGate(item))
                    {
                        PlaySound(220f, 0.25f);
                        ShowBanner("SEALED BY SAINT BLODWEN! UNSEAL THE MAUSOLEUM AT THE TOP OF THE STAIRS!", 3.5f);
                        return;
                    }
                    if (TryDeductPoints(item.Cost))
                    {
                        item.Opened = true;
                        OpenDoor(item);
                        ShowBanner($"{item.Name.ToUpperInvariant()} OPENED!", 2.5f);
                    }
                    break;

                case "weaponbuy":
                    if (TryDeductPoints(item.Cost))
                    {
                        EquipWeapon(item.AssetKey, item.Name);
                        ShowBanner($"PURCHASED {item.Name.ToUpperInvariant()}!", 2.0f);
                    }
                    break;

                case "perk":
                case "perkstation":
                    if (!PowerOn)
                    {
                        ShowBanner("POWER MUST BE ACTIVATED FIRST!", 2.0f);
                        PlaySound(220f, 0.2f);
                        return;
                    }
                    BuyElixir(item);
                    break;

                case "lifetoken":
                    BuyLifeToken(item);
                    break;

                case "ammocrate":
                    BuyAmmoRefill(item);
                    break;

                case "powerswitch":
                    if (!PowerOn)
                    {
                        ActivatePower();
                    }
                    else
                    {
                        ShowBanner("MASTER GENERATOR ALREADY ACTIVE", 1.5f);
                    }
                    break;

                case "weaponcache":
                case "mysterybox":
                    if (!IsWeaponCacheActiveAt(item))
                    {
                        ShowBanner("LUCKY IS AT ANOTHER LOCATION!", 2.0f);
                        PlaySound(220f, 0.2f);
                        return;
                    }
                    if (!PowerOn)
                    {
                        ShowBanner("POWER MUST BE ACTIVATED FIRST!", 2.0f);
                        PlaySound(220f, 0.2f);
                        return;
                    }
                    if (_boxRolling) return;
                    if (_boxPickupTimer > 0f && _activeWeaponCacheBox == item)
                    {
                        EquipWeaponData(_boxRolledItem, _boxRolledKey, _boxRolledDisplayName);
                        ShowBanner($"EQUIPPED {_boxRolledDisplayName.ToUpperInvariant()}!", 2.5f);
                        _boxPickupTimer = 0f;
                        _boxRolledItem = null;
                        _boxRolledKey = string.Empty;
                        _boxRolledDisplayName = string.Empty;
                        DestroyBoxPreview();
                        if (_boxUsesRemaining <= 0)
                        {
                            RotateWeaponCacheBox();
                        }
                        return;
                    }
                    if (TryDeductPoints(item.Cost))
                    {
                        StartWeaponCacheRoll(item);
                    }
                    break;

                case "supercharger":
                    if (!PowerOn)
                    {
                        ShowBanner("POWER MUST BE ACTIVATED FIRST!", 2.0f);
                        PlaySound(220f, 0.2f);
                        return;
                    }
                    SuperchargeCurrentWeapon(item.Cost > 0 ? item.Cost : 2500);
                    break;

                case "difficulty":
                    CycleSelectedDifficultyMode(true);
                    ShowBanner($"RITUAL DIFFICULTY: {GetSelectedDifficultyLabel().ToUpperInvariant()}", 3.0f);
                    PlaySound(660f, 0.4f);
                    break;
                case "easteregg":
                    InteractWithEasterEgg(item);
                    break;
            }
        }

        public static bool ShouldSuppressRoundWaveDeathCount()
        {
            if (!Active) return false;
            return _mausoleumLockdownActive || _naveBossActive || _cryptRelicAmbushTimer > 0f || !string.IsNullOrEmpty(_activeSoulKey);
        }

        private static void ClearRitualAmbushZombies()
        {
            for (int i = RitualAmbushZombies.Count - 1; i >= 0; i--)
            {
                var z = RitualAmbushZombies[i];
                if (z != null)
                {
                    try { UnityEngine.Object.Destroy(z); } catch { }
                }
            }
            RitualAmbushZombies.Clear();
            RitualAmbushNpcIds.Clear();
        }

        private static string GetRelicIndexSuffix(string name)
        {
            if (string.IsNullOrEmpty(name)) return string.Empty;
            int idx = name.LastIndexOf('_');
            if (idx >= 0 && idx + 1 < name.Length)
            {
                return name.Substring(idx + 1).Trim();
            }
            return string.Empty;
        }

        private static bool ShouldSkipEasterEggHover(ZombiesInteractive item)
        {
            if (item == null || string.IsNullOrEmpty(item.Name)) return false;
            var name = item.Name;
            if (name.StartsWith("Sker_EE_Skull_", StringComparison.OrdinalIgnoreCase))
            {
                return true;
            }
            if (name.StartsWith("Sker_EE_CageSwitch_", StringComparison.OrdinalIgnoreCase))
            {
                return _unlockedCryptCages.Contains(GetRelicIndexSuffix(name));
            }
            if (name.StartsWith("Sker_EE_CryptRelic_", StringComparison.OrdinalIgnoreCase))
            {
                return _collectedCryptRelics.Contains(name);
            }
            if (name.StartsWith("Sker_EE_Trial_", StringComparison.OrdinalIgnoreCase))
            {
                return _mainQuestStage < 5 || _shotLambSkulls.Count < 4 || _completedLowerTrials.Contains(name);
            }
            if (name.StartsWith("Sker_EE_GodKillerTomb_", StringComparison.OrdinalIgnoreCase))
            {
                return _mainQuestStage < 5 || _completedLowerTrials.Count < 3 || _godKillerClaimed;
            }
            return false;
        }

        private static bool IsMausoleumCryptGate(ZombiesInteractive item)
        {
            if (item == null) return false;
            return (item.Name != null && item.Name.IndexOf("MausoleumCrypt", StringComparison.OrdinalIgnoreCase) >= 0) ||
                   (item.Object != null && item.Object.name.IndexOf("MausoleumCrypt", StringComparison.OrdinalIgnoreCase) >= 0);
        }

        private static void OpenMausoleumCryptGate()
        {
            for (var i = 0; i < Interactives.Count; i++)
            {
                var it = Interactives[i];
                if (it != null && !it.Opened && IsMausoleumCryptGate(it))
                {
                    it.Opened = true;
                    OpenDoor(it);
                }
            }
        }

        private static Vector3 FindNaveAltarPosition()
        {
            for (int i = 0; i < Interactives.Count; i++)
            {
                var it = Interactives[i];
                if (it != null && it.Object != null && it.Name != null &&
                    it.Name.StartsWith("Sker_EE_NaveAltar_", StringComparison.OrdinalIgnoreCase))
                {
                    return it.Object.transform.position;
                }
            }
            return GetPlayerOrSpawnPos(out _, out _);
        }

        private static void SpawnMoonlitNaveEndBoss(Vector3 altarPos)
        {
            if (_activeEndBossObject != null)
            {
                try { UnityEngine.Object.Destroy(_activeEndBossObject); } catch { }
                _activeEndBossObject = null;
            }

            GameObject templateObj = BossTemplate != null ? BossTemplate : ZombieTemplate;
            if (templateObj == null) return;

            Vector3 spawnCenter = altarPos + new Vector3(UnityEngine.Random.Range(-3.5f, 3.5f), 0f, UnityEngine.Random.Range(-3.5f, 3.5f));
            var clone = SpawnConfiguredZombieFromTemplate(templateObj, spawnCenter, 1.5f);
            if (clone == null) return;

            clone.name = "Sker_ChoirMaster_EndBoss";
            _activeEndBossObject = clone;
            _currentBossPhaseHp = _maxBossPhaseHp;
            _bossDirectHitCooldown = 0f;
            _lastObservedBossNativeHp = _maxBossPhaseHp;
            try
            {
                var bh = clone.GetComponent<UnitHealth>();
                if (bh != null)
                {
                    bh.SetInvincible(false);
                    bh.SetInvincibleInternal(false);
                    float nh = bh.GetHealth();
                    if (nh > 1f) _lastObservedBossNativeHp = nh;
                }
            }
            catch { }

            try
            {
                var auraGo = new GameObject("ChoirMasterCrimsonAura");
                auraGo.transform.SetParent(clone.transform, false);
                auraGo.transform.localPosition = new Vector3(0f, 1.4f, 0f);
                var light = auraGo.AddComponent<Light>();
                light.type = LightType.Point;
                light.color = new Color(1.0f, 0.10f, 0.12f);
                light.intensity = 6.5f;
                light.range = 7.0f;
                light.shadows = LightShadows.None;
            }
            catch { }
        }

        private static void CompleteNaveBossEncounter()
        {
            _naveBossActive = false;
            _naveBossPhasesRemaining = 0;
            if (_activeEndBossObject != null)
            {
                try { UnityEngine.Object.Destroy(_activeEndBossObject); } catch { }
                _activeEndBossObject = null;
            }
            ClearRitualAmbushZombies();
            _mainQuestStage = 5;
            AddPoints(5000);
            PlayTaskCompleteSound(true);
            ShowBanner("THE FIRST CHOIR IS SILENCED! +£5000", 6.5f);
            for (var i = 0; i < Interactives.Count; i++)
            {
                var it = Interactives[i];
                if (it != null && it.Name != null &&
                    it.Name.StartsWith("Sker_EE_NaveAltar_", StringComparison.OrdinalIgnoreCase))
                {
                    SetEasterEggOrbColor(it.Object, new Color(0.25f, 1f, 0.45f));
                }
            }
        }

        private static void UpdateEasterEgg()
        {
            for (int i = 0; i < Interactives.Count; i++)
            {
                var it = Interactives[i];
                if (it == null || it.Object == null || it.Name == null) continue;
                if (!it.Name.StartsWith("Sker_EE_Skull_", StringComparison.OrdinalIgnoreCase)) continue;
                if (_shotLambSkulls.Contains(it.Name)) continue;
                var pivot = it.Object.transform.Find("DollSwingPivot");
                if (pivot != null)
                {
                    pivot.localRotation = Quaternion.Euler(
                        Mathf.Sin(Time.time * 2.35f + i * 1.7f) * 12f,
                        0f,
                        Mathf.Cos(Time.time * 1.85f + i * 1.1f) * 6f);
                }

                // Secret proximity cue: native Sker perk/secret chime when the player is near an unshot doll.
                try
                {
                    Vector3 playerPos = GetPlayerOrSpawnPos(out _, out _);
                    if (Vector3.Distance(playerPos, it.Object.transform.position) < 9f)
                    {
                        float last;
                        if (!_dollSecretLastPlay.TryGetValue(it.Name, out last) || Time.time - last > 14f)
                        {
                            _dollSecretLastPlay[it.Name] = Time.time;
                            CacheNativeSkerAudioEvents();
                            var evt = !_sfxPerkActivated.IsNull ? _sfxPerkActivated : (!_sfxRoundComplete.IsNull ? _sfxRoundComplete : _sfxSubtaskComplete);
                            if (!evt.IsNull) RuntimeManager.PlayOneShot(evt, it.Object.transform.position);
                            else PlayProceduralTone(1046.5f, 0.6f, true);
                        }
                    }
                }
                catch { }
            }

            CheckShootableLambSkulls();

            if (_cryptRelicAmbushTimer > 0f)
            {
                _cryptRelicAmbushTimer -= Time.deltaTime;
                if (_cryptRelicAmbushTimer <= 0f)
                {
                    _cryptRelicAmbushTimer = 0f;
                    if (!_mausoleumLockdownActive && !_naveBossActive && string.IsNullOrEmpty(_activeSoulKey))
                    {
                        ClearRitualAmbushZombies();
                    }
                }
            }

            if (_mausoleumLockdownActive)
            {
                _mausoleumLockdownTimer -= Time.deltaTime;
                if (_mausoleumLockdownTimer <= 0f)
                {
                    _mausoleumLockdownActive = false;
                    _mausoleumLockdownTimer = 0f;
                    ClearRitualAmbushZombies();
                    _mainQuestStage = 3;
                    OpenMausoleumCryptGate();
                    ShowBanner("MAUSOLEUM UNSEALED! DESCEND AND RECOVER THE 3 SACRED RELICS FROM THE CRYPT!", 6.0f);
                    PlayTaskCompleteSound(true);
                    for (var i = 0; i < Interactives.Count; i++)
                    {
                        var it = Interactives[i];
                        if (it != null && it.Name != null &&
                            it.Name.StartsWith("Sker_EE_MausoleumSeal_", StringComparison.OrdinalIgnoreCase))
                        {
                            SetEasterEggOrbColor(it.Object, new Color(0.25f, 1f, 0.45f));
                        }
                        else if (it != null && it.Name != null &&
                                 it.Name.StartsWith("Sker_EE_CryptRelic_", StringComparison.OrdinalIgnoreCase))
                        {
                            SetEasterEggOrbColor(it.Object, new Color(1.0f, 0.85f, 0.25f));
                        }
                    }
                }
            }

            if (_naveBossActive)
            {
                if (_bossDirectHitCooldown > 0f) _bossDirectHitCooldown -= Time.deltaTime;

                bool bossDead = _activeEndBossObject == null || !_activeEndBossObject.activeInHierarchy;
                UnitNPC bossNpc = !bossDead ? _activeEndBossObject.GetComponent<UnitNPC>() : null;
                if (!bossDead && bossNpc != null && bossNpc.IsDead()) bossDead = true;

                if (!bossDead)
                {
                    try
                    {
                        var bossHealth = _activeEndBossObject.GetComponent<UnitHealth>();
                        if (bossHealth != null)
                        {
                            bossHealth.SetInvincible(false);
                            bossHealth.SetInvincibleInternal(false);
                            float curNativeHp = bossHealth.GetHealth();
                            if (_lastObservedBossNativeHp > 0f && curNativeHp < _lastObservedBossNativeHp - 0.5f)
                            {
                                _currentBossPhaseHp -= (_lastObservedBossNativeHp - curNativeHp);
                            }
                            _lastObservedBossNativeHp = curNativeHp;
                        }

                        if (RuntimeMapEditor.IsPlayerReady(out var player) && player != null)
                        {
                            Vector3 pPos = player.transform.position;
                            Vector3 bPos = _activeEndBossObject.transform.position;
                            float dx = bPos.x - pPos.x;
                            float dz = bPos.z - pPos.z;
                            float horiz = Mathf.Sqrt(dx * dx + dz * dz);
                            if (horiz > 24f || Mathf.Abs(bPos.y - pPos.y) > 5.0f)
                            {
                                Vector3 warpPt = FindNaveAltarPosition() + new Vector3(UnityEngine.Random.Range(-3f, 3f), 0f, UnityEngine.Random.Range(-3f, 3f));
                                if (NavMesh.SamplePosition(warpPt, out var navHit, 8.0f, NavMesh.AllAreas))
                                {
                                    warpPt = navHit.position;
                                }
                                _activeEndBossObject.transform.position = warpPt;
                                var bossAgent = _activeEndBossObject.GetComponent<NavMeshAgent>();
                                if (bossAgent != null && bossAgent.enabled)
                                {
                                    bossAgent.Warp(warpPt);
                                }
                            }
                            var chaseAgent = _activeEndBossObject.GetComponent<NavMeshAgent>();
                            if (chaseAgent != null && chaseAgent.enabled && chaseAgent.isOnNavMesh)
                            {
                                chaseAgent.SetDestination(pPos);
                            }
                        }

                        if ((Input.GetMouseButtonDown(0) || (Input.GetMouseButton(0) && _bossDirectHitCooldown <= 0f)) && Camera.main != null)
                        {
                            var cam = Camera.main;
                            var ray = cam.ViewportPointToRay(new Vector3(0.5f, 0.5f, 0f));
                            bool hitBoss = false;

                            var rawHits = Physics.RaycastAll(ray, 65f, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Collide);
                            if (rawHits != null)
                            {
                                for (int h = 0; h < rawHits.Length; h++)
                                {
                                    var hc = rawHits[h].collider;
                                    if (hc != null && (hc.transform == _activeEndBossObject.transform || hc.transform.IsChildOf(_activeEndBossObject.transform)))
                                    {
                                        hitBoss = true;
                                        break;
                                    }
                                }
                            }

                            if (!hitBoss)
                            {
                                Vector3 targetCenter = _activeEndBossObject.transform.position + Vector3.up * 1.15f;
                                Vector3 toTarget = targetCenter - ray.origin;
                                float proj = Vector3.Dot(toTarget, ray.direction);
                                if (proj > 0f && proj < 40f)
                                {
                                    Vector3 closest = ray.origin + ray.direction * proj;
                                    if (Vector3.Distance(closest, targetCenter) <= 0.95f)
                                    {
                                        hitBoss = true;
                                    }
                                }
                            }

                            if (hitBoss)
                            {
                                _bossDirectHitCooldown = 0.11f;
                                _currentBossPhaseHp -= 85f;
                                if (bossHealth != null)
                                {
                                    float maxH = Mathf.Max(1f, bossHealth.GetMaxHealth());
                                    float dmg = Mathf.Max(1f, (85f / Mathf.Max(1f, _maxBossPhaseHp)) * maxH);
                                    bossHealth.Damage(dmg);
                                    _lastObservedBossNativeHp = bossHealth.GetHealth();
                                }
                            }
                        }

                        if (_currentBossPhaseHp <= 0f)
                        {
                            bossDead = true;
                        }
                    }
                    catch { }
                }

                if (bossDead)
                {
                    if (_activeEndBossObject != null)
                    {
                        try
                        {
                            var cols = _activeEndBossObject.GetComponentsInChildren<Collider>(true);
                            for (int c = 0; c < cols.Length; c++)
                            {
                                if (cols[c] != null) cols[c].enabled = false;
                            }
                            UnityEngine.Object.Destroy(_activeEndBossObject, 2.0f);
                        }
                        catch { }
                        _activeEndBossObject = null;
                    }

                    _naveBossPhasesRemaining--;
                    if (_naveBossPhasesRemaining <= 0)
                    {
                        CompleteNaveBossEncounter();
                    }
                    else
                    {
                        AddPoints(500);
                        PlayTaskCompleteSound(false);
                        ShowBanner($"CHOIR MASTER PHASE BROKEN! ({_naveBossPhasesRemaining}/{_naveBossMaxPhases} REMAINING)", 3.0f);
                        SpawnMoonlitNaveEndBoss(FindNaveAltarPosition());
                    }
                }
            }

            UpdateEasterEggAmbushSpawning();
        }

        private static void CheckShootableLambSkulls()
        {
            if (_mainQuestStage < 5 || _shotLambSkulls.Count >= 4) return;
            if (!Input.GetMouseButtonDown(0)) return;
            var cam = Camera.main;
            if (cam == null) return;

            var ray = cam.ViewportPointToRay(new Vector3(0.5f, 0.5f, 0f));
            var rawHits = Physics.RaycastAll(ray, 95f, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Collide);
            if (rawHits == null || rawHits.Length == 0) return;

            var hits = new List<RaycastHit>(rawHits.Length);
            for (int i = 0; i < rawHits.Length; i++) hits.Add(rawHits[i]);
            hits.Sort((a, b) => a.distance.CompareTo(b.distance));

            for (int h = 0; h < hits.Count; h++)
            {
                var hit = hits[h];
                if (hit.collider == null) continue;

                for (var i = 0; i < Interactives.Count; i++)
                {
                    var item = Interactives[i];
                    if (item == null || item.Object == null || item.Name == null) continue;
                    if (!item.Name.StartsWith("Sker_EE_Skull_", StringComparison.OrdinalIgnoreCase)) continue;
                    if (hit.collider == item.Collider || hit.collider.transform.IsChildOf(item.Object.transform))
                    {
                        if (_shotLambSkulls.Add(item.Name))
                        {
                            SetEasterEggOrbColor(item.Object, new Color(0.25f, 1f, 0.50f));
                            var pivot = item.Object.transform.Find("DollSwingPivot");
                            if (pivot != null) pivot.gameObject.SetActive(false);
                            var doll = item.Object.transform.Find("LambDollMesh");
                            if (doll != null) doll.gameObject.SetActive(false);
                            if (_shotLambSkulls.Count >= 4)
                            {
                                PlayTaskCompleteSound(true);
                                ShowBanner("AN ANCIENT HYMN ECHOES FROM THE CATACOMBS BELOW...", 4.5f);
                                for (var j = 0; j < Interactives.Count; j++)
                                {
                                    var trial = Interactives[j];
                                    if (trial != null && trial.Name != null &&
                                        trial.Name.StartsWith("Sker_EE_Trial_", StringComparison.OrdinalIgnoreCase))
                                    {
                                        SetEasterEggOrbColor(trial.Object, new Color(1f, 0.55f, 0.15f));
                                    }
                                }
                            }
                            else
                            {
                                PlayTaskCompleteSound(false);
                                ShowBanner($"CURSED LAMB DOLL SHATTERED ({_shotLambSkulls.Count}/4)", 3.0f);
                            }
                        }
                        return;
                    }
                }
            }
        }

        public static void OnEnemyKilledForEasterEgg(int npcInstanceId = 0)
        {
            if (!Active) return;
            if (npcInstanceId != 0 && !_creditedEasterEggDeadIds.Add(npcInstanceId)) return;

            if (!string.IsNullOrEmpty(_activeSoulKey))
            {
                _activeSoulKillsCurrent++;
                if (_activeSoulKillsCurrent >= _activeSoulKillsNeeded)
                {
                    var completedKey = _activeSoulKey;
                    _activeSoulKey = "";
                    _activeSoulKillsCurrent = 0;
                    _activeSoulKillsNeeded = 0;
                    ClearRitualAmbushZombies();

                    for (var i = 0; i < Interactives.Count; i++)
                    {
                        var it = Interactives[i];
                        if (it != null && string.Equals(it.Name, completedKey, StringComparison.OrdinalIgnoreCase))
                        {
                            SetEasterEggOrbColor(it.Object, new Color(0.25f, 1f, 0.45f));
                            break;
                        }
                    }

                    if (completedKey.StartsWith("Sker_EE_Siphon_", StringComparison.OrdinalIgnoreCase))
                    {
                        _chargedSiphons.Add(completedKey);
                        if (_chargedSiphons.Count >= 3)
                        {
                            _mainQuestStage = 2;
                            PlayTaskCompleteSound(true);
                            ShowBanner("BLOOD MACHINES FILLED! UNSEAL THE MAUSOLEUM OF SAINT BLODWEN!", 5.0f);
                        }
                        else
                        {
                            PlayTaskCompleteSound(false);
                            ShowBanner($"BLOOD MACHINE FILLED ({_chargedSiphons.Count}/3)", 3.5f);
                        }
                    }
                    else if (completedKey.StartsWith("Sker_EE_Trial_", StringComparison.OrdinalIgnoreCase))
                    {
                        _completedLowerTrials.Add(completedKey);
                        if (_completedLowerTrials.Count >= 3)
                        {
                            PlayTaskCompleteSound(true);
                            ShowBanner("THE TOMB OF SAINT BLODWEN OPENS...", 5.0f);
                            for (var j = 0; j < Interactives.Count; j++)
                            {
                                var tomb = Interactives[j];
                                if (tomb != null && tomb.Name != null &&
                                    tomb.Name.StartsWith("Sker_EE_GodKillerTomb_", StringComparison.OrdinalIgnoreCase))
                                {
                                    SetEasterEggOrbColor(tomb.Object, new Color(1f, 0.85f, 0.25f));
                                }
                            }
                        }
                        else
                        {
                            PlayTaskCompleteSound(false);
                            ShowBanner($"TRIAL OF THE QUIET ONES COMPLETE ({_completedLowerTrials.Count}/3)", 3.5f);
                        }
                    }
                }
            }
        }

        private static void InteractWithEasterEgg(ZombiesInteractive item)
        {
            if (item == null || string.IsNullOrEmpty(item.Name)) return;
            var name = item.Name;

            if (name.StartsWith("Sker_EE_Thurible_", StringComparison.OrdinalIgnoreCase))
            {
                if (_mainQuestStage == 0)
                {
                    _mainQuestStage = 1;
                    SetEasterEggOrbColor(item.Object, new Color(0.25f, 1f, 0.45f));
                    PlayTaskCompleteSound(true);
                    ShowBanner("LAMB ALTAR AWAKENED! FILL THE 3 BLOOD MACHINES!", 4.5f);
                }
                return;
            }

            if (name.StartsWith("Sker_EE_Siphon_", StringComparison.OrdinalIgnoreCase))
            {
                if (_mainQuestStage < 1)
                {
                    ShowBanner("AWAKEN THE LAMB ALTAR IN THE GRAND CRYPT FIRST.", 3.0f);
                    return;
                }
                if (_chargedSiphons.Contains(name) || !string.IsNullOrEmpty(_activeSoulKey))
                {
                    return;
                }
                _activeSoulKey = name;
                _activeSoulKillsCurrent = 0;
                _activeSoulKillsNeeded = 10;
                SetEasterEggOrbColor(item.Object, new Color(0.95f, 0.2f, 0.25f));
                PlaySound(620f, 0.4f);
                ShowBanner("BLOOD MACHINE ACTIVATED: HARVEST 10 QUIET ONES!", 4.0f);
                return;
            }

            if (name.StartsWith("Sker_EE_MausoleumSeal_", StringComparison.OrdinalIgnoreCase))
            {
                if (_mainQuestStage < 2)
                {
                    ShowBanner($"FILL ALL 3 BLOOD MACHINES FIRST ({_chargedSiphons.Count}/3).", 3.0f);
                    return;
                }
                if (_mainQuestStage >= 3 || _mausoleumLockdownActive)
                {
                    return;
                }
                _mausoleumLockdownActive = true;
                _mausoleumLockdownTimer = 40f;
                SetEasterEggOrbColor(item.Object, new Color(1f, 0.25f, 0.2f));
                PlaySound(440f, 0.7f);
                ShowBanner("MAUSOLEUM AMBUSH! SURVIVE FOR 40 SECONDS!", 5.0f);
                return;
            }

            if (name.StartsWith("Sker_EE_CageSwitch_", StringComparison.OrdinalIgnoreCase))
            {
                if (_mainQuestStage < 3)
                {
                    ShowBanner("UNSEAL THE MAUSOLEUM OF SAINT BLODWEN FIRST.", 3.0f);
                    return;
                }
                string suffix = GetRelicIndexSuffix(name);
                if (string.IsNullOrEmpty(suffix) || _unlockedCryptCages.Contains(suffix))
                {
                    return;
                }
                _unlockedCryptCages.Add(suffix);
                SetEasterEggOrbColor(item.Object, new Color(0.25f, 1f, 0.45f));
                if (item.Object != null)
                {
                    var lever = item.Object.transform.Find("SwitchLever");
                    if (lever != null) lever.localRotation = Quaternion.Euler(55f, 0f, 0f);
                }

                string targetRelicName = "Sker_EE_CryptRelic_" + suffix;
                for (int i = 0; i < Interactives.Count; i++)
                {
                    var relic = Interactives[i];
                    if (relic != null && string.Equals(relic.Name, targetRelicName, StringComparison.OrdinalIgnoreCase))
                    {
                        SetEasterEggOrbColor(relic.Object, new Color(1.0f, 0.85f, 0.25f));
                        if (relic.Object != null)
                        {
                            var cage = relic.Object.transform.Find("RelicCage");
                            if (cage != null) cage.localPosition += Vector3.up * 1.45f;
                        }
                        break;
                    }
                }

                PlayTaskCompleteSound(false);
                ShowBanner("RELIQUARY CAGE UNLOCKED! RECOVER THE SACRED RELIC INSIDE!", 4.0f);
                return;
            }

            if (name.StartsWith("Sker_EE_CryptRelic_", StringComparison.OrdinalIgnoreCase))
            {
                if (_mainQuestStage < 3)
                {
                    ShowBanner("UNSEAL THE MAUSOLEUM OF SAINT BLODWEN FIRST.", 3.0f);
                    return;
                }
                string suffix = GetRelicIndexSuffix(name);
                if (!string.IsNullOrEmpty(suffix) && !_unlockedCryptCages.Contains(suffix))
                {
                    PlaySound(220f, 0.3f);
                    ShowBanner("RELIQUARY CAGE LOCKED! PULL THE RELEASE LEVER IN THIS CRYPT WING FIRST!", 4.0f);
                    return;
                }
                if (_collectedCryptRelics.Contains(name))
                {
                    return;
                }
                _collectedCryptRelics.Add(name);
                SetEasterEggOrbColor(item.Object, new Color(0.25f, 1f, 0.45f));
                if (item.Object != null)
                {
                    var core = item.Object.transform.Find("RelicCore");
                    if (core != null) core.gameObject.SetActive(false);
                }

                _cryptRelicAmbushTimer = 14f;
                for (int k = 0; k < 3; k++)
                {
                    SpawnRitualAmbushZombie();
                }

                if (_collectedCryptRelics.Count >= 3)
                {
                    _mainQuestStage = 4;
                    PlayTaskCompleteSound(true);
                    ShowBanner("ALL SACRED RELICS RETRIEVED! ASCEND TO THE MOONLIT NAVE FOR THE FINAL RITUAL!", 6.0f);
                    for (var i = 0; i < Interactives.Count; i++)
                    {
                        var it = Interactives[i];
                        if (it != null && it.Name != null &&
                            it.Name.StartsWith("Sker_EE_NaveAltar_", StringComparison.OrdinalIgnoreCase))
                        {
                            SetEasterEggOrbColor(it.Object, new Color(0.45f, 0.85f, 1f));
                        }
                    }
                }
                else
                {
                    PlayTaskCompleteSound(false);
                    ShowBanner($"SACRED RELIC RETRIEVED ({_collectedCryptRelics.Count}/3)", 3.5f);
                }
                return;
            }

            if (name.StartsWith("Sker_EE_NaveAltar_", StringComparison.OrdinalIgnoreCase))
            {
                if (_mainQuestStage < 3)
                {
                    ShowBanner("UNSEAL THE MAUSOLEUM OF SAINT BLODWEN FIRST.", 3.0f);
                    return;
                }
                if (_mainQuestStage == 3)
                {
                    ShowBanner($"RECOVER ALL 3 SACRED RELICS IN THE LOWER CRYPT FIRST ({_collectedCryptRelics.Count}/3).", 3.5f);
                    return;
                }
                if (_mainQuestStage >= 5 || _naveBossActive)
                {
                    return;
                }
                _naveBossActive = true;
                _naveBossMaxPhases = 3;
                _naveBossPhasesRemaining = 3;
                _ambushSpawnTimer = 0.25f;
                SpawnMoonlitNaveEndBoss(item.Object != null ? item.Object.transform.position : FindNaveAltarPosition());
                SetEasterEggOrbColor(item.Object, new Color(1f, 0.15f, 0.15f));
                PlaySound(392f, 0.8f);
                ShowBanner("THE CHOIR MASTER DESCENDS UNDER THE BLOOD MOON!", 5.5f);
                return;
            }

            if (name.StartsWith("Sker_EE_Trial_", StringComparison.OrdinalIgnoreCase))
            {
                if (_mainQuestStage < 5 || _shotLambSkulls.Count < 4 || _completedLowerTrials.Contains(name) || !string.IsNullOrEmpty(_activeSoulKey))
                {
                    return;
                }
                _activeSoulKey = name;
                _activeSoulKillsCurrent = 0;
                _activeSoulKillsNeeded = 12;
                SetEasterEggOrbColor(item.Object, new Color(1f, 0.25f, 0.9f));
                PlaySound(600f, 0.4f);
                ShowBanner("TRIAL OF THE QUIET ONES BEGUN: PURGE 12 QUIET ONES!", 4.0f);
                return;
            }

            if (name.StartsWith("Sker_EE_GodKillerTomb_", StringComparison.OrdinalIgnoreCase))
            {
                if (_mainQuestStage < 5 || _completedLowerTrials.Count < 3 || _godKillerClaimed)
                {
                    return;
                }
                _godKillerClaimed = true;
                GrantTier5GodKillerAndAllElixirs();
                SetEasterEggOrbColor(item.Object, new Color(0.25f, 1f, 0.45f));
                return;
            }
        }

        private static void GrantTier5GodKillerAndAllElixirs()
        {
            var godKiller = FindWeaponItemData("GodKiller", "God Killer");
            if (godKiller == null)
            {
                godKiller = FindWeaponItemData("ElectricGun", "Thunderbolt");
            }
            if (godKiller != null)
            {
                EquipWeaponData(godKiller, godKiller.name, "God Killer");
                var player = GameObject.Find("Player") ?? GameObject.FindWithTag("Player");
                if (player != null)
                {
                    var eq = player.GetComponent<EquipmentManager>();
                    if (eq != null)
                    {
                        var drawn = eq.GetDrawnItemInstance();
                        if (drawn != null)
                        {
                            drawn.SetRarity(5);
                            try { InventoryManager.Instance?.UpdateItemDataInstanceInfo(drawn, 5, Mathf.Max(1, drawn.Count)); } catch { }
                        }
                        eq.AddAmmoToEquippedWeapons(999);
                    }
                }
            }

            var allElixirs = new[]
            {
                PerkData.PerkEntries.ExtraHealth,
                PerkData.PerkEntries.QuickReload,
                PerkData.PerkEntries.MovementSpeed,
                PerkData.PerkEntries.RateOfFireSpeed,
                PerkData.PerkEntries.DoubleBullet,
                PerkData.PerkEntries.DamageReload
            };
            foreach (var entry in allElixirs)
            {
                ActivateNativePerk(entry);
                ActiveElixirs.Add(entry);
            }

            AddPoints(10000);
            PlayTaskCompleteSound(true);
            ShowBanner("THE GOD KILLER AWAKENS!", 6.5f);
        }

        private static void SetEasterEggOrbColor(GameObject go, Color color)
        {
            if (go == null) return;
            var lights = go.GetComponentsInChildren<Light>(true);
            for (var i = 0; i < lights.Length; i++)
            {
                if (lights[i] != null) lights[i].color = color;
            }
        }

        private static string GetEasterEggPrompt(ZombiesInteractive item)
        {
            if (item == null || string.IsNullOrEmpty(item.Name)) return string.Empty;
            var name = item.Name;

            if (name.StartsWith("Sker_EE_Skull_", StringComparison.OrdinalIgnoreCase))
            {
                return string.Empty;
            }
            if (name.StartsWith("Sker_EE_Thurible_", StringComparison.OrdinalIgnoreCase))
            {
                return _mainQuestStage == 0 ? "[F] Awaken Lamb Altar" : string.Empty;
            }
            if (name.StartsWith("Sker_EE_Siphon_", StringComparison.OrdinalIgnoreCase))
            {
                if (_chargedSiphons.Contains(name)) return string.Empty;
                if (_mainQuestStage < 1) return "Blood Machine (Awaken Lamb Altar First)";
                if (string.Equals(_activeSoulKey, name, StringComparison.OrdinalIgnoreCase))
                    return $"Harvesting Quiet One Blood ({_activeSoulKillsCurrent}/{_activeSoulKillsNeeded})";
                if (!string.IsNullOrEmpty(_activeSoulKey)) return string.Empty;
                return "[F] Activate Blood Machine";
            }
            if (name.StartsWith("Sker_EE_MausoleumSeal_", StringComparison.OrdinalIgnoreCase))
            {
                if (_mainQuestStage >= 3) return string.Empty;
                if (_mausoleumLockdownActive) return $"Survive the Ambush ({Mathf.CeilToInt(_mausoleumLockdownTimer)}s)";
                if (_mainQuestStage < 2) return $"Mausoleum Seal (Blood Machines {_chargedSiphons.Count}/3)";
                return "[F] Unseal Mausoleum of Saint Blodwen";
            }
            if (name.StartsWith("Sker_EE_CageSwitch_", StringComparison.OrdinalIgnoreCase))
            {
                string suffix = GetRelicIndexSuffix(name);
                if (_unlockedCryptCages.Contains(suffix)) return string.Empty;
                if (_mainQuestStage < 3) return "Crypt Cage Release Switch (Unseal Mausoleum First)";
                return "[F] Pull Crypt Cage Release Lever";
            }
            if (name.StartsWith("Sker_EE_CryptRelic_", StringComparison.OrdinalIgnoreCase))
            {
                if (_collectedCryptRelics.Contains(name)) return string.Empty;
                if (_mainQuestStage < 3) return "Sacred Reliquary (Unseal the Mausoleum First)";
                string suffix = GetRelicIndexSuffix(name);
                if (!string.IsNullOrEmpty(suffix) && !_unlockedCryptCages.Contains(suffix))
                    return "Sacred Reliquary Cage [Locked — Pull Release Lever in This Wing]";
                return $"[F] Recover Sacred Relic ({_collectedCryptRelics.Count}/3)";
            }
            if (name.StartsWith("Sker_EE_NaveAltar_", StringComparison.OrdinalIgnoreCase))
            {
                if (_mainQuestStage >= 5) return string.Empty;
                if (_naveBossActive) return $"Defeat the Choir Master ({_naveBossPhasesRemaining}/{_naveBossMaxPhases} Phases)";
                if (_mainQuestStage < 3) return "Moonlit Nave Altar (Complete Earlier Rituals First)";
                if (_mainQuestStage == 3) return $"Moonlit Nave Altar (Recover Crypt Relics {_collectedCryptRelics.Count}/3)";
                return "[F] Begin the Moonlit Nave Ritual";
            }
            if (name.StartsWith("Sker_EE_Trial_", StringComparison.OrdinalIgnoreCase))
            {
                if (_mainQuestStage < 5 || _shotLambSkulls.Count < 4 || _completedLowerTrials.Contains(name)) return string.Empty;
                if (string.Equals(_activeSoulKey, name, StringComparison.OrdinalIgnoreCase))
                    return $"Trial of the Quiet Ones ({_activeSoulKillsCurrent}/{_activeSoulKillsNeeded})";
                if (!string.IsNullOrEmpty(_activeSoulKey)) return string.Empty;
                return "[F] Begin Trial of the Quiet Ones";
            }
            if (name.StartsWith("Sker_EE_GodKillerTomb_", StringComparison.OrdinalIgnoreCase))
            {
                if (_mainQuestStage < 5 || _completedLowerTrials.Count < 3 || _godKillerClaimed) return string.Empty;
                return "[F] Claim the God Killer";
            }
            return string.Empty;
        }

        private static string GetEasterEggObjectiveHudLine()
        {
            if (_mainQuestStage == 0)
                return "◆ Awaken the Lamb Altar in the Grand Crypt";
            if (_mainQuestStage == 1)
            {
                if (!string.IsNullOrEmpty(_activeSoulKey) && _activeSoulKey.StartsWith("Sker_EE_Siphon_", StringComparison.OrdinalIgnoreCase))
                    return $"◆ Harvest Quiet One Blood near the Blood Machine ({_activeSoulKillsCurrent}/{_activeSoulKillsNeeded}) [{_chargedSiphons.Count}/3]";
                return $"◆ Fill the Blood Machines with Quiet One Blood ({_chargedSiphons.Count}/3)";
            }
            if (_mainQuestStage == 2)
            {
                if (_mausoleumLockdownActive)
                    return $"◆ Survive the Quiet One Ambush at the Mausoleum Stairwell ({Mathf.CeilToInt(_mausoleumLockdownTimer)}s)";
                return "◆ Unseal the Mausoleum at the West Wing Stairwell to Open the Lower Tomb";
            }
            if (_mainQuestStage == 3)
                return $"◆ Recover the 3 Sacred Relics from the Lower Mausoleum Crypt ({_collectedCryptRelics.Count}/3)";
            if (_mainQuestStage == 4)
            {
                if (_naveBossActive)
                    return $"◆ Slay the Choir Master in the Moonlit Nave ({_naveBossPhasesRemaining}/{_naveBossMaxPhases} Phases)";
                return "◆ Perform the Final Ritual at the Center Altar under the Moonlit Sky Breach";
            }
            return string.Empty;
        }

        public static string GetSelectedDifficultyLabel()
        {
            switch (Mathf.Clamp(SelectedDifficultyModeValue, 1, 5))
            {
                case 1: return "Beginner";
                case 2: return "Easy";
                case 3: return "Normal";
                case 4: return "Hard";
                case 5: return "Nightmare";
                default: return "Normal";
            }
        }

        public static void CycleSelectedDifficultyMode(bool applyLive = false)
        {
            int next = SelectedDifficultyModeValue + 1;
            if (next < 1 || next > 5) next = 1;
            SelectedDifficultyModeValue = next;
            if (applyLive)
            {
                ApplyDifficultyToLiveGame();
            }
        }

        public static void ApplyDifficultyToLiveGame()
        {
            var mode = (GameModeDifficultyModes)Mathf.Clamp(SelectedDifficultyModeValue, 1, 5);
            try
            {
                var gm = UnityEngine.Object.FindObjectOfType<GameModeManager>();
                if (gm != null)
                {
                    try { gm.SetDifficulty(mode, 0); }
                    catch
                    {
                        try { gm.SetDifficultyInternal(mode, 0); } catch { }
                    }
                }

                var waves = GlobalWaveManager.Instance;
                if (waves != null)
                {
                    try { waves.OnGameModeDifficultyChange(GameModes.Horde, gm, mode, 0); } catch { }
                    try { waves.UpdatePoolFromDifficulty(gm); } catch { }
                }

                Color diffColor = SelectedDifficultyModeValue switch
                {
                    1 => new Color(0.35f, 0.85f, 1.0f),
                    2 => new Color(0.25f, 0.95f, 0.45f),
                    3 => new Color(1.0f, 0.65f, 0.15f),
                    4 => new Color(1.0f, 0.28f, 0.12f),
                    5 => new Color(0.95f, 0.15f, 0.85f),
                    _ => new Color(1.0f, 0.65f, 0.15f)
                };

                for (int i = 0; i < Interactives.Count; i++)
                {
                    var inter = Interactives[i];
                    if (inter == null || inter.Object == null) continue;
                    if (!string.Equals(inter.Kind, "Difficulty", StringComparison.OrdinalIgnoreCase)) continue;
                    var orb = inter.Object.transform.Find("DifficultyOrb");
                    if (orb != null)
                    {
                        var mr = orb.GetComponent<Renderer>();
                        if (mr != null && mr.material != null)
                        {
                            mr.material.SetColor("_BaseColor", diffColor);
                            mr.material.SetColor("_Color", diffColor);
                            mr.material.SetColor("_EmissiveColor", diffColor * 4.0f);
                        }
                    }
                }

                Log($"[ZombiesEngine] Applied live difficulty: {GetSelectedDifficultyLabel()} ({(int)mode})");
            }
            catch (Exception ex)
            {
                Log($"[ZombiesEngine] ApplyDifficultyToLiveGame note: {ex.Message}");
            }
        }

        private static bool IsDoorKind(string kind)
        {
            string k = (kind ?? string.Empty).ToLowerInvariant();
            return k == "door" || k == "debris" || k == "barrier";
        }

        private static void UpdateDoorSwings()
        {
            for (int i = ActiveDoorSwings.Count - 1; i >= 0; i--)
            {
                var anim = ActiveDoorSwings[i];
                if (anim == null || anim.Leaf == null)
                {
                    ActiveDoorSwings.RemoveAt(i);
                    continue;
                }

                anim.Elapsed += Time.deltaTime;
                float t = Mathf.Clamp01(anim.Elapsed / Mathf.Max(0.05f, anim.Duration));
                float smooth = t * t * (3f - 2f * t);
                anim.Leaf.localRotation = Quaternion.Slerp(anim.StartRotation, anim.TargetRotation, smooth);
                if (t >= 1f)
                {
                    ActiveDoorSwings.RemoveAt(i);
                }
            }
        }

        private static void OpenDoor(ZombiesInteractive door)
        {
            if (door.Object == null) return;
            if (door.Collider != null) door.Collider.enabled = false;
            var obs = door.Object.GetComponent<NavMeshObstacle>();
            if (obs != null) obs.enabled = false;

            Transform leaf = door.Object.transform.Find("DoorLeaf_Center")
                          ?? door.Object.transform.Find("DoorVisual/DoorLeaf_Center");
            Transform lockBar = door.Object.transform.Find("DoorLockBar")
                             ?? door.Object.transform.Find("DoorVisual/DoorLockBar");
            if (lockBar != null) lockBar.gameObject.SetActive(false);

            if (leaf != null)
            {
                UnitPlayer player;
                Vector3 playerPos = (RuntimeMapEditor.IsPlayerReady(out player) && player != null)
                    ? player.transform.position
                    : (Camera.main != null ? Camera.main.transform.position : door.Object.transform.position - door.Object.transform.forward);

                Quaternion rotPos = Quaternion.Euler(0f, 105f, 0f);
                Quaternion rotNeg = Quaternion.Euler(0f, -105f, 0f);
                Vector3 worldLeafCenterPos = door.Object.transform.TransformPoint(leaf.localPosition + (rotPos * new Vector3(-0.55f, 1.0f, 0f)));
                Vector3 worldLeafCenterNeg = door.Object.transform.TransformPoint(leaf.localPosition + (rotNeg * new Vector3(-0.55f, 1.0f, 0f)));

                float distSqPos = (worldLeafCenterPos - playerPos).sqrMagnitude;
                float distSqNeg = (worldLeafCenterNeg - playerPos).sqrMagnitude;
                Quaternion targetRot = (distSqPos >= distSqNeg) ? rotPos : rotNeg;

                for (int i = ActiveDoorSwings.Count - 1; i >= 0; i--)
                {
                    if (ActiveDoorSwings[i] != null && ActiveDoorSwings[i].Leaf == leaf)
                    {
                        ActiveDoorSwings.RemoveAt(i);
                    }
                }
                ActiveDoorSwings.Add(new DoorSwingAnimation
                {
                    Leaf = leaf,
                    StartRotation = leaf.localRotation,
                    TargetRotation = targetRot,
                    Elapsed = 0f,
                    Duration = 0.95f
                });
            }
            else
            {
                door.Object.transform.position = door.Object.transform.position + Vector3.up * 4.5f;
            }

            // Progressively raise the price of remaining unopened buyable doors as the map opens up
            if (!IsMausoleumCryptGate(door))
            {
                for (int i = 0; i < Interactives.Count; i++)
                {
                    var other = Interactives[i];
                    if (other == null || other == door || other.Opened || IsMausoleumCryptGate(other)) continue;
                    if (IsDoorKind(other.Kind))
                    {
                        other.Cost += 250;
                    }
                }
            }

            PlaySound(350f, 0.6f);

            string dName = door.AssetKey ?? door.Name ?? string.Empty;
            if (dName.IndexOf("Crypt", StringComparison.OrdinalIgnoreCase) >= 0) UnlockZone(1);
            else if (dName.IndexOf("Dungeon", StringComparison.OrdinalIgnoreCase) >= 0) UnlockZone(2);
            else if (dName.IndexOf("Power", StringComparison.OrdinalIgnoreCase) >= 0) UnlockZone(3);
            else if (dName.IndexOf("Sanctum", StringComparison.OrdinalIgnoreCase) >= 0) UnlockZone(4);
            else if (dName.IndexOf("Belltower", StringComparison.OrdinalIgnoreCase) >= 0) UnlockZone(5);
            else if (dName.IndexOf("WestWing", StringComparison.OrdinalIgnoreCase) >= 0 ||
                     dName.IndexOf("Tomb", StringComparison.OrdinalIgnoreCase) >= 0 ||
                     dName.IndexOf("Mausoleum", StringComparison.OrdinalIgnoreCase) >= 0)
            {
                UnlockZone(6);
                UnlockZone(8);
            }
            else if (dName.IndexOf("Cistern", StringComparison.OrdinalIgnoreCase) >= 0) UnlockZone(7);
        }

        private static void ActivatePower()
        {
            PowerOn = true;
            ShowBanner(">>> MASTER GENERATOR ACTIVATED! <<<", 4.5f);
            PlaySound(880f, 1.2f);

            Color activeGreen = new Color(0.15f, 1.0f, 0.35f);
            for (int i = 0; i < Interactives.Count; i++)
            {
                var inter = Interactives[i];
                if (inter == null || inter.Object == null) continue;
                if (!string.Equals(inter.Kind, "PowerSwitch", StringComparison.OrdinalIgnoreCase)) continue;
                var lever = inter.Object.transform.Find("Lever");
                if (lever != null)
                {
                    lever.localEulerAngles = new Vector3(45f, 0f, 0f);
                }
                var orb = inter.Object.transform.Find("PowerIndicatorOrb");
                if (orb != null)
                {
                    var mr = orb.GetComponent<Renderer>();
                    if (mr != null && mr.material != null)
                    {
                        mr.material.SetColor("_BaseColor", activeGreen);
                        mr.material.SetColor("_Color", activeGreen);
                        mr.material.SetColor("_EmissiveColor", activeGreen * 4.5f);
                    }
                }
            }

            var lights = UnityEngine.Object.FindObjectsOfType<Light>();
            for (var i = 0; i < lights.Length; i++)
            {
                var l = lights[i];
                if (l != null && l.type == LightType.Point && l.gameObject != null)
                {
                    string lName = l.gameObject.name ?? string.Empty;
                    if (lName.IndexOf("AlertGlow", StringComparison.OrdinalIgnoreCase) >= 0)
                    {
                        l.color = new Color(0.20f, 1.0f, 0.35f);
                    }
                    else if (lName.IndexOf("Glow", StringComparison.OrdinalIgnoreCase) >= 0 &&
                        lName.IndexOf("Perk", StringComparison.OrdinalIgnoreCase) < 0 &&
                        lName.IndexOf("WallBuy", StringComparison.OrdinalIgnoreCase) < 0)
                    {
                        l.intensity = Mathf.Min(l.intensity * 1.15f, 4800f);
                    }
                }
            }
        }

        private static PerkData.PerkEntries ResolvePerkEntry(string pName)
        {
            if (string.IsNullOrEmpty(pName)) return PerkData.PerkEntries.ExtraHealth;
            if (pName.IndexOf("ExtraHealth", StringComparison.OrdinalIgnoreCase) >= 0 || pName.IndexOf("Gran", StringComparison.OrdinalIgnoreCase) >= 0)
                return PerkData.PerkEntries.ExtraHealth;
            if (pName.IndexOf("QuickReload", StringComparison.OrdinalIgnoreCase) >= 0 || pName.IndexOf("FastHands", StringComparison.OrdinalIgnoreCase) >= 0)
                return PerkData.PerkEntries.QuickReload;
            if (pName.IndexOf("Movement", StringComparison.OrdinalIgnoreCase) >= 0 || pName.IndexOf("Stallion", StringComparison.OrdinalIgnoreCase) >= 0)
                return PerkData.PerkEntries.MovementSpeed;
            if (pName.IndexOf("RateOfFire", StringComparison.OrdinalIgnoreCase) >= 0 || pName.IndexOf("FireRate", StringComparison.OrdinalIgnoreCase) >= 0 || pName.IndexOf("Ruby", StringComparison.OrdinalIgnoreCase) >= 0)
                return PerkData.PerkEntries.RateOfFireSpeed;
            if (pName.IndexOf("DoubleBullet", StringComparison.OrdinalIgnoreCase) >= 0 || pName.IndexOf("Shock", StringComparison.OrdinalIgnoreCase) >= 0)
                return PerkData.PerkEntries.DoubleBullet;
            if (pName.IndexOf("DamageReload", StringComparison.OrdinalIgnoreCase) >= 0 || pName.IndexOf("Mori", StringComparison.OrdinalIgnoreCase) >= 0)
                return PerkData.PerkEntries.DamageReload;
            if (pName.IndexOf("Revive", StringComparison.OrdinalIgnoreCase) >= 0)
                return PerkData.PerkEntries.QuickRevival;
            return PerkData.PerkEntries.ExtraHealth;
        }

        private static string GetNativeElixirName(PerkData.PerkEntries entry)
        {
            try
            {
                var perkDatas = Resources.FindObjectsOfTypeAll<PerkData>();
                if (perkDatas != null)
                {
                    for (int i = 0; i < perkDatas.Length; i++)
                    {
                        var pd = perkDatas[i];
                        if (pd != null && pd.Perk == entry)
                        {
                            string loc = pd.LocalizedName;
                            if (!string.IsNullOrWhiteSpace(loc) && !loc.Contains("_") && !loc.StartsWith("PERK_", StringComparison.OrdinalIgnoreCase))
                            {
                                return loc.Trim();
                            }
                            string pdName = pd.Name;
                            if (!string.IsNullOrWhiteSpace(pdName) && !pdName.Contains("_") && !pdName.StartsWith("PERK_", StringComparison.OrdinalIgnoreCase))
                            {
                                return pdName.Trim();
                            }
                        }
                    }
                }
            }
            catch { }

            switch (entry)
            {
                case PerkData.PerkEntries.ExtraHealth: return "Gran's Elixir";
                case PerkData.PerkEntries.QuickReload: return "Fast Hands";
                case PerkData.PerkEntries.MovementSpeed: return "Stallion Juice";
                case PerkData.PerkEntries.RateOfFireSpeed: return "Ruby's Moonshine";
                case PerkData.PerkEntries.DoubleBullet: return "Shock 'N' Load";
                case PerkData.PerkEntries.DamageReload: return "Memento Mori";
                case PerkData.PerkEntries.ImprovedAccuracy: return "Deadeye Tonic";
                case PerkData.PerkEntries.QuickRevival: return "Life Token";
                default: return "Elixir";
            }
        }

        private static void BuyElixir(ZombiesInteractive perk)
        {
            var entry = ResolvePerkEntry(perk.AssetKey ?? perk.Name);
            string elixirName = GetNativeElixirName(entry);

            if (ActiveElixirs.Contains(entry))
            {
                ShowBanner($"ALREADY HAVE {elixirName.ToUpperInvariant()}!", 1.5f);
                return;
            }

            if (TryDeductPoints(perk.Cost))
            {
                ActiveElixirs.Add(entry);
                ActivateNativePerk(entry);
                ShowBanner($"ACQUIRED ELIXIR: {elixirName.ToUpperInvariant()}!", 3.0f);
                PlaySound(659.25f, 0.5f);
            }
        }

        private static void BuyLifeToken(ZombiesInteractive tokenStation)
        {
            if (TryDeductPoints(tokenStation.Cost))
            {
                try
                {
                    var hgm = UnityEngine.Object.FindObjectOfType<HordeGameModeManager>();
                    if (hgm != null && hgm.RessurectionItem != null && InventoryManager.Instance != null)
                    {
                        InventoryManager.Instance.AddItem(hgm.RessurectionItem, 1, 0, ItemAddedReasons.Purchased, false);
                    }
                }
                catch { }
                ActivateNativePerk(PerkData.PerkEntries.QuickRevival);
                ShowBanner("ACQUIRED: LIFE TOKEN!", 3.0f);
                PlaySound(987.77f, 0.5f);
            }
        }

        private static void BuyAmmoRefill(ZombiesInteractive ammoCrate)
        {
            if (TryDeductPoints(ammoCrate.Cost))
            {
                try
                {
                    UnitPlayer player;
                    if (RuntimeMapEditor.IsPlayerReady(out player) && player != null)
                    {
                        var eq = player.GetComponent<EquipmentManager>();
                        if (eq != null)
                        {
                            eq.AddAmmoToEquippedWeapons(999);
                        }
                    }
                }
                catch { }
                ShowBanner("AMMUNITION REFILLED!", 2.5f);
                PlaySound(740f, 0.35f);
            }
        }

        private static void ActivateNativePerk(PerkData.PerkEntries perkEntry)
        {
            try
            {
                if (CharacterPerksManager.Instance != null)
                {
                    CharacterPerksManager.Instance.ActivatePerk(perkEntry, 0);
                }
            }
            catch { }
        }

        private static void InitializeWeaponCacheRotation()
        {
            if (WeaponCacheBoxes.Count == 0)
            {
                _activeWeaponCacheIndex = -1;
                _boxUsesRemaining = 0;
                return;
            }
            _activeWeaponCacheIndex = UnityEngine.Random.Range(0, WeaponCacheBoxes.Count);
            _boxUsesRemaining = UnityEngine.Random.Range(4, 7);
            SyncActiveWeaponCacheBox();
        }

        private static bool IsWeaponCacheActiveAt(ZombiesInteractive box)
        {
            if (box == null || WeaponCacheBoxes.Count == 0) return false;
            if (_activeWeaponCacheIndex < 0 || _activeWeaponCacheIndex >= WeaponCacheBoxes.Count)
            {
                InitializeWeaponCacheRotation();
            }
            return _activeWeaponCacheIndex >= 0 && WeaponCacheBoxes[_activeWeaponCacheIndex] == box;
        }

        private static void RotateWeaponCacheBox()
        {
            if (WeaponCacheBoxes.Count <= 1)
            {
                _boxUsesRemaining = UnityEngine.Random.Range(4, 7);
                return;
            }
            int prev = _activeWeaponCacheIndex;
            int next = prev;
            for (int tries = 0; tries < 8 && next == prev; tries++)
            {
                next = UnityEngine.Random.Range(0, WeaponCacheBoxes.Count);
            }
            _activeWeaponCacheIndex = next;
            _boxUsesRemaining = UnityEngine.Random.Range(4, 7);
            _activeWeaponCacheBox = null;
            SyncActiveWeaponCacheBox();
            ShowBanner("LUCKY HAS MOVED TO A NEW LOCATION!", 4.0f);
            PlaySound(440f, 0.5f);
        }

        private static void SyncActiveWeaponCacheBox()
        {
            for (int i = 0; i < WeaponCacheBoxes.Count; i++)
            {
                var box = WeaponCacheBoxes[i];
                if (box == null || box.Object == null) continue;
                bool isHere = (i == _activeWeaponCacheIndex);

                var lamb = box.Object.transform.Find("LuckyLamb");
                if (lamb != null) lamb.gameObject.SetActive(isHere);

                var dog = box.Object.transform.Find("LuckyDog") ?? box.Object.transform.Find("BoxVisual/LuckyDog");
                if (dog != null) dog.gameObject.SetActive(isHere);

                var glow = box.Object.transform.Find("BoxGlow");
                if (glow != null)
                {
                    var light = glow.GetComponent<Light>();
                    if (light != null) light.enabled = isHere;
                    glow.gameObject.SetActive(isHere);
                }
            }
        }

        private static readonly string[] ExcludedRollTokens = {
            "Knife", "Melee", "Grenade", "Potion", "Flashlight", "Offhand", "Objective", "Fist", "Unarmed"
        };

        private static void StartWeaponCacheRoll(ZombiesInteractive box)
        {
            _activeWeaponCacheBox = box;
            _boxRolling = true;
            _boxRollTimer = 3.5f;
            _boxRollCycleTimer = 0f;
            _boxPickupTimer = 0f;
            if (_boxUsesRemaining > 0) _boxUsesRemaining--;
            DestroyBoxPreview();
            PlaySound(1046.5f, 0.4f);
        }

        private static List<WeaponItemData> BuildWeaponCacheRollPool()
        {
            var rollPool = new List<WeaponItemData>();
            for (int i = 0; i < CachedWeaponItems.Count; i++)
            {
                var w = CachedWeaponItems[i];
                if (w == null) continue;
                string n = w.name ?? string.Empty;
                bool excluded = false;
                for (int t = 0; t < ExcludedRollTokens.Length; t++)
                {
                    if (n.IndexOf(ExcludedRollTokens[t], StringComparison.OrdinalIgnoreCase) >= 0)
                    {
                        excluded = true;
                        break;
                    }
                }
                if (!excluded) rollPool.Add(w);
            }
            return rollPool;
        }

        private static WeaponItemData RollWeaponFromCachePool(List<WeaponItemData> rollPool)
        {
            if (rollPool == null || rollPool.Count == 0) return null;
            var standardPool = new List<WeaponItemData>();
            var wonderPool = new List<WeaponItemData>();
            for (int i = 0; i < rollPool.Count; i++)
            {
                var w = rollPool[i];
                if (w == null) continue;
                if (IsWonderWeapon(w)) wonderPool.Add(w);
                else standardPool.Add(w);
            }
            if (wonderPool.Count > 0 && (standardPool.Count == 0 || UnityEngine.Random.value < 0.06f))
            {
                return wonderPool[UnityEngine.Random.Range(0, wonderPool.Count)];
            }
            if (standardPool.Count > 0)
            {
                return standardPool[UnityEngine.Random.Range(0, standardPool.Count)];
            }
            return rollPool[UnityEngine.Random.Range(0, rollPool.Count)];
        }

        private static void SpawnBoxPreviewModel(WeaponItemData w, string keyOrName)
        {
            float preservedYaw = _boxPreviewObject != null ? _boxPreviewObject.transform.eulerAngles.y : 0f;
            var parts = FindCachedWeaponVisualTemplate(w, keyOrName);
            if (parts == null || parts.Count == 0) return;

            DestroyBoxPreview();
            if (_activeWeaponCacheBox == null || _activeWeaponCacheBox.Object == null) return;

            try
            {
                var pivot = new GameObject("LuckyCachePreviewPivot");
                pivot.transform.position = _activeWeaponCacheBox.Object.transform.position
                    + _activeWeaponCacheBox.Object.transform.forward * 2.85f
                    + new Vector3(0f, 1.08f, 0f);
                pivot.transform.rotation = Quaternion.Euler(0f, preservedYaw, 0f);

                var model = CreateWeaponVisualInstance(parts, pivot.transform, "LuckyCachePreviewWeapon");
                if (model != null)
                {
                    OrientAndScaleWeaponModel(model, parts, 1.05f);
                    _boxPreviewObject = pivot;
                }
                else
                {
                    UnityEngine.Object.Destroy(pivot);
                }
            }
            catch { }
        }

        private static void DestroyBoxPreview()
        {
            if (_boxPreviewObject != null)
            {
                UnityEngine.Object.Destroy(_boxPreviewObject);
                _boxPreviewObject = null;
            }
        }

        private static void UpdateWeaponCache()
        {
            if (_boxPreviewObject != null)
            {
                _boxPreviewObject.transform.Rotate(Vector3.up, 135f * Time.deltaTime, Space.World);
            }

            if (_boxRolling)
            {
                _boxRollTimer -= Time.deltaTime;
                _boxRollCycleTimer -= Time.deltaTime;

                if (_boxRollCycleTimer <= 0f)
                {
                    _boxRollCycleTimer = 0.28f;
                    var cyclePool = BuildWeaponCacheRollPool();
                    for (int tries = 0; tries < 5 && cyclePool.Count > 0; tries++)
                    {
                        var candidate = cyclePool[UnityEngine.Random.Range(0, cyclePool.Count)];
                        var parts = FindCachedWeaponVisualTemplate(candidate, candidate.name);
                        if (parts != null && parts.Count > 0)
                        {
                            SpawnBoxPreviewModel(candidate, candidate.name);
                            break;
                        }
                    }
                }

                if (_boxRollTimer <= 0f)
                {
                    _boxRolling = false;
                    _boxPickupTimer = 12.0f;

                    var rollPool = BuildWeaponCacheRollPool();
                    var rolled = RollWeaponFromCachePool(rollPool);
                    if (rolled != null)
                    {
                        _boxRolledItem = rolled;
                        _boxRolledKey = rolled.name;
                        _boxRolledDisplayName = ResolveDisplayWeaponName(rolled, _boxRolledKey);
                    }
                    else
                    {
                        _boxRolledItem = null;
                        _boxRolledKey = FallbackWeaponKeys[UnityEngine.Random.Range(0, FallbackWeaponKeys.Length)];
                        _boxRolledDisplayName = GetSkerWeaponFallbackName(_boxRolledKey);
                    }

                    SpawnBoxPreviewModel(_boxRolledItem, _boxRolledKey);
                    ShowBanner($"LUCKY'S WEAPON CACHE: {_boxRolledDisplayName.ToUpperInvariant()} [PRESS F TO TAKE]", 10f);
                    PlaySound(880f, 0.8f);
                }
            }
            else if (_boxPickupTimer > 0f)
            {
                _boxPickupTimer -= Time.deltaTime;
                if (_boxPickupTimer <= 0f)
                {
                    _boxRolledItem = null;
                    _boxRolledKey = string.Empty;
                    _boxRolledDisplayName = string.Empty;
                    DestroyBoxPreview();
                    if (_boxUsesRemaining <= 0)
                    {
                        RotateWeaponCacheBox();
                    }
                }
            }
        }

        private static void SuperchargeCurrentWeapon(int cost)
        {
            try
            {
                UnitPlayer player;
                if (!RuntimeMapEditor.IsPlayerReady(out player) || player == null) return;
                var eq = player.GetComponent<EquipmentManager>();
                var drawn = eq != null ? eq.GetDrawnItemInstance() : null;
                if (drawn == null)
                {
                    ShowBanner("NO WEAPON EQUIPPED TO UPGRADE!", 2.0f);
                    return;
                }

                int curTier = drawn.ItemRarity;
                if (curTier >= 5)
                {
                    ShowBanner("WEAPON ALREADY AT MAXIMUM TIER 5!", 2.0f);
                    return;
                }

                if (!TryDeductPoints(cost)) return;

                int nextTier = Mathf.Clamp(curTier + 1, 1, 5);
                drawn.SetRarity(nextTier);
                if (InventoryManager.Instance != null)
                {
                    InventoryManager.Instance.UpdateItemDataInstanceInfo(drawn, (byte)nextTier, Mathf.Max(1, drawn.Count));
                }
                eq.AddAmmoToDrawnWeapon(999);

                ShowBanner($">>> SUPER CHARGER: WEAPON UPGRADED TO TIER {nextTier}! <<<", 4.0f);
                PlaySound(1318.5f, 1.0f);
            }
            catch (Exception ex)
            {
                Log($"[ZombiesEngine] SuperchargeCurrentWeapon note: {ex.Message}");
            }
        }

        private static void EquipWeapon(string assetKey, string name)
        {
            var match = FindWeaponItemData(assetKey, name);
            EquipWeaponData(match, assetKey, name);
        }

        private static void EquipWeaponData(WeaponItemData match, string assetKey, string name)
        {
            PlaySound(880f, 0.4f);
            try
            {
                var inv = InventoryManager.Instance;
                if (inv == null) return;
                if (match == null) match = FindWeaponItemData(assetKey, name);
                if (match != null)
                {
                    inv.AddItem(match, 1, 0, ItemAddedReasons.Purchased, false);
                }
            }
            catch { }
        }

        private static void UpdateWaveSpawning()
        {
            if (!_wavesActivated) return;

            _waveSyncTimer -= Time.deltaTime;
            if (_waveSyncTimer <= 0f)
            {
                _waveSyncTimer = 1.0f;
                if (_postActivateSetupTimer > 0f)
                {
                    _postActivateSetupTimer -= 1.0f;
                    RuntimeMapEditor.HideBaseObjectives();
                    RuntimeMapEditor.ConfigurePlayerForCustomScene();
                }
                EnsureLiveNpcsVisibleAndInBounds();
                try
                {
                    var waves = GlobalWaveManager.Instance;
                    if (waves != null)
                    {
                        waves.CanStartWaves = true;
                        waves.SpawnStandardEnemies = true;
                        waves.SpawnEliteEnemies = GetCurrentRound() >= 5;
                        // Keep the native wave manager spawning normally during tasks so mobs behave like the base game.
                        waves.PauseSpawn(false);
                        SyncPlayerWaveAreas();
                    }
                }
                catch { }
            }

            for (var i = RitualAmbushZombies.Count - 1; i >= 0; i--)
            {
                if (i < 0 || i >= RitualAmbushZombies.Count) continue;
                var z = RitualAmbushZombies[i];
                bool dead = (z == null || !z.activeInHierarchy);
                UnitNPC npc = z != null ? z.GetComponent<UnitNPC>() : null;
                if (!dead && npc != null && npc.IsDead()) dead = true;
                if (dead)
                {
                    int npcId = npc != null ? npc.GetInstanceID() : 0;
                    if (ShouldSuppressRoundWaveDeathCount() && (npcId == 0 || !_creditedEasterEggDeadIds.Contains(npcId)))
                    {
                        OnEnemyKilledForEasterEgg(npcId);
                        AddPoints(90);
                    }
                    if (z != null)
                    {
                        try
                        {
                            // Leave colliders/ragdoll intact (disabling them makes corpses fall through the floor); let them linger briefly like native deaths.
                            UnityEngine.Object.Destroy(z, 12.0f);
                        }
                        catch { }
                    }
                    if (npcId != 0) RitualAmbushNpcIds.Remove(npcId);
                    if (i >= 0 && i < RitualAmbushZombies.Count) RitualAmbushZombies.RemoveAt(i);
                }
            }

            for (var i = FallbackZombies.Count - 1; i >= 0; i--)
            {
                if (i < 0 || i >= FallbackZombies.Count) continue;
                var z = FallbackZombies[i];
                bool dead = (z == null || !z.activeInHierarchy);
                if (!dead)
                {
                    var npc = z.GetComponent<UnitNPC>();
                    if (npc != null && npc.IsDead()) dead = true;
                }
                if (dead)
                {
                    if (z != null)
                    {
                        try
                        {
                            // Leave colliders/ragdoll intact (disabling them makes corpses fall through the floor); let them linger briefly like native deaths.
                            UnityEngine.Object.Destroy(z, 12.0f);
                        }
                        catch { }
                    }
                    if (i >= 0 && i < FallbackZombies.Count) FallbackZombies.RemoveAt(i);
                }
            }

            int liveNpcCount = _lastLiveEnemyCount;
            if (liveNpcCount > 0)
            {
                _noEnemyTimer = 0f;
                _round1HadLiveEnemy = true;
            }
            else
            {
                _noEnemyTimer += Time.deltaTime;
            }

            float timeout = 25.0f;
            if (!_fallbackWaveActive && _noEnemyTimer > timeout && ZombieTemplate != null && SpawnPoints.Count > 0)
            {
                _fallbackWaveActive = true;
                _fallbackSpawnedThisRound = 0;
                _fallbackTotalThisRound = 6 + (GetCurrentRound() * 2);
                _spawnIntervalTimer = 0.5f;
                Log($"[ZombiesEngine] Native wave produced 0 enemies after {timeout:0.0}s; engaging fallback enemy spawner for Round {GetCurrentRound()}.");
            }

            if (!_fallbackWaveActive) return;

            if (FallbackZombies.Count == 0 && _fallbackSpawnedThisRound >= _fallbackTotalThisRound)
            {
                if (_fallbackIntermissionTimer <= 0f)
                {
                    _fallbackIntermissionTimer = 5.0f;
                    ShowBanner($"ROUND {GetCurrentRound()} COMPLETE!", 3.5f);
                }
                else
                {
                    _fallbackIntermissionTimer -= Time.deltaTime;
                    if (_fallbackIntermissionTimer <= 0f)
                    {
                        int nextRound = GetCurrentRound() + 1;
                        try
                        {
                            if (GlobalWaveManager.Instance != null)
                            {
                                GlobalWaveManager.Instance.StartRound(nextRound);
                            }
                        }
                        catch { }
                        Round = nextRound;
                        _fallbackTotalThisRound = 6 + (nextRound * 3);
                        _fallbackSpawnedThisRound = 0;
                        ShowBanner($"ROUND {nextRound}", 3.5f);
                    }
                }
                return;
            }

            if (_fallbackSpawnedThisRound < _fallbackTotalThisRound)
            {
                _spawnIntervalTimer -= Time.deltaTime;
                if (_spawnIntervalTimer <= 0f && FallbackZombies.Count < 16)
                {
                    _spawnIntervalTimer = Mathf.Max(1.2f, 3.0f - (GetCurrentRound() * 0.15f));
                    SpawnFallbackZombie();
                }
            }
        }

        private static void EnsureLiveNpcsVisibleAndInBounds()
        {
            int liveCount = 0;
            try
            {
                UnitPlayer player;
                bool hasPlayer = RuntimeMapEditor.IsPlayerReady(out player) && player != null;
                Vector3 playerPos = hasPlayer ? player.transform.position : Vector3.zero;
                int round = GetCurrentRound();

                var npcs = UnityEngine.Object.FindObjectsOfType<UnitNPC>();
                if (npcs != null)
                {
                    for (int i = 0; i < npcs.Length; i++)
                    {
                        var npc = npcs[i];
                        if (npc == null || npc.gameObject == null || !npc.gameObject.activeInHierarchy) continue;
                        if (npc.gameObject == ZombieTemplate || npc.gameObject == BossTemplate) continue;
                        if (npc.IsDead()) continue;
                        if (RuntimeMapEditor.IsForbiddenHazardOrStationaryNpc(npc))
                        {
                            RuntimeMapEditor.DeactivateForbiddenNpc(npc);
                            continue;
                        }
                        if (round < 5 && RuntimeMapEditor.IsBossOrSpecialNpc(npc) && npc.gameObject != _activeEndBossObject)
                        {
                            npc.gameObject.SetActive(false);
                            continue;
                        }

                        liveCount++;

                        if (ZombieTemplate != null)
                        {
                            var templateNpc = ZombieTemplate.GetComponent<UnitNPC>();
                            if (templateNpc != null && RuntimeMapEditor.IsBossOrSpecialNpc(templateNpc))
                            {
                                try { UnityEngine.Object.Destroy(ZombieTemplate); } catch { }
                                ZombieTemplate = null;
                            }
                        }
                        if (ZombieTemplate == null)
                        {
                            RuntimeMapEditor.TryCacheWalkingZombie(npc, false);
                        }
                        if (BossTemplate == null && RuntimeMapEditor.IsBossOrSpecialNpc(npc))
                        {
                            RuntimeMapEditor.TryCacheBossTemplate(npc);
                        }

                        bool isNewlyConfigured = ConfiguredNpcIds.Add(npc.GetInstanceID());
                        if (isNewlyConfigured)
                        {
                            try
                            {
                                var ur = npc.GetComponent<UnitRenderer>();
                                if (ur != null) ur.SetRenderingEnabled(true);
                            }
                            catch { }

                            // Disable NPC child lights (such as electric/torch lanterns) so skin & viewmodels never blow out
                            var npcLights = npc.GetComponentsInChildren<Light>(true);
                            for (int l = 0; l < npcLights.Length; l++)
                            {
                                if (npcLights[l] != null && npcLights[l].enabled) npcLights[l].enabled = false;
                            }

                            var rs = npc.GetComponentsInChildren<Renderer>(true);
                            for (int r = 0; r < rs.Length; r++)
                            {
                                if (rs[r] != null)
                                {
                                    if (!rs[r].enabled) rs[r].enabled = true;
                                    rs[r].lightProbeUsage = LightProbeUsage.Off;
                                    rs[r].reflectionProbeUsage = ReflectionProbeUsage.Off;
                                }
                            }

                            var cols = npc.GetComponentsInChildren<Collider>(true);
                            for (int c = 0; c < cols.Length; c++)
                            {
                                if (cols[c] != null && !cols[c].enabled) cols[c].enabled = true;
                            }

                            var drs = npc.GetComponentsInChildren<DamageReceiver>(true);
                            for (int d = 0; d < drs.Length; d++)
                            {
                                var dr = drs[d];
                                if (dr != null)
                                {
                                    dr.ReceiveDamage = true;
                                    dr.Active = true;
                                    dr.enabled = true;
                                }
                            }
                        }

                        if (ZoneSpawners.Count > 0)
                        {
                            Vector3 refPos = hasPlayer ? playerPos : new Vector3(0f, 1.0f, 3.5f);
                            Vector3 pos = npc.transform.position;
                            float dxP = pos.x - refPos.x;
                            float dzP = pos.z - refPos.z;
                            float horizToPlayer = Mathf.Sqrt(dxP * dxP + dzP * dzP);
                            float dyToPlayer = Mathf.Abs(pos.y - refPos.y);

                            bool tooFarOnSpawn = isNewlyConfigured && (horizToPlayer > 26f || dyToPlayer > 4.5f);
                            bool tooFarOrWrongFloor = horizToPlayer > 38f || (dyToPlayer > 5.5f && horizToPlayer > 20f);
                            bool outOfVerticalBounds = pos.y > 14f || pos.y < -12f;

                            if (tooFarOnSpawn || tooFarOrWrongFloor || outOfVerticalBounds)
                            {
                                Vector3 pt = PickUnlockedSpawnPoint(refPos);
                                NavMeshHit navHit;
                                if (NavMesh.SamplePosition(pt, out navHit, 8.0f, NavMesh.AllAreas))
                                {
                                    pt = navHit.position;
                                }
                                npc.transform.position = pt;
                                var warpAgent = npc.GetComponent<NavMeshAgent>();
                                if (warpAgent != null && warpAgent.enabled)
                                {
                                    warpAgent.Warp(pt);
                                }
                            }
                        }

                        if (hasPlayer)
                        {
                            try
                            {
                                npc.UpdateMovement = true;
                                npc.Alert = true;
                                npc.InPursuit = true;
                                if (npc.m_Target == null)
                                {
                                    npc.m_Target = player;
                                }
                                var agent = npc.GetComponent<NavMeshAgent>();
                                if (agent != null && agent.enabled && agent.isOnNavMesh)
                                {
                                    if (agent.isStopped) agent.isStopped = false;
                                    if (!agent.hasPath || agent.remainingDistance > 2.2f)
                                    {
                                        agent.SetDestination(playerPos);
                                    }
                                }
                            }
                            catch { }
                        }
                    }
                }
            }
            catch { }
            _lastLiveEnemyCount = liveCount;
        }

        private static Vector3 PickUnlockedSpawnPoint()
        {
            return PickUnlockedSpawnPoint(GetPlayerOrSpawnPos(out _, out _));
        }

        private static Vector3 PickUnlockedSpawnPoint(Vector3 referencePos)
        {
            var candidates = new List<KeyValuePair<Vector3, float>>();
            for (int i = 0; i < ZoneSpawners.Count; i++)
            {
                if (UnlockedZones.Contains(ZoneSpawners[i].ZoneId))
                {
                    Vector3 pos = ZoneSpawners[i].Position;
                    candidates.Add(new KeyValuePair<Vector3, float>(pos, ScoreSpawnerDistance(pos, referencePos)));
                }
            }
            if (candidates.Count == 0 && SpawnPoints.Count > 0)
            {
                for (int i = 0; i < SpawnPoints.Count; i++)
                {
                    Vector3 pos = SpawnPoints[i];
                    candidates.Add(new KeyValuePair<Vector3, float>(pos, ScoreSpawnerDistance(pos, referencePos)));
                }
            }
            if (candidates.Count == 0) return Vector3.zero;
            candidates.Sort((a, b) => a.Value.CompareTo(b.Value));
            int pool = Mathf.Min(3, candidates.Count);
            return candidates[UnityEngine.Random.Range(0, pool)].Key;
        }

        private static GameObject SpawnConfiguredZombieFromTemplate(GameObject templateObj, Vector3 pt, float uniformScale = 1.0f)
        {
            if (templateObj == null) return null;
            NavMeshHit navHit;
            if (NavMesh.SamplePosition(pt, out navHit, 10.0f, NavMesh.AllAreas))
            {
                pt = navHit.position;
            }

            try
            {
                var clone = UnityEngine.Object.Instantiate(templateObj, pt, Quaternion.identity);
                var activeScene = UnityEngine.SceneManagement.SceneManager.GetActiveScene();
                if (activeScene.IsValid() && clone.scene != activeScene)
                {
                    UnityEngine.SceneManagement.SceneManager.MoveGameObjectToScene(clone, activeScene);
                }
                if (Mathf.Abs(uniformScale - 1.0f) > 0.01f)
                {
                    clone.transform.localScale = clone.transform.localScale * uniformScale;
                }
                clone.SetActive(true);

                var npcLights = clone.GetComponentsInChildren<Light>(true);
                for (int i = 0; i < npcLights.Length; i++)
                {
                    if (npcLights[i] != null) npcLights[i].enabled = false;
                }

                var renderers = clone.GetComponentsInChildren<Renderer>(true);
                for (int i = 0; i < renderers.Length; i++)
                {
                    if (renderers[i] != null)
                    {
                        renderers[i].lightProbeUsage = LightProbeUsage.Off;
                        renderers[i].reflectionProbeUsage = ReflectionProbeUsage.Off;
                    }
                }

                var colliders = clone.GetComponentsInChildren<Collider>(true);
                for (int i = 0; i < colliders.Length; i++)
                {
                    if (colliders[i] != null) colliders[i].enabled = true;
                }

                var dmgReceivers = clone.GetComponentsInChildren<DamageReceiver>(true);
                for (int i = 0; i < dmgReceivers.Length; i++)
                {
                    var dr = dmgReceivers[i];
                    if (dr != null)
                    {
                        dr.ReceiveDamage = true;
                        dr.Active = true;
                        dr.enabled = true;
                    }
                }

                var npc = clone.GetComponent<UnitNPC>();
                if (npc != null)
                {
                    try { npc.ResetUnit(); } catch { }
                    try { npc.Spawn((SpawnReasonFlags)1); } catch { }
                    try { npc.RegisterUnit(); } catch { }
                    try
                    {
                        npc.UpdateMovement = true;
                        npc.Alert = true;
                        npc.InPursuit = true;
                        if (RuntimeMapEditor.IsPlayerReady(out var targetPlayer) && targetPlayer != null)
                        {
                            npc.m_Target = targetPlayer;
                        }
                        if (npc.NPCSimpleAI != null)
                        {
                            npc.NPCSimpleAI.enabled = true;
                            try { npc.NPCSimpleAI.InitializeUnit(); } catch { }
                            try { npc.NPCSimpleAI.OnSpawned(npc, (SpawnReasonFlags)1); } catch { }
                            npc.NPCSimpleAI.StartBehaviours();
                        }
                        var allBehaviours = clone.GetComponentsInChildren<Behaviour>(true);
                        for (int b = 0; b < allBehaviours.Length; b++)
                        {
                            var bh = allBehaviours[b];
                            if (bh == null) continue;
                            if (bh.GetIl2CppType().Name.IndexOf("BehaviorTree", StringComparison.OrdinalIgnoreCase) >= 0)
                            {
                                bh.enabled = true;
                                try
                                {
                                    var m = bh.GetType().GetMethod("EnableBehavior", System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.Instance, null, Type.EmptyTypes, null);
                                    if (m != null) m.Invoke(bh, null);
                                }
                                catch { }
                            }
                        }
                    }
                    catch { }
                }

                var health = clone.GetComponent<UnitHealth>();
                if (health != null)
                {
                    try
                    {
                        health.ResetUnit();
                        health.SetInvincible(false);
                        health.SetInvincibleInternal(false);
                    }
                    catch { }
                }

                var agent = clone.GetComponent<NavMeshAgent>();
                if (agent != null)
                {
                    agent.enabled = true;
                    agent.Warp(pt);
                    try
                    {
                        agent.isStopped = false;
                        if (RuntimeMapEditor.IsPlayerReady(out var targetPlayer) && targetPlayer != null && agent.isOnNavMesh)
                        {
                            agent.SetDestination(targetPlayer.transform.position);
                        }
                    }
                    catch { }
                }
                return clone;
            }
            catch (Exception ex)
            {
                Log($"[ZombiesEngine] SpawnConfiguredZombieFromTemplate warning: {ex.Message}");
                return null;
            }
        }

        private static void UpdateEasterEggAmbushSpawning()
        {
            if (!ShouldSuppressRoundWaveDeathCount()) return;
            if (ZombieTemplate == null || SpawnPoints.Count == 0) return;

            _ambushSpawnTimer -= Time.deltaTime;
            // Only top up when the native waves leave the arena nearly empty; never flood with extra clones.
            if (_ambushSpawnTimer <= 0f && RitualAmbushZombies.Count < 3 && _lastLiveEnemyCount < 5)
            {
                _ambushSpawnTimer = 2.5f;
                SpawnRitualAmbushZombie();
            }
        }

        private static void SpawnRitualAmbushZombie()
        {
            if (ZombieTemplate == null || SpawnPoints.Count == 0) return;
            if (RitualAmbushZombies.Count >= 6) return;
            Vector3 refPos = GetPlayerOrSpawnPos(out _, out _);
            Vector3 pt = PickUnlockedSpawnPoint(refPos);
            var clone = SpawnConfiguredZombieFromTemplate(ZombieTemplate, pt, 1.0f);
            if (clone != null)
            {
                RitualAmbushZombies.Add(clone);
                var npc = clone.GetComponent<UnitNPC>();
                if (npc != null) RitualAmbushNpcIds.Add(npc.GetInstanceID());
            }
        }

        private static void SpawnFallbackZombie()
        {
            if (SpawnPoints.Count == 0) return;
            Vector3 pt = PickUnlockedSpawnPoint();
            var clone = SpawnConfiguredZombieFromTemplate(ZombieTemplate, pt, 1.0f);
            if (clone != null)
            {
                FallbackZombies.Add(clone);
                _fallbackSpawnedThisRound++;
            }
        }

        public static void DrawHUD()
        {
            if (!Active) return;

            // Center Screen Interaction Prompt (Sker Ritual native terminology only)
            if (_currentHovered != null && !_currentHovered.Opened)
            {
                if (_promptStyle == null)
                {
                    _promptStyle = new GUIStyle();
                    _promptStyle.fontSize = 19;
                    _promptStyle.fontStyle = FontStyle.Bold;
                    _promptStyle.alignment = TextAnchor.MiddleCenter;
                    _promptStyle.normal.textColor = Color.white;
                }

                string text = "";
                switch (_currentHovered.Kind.ToLowerInvariant())
                {
                    case "door":
                    case "debris":
                    case "barrier":
                        text = IsMausoleumCryptGate(_currentHovered)
                            ? "Mausoleum Crypt Gate [Sealed — Unseal the Mausoleum Above]"
                            : $"[F] Open {_currentHovered.Name} [Cost: £{_currentHovered.Cost}]";
                        break;
                    case "weaponbuy":
                        text = $"[F] Buy {_currentHovered.Name} [Cost: £{_currentHovered.Cost}]";
                        break;
                    case "perk":
                    case "perkstation":
                        text = PowerOn ? $"[F] Drink {_currentHovered.Name} [Cost: £{_currentHovered.Cost}]" : $"[Requires Power] {_currentHovered.Name}";
                        break;
                    case "lifetoken":
                        text = $"[F] Buy Life Token [Cost: £{_currentHovered.Cost}]";
                        break;
                    case "ammocrate":
                        text = $"[F] Buy Ammunition [Cost: £{_currentHovered.Cost}]";
                        break;
                    case "powerswitch":
                        text = PowerOn ? "[Master Generator Active]" : "[F] Activate Master Generator";
                        break;
                    case "weaponcache":
                    case "mysterybox":
                        if (!IsWeaponCacheActiveAt(_currentHovered)) text = "Lucky is at another location";
                        else if (!PowerOn) text = "[Requires Power] Lucky's Weapon Cache";
                        else if (_boxRolling) text = "Lucky's Weapon Cache Spinning...";
                        else if (_boxPickupTimer > 0f && _activeWeaponCacheBox == _currentHovered) text = $"[F] Take {_boxRolledDisplayName}!";
                        else text = $"[F] Open Lucky's Weapon Cache [Cost: £{_currentHovered.Cost}]";
                        break;
                    case "supercharger":
                        text = PowerOn ? $"[F] Super Charger Upgrade [Cost: £{_currentHovered.Cost}]" : "[Requires Power] Super Charger";
                        break;
                    case "difficulty":
                        text = $"[F] Ritual Difficulty: {GetSelectedDifficultyLabel()} (Cycle)";
                        break;
                    case "easteregg":
                        text = GetEasterEggPrompt(_currentHovered);
                        break;
                }

                if (!string.IsNullOrEmpty(text))
                {
                    GUI.color = new Color(0f, 0f, 0f, 0.65f);
                    GUI.Box(new Rect(Screen.width / 2f - 260f, Screen.height / 2f + 50f, 520f, 36f), GUIContent.none);
                    GUI.color = Color.white;
                    GUI.Label(new Rect(Screen.width / 2f - 260f, Screen.height / 2f + 50f, 520f, 36f), text, _promptStyle);
                }
            }

            // Top Center Banner Announcement
            if (_bannerTimer > 0f && !string.IsNullOrEmpty(_bannerMessage))
            {
                if (_bannerStyle == null)
                {
                    _bannerStyle = new GUIStyle();
                    _bannerStyle.fontSize = 24;
                    _bannerStyle.fontStyle = FontStyle.Bold;
                    _bannerStyle.alignment = TextAnchor.MiddleCenter;
                }
                _bannerStyle.normal.textColor = new Color(1f, 0.95f, 0.5f, Mathf.Clamp01(_bannerTimer));

                GUI.color = new Color(0f, 0f, 0f, Mathf.Clamp01(_bannerTimer) * 0.7f);
                GUI.Box(new Rect(Screen.width / 2f - 350f, 60f, 700f, 46f), GUIContent.none);
                GUI.color = Color.white;
                GUI.Label(new Rect(Screen.width / 2f - 350f, 60f, 700f, 46f), _bannerMessage, _bannerStyle);
            }

            var objText = GetEasterEggObjectiveHudLine();
            if (!string.IsNullOrEmpty(objText))
            {
                if (_objectiveHeaderStyle == null)
                {
                    _objectiveHeaderStyle = new GUIStyle();
                    _objectiveHeaderStyle.fontSize = 11;
                    _objectiveHeaderStyle.fontStyle = FontStyle.Bold;
                    _objectiveHeaderStyle.alignment = TextAnchor.MiddleLeft;
                    _objectiveHeaderStyle.padding = new RectOffset(10, 10, 2, 0);
                    _objectiveHeaderStyle.normal.textColor = new Color(0.92f, 0.78f, 0.42f);
                }
                if (_objectiveStyle == null)
                {
                    _objectiveStyle = new GUIStyle();
                    _objectiveStyle.fontSize = 14;
                    _objectiveStyle.fontStyle = FontStyle.Bold;
                    _objectiveStyle.alignment = TextAnchor.MiddleLeft;
                    _objectiveStyle.wordWrap = true;
                    _objectiveStyle.padding = new RectOffset(10, 10, 0, 4);
                    _objectiveStyle.normal.textColor = new Color(0.96f, 0.94f, 0.90f);
                }
                var panelRect = new Rect(18f, 54f, 430f, 52f);
                GUI.color = new Color(0.06f, 0.03f, 0.03f, 0.72f);
                GUI.Box(panelRect, GUIContent.none);
                GUI.color = new Color(0.68f, 0.14f, 0.14f, 0.90f);
                GUI.Box(new Rect(panelRect.x, panelRect.y, panelRect.width, 3f), GUIContent.none);
                GUI.color = Color.white;
                GUI.Label(new Rect(panelRect.x, panelRect.y + 4f, panelRect.width, 18f), "MAIN OBJECTIVE  —  THE FIRST CHOIR", _objectiveHeaderStyle);
                GUI.Label(new Rect(panelRect.x, panelRect.y + 20f, panelRect.width, 30f), objText, _objectiveStyle);
            }

            // Top Center Sker Ritual Boss Health Bar during Moonlit Nave End Boss
            if (_naveBossActive && _naveBossMaxPhases > 0)
            {
                if (_bossBarTitleStyle == null)
                {
                    _bossBarTitleStyle = new GUIStyle();
                    _bossBarTitleStyle.fontSize = 15;
                    _bossBarTitleStyle.fontStyle = FontStyle.Bold;
                    _bossBarTitleStyle.alignment = TextAnchor.MiddleCenter;
                    _bossBarTitleStyle.normal.textColor = new Color(0.98f, 0.90f, 0.78f);
                }
                float barWidth = 480f;
                float barX = Screen.width / 2f - barWidth / 2f;
                float barY = 18f;
                float phaseFrac = _maxBossPhaseHp > 0f ? Mathf.Clamp01(_currentBossPhaseHp / _maxBossPhaseHp) : 1f;
                float ratio = Mathf.Clamp01(((_naveBossPhasesRemaining - 1) + phaseFrac) / _naveBossMaxPhases);

                GUI.color = new Color(0.05f, 0.02f, 0.02f, 0.85f);
                GUI.Box(new Rect(barX - 4f, barY - 22f, barWidth + 8f, 38f), GUIContent.none);
                GUI.color = new Color(0.22f, 0.05f, 0.05f, 0.95f);
                GUI.Box(new Rect(barX, barY, barWidth, 12f), GUIContent.none);
                GUI.color = new Color(0.85f, 0.14f, 0.16f, 0.98f);
                GUI.Box(new Rect(barX, barY, barWidth * ratio, 12f), GUIContent.none);
                GUI.color = Color.white;
                GUI.Label(new Rect(barX, barY - 22f, barWidth, 20f), $"THE FIRST CHOIR — CHOIR MASTER ({_naveBossPhasesRemaining}/{_naveBossMaxPhases})", _bossBarTitleStyle);
            }
        }

        private static void CacheNativeSkerAudioEvents()
        {
            if (_nativeAudioCached) return;
            try
            {
                var subtasks = Resources.FindObjectsOfTypeAll<ObjectiveSubtaskElement>();
                if (subtasks != null)
                {
                    for (int i = 0; i < subtasks.Length; i++)
                    {
                        var st = subtasks[i];
                        if (st == null) continue;
                        if (_sfxSubtaskComplete.IsNull && !st.CompleteSuccesfulAudioEvent.IsNull)
                            _sfxSubtaskComplete = st.CompleteSuccesfulAudioEvent;
                        if (_sfxFailure.IsNull && !st.CompleteFailureAudioEvent.IsNull)
                            _sfxFailure = st.CompleteFailureAudioEvent;
                    }
                }

                var subCompleteNotes = Resources.FindObjectsOfTypeAll<ObjectiveSubtaskCompleteNotificationElement>();
                if (subCompleteNotes != null)
                {
                    for (int i = 0; i < subCompleteNotes.Length; i++)
                    {
                        var el = subCompleteNotes[i];
                        if (el != null && _sfxSubtaskComplete.IsNull && !el.AudioEventNameRef.IsNull)
                        {
                            _sfxSubtaskComplete = el.AudioEventNameRef;
                            break;
                        }
                    }
                }

                var objNotes = Resources.FindObjectsOfTypeAll<ObjectiveNotificationElement>();
                if (objNotes != null)
                {
                    for (int i = 0; i < objNotes.Length; i++)
                    {
                        var el = objNotes[i];
                        if (el != null && _sfxObjectiveComplete.IsNull && !el.AudioEventNameRef.IsNull)
                        {
                            _sfxObjectiveComplete = el.AudioEventNameRef;
                            break;
                        }
                    }
                }

                var roundNotes = Resources.FindObjectsOfTypeAll<RoundEndNotificationElement>();
                if (roundNotes != null)
                {
                    for (int i = 0; i < roundNotes.Length; i++)
                    {
                        var el = roundNotes[i];
                        if (el != null && _sfxRoundComplete.IsNull && !el.AudioEventNameRef.IsNull)
                        {
                            _sfxRoundComplete = el.AudioEventNameRef;
                            break;
                        }
                    }
                }

                var perkNotes = Resources.FindObjectsOfTypeAll<PerkActivatedNotificationElement>();
                if (perkNotes != null)
                {
                    for (int i = 0; i < perkNotes.Length; i++)
                    {
                        var el = perkNotes[i];
                        if (el != null && _sfxPerkActivated.IsNull && !el.AudioEventNameRef.IsNull)
                        {
                            _sfxPerkActivated = el.AudioEventNameRef;
                            break;
                        }
                    }
                }

                var notifPanels = UnityEngine.Object.FindObjectsOfType<NotificationsPanel>(true);
                if (notifPanels != null)
                {
                    for (int p = 0; p < notifPanels.Length; p++)
                    {
                        var panel = notifPanels[p];
                        if (panel == null || panel.ElementPrefabs == null) continue;
                        for (int e = 0; e < panel.ElementPrefabs.Length; e++)
                        {
                            var go = panel.ElementPrefabs[e];
                            if (go == null) continue;
                            var subEl = go.GetComponent<ObjectiveSubtaskCompleteNotificationElement>();
                            if (subEl != null && _sfxSubtaskComplete.IsNull && !subEl.AudioEventNameRef.IsNull)
                                _sfxSubtaskComplete = subEl.AudioEventNameRef;
                            var objEl = go.GetComponent<ObjectiveNotificationElement>();
                            if (objEl != null && _sfxObjectiveComplete.IsNull && !objEl.AudioEventNameRef.IsNull)
                                _sfxObjectiveComplete = objEl.AudioEventNameRef;
                            var rndEl = go.GetComponent<RoundEndNotificationElement>();
                            if (rndEl != null && _sfxRoundComplete.IsNull && !rndEl.AudioEventNameRef.IsNull)
                                _sfxRoundComplete = rndEl.AudioEventNameRef;
                            var prkEl = go.GetComponent<PerkActivatedNotificationElement>();
                            if (prkEl != null && _sfxPerkActivated.IsNull && !prkEl.AudioEventNameRef.IsNull)
                                _sfxPerkActivated = prkEl.AudioEventNameRef;
                        }
                    }
                }

                if (_sfxObjectiveComplete.IsNull && !_sfxSubtaskComplete.IsNull)
                    _sfxObjectiveComplete = _sfxSubtaskComplete;
                if (_sfxSubtaskComplete.IsNull && !_sfxObjectiveComplete.IsNull)
                    _sfxSubtaskComplete = _sfxObjectiveComplete;

                _nativeAudioCached = !_sfxSubtaskComplete.IsNull || !_sfxObjectiveComplete.IsNull;
                if (_nativeAudioCached)
                {
                    Log("[ZombiesEngine] Cached native Sker Ritual FMOD objective/task completion sounds.");
                }
            }
            catch (Exception ex)
            {
                Log($"[ZombiesEngine] CacheNativeSkerAudioEvents note: {ex.Message}");
            }
        }

        private static bool TryPlayFmodEvent(EventReference evt)
        {
            if (evt.IsNull) return false;
            try
            {
                var listenerPos = Camera.main != null ? Camera.main.transform.position : GetPlayerOrSpawnPos(out _, out _);
                RuntimeManager.PlayOneShot(evt, listenerPos);
                return true;
            }
            catch
            {
                return false;
            }
        }

        private static void PlayTaskCompleteSound(bool majorObjective = false)
        {
            CacheNativeSkerAudioEvents();
            var primary = majorObjective ? _sfxObjectiveComplete : _sfxSubtaskComplete;
            if (TryPlayFmodEvent(primary)) return;
            var secondary = majorObjective ? _sfxSubtaskComplete : _sfxObjectiveComplete;
            if (TryPlayFmodEvent(secondary)) return;
            if (TryPlayFmodEvent(_sfxRoundComplete)) return;
            PlayProceduralTone(majorObjective ? 660f : 587.33f, majorObjective ? 0.55f : 0.35f, true);
        }

        private static void PlayProceduralTone(float freq, float duration, bool harmonic = false)
        {
            try
            {
                if (_audioSource == null)
                {
                    var go = new GameObject("ZombiesAudio");
                    _audioSource = go.AddComponent<AudioSource>();
                    _audioSource.volume = 0.5f;
                    _audioSource.spatialBlend = 0f;
                }
                int sampleRate = 22050;
                int samples = Mathf.Clamp(Mathf.RoundToInt(sampleRate * Mathf.Max(0.08f, duration)), 512, sampleRate * 2);
                var data = new float[samples];
                for (int i = 0; i < samples; i++)
                {
                    float t = (float)i / sampleRate;
                    float env = Mathf.Exp(-t * (4.5f / Mathf.Max(0.1f, duration)));
                    float v = Mathf.Sin(2f * Mathf.PI * freq * t);
                    if (harmonic)
                    {
                        v = (v * 0.65f) + (Mathf.Sin(2f * Mathf.PI * (freq * 1.5f) * t) * 0.35f);
                    }
                    data[i] = v * env * 0.32f;
                }
                var clip = AudioClip.Create("ZombiesTone", samples, 1, sampleRate, false);
                clip.SetData(new Il2CppInterop.Runtime.InteropTypes.Arrays.Il2CppStructArray<float>(data), 0);
                _audioSource.PlayOneShot(clip, 0.7f);
                UnityEngine.Object.Destroy(clip, duration + 0.5f);
            }
            catch { }
        }

        private static void PlaySound(float freq, float duration)
        {
            CacheNativeSkerAudioEvents();
            if (freq <= 240f && TryPlayFmodEvent(_sfxFailure)) return;
            PlayProceduralTone(freq, duration, false);
        }

        private static void Log(string msg)
        {
            try { MapEditorPlugin.Logger.LogInfo(msg); } catch { }
        }

        internal sealed class ZombiesInteractive
        {
            public GameObject Object;
            public Collider Collider;
            public string Kind;
            public string Name;
            public int Cost;
            public string AssetKey;
            public bool Opened;
        }
    }
}
