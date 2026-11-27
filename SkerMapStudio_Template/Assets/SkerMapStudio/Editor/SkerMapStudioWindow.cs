using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Text;
using Unity.AI.Navigation;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.AI;
using UnityEngine.Networking;
using UnityEngine.Rendering;
using UnityEngine.Rendering.HighDefinition;
using UnityEngine.SceneManagement;

namespace SkerMapStudio.Editor
{
    [InitializeOnLoad]
    public static class SkerMarkerSceneGizmos
    {
        static SkerMarkerSceneGizmos()
        {
            SceneView.duringSceneGui += OnSceneGUI;
        }

        private static void OnSceneGUI(SceneView view)
        {
            var scene = SceneManager.GetActiveScene();
            if (!scene.IsValid()) return;

            var roots = scene.GetRootGameObjects();
            for (int r = 0; r < roots.Length; r++)
            {
                var transforms = roots[r].GetComponentsInChildren<Transform>(true);
                for (int i = 0; i < transforms.Length; i++)
                {
                    var t = transforms[i];
                    if (t == null) continue;
                    string n = t.gameObject.name;
                    if (!n.StartsWith("Sker_", StringComparison.OrdinalIgnoreCase)) continue;

                    Color col = Color.cyan;
                    if (n.StartsWith("Sker_PlayerSpawn", StringComparison.OrdinalIgnoreCase)) col = Color.green;
                    else if (n.StartsWith("Sker_EnemySpawner", StringComparison.OrdinalIgnoreCase)) col = Color.red;
                    else if (n.StartsWith("Sker_Door", StringComparison.OrdinalIgnoreCase)) col = new Color(1f, 0.65f, 0.1f);
                    else if (n.StartsWith("Sker_Perk", StringComparison.OrdinalIgnoreCase)) col = Color.magenta;
                    else if (n.StartsWith("Sker_WallBuy", StringComparison.OrdinalIgnoreCase)) col = Color.yellow;

                    Handles.color = col;
                    Handles.DrawWireCube(t.position + Vector3.up * 0.9f, new Vector3(0.8f, 1.8f, 0.8f));
                    Handles.ArrowHandleCap(0, t.position + Vector3.up * 0.5f, t.rotation, 1.2f, EventType.Repaint);
                    Handles.Label(t.position + Vector3.up * 2.1f, n);
                }
            }
        }
    }

    public class SkerMapStudioWindow : EditorWindow
    {
        private int _tab;
        private readonly string[] _tabs = { "1. Scene & Palette", "2. Validate & Build", "3. Upload (mod.io)" };
        private Vector2 _scroll;

        // Palette options
        private string _doorLabel = "Zone2";
        private int _doorCost = 1000;
        private string _wallBuyWeapon = "Shotgun";
        private int _wallBuyCost = 1500;
        private int _perkIndex;
        private readonly string[] _perkOptions = { "Health", "Reload", "Speed", "FireRate", "Stamina" };
        private int _perkCost = 2000;
        private string _eeName = "Skull_1";

        // Package metadata
        private string _mapId = "my_custom_map";
        private string _mapName = "My Custom Map";
        private string _author = "Community Creator";
        private string _version = "1.0.0";
        private string _description = "A custom Sker Ritual Horde map built with Sker Map Studio.";
        private readonly string[] _hostScenes = { "Castle", "Forest", "SkerHotel", "TrainStation", "House", "Beach" };
        private int _hostSceneIndex;
        private string _portableCustomMapsDir = @"D:\SteamLibrary\steamapps\common\SkerRitualBepInEx\SkerCatacombs_Portable\CustomMaps";
        private bool _copyToPortableOnBuild = true;
        private string _lastBuiltSkermap = "";
        private string _lastStatus = "Ready.";
        private readonly List<string> _validationMessages = new List<string>();

        // mod.io upload
        private string _modIoGameId = "14866";
        private string _modIoOAuthToken = "";
        private string _modIoSummary = "";
        private string _modIoUploadStatus = "Fill in your mod.io Game ID & OAuth2 Token, or use the mod.io web uploader.";

