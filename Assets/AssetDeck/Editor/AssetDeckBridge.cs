// AssetDeck — Unity editor bridge.
//
// Talks the same HTTP protocol as the Blender and Unreal connectors (see
// connectors/PROTOCOL.md), so the desktop app needs no Unity-specific code path.
//
// Two things make Unity different from Blender/Unreal and drive the design here:
//
//  1. Unity API calls are main-thread only. Network polling therefore happens on
//     a background thread and completed jobs are queued; EditorApplication.update
//     drains the queue on the main thread.
//
//  2. A blocking request on a slow/absent server would freeze the whole editor.
//     So "Run in Background" is ON by default (background thread polling) and the
//     timeout is kept short.

using System;
using System.Collections;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.IO;
using System.Net;
using System.Text;
using System.Threading;
using UnityEditor;
using UnityEngine;

namespace AssetDeck
{
    [Serializable]
    internal class BridgeConfig
    {
        public int port = 8737;
        public string token = "";
        public string libraryRoot = "";
        public string importRoot = "Assets/AssetDeck";
        public string folderStructure = "perAsset";
        public bool autoConnect = true;
        public bool debug = false;
    }

    [Serializable]
    internal class JobEnvelope
    {
        [Serializable]
        public class Job
        {
            public string type;
            public string requestId;
            public Manifest manifest;
        }

        public bool ok;
        public List<Job> jobs = new List<Job>();
    }

    internal static class Bridge
    {
        const string MenuRoot = "Tools/AssetDeck";
        const string AutoKey = "AssetDeck.AutoConnect";
        const string PortKey = "AssetDeck.Port";

        public static BridgeConfig Config = new BridgeConfig();

        static readonly ConcurrentQueue<JobEnvelope.Job> _pending = new ConcurrentQueue<JobEnvelope.Job>();
        static Thread _thread;
        static volatile bool _run;
        static bool _hooked;

        public static bool Connected { get; private set; }
        public static string LastStatus { get; private set; }
        public static string LastError { get; private set; }

        /// <summary>Where to look for assetdeck_config.json, in order.</summary>
        static IEnumerable<string> ConfigCandidates()
        {
            // Installed by the desktop app next to this script's folder.
            yield return Path.GetFullPath(Path.Combine(Application.dataPath, "..", "AssetDeckConfig", "assetdeck_config.json"));
            yield return Path.GetFullPath(Path.Combine(Application.dataPath, "AssetDeck", "assetdeck_config.json"));
            // Written by the app's "Install connector" button.
            var appData = Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData);
            yield return Path.Combine(appData, "AssetDeck", "unity_config.json");
        }

        public static bool LoadConfig()
        {
            foreach (var path in ConfigCandidates())
            {
                try
                {
                    if (!File.Exists(path)) continue;
                    var json = File.ReadAllText(path);
                    var cfg = JsonUtility.FromJson<BridgeConfig>(json);
                    if (cfg == null) continue;
                    Config = cfg;
                    if (!string.IsNullOrEmpty(cfg.importRoot)) Catalog.Root = cfg.importRoot;
                    if (!string.IsNullOrEmpty(cfg.folderStructure)) Catalog.FolderStructure = cfg.folderStructure;
                    if (cfg.port <= 0) cfg.port = 8737;
                    if (string.IsNullOrEmpty(cfg.token))
                    {
                        LastError = "Config found but it has no token — reinstall the connector from AssetDeck.";
                        return false;
                    }
                    return true;
                }
                catch (Exception e)
                {
                    LastError = "Could not read " + path + ": " + e.Message;
                }
            }
            LastError = "No assetdeck_config.json found. Use Tools → AssetDeck → Settings to paste your port and token.";
            return false;
        }

        static DateTime _lastQueueCheck = DateTime.MinValue;

        /// <summary>Directory where AssetDeck drops offline/direct transfer manifests.</summary>
        public static string QueueDir
        {
            get
            {
                var root = Path.GetFullPath(Path.Combine(Application.dataPath, ".."));
                return Path.Combine(Path.Combine(root, "AssetDeckConfig"), "queue");
            }
        }

