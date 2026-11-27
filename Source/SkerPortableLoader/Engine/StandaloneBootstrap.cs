using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Reflection;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using System.Runtime.Loader;
using Il2CppInterop.HarmonySupport;
using Il2CppInterop.Runtime;
using Il2CppInterop.Runtime.Injection;
using Il2CppInterop.Runtime.Startup;

namespace SkerRitualMapEditor
{
    internal sealed class StandaloneLogSource
    {
        private readonly string _logPath;
        private readonly object _sync = new object();

        public StandaloneLogSource(string logPath)
        {
            _logPath = logPath;
            try
            {
                var dir = Path.GetDirectoryName(_logPath);
                if (!string.IsNullOrEmpty(dir)) Directory.CreateDirectory(dir);
                File.WriteAllText(_logPath, $"[{DateTime.Now:yyyy-MM-dd HH:mm:ss}] SkerCatacombs Standalone Loader initialized.{Environment.NewLine}");
            }
            catch { }
        }

        private void Write(string level, string msg)
        {
            try
            {
                lock (_sync)
                {
                    File.AppendAllText(_logPath, $"[{DateTime.Now:HH:mm:ss.fff}] [{level}] {msg}{Environment.NewLine}");
                }
            }
            catch { }
        }

        public void LogInfo(string msg) => Write("INFO", msg);
        public void LogWarning(string msg) => Write("WARN", msg);
        public void LogError(string msg) => Write("ERROR", msg);
        public void LogDebug(string msg) { }
    }

    internal static class StandaloneBootstrap
    {
        internal static string PortableRootDir { get; private set; } = string.Empty;
        internal static string LauncherDir { get; private set; } = string.Empty;
        internal static string RuntimeDir { get; private set; } = string.Empty;
        internal static string InteropDir { get; private set; } = string.Empty;
        internal static string GameRootDir { get; private set; } = string.Empty;
        internal static string ForcedBundlePath { get; private set; } = string.Empty;
        internal static StandaloneLogSource Log { get; private set; }

        private static bool _resolversInstalled;
        private static bool _runtimeStarted;
        private static bool _initializedEngine;
        private static IntPtr _dobbyHandle;
        private static IntPtr _gameAssemblyHandle;

        private static readonly List<Delegate> PinnedDelegates = new List<Delegate>();