        [MenuItem("Sker Tools/Map Studio")]
        public static void ShowWindow()
        {
            var win = GetWindow<SkerMapStudioWindow>("Sker Map Studio");
            win.minSize = new Vector2(460f, 560f);
        }

        private void OnGUI()
        {
            EditorGUILayout.Space(6);
            EditorGUILayout.LabelField("Sker Ritual — Community Map Studio", EditorStyles.boldLabel);
            EditorGUILayout.LabelField($"Unity {Application.unityVersion}  |  Target: SkerCatacombs_Portable (.skermap)", EditorStyles.miniLabel);
            EditorGUILayout.Space(4);

            _tab = GUILayout.Toolbar(_tab, _tabs);
            EditorGUILayout.Space(6);

            _scroll = EditorGUILayout.BeginScrollView(_scroll);
            switch (_tab)
            {
                case 0: DrawSceneAndPaletteTab(); break;
                case 1: DrawValidateAndBuildTab(); break;
                case 2: DrawModIoUploadTab(); break;
            }
            EditorGUILayout.EndScrollView();

            EditorGUILayout.Space(4);
            EditorGUILayout.HelpBox(_lastStatus, MessageType.Info);
        }

        private void DrawSceneAndPaletteTab()
        {
            EditorGUILayout.LabelField("Starter Scene", EditorStyles.boldLabel);
            if (GUILayout.Button("Create New Starter Map Scene (HDRP + NavMesh + Anchors)", GUILayout.Height(30)))
            {
                CreateStarterScene();
            }

            EditorGUILayout.Space(10);
            EditorGUILayout.LabelField("One-Click Anchor & Prop Palette", EditorStyles.boldLabel);
            EditorGUILayout.LabelField("Objects are placed in the correct hierarchy parent automatically.", EditorStyles.miniLabel);

            EditorGUILayout.BeginHorizontal();
            if (GUILayout.Button("+ Player Spawn")) SpawnMarker("Spawners", "Sker_PlayerSpawn", PrimitiveType.Capsule, Color.green, true);
            if (GUILayout.Button("+ Enemy Spawner")) SpawnNextEnemySpawner();
            EditorGUILayout.EndHorizontal();

            EditorGUILayout.Space(6);
            EditorGUILayout.LabelField("Buyable Door", EditorStyles.miniBoldLabel);
            EditorGUILayout.BeginHorizontal();
            _doorLabel = EditorGUILayout.TextField("Label", _doorLabel);
            _doorCost = EditorGUILayout.IntField("Cost", _doorCost);
            if (GUILayout.Button("+ Door", GUILayout.Width(90)))
            {
                var go = SpawnMarker("BuyableDoors", $"Sker_Door_{SanitizeToken(_doorLabel)}_{Mathf.Max(0, _doorCost)}", PrimitiveType.Cube, new Color(1f, 0.55f, 0.1f), false);
                go.transform.localScale = new Vector3(3.2f, 3.2f, 0.4f);
            }
            EditorGUILayout.EndHorizontal();

            EditorGUILayout.Space(4);
            EditorGUILayout.LabelField("Wall Buy", EditorStyles.miniBoldLabel);
            EditorGUILayout.BeginHorizontal();
            _wallBuyWeapon = EditorGUILayout.TextField("Weapon", _wallBuyWeapon);
            _wallBuyCost = EditorGUILayout.IntField("Cost", _wallBuyCost);
            if (GUILayout.Button("+ WallBuy", GUILayout.Width(90)))
            {
                SpawnMarker("Interactives", $"Sker_WallBuy_{SanitizeToken(_wallBuyWeapon)}_{Mathf.Max(0, _wallBuyCost)}", PrimitiveType.Cube, Color.yellow, false);
            }
            EditorGUILayout.EndHorizontal();

            EditorGUILayout.Space(4);
            EditorGUILayout.LabelField("Perk Machine", EditorStyles.miniBoldLabel);
            EditorGUILayout.BeginHorizontal();
            _perkIndex = EditorGUILayout.Popup(_perkIndex, _perkOptions);
            _perkCost = EditorGUILayout.IntField("Cost", _perkCost);
            if (GUILayout.Button("+ Perk", GUILayout.Width(90)))
            {
                var go = SpawnMarker("Interactives", $"Sker_Perk_{_perkOptions[_perkIndex]}_{Mathf.Max(0, _perkCost)}", PrimitiveType.Cylinder, Color.magenta, false);
                go.transform.localScale = new Vector3(1.1f, 1.3f, 1.1f);
            }
            EditorGUILayout.EndHorizontal();

            EditorGUILayout.Space(8);
            EditorGUILayout.LabelField("Core Interactives", EditorStyles.miniBoldLabel);
            EditorGUILayout.BeginHorizontal();
            if (GUILayout.Button("+ Weapon Cache (950)")) SpawnMarker("Interactives", "Sker_WeaponCache_950", PrimitiveType.Cube, Color.cyan, false);
            if (GUILayout.Button("+ Ammo Crate (500)")) SpawnMarker("Interactives", "Sker_AmmoCrate_500", PrimitiveType.Cube, Color.blue, false);
            EditorGUILayout.EndHorizontal();

            EditorGUILayout.BeginHorizontal();
            if (GUILayout.Button("+ Life Token (1500)")) SpawnMarker("Interactives", "Sker_LifeToken_1500", PrimitiveType.Sphere, Color.white, false);
            if (GUILayout.Button("+ Power Switch")) SpawnMarker("Interactives", "Sker_PowerSwitch", PrimitiveType.Cube, Color.red, false);
            EditorGUILayout.EndHorizontal();

            EditorGUILayout.BeginHorizontal();
            if (GUILayout.Button("+ Supercharger (5000)")) SpawnMarker("Interactives", "Sker_SuperCharger_5000", PrimitiveType.Cylinder, new Color(0.2f, 0.9f, 1f), false);
            if (GUILayout.Button("+ Difficulty Altar")) SpawnMarker("Interactives", "Sker_Difficulty", PrimitiveType.Cylinder, new Color(0.8f, 0.2f, 0.2f), false);
            EditorGUILayout.EndHorizontal();

            EditorGUILayout.Space(6);
            EditorGUILayout.BeginHorizontal();
            _eeName = EditorGUILayout.TextField("EE Marker", _eeName);
            if (GUILayout.Button("+ Sker_EE", GUILayout.Width(90)))
            {
                SpawnMarker("Interactives", $"Sker_EE_{SanitizeToken(_eeName)}", PrimitiveType.Sphere, new Color(0.5f, 1f, 0.5f), false);
            }
            EditorGUILayout.EndHorizontal();
        }

