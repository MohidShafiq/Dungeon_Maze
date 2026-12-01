// AssetDeck — Unity version compatibility helpers.
//
// Why this file exists:
//
// Unity renames and outright *removes* import-pipeline APIs between versions.
// `ModelImporter.importMaterials` was deprecated in 2019.3 and removed in
// 2020.2 (replaced by `materialImportMode`). A hard reference to a removed
// member is a compile error for the entire project, which means a single
// version mismatch stops the connector from loading at all.
//
// So anything that has churned historically is set by NAME at runtime instead
// of being referenced directly. The connector then compiles against old and new
// editors alike, and degrades quietly instead of breaking the build.

using System;
using System.Reflection;
using UnityEditor;

namespace AssetDeck
{
    internal static class Compat
    {
        const BindingFlags Flags = BindingFlags.Public | BindingFlags.Instance;

        /// <summary>
        /// Set a property if the running editor has it and it is writable.
        /// Accepts enums by name so callers never have to name a type that may
        /// not exist in this version.
        /// </summary>
        public static bool TrySet(object target, string name, object value)
        {
            if (target == null) return false;
            try
            {
                var prop = target.GetType().GetProperty(name, Flags);
                if (prop == null || !prop.CanWrite) return false;

                object converted = value;
                if (prop.PropertyType.IsEnum)
                    converted = value is string ? Enum.Parse(prop.PropertyType, (string)value, true) : value;
                else if (prop.PropertyType == typeof(bool))
                    converted = Convert.ToBoolean(value);
                else if (prop.PropertyType != value.GetType())
                    converted = Convert.ChangeType(value, prop.PropertyType);

                prop.SetValue(target, converted, null);
                return true;
            }
            catch
            {
                return false; // never let a nicety break an import
            }
        }

        /// <summary>
        /// Stop the model importer creating its own materials. We build a proper
        /// PBR material ourselves, so embedded/default materials are just noise.
        ///   2020.2+  materialImportMode = None
        ///   2018–2020 importMaterials   = false
        /// </summary>
        public static void DisableImportedMaterials(ModelImporter mi)
        {
            if (mi == null) return;
            if (TrySet(mi, "materialImportMode", "None")) return;
            TrySet(mi, "importMaterials", false);
        }

        /// <summary>Import normals/tangents without relying on a specific enum type.</summary>
        public static void ConfigureNormals(ModelImporter mi)
        {
            if (mi == null) return;
            TrySet(mi, "importNormals", "Import");
            TrySet(mi, "importTangents", "CalculateMikk");
        }

        /// <summary>
        /// Linear (non-colour) sampling for data maps. `sRGBTexture` is the modern
        /// property; `linearTexture` is its inverse and was deprecated, so it is
        /// only touched when sRGBTexture is unavailable.
        /// </summary>
        public static void SetLinear(TextureImporter ti, bool linear)
        {
            if (ti == null) return;
            if (TrySet(ti, "sRGBTexture", !linear)) return;
            TrySet(ti, "linearTexture", linear);
        }

        /// <summary>Report which import API this editor uses — handy in the status window.</summary>
        public static string ImportApiVersion()
        {
            var t = typeof(ModelImporter);
            if (t.GetProperty("materialImportMode", Flags) != null) return "materialImportMode (2020.2+)";
            if (t.GetProperty("importMaterials", Flags) != null) return "importMaterials (legacy)";
            return "unknown";
        }
    }
}
