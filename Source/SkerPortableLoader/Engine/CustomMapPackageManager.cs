using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Net.Http;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Threading.Tasks;
using UnityEngine;
using WalesInteractive.Game;

namespace SkerRitualMapEditor
{
    [System.Reflection.Obfuscation(Exclude = true, ApplyToMembers = true)]
    internal sealed class CustomMapManifest
    {
        public string id { get; set; } = string.Empty;
        public string name { get; set; } = string.Empty;
        public string author { get; set; } = "Community Creator";
        public string version { get; set; } = "1.0.0";
        public string description { get; set; } = string.Empty;
        public string hostScene { get; set; } = "Castle";
        public string bundleFile { get; set; } = "map.bundle";
        public string previewFile { get; set; } = "preview.png";
        public string minLoaderVersion { get; set; } = "1.6.0";
    }

    [System.Reflection.Obfuscation(Exclude = true, ApplyToMembers = true)]
    internal sealed class ModIoConfig
    {
        public int gameId { get; set; } = 0;
        public string apiKey { get; set; } = string.Empty;
        public string apiBaseUrl { get; set; } = "https://api.mod.io/v1";
    }

    internal sealed class ModIoListing
    {
        public int ModId { get; set; }
        public string Name { get; set; } = string.Empty;
        public string Author { get; set; } = string.Empty;
        public string Summary { get; set; } = string.Empty;
        public string DownloadUrl { get; set; } = string.Empty;
        public string FileName { get; set; } = string.Empty;
        public long FileSizeBytes { get; set; }
    }

    internal sealed class CustomMapEntry
    {
        public string Id { get; set; } = string.Empty;
        public string Name { get; set; } = string.Empty;
        public string Author { get; set; } = "Unknown";
        public string Version { get; set; } = "1.0.0";
        public string Description { get; set; } = string.Empty;
        public SceneId HostScene { get; set; } = SceneId.Castle;
        public string PackagePath { get; set; } = string.Empty;
        public string ExtractedBundlePath { get; set; } = string.Empty;
        public string PreviewImagePath { get; set; } = string.Empty;
        public bool IsBuiltIn { get; set; }
        public Sprite PreviewSprite { get; set; }
    }

    internal static class CustomMapPackageManager
    {
        private static readonly List<CustomMapEntry> _installedMaps = new List<CustomMapEntry>();
        private static readonly Dictionary<string, CustomMapEntry> _byId = new Dictionary<string, CustomMapEntry>(StringComparer.OrdinalIgnoreCase);
        private static readonly Dictionary<string, Sprite> _spriteCache = new Dictionary<string, Sprite>(StringComparer.OrdinalIgnoreCase);
        private static readonly HttpClient _http = new HttpClient { Timeout = TimeSpan.FromMinutes(5) };

        private static bool _modIoBusy;
        private static string _modIoStatus = "Ready. Configure CustomMaps/modio_config.json or paste a direct .skermap URL.";
        private static readonly List<ModIoListing> _modIoListings = new List<ModIoListing>();
        private static ModIoConfig _modIoConfig = new ModIoConfig();

        internal static IReadOnlyList<CustomMapEntry> InstalledMaps => _installedMaps;
        internal static bool ModIoBusy => _modIoBusy;
        internal static string ModIoStatus => _modIoStatus;
        internal static IReadOnlyList<ModIoListing> ModIoListings => _modIoListings;
        internal static ModIoConfig CurrentModIoConfig => _modIoConfig;

        internal static string CustomMapsDir
        {
            get
            {
                string root = !string.IsNullOrEmpty(StandaloneBootstrap.LauncherDir)
                    ? StandaloneBootstrap.LauncherDir
                    : (!string.IsNullOrEmpty(StandaloneBootstrap.PortableRootDir)
                        ? StandaloneBootstrap.PortableRootDir
                        : AppDomain.CurrentDomain.BaseDirectory);
                string dir = Path.Combine(root, "CustomMaps");
                try
                {
                    if (!Directory.Exists(dir)) Directory.CreateDirectory(dir);
                }
                catch { }
                return dir;
            }
        }

        private static string MapCacheRoot
        {
            get
            {
                string root = Path.Combine(
                    Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                    "SkerCatacombs",
                    "MapCache");
                try
                {
                    if (!Directory.Exists(root)) Directory.CreateDirectory(root);
                }
                catch { }
                return root;
            }
        }