        private void DrawValidateAndBuildTab()
        {
            EditorGUILayout.LabelField("Map Metadata (manifest.json)", EditorStyles.boldLabel);
            _mapId = EditorGUILayout.TextField("Map ID (slug)", _mapId);
            _mapName = EditorGUILayout.TextField("Display Name", _mapName);
            _author = EditorGUILayout.TextField("Author", _author);
            _version = EditorGUILayout.TextField("Version", _version);
            _hostSceneIndex = EditorGUILayout.Popup("Host Scene", _hostSceneIndex, _hostScenes);
            EditorGUILayout.LabelField("Description");
            _description = EditorGUILayout.TextArea(_description, GUILayout.Height(48));

            EditorGUILayout.Space(6);
            _copyToPortableOnBuild = EditorGUILayout.Toggle("Copy to CustomMaps/ on Build", _copyToPortableOnBuild);
            if (_copyToPortableOnBuild)
            {
                _portableCustomMapsDir = EditorGUILayout.TextField("CustomMaps Folder", _portableCustomMapsDir);
            }

            EditorGUILayout.Space(8);
            EditorGUILayout.BeginHorizontal();
            if (GUILayout.Button("1. Validate Map", GUILayout.Height(28))) ValidateActiveScene();
            if (GUILayout.Button("2. Bake NavMesh", GUILayout.Height(28))) BakeSceneNavMesh();
            if (GUILayout.Button("3. Capture Preview", GUILayout.Height(28))) CapturePreviewImage();
            EditorGUILayout.EndHorizontal();

            EditorGUILayout.Space(4);
            GUI.backgroundColor = new Color(0.4f, 0.95f, 0.55f);
            if (GUILayout.Button("4. Build .skermap Package", GUILayout.Height(36)))
            {
                BuildSkerMapPackage();
            }
            GUI.backgroundColor = Color.white;

            if (_validationMessages.Count > 0)
            {
                EditorGUILayout.Space(6);
                foreach (var msg in _validationMessages)
                {
                    EditorGUILayout.LabelField("• " + msg, EditorStyles.wordWrappedLabel);
                }
            }
        }

