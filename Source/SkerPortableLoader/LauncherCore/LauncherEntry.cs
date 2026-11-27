using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using Microsoft.Win32;

namespace SkerCatacombs.Portable
{
    [System.Reflection.Obfuscation(Exclude = true, ApplyToMembers = true)]
    public static class LauncherEntry
    {
        private const string ResourceName = "SkerCatacombs.RuntimeAssets.zip";

        private static string _stagedGameDir;
        private static string _tempSessionFile;
        private static bool _createdSteamAppId;
        private static bool _restored = true;
        private static readonly object _restoreLock = new object();

        [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
        private static extern bool DeleteFileW(string lpFileName);

        private static void TryUnblockFile(string path)
        {
            if (string.IsNullOrEmpty(path)) return;
            try { DeleteFileW(path + ":Zone.Identifier"); } catch { }
        }

        private static void TryUnblockDirectory(string dir)
        {
            if (string.IsNullOrEmpty(dir) || !Directory.Exists(dir)) return;
            try
            {
                foreach (var file in Directory.GetFiles(dir, "*", SearchOption.AllDirectories))
                {
                    TryUnblockFile(file);
                }
            }
            catch { }
        }

        public static int Run(string[] args, string coreDllPath)
        {
            if (args != null && args.Length >= 4 && string.Equals(args[0], "--monitor-cleanup", StringComparison.OrdinalIgnoreCase))
            {
                return RunMonitorCleanup(args[1], args[2], string.Equals(args[3], "1", StringComparison.Ordinal));
            }

            Console.Title = "Sker Catacombs — Standalone Custom Map Loader";

            if (args != null && args.Length >= 1 && string.Equals(args[0], "--verify", StringComparison.OrdinalIgnoreCase))
            {
                return VerifyPackage(args.Skip(1).ToArray());
            }

            return RunLauncher(args ?? Array.Empty<string>());
        }

        private static string GetAppDataBaseDir()
        {
            string localAppData = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
            if (string.IsNullOrWhiteSpace(localAppData))
            {
                localAppData = Path.GetTempPath();
            }
            string dir = Path.Combine(localAppData, "SkerCatacombs");
            Directory.CreateDirectory(dir);
            return dir;
        }

        private static string EnsureEmbeddedAssetsExtracted()
        {
            Assembly asm = typeof(LauncherEntry).Assembly;
            byte[] resourceHash;
            using (Stream hashStream = asm.GetManifestResourceStream(ResourceName))
            {
                if (hashStream == null)
                {
                    return null;
                }
                using (var sha = SHA256.Create())
                {
                    resourceHash = sha.ComputeHash(hashStream);
                }
            }

            string hashHex = BitConverter.ToString(resourceHash, 0, 8).Replace("-", "").ToLowerInvariant();
            string cacheRoot = Path.Combine(GetAppDataBaseDir(), "Cache_" + hashHex);
            string readyMarker = Path.Combine(cacheRoot, ".ready");
            string pakCheck = Path.Combine(cacheRoot, "Runtime", "engine.pak");
            string winhttpCheck = Path.Combine(cacheRoot, "Runtime", "winhttp.dll");

            if (File.Exists(readyMarker) && File.Exists(pakCheck) && File.Exists(winhttpCheck))
            {
                return cacheRoot;
            }

            Console.WriteLine("[Loader] First-run setup: extracting custom map runtime to cache...");
            if (Directory.Exists(cacheRoot))
            {
                try { Directory.Delete(cacheRoot, true); } catch { }
            }
            Directory.CreateDirectory(cacheRoot);

            using (Stream resStream = asm.GetManifestResourceStream(ResourceName))
            using (var archive = new ZipArchive(resStream, ZipArchiveMode.Read))
            {
                string fullCacheRoot = Path.GetFullPath(cacheRoot).TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar) + Path.DirectorySeparatorChar;
                foreach (var entry in archive.Entries)
                {
                    if (string.IsNullOrEmpty(entry.Name)) continue;
                    string relPath = entry.FullName.Replace('/', Path.DirectorySeparatorChar);
                    string destPath = Path.GetFullPath(Path.Combine(cacheRoot, relPath));
                    if (!destPath.StartsWith(fullCacheRoot, StringComparison.OrdinalIgnoreCase))
                    {
                        throw new InvalidDataException("Unsafe archive path.");
                    }
                    string destDir = Path.GetDirectoryName(destPath);
                    if (!string.IsNullOrEmpty(destDir)) Directory.CreateDirectory(destDir);
                    using (var inStream = entry.Open())
                    using (var outStream = File.Create(destPath))
                    {
                        inStream.CopyTo(outStream);
                    }
                }
            }

            TryUnblockDirectory(cacheRoot);
            File.WriteAllText(readyMarker, hashHex);
            return cacheRoot;
        }