        [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
        private delegate IntPtr RuntimeInvokeDelegate(IntPtr method, IntPtr obj, IntPtr parameters, IntPtr exc);

        private static IntPtr _runtimeInvokeOriginalPtr;
        private static RuntimeInvokeDelegate _runtimeInvokeTrampoline;
        private static RuntimeInvokeDelegate _pinnedInvokeHook;

        [DllImport("dobby", CallingConvention = CallingConvention.Cdecl, EntryPoint = "DobbyPrepare")]
        internal static extern int DobbyPrepare(IntPtr target, IntPtr detour, out IntPtr trampoline);

        [DllImport("dobby", CallingConvention = CallingConvention.Cdecl, EntryPoint = "DobbyCommit")]
        internal static extern int DobbyCommit(IntPtr target);

        [DllImport("dobby", CallingConvention = CallingConvention.Cdecl, EntryPoint = "DobbyDestroy")]
        internal static extern int DobbyDestroy(IntPtr target);

        private sealed class DobbyDetour : IDetour
        {
            public IntPtr Target { get; }
            public IntPtr Detour { get; }
            public IntPtr OriginalTrampoline { get; private set; }

            private readonly Delegate _managedDetour;
            private bool _prepared;
            private bool _applied;

            public DobbyDetour(IntPtr target, Delegate detour)
            {
                Target = target;
                _managedDetour = detour;
                lock (PinnedDelegates) PinnedDelegates.Add(detour);
                Detour = Marshal.GetFunctionPointerForDelegate(detour);
            }

            private void Prepare()
            {
                if (_prepared) return;
                if (DobbyPrepare(Target, Detour, out IntPtr tramp) == 0 && tramp != IntPtr.Zero)
                {
                    OriginalTrampoline = tramp;
                    _prepared = true;
                }
            }

            public void Apply()
            {
                Prepare();
                if (!_applied && _prepared)
                {
                    DobbyCommit(Target);
                    _applied = true;
                }
            }

            public T GenerateTrampoline<T>() where T : Delegate
            {
                Prepare();
                var del = Marshal.GetDelegateForFunctionPointer<T>(OriginalTrampoline);
                lock (PinnedDelegates) PinnedDelegates.Add(del);
                return del;
            }

            public void Dispose()
            {
                if (_applied)
                {
                    try { DobbyDestroy(Target); } catch { }
                    _applied = false;
                }
            }
        }

        private sealed class StandaloneDobbyDetourProvider : IDetourProvider
        {
            public IDetour Create<TDelegate>(IntPtr original, TDelegate target) where TDelegate : Delegate
            {
                return new DobbyDetour(original, target);
            }
        }

        [MethodImpl(MethodImplOptions.NoInlining)]
        internal static void BootstrapFromDoorstop()
        {
            if (_runtimeStarted) return;
            _runtimeStarted = true;

            try
            {
                string exePath = Process.GetCurrentProcess().MainModule?.FileName ?? Environment.GetEnvironmentVariable("DOORSTOP_PROCESS_PATH") ?? string.Empty;
                GameRootDir = !string.IsNullOrEmpty(exePath) ? (Path.GetDirectoryName(exePath) ?? AppContext.BaseDirectory) : AppContext.BaseDirectory;

                string asmDir = Path.GetDirectoryName(typeof(StandaloneBootstrap).Assembly.Location) ?? string.Empty;

                RuntimeDir = Environment.GetEnvironmentVariable("SKER_PORTABLE_RUNTIME_DIR");
                if (string.IsNullOrWhiteSpace(RuntimeDir))
                {
                    RuntimeDir = !string.IsNullOrEmpty(asmDir) ? asmDir : Path.Combine(GameRootDir, "SkerCatacombs_Portable", "Runtime");
                }

                PortableRootDir = Environment.GetEnvironmentVariable("SKER_PORTABLE_ROOT");
                if (string.IsNullOrWhiteSpace(PortableRootDir))
                {
                    PortableRootDir = Directory.GetParent(RuntimeDir)?.FullName ?? Path.Combine(GameRootDir, "SkerCatacombs_Portable");
                }

                LauncherDir = Environment.GetEnvironmentVariable("SKER_PORTABLE_EXE_DIR");
                if (string.IsNullOrWhiteSpace(LauncherDir))
                {
                    LauncherDir = PortableRootDir;
                }

                InteropDir = Path.Combine(RuntimeDir, "interop");

                ForcedBundlePath = Environment.GetEnvironmentVariable("SKER_PORTABLE_BUNDLE_PATH") ?? string.Empty;
                if (string.IsNullOrWhiteSpace(ForcedBundlePath))
                {
                    string defaultBundle = Path.Combine(PortableRootDir, "Bundles", "skercatacombs.bundle");
                    if (File.Exists(defaultBundle)) ForcedBundlePath = defaultBundle;
                }

                string logPath = Path.Combine(PortableRootDir, "SkerCatacombsLoader.log");
                Log = new StandaloneLogSource(logPath);
                Log.LogInfo($"PortableRoot={PortableRootDir} RuntimeDir={RuntimeDir} InteropDir={InteropDir} GameRoot={GameRootDir}");

                InstallResolvers();
                StartIl2CppRuntime();
            }
            catch (Exception ex)
            {
                Log?.LogError($"Bootstrap fatal error: {ex}");
            }
        }

        private static Assembly ResolveBySimpleName(string simpleName)
        {
            if (string.IsNullOrEmpty(simpleName)) return null;
            try
            {
                foreach (var loaded in AppDomain.CurrentDomain.GetAssemblies())
                {
                    if (string.Equals(loaded.GetName().Name, simpleName, StringComparison.OrdinalIgnoreCase))
                        return loaded;
                }

                string fileName = simpleName + ".dll";
                string[] dirs = new[] { RuntimeDir, InteropDir, Path.Combine(RuntimeDir, "dotnet") };
                for (int i = 0; i < dirs.Length; i++)
                {
                    if (string.IsNullOrEmpty(dirs[i])) continue;
                    string candidate = Path.Combine(dirs[i], fileName);
                    if (File.Exists(candidate))
                    {
                        return AssemblyLoadContext.Default.LoadFromAssemblyPath(candidate);
                    }
                }
            }
            catch { }
            return null;
        }

        private static Assembly ResolveManagedAssembly(object sender, ResolveEventArgs args)
        {
            return ResolveBySimpleName(new AssemblyName(args.Name).Name);
        }

        private static Assembly ResolveLoadContextAssembly(AssemblyLoadContext context, AssemblyName name)
        {
            return ResolveBySimpleName(name?.Name);
        }

        private static IntPtr ResolveNativeLibrary(string libraryName, Assembly assembly, DllImportSearchPath? searchPath)
        {
            if (libraryName.Equals("GameAssembly", StringComparison.OrdinalIgnoreCase) && _gameAssemblyHandle != IntPtr.Zero)
                return _gameAssemblyHandle;
            if (libraryName.Equals("dobby", StringComparison.OrdinalIgnoreCase) && _dobbyHandle != IntPtr.Zero)
                return _dobbyHandle;
            return IntPtr.Zero;
        }

        [MethodImpl(MethodImplOptions.NoInlining)]
        private static void AddCecilPlatformAssemblies(string assemblyDir)
        {
            if (string.IsNullOrEmpty(assemblyDir) || !Directory.Exists(assemblyDir)) return;
            try
            {
                string current = AppDomain.CurrentDomain.GetData("TRUSTED_PLATFORM_ASSEMBLIES") as string;
                string added = string.Join(Path.PathSeparator.ToString(), Directory.GetFiles(assemblyDir, "*.dll", SearchOption.TopDirectoryOnly));
                if (string.IsNullOrEmpty(added)) return;
                string combined = string.IsNullOrEmpty(current) ? added : (current + Path.PathSeparator + added);
                AppDomain.CurrentDomain.SetData("TRUSTED_PLATFORM_ASSEMBLIES", combined);
            }
            catch { }
        }

        [MethodImpl(MethodImplOptions.NoInlining)]
        private static void InstallResolvers()
        {
            if (_resolversInstalled) return;
            _resolversInstalled = true;

            AddCecilPlatformAssemblies(Path.Combine(RuntimeDir, "dotnet"));
            AddCecilPlatformAssemblies(RuntimeDir);
            AddCecilPlatformAssemblies(InteropDir);

            AppDomain.CurrentDomain.AssemblyResolve += ResolveManagedAssembly;
            AssemblyLoadContext.Default.Resolving += ResolveLoadContextAssembly;

            string dobbyPath = Path.Combine(RuntimeDir, "dobby.dll");
            if (File.Exists(dobbyPath)) NativeLibrary.TryLoad(dobbyPath, out _dobbyHandle);

            string gameAsmPath = Path.Combine(GameRootDir, "GameAssembly.dll");
            if (File.Exists(gameAsmPath)) NativeLibrary.TryLoad(gameAsmPath, out _gameAssemblyHandle);

            NativeLibrary.SetDllImportResolver(typeof(StandaloneBootstrap).Assembly, ResolveNativeLibrary);

            string[] coreRuntimeDlls = new[]
            {
                "Il2CppInterop.Common.dll",
                "Il2CppInterop.Runtime.dll",
                "Il2CppInterop.HarmonySupport.dll",
                "0Harmony.dll",
                "Mono.Cecil.dll",
                "MonoMod.Utils.dll",
                "MonoMod.RuntimeDetour.dll"
            };

            Assembly il2cppRuntimeAsm = null;
            for (int i = 0; i < coreRuntimeDlls.Length; i++)
            {
                string path = Path.Combine(RuntimeDir, coreRuntimeDlls[i]);
                if (!File.Exists(path)) continue;
                try
                {
                    var asm = AssemblyLoadContext.Default.LoadFromAssemblyPath(path);
                    if (coreRuntimeDlls[i].Equals("Il2CppInterop.Runtime.dll", StringComparison.OrdinalIgnoreCase))
                    {
                        il2cppRuntimeAsm = asm;
                    }
                }
                catch (Exception ex)
                {
                    Log?.LogWarning($"Preload warning for {coreRuntimeDlls[i]}: {ex.Message}");
                }
            }

            if (il2cppRuntimeAsm != null)
            {
                try
                {
                    NativeLibrary.SetDllImportResolver(il2cppRuntimeAsm, ResolveNativeLibrary);
                }
                catch { }
            }
        }

        [MethodImpl(MethodImplOptions.NoInlining)]
        private static void StartIl2CppRuntime()
        {
            Environment.SetEnvironmentVariable("IL2CPP_INTEROP_DATABASES_LOCATION", InteropDir);

            Il2CppInteropRuntime.Create(new RuntimeConfiguration
            {
                UnityVersion = new Version(6000, 0, 61),
                DetourProvider = new StandaloneDobbyDetourProvider()
            })
            .AddHarmonySupport()
            .Start();

            Log?.LogInfo("Il2CppInteropRuntime started with HarmonySupport.");

            if (_gameAssemblyHandle == IntPtr.Zero)
            {
                string gameAsmPath = Path.Combine(GameRootDir, "GameAssembly.dll");
                NativeLibrary.TryLoad(gameAsmPath, out _gameAssemblyHandle);
            }

            if (_gameAssemblyHandle != IntPtr.Zero)
            {
                ApplyNativeWorkerCrashGuard(_gameAssemblyHandle);
            }

            if (_gameAssemblyHandle != IntPtr.Zero &&
                NativeLibrary.TryGetExport(_gameAssemblyHandle, "il2cpp_runtime_invoke", out _runtimeInvokeOriginalPtr))
            {
                _pinnedInvokeHook = OnIl2CppRuntimeInvoke;
                IntPtr detourPtr = Marshal.GetFunctionPointerForDelegate(_pinnedInvokeHook);
                if (DobbyPrepare(_runtimeInvokeOriginalPtr, detourPtr, out IntPtr tramp) == 0 && tramp != IntPtr.Zero)
                {
                    _runtimeInvokeTrampoline = Marshal.GetDelegateForFunctionPointer<RuntimeInvokeDelegate>(tramp);
                    DobbyCommit(_runtimeInvokeOriginalPtr);
                    Log?.LogInfo($"Armed il2cpp_runtime_invoke hook at 0x{_runtimeInvokeOriginalPtr.ToInt64():X}.");
                }
                else
                {
                    Log?.LogError("DobbyPrepare failed for il2cpp_runtime_invoke.");
                }
            }
            else
            {
                Log?.LogError("Could not locate GameAssembly.dll il2cpp_runtime_invoke export.");
            }
        }

        private const int ExpectedGameAssemblyTimestamp = 1792326229;
        private const int WorkerDispatchCallRva = 5445320;
        private const int GuardCodeCaveRva = 5445346;
        private const int NullSensitiveRoutineRva = 5282768;
        private const uint PageExecuteReadWrite = 0x40u;

        private static readonly byte[] ExpectedDispatchCall = new byte[5] { 232, 3, 133, 253, 255 };
        private static readonly byte[] ExpectedCodeCave = new byte[13] { 204, 204, 204, 204, 204, 204, 204, 204, 204, 204, 204, 204, 204 };

        [DllImport("kernel32.dll", SetLastError = true)]
        private static extern bool VirtualProtect(IntPtr address, UIntPtr size, uint newProtection, out uint oldProtection);

        [DllImport("kernel32.dll")]
        private static extern IntPtr GetCurrentProcess();

        [DllImport("kernel32.dll", SetLastError = true)]
        private static extern bool FlushInstructionCache(IntPtr process, IntPtr baseAddress, UIntPtr size);

        private static void ApplyNativeWorkerCrashGuard(IntPtr moduleHandle)
        {
            try
            {
                int peHeaderOffset = Marshal.ReadInt32(moduleHandle, 60);
                int timestamp = Marshal.ReadInt32(moduleHandle, peHeaderOffset + 8);
                if (timestamp != ExpectedGameAssemblyTimestamp)
                {
                    Log?.LogWarning($"Native worker crash guard skipped: GameAssembly timestamp 0x{timestamp:X} != expected.");
                    return;
                }

                IntPtr dispatchCall = IntPtr.Add(moduleHandle, WorkerDispatchCallRva);
                IntPtr codeCave = IntPtr.Add(moduleHandle, GuardCodeCaveRva);
                IntPtr originalRoutine = IntPtr.Add(moduleHandle, NullSensitiveRoutineRva);

                byte[] callRedirect = BuildRelativeCall(dispatchCall, codeCave);
                if (BytesMatch(dispatchCall, callRedirect))
                {
                    Log?.LogInfo("Native worker null-class crash guard already active.");
                    return;
                }

                if (!BytesMatch(dispatchCall, ExpectedDispatchCall) || !BytesMatch(codeCave, ExpectedCodeCave))
                {
                    Log?.LogWarning("Native worker crash guard skipped: byte pattern mismatch.");
                    return;
                }

                byte[] stub = new byte[13] { 72, 133, 201, 116, 5, 233, 0, 0, 0, 0, 51, 192, 195 };
                byte[] relJump = BitConverter.GetBytes(checked((int)(originalRoutine.ToInt64() - IntPtr.Add(codeCave, 10).ToInt64())));
                Buffer.BlockCopy(relJump, 0, stub, 6, 4);

                if (WriteExecutableBytes(codeCave, stub) && WriteExecutableBytes(dispatchCall, callRedirect))
                {
                    Log?.LogInfo("Native worker null-class crash guard applied successfully.");
                }
                else
                {
                    Log?.LogWarning("Native worker crash guard VirtualProtect write failed.");
                }
            }
            catch (Exception ex)
            {
                Log?.LogWarning($"Native worker crash guard error: {ex.Message}");
            }
        }

        private static byte[] BuildRelativeCall(IntPtr instruction, IntPtr target)
        {
            byte[] bytes = new byte[5] { 232, 0, 0, 0, 0 };
            byte[] rel = BitConverter.GetBytes(checked((int)(target.ToInt64() - IntPtr.Add(instruction, 5).ToInt64())));
            Buffer.BlockCopy(rel, 0, bytes, 1, 4);
            return bytes;
        }

        private static bool BytesMatch(IntPtr address, byte[] expected)
        {
            for (int i = 0; i < expected.Length; i++)
            {
                if (Marshal.ReadByte(address, i) != expected[i]) return false;
            }
            return true;
        }

        private static bool WriteExecutableBytes(IntPtr address, byte[] bytes)
        {
            if (!VirtualProtect(address, (UIntPtr)(ulong)bytes.Length, PageExecuteReadWrite, out uint oldProt))
                return false;
            try
            {
                Marshal.Copy(bytes, 0, address, bytes.Length);
                return FlushInstructionCache(GetCurrentProcess(), address, (UIntPtr)(ulong)bytes.Length);
            }
            finally
            {
                VirtualProtect(address, (UIntPtr)(ulong)bytes.Length, oldProt, out _);
            }
        }

        [MethodImpl(MethodImplOptions.NoInlining)]
        private static IntPtr OnIl2CppRuntimeInvoke(IntPtr method, IntPtr obj, IntPtr parameters, IntPtr exc)
        {
            if (method == IntPtr.Zero)
            {
                if (exc != IntPtr.Zero)
                {
                    try { Marshal.WriteIntPtr(exc, IntPtr.Zero); } catch { }
                }
                return IntPtr.Zero;
            }

            if (!_initializedEngine)
            {
                try
                {
                    IntPtr namePtr = IL2CPP.il2cpp_method_get_name(method);
                    string methodName = Marshal.PtrToStringAnsi(namePtr);
                    if (string.Equals(methodName, "Internal_ActiveSceneChanged", StringComparison.Ordinal))
                    {
                        _initializedEngine = true;
                        InitializeEngineOnMainThread();
                    }
                }
                catch (Exception ex)
                {
                    Log?.LogError($"Runtime invoke bootstrap error: {ex}");
                }
            }

            return _runtimeInvokeTrampoline(method, obj, parameters, exc);
        }

        [MethodImpl(MethodImplOptions.NoInlining)]
        private static void InitializeEngineOnMainThread()
        {
            try
            {
                PreloadInteropAssemblies();
                MapEditorPlugin.InitializeStandalone();
            }
            catch (Exception ex)
            {
                Log?.LogError($"Engine initialization error: {ex}");
            }
        }

        [MethodImpl(MethodImplOptions.NoInlining)]
        private static void PreloadInteropAssemblies()
        {
            if (!Directory.Exists(InteropDir)) return;
            int loaded = 0;
            foreach (var dll in Directory.EnumerateFiles(InteropDir, "*.dll"))
            {
                string simpleName = Path.GetFileNameWithoutExtension(dll);
                if (simpleName.Equals("netstandard", StringComparison.OrdinalIgnoreCase) ||
                    simpleName.Equals("Il2Cppnetstandard", StringComparison.OrdinalIgnoreCase))
                {
                    continue;
                }
                try
                {
                    AssemblyLoadContext.Default.LoadFromAssemblyPath(dll);
                    loaded++;
                }
                catch { }
            }
            Log?.LogInfo($"Preloaded {loaded} interop assemblies from {InteropDir}.");
        }
    }
}

namespace Doorstop
{
    [System.Reflection.Obfuscation(Exclude = true, ApplyToMembers = true)]
    public static class Entrypoint
    {
        [System.Reflection.Obfuscation(Exclude = true)]
        public static void Start()
        {
            SkerRitualMapEditor.StandaloneBootstrap.BootstrapFromDoorstop();
        }
    }
}