        private void DrawModIoUploadTab()
        {
            EditorGUILayout.LabelField("Community Sharing (mod.io)", EditorStyles.boldLabel);
            EditorGUILayout.HelpBox(
                "Upload your .skermap package to mod.io so any player with SkerCatacombs_Portable can browse & install it directly inside Sker Ritual's Map Selection menu.",
                MessageType.None);

            _modIoGameId = EditorGUILayout.TextField("mod.io Game ID", _modIoGameId);
            _modIoOAuthToken = EditorGUILayout.PasswordField("OAuth2 Access Token", _modIoOAuthToken);
            _modIoSummary = EditorGUILayout.TextField("Short Summary", string.IsNullOrEmpty(_modIoSummary) ? _description : _modIoSummary);

            EditorGUILayout.BeginHorizontal();
            _lastBuiltSkermap = EditorGUILayout.TextField(".skermap File", _lastBuiltSkermap);
            if (GUILayout.Button("Browse", GUILayout.Width(70)))
            {
                string picked = EditorUtility.OpenFilePanel("Select .skermap package", "Assets/SkerMapStudio/Output", "skermap");
                if (!string.IsNullOrEmpty(picked)) _lastBuiltSkermap = picked;
            }
            EditorGUILayout.EndHorizontal();

            EditorGUILayout.Space(6);
            EditorGUILayout.BeginHorizontal();
            if (GUILayout.Button("Upload .skermap to mod.io", GUILayout.Height(30)))
            {
                UploadToModIo();
            }
            if (GUILayout.Button("Open mod.io Website", GUILayout.Height(30)))
            {
                Application.OpenURL("https://mod.io");
            }
            EditorGUILayout.EndHorizontal();

            EditorGUILayout.Space(4);
            EditorGUILayout.HelpBox(_modIoUploadStatus, MessageType.None);
        }

        private void CreateStarterScene()
        {
            var scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            var root = new GameObject("CustomMap_Root");
            var arch = new GameObject("Architecture"); arch.transform.SetParent(root.transform, false);
            var doors = new GameObject("BuyableDoors"); doors.transform.SetParent(root.transform, false);
            var props = new GameObject("Props"); props.transform.SetParent(root.transform, false);
            var interactives = new GameObject("Interactives"); interactives.transform.SetParent(root.transform, false);
            var lighting = new GameObject("Lighting"); lighting.transform.SetParent(root.transform, false);
            var spawners = new GameObject("Spawners"); spawners.transform.SetParent(root.transform, false);

            // Starter floor + perimeter walls
            var floor = GameObject.CreatePrimitive(PrimitiveType.Cube);
            floor.name = "Starter_Floor";
            floor.transform.SetParent(arch.transform, false);
            floor.transform.position = new Vector3(0f, -0.5f, 0f);
            floor.transform.localScale = new Vector3(40f, 1f, 40f);
            floor.isStatic = true;

            CreateWall(arch.transform, "Wall_North", new Vector3(0f, 2.5f, 20f), new Vector3(40f, 6f, 1f));
            CreateWall(arch.transform, "Wall_South", new Vector3(0f, 2.5f, -20f), new Vector3(40f, 6f, 1f));
            CreateWall(arch.transform, "Wall_East", new Vector3(20f, 2.5f, 0f), new Vector3(1f, 6f, 40f));
            CreateWall(arch.transform, "Wall_West", new Vector3(-20f, 2.5f, 0f), new Vector3(1f, 6f, 40f));

            // HDRP Directional Light & Global Volume
            var sunGo = new GameObject("Directional_Light");
            sunGo.transform.SetParent(lighting.transform, false);
            sunGo.transform.rotation = Quaternion.Euler(45f, -35f, 0f);
            var light = sunGo.AddComponent<Light>();
            light.type = LightType.Directional;
            light.intensity = 6f;

            var volGo = new GameObject("CustomMap_HDRP_Volume");
            volGo.transform.SetParent(lighting.transform, false);
            var vol = volGo.AddComponent<Volume>();
            vol.isGlobal = true;
            vol.priority = 100f;

            // NavMeshSurface
            var navSurface = arch.AddComponent<NavMeshSurface>();
            navSurface.collectObjects = CollectObjects.All;
            navSurface.BuildNavMesh();

            // Essential anchors
            var pSpawn = new GameObject("Sker_PlayerSpawn");
            pSpawn.transform.SetParent(spawners.transform, false);
            pSpawn.transform.position = new Vector3(0f, 0.2f, -8f);

            var e1 = new GameObject("Sker_EnemySpawner_1");
            e1.transform.SetParent(spawners.transform, false);
            e1.transform.position = new Vector3(-12f, 0.2f, 12f);

            var e2 = new GameObject("Sker_EnemySpawner_2");
            e2.transform.SetParent(spawners.transform, false);
            e2.transform.position = new Vector3(12f, 0.2f, 12f);

            Directory.CreateDirectory("Assets/SkerMapStudio/Scenes");
            string scenePath = $"Assets/SkerMapStudio/Scenes/{SanitizeToken(_mapId)}.unity";
            EditorSceneManager.SaveScene(scene, scenePath);
            AssetDatabase.Refresh();
            _lastStatus = $"Created starter scene at {scenePath} with NavMesh + PlayerSpawn + 2 EnemySpawners.";
        }