        /// <summary>
        /// Process any manifests queued on disk in AssetDeckConfig/queue/*.json.
        /// Works even when AssetDeck is closed and requires no network connection.
        /// </summary>
        public static int DrainDiskQueue()
        {
            if (Importer.Busy) return 0;
            var dir = QueueDir;
            if (!Directory.Exists(dir)) return 0;

            string[] files;
            try
            {
                files = Directory.GetFiles(dir, "*.json");
            }
            catch
            {
                return 0;
            }
            if (files == null || files.Length == 0) return 0;
            Array.Sort(files, StringComparer.OrdinalIgnoreCase);

            var processed = 0;
            foreach (var file in files)
            {
                if (Importer.Busy) break;
                string json = null;
                try
                {
                    json = File.ReadAllText(file);
                    // Remove the queue file BEFORE calling Importer.Import because
                    // Import() calls AssetDatabase.Refresh(), which could re-enter.
                    File.Delete(file);
                }
                catch
                {
                    continue;
                }

                if (string.IsNullOrEmpty(json)) continue;
                try
                {
                    var m = JsonUtility.FromJson<Manifest>(json);
                    if (m == null) continue;
                    var msg = Importer.Import(m);
                    LastStatus = msg;
                    ShowToast(msg);
                    processed++;
                }
                catch (Exception e)
                {
                    var msg = "Queued import failed: " + e.Message;
                    LastStatus = msg;
                    Debug.LogError("[AssetDeck] " + msg);
                }
            }
            return processed;
        }

        /* ------------------------------------------------------------ lifecycle */

        static void EnsureHooked()
        {
            if (_hooked) return;
            EditorApplication.update += Pump;
            AssemblyReloadEvents.beforeAssemblyReload += Stop;
            EditorApplication.quitting += Stop;
            _hooked = true;
        }

        public static void Start()
        {
            EnsureHooked();
            LoadConfig();
            DrainDiskQueue();

            if (Config == null || string.IsNullOrEmpty(Config.token))
            {
                // Still keep Pump hooked so disk-queued transfers are processed
                // automatically even without a live HTTP token.
                return;
            }

            Stop();
            EnsureHooked();
            _run = true;
            ConnectorLog("Starting bridge on 127.0.0.1:" + Config.port);

            _thread = new Thread(Loop) { IsBackground = true, Name = "AssetDeckBridge" };
            _thread.Start();

            Hello();
        }

        public static void Stop()
        {
            _run = false;
            Connected = false;
        }

        /// <summary>Called on the main thread by EditorApplication.update.</summary>
        static void Pump()
        {
            if ((DateTime.UtcNow - _lastQueueCheck).TotalMilliseconds >= 1500)
            {
                _lastQueueCheck = DateTime.UtcNow;
                DrainDiskQueue();
            }

            JobEnvelope.Job job;
            while (_pending.TryDequeue(out job))
            {
                try
                {
                    if (job.type == "drain_queue")
                    {
                        var n = DrainDiskQueue();
                        if (!string.IsNullOrEmpty(job.requestId))
                            PostResult(job.requestId, true, "Processed " + n + " queued transfer(s)");
                        continue;
                    }
                    var msg = Importer.Import(job.manifest);
                    LastStatus = msg;
                    ConnectorLog(msg);
                    PostResult(job.requestId, true, msg);
                    ShowToast(msg);
                }
                catch (Exception e)
                {
                    var msg = "Import failed: " + e.Message;
                    LastStatus = msg;
                    Debug.LogError("[AssetDeck] " + msg);
                    PostResult(job.requestId, false, msg);
                    ShowToast("AssetDeck: " + msg);
                }
            }
        }

        static void ShowToast(string msg)
        {
            // A a minimal, dependency-free confirmation in the Scene view. Avoids
            // inventing a window the user has to dismiss.
            try
            {
                SceneView.RepaintAll();
                Debug.Log("[AssetDeck] " + msg);
            }
            catch { }
        }

        /* ------------------------------------------------------------- network */

        static void Loop()
        {
            var backoff = 0;
            while (_run)
            {
                try
                {
                    var ok = PollOnce();
                    if (ok)
                    {
                        backoff = 0;
                        if (!Connected)
                        {
                            Connected = true;
                            ConnectorLog("Connected");
                        }
                        if (!string.IsNullOrEmpty(Config.libraryRoot))
                            SendContext();
                    }
                    else
                    {
                        Connected = false;
                    }
                }
                catch (Exception e)
                {
                    Connected = false;
                    LastError = e.Message;
                    backoff = Math.Min(backoff + 1, 6);
                }

                // ~1.2 s when healthy, backing off to ~8 s when the app isn't
                // running, so Unity idles cheaply with AssetDeck closed.
                var wait = Connected ? 1200 : 1200 * Math.Max(1, backoff);
                var slept = 0;
                while (_run && slept < wait)
                {
                    Thread.Sleep(100);
                    slept += 100;
                }
            }
        }

        static string Url(string path, string extra = "")
        {
            var sep = path.Contains("?") ? "&" : "?";
            return "http://127.0.0.1:" + Config.port + path + sep + "token=" + Uri.EscapeDataString(Config.token) + extra;
        }

