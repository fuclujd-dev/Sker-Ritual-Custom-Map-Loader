using System;
using System.IO;
using System.Reflection;
using System.Runtime.InteropServices;

namespace SkerCatacombsBootstrap
{
    internal static class Program
    {
        [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
        private static extern bool DeleteFileW(string lpFileName);

        private static void TryUnblockFile(string path)
        {
            if (string.IsNullOrEmpty(path)) return;
            try { DeleteFileW(path + ":Zone.Identifier"); } catch { }
        }

        [STAThread]
        public static int Main(string[] args)
        {
            try { Console.Title = "Sker Custom Maps Launcher"; } catch { }
            string baseDir = AppDomain.CurrentDomain.BaseDirectory;
            string dllPath = Path.Combine(baseDir, "SkerCustomMapsLauncher.dll");
            if (!File.Exists(dllPath))
            {
                dllPath = Path.Combine(baseDir, "SkerCatacombsLauncher.dll");
            }
            if (!File.Exists(dllPath))
            {
                Console.Error.WriteLine($"[Error] Missing required file: {dllPath}");
                Console.WriteLine("Press Enter to exit...");
                try { Console.ReadLine(); } catch { }
                return 1;
            }

            TryUnblockFile(dllPath);
            try { TryUnblockFile(Assembly.GetExecutingAssembly().Location); } catch { }

            try
            {
                Assembly coreAsm;
                try
                {
                    coreAsm = Assembly.UnsafeLoadFrom(dllPath);
                }
                catch
                {
                    coreAsm = Assembly.LoadFrom(dllPath);
                }
                Type entryType = coreAsm.GetType("SkerCatacombs.Portable.LauncherEntry", throwOnError: true);
                MethodInfo runMethod = entryType.GetMethod("Run", BindingFlags.Public | BindingFlags.Static);
                if (runMethod == null)
                {
                    Console.Error.WriteLine("[Error] Invalid SkerCatacombsLauncher.dll entry point.");
                    return 1;
                }
                object res = runMethod.Invoke(null, new object[] { args ?? Array.Empty<string>(), dllPath });
                return res is int code ? code : 0;
            }
            catch (TargetInvocationException tie) when (tie.InnerException != null)
            {
                Console.Error.WriteLine($"[Error] {tie.InnerException.Message}");
                Console.WriteLine("Press Enter to exit...");
                try { Console.ReadLine(); } catch { }
                return 1;
            }
            catch (Exception ex)
            {
                Console.Error.WriteLine($"[Error] {ex.Message}");
                Console.WriteLine("Press Enter to exit...");
                try { Console.ReadLine(); } catch { }
                return 1;
            }
        }
    }
}