        private static void CreateWall(Transform parent, string name, Vector3 pos, Vector3 scale)
        {
            var w = GameObject.CreatePrimitive(PrimitiveType.Cube);
            w.name = name;
            w.transform.SetParent(parent, false);
            w.transform.position = pos;
            w.transform.localScale = scale;
            w.isStatic = true;
        }

        private void SpawnNextEnemySpawner()
        {
            int next = 1;
            var existing = FindObjectsByType<Transform>(FindObjectsSortMode.None);
            foreach (var t in existing)
            {
                if (t.name.StartsWith("Sker_EnemySpawner_", StringComparison.OrdinalIgnoreCase))
                {
                    if (int.TryParse(t.name.Substring("Sker_EnemySpawner_".Length), out int idx) && idx >= next)
                        next = idx + 1;
                }
            }
            SpawnMarker("Spawners", $"Sker_EnemySpawner_{next}", PrimitiveType.Capsule, Color.red, true);
        }

        private GameObject SpawnMarker(string parentName, string objName, PrimitiveType visualType, Color tint, bool isAnchorOnly)
        {
            var parent = GameObject.Find(parentName);
            if (parent == null) parent = new GameObject(parentName);

            GameObject go;
            if (isAnchorOnly)
            {
                go = new GameObject(objName);
            }
            else
            {
                go = GameObject.CreatePrimitive(visualType);
                go.name = objName;
                var mr = go.GetComponent<MeshRenderer>();
                if (mr != null && mr.sharedMaterial != null)
                {
                    var mat = new Material(mr.sharedMaterial);
                    mat.color = tint;
                    mr.sharedMaterial = mat;
                }
            }

            go.transform.SetParent(parent.transform, false);
            Vector3 pos = Vector3.zero;
            if (SceneView.lastActiveSceneView != null)
            {
                pos = SceneView.lastActiveSceneView.pivot;
                pos.y = Mathf.Max(0f, pos.y);
            }
            go.transform.position = pos;
            Selection.activeGameObject = go;
            EditorSceneManager.MarkSceneDirty(SceneManager.GetActiveScene());
            _lastStatus = $"Spawned '{objName}' under '{parentName}'.";
            return go;
        }

