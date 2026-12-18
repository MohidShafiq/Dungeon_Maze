// AssetDeck — Unity material & model importer.
//
// Unity's material story is the awkward one:
//   * Built-in pipeline uses the "Standard" shader with _MainTex/_BumpMap.
//   * URP uses "Universal Render Pipeline/Lit" with _BaseMap/_BumpMap.
//   * HDRP uses "HDRP/Lit" with _BaseColorMap/_NormalMap.
// The app sends one manifest regardless, so this file detects the active
// pipeline and binds the right properties in the right colour space.
//
// Everything here runs on Unity's main thread (it touches AssetDatabase).

using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEngine;

namespace AssetDeck
{
    internal static class Catalog
    {
        /// <summary>Folder the assets live in. Mirrors Cargo's /Game/... concept.</summary>
        public static string Root = "Assets/AssetDeck";

        /// <summary>perAsset | flat — whether one asset gets its own folder.</summary>
        public static string FolderStructure = "perAsset";

        /// <summary>
        /// Provider of the asset currently being imported. Set from the manifest
        /// before any path is built, so FolderFor can group by source.
        /// </summary>
        public static string Provider = "";
    }

    internal enum Pipeline { BuiltIn, URP, HDRP }

    internal static class PipelineDetect
    {
        static Pipeline? _cached;

        public static Pipeline Current
        {
            get
            {
                if (_cached.HasValue) return _cached.Value;
                _cached = Detect();
                return _cached.Value;
            }
        }

        public static void Reset() { _cached = null; }

        static Pipeline Detect()
        {
            // The most reliable signal is the graphics settings asset type, but it
            // lives in different namespaces per Unity version, so reflection is
            // safer than a hard type reference that would break the compile on
            // other versions. Fall back to shader presence.
            var settings = UnityEngine.Rendering.GraphicsSettings.currentRenderPipeline;
            if (settings != null)
            {
                var name = settings.GetType().Name;
                if (name.IndexOf("HD", StringComparison.OrdinalIgnoreCase) >= 0) return Pipeline.HDRP;
                if (name.IndexOf("Universal", StringComparison.OrdinalIgnoreCase) >= 0 ||
                    name.IndexOf("Lightweight", StringComparison.OrdinalIgnoreCase) >= 0) return Pipeline.URP;
                return Pipeline.URP;
            }
            return Pipeline.BuiltIn;
        }

        public static string LitShaderName(Pipeline p)
        {
            switch (p)
            {
                case Pipeline.HDRP: return "HDRP/Lit";
                case Pipeline.URP: return "Universal Render Pipeline/Lit";
                default: return "Standard";
            }
        }

        public static Shader FindLit()
        {
            // Names differ between package versions; try a few before giving up.
            var candidates = PipelineDetect.Current == Pipeline.HDRP
                ? new[] { "HDRP/Lit", "HDRP/LitTessellation" }
                : PipelineDetect.Current == Pipeline.URP
                    ? new[] { "Universal Render Pipeline/Lit", "Universal Render Pipeline/Simple Lit" }
                    : new[] { "Standard", "Legacy Shaders/Diffuse" };

            foreach (var c in candidates)
            {
                var s = Shader.Find(c);
                if (s != null) return s;
            }
            return Shader.Find("Standard");
        }
    }

    internal static class Paths
    {
        public static string Sanitise(string raw)
        {
            if (string.IsNullOrEmpty(raw)) return "asset";
            var bad = Path.GetInvalidFileNameChars().Union(new[] { ' ', '.', ':', '/', '\\' }).ToArray();
            var sb = new System.Text.StringBuilder();
            foreach (var ch in raw)
                sb.Append(Array.IndexOf(bad, ch) >= 0 ? '_' : ch);
            var s = sb.ToString().Trim('_');
            return string.IsNullOrEmpty(s) ? "asset" : s;
        }

        /// <summary>
        /// Asset-folder path for a given asset.
        ///
        /// The layout mirrors the library on disk, and always groups by source
        /// and then by kind, because a project with 128 imported assets in one
        /// flat folder is unusable:
        ///
        ///   Assets/AssetDeck/polyhaven/models/gothic_cabinet_01
        ///   Assets/AssetDeck/ambientcg/textures/rock_01
        ///   Assets/AssetDeck/grab3d/models/1970s-coupe
        ///
        /// FolderStructure then decides whether the asset keeps its own folder
        /// ("perAsset", the default) or is dropped straight into the type folder.
        /// </summary>
        public static string FolderFor(string type, string id)
        {
            var root = Catalog.Root.Replace((char)92, (char)47).TrimEnd((char)47);
            var safeId = Sanitise(id);
            var kind = KindFolder(type);
            var source = SourceFolder(Catalog.Provider);
            var shaped = root + "/" + source + "/" + kind;
            switch ((Catalog.FolderStructure ?? "perAsset").ToLowerInvariant())
            {
                case "flat":
                    return shaped;
                default:
                    return shaped + "/" + safeId;
            }
        }

        /// <summary>
        /// The source folder name. Poly Haven and ambientCG are lowercase and
        /// unspaced to match the library folder on disk; anything unknown keeps
        /// its own name rather than being lumped under "misc", so a new source is
        /// never silently mixed in with another.
        /// </summary>
        public static string SourceFolder(string provider)
        {
            switch ((provider ?? "").ToLowerInvariant())
            {
                case "polyhaven": return "polyhaven";
                case "ambientcg": return "ambientcg";
                case "abo": return "abo";
                case "ies": return "ies";
                case "lazytextures": return "lazytextures";
                case "grab3d": return "grab3d";
                case "threedassets": return "threedassets";
                case "thebasemesh": return "thebasemesh";
                case "fab": return "fab";
                case "": return "unsorted";
                default: return Sanitise(provider.ToLowerInvariant());
            }
        }

        /// <summary>
        /// Kind folder, lowercase so it matches the library on disk:
        /// Assets/AssetDeck/polyhaven/models, .../textures, .../hdris.
        /// </summary>
        public static string KindFolder(string type)
        {
            switch ((type ?? "").ToLowerInvariant())
            {
                case "hdris": return "hdris";
                case "models": return "models";
                case "lights": return "lights";
                default: return "textures";
            }
        }

        public static string ProjectRoot
        {
            get
            {
                try
                {
                    var dataPath = Application.dataPath;
                    if (!string.IsNullOrEmpty(dataPath))
                    {
                        var norm = dataPath.Replace((char)92, (char)47).TrimEnd((char)47);
                        if (norm.EndsWith("/Assets", StringComparison.OrdinalIgnoreCase))
                            return norm.Substring(0, norm.Length - 7);
                        var parent = Path.GetDirectoryName(dataPath);
                        if (!string.IsNullOrEmpty(parent)) return parent;
                    }
                }
                catch { }
                return Directory.GetCurrentDirectory();
            }
        }

        public static string ToAbsolute(string assetOrAbsPath)
        {
            if (string.IsNullOrEmpty(assetOrAbsPath)) return ProjectRoot;
            var norm = assetOrAbsPath.Replace((char)92, (char)47);
            if (norm.StartsWith("Assets/", StringComparison.OrdinalIgnoreCase) ||
                string.Equals(norm, "Assets", StringComparison.OrdinalIgnoreCase))
            {
                return Path.GetFullPath(Path.Combine(ProjectRoot, norm));
            }
            if (Path.IsPathRooted(assetOrAbsPath))
                return Path.GetFullPath(assetOrAbsPath);
            return Path.GetFullPath(Path.Combine(ProjectRoot, norm));
        }

        public static string EnsureFolder(string assetPath)
        {
            assetPath = assetPath.Replace('\\', '/');
            try
            {
                Directory.CreateDirectory(ToAbsolute(assetPath));
            }
            catch { }
            if (AssetDatabase.IsValidFolder(assetPath)) return assetPath;

            var parts = assetPath.Split('/');
            var current = parts[0]; // "Assets"
            for (var i = 1; i < parts.Length; i++)
            {
                var next = current + "/" + parts[i];
                if (!AssetDatabase.IsValidFolder(next))
                    AssetDatabase.CreateFolder(current, parts[i]);
                current = next;
            }
            return current;
        }

        public static bool IsDirectoryEmpty(string dir)
        {
            try
            {
                if (!Directory.Exists(dir)) return true;
                foreach (var f in Directory.GetFiles(dir))
                {
                    if (!f.EndsWith(".meta", StringComparison.OrdinalIgnoreCase) &&
                        !f.EndsWith(".DS_Store", StringComparison.OrdinalIgnoreCase))
                        return false;
                }
                foreach (var sub in Directory.GetDirectories(dir))
                {
                    if (!IsDirectoryEmpty(sub)) return false;
                }
                return true;
            }
            catch { return false; }
        }

        /// <summary>
        /// Remove `assetFolder` and any empty parent `<type>` / `<provider>` folders
        /// under `Catalog.Root` so a failed or skipped import never leaves an empty
        /// folder named after the library in Unity.
        /// </summary>
        public static void CleanupEmptyFolders(string assetFolder)
        {
            try
            {
                var cur = (assetFolder ?? "").Replace('\\', '/').TrimEnd('/');
                var root = Catalog.Root.Replace('\\', '/').TrimEnd('/');
                while (!string.IsNullOrEmpty(cur) &&
                       cur.StartsWith(root + "/", StringComparison.OrdinalIgnoreCase) &&
                       !string.Equals(cur, root, StringComparison.OrdinalIgnoreCase))
                {
                    var abs = ToAbsolute(cur);
                    if (!IsDirectoryEmpty(abs)) break;
                    try { AssetDatabase.DeleteAsset(cur); } catch { }
                    try { if (Directory.Exists(abs)) Directory.Delete(abs, true); } catch { }
                    try { if (File.Exists(abs + ".meta")) File.Delete(abs + ".meta"); } catch { }
                    var slash = cur.LastIndexOf('/');
                    if (slash <= 0) break;
                    cur = cur.Substring(0, slash);
                }
            }
            catch { }
        }

        /// <summary>
        /// Prune any empty `<provider>` / `<type>` / `<asset>` folders left under
        /// `Assets/AssetDeck` by earlier failed imports.
        /// </summary>
        public static void PruneEmptyFoldersUnderRoot()
        {
            try
            {
                var rootAsset = Catalog.Root.Replace('\\', '/').TrimEnd('/');
                var rootAbs = ToAbsolute(rootAsset);
                if (!Directory.Exists(rootAbs)) return;
                PruneEmptyRecursive(rootAbs, rootAsset, false);
            }
            catch { }
        }