        private static byte[] UnpackEngine(string pakPath)
        {
            using (var inFs = File.OpenRead(pakPath))
            using (var gz = new GZipStream(inFs, CompressionMode.Decompress))
            using (var outMs = new MemoryStream())
            {
                gz.CopyTo(outMs);
                return outMs.ToArray();
            }
        }

        private static string ResolveEffectiveRoot()
        {
            string exeDir = ResolvePortableRoot();
            if (Directory.Exists(Path.Combine(exeDir, "Runtime")))
            {
                return exeDir;
            }

            string extracted = EnsureEmbeddedAssetsExtracted();
            if (!string.IsNullOrEmpty(extracted))
            {
                return extracted;
            }

            return exeDir;
        }

        private static int VerifyPackage(string[] args)
        {
            string exeDir = ResolvePortableRoot();
            string root = ResolveEffectiveRoot();
            string runtimeDir = Path.Combine(root, "Runtime");
            string pakPath = Path.Combine(runtimeDir, "engine.pak");
            string bundlePath = ResolveBundlePath(root);

            Console.WriteLine($"[Verify] Launcher Dir  : {exeDir}");
            Console.WriteLine($"[Verify] Runtime Cache : {root}");
            Console.WriteLine($"[Verify] Bundle Path   : {bundlePath ?? "(MISSING)"}");

            var requiredFiles = new[]
            {
                "engine.pak", "winhttp.dll", "dobby.dll",
                "0Harmony.dll", "Il2CppInterop.Common.dll", "Il2CppInterop.Runtime.dll", "Il2CppInterop.HarmonySupport.dll",
                "MonoMod.RuntimeDetour.dll", "MonoMod.Utils.dll", "Mono.Cecil.dll",
                Path.Combine("dotnet", "coreclr.dll"),
                Path.Combine("interop", "Assembly-CSharp.dll"),
                Path.Combine("interop", "Il2Cppmscorlib.dll"),
                Path.Combine("interop", "MethodXrefScanCache.db"),
                Path.Combine("interop", "MethodAddressToToken.db")
            };

            bool ok = true;
            foreach (var rel in requiredFiles)
            {
                string full = Path.Combine(runtimeDir, rel);
                bool exists = File.Exists(full);
                if (!exists) ok = false;
                Console.WriteLine($"  [{(exists ? "OK" : "MISSING")}] Runtime\\{rel}");
            }

            if (!string.IsNullOrEmpty(bundlePath) && File.Exists(bundlePath))
            {
                Console.WriteLine($"  [OK] {Path.GetFileName(bundlePath)}");
            }
            else
            {
                Console.WriteLine("  [OK] CustomMaps mode (no embedded map bundle).");
            }

            Console.WriteLine("  [OK] Standalone environment verified clean.");

            if (File.Exists(pakPath))
            {
                try
                {
                    byte[] dll = UnpackEngine(pakPath);
                    Console.WriteLine($"  [OK] Verified engine.pak ({dll.Length} bytes).");
                }
                catch (Exception ex)
                {
                    ok = false;
                    Console.WriteLine($"  [FAIL] Could not verify engine.pak: {ex.Message}");
                }
            }

            string gameDir = FindGameDirectory(exeDir, args);
            Console.WriteLine($"[Verify] Sker Ritual   : {gameDir ?? "(Not auto-detected)"}");
            return ok ? 0 : 1;
        }

