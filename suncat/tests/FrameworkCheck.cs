/**
 * @file FrameworkCheck.cs
 * @brief Verify the compiled launcher against Windows reference metadata without running it.
 * The build uses Mono.Cecil here only. Default resolution would search the local runtime
 * and could incorrectly approve a reference that is only available on Mono.
 */
using System;
using System.Collections.Generic;
using System.IO;
using Mono.Cecil;

namespace Suncat {
    /** @brief Resolve managed types and members exclusively against the target framework. */
    internal sealed class FrameworkCheck : IAssemblyResolver {
        private readonly Dictionary<string, AssemblyDefinition> loaded =
            new Dictionary<string, AssemblyDefinition>(); ///< Reference assemblies for a single check.
        private int errors; ///< All unresolved references or incorrect assembly identities.

        /** @brief Accept a simple framework assembly name and never use the GAC or runtime directory. */
        public AssemblyDefinition Resolve(AssemblyNameReference name) {
            if (!System.Text.RegularExpressions.Regex.IsMatch(name.Name, @"\A[A-Za-z0-9.]+\z"))
                throw new InvalidDataException("Invalid framework assembly name.");
            AssemblyDefinition file;
            if (!loaded.TryGetValue(name.Name, out file)) {
                string directory = name.Name == "Microsoft.Web.WebView2.Core" ||
                    name.Name == "Microsoft.Web.WebView2.WinForms" ? "webview" : "net48";
                string path = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, directory, name.Name + ".dll");
                file = AssemblyDefinition.ReadAssembly(path, new ReaderParameters { AssemblyResolver = this });
                loaded.Add(name.Name, file);
            }
            return file;
        }

        /** @brief Keep the same resolver for indirect assembly lookups. */
        public AssemblyDefinition Resolve(AssemblyNameReference name, ReaderParameters parameters) {
            return Resolve(name);
        }

        /** @brief Close the metadata files before the next compilation. */
        public void Dispose() {
            foreach (var file in loaded.Values) file.Dispose();
        }

        /** @brief Collect all mismatches so one failure does not hide the next broken call. */
        private void Missing(string value) {
            Console.Error.WriteLine("Not in .NET Framework 4.8: " + value);
            errors++;
        }

        /** @brief Inspect every managed reference in the exact binary destined for distribution. */
        private bool Check(string path) {
            using (var app = AssemblyDefinition.ReadAssembly(path, new ReaderParameters { AssemblyResolver = this })) {
                var module = app.MainModule;
                int types = 0, members = 0;
                foreach (var reference in module.AssemblyReferences)
                    if (Resolve(reference).Name.FullName != reference.FullName) Missing(reference.FullName);
                foreach (var type in module.GetTypeReferences()) {
                    if (type.Resolve() == null) Missing(type.FullName);
                    types++;
                }
                foreach (var member in module.GetMemberReferences()) {
                    if (member.Resolve() == null) Missing(member.FullName);
                    members++;
                }
                Console.WriteLine("{0} {1} | {2} types, {3} members, {4} mismatches",
                    app.Name.Name, app.Name.Version, types, members, errors);
                return errors == 0;
            }
        }

        /** @brief Exit unsuccessfully on a missing assembly, unresolved API or incorrect identity. */
        public static int Main(string[] files) {
            if (files.Length == 0) throw new ArgumentException("Supply a .NET Framework executable.");
            foreach (string path in files)
                using (var check = new FrameworkCheck())
                    if (!check.Check(path)) return 1;
            return 0;
        }
    }
}