        static bool PollOnce()
        {
            var req = (HttpWebRequest)WebRequest.Create(Url("/jobs", "&app=unity"));
            req.Method = "GET";
            req.Timeout = 3000;
            req.ReadWriteTimeout = 3000;
            req.Proxy = null; // never route 127.0.0.1 through a system proxy
            req.KeepAlive = false;

            using (var resp = (HttpWebResponse)req.GetResponse())
            using (var sr = new StreamReader(resp.GetResponseStream()))
            {
                var body = sr.ReadToEnd();
                if (string.IsNullOrEmpty(body)) return true;
                var env = JsonUtility.FromJson<JobEnvelope>(body);
                if (env != null && env.jobs != null)
                {
                    foreach (var j in env.jobs)
                        if (j != null && ((j.type == "import" && j.manifest != null) || j.type == "drain_queue"))
                            _pending.Enqueue(j);
                }
            }
            return true;
        }

        static void Hello()
        {
            var body = "{\"app\":\"unity\",\"version\":\"" + Version() + "\",\"project\":\"" + Escape(ProjectName()) + "\"}";
            Post("/hello", body);
        }

        static void SendContext()
        {
            var scene = UnityEngine.SceneManagement.SceneManager.GetActiveScene().name;
            var body = "{\"app\":\"unity\",\"scene\":\"" + Escape(scene) + "\",\"project\":\"" + Escape(ProjectName()) + "\"}";
            Post("/context", body);
        }

        static void PostResult(string requestId, bool ok, string message)
        {
            var body = "{\"app\":\"unity\",\"requestId\":\"" + Escape(requestId) + "\",\"ok\":" + (ok ? "true" : "false") +
                       ",\"message\":\"" + Escape(message) + "\"}";
            Post("/result", body);
        }

        static void Post(string path, string json)
        {
            // Fire-and-forget on a pool thread: the main thread must never block
            // on HTTP, and a failure here is not worth interrupting the user.
            ThreadPool.QueueUserWorkItem(_ =>
            {
                try
                {
                    var req = (HttpWebRequest)WebRequest.Create(Url(path));
                    req.Method = "POST";
                    req.ContentType = "application/json";
                    req.Timeout = 4000;
                    req.ReadWriteTimeout = 4000;
                    req.Proxy = null;
                    req.KeepAlive = false;
                    var bytes = Encoding.UTF8.GetBytes(json);
                    req.ContentLength = bytes.Length;
                    using (var s = req.GetRequestStream()) { s.Write(bytes, 0, bytes.Length); }
                    using (var r = (HttpWebResponse)req.GetResponse()) { using (var sr = new StreamReader(r.GetResponseStream())) sr.ReadToEnd(); }
                }
                catch { }
            });
        }

        /* --------------------------------------------------------------- misc */

        public static string Version()
        {
            return "0.4.3";
        }

        public static string ProjectName()
        {
            try
            {
                var p = Application.dataPath.Replace('\\', '/').TrimEnd('/');
                return Path.GetFileName(Path.GetDirectoryName(p)) ?? "UnityProject";
            }
            catch { return "UnityProject"; }
        }

        static string Escape(string s)
        {
            if (s == null) return "";
            return s.Replace("\\", "\\\\").Replace("\"", "\\\"").Replace("\n", " ").Replace("\r", "");
        }

        static void ConnectorLog(string msg)
        {
            if (Config != null && Config.debug) Debug.Log("[AssetDeck] " + msg);
        }

        /* ------------------------------------------------------------ auto-run */

        [InitializeOnLoadMethod]
        static void AutoStart()
        {
            // Never auto-start in batch mode (CI builds) — no server, no point.
            if (Application.isBatchMode) return;
            // A one-frame delay lets the AssetDatabase settle after a domain reload.
            EditorApplication.delayCall += () =>
            {
                EnsureHooked();
                DrainDiskQueue();
                if (!EditorPrefs.GetBool(AutoKey, true)) return;
                if (!_run) Start();
            };
        }

        [MenuItem(MenuRoot + "/Process queued transfers", false, 3)]
        static void MenuProcessQueue()
        {
            var n = DrainDiskQueue();
            LastStatus = n > 0 ? "Processed " + n + " queued transfer(s)" : "No queued transfers pending";
            Debug.Log("[AssetDeck] " + LastStatus);
        }

        [MenuItem(MenuRoot + "/Connect", false, 1)]
        static void MenuConnect()
        {
            EditorPrefs.SetBool(AutoKey, true);
            Start();
            LastStatus = _run ? "Bridge started on port " + Config.port : "Could not start: " + LastError;
        }

        [MenuItem(MenuRoot + "/Disconnect", false, 2)]
        static void MenuDisconnect()
        {
            Stop();
            LastStatus = "Bridge stopped";
        }