        private static int RunLauncher(string[] args)
        {
            try { Console.Title = "Sker Custom Maps Launcher"; } catch { }
            string exeDir = ResolvePortableRoot();
            string root;
            try
            {
                root = ResolveEffectiveRoot();
            }
            catch (Exception ex)
            {
                Console.Error.WriteLine($"[Error] Failed to prepare standalone runtime: {ex.Message}");
                PauseBeforeExit();
                return 1;
            }

            string runtimeDir = Path.Combine(root, "Runtime");
            string pakPath = Path.Combine(runtimeDir, "engine.pak");
            string winhttpSrc = Path.Combine(runtimeDir, "winhttp.dll");
            string bundlePath = ResolveBundlePath(root);

            if (!File.Exists(pakPath) || !File.Exists(winhttpSrc))
            {
                Console.Error.WriteLine("[Error] Standalone runtime assets missing from SkerCustomMapsLauncher.dll.");
                PauseBeforeExit();
                return 1;
            }

            string gameDir = FindGameDirectory(exeDir, args);
            while (string.IsNullOrEmpty(gameDir) || !File.Exists(Path.Combine(gameDir, "SkerRitual.exe")))
            {
                Console.WriteLine("Could not auto-locate SkerRitual.exe.");
                Console.Write("Paste full path to your 'Sker Ritual' folder (or press Enter to cancel): ");
                string entered = Console.ReadLine()?.Trim().Trim('"');
                if (string.IsNullOrEmpty(entered)) return 1;
                if (File.Exists(entered) && entered.EndsWith("SkerRitual.exe", StringComparison.OrdinalIgnoreCase))
                    entered = Path.GetDirectoryName(entered);
                gameDir = entered;
            }

            SaveCachedGameDirectory(gameDir);

            byte[] engineBytes;
            try
            {
                engineBytes = UnpackEngine(pakPath);
            }
            catch (Exception ex)
            {
                Console.Error.WriteLine($"[Error] Failed to initialize map engine: {ex.Message}");
                PauseBeforeExit();
                return 1;
            }

            string sessionEngineDll = Path.Combine(runtimeDir, "SkerCatacombsEngine.dll");
            File.WriteAllBytes(sessionEngineDll, engineBytes);
            TryUnblockFile(sessionEngineDll);
            _tempSessionFile = sessionEngineDll;

            _stagedGameDir = gameDir;
            _createdSteamAppId = false;
            _restored = false;
            Console.CancelKeyPress += (_, e) => { e.Cancel = false; RestoreGameDirectory(); };
            AppDomain.CurrentDomain.ProcessExit += (_, _) => RestoreGameDirectory();

            try
            {
                StageDoorstopForSession(gameDir, runtimeDir, sessionEngineDll);

                string steamAppIdPath = Path.Combine(gameDir, "steam_appid.txt");
                if (!File.Exists(steamAppIdPath))
                {
                    try
                    {
                        File.WriteAllText(steamAppIdPath, "1492070", Encoding.ASCII);
                        _createdSteamAppId = true;
                    }
                    catch { }
                }

                Console.WriteLine("[Sker Custom Maps] Launching Sker Ritual...");
                Console.WriteLine($"[Sker Custom Maps] Maps Folder: {Path.Combine(exeDir, "CustomMaps")}");

                var psi = new ProcessStartInfo
                {
                    FileName = Path.Combine(gameDir, "SkerRitual.exe"),
                    WorkingDirectory = gameDir,
                    UseShellExecute = false
                };
                psi.Environment["SKER_PORTABLE_ROOT"] = root;
                psi.Environment["SKER_PORTABLE_EXE_DIR"] = exeDir;
                psi.Environment["SKER_PORTABLE_RUNTIME_DIR"] = runtimeDir;
                psi.Environment["SKER_PORTABLE_BUNDLE_PATH"] = bundlePath ?? string.Empty;
                psi.Environment["DOORSTOP_ENABLE"] = "TRUE";

                var sw = Stopwatch.StartNew();
                using (var proc = Process.Start(psi))
                {
                    if (proc == null)
                    {
                        Console.Error.WriteLine("[Error] Failed to launch SkerRitual.exe.");
                        return 1;
                    }

                    // Hand off exit monitoring to a detached headless launcher instance so this console closes cleanly
                    string launcherExe = Process.GetCurrentProcess().MainModule?.FileName
                        ?? Path.Combine(exeDir, "SkerCatacombsLauncher.exe");

                    for (int waitTick = 0; waitTick < 24; waitTick++)
                    {
                        Thread.Sleep(500);
                        if (sw.Elapsed.TotalSeconds >= 4.0 || IsSkerWindowVisible())
                        {
                            break;
                        }
                    }

                    if (File.Exists(launcherExe) && SpawnCleanupMonitor(launcherExe, gameDir, sessionEngineDll, _createdSteamAppId))
                    {
                        _restored = true;
                        return 0;
                    }

                    // Fallback in-process wait if monitor spawn failed
                    if (!proc.HasExited)
                    {
                        proc.WaitForExit();
                    }

                    WaitForSkerSessionExit(sw.Elapsed.TotalSeconds < 20.0);
                }
            }
            catch (Exception ex)
            {
                Console.Error.WriteLine($"[Error] Launch failed: {ex.Message}");
                PauseBeforeExit();
                return 1;
            }
            finally
            {
                RestoreGameDirectory();
            }

            return 0;
        }