        static bool PruneEmptyRecursive(string absDir, string assetDir, bool deleteSelfIfEmpty)
        {
            try
            {
                foreach (var sub in Directory.GetDirectories(absDir))
                {
                    var name = Path.GetFileName(sub);
                    PruneEmptyRecursive(sub, assetDir + "/" + name, true);
                }
                if (deleteSelfIfEmpty && IsDirectoryEmpty(absDir))
                {
                    try { AssetDatabase.DeleteAsset(assetDir); } catch { }
                    try { Directory.Delete(absDir, true); } catch { }
                    try { if (File.Exists(absDir + ".meta")) File.Delete(absDir + ".meta"); } catch { }
                    return true;
                }
            }
            catch { }
            return false;
        }

        /// <summary>Unique asset path, so a second import never clobbers the first.</summary>
        public static string Unique(string folder, string name, string ext)
        {
            var candidate = folder + "/" + name + ext;
            var n = 1;
            while (File.Exists(ToAbsolute(candidate)) || AssetDatabase.LoadAssetAtPath<UnityEngine.Object>(candidate) != null)
            {
                candidate = folder + "/" + name + "_" + n + ext;
                n++;
            }
            return candidate;
        }

        /// <summary>
        /// If `src` was already transferred directly into `folder` while the Unity
        /// project was closed, reuse that exact asset path instead of creating a
        /// duplicate `_1` copy.
        /// </summary>
        public static string TargetOrUnique(string src, string folder, string name, string ext)
        {
            var candidate = folder + "/" + name + ext;
            if (!string.IsNullOrEmpty(src))
            {
                try
                {
                    if (string.Equals(ToAbsolute(src), ToAbsolute(candidate), StringComparison.OrdinalIgnoreCase))
                        return candidate;
                }
                catch { }
            }
            return Unique(folder, name, ext);
        }
    }

    public static class Importer
    {
        /// <summary>
        /// How many textures the last material actually bound. Surfaced in the
        /// send confirmation and logged when zero, because a material that exists
        /// but binds nothing looks identical to a working one in the Project view
        /// (a blank sphere) and is maddening to diagnose.
        /// </summary>
        public static string LastBindSummary { get; private set; }

        // Stage tracking. An editor crash leaves no stack trace, so the last stage
        // written is the only evidence of where it died.
        static readonly List<string> _stages = new List<string>();
        static void Stage(string what)
        {
            _stages.Add(DateTime.Now.ToString("HH:mm:ss") + "  " + what);
            try
            {
                var dir = Path.GetDirectoryName(ImportLogPath);
                Directory.CreateDirectory(dir);
                File.WriteAllText(ImportLogPath + ".stage", string.Join(Environment.NewLine, _stages.ToArray()));
            }
            catch { }
        }

        // One import at a time: a second request arriving while the first is still
        // copying and refreshing compounds Unity's import work and is a plausible
        // route to the editor dying.
        static bool _busy;
        public static bool Busy { get { return _busy; } }

        // A Fab asset can carry dozens of 4K maps. Unity reimports everything it is
        // given, so an unbounded copy is a memory spike for no visual gain.
        const int MaxMapsPerAsset = 24;

        static int _boundCount;
        static int _foundCount;

        /// <summary>Entry point called by the bridge once a manifest arrives.</summary>
        public static string Import(Manifest m)
        {
            if (m == null) throw new ArgumentNullException("m");
            if (_busy) throw new Exception("An AssetDeck import is already running — wait for it to finish.");
            _busy = true;
            _stages.Clear();
            Stage("start " + m.name + " (" + m.type + ")");
            LastBindSummary = null; // never let the previous asset's result leak in
            Notes.Clear();          // nor the previous asset's warnings
            // Set the source BEFORE any path is built: FolderFor groups by it.
            Catalog.Provider = m.provider;
            var folder = Paths.FolderFor(m.type, m.id);

            try
            {
                string result;
                switch ((m.type ?? "").ToLowerInvariant())
                {
                    case "hdris":
                        result = ImportHdri(m, folder);
                        break;
                    case "models":
                        result = (m.lod != null && m.lod.Count > 1)
                            ? ImportLodSet(m, folder)
                            : ImportModel(m, folder);
                        break;
                    case "lights":
                        result = ImportIesProfile(m, folder);
                        break;
                    default:
                        result = ImportTextureSet(m, folder);
                        break;
                }
                WriteGenericLog(m, result);
                Stage("done");
                return result;
            }
            catch (Exception err)
            {
                Paths.CleanupEmptyFolders(folder);
                // Record failures too — a log that only appears on success is
                // useless precisely when it is needed.
                try
                {
                    var dir = Path.GetDirectoryName(ImportLogPath);
                    Directory.CreateDirectory(dir);
                    File.WriteAllText(
                        ImportLogPath,
                        "AssetDeck import log " + DateTime.Now.ToString("u") + "\n" +
                        "asset        : " + (m != null ? m.name : "?") + "\n" +
                        "assetDir     : " + (m != null ? m.assetDir : "?") + "\n" +
                        "RESULT       : FAILED\n" +
                        "error        : " + err.Message + "\n"
                    );
                }
                catch { }
                throw;
            }
            finally
            {
                _busy = false;
                Stage("finished");
                Paths.PruneEmptyFoldersUnderRoot();
                AssetDatabase.SaveAssets();
                AssetDatabase.Refresh();
            }
        }

        /* ------------------------------------------------------------ HDRI */

        static string ImportHdri(Manifest m, string folder)
        {
            var src = FirstExisting(m.maps != null ? m.maps.hdri : null);
            if (src == null) throw new Exception("Manifest listed no .hdr/.exr file");

            var dest = Paths.TargetOrUnique(src, folder, Path.GetFileNameWithoutExtension(src), Path.GetExtension(src));
            CopyInto(src, dest);
            ImportNewFiles(); // the importer does not exist until Unity imports the file

            var ti = AssetImporter.GetAtPath(dest) as TextureImporter;
            if (ti != null)
            {
                // A skybox/pano must not be clamped, mip-mapped or sRGB-encoded or
                // it will look muddy and wrong in the lighting.
                ti.textureShape = TextureImporterShape.Texture2D;
                ti.textureType = TextureImporterType.Default;
                Compat.SetLinear(ti, true); // never clamp/mipmap an HDRI to sRGB
                ti.mipmapEnabled = false;
                ti.wrapMode = TextureWrapMode.Repeat;
                ti.maxTextureSize = 8192;
                ti.npotScale = TextureImporterNPOTScale.None;
                ti.SaveAndReimport();
            }

            var tex = AssetDatabase.LoadAssetAtPath<Texture2D>(dest);
            if (tex != null) Selection.activeObject = tex;
            return "Imported HDRI " + m.name + " → " + dest;
        }

        /* ----------------------------------------------------------- models */