        internal static void RefreshInstalledMaps()
        {
            _installedMaps.Clear();
            _byId.Clear();

            LoadModIoConfig();

            string mapsDir = CustomMapsDir;
            if (!Directory.Exists(mapsDir)) return;

            // 2. .skermap zip packages
            foreach (string file in Directory.GetFiles(mapsDir, "*.skermap", SearchOption.TopDirectoryOnly))
            {
                try
                {
                    var entry = LoadSkerMapPackage(file);
                    if (entry != null) AddEntry(entry);
                }
                catch (Exception ex)
                {
                    MapEditorPlugin.Logger.LogWarning($"[CustomMaps] Failed to load package '{Path.GetFileName(file)}': {ex.Message}");
                }
            }

            // 3. Bare .bundle files placed directly in CustomMaps/
            foreach (string file in Directory.GetFiles(mapsDir, "*.bundle", SearchOption.TopDirectoryOnly))
            {
                try
                {
                    if (!string.IsNullOrEmpty(StandaloneBootstrap.ForcedBundlePath) &&
                        string.Equals(Path.GetFullPath(file), Path.GetFullPath(StandaloneBootstrap.ForcedBundlePath), StringComparison.OrdinalIgnoreCase))
                    {
                        continue;
                    }

                    string baseName = Path.GetFileNameWithoutExtension(file);
                    string id = "bundle_" + SanitizeId(baseName);
                    if (_byId.ContainsKey(id)) continue;

                    var entry = new CustomMapEntry
                    {
                        Id = id,
                        Name = baseName,
                        Author = "Local Bundle",
                        Version = "1.0.0",
                        Description = "Standalone Unity AssetBundle map in CustomMaps/.",
                        HostScene = SceneId.Castle,
                        PackagePath = file,
                        ExtractedBundlePath = file,
                        IsBuiltIn = false
                    };
                    AddEntry(entry);
                }
                catch (Exception ex)
                {
                    MapEditorPlugin.Logger.LogWarning($"[CustomMaps] Failed to register bundle '{Path.GetFileName(file)}': {ex.Message}");
                }
            }

            MapEditorPlugin.Logger.LogInfo($"[CustomMaps] Loaded {_installedMaps.Count} custom map(s) from '{mapsDir}'.");
        }

        private static void AddEntry(CustomMapEntry entry)
        {
            if (entry == null || string.IsNullOrEmpty(entry.Id)) return;
            if (_byId.ContainsKey(entry.Id)) return;

            if (!string.IsNullOrEmpty(entry.PreviewImagePath) && File.Exists(entry.PreviewImagePath))
            {
                entry.PreviewSprite = LoadOrGetSprite(entry.PreviewImagePath);
            }

            _byId[entry.Id] = entry;
            _installedMaps.Add(entry);
        }

        internal static string ResolveBundlePath(string pathOrPackage)
        {
            if (string.IsNullOrEmpty(pathOrPackage)) return pathOrPackage;
            if (pathOrPackage.EndsWith(".skermap", StringComparison.OrdinalIgnoreCase) && File.Exists(pathOrPackage))
            {
                var entry = LoadSkerMapPackage(pathOrPackage);
                if (entry != null && File.Exists(entry.ExtractedBundlePath))
                    return entry.ExtractedBundlePath;
            }
            return pathOrPackage;
        }