        private bool ValidateActiveScene()
        {
            _validationMessages.Clear();
            var scene = SceneManager.GetActiveScene();
            if (!scene.IsValid() || string.IsNullOrEmpty(scene.path))
                _validationMessages.Add("FAIL: Save your active scene inside Assets/ first.");

            bool hasPlayerSpawn = GameObject.Find("Sker_PlayerSpawn") != null;
            if (!hasPlayerSpawn)
                _validationMessages.Add("FAIL: Missing 'Sker_PlayerSpawn' inside Spawners/.");

            int spawnerCount = 0;
            foreach (var t in FindObjectsByType<Transform>(FindObjectsSortMode.None))
            {
                if (t.name.StartsWith("Sker_EnemySpawner_", StringComparison.OrdinalIgnoreCase))
                    spawnerCount++;
            }
            if (spawnerCount == 0)
                _validationMessages.Add("FAIL: Add at least one 'Sker_EnemySpawner_1' inside Spawners/.");

            var nav = FindFirstObjectByType<NavMeshSurface>();
            if (nav == null || nav.navMeshData == null)
                _validationMessages.Add("WARN: No baked NavMeshSurface found. Click '2. Bake NavMesh' before building.");

            if (_validationMessages.Count == 0)
            {
                _validationMessages.Add($"PASS: Scene '{scene.name}' ready ({spawnerCount} enemy spawner(s), PlayerSpawn & NavMesh OK).");
                _lastStatus = "Validation passed!";
                return true;
            }

            _lastStatus = "Validation reported issues (see list above).";
            return false;
        }

        private void BakeSceneNavMesh()
        {
            var nav = FindFirstObjectByType<NavMeshSurface>();
            if (nav == null)
            {
                var arch = GameObject.Find("Architecture") ?? new GameObject("Architecture");
                nav = arch.AddComponent<NavMeshSurface>();
            }
            nav.BuildNavMesh();
            EditorSceneManager.MarkSceneDirty(SceneManager.GetActiveScene());
            _lastStatus = "NavMesh baked successfully.";
        }

        private string GetPreviewOutputPath()
        {
            Directory.CreateDirectory("Assets/SkerMapStudio/Output");
            return Path.Combine("Assets/SkerMapStudio/Output", SanitizeToken(_mapId) + "_preview.png");
        }

        private void CapturePreviewImage()
        {
            var cam = SceneView.lastActiveSceneView != null ? SceneView.lastActiveSceneView.camera : Camera.main;
            if (cam == null)
            {
                _lastStatus = "Open a Scene View to capture a preview screenshot.";
                return;
            }

            int w = 1280, h = 720;
            var rt = new RenderTexture(w, h, 24);
            var oldRt = cam.targetTexture;
            cam.targetTexture = rt;
            cam.Render();
            RenderTexture.active = rt;
            var tex = new Texture2D(w, h, TextureFormat.RGB24, false);
            tex.ReadPixels(new Rect(0, 0, w, h), 0, 0);
            tex.Apply();
            cam.targetTexture = oldRt;
            RenderTexture.active = null;
            DestroyImmediate(rt);

            string outPath = GetPreviewOutputPath();
            File.WriteAllBytes(outPath, tex.EncodeToPNG());
            DestroyImmediate(tex);
            _lastStatus = $"Saved preview screenshot to {outPath}";
        }