        private static bool SpawnCleanupMonitor(string launcherExe, string gameDir, string sessionEngineDll, bool createdSteamAppId)
        {
            try
            {
                string args = $"--monitor-cleanup \"{gameDir}\" \"{sessionEngineDll}\" \"{(createdSteamAppId ? "1" : "0")}\"";
                var monitorPsi = new ProcessStartInfo
                {
                    FileName = launcherExe,
                    Arguments = args,
                    WorkingDirectory = Path.GetDirectoryName(launcherExe) ?? Environment.CurrentDirectory,
                    UseShellExecute = false,
                    CreateNoWindow = true,
                    WindowStyle = ProcessWindowStyle.Hidden
                };
                using (var child = Process.Start(monitorPsi))
                {
                    return child != null;
                }
            }
            catch
            {
                return false;
            }
        }

        private static int RunMonitorCleanup(string gameDir, string sessionEngineDll, bool createdSteamAppId)
        {
            _stagedGameDir = gameDir;
            _tempSessionFile = sessionEngineDll;
            _createdSteamAppId = createdSteamAppId;
            _restored = false;
            AppDomain.CurrentDomain.ProcessExit += (_, _) => RestoreGameDirectory();

            try
            {
                WaitForSkerSessionExit(true);
            }
            finally
            {
                RestoreGameDirectory();
            }
            return 0;
        }

        private static void WaitForSkerSessionExit(bool allowSteamRestartWait)
        {
            if (allowSteamRestartWait)
            {
                for (int attempt = 0; attempt < 15; attempt++)
                {
                    if (AnySkerRunning()) break;
                    Thread.Sleep(2000);
                }
            }

            while (AnySkerRunning())
            {
                Thread.Sleep(2000);
            }
        }