        static string ImportModel(Manifest m, string folder)
        {
            // Discover from DISK, not from the manifest's file lists.
            //
            // The manifest classifies files into roles, and when a role was missed
            // the connector found nothing to import — models arrived with no
            // textures folder at all. The downloaded folder is the source of
            // truth: it is the same folder the app wrote, so anything the app
            // fetched is there. The manifest is used only as a fallback.
            var onDisk = Discover(m.assetDir);

            string src = PickModel(onDisk, m);
            if (src == null)
            {
                // Distinguish "the folder is not there" from "the folder is there but
                // holds nothing Unity can read". They have completely different
                // causes, and reporting the second when the first is true sends the
                // user looking for a format problem that does not exist.
                var dir = m.assetDir ?? "";
                if (!Directory.Exists(dir))
                {
                    throw new Exception(
                        "The asset folder does not exist: " + dir +
                        " — the folder AssetDeck sent is not where the files are. " +
                        "If this is a Fab asset, check the Fab folder setting in AssetDeck.");
                }

                var seen = new List<string>();
                foreach (var f in onDisk)
                {
                    var e = Path.GetExtension(f).ToLowerInvariant();
                    if (!string.IsNullOrEmpty(e) && !seen.Contains(e)) seen.Add(e);
                }
                // Distinguish the three causes, because they need different
                // actions: still downloading, download never finished, or a
                // format Unity cannot read. Reporting all three as "wrong
                // format" sent the user looking for an FBX that does not exist.
                var partial = false;
                var onlyMetadata = true;
                foreach (var f in onDisk)
                {
                    if (f.EndsWith(".part", StringComparison.OrdinalIgnoreCase)) partial = true;
                    var name = Path.GetFileName(f);
                    if (!name.Equals("assetdeck.json", StringComparison.OrdinalIgnoreCase) &&
                        !name.Equals("CREDITS.txt", StringComparison.OrdinalIgnoreCase) &&
                        !name.EndsWith(".part", StringComparison.OrdinalIgnoreCase))
                        onlyMetadata = false;
                }

                if (partial || onlyMetadata)
                {
                    throw new Exception(
                        "This asset has not finished downloading, so there is no model to import yet. " +
                        "Folder: " + dir + ". Wait for its row in the Downloads dock to say \"done\" " +
                        "(Amazon Berkeley models are often 20-40 MB), then press Send again.");
                }

                throw new Exception(
                    "The folder exists but holds no model Unity can read: " + dir +
                    " — found " + (seen.Count == 0 ? "no files" : string.Join(", ", seen.ToArray())) +
                    ". Unity imports .fbx, .obj, .usdc and (with glTFast) .glb/.gltf; it cannot read " +
                    ".blend at all. If this is an Amazon Berkeley asset, install glTFast first " +
                    "(Settings -> Unity -> Install glTFast).");
            }

            var ext = Path.GetExtension(src).ToLowerInvariant();
            if (ext == ".glb" || ext == ".gltf")
            {
                // Unity has no built-in glTF support. Without this check the copy
                // succeeds, the import silently produces zero GameObjects, and the
                // user is left staring at an empty folder.
                if (!GltfSupport.Available())
                {
                    throw new Exception(GltfSupport.MissingMessage());
                }
            }
            // An FBX/Grab3D model carries no images at all, so Unity imports the
            // mesh with no material and the asset looks broken. Say so instead of
            // silently producing a grey model.
            if (ext == ".fbx" && !HasAnyImage(onDisk, m))
            {
                Notes.Add("This " + Path.GetFileName(src) + " has no texture images in it. " +
                          "Grab3D's FBX files reference maps that are never shipped with them; " +
                          "the GLB or the OBJ ZIP carries the real textures. The mesh is imported, " +
                          "but its material will be plain grey.");
            }

            var dest = Paths.TargetOrUnique(src, folder, Paths.Sanitise(m.name), ext);
            CopyInto(src, dest);

            // Companion .mtl files for Wavefront .obj models
            if (ext == ".obj")
            {
                foreach (var f in onDisk)
                {
                    if (f.EndsWith(".mtl", StringComparison.OrdinalIgnoreCase))
                    {
                        var mtlRel = Relative(m.assetDir ?? "", f).Replace('\\', '/');
                        CopyInto(f, folder + "/" + mtlRel);
                    }
                }
            }

            // The .gltf's companion buffer, and every image, mirroring the
            // folder layout so relative references inside the model still resolve.
            var maps = CopyModelTextures(onDisk, m, folder, ext);

            ImportNewFiles(); // nothing exists to Unity until this runs

            var mi = AssetImporter.GetAtPath(dest) as ModelImporter;
            if (mi != null)
            {
                // Keep material slots enabled on both .fbx and .obj so
                // RemapModelMaterials can discover and remap every slot identifier.
                if (ext == ".fbx" || ext == ".obj")
                {
                    Compat.ConfigureNormals(mi);
                }
                mi.SaveAndReimport();
                ImportNewFiles();
            }

            // A .glb copied into a project without a glTF importer does not
            // error — Unity imports it as a plain asset, creates no GameObjects,
            // and the whole import "succeeds" with nothing to show for it. That
            // silent no-op is worse than an error, so refuse it here.
            if (ext == ".glb" || ext == ".gltf")
            {
                var imported = AssetDatabase.LoadAllAssetsAtPath(dest);
                var hasMesh = false;
                foreach (var o in imported)
                {
                    if (o is Mesh || o is GameObject) { hasMesh = true; break; }
                }
                if (!hasMesh)
                {
                    AssetDatabase.DeleteAsset(dest);
                    throw new Exception(
                        "glTFast is present but imported no mesh from " + Path.GetFileName(dest) +
                        ". If the package was just added, let Unity finish resolving (progress bar, " +
                        "bottom right) and press Send again. Otherwise the .glb may use an extension " +
                        "glTFast does not support.");
                }
            }

            // One material per texture set. A multi-material model gets per-slot
            // materials; single-material models get the primary material.
            var bySet = BuildPerSetMaterials(m, maps, folder);
            var mat = BuildModelMaterial(m, maps, folder);

            // Bake the material(s) into the model asset first: this is what makes a
            // dragged-in model arrive textured without any manual step.
            var remapped = RemapModelMaterials(dest, bySet, mat);
            AssetDatabase.SaveAssets();

            var go = AssetDatabase.LoadAssetAtPath<GameObject>(dest);
            var placed = false;
            if (go != null)
            {
                var instance = PlaceInScene(go, m.name);
                if (instance != null)
                {
                    placed = ApplyPerSlotMaterials(instance, bySet, mat);
                    if (!placed && mat != null) placed = ApplyMaterial(instance, mat);
                    EditorUtility.SetDirty(instance);
                }
                Selection.activeObject = go;
            }

            // the generic log records the full outcome

            var note = mat != null
                ? ((placed || remapped)
                    ? " with material " + mat.name + " (" + LastBindSummary + ")"
                      + (remapped ? ", baked into the model" : "")
                    : " (material created; drop it on the model)")
                : " (no image files found in " + Path.GetFileName(m.assetDir ?? "?") + ")";
            return "Imported model " + m.name + " → " + dest + note;
        }

        /* --------------------------------------------------- disk discovery */

        /// <summary>Every file under a folder, a few levels deep. Never throws.</summary>
        static List<string> Discover(string dir)
        {
            var outList = new List<string>();
            if (string.IsNullOrEmpty(dir)) return outList;
            Collect(dir, 4, outList);
            return outList;
        }

        static void Collect(string dir, int depth, List<string> outList)
        {
            try
            {
                if (!Directory.Exists(dir)) return;
                foreach (var f in Directory.GetFiles(dir))
                {
                    if (!f.EndsWith(".part", StringComparison.OrdinalIgnoreCase) &&
                        !f.EndsWith(".meta", StringComparison.OrdinalIgnoreCase) &&
                        !f.EndsWith(".mat", StringComparison.OrdinalIgnoreCase) &&
                        !f.EndsWith(".prefab", StringComparison.OrdinalIgnoreCase) &&
                        !f.EndsWith(".unity", StringComparison.OrdinalIgnoreCase) &&
                        !f.EndsWith("assetdeck.json", StringComparison.OrdinalIgnoreCase) &&
                        !f.EndsWith("assetdeck-manifest.json", StringComparison.OrdinalIgnoreCase))
                        outList.Add(f);
                }
                if (depth <= 0) return;
                foreach (var d in Directory.GetDirectories(dir)) Collect(d, depth - 1, outList);
            }
            catch { }
        }

        /// <summary>True when anything that looks like a texture is present.</summary>
        static bool HasAnyImage(List<string> onDisk, Manifest m)
        {
            foreach (var f in onDisk) if (IsImage(f)) return true;
            foreach (var f in AllManifestFiles(m))
                if (f != null && f.path != null && IsImage(f.path) && File.Exists(f.path)) return true;
            return false;
        }

        /// <summary>
        /// Choose the model file. Unity imports fbx/glb/obj natively; glTF works
        /// too. .blend and .usdc need extra tooling, so they are last resorts.
        /// </summary>
        static string PickModel(List<string> files, Manifest m)
        {
            var isGrab = m != null && string.Equals(m.provider, "grab3d", StringComparison.OrdinalIgnoreCase);
            var order = isGrab
                ? new[] { ".obj", ".gltf", ".glb", ".fbx", ".usdc", ".usd" }
                : new[] { ".fbx", ".obj", ".gltf", ".glb", ".usdc", ".usd" };
            foreach (var ext in order)
            {
                foreach (var f in files)
                    if (f.EndsWith(ext, StringComparison.OrdinalIgnoreCase)) return f;
                // fall back to whatever the manifest listed for this extension
                var fromManifest = FindWithExt(m, ext);
                if (fromManifest != null) return fromManifest;
            }
            return null;
        }

        static bool IsImage(string path)
        {
            var ext = Path.GetExtension(path).ToLowerInvariant();
            return ext == ".jpg" || ext == ".jpeg" || ext == ".png" || ext == ".tga" ||
                   ext == ".tif" || ext == ".tiff" || ext == ".exr" || ext == ".hdr" || ext == ".psd";
        }

        static readonly List<string> _lastCopiedModelTextures = new List<string>();

        static bool IsPreviewImageName(string filePath)
        {
            var n = Path.GetFileNameWithoutExtension(filePath ?? "").ToLowerInvariant();
            return n == "preview" || n == "thumb" || n == "thumbnail" || n == "icon" ||
                   n.EndsWith("_preview") || n.EndsWith("_thumb");
        }

        /// <summary>
        /// Copy the model's buffers and textures next to it, keeping relative
        /// layout so a .gltf's "textures/x.jpg" reference still resolves.
        /// </summary>
        static Dictionary<string, string> CopyModelTextures(
            List<string> onDisk, Manifest m, string folder, string modelExt)
        {
            _lastCopiedModelTextures.Clear();
            var byRole = new Dictionary<string, string>();
            var rawSource = new List<string>();
            foreach (var f in onDisk) if (IsImage(f)) rawSource.Add(f);
            foreach (var f in AllManifestFiles(m))
            {
                if (f != null && f.path != null && File.Exists(f.path) && IsImage(f.path))
                {
                    var dup = false;
                    foreach (var ex in rawSource)
                        if (string.Equals(Path.GetFileName(ex), Path.GetFileName(f.path), StringComparison.OrdinalIgnoreCase))
                        { dup = true; break; }
                    if (!dup) rawSource.Add(f.path);
                }
            }

            // Exclude thumbnail/preview icons when real texture maps are present.
            var nonPreview = new List<string>();
            foreach (var f in rawSource) if (!IsPreviewImageName(f)) nonPreview.Add(f);
            var source = nonPreview.Count > 0 ? nonPreview : rawSource;

            if (source.Count > MaxMapsPerAsset)
            {
                var keep = new List<string>();
                var seenRoles = new Dictionary<string, int>();
                foreach (var f in source)
                {
                    var r = RoleFor(Path.GetFileName(f).ToLowerInvariant());
                    int n;
                    seenRoles.TryGetValue(r, out n);
                    if (n >= 2) continue;
                    seenRoles[r] = n + 1;
                    keep.Add(f);
                    if (keep.Count >= MaxMapsPerAsset) break;
                }
                Stage("capped maps " + source.Count + " -> " + keep.Count);
                source = keep;
            }

            var baseDir = m.assetDir ?? "";

            // glTF companion buffer must sit beside the .gltf.
            foreach (var f in onDisk)
            {
                if (!f.EndsWith(".bin", StringComparison.OrdinalIgnoreCase)) continue;
                if (modelExt != ".gltf") continue;
                var rel = Relative(baseDir, f);
                CopyInto(f, folder + "/" + rel.Replace('\\', '/'));
            }

            foreach (var abs in source)
            {
                var rel = Relative(baseDir, abs).Replace('\\', '/');
                if (!rel.Contains("/") && modelExt != ".obj" && modelExt != ".gltf")
                    rel = "textures/" + rel;
                var target = folder + "/" + rel;
                CopyInto(abs, target);
                if (!_lastCopiedModelTextures.Contains(target))
                    _lastCopiedModelTextures.Add(target);

                var role = RoleFor(rel.ToLowerInvariant());
                if (!byRole.ContainsKey(role)) byRole[role] = target;
            }

            // If no explicit albedo keyword was found (e.g. texture is named
            // `<model_name>.png` or `<id>_2K.jpg`), promote the "other" image to
            // "albedo" so the material receives its colour map even when a normal
            // or roughness map is also present.
            if (!byRole.ContainsKey("albedo") && byRole.ContainsKey("other"))
            {
                byRole["albedo"] = byRole["other"];
            }

            if (_lastCopiedModelTextures.Count > 0)
            {
                ImportNewFiles();
                foreach (var texPath in _lastCopiedModelTextures)
                {
                    var r = RoleOfPath(texPath);
                    if (r == "other" && byRole.ContainsKey("albedo") && byRole["albedo"] == texPath)
                        r = "albedo";
                    ConfigureTexture(texPath, r);
                }
            }
            return byRole;
        }