        private void BuildSkerMapPackage()
        {
            var scene = SceneManager.GetActiveScene();
            if (!scene.IsValid() || string.IsNullOrEmpty(scene.path))
            {
                _lastStatus = "Save your scene before building.";
                return;
            }

            EditorSceneManager.SaveScene(scene);

            string slug = SanitizeToken(_mapId);
            string tempBundleDir = $"Assets/SkerMapStudio/Output/Bundles_{slug}";
            if (Directory.Exists(tempBundleDir)) Directory.Delete(tempBundleDir, true);
            Directory.CreateDirectory(tempBundleDir);

            var builds = new[]
            {
                new AssetBundleBuild
                {
                    assetBundleName = "map.bundle",
                    assetNames = new[] { scene.path }
                }
            };

            BuildPipeline.BuildAssetBundles(tempBundleDir, builds, BuildAssetBundleOptions.ChunkBasedCompression, BuildTarget.StandaloneWindows64);
            string builtBundle = Path.Combine(tempBundleDir, "map.bundle");
            if (!File.Exists(builtBundle))
            {
                _lastStatus = "AssetBundle build failed — check Unity Console.";
                return;
            }

            string pkgStaging = $"Assets/SkerMapStudio/Output/Pkg_{slug}";
            if (Directory.Exists(pkgStaging)) Directory.Delete(pkgStaging, true);
            Directory.CreateDirectory(pkgStaging);

            File.Copy(builtBundle, Path.Combine(pkgStaging, "map.bundle"), true);

            string previewSrc = GetPreviewOutputPath();
            if (!File.Exists(previewSrc)) CapturePreviewImage();
            if (File.Exists(previewSrc))
                File.Copy(previewSrc, Path.Combine(pkgStaging, "preview.png"), true);

            string manifestJson =
                "{\n" +
                $"  \"id\": \"{EscapeJson(slug)}\",\n" +
                $"  \"name\": \"{EscapeJson(_mapName)}\",\n" +
                $"  \"author\": \"{EscapeJson(_author)}\",\n" +
                $"  \"version\": \"{EscapeJson(_version)}\",\n" +
                $"  \"description\": \"{EscapeJson(_description)}\",\n" +
                $"  \"hostScene\": \"{_hostScenes[_hostSceneIndex]}\",\n" +
                "  \"bundleFile\": \"map.bundle\",\n" +
                "  \"previewFile\": \"preview.png\",\n" +
                "  \"minLoaderVersion\": \"1.6.0\"\n" +
                "}\n";
            File.WriteAllText(Path.Combine(pkgStaging, "manifest.json"), manifestJson, Encoding.UTF8);

            string outSkermap = Path.GetFullPath($"Assets/SkerMapStudio/Output/{slug}.skermap");
            if (File.Exists(outSkermap)) File.Delete(outSkermap);
            ZipFile.CreateFromDirectory(pkgStaging, outSkermap, System.IO.Compression.CompressionLevel.Optimal, false);
            _lastBuiltSkermap = outSkermap;

            if (_copyToPortableOnBuild && !string.IsNullOrWhiteSpace(_portableCustomMapsDir))
            {
                Directory.CreateDirectory(_portableCustomMapsDir);
                File.Copy(outSkermap, Path.Combine(_portableCustomMapsDir, $"{slug}.skermap"), true);
            }

            _lastStatus = $"Built '{slug}.skermap'!" + (_copyToPortableOnBuild ? " Copied to CustomMaps/." : "");
            EditorUtility.RevealInFinder(outSkermap);
        }

        private void UploadToModIo()
        {
            if (string.IsNullOrWhiteSpace(_modIoGameId) || string.IsNullOrWhiteSpace(_modIoOAuthToken) || !File.Exists(_lastBuiltSkermap))
            {
                _modIoUploadStatus = "Provide Game ID, OAuth2 Token, and a valid .skermap file.";
                return;
            }

            _modIoUploadStatus = "Uploading mod metadata to mod.io...";
            var form = new WWWForm();
            form.AddField("name", _mapName);
            form.AddField("summary", string.IsNullOrWhiteSpace(_modIoSummary) ? _description : _modIoSummary);
            form.AddField("description", _description);

            var req = UnityWebRequest.Post($"https://api.mod.io/v1/games/{_modIoGameId}/mods", form);
            req.SetRequestHeader("Authorization", "Bearer " + _modIoOAuthToken.Trim());
            var op = req.SendWebRequest();
            op.completed += _ =>
            {
                if (req.result != UnityWebRequest.Result.Success)
                {
                    _modIoUploadStatus = $"mod.io error: {req.error} — {req.downloadHandler.text}";
                    req.Dispose();
                    return;
                }
                _modIoUploadStatus = "Mod profile created! Upload your .skermap file on mod.io or attach via modfile endpoint.";
                req.Dispose();
            };
        }

        private static string SanitizeToken(string input)
        {
            if (string.IsNullOrWhiteSpace(input)) return "custom_map";
            var sb = new StringBuilder(input.Length);
            foreach (char c in input)
            {
                if (char.IsLetterOrDigit(c) || c == '_' || c == '-') sb.Append(c);
                else if (c == ' ') sb.Append('_');
            }
            return sb.Length > 0 ? sb.ToString() : "custom_map";
        }

        private static string EscapeJson(string s)
        {
            return (s ?? "").Replace("\\", "\\\\").Replace("\"", "\\\"").Replace("\r", "").Replace("\n", "\\n");
        }
    }
}
