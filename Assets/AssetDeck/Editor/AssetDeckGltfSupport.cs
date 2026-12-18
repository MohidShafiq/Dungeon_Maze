// AssetDeck — glTF (.glb / .gltf) support probe for Unity.
//
// Amazon Berkeley Objects ships glTF 2.0 and nothing else, so whether Unity can
// read a .glb depends entirely on glTFast being resolved in this project.
//
// HOW THIS IS DETECTED, AND WHY IT IS DONE THIS WAY
//
// The first version of this file looked for a ScriptedImporter that claims the
// .glb extension. That broke in a real editor for two reasons:
//
//   1. ScriptedImporter and ScriptedImporterAttribute live in
//      UnityEditor.AssetImporters, not UnityEditor. The compile-time stubs used
//      for local checking had them in the wrong namespace, so the code compiled
//      locally and failed only on the user's machine.
//   2. It called ScriptedImporterAttribute.GetExtension(), which does not exist.
//      That would have been the next error, hidden behind the first three.
//
// So this file now uses only APIs that certainly exist, and prefers the
// filesystem and the package manifest over reflection:
//
//   * A resolved package always appears as Library/PackageCache/com.unity.cloud.gltfast@<ver>
//     (or Packages/com.unity.gltfast for an embedded copy).
//   * The manifest declares the dependency.
//   * Failing both, a scan for the GLTFast assembly/type.
//
// None of those can fail to compile on any Unity version.

using System;
using System.IO;
using System.Reflection;
using UnityEngine;

namespace AssetDeck
{
    internal static class GltfSupport
    {
        static bool? _cached;

        /// <summary>Package ids glTFast has shipped under.</summary>
        static readonly string[] PackageIds = { "com.unity.cloud.gltfast", "com.unity.gltfast" };

        public static bool Available()
        {
            if (_cached.HasValue && _cached.Value) return true;
            _cached = Probe();
            return _cached.Value;
        }

        static bool Probe()
        {
            var root = ProjectRoot();
            if (root != null)
            {
                // 1. Resolved into the package cache (the normal case).
                try
                {
                    var cache = Path.Combine(root, "Library", "PackageCache");
                    if (Directory.Exists(cache))
                    {
                        foreach (var dir in Directory.GetDirectories(cache))
                        {
                            var name = Path.GetFileName(dir);
                            foreach (var id in PackageIds)
                            {
                                if (name.StartsWith(id + "@", StringComparison.OrdinalIgnoreCase) ||
                                    name.Equals(id, StringComparison.OrdinalIgnoreCase))
                                    return true;
                            }
                        }
                    }
                }
                catch (Exception)
                {
                    // Unreadable Library folder: fall through to the other checks.
                }

                // 2. Embedded under Packages/.
                try
                {
                    foreach (var id in PackageIds)
                    {
                        if (Directory.Exists(Path.Combine(root, "Packages", id))) return true;
                    }
                }
                catch (Exception) { }

                // 3. Still declared in manifest.json but not yet resolved. The
                //    import will start working as soon as Unity finishes; the
                //    caller treats this as "present" so it does not shout
                //    "install glTFast" at someone who just installed it.
                try
                {
                    var manifest = Path.Combine(root, "Packages", "manifest.json");
                    if (File.Exists(manifest))
                    {
                        var text = File.ReadAllText(manifest);
                        foreach (var id in PackageIds)
                        {
                            if (text.IndexOf("\"" + id + "\"", StringComparison.OrdinalIgnoreCase) >= 0) return true;
                        }
                    }
                }
                catch (Exception) { }
            }

            // 4. Last resort: the importer type is loaded even if the folder
            //    layout is unusual. Plain reflection, no generics, no TypeCache.
            try
            {
                foreach (var asm in AppDomain.CurrentDomain.GetAssemblies())
                {
                    var name = asm.GetName();
                    if (name == null || name.Name == null) continue;
                    if (name.Name.IndexOf("glTFast", StringComparison.OrdinalIgnoreCase) >= 0 ||
                        name.Name.IndexOf("GLTFast", StringComparison.OrdinalIgnoreCase) >= 0)
                        return true;

                    Type[] types;
                    try { types = asm.GetTypes(); }
                    catch (ReflectionTypeLoadException partial) { types = partial.Types ?? new Type[0]; }
                    catch (Exception) { continue; }

                    foreach (var t in types)
                    {
                        if (t != null && (t.FullName ?? "").StartsWith("GLTFast.", StringComparison.Ordinal))
                            return true;
                    }
                }
            }
            catch (Exception) { }

            return false;
        }

        /// <summary>The Unity project folder, derived from the app's data path.</summary>
        static string ProjectRoot()
        {
            try
            {
                // dataPath is <project>/Assets, so its parent is the project.
                // <project>/Assets, so its parent is the project.
                var data = Application.dataPath;
                if (string.IsNullOrEmpty(data)) return null;
                var parent = Directory.GetParent(data);
                return parent != null ? parent.FullName : null;
            }
            catch (Exception)
            {
                return null;
            }
        }

        public static string MissingMessage()
        {
            return "This model is glTF (.glb/.gltf), and Unity has no built-in glTF importer, so " +
                   "glTFast is required. In AssetDeck: Settings -> Unity -> \"Install glTFast\", then " +
                   "re-send. Unity resolves the package while the editor has focus (watch the " +
                   "progress bar, bottom-right), after which .glb imports work normally. " +
                   "Amazon Berkeley Objects only publishes glTF, so this is needed for every ABO asset.";
        }

        /// <summary>Forget the cached answer, e.g. right after the package is installed.</summary>
        public static void Reset() { _cached = null; }
    }
}