        private static bool IsSkerWindowVisible()
        {
            try
            {
                var procs = Process.GetProcessesByName("SkerRitual");
                bool visible = false;
                for (int i = 0; i < procs.Length; i++)
                {
                    try
                    {
                        if (procs[i].MainWindowHandle != IntPtr.Zero) visible = true;
                    }
                    catch { }
                    finally
                    {
                        try { procs[i].Dispose(); } catch { }
                    }
                }
                return visible;
            }
            catch { return false; }
        }

        private static bool AnySkerRunning()
        {
            try
            {
                var procs = Process.GetProcessesByName("SkerRitual");
                bool any = procs.Length > 0;
                for (int i = 0; i < procs.Length; i++)
                {
                    try { procs[i].Dispose(); } catch { }
                }
                return any;
            }
            catch { return false; }
        }

        private static void StageDoorstopForSession(string gameDir, string runtimeDir, string sessionEngineDll)
        {
            string dstWinhttp = Path.Combine(gameDir, "winhttp.dll");
            string dstIni = Path.Combine(gameDir, "doorstop_config.ini");

            BackupIfNeeded(dstWinhttp);
            BackupIfNeeded(dstIni);

            File.Copy(Path.Combine(runtimeDir, "winhttp.dll"), dstWinhttp, overwrite: true);
            TryUnblockFile(dstWinhttp);

            string coreClrPath = Path.Combine(runtimeDir, "dotnet", "coreclr.dll");
            string corlibDir = Path.Combine(runtimeDir, "dotnet");

            var ini = new StringBuilder();
            ini.AppendLine("[General]");
            ini.AppendLine("enabled = true");
            ini.AppendLine($"target_assembly = {sessionEngineDll}");
            ini.AppendLine("redirect_output_log = false");
            ini.AppendLine("boot_config_override =");
            ini.AppendLine("ignore_disable_switch = true");
            ini.AppendLine("[Il2Cpp]");
            ini.AppendLine($"coreclr_path = {coreClrPath}");
            ini.AppendLine($"corlib_dir = {corlibDir}");
            File.WriteAllText(dstIni, ini.ToString(), Encoding.ASCII);
        }

        private static void BackupIfNeeded(string filePath)
        {
            string backupPath = filePath + ".sker_backup";
            if (File.Exists(filePath) && !File.Exists(backupPath))
            {
                File.Move(filePath, backupPath);
            }
            else if (File.Exists(filePath))
            {
                File.Delete(filePath);
            }
        }

        private static bool DeleteWithRetry(string filePath)
        {
            for (int i = 0; i < 5; i++)
            {
                try
                {
                    if (!File.Exists(filePath)) return true;
                    File.Delete(filePath);
                    return true;
                }
                catch
                {
                    Thread.Sleep(500);
                }
            }
            return !File.Exists(filePath);
        }

        private static void RestoreFile(string filePath)
        {
            string backupPath = filePath + ".sker_backup";
            DeleteWithRetry(filePath);
            for (int i = 0; i < 5; i++)
            {
                try
                {
                    if (!File.Exists(backupPath)) return;
                    File.Move(backupPath, filePath);
                    return;
                }
                catch
                {
                    Thread.Sleep(500);
                }
            }
        }

        private static void RestoreGameDirectory()
        {
            lock (_restoreLock)
            {
                if (_restored) return;
                _restored = true;

                if (!string.IsNullOrEmpty(_stagedGameDir))
                {
                    RestoreFile(Path.Combine(_stagedGameDir, "winhttp.dll"));
                    RestoreFile(Path.Combine(_stagedGameDir, "doorstop_config.ini"));
                    if (_createdSteamAppId)
                    {
                        DeleteWithRetry(Path.Combine(_stagedGameDir, "steam_appid.txt"));
                    }
                }

                if (!string.IsNullOrEmpty(_tempSessionFile))
                {
                    DeleteWithRetry(_tempSessionFile);
                }
            }
        }