        private static CustomMapEntry LoadSkerMapPackage(string skermapPath)
        {
            var fi = new FileInfo(skermapPath);
            string hash = ComputeShortHash($"{fi.FullName}|{fi.Length}|{fi.LastWriteTimeUtc.Ticks}");
            string extractDir = Path.Combine(MapCacheRoot, SanitizeId(Path.GetFileNameWithoutExtension(skermapPath)) + "_" + hash);
            string markerPath = Path.Combine(extractDir, ".extracted_ok");

            if (!File.Exists(markerPath))
            {
                if (Directory.Exists(extractDir))
                {
                    try { Directory.Delete(extractDir, true); } catch { }
                }
                Directory.CreateDirectory(extractDir);
                ZipFile.ExtractToDirectory(skermapPath, extractDir, true);
                File.WriteAllText(markerPath, DateTime.UtcNow.ToString("O"));
            }

            CustomMapManifest manifest = null;
            string manifestPath = Path.Combine(extractDir, "manifest.json");
            if (File.Exists(manifestPath))
            {
                try
                {
                    manifest = JsonSerializer.Deserialize<CustomMapManifest>(
                        File.ReadAllText(manifestPath),
                        new JsonSerializerOptions { PropertyNameCaseInsensitive = true });
                }
                catch (Exception ex)
                {
                    MapEditorPlugin.Logger.LogWarning($"[CustomMaps] Invalid manifest.json in {Path.GetFileName(skermapPath)}: {ex.Message}");
                }
            }
            manifest ??= new CustomMapManifest();

            string fallbackName = Path.GetFileNameWithoutExtension(skermapPath);
            string mapName = string.IsNullOrWhiteSpace(manifest.name) ? fallbackName : manifest.name.Trim();
            string mapId = string.IsNullOrWhiteSpace(manifest.id) ? SanitizeId(fallbackName) : SanitizeId(manifest.id);

            string bundlePath = Path.Combine(extractDir, string.IsNullOrWhiteSpace(manifest.bundleFile) ? "map.bundle" : manifest.bundleFile);
            if (!File.Exists(bundlePath))
            {
                string[] bundles = Directory.GetFiles(extractDir, "*.bundle", SearchOption.AllDirectories);
                if (bundles.Length == 0)
                {
                    MapEditorPlugin.Logger.LogWarning($"[CustomMaps] No .bundle found inside {Path.GetFileName(skermapPath)}.");
                    return null;
                }
                bundlePath = bundles[0];
            }

            string previewPath = Path.Combine(extractDir, string.IsNullOrWhiteSpace(manifest.previewFile) ? "preview.png" : manifest.previewFile);
            if (!File.Exists(previewPath))
            {
                string[] pngs = Directory.GetFiles(extractDir, "*.png", SearchOption.TopDirectoryOnly);
                previewPath = pngs.Length > 0 ? pngs[0] : string.Empty;
            }

            SceneId hostScene = SceneId.Castle;
            if (!string.IsNullOrWhiteSpace(manifest.hostScene) &&
                Enum.TryParse<SceneId>(manifest.hostScene, true, out var parsedHost))
            {
                hostScene = parsedHost;
            }

            return new CustomMapEntry
            {
                Id = mapId,
                Name = mapName,
                Author = string.IsNullOrWhiteSpace(manifest.author) ? "Community Creator" : manifest.author.Trim(),
                Version = string.IsNullOrWhiteSpace(manifest.version) ? "1.0.0" : manifest.version.Trim(),
                Description = string.IsNullOrWhiteSpace(manifest.description) ? "Community custom map." : manifest.description.Trim(),
                HostScene = hostScene,
                PackagePath = skermapPath,
                ExtractedBundlePath = bundlePath,
                PreviewImagePath = previewPath,
                IsBuiltIn = false
            };
        }

        private static Sprite LoadOrGetSprite(string imagePath)
        {
            if (string.IsNullOrEmpty(imagePath) || !File.Exists(imagePath)) return null;
            if (_spriteCache.TryGetValue(imagePath, out var cached) && cached != null) return cached;

            try
            {
                byte[] data = File.ReadAllBytes(imagePath);
                var tex = new Texture2D(2, 2, TextureFormat.RGBA32, false);
                if (!ImageConversion.LoadImage(tex, data, false))
                {
                    UnityEngine.Object.Destroy(tex);
                    return null;
                }
                tex.hideFlags = HideFlags.HideAndDontSave;
                var sprite = Sprite.Create(tex, new Rect(0, 0, tex.width, tex.height), new Vector2(0.5f, 0.5f), 100f);
                sprite.hideFlags = HideFlags.HideAndDontSave;
                _spriteCache[imagePath] = sprite;
                return sprite;
            }
            catch (Exception ex)
            {
                MapEditorPlugin.Logger.LogWarning($"[CustomMaps] Failed to load preview '{imagePath}': {ex.Message}");
                return null;
            }
        }

        internal static void LoadModIoConfig()
        {
            string cfgPath = Path.Combine(CustomMapsDir, "modio_config.json");
            try
            {
                if (!File.Exists(cfgPath))
                {
                    var template = new ModIoConfig();
                    File.WriteAllText(cfgPath, JsonSerializer.Serialize(template, new JsonSerializerOptions { WriteIndented = true }));
                    _modIoConfig = template;
                    return;
                }
                _modIoConfig = JsonSerializer.Deserialize<ModIoConfig>(
                    File.ReadAllText(cfgPath),
                    new JsonSerializerOptions { PropertyNameCaseInsensitive = true }) ?? new ModIoConfig();
            }
            catch
            {
                _modIoConfig = new ModIoConfig();
            }
        }