        static string Relative(string baseDir, string file)
        {
            try
            {
                if (string.IsNullOrEmpty(baseDir)) return Path.GetFileName(file);
                var b = Path.GetFullPath(baseDir).TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
                var f = Path.GetFullPath(file);
                if (f.StartsWith(b, StringComparison.OrdinalIgnoreCase))
                    return f.Substring(b.Length).TrimStart(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
                return Path.GetFileName(file);
            }
            catch { return Path.GetFileName(file); }
        }

        /// <summary>
        /// Leave a breadcrumb next to the project config. If a send ever comes out
        /// wrong again, this file says exactly what the connector saw.
        /// </summary>
        /// <summary>
        /// Log the outcome of any import type, including what ended up in the
        /// destination folder. Without this, "no textures appeared" is guesswork:
        /// the log says whether the inputs existed, how many were copied, and
        /// what the destination folder now contains.
        /// </summary>
        /// <summary>
        /// Non-fatal things the user must know about this import — a mesh with no
        /// textures, say. Cleared per import; written to the log and surfaced.
        /// </summary>
        internal static readonly List<string> Notes = new List<string>();

        static void WriteGenericLog(Manifest m, string result)
        {
            try
            {
                var dir = Path.GetDirectoryName(ImportLogPath);
                Directory.CreateDirectory(dir);

                var sb = new System.Text.StringBuilder();
                sb.AppendLine("AssetDeck import log " + DateTime.Now.ToString("u"));
                sb.AppendLine("connector    : " + Bridge.Version());
                sb.AppendLine("asset        : " + m.name + " (" + m.type + ")");
                sb.AppendLine("assetDir     : " + m.assetDir);

                var onDisk = Discover(m.assetDir);
                sb.AppendLine("inputs on disk: " + onDisk.Count + " file(s)");
                foreach (var f in onDisk) sb.AppendLine("   " + Relative(m.assetDir ?? "", f));

                var images = 0;
                foreach (var f in onDisk) if (IsImage(f)) images++;
                sb.AppendLine("images on disk: " + images);

                sb.AppendLine("result       : " + result);
                foreach (var n in Notes) sb.AppendLine("note         : " + n);
                sb.AppendLine("material     : " + (LastBindSummary == null ? "(n/a)" : LastBindSummary));

                // Prove what is actually in the Unity folder afterwards.
                try
                {
                    var dest = Paths.FolderFor(m.type, m.id);
                    var absDest = Path.GetFullPath(dest);
                    var copied = new List<string>();
                    Collect(absDest, 2, copied);
                    sb.AppendLine("in " + dest + ": " + copied.Count + " file(s)");
                    foreach (var f in copied) sb.AppendLine("   " + Path.GetFileName(f));
                }
                catch (Exception e)
                {
                    sb.AppendLine("in project : (could not list: " + e.Message + ")");
                }

                File.WriteAllText(ImportLogPath, sb.ToString());
            }
            catch { }

        }

        /// <summary>Where the last-import log is written (project root, not Assets/).</summary>
        public static string ImportLogPath
        {
            get
            {
                var root = Path.GetFullPath(Path.Combine(Application.dataPath, ".."));
                return Path.Combine(Path.Combine(root, "AssetDeckConfig"), "last-import.log");
            }
        }

        static void WriteImportLog(Manifest m, List<string> onDisk, Dictionary<string, string> maps, Material mat, bool placed)
        {
            try
            {
                var dir = Path.GetDirectoryName(ImportLogPath);
                Directory.CreateDirectory(dir);
                var sb = new System.Text.StringBuilder();
                sb.AppendLine("AssetDeck import log " + DateTime.Now.ToString("u"));
                sb.AppendLine("asset        : " + m.name + " (" + m.type + ")");
                sb.AppendLine("assetDir     : " + m.assetDir);
                sb.AppendLine("files on disk: " + onDisk.Count);
                foreach (var f in onDisk) sb.AppendLine("   " + Relative(m.assetDir ?? "", f));
                sb.AppendLine("texture roles: " + maps.Count);
                foreach (var pair in maps) sb.AppendLine("   " + pair.Key + " → " + pair.Value);
                sb.AppendLine("material     : " + (mat != null ? mat.name : "(none)"));
                sb.AppendLine("binding      : " + LastBindSummary);
                sb.AppendLine("applied      : " + placed);
                File.WriteAllText(ImportLogPath, sb.ToString());
            }
            catch { }
        }

        static List<Manifest.FileRef> AllManifestFiles(Manifest m)
        {
            var outList = new List<Manifest.FileRef>();
            if (m == null) return outList;
            if (m.maps != null)
            {
                foreach (var pool in new[]
                {
                    m.maps.model, m.maps.other, m.maps.albedo, m.maps.normal_gl, m.maps.normal_dx,
                    m.maps.roughness, m.maps.metal, m.maps.ao, m.maps.displacement,
                    m.maps.opacity, m.maps.packed,
                })
                {
                    if (pool != null) outList.AddRange(pool);
                }
            }
            if (m.model != null) outList.Add(m.model);
            return outList;
        }

        /// <summary>
        /// Map a filename to a PBR role. Mirrors detectRole() in
        /// src/main/connectors.js so model textures are classified the same way
        /// as texture-set maps.
        /// </summary>
        static string RoleFor(string lowerName)
        {
            var b = Path.GetFileName(lowerName);

            // ambientCG unpacks into per-map folders (Color/, NormalGL/, Roughness/,
            // Metalness/, AmbientOcclusion/). When present, the folder is the least
            // ambiguous signal, so consult it first.
            var slashed = lowerName.Replace('\\', '/');
            var cut = slashed.LastIndexOf('/');
            if (cut > 0)
            {
                var segs = slashed.Substring(0, cut).Split('/');
                var folder = segs[segs.Length - 1];
                switch (folder)
                {
                    case "color":
                    case "diffuse":
                    case "albedo": return "albedo";
                    case "normalgl":
                    case "normal_gl": return "normal_gl";
                    case "normaldx":
                    case "normal_dx": return "normal_dx";
                    case "roughness": return "roughness";
                    case "metalness":
                    case "metal": return "metal";
                    case "ambientocclusion":
                    case "ao": return "ao";
                    case "displacement":
                    case "height": return "displacement";
                }
            }

            // Compare without separators: the two providers disagree on spelling
            // ("nor_gl" vs "NormalGL", "Metal" vs "Metalness"), and a missed match
            // means an unbindable map, or worse a DirectX normal read as OpenGL.
            var n = b.Replace("_", "").Replace("-", "").Replace(" ", "");

            if (n.Contains("norgl") || n.Contains("normalgl")) return "normal_gl";
            if (n.Contains("nordx") || n.Contains("normaldx") || n.Contains("normaldt")) return "normal_dx";

            // Poly Haven "diff"; ambientCG "Color". Both are base colour.
            if (n.Contains("diff") || n.Contains("albedo") || n.Contains("basecolor")) return "albedo";

            // Generic normal, after the explicit GL/DX cases above.
            if (n.Contains("normal") || n.Contains("nor")) return "normal_gl";

            // Grab3D names its paired maps like
            //   "<asset>_body_metallic-<asset>_body_roughness_metallic.jpg"
            //   "<asset>_body_metallic-<asset>_body_roughness_roughness.jpg"
            // so both halves contain BOTH words. Checking "rough" first made the
            // metallic map a roughness map and left metalness unbound. When both
            // words appear, the LAST one names the map.
            var lastRough = n.LastIndexOf("rough", StringComparison.Ordinal);
            var lastMetal = n.LastIndexOf("metal", StringComparison.Ordinal);
            if (lastRough >= 0 && lastMetal >= 0) return lastMetal > lastRough ? "metal" : "roughness";

            if (n.Contains("rough")) return "roughness";   // roughness, Rough
            if (n.Contains("metal")) return "metal";       // Metallic, Metalness
            if (n.Contains("arm")) return "packed";        // Poly Haven AO-Rough-Metal
            if (n.Contains("ambientocclusion") || n.Contains("occlusion") || n == "ao" || n.EndsWith("ao"))
                return "ao";
            if (n.Contains("disp") || n.Contains("height")) return "displacement";
            if (n.Contains("opacity") || n.Contains("alpha") || n.Contains("mask")) return "opacity";

            // "color" is checked late: it appears inside "Color", but also inside
            // nothing else we care about, and matching early would swallow names
            // like "Sofa_02_Color_Only_Roughness" in the wrong direction.
            if (n.Contains("color") || n.Contains("colour")) return "albedo";

            return "other";
        }

        static Material BuildModelMaterial(Manifest m, Dictionary<string, string> maps, string folder)
        {
            if (maps == null || maps.Count == 0) return null;
            var matPath = Paths.Unique(folder, "M_" + Paths.Sanitise(m.name), ".mat");
            return MaterialFor(m, maps, matPath);
        }

        /// <summary>Put our material on every slot of the placed instance.</summary>

        /// <summary>
        /// Import an LOD set and build a real LODGroup.
        ///
        /// Megascans ships High/Medium/Low as separate downloads. Importing them as
        /// three unrelated models is not what anyone wants: the point of having three
        /// is that one object swaps between them by distance. So each level is
        /// imported, given the textured material, and registered on a LODGroup in the
        /// order the app determined.
        /// </summary>
        /// <summary>
        /// IES photometric profiles.
        ///
        /// This is where Unity genuinely diverges from Blender and Unreal, and
        /// pretending otherwise would be dishonest: Unity has no IES light
        /// support in any pipeline. Unreal takes .ies directly on point/spot
        /// lights, Blender feeds it through an IES Texture node. Unity's lights
        /// take a *texture* cookie and use it as an alpha mask, which is not the
        /// same thing as a photometric web.
        ///
        /// So we do the honest version: import the .ies as a real asset, parse
        /// its header, and create a configured light whose intensity matches the
        /// profile's lumen output. The profile travels with the asset and is
        /// referenced from a marker component, so a project that has a
        /// photometric shader/cookie pipeline later can pick it up — but the
        /// result in Unity today is a correctly-aimed light, not a photometric
        /// one. ImportIesProfile says exactly that in its return message.
        /// </summary>
        static string ImportIesProfile(Manifest m, string folder)
        {
            var onDisk = Discover(m.assetDir);
            var ies = PickByExtension(onDisk, ".ies");
            if (ies == null)
            {
                throw new Exception("No .ies file in " + (m.assetDir ?? "?") +
                    " — the folder exists but holds no light profile.");
            }

            var dest = Paths.TargetOrUnique(ies, folder, Paths.Sanitise(m.name), ".ies");
            CopyInto(ies, dest);
            ImportNewFiles();
            var profile = AssetDatabase.LoadAssetAtPath<TextAsset>(dest);

            var head = IesHeader.Parse(ies);
            Stage("ies: " + head.Describe());

            // A real light, matching the profile's lumen output where we can.
            var go = new GameObject(Paths.Sanitise(m.name));
            var light = go.AddComponent<Light>();
            light.type = LightType.Point;
            light.shadows = LightShadows.Soft;
            if (head.Lumens > 0)
            {
                // Unity spot/point intensity is in candela (lumens/steradian).
                // A near-point source over a full sphere is 4*pi steradians.
                light.intensity = (float)(head.Lumens / (4.0 * Math.PI));
            }
            var marker = go.AddComponent<AssetDeckLightProfile>();
            marker.Profile = profile;
            marker.Lumens = head.Lumens;
            marker.Watts = head.Watts;
            marker.Manufacturer = head.Manufacturer;
            marker.Luminaire = head.Luminaire;
            marker.Lumcat = head.Lumcat;
            marker.Source = m.provider;

            var sceneName = Path.GetFileNameWithoutExtension(Paths.Sanitise(m.name));
            var scenePath = Paths.Unique(folder, sceneName + "_preview", ".unity");
            try
            {
                UnityEditor.SceneManagement.EditorSceneManager.NewScene(
                    UnityEditor.SceneManagement.NewSceneSetup.EmptyScene,
                    UnityEditor.SceneManagement.NewSceneMode.Additive);
                UnityEditor.SceneManagement.EditorSceneManager.MoveGameObjectToScene(
                    go, UnityEditor.SceneManagement.EditorSceneManager.GetActiveScene());
                UnityEditor.SceneManagement.EditorSceneManager.SaveScene(
                    UnityEditor.SceneManagement.EditorSceneManager.GetActiveScene(), scenePath);
            }
            finally
            {
                // Additive scenes accumulate; leaving one open per import turns a
                // batch of twenty IES profiles into twenty open scenes.
                var active = UnityEditor.SceneManagement.EditorSceneManager.GetActiveScene();
                if (active.isLoaded && active.path == scenePath)
                {
                    UnityEditor.SceneManagement.EditorSceneManager.CloseScene(active, true);
                }
            }
            ImportNewFiles();

            return "IES profile imported as " + dest +
                   " and a light was placed in " + scenePath + " at " +
                   head.Lumens.ToString("0") + " lm. " +
                   "Unity has no native IES light support (URP, HDRP and Built-in all lack it): " +
                   "the .ies asset and its parsed values travel with the asset, but the light itself " +
                   "is a plain point light. Unreal and Blender apply the profile natively.";
        }

        static string PickByExtension(List<string> files, string ext)
        {
            foreach (var f in files)
            {
                if (string.Equals(Path.GetExtension(f), ext, StringComparison.OrdinalIgnoreCase)) return f;
            }
            return null;
        }

        static string ImportLodSet(Manifest m, string folder)
        {
            var levels = m.lod ?? new List<Manifest.LodLevel>();
            if (levels.Count < 2) throw new Exception("An LOD set needs at least two levels.");

            levels.Sort((a, b) => a.index.CompareTo(b.index));

            var imported = new List<GameObject>();
            var levelNames = new List<string>();
            var maps = CopyModelTextures(Discover(m.assetDir), m, folder, ".fbx");

            // Build the shared material(s) once before importing the LOD meshes so
            // all levels share the exact same material asset.
            var bySet = BuildPerSetMaterials(m, maps, folder);
            var mat = BuildModelMaterial(m, maps, folder);

            foreach (var lvl in levels)
            {
                Stage("lod " + lvl.index + " " + lvl.level);
                if (lvl.path == null || !File.Exists(lvl.path))
                {
                    Stage("lod " + lvl.index + " missing on disk");
                    continue;
                }
                var ext = Path.GetExtension(lvl.path).ToLowerInvariant();
                var dest = Paths.TargetOrUnique(lvl.path, folder, Paths.Sanitise(m.name + "_LOD" + lvl.index), ext);
                CopyInto(lvl.path, dest);
                ImportNewFiles();

                var mi = AssetImporter.GetAtPath(dest) as ModelImporter;
                if (mi != null && (ext == ".fbx" || ext == ".obj"))
                {
                    Compat.ConfigureNormals(mi);
                    mi.SaveAndReimport();
                    ImportNewFiles();
                }

                if (mat != null || (bySet != null && bySet.Count > 0))
                    RemapModelMaterials(dest, bySet, mat);

                var go = AssetDatabase.LoadAssetAtPath<GameObject>(dest);
                if (go == null) continue;
                imported.Add(go);
                var label = string.IsNullOrEmpty(lvl.level) ? ("LOD" + lvl.index) : lvl.level;
                levelNames.Add(label + " (LOD" + imported.Count + ")");
            }

            if (imported.Count < 2)
                throw new Exception("Only " + imported.Count + " LOD level(s) could be imported — need at least two.");

            AssetDatabase.SaveAssets();

            // Build the LODGroup. All child GameObjects MUST remain active
            // (SetActive(true)) so Unity's LODGroup component can enable/cull
            // each level's Renderers as camera distance changes.
            var host = new GameObject(Paths.Sanitise(m.name) + "_LODGroup");
            Undo.RegisterCreatedObjectUndo(host, "AssetDeck LOD set");
            var group = host.AddComponent<LODGroup>();
            var lods = new LOD[imported.Count];

            for (var i = 0; i < imported.Count; i++)
            {
                float screenHeight;
                if (imported.Count == 2)
                    screenHeight = (i == 0) ? 0.35f : 0.02f;
                else if (imported.Count == 3)
                    screenHeight = (i == 0) ? 0.50f : (i == 1 ? 0.18f : 0.02f);
                else
                    screenHeight = (i == imported.Count - 1) ? 0.02f : (float)Math.Max(0.04, Math.Pow(0.5, i + 1));

                var instance = (GameObject)PrefabUtility.InstantiatePrefab(imported[i]);
                if (instance == null) instance = UnityEngine.Object.Instantiate(imported[i]);
                instance.name = "LOD" + i + "_" + (levels[i].level ?? ("level" + i));
                instance.transform.SetParent(host.transform, false);
                instance.transform.localPosition = Vector3.zero;
                instance.transform.localScale = Vector3.one;
                instance.SetActive(true);

                var applied = ApplyPerSlotMaterials(instance, bySet, mat);
                if (!applied && mat != null) ApplyMaterial(instance, mat);

                var renderers = instance.GetComponentsInChildren<Renderer>(true);
                lods[i] = new LOD(screenHeight, renderers);
            }
            group.SetLODs(lods);
            group.RecalculateBounds();

            NormalizeAndPlaceOnGround(host);

            // Save a ready-to-use Prefab asset in the destination folder so the
            // user can drag the complete LODGroup from the Project window at any time.
            try
            {
                var prefabPath = Paths.Unique(folder, Paths.Sanitise(m.name) + "_LODGroup", ".prefab");
                var saveMethod = typeof(PrefabUtility).GetMethod(
                    "SaveAsPrefabAsset",
                    new[] { typeof(GameObject), typeof(string) });
                if (saveMethod != null)
                {
                    saveMethod.Invoke(null, new object[] { host, prefabPath });
                }
            }
            catch { }

            Selection.activeGameObject = host;
            EditorGUIUtility.PingObject(host);

            return "Imported LOD set " + m.name + " → " + imported.Count + " level(s): " +
                   string.Join(", ", levelNames.ToArray());
        }

        /// <summary>
        /// Re-bind every model already imported under the Unity folder.
        ///
        /// Existing imports were made before materials were baked into the model
        /// asset, so they still carry Unity's auto-generated materials. This walks
        /// the folder, finds each M_* material, and remaps the matching model, so
        /// already-imported assets do not need to be downloaded again.
        /// </summary>
        public static string RebindImportedModels()
        {
            var fixedCount = 0;
            var skipped = 0;
            try
            {
                var root = Catalog.Root.Replace((char)92, (char)47).TrimEnd((char)47);
                if (!AssetDatabase.IsValidFolder(root))
                    return "No imported assets found under " + root + ".";

                var folders = AssetDatabase.GetSubFolders(root);
                var candidates = new List<string>(folders);
                candidates.Add(root);

                foreach (var folder in candidates)
                {
                    var guids = AssetDatabase.FindAssets("t:Material", new[] { folder });
                    foreach (var guid in guids)
                    {
                        var matPath = AssetDatabase.GUIDToAssetPath(guid);
                        var mat = AssetDatabase.LoadAssetAtPath<Material>(matPath);
                        if (mat == null) continue;

                        // A model lives beside its material, in the same asset folder.
                        var dir = Path.GetDirectoryName(matPath).Replace('\\', '/');
                        var found = false;
                        foreach (var ext in new[] { ".gltf", ".glb", ".fbx", ".obj", ".usdc", ".usd" })
                        {
                            foreach (var guid2 in AssetDatabase.FindAssets("t:Model", new[] { dir }))
                            {
                                var modelPath = AssetDatabase.GUIDToAssetPath(guid2);
                                if (!modelPath.ToLowerInvariant().EndsWith(ext)) continue;
                                if (RemapModelMaterials(modelPath, null, mat))
                                {
                                    fixedCount++;
                                    found = true;
                                    break;
                                }
                            }
                            if (found) break;
                        }
                        if (!found) skipped++;
                    }
                }
                AssetDatabase.SaveAssets();
            }
            catch (Exception e)
            {
                return "Re-bind failed: " + e.Message;
            }

            if (fixedCount == 0)
                return "Nothing to re-bind (" + skipped + " material(s) had no matching model beside them).";

            return "Re-bound " + fixedCount + " model(s) to their AssetDeck materials"
                   + (skipped > 0 ? " (" + skipped + " skipped)" : "") + ".";
        }

        static bool RemapModelMaterials(string modelPath, Material mat)
        {
            return RemapModelMaterials(modelPath, null, mat);
        }

        static bool RemapModelMaterials(
            string modelPath, Dictionary<string, Material> bySet, Material fallback)
        {
            if ((fallback == null && (bySet == null || bySet.Count == 0)) || string.IsNullOrEmpty(modelPath))
                return false;
            try
            {
                var importer = AssetImporter.GetAtPath(modelPath) as ModelImporter;
                if (importer == null) return false;

                var slots = new List<string>();
                var all = AssetDatabase.LoadAllAssetsAtPath(modelPath);
                if (all != null)
                {
                    foreach (var o in all)
                    {
                        var m = o as Material;
                        if (m != null && !slots.Contains(m.name)) slots.Add(m.name);
                    }
                }
                if (slots.Count == 0)
                {
                    return false;
                }

                var addRemap = typeof(ModelImporter).GetMethod("AddRemap");
                if (addRemap == null) return false;

                var idType = typeof(ModelImporter).GetNestedType("SourceAssetIdentifier")
                             ?? typeof(AssetImporter).GetNestedType("SourceAssetIdentifier");
                if (idType == null) return false;

                var ctor = idType.GetConstructor(new[] { typeof(Type), typeof(string) });
                if (ctor == null) return false;

                var changed = false;
                foreach (var slot in slots)
                {
                    var targetMat = MaterialForSlot(bySet, slot) ?? fallback;
                    if (targetMat == null) continue;
                    var identifier = ctor.Invoke(new object[] { typeof(Material), slot });
                    addRemap.Invoke(importer, new[] { identifier, (object)targetMat });
                    changed = true;
                }

                if (changed)
                {
                    importer.SaveAndReimport();
                    ImportNewFiles();
                }
                return changed;
            }
            catch (Exception e)
            {
                Debug.LogWarning("[AssetDeck] Could not remap model materials: " + e.Message);
                return false;
            }
        }

        static bool HasBoundTexture(Material m)
        {
            if (m == null) return false;
            foreach (var prop in new[] { "_BaseMap", "_MainTex", "_BaseColorMap", "_BumpMap", "_NormalMap" })
            {
                if (m.HasProperty(prop) && m.GetTexture(prop) != null) return true;
            }
            return false;
        }

        /// <summary>
        /// Give each material slot the material for its own texture set, falling
        /// back to <paramref name="fallback"/> when a slot is untextured.
        /// </summary>
        static bool ApplyPerSlotMaterials(
            GameObject instance, Dictionary<string, Material> bySet, Material fallback)
        {
            if (instance == null) return false;
            var any = false;
            try
            {
                var renderers = instance.GetComponentsInChildren<Renderer>(true);
                foreach (var r in renderers)
                {
                    if (r == null) continue;
                    var slots = r.sharedMaterials;
                    if (slots == null || slots.Length == 0)
                    {
                        var only = MaterialForSlot(bySet, r.name) ?? fallback;
                        if (only == null) continue;
                        r.sharedMaterials = new[] { only };
                        any = true;
                        continue;
                    }
                    var next = new Material[slots.Length];
                    for (var i = 0; i < slots.Length; i++)
                    {
                        var slotName = slots[i] != null ? slots[i].name : "";
                        var match = MaterialForSlot(bySet, slotName);
                        // A slot on a multi-set model with no matching texture set
                        // keeps its own material (e.g. chrome/glass); on a single-set
                        // model where the slot is Unity's untextured default, use fallback.
                        if (slots[i] != null && !HasBoundTexture(slots[i]) && fallback != null && (bySet == null || bySet.Count <= 1))
                        {
                            slots[i] = null;
                        }
                        next[i] = match ?? slots[i] ?? fallback;
                        if (next[i] != null) any = true;
                    }
                    r.sharedMaterials = next;
                }
            }
            catch (Exception e)
            {
                Debug.LogWarning("[AssetDeck] Could not apply per-slot materials: " + e.Message);
            }
            return any;
        }

        static bool ApplyMaterial(GameObject instance, Material mat)
        {
            if (instance == null || mat == null) return false;
            try
            {
                var renderers = instance.GetComponentsInChildren<Renderer>(true);
                if (renderers == null || renderers.Length == 0) return false;
                var assigned = 0;
                foreach (var r in renderers)
                {
                    if (r == null) continue;
                    var slots = r.sharedMaterials;

                    // With materialImportMode = None an imported mesh can come back
                    // with an EMPTY material array. The old loop then did nothing
                    // and still returned true, so the model kept Unity's default
                    // white material while every texture sat in the project unused
                    // — and the import log claimed success. Give it a slot instead.
                    if (slots == null || slots.Length == 0)
                    {
                        r.sharedMaterials = new[] { mat };
                        assigned++;
                        continue;
                    }
                    for (var i = 0; i < slots.Length; i++) slots[i] = mat;
                    r.sharedMaterials = slots;
                    assigned++;
                }
                // Honest answer: did the material actually reach a renderer?
                return assigned > 0;
            }
            catch (Exception e)
            {
                Debug.LogWarning("[AssetDeck] Material built but could not be applied: " + e.Message);
                return false;
            }
        }

        /* --------------------------------------------------------- textures */

        static string ImportTextureSet(Manifest m, string folder)
        {
            var maps = m.maps ?? new Manifest.Maps();
            var copied = new Dictionary<string, string>(); // role -> asset path

            // Colour vs data maps must be imported with different settings.
            // Getting sRGB wrong on a normal/roughness map is the single most
            // common reason a downloaded asset "looks broken" in Unity.
            // Copy EVERY map, not just the first one found.
            //
            // This loop used to `break` once any map had been copied, which meant
            // a texture set arrived with only its colour map: the albedo was hit
            // first and the normal/roughness/metal/AO were never even looked at.
            foreach (var role in new[] { "albedo", "normal_gl", "normal_dx", "roughness", "metal", "ao", "displacement", "opacity", "packed" })
            {
                var files = FilesFor(maps, role);
                var taken = 0;
                foreach (var src in files)
                {
                    if (taken >= 2) break; // one map per role, plus an alternate normal
                    var name = Paths.Sanitise(Path.GetFileNameWithoutExtension(src));
                    var dest = Paths.TargetOrUnique(src, folder, name, Path.GetExtension(src));
                    CopyInto(src, dest);
                    if (!copied.ContainsKey(role)) copied[role] = dest; // first wins for binding
                    taken++;
                }
            }

            // Belt and braces: the asset folder on disk may hold maps the manifest
            // did not classify (unpacked zips, odd naming). Copy anything on disk
            // that was not already brought in.
            foreach (var abs in Discover(m.assetDir))
            {
                if (!IsImage(abs)) continue;
                var already = false;
                foreach (var done in copied.Values)
                {
                    if (string.Equals(Path.GetFileName(done), Path.GetFileName(abs), StringComparison.OrdinalIgnoreCase))
                    {
                        already = true;
                        break;
                    }
                }
                if (already) continue;

                var role = RoleFor(Path.GetFileName(abs).ToLowerInvariant());
                var name = Paths.Sanitise(Path.GetFileNameWithoutExtension(abs));
                var dest = Paths.TargetOrUnique(abs, folder, name, Path.GetExtension(abs));
                CopyInto(abs, dest);
                if (!copied.ContainsKey(role)) copied[role] = dest;
            }

            // Every map was copied above; Unity must import them before the
            // TextureImporters exist to configure, and before they can be loaded.
            if (copied.Count == 0)
            {
                var fallbackModel = PickModel(Discover(m.assetDir), m);
                if (fallbackModel != null) return ImportModel(m, folder);
                throw new Exception("No texture maps found in " + (m.assetDir ?? "?") + ".");
            }
            Paths.EnsureFolder(folder);
            ImportNewFiles();
            foreach (var path in copied.Values) ConfigureTexture(path, RoleOfPath(path));

            var matPath = Paths.Unique(folder, "M_" + Paths.Sanitise(m.name), ".mat");
            var mat = MaterialFor(m, copied, matPath);
            Selection.activeObject = mat;
            return "Imported material " + m.name + " → " + matPath;
        }

        static void ConfigureTexture(string assetPath, string role)
        {
            var ti = AssetImporter.GetAtPath(assetPath) as TextureImporter;
            if (ti == null) return;

            ti.maxTextureSize = 8192;
            ti.mipmapEnabled = true;
            ti.wrapMode = TextureWrapMode.Repeat;

            switch (role)
            {
                case "albedo":
                    ti.textureType = TextureImporterType.Default;
                    Compat.SetLinear(ti, false); // colour map: sRGB
                    break;
                case "normal_gl":
                case "normal_dx":
                    ti.textureType = TextureImporterType.NormalMap;
                    Compat.SetLinear(ti, true);
                    // Poly Haven ships OpenGL normals; Unity expects the same
                    // handedness, so no green-channel flip. ambientCG matches.
                    ti.flipGreenChannel = false;
                    break;
                case "metal":
                case "roughness":
                case "ao":
                case "displacement":
                case "opacity":
                case "packed":
                    ti.textureType = TextureImporterType.Default;
                    Compat.SetLinear(ti, true); // linear data
                    break;
            }
            ti.SaveAndReimport();
        }

        /// <summary>
        /// The material a map belongs to, from its own file name.
        /// "1970s-coupe_tire_normal.jpg" -> "tire". Used to give a multi-material
        /// model one material per slot instead of one material for everything.
        /// </summary>
        static string SetFor(string path)
        {
            var b = Path.GetFileNameWithoutExtension(path).ToLowerInvariant();
            var n = b.Replace("_", " ").Replace("-", " ").Replace(".", " ");
            var words = n.Split(new[] { ' ' }, StringSplitOptions.RemoveEmptyEntries);
            // Drop trailing words that name a channel, resolution, or LOD rather than a part.
            var stop = new[]
            {
                "basecolor", "base", "color", "colour", "albedo", "diffuse", "diff",
                "normal", "nor", "norgl", "normalgl", "nordx", "normaldx", "roughness", "rough",
                "metallic", "metal", "metalness", "ao", "arm", "orm", "rma", "height", "disp",
                "displacement", "opacity", "alpha", "mask", "pbr", "jpeg", "jpg", "png",
                "tga", "tif", "tiff", "exr", "1k", "2k", "4k", "8k", "16k",
                "lod0", "lod1", "lod2", "lod3", "lod4", "high", "mid", "medium", "low",
                "preview", "thumb", "thumbnail", "bc", "col", "alb", "nrm", "rgh", "met", "occ",
            };
            var keep = new List<string>();
            foreach (var w in words)
            {
                var isChannel = false;
                foreach (var s in stop) if (w == s) { isChannel = true; break; }
                if (isChannel) break;
                keep.Add(w);
            }
            if (keep.Count <= 1) return "";        // only the asset name: one set
            // Skip the leading asset name and any trailing "x" marker.
            keep.RemoveAt(0);
            while (keep.Count > 0 && keep[keep.Count - 1] == "x") keep.RemoveAt(keep.Count - 1);
            return keep.Count == 0 ? "" : string.Join("_", keep.ToArray());
        }

        /// <summary>
        /// Drop the tokens every set shares — normally the asset name — so the set
        /// keys are the distinguishing part only. Without this "coupe_body" and
        /// "coupe_tire" both match the slot "1970s-coupe_tire_x" through the shared
        /// word "coupe", and tyres get the body material.
        /// </summary>
        static List<string> DistinguishingTokens(List<string> keys)
        {
            var common = new List<string>();
            if (keys == null || keys.Count < 2) return common;
            var first = keys[0].Split('_');
            foreach (var token in first)
            {
                if (token.Length == 0) continue;
                var inAll = true;
                for (var i = 1; i < keys.Count; i++)
                {
                    var present = false;
                    foreach (var other in keys[i].Split('_')) if (other == token) { present = true; break; }
                    if (!present) { inAll = false; break; }
                }
                if (inAll) common.Add(token);
            }
            return common;
        }

        /// <summary>Remove the shared tokens from a set key.</summary>
        static string WithoutTokens(string key, List<string> tokens)
        {
            if (string.IsNullOrEmpty(key) || tokens == null || tokens.Count == 0) return key;
            var keep = new List<string>();
            foreach (var part in key.Split('_'))
                if (part.Length > 0 && !tokens.Contains(part)) keep.Add(part);
            return string.Join("_", keep.ToArray());
        }

        /// <summary>
        /// Build one material per texture set and hand back the path for each.
        /// A model whose slot names contain a set name ("1970s-coupe_tire_x") gets
        /// that set's material; everything else gets the default set.
        /// </summary>
        static Dictionary<string, Material> BuildPerSetMaterials(
            Manifest m, Dictionary<string, string> maps, string folder)
        {
            var result = new Dictionary<string, Material>();
            if (maps == null || maps.Count == 0) return result;

            var sets = new Dictionary<string, Dictionary<string, string>>();
            var texList = _lastCopiedModelTextures.Count > 0
                ? new List<string>(_lastCopiedModelTextures)
                : new List<string>(maps.Values);

            foreach (var texPath in texList)
            {
                if (string.IsNullOrEmpty(texPath)) continue;
                var role = RoleOfPath(texPath);
                if (role == "other") continue;
                var set = SetFor(texPath);
                Dictionary<string, string> bucket;
                if (!sets.TryGetValue(set, out bucket))
                {
                    bucket = new Dictionary<string, string>();
                    sets[set] = bucket;
                }
                if (!bucket.ContainsKey(role)) bucket[role] = texPath;
            }

            // Only build per-set materials when there are 2+ genuine texture sets
            // that each have their own colour or normal map.
            var validSets = new Dictionary<string, Dictionary<string, string>>();
            foreach (var kv in sets)
            {
                if (kv.Value.ContainsKey("albedo") || kv.Value.ContainsKey("normal_gl") || kv.Value.ContainsKey("normal_dx"))
                {
                    validSets[kv.Key] = kv.Value;
                }
            }
            if (validSets.Count <= 1) return result;

            var shared = DistinguishingTokens(new List<string>(validSets.Keys));
            foreach (var set in validSets)
            {
                var key = WithoutTokens(set.Key, shared);
                var fileName = "M_" + Paths.Sanitise(m.name) + (key == "" ? "" : "_" + Paths.Sanitise(key));
                var path = Paths.Unique(folder, fileName, ".mat");
                var stored = result.ContainsKey(key) ? key + "_" + result.Count : key;
                result[stored] = MaterialFor(m, set.Value, path);
            }
            return result;
        }

        /// <summary>Pick the set whose name matches this material slot, if any.</summary>
        static Material MaterialForSlot(Dictionary<string, Material> bySet, string slotName)
        {
            if (bySet == null || bySet.Count == 0) return null;
            if (bySet.Count == 1) foreach (var only in bySet.Values) return only;

            var slot = (slotName ?? "").ToLowerInvariant();
            string best = null;
            foreach (var key in bySet.Keys)
            {
                if (key == "") continue;
                var parts = key.Split('_');
                var hit = false;
                foreach (var part in parts) if (part.Length > 2 && slot.Contains(part)) { hit = true; break; }
                if (hit && (best == null || key.Length > best.Length)) best = key;
            }
            if (best != null) return bySet[best];
            // A named slot that matches no set is NOT given the default material:
            // doing that painted every chrome part with the body texture. The
            // caller keeps whatever the slot already had instead.
            if (slot.Length > 0 && bySet.Count > 1) return null;
            Material def;
            return bySet.TryGetValue("", out def) ? def : null;
        }

        static Material MaterialFor(Manifest m, Dictionary<string, string> copied, string matPath)
        {
            var shader = PipelineDetect.FindLit();
            if (shader == null)
            {
                var fallback = Shader.Find("Standard");
                shader = fallback;
            }
            if (shader == null) throw new Exception("Could not find a lit shader — is a render pipeline installed?");

            var mat = AssetDatabase.LoadAssetAtPath<Material>(matPath);
            if (mat == null)
            {
                mat = new Material(shader);
                AssetDatabase.CreateAsset(mat, matPath);
            }
            else
            {
                mat.shader = shader;
            }

            var albedo = LoadRole(copied, "albedo");
            var normal = LoadRole(copied, "normal_gl") ?? LoadRole(copied, "normal_dx");
            var rough = LoadRole(copied, "roughness");
            var metal = LoadRole(copied, "metal");
            var ao = LoadRole(copied, "ao");
            var disp = LoadRole(copied, "displacement");
            var packed = LoadRole(copied, "packed");

            _foundCount = 0;
            _boundCount = 0;
            foreach (var probe in new[] { albedo, normal, rough, metal, ao, disp, packed })
                if (probe != null) _foundCount++;

            // A packed ARM/AO-Rough-Metal map only works in HDRP, whose _MaskMap
            // expects exactly that layout. Built-in and URP need separate maps, so
            // when those are missing we say so rather than binding nothing.
            var hasSeparateRoughMetal = rough != null || metal != null;
            var armOnly = packed != null && !hasSeparateRoughMetal;

            var pipeline = PipelineDetect.Current;
            if (pipeline == Pipeline.BuiltIn)
            {
                SetTex(mat, "_MainTex", albedo);
                SetTex(mat, "_BumpMap", normal);
                // Built-in Standard reads metal from _MetallicGlossMap's RGB and
                // smoothness from its alpha. A plain roughness map is *not* a
                // substitute, so only bind the real metallic map.
                SetTex(mat, "_MetallicGlossMap", metal);
                SetTex(mat, "_OcclusionMap", ao);
                SetTex(mat, "_ParallaxMap", disp);
                if (normal != null) mat.EnableKeyword("_NORMALMAP");
                if (metal != null)
                {
                    mat.EnableKeyword("_METALLICGLOSSMAP");
                    mat.SetFloat("_Metallic", 1f);
                }
                else
                {
                    mat.SetFloat("_Metallic", 0f);
                }
                // Without a gloss map, expose roughness as inverse smoothness.
                if (rough != null && metal == null) mat.SetFloat("_Glossiness", 1f - 0.5f);
                if (ao != null) mat.EnableKeyword("_OCCLUSIONMAP");
                if (albedo == null) mat.SetColor("_Color", Color.white);
            }
            else if (pipeline == Pipeline.URP)
            {
                SetTex(mat, "_BaseMap", albedo);
                SetTex(mat, "_BumpMap", normal);
                SetTex(mat, "_OcclusionMap", ao);
                SetTex(mat, "_ParallaxMap", disp);
                if (metal != null) SetTex(mat, "_MetallicGlossMap", metal);
                // URP's _SpecGlossMap is a specular (not roughness) map, so it is
                // deliberately left unbound; smoothness below covers the common case.
                if (normal != null) mat.EnableKeyword("_NORMALMAP");
                if (metal != null) mat.EnableKeyword("_METALLICSPECGLOSSMAP");
                if (ao != null) mat.EnableKeyword("_OCCLUSIONMAP");
            }
            else // HDRP
            {
                SetTex(mat, "_BaseColorMap", albedo);
                SetTex(mat, "_NormalMap", normal);
                SetTex(mat, "_MaskMap", packed ?? ao);
                SetTex(mat, "_HeightMap", disp);
                if (normal != null) mat.EnableKeyword("_NORMALMAP");
                if (disp != null) mat.EnableKeyword("_HEIGHTMAP");
                if (ao != null) mat.EnableKeyword("_MASKMAP");
                mat.SetFloat("_Smoothness", 0.5f);
            }

            // A standalone roughness map still tells us something: derive smoothness.
            if (rough != null && !armOnly)
            {
                if (pipeline == Pipeline.URP) mat.SetFloat("_Smoothness", 0.5f);
                if (pipeline == Pipeline.BuiltIn && metal != null) mat.SetFloat("_Glossiness", 0.5f);
            }

            if (armOnly && pipeline != Pipeline.HDRP)
            {
                Debug.LogWarning(
                    "[AssetDeck] " + m.name + " only ships a packed ARM map. Unity's " +
                    (pipeline == Pipeline.URP ? "URP" : "Built-in") +
                    " shader needs separate roughness/metallic maps, so roughness and " +
                    "metalness fall back to the shader defaults. Use the HDRP pipeline, " +
                    "or download the separate maps from Poly Haven."
                );
            }

            // A material with maps on disk but none bound is the failure mode this
            // whole round of fixes is about: say so loudly instead of shipping a
            // blank sphere.
            if (_foundCount > 0 && _boundCount == 0)
            {
                Debug.LogError(
                    "[AssetDeck] " + m.name + ": " + _foundCount +
                    " texture(s) were found but none could be bound to the shader. " +
                    "The material will look blank. Check for import errors on the textures."
                );
            }
            LastBindSummary = _foundCount == 0
                ? "no textures found"
                : _boundCount + "/" + _foundCount + " map(s) bound";

            EditorUtility.SetDirty(mat);
            return mat;
        }

        /// <summary>Recover a role from an asset path (used when re-configuring).</summary>
        static string RoleOfPath(string assetPath)
        {
            return RoleFor(Path.GetFileName(assetPath).ToLowerInvariant());
        }

        /// <summary>Load the texture imported for a map role, or null if absent.</summary>
        static Texture2D LoadRole(Dictionary<string, string> copied, string role)
        {
            string p;
            if (!copied.TryGetValue(role, out p) || string.IsNullOrEmpty(p)) return null;
            return AssetDatabase.LoadAssetAtPath<Texture2D>(p);
        }

        static void SetTex(Material mat, string prop, Texture2D tex)
        {
            if (tex == null) return;
            if (!mat.HasProperty(prop))
            {
                Debug.LogWarning("[AssetDeck] shader has no property " + prop + " — skipped");
                return;
            }
            mat.SetTexture(prop, tex);
            _boundCount++;
        }

        static bool TryGetCombinedBounds(GameObject root, out Bounds combined)
        {
            combined = new Bounds(Vector3.zero, Vector3.zero);
            if (root == null) return false;
            var renderers = root.GetComponentsInChildren<Renderer>(true);
            if (renderers == null || renderers.Length == 0) return false;
            var hasAny = false;
            foreach (var r in renderers)
            {
                if (r == null) continue;
                var b = r.bounds;
                if (b.size.sqrMagnitude < 1e-10f) continue;
                if (!hasAny)
                {
                    combined = b;
                    hasAny = true;
                }
                else
                {
                    combined.Encapsulate(b);
                }
            }
            return hasAny;
        }

        /// <summary>
        /// Normalize extreme unit-scale mismatches (e.g. models exported in raw
        /// millimeters or centimeters without FBX unit metadata, or double-scaled
        /// 0.01x microscopic models) and rest the model's bottom (`bounds.min.y`)
        /// cleanly on the y = 0 ground plane without overlapping existing objects.
        /// </summary>
        static void NormalizeAndPlaceOnGround(GameObject instance)
        {
            if (instance == null) return;
            try
            {
                Bounds bounds;
                if (!TryGetCombinedBounds(instance, out bounds)) return;

                var maxDim = Mathf.Max(bounds.size.x, Mathf.Max(bounds.size.y, bounds.size.z));
                if (maxDim > 0.0001f && maxDim < 0.025f)
                {
                    instance.transform.localScale = instance.transform.localScale * 100f;
                    TryGetCombinedBounds(instance, out bounds);
                }
                else if (maxDim > 2500f)
                {
                    instance.transform.localScale = instance.transform.localScale * 0.001f;
                    TryGetCombinedBounds(instance, out bounds);
                }
                else if (maxDim > 300f)
                {
                    instance.transform.localScale = instance.transform.localScale * 0.01f;
                    TryGetCombinedBounds(instance, out bounds);
                }

                // Ground the bottom of the mesh (`bounds.min.y`) at y = 0 and
                // center X/Z at a clear spot near the origin.
                var targetX = 0f;
                var targetZ = 0f;
                var activeScene = UnityEditor.SceneManagement.EditorSceneManager.GetActiveScene();
                if (activeScene.IsValid())
                {
                    var roots = activeScene.GetRootGameObjects();
                    for (var attempt = 0; attempt < 16; attempt++)
                    {
                        var collision = false;
                        foreach (var other in roots)
                        {
                            if (other == null || other == instance) continue;
                            var lowerName = other.name.ToLowerInvariant();
                            if (lowerName == "plane" || lowerName == "ground" || lowerName == "floor" || lowerName == "terrain")
                                continue;
                            if (other.GetComponent<Camera>() != null || other.GetComponent<Light>() != null)
                                continue;
                            Bounds ob;
                            if (!TryGetCombinedBounds(other, out ob)) continue;
                            if (ob.size.x > 150f || ob.size.z > 150f) continue; // ignore floor planes
                            var minSepX = bounds.extents.x + ob.extents.x + 0.5f;
                            var minSepZ = bounds.extents.z + ob.extents.z + 0.5f;
                            if (Mathf.Abs(targetX - ob.center.x) < minSepX && Mathf.Abs(targetZ - ob.center.z) < minSepZ)
                            {
                                targetX = ob.max.x + bounds.extents.x + 0.8f;
                                collision = true;
                                break;
                            }
                        }
                        if (!collision) break;
                    }
                }

                var pos = instance.transform.position;
                pos.x += (targetX - bounds.center.x);
                pos.z += (targetZ - bounds.center.z);
                pos.y -= bounds.min.y;
                instance.transform.position = pos;
            }
            catch { }
        }

        static GameObject PlaceInScene(GameObject prefabSource, string niceName)
        {
            try
            {
                var instance = (GameObject)PrefabUtility.InstantiatePrefab(prefabSource);
                if (instance == null)
                    instance = UnityEngine.Object.Instantiate(prefabSource);
                instance.name = niceName;
                NormalizeAndPlaceOnGround(instance);
                Undo.RegisterCreatedObjectUndo(instance, "AssetDeck Import " + niceName);
                Selection.activeGameObject = instance;
                EditorGUIUtility.PingObject(instance);
                return instance;
            }
            catch (Exception e)
            {
                Debug.LogWarning("[AssetDeck] Model imported but could not be placed in the scene: " + e.Message);
                return null;
            }
        }

        /* ------------------------------------------------------------ utils */

        /// <summary>
        /// Force Unity to import files that were just written to disk.
        ///
        /// This is not optional. Unity's AssetDatabase only knows about a file
        /// after a refresh; calling AssetImporter.GetAtPath / LoadAssetAtPath on
        /// a file that was copied moments ago returns null. Doing that is how an
        /// earlier version produced materials that existed but had no textures
        /// bound — every SetTex was handed null and skipped itself.
        /// </summary>
        static void ImportNewFiles()
        {
            AssetDatabase.Refresh();
        }

        static void CopyInto(string absSource, string assetDestPath)
        {
            var normDest = (assetDestPath ?? "").Replace('\\', '/');
            var slash = normDest.LastIndexOf('/');
            if (slash > 0 && normDest.StartsWith("Assets/", StringComparison.OrdinalIgnoreCase))
            {
                Paths.EnsureFolder(normDest.Substring(0, slash));
            }
            var absoluteSource = Paths.ToAbsolute(absSource);
            var absoluteDest = Paths.ToAbsolute(assetDestPath);
            if (string.Equals(absoluteSource, absoluteDest, StringComparison.OrdinalIgnoreCase))
                return;
            var dir = Path.GetDirectoryName(absoluteDest);
            if (!string.IsNullOrEmpty(dir)) Directory.CreateDirectory(dir);
            File.Copy(absSource, absoluteDest, true);
        }

        static string FirstExisting(List<Manifest.FileRef> list)
        {
            if (list == null) return null;
            foreach (var f in list)
                if (f != null && !string.IsNullOrEmpty(f.path) && File.Exists(f.path)) return f.path;
            return null;
        }

        static List<string> FilesFor(Manifest.Maps maps, string role)
        {
            List<Manifest.FileRef> list = null;
            switch (role)
            {
                case "albedo": list = maps.albedo; break;
                case "normal_gl": list = maps.normal_gl; break;
                case "normal_dx": list = maps.normal_dx; break;
                case "roughness": list = maps.roughness; break;
                case "metal": list = maps.metal; break;
                case "ao": list = maps.ao; break;
                case "displacement": list = maps.displacement; break;
                case "opacity": list = maps.opacity; break;
                case "packed": list = maps.packed; break;
            }
            var outList = new List<string>();
            if (list == null) return outList;
            foreach (var f in list)
                if (f != null && !string.IsNullOrEmpty(f.path) && File.Exists(f.path)) outList.Add(f.path);
            return outList;
        }

        static string FindWithExt(Manifest m, string ext)
        {
            // Models can show up in maps.model or in the catch-all "other" bucket
            // depending on how the provider named the file.
            var pools = new List<List<Manifest.FileRef>>();
            if (m.maps != null)
            {
                pools.Add(m.maps.model);
                pools.Add(m.maps.other);
            }
            if (m.model != null)
                pools.Add(new List<Manifest.FileRef> { m.model });

            foreach (var pool in pools)
            {
                if (pool == null) continue;
                foreach (var f in pool)
                {
                    if (f == null || string.IsNullOrEmpty(f.path)) continue;
                    if (f.path.EndsWith(ext, StringComparison.OrdinalIgnoreCase) && File.Exists(f.path))
                        return f.path;
                }
            }
            return null;
        }
    }