        [MenuItem(MenuRoot + "/Import manifest file…", false, 20)]
        static void ImportManifestFile()
        {
            var path = EditorUtility.OpenFilePanel("Choose an AssetDeck manifest.json", "", "json");
            if (string.IsNullOrEmpty(path)) return;
            try
            {
                var json = File.ReadAllText(path);
                var m = JsonUtility.FromJson<Manifest>(json);
                var msg = Importer.Import(m);
                LastStatus = msg;
                Debug.Log("[AssetDeck] " + msg);
            }
            catch (Exception e)
            {
                EditorUtility.DisplayDialog("AssetDeck", "Import failed:\n" + e.Message, "OK");
            }
        }

        [MenuItem(MenuRoot + "/Open import log", false, 22)]
        static void OpenImportLog()
        {
            var log = Importer.ImportLogPath;
            if (!File.Exists(log))
            {
                EditorUtility.DisplayDialog(
                    "AssetDeck",
                    "No import has run in this project yet.\n\nThe log is written to:\n" + log,
                    "OK");
                return;
            }
            EditorUtility.RevealInFinder(log);
        }

        [MenuItem(MenuRoot + "/Copy import log to clipboard", false, 23)]
        static void CopyImportLog()
        {
            var log = Importer.ImportLogPath;
            if (!File.Exists(log))
            {
                EditorUtility.DisplayDialog("AssetDeck", "No import has run yet.\n\n" + log, "OK");
                return;
            }
            EditorGUIUtility.systemCopyBuffer = File.ReadAllText(log);
            EditorUtility.DisplayDialog(
                "AssetDeck", "Import log copied to the clipboard — paste it wherever you need it.", "OK");
        }

        [MenuItem(MenuRoot + "/Diagnose connector", false, 25)]
        static void Diagnose()
        {
            // "Connected" only proves this file is compiled and heartbeatting. If a
            // newer script fails to compile, Unity keeps running THIS assembly and
            // every import is silently ignored. Printing the compiled assembly's
            // own build stamp makes it obvious which code is actually running.
            var sb = new System.Text.StringBuilder();
            sb.AppendLine("AssetDeck connector " + Bridge.Version());
            sb.AppendLine("Unity " + Application.unityVersion + "  (" + Application.platform.ToString() + ")");

            var asm = typeof(Bridge).Assembly;
            try
            {
                var loc = asm.Location;
                sb.AppendLine("compiled assembly: " + loc);
                if (!string.IsNullOrEmpty(loc) && File.Exists(loc))
                    sb.AppendLine("assembly written:  " + File.GetLastWriteTime(loc).ToString("u"));
            }
            catch (Exception e)
            {
                sb.AppendLine("compiled assembly: (unavailable: " + e.Message + ")");
            }

            var dir = "Assets/AssetDeck/Editor";
            var newest = System.DateTime.MinValue;
            var newestName = "";
            try
            {
                foreach (var guid in AssetDatabase.FindAssets("t:MonoScript", new[] { dir }))
                {
                    var p = AssetDatabase.GUIDToAssetPath(guid);
                    var t = File.GetLastWriteTime(p);
                    if (t > newest) { newest = t; newestName = Path.GetFileName(p); }
                }
                sb.AppendLine("newest script:     " + newest.ToString("u") + "  (" + newestName + ")");
            }
            catch { }

            var pipeline = PipelineDetect.Current;
            sb.AppendLine("render pipeline:   " + pipeline);
            sb.AppendLine("import folder:     " + Catalog.Root);

            var root = Catalog.Root.Replace((char)92, (char)47).TrimEnd((char)47);
            if (AssetDatabase.IsValidFolder(root))
            {
                var folders = AssetDatabase.GetSubFolders(root);
                sb.AppendLine("imported assets:   " + folders.Length);
            }
            else
            {
                sb.AppendLine("imported assets:   folder does not exist yet");
            }

            Debug.Log("[AssetDeck] diagnose\n" + sb.ToString());
            EditorUtility.DisplayDialog("AssetDeck connector", sb.ToString(), "OK");
        }

        [MenuItem(MenuRoot + "/Re-bind materials on imported models", false, 24)]
        static void RebindMaterials()
        {
            var result = Importer.RebindImportedModels();
            EditorUtility.DisplayDialog("AssetDeck", result, "OK");
        }

        [MenuItem(MenuRoot + "/Open asset folder", false, 21)]
        static void OpenAssetFolder()
        {
            var folder = Paths.EnsureFolder(Catalog.Root);
            var obj = AssetDatabase.LoadAssetAtPath<UnityEngine.Object>(folder);
            if (obj != null) EditorGUIUtility.PingObject(obj);
        }
    }
}