        internal static void FetchModIoCatalog(string searchQuery)
        {
            if (_modIoBusy) return;
            LoadModIoConfig();

            if (_modIoConfig.gameId <= 0 || string.IsNullOrWhiteSpace(_modIoConfig.apiKey))
            {
                _modIoStatus = "mod.io gameId/apiKey not set in CustomMaps/modio_config.json. You can still paste a direct .skermap URL below.";
                return;
            }

            _modIoBusy = true;
            _modIoStatus = "Fetching community maps from mod.io...";

            Task.Run(async () =>
            {
                try
                {
                    string q = string.IsNullOrWhiteSpace(searchQuery)
                        ? string.Empty
                        : "&_q=" + Uri.EscapeDataString(searchQuery.Trim());
                    string url = $"{_modIoConfig.apiBaseUrl.TrimEnd('/')}/games/{_modIoConfig.gameId}/mods?api_key={Uri.EscapeDataString(_modIoConfig.apiKey)}&_limit=30{q}";
                    string json = await _http.GetStringAsync(url);

                    using var doc = JsonDocument.Parse(json);
                    var results = new List<ModIoListing>();
                    if (doc.RootElement.TryGetProperty("data", out var dataArr) && dataArr.ValueKind == JsonValueKind.Array)
                    {
                        foreach (var item in dataArr.EnumerateArray())
                        {
                            var listing = new ModIoListing
                            {
                                ModId = item.TryGetProperty("id", out var idEl) ? idEl.GetInt32() : 0,
                                Name = item.TryGetProperty("name", out var nameEl) ? (nameEl.GetString() ?? "Unnamed") : "Unnamed",
                                Summary = item.TryGetProperty("summary", out var sumEl) ? (sumEl.GetString() ?? "") : ""
                            };

                            if (item.TryGetProperty("submitted_by", out var subEl) &&
                                subEl.TryGetProperty("username", out var userEl))
                            {
                                listing.Author = userEl.GetString() ?? "Creator";
                            }

                            if (item.TryGetProperty("modfile", out var mfEl) && mfEl.ValueKind == JsonValueKind.Object)
                            {
                                if (mfEl.TryGetProperty("filename", out var fnEl))
                                    listing.FileName = fnEl.GetString() ?? $"{listing.ModId}.skermap";
                                if (mfEl.TryGetProperty("filesize", out var fsEl))
                                    listing.FileSizeBytes = fsEl.GetInt64();
                                if (mfEl.TryGetProperty("download", out var dlEl) &&
                                    dlEl.TryGetProperty("binary_url", out var binEl))
                                {
                                    listing.DownloadUrl = binEl.GetString() ?? "";
                                }
                            }

                            if (!string.IsNullOrEmpty(listing.DownloadUrl))
                                results.Add(listing);
                        }
                    }

                    lock (_modIoListings)
                    {
                        _modIoListings.Clear();
                        _modIoListings.AddRange(results);
                    }
                    _modIoStatus = $"Found {results.Count} map(s) on mod.io.";
                }
                catch (Exception ex)
                {
                    _modIoStatus = $"mod.io fetch failed: {ex.Message}";
                }
                finally
                {
                    _modIoBusy = false;
                }
            });
        }

        internal static void DownloadPackageFromUrl(string url, string fileNameHint, Action onDone = null)
        {
            if (_modIoBusy) return;
            if (string.IsNullOrWhiteSpace(url))
            {
                _modIoStatus = "Enter a valid .skermap or .bundle URL.";
                return;
            }

            _modIoBusy = true;
            _modIoStatus = $"Downloading {fileNameHint ?? "map package"}...";

            Task.Run(async () =>
            {
                try
                {
                    string fileName = !string.IsNullOrWhiteSpace(fileNameHint)
                        ? fileNameHint
                        : Path.GetFileName(new Uri(url).LocalPath);
                    if (string.IsNullOrWhiteSpace(fileName) ||
                        (!fileName.EndsWith(".skermap", StringComparison.OrdinalIgnoreCase) &&
                         !fileName.EndsWith(".bundle", StringComparison.OrdinalIgnoreCase)))
                    {
                        fileName = "community_map_" + DateTime.UtcNow.ToString("yyyyMMddHHmmss") + ".skermap";
                    }

                    string destPath = Path.Combine(CustomMapsDir, fileName);
                    byte[] bytes = await _http.GetByteArrayAsync(url);
                    File.WriteAllBytes(destPath, bytes);
                    _modIoStatus = $"Installed '{fileName}' ({bytes.Length / 1024f / 1024f:F1} MB) into CustomMaps/.";
                    onDone?.Invoke();
                }
                catch (Exception ex)
                {
                    _modIoStatus = $"Download failed: {ex.Message}";
                }
                finally
                {
                    _modIoBusy = false;
                }
            });
        }

        private static string SanitizeId(string raw)
        {
            if (string.IsNullOrWhiteSpace(raw)) return "custom_map";
            var sb = new StringBuilder(raw.Length);
            foreach (char c in raw)
            {
                if (char.IsLetterOrDigit(c) || c == '_' || c == '-')
                    sb.Append(char.ToLowerInvariant(c));
                else if (c == ' ')
                    sb.Append('_');
            }
            return sb.Length > 0 ? sb.ToString() : "custom_map";
        }

        private static string ComputeShortHash(string input)
        {
            using var sha = SHA256.Create();
            byte[] hash = sha.ComputeHash(Encoding.UTF8.GetBytes(input));
            var sb = new StringBuilder(8);
            for (int i = 0; i < 4; i++) sb.Append(hash[i].ToString("x2"));
            return sb.ToString();
        }
    }
}