    /* ---------------------------------------------------------- manifest model */

    /// <summary>
    /// Mirrors the JSON the desktop app writes. Field names must match exactly —
    /// Unity's JsonUtility is case-sensitive and ignores unknown fields silently.
    /// </summary>
    [Serializable]
    public class Manifest
    {
        [Serializable]
        public class FileRef
        {
            public string path;
            public string rel;
        }

        [Serializable]
        public class Maps
        {
            public List<FileRef> albedo = new List<FileRef>();
            public List<FileRef> normal_gl = new List<FileRef>();
            public List<FileRef> normal_dx = new List<FileRef>();
            public List<FileRef> roughness = new List<FileRef>();
            public List<FileRef> metal = new List<FileRef>();
            public List<FileRef> ao = new List<FileRef>();
            public List<FileRef> displacement = new List<FileRef>();
            public List<FileRef> opacity = new List<FileRef>();
            public List<FileRef> hdri = new List<FileRef>();
            public List<FileRef> model = new List<FileRef>();
            public List<FileRef> packed = new List<FileRef>();
            public List<FileRef> ies = new List<FileRef>();
            public List<FileRef> other = new List<FileRef>();
        }

        public string schema;
        public string provider;
        public string id;
        public string name;
        public string type;
        public string resolution;
        public string format;
        public string assetDir;
        [Serializable]
        public class LodLevel
        {
            public int index;
            public string level;
            public string path;
            public string rel;
        }

        public Maps maps = new Maps();
        public FileRef model;
        // Present when the asset is an IES light profile (type == "lights").
        public FileRef light;
        // Present when the asset is an LOD set: one entry per level, index 0 first.
        public List<LodLevel> lod;
        public string createdAt;
    }
}