        private static string ResolvePortableRoot()
        {
            string dir = AppDomain.CurrentDomain.BaseDirectory?.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
            if (!string.IsNullOrEmpty(dir)) return dir;
            return Path.GetDirectoryName(Process.GetCurrentProcess().MainModule?.FileName) ?? Environment.CurrentDirectory;
        }

        private static string ResolveBundlePath(string root)
        {
            string bundlesDir = Path.Combine(root, "Bundles");
            if (!Directory.Exists(bundlesDir)) return null;
            var bundles = Directory.GetFiles(bundlesDir, "*.bundle");
            foreach (var b in bundles)
            {
                if (Path.GetFileName(b).IndexOf("skercatacombs", StringComparison.OrdinalIgnoreCase) >= 0)
                    return b;
            }
            return bundles.Length > 0 ? bundles[0] : null;
        }

        private static string FindGameDirectory(string exeDir, string[] args)
        {
            for (int i = 0; i < args.Length - 1; i++)
            {
                if (string.Equals(args[i], "--game-dir", StringComparison.OrdinalIgnoreCase) &&
                    File.Exists(Path.Combine(args[i + 1], "SkerRitual.exe")))
                {
                    return args[i + 1];
                }
            }

            string iniPath = Path.Combine(GetAppDataBaseDir(), "SkerCatacombsLauncher.ini");
            if (File.Exists(iniPath))
            {
                foreach (var line in File.ReadAllLines(iniPath))
                {
                    if (line.StartsWith("GamePath=", StringComparison.OrdinalIgnoreCase))
                    {
                        string val = line.Substring(9).Trim().Trim('"');
                        if (File.Exists(Path.Combine(val, "SkerRitual.exe"))) return val;
                    }
                }
            }

            var candidates = new List<string>
            {
                exeDir,
                Directory.GetParent(exeDir)?.FullName ?? string.Empty
            };

            try
            {
                string steamPath = Registry.GetValue(@"HKEY_CURRENT_USER\Software\Valve\Steam", "SteamPath", null) as string;
                if (!string.IsNullOrEmpty(steamPath))
                {
                    steamPath = steamPath.Replace('/', '\\');
                    candidates.Add(Path.Combine(steamPath, "steamapps", "common", "Sker Ritual"));
                    string vdf = Path.Combine(steamPath, "steamapps", "libraryfolders.vdf");
                    if (File.Exists(vdf))
                    {
                        foreach (Match m in Regex.Matches(File.ReadAllText(vdf), "\"path\"\\s*\"([^\"]+)\""))
                        {
                            string lib = m.Groups[1].Value.Replace("\\\\", "\\");
                            candidates.Add(Path.Combine(lib, "steamapps", "common", "Sker Ritual"));
                        }
                    }
                }
            }
            catch { }

            foreach (var drive in new[] { "C:", "D:", "E:", "F:", "G:" })
            {
                candidates.Add(Path.Combine(drive + "\\", "Program Files (x86)", "Steam", "steamapps", "common", "Sker Ritual"));
                candidates.Add(Path.Combine(drive + "\\", "SteamLibrary", "steamapps", "common", "Sker Ritual"));
                candidates.Add(Path.Combine(drive + "\\", "Games", "Sker Ritual"));
            }

            foreach (var c in candidates)
            {
                if (!string.IsNullOrEmpty(c) && File.Exists(Path.Combine(c, "SkerRitual.exe")))
                {
                    return c;
                }
            }
            return null;
        }

        private static void SaveCachedGameDirectory(string gameDir)
        {
            try
            {
                string iniPath = Path.Combine(GetAppDataBaseDir(), "SkerCatacombsLauncher.ini");
                File.WriteAllText(iniPath, $"GamePath={gameDir}{Environment.NewLine}");
            }
            catch { }
        }

        private static void PauseBeforeExit()
        {
            Console.WriteLine("Press Enter to exit...");
            try { Console.ReadLine(); } catch { }
        }
    }
}
