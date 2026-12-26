/**
 * @file DashboardRuntime.cs
 * @brief Materialize the bundled WebView2 adapters only when opening a dashboard.
 */
using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Reflection;
using System.Runtime.CompilerServices;
using System.Windows.Forms;

namespace Suncat {
    /** @brief Keep the launcher usable even on a PC missing the Windows WebView2 runtime. */
    internal static class DashboardRuntime {
        private static readonly string[] Names = { "Microsoft.Web.WebView2.Core.dll",
            "Microsoft.Web.WebView2.WinForms.dll", "WebView2Loader.dll", "LICENSE.txt" }; ///< Only approved resources.
        private static readonly List<Assembly> Modules = new List<Assembly>(); ///< Two managed adapters.
        private static string loader; ///< Initialized once for this process.

        /** @brief Use the digest of the embedded SDK as its directory, never the launcher's current directory. */
        internal static string Extract(Package paths) {
            using (var input = Assembly.GetExecutingAssembly().GetManifestResourceStream("webview.zip")) {
                string folder = Package.SafePath(paths.Root, "runtime/" + Package.Digest(input).Substring(0, 24));
                Directory.CreateDirectory(folder);
                using (var zip = new ZipArchive(input, ZipArchiveMode.Read)) {
                    foreach (string name in Names) {
                        string file = Package.SafePath(folder, name);
                        Package.CheckPath(paths.Root, file);
                        using (var data = new MemoryStream()) {
                            using (var source = zip.GetEntry(name).Open()) source.CopyTo(data);
                            string digest = Package.Digest(data);
                            if (File.Exists(file)) {
                                using (var disk = File.OpenRead(file))
                                    if (Package.Digest(disk) == digest) continue;
                            }
                            Package.Atomic(file, data.ToArray());
                        }
                    }
                }
                return folder;
            }
        }

        /** @brief Resolve only exact identities from the SDK supplied by this build. */
        private static Assembly Resolve(object sender, ResolveEventArgs e) {
            return Modules.Find(module => module.FullName == e.Name);
        }

        /** @brief Verify and hold each DLL through loading. Never search beside the downloaded launcher. */
        internal static void Load(Package paths) {
            if (loader != null) return;
            string folder = Extract(paths);
            var handles = new List<FileStream>();
            try {
                using (var input = Assembly.GetExecutingAssembly().GetManifestResourceStream("webview.zip"))
                using (var zip = new ZipArchive(input, ZipArchiveMode.Read)) {
                    for (int i = 0; i < 3; i++) {
                        string file = Package.SafePath(folder, Names[i]);
                        Package.CheckPath(paths.Root, file);
                        var disk = File.OpenRead(file);
                        handles.Add(disk);
                        using (var data = new MemoryStream()) {
                            using (var source = zip.GetEntry(Names[i]).Open()) source.CopyTo(data);
                            if (Package.Digest(disk) != Package.Digest(data))
                                throw new InvalidDataException("The local dashboard runtime changed. Reopen Suncat to repair it.");
                        }
                    }
                }
                for (int i = 0; i < 2; i++) {
                    var module = Assembly.LoadFrom(handles[i].Name);
                    if (!String.Equals(module.Location, handles[i].Name, StringComparison.OrdinalIgnoreCase))
                        throw new InvalidDataException("An unexpected dashboard component is loaded. Reopen Suncat.");
                    Modules.Add(module);
                }
                AppDomain.CurrentDomain.AssemblyResolve += Resolve;
                Initialize(folder);
                loader = folder;
            } finally {
                foreach (var handle in handles) handle.Dispose();
            }
        }

        /** @brief Delay JIT binding to SDK types until the verified managed adapters are loaded. */
        [MethodImpl(MethodImplOptions.NoInlining)]
        private static void Initialize(string folder) {
            Microsoft.Web.WebView2.Core.CoreWebView2Environment.SetLoaderDllFolderPath(folder);
        }

        /** @brief Create the actual control only in a process that loaded the verified SDK. */
        [MethodImpl(MethodImplOptions.NoInlining)]
        internal static IDashboard NewView(Package paths, Action<string> failure, Action<string> pairing) {
            return new DashboardView(paths, failure, pairing);
        }
    }

    /** @brief Small, non-scriptable surface used by the launcher. */
    internal interface IDashboard : IDisposable {
        Control Control { get; } ///< Visible dashboard area.
        System.Threading.Tasks.Task Open(DashboardPin pin, string route); ///< Load a managed page.
        void CheckPairing(); ///< Refresh only pending requests when minimized.
        void Review(string id); ///< Ask the authenticated page to review the indicated request.
    }
}
