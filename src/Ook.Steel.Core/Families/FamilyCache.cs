using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using Autodesk.Revit.ApplicationServices;
using Autodesk.Revit.DB;

namespace Ook.Steel.Core.Families
{
    /// <summary>
    /// The files inside the plugin are saved in Revit 2022 (an older Revit cannot open newer ones), so a newer Revit upgrades them, with its own
    /// "upgrade" window, every time one is loaded or opened: for each new project and for each new weld size (Pavel 2026-12-23: families must be
    /// updated once and that is it). Here all of them are upgraded together, once per Revit version, and kept in
    /// %AppData%\Ook\SteelConnections\families\&lt;year&gt;. A file that a new version of the plugin does not change is not upgraded again.
    /// Files that are already upgraded can lie in the plugin itself, dlls\&lt;year&gt;\families (command FamilyCacheShip): then nothing is upgraded at all.
    /// For the other versions it is done when the plugin is loaded, at once after its installation, not in the middle of the first connection (Pavel 2026-12-25).
    /// </summary>
    public static class FamilyCache
    {
        static readonly string[] Files = { "Plate.rfa", "Bolts.rfa", "WeldBase.rfa", "Cutter.rfa", "BreakLine.rfa", "AngleEqual.rfa", "AngleUnequal.rfa", "Schedules.rvt" };

        static string Folder => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "Ook", "SteelConnections", "families",
            "20" + typeof(Document).Assembly.GetName().Version.Major);

        static string Shipped => Path.Combine(Path.GetDirectoryName(Log.PathName), "families");

        /// <summary>Families that the plugin builds itself and that are always the same: with Revit 2027 they come ready, so that nobody's Revit has to build and
        /// save them (Pavel 2027-01-01; a fault of Autodesk, see FamilyService.Direct). Butt welds, ring welds and the rest depend on the members.
        /// After a change of a builder its folder gets a new number (v3, anchor1, round1); then run FamilyCacheShip.</summary>
        static IEnumerable<(string path, Action<Application> build)> Built()
        {
            yield return (WeldFamily.CachePath, a => WeldFamily.Build(a, WeldFamily.CachePath));
            yield return (CutterFamily.SizedPath, a => CutterFamily.MakeSized(a));
            var round = RoundPlateFamily.PathOf(RoundPlateFamily.Prefix); yield return (round, a => RoundPlateFamily.Build(a, round, 0));
            foreach (bool drilled in new[] { false, true })
                foreach (int d in drilled ? new[] { 12, 16, 20, 24 } : new[] { 16, 20, 24, 30, 36, 42 }) { var p = AnchorFamily.PathOf(d, drilled); yield return (p, a => AnchorFamily.Build(a, p, d, drilled)); }
            foreach (int scale in new[] { 5, 10, 15, 20, 50, 100 }) foreach (bool site in new[] { false, true }) yield return (WeldLineFamily.CachePath(WeldLineFamily.Name(scale, site)), a => WeldLineFamily.Make(a, scale, site));
        }

        /// <summary>The folder of the built families of this Revit version, ...\v3\2027, and the same families in the plugin, families\v3.</summary>
        static string BuiltFolder => Path.GetDirectoryName(WeldFamily.CachePath);
        static string BuiltShipped => Path.Combine(Shipped, Path.GetFileName(Path.GetDirectoryName(BuiltFolder)));

        static bool _copied;
        /// <summary>Puts the ready families of the plugin where the builders look for theirs. What is there already stays.</summary>
        static void CopyBuilt()
        {
            if (_copied) return; _copied = true; int n = 0;
            try
            {
                if (!Directory.Exists(BuiltShipped)) return;
                foreach (var from in Directory.GetFiles(BuiltShipped, "*.rfa", SearchOption.AllDirectories))
                {
                    var to = Path.Combine(BuiltFolder, from.Substring(BuiltShipped.Length + 1)); if (File.Exists(to)) continue;
                    Directory.CreateDirectory(Path.GetDirectoryName(to)); File.Copy(from, to + ".part", true); File.Move(to + ".part", to); n++;   // never half a family under the final name
                }
            }
            catch (Exception ex) { Log.Write("Ready families: " + ex); }
            if (n > 0) Log.Write($"Ready families: {n} copied to {BuiltFolder}");
        }

        /// <summary>Developer command "ReadyTest": forgets one ready family of every folder, as on a new computer, and looks whether all come back whole.</summary>
        public static Autodesk.Revit.UI.Result ReadyTest(Autodesk.Revit.UI.UIApplication ui)
        {
            foreach (var p in new[] { WeldLineFamily.CachePath(WeldLineFamily.Name(50, true)), AnchorFamily.PathOf(24, true), RoundPlateFamily.PathOf(RoundPlateFamily.Prefix) }) File.Delete(p);
            _copied = false; CopyBuilt(); int bad = 0, n = 0;
            foreach (var (path, _) in Built())
            {
                n++; if (!File.Exists(path)) { bad++; Log.Write("BAD ready family missing: " + path); continue; }
                using (var i = BasicFileInfo.Extract(path)) if (!i.IsSavedInCurrentVersion) { bad++; Log.Write("BAD ready family of another version: " + path); }
            }
            Log.Write($"READYTEST done: {n - bad} good, {bad} bad"); return Autodesk.Revit.UI.Result.Succeeded;
        }

        /// <summary>Is there still something to upgrade in this Revit?</summary>
        public static bool Missing() => !_done && Files.Any(f => Find(f) == null && Tries(f) < 2);

        /// <summary>Developer command "FamilyCacheShip": puts the upgraded files of this Revit version beside the DLL; from there they go into the
        /// repository, extension/OokSteel.extension/dlls/&lt;year&gt;/families, and to the users.</summary>
        public static Autodesk.Revit.UI.Result Ship(Autodesk.Revit.UI.UIApplication ui)
        {
            Directory.CreateDirectory(Shipped); int n = 0;
            foreach (var old in Directory.GetFiles(Shipped, "*", SearchOption.AllDirectories)) File.Delete(old);
            int b = 0, made = 0;
            foreach (var (path, build) in Built())
            {
                if (!File.Exists(path)) { build(ui.Application); made++; }
                if (!File.Exists(path)) { Log.Write("BAD family not built: " + path); continue; }
                var to = Path.Combine(BuiltShipped, path.Substring(BuiltFolder.Length + 1)); Directory.CreateDirectory(Path.GetDirectoryName(to)); File.Copy(path, to, true); b++;
            }
            Log.Write($"Ready families: {b} put into {BuiltShipped}, {made} of them built now");
            foreach (var f in Files) { var p = PathOf(f); if (File.Exists(p)) { File.Copy(p, Path.Combine(Shipped, Path.GetFileName(p)), true); n++; } }
            Log.Write($"Family cache: {n} of {Files.Length} files put into {Shipped}"); return Autodesk.Revit.UI.Result.Succeeded;
        }

        /// <summary>Developer command "FamilyCacheIdle": forgets the copies of this Revit version, so the next idle moment makes them as after an installation.</summary>
        internal static void Forget() { foreach (var f in Files) File.Delete(PathOf(f)); _done = false; }

        static readonly Dictionary<string, string> _paths = new Dictionary<string, string>();
        /// <summary>Upgraded copy of a file inside the plugin; the name holds a check sum, so a changed file gets a copy of its own.</summary>
        static string PathOf(string res)
        {
            if (_paths.TryGetValue(res, out var p)) return p;
            using (var s = typeof(FamilyCache).Assembly.GetManifestResourceStream("Ook.Steel.Core." + res))
            using (var h = SHA256.Create())
            {
                if (s == null) throw new OokException("Embedded family not found: " + res);
                var sum = string.Concat(h.ComputeHash(s).Take(5).Select(b => b.ToString("x2")));
                return _paths[res] = Path.Combine(Folder, Path.GetFileNameWithoutExtension(res) + "-" + sum + Path.GetExtension(res));
            }
        }

        /// <summary>The upgraded copy when there is one, else null: then the file inside the plugin is used and Revit upgrades it.</summary>
        internal static string Find(string res)
        {
            if (!Files.Contains(res)) return null;
            var p = PathOf(res); if (File.Exists(p)) return p;
            p = Path.Combine(Shipped, Path.GetFileName(p)); return File.Exists(p) ? p : null;
        }

        /// <summary>Notes that a file is being upgraded; the note is removed afterwards. Revit itself has closed once during these upgrades (2027.2, a fault in
        /// its usage reporting, AdpSDKCore.dll, on a thread of its own), so a file that Revit has not survived twice is left alone: it is then
        /// upgraded by Revit on loading, as before.</summary>
        static int Tries(string res) => File.Exists(PathOf(res) + ".try") ? File.ReadAllText(PathOf(res) + ".try").Length : 0;

        static bool _done;
        /// <summary>Upgrades what is missing. OUTSIDE a transaction, before the first command of a Revit session. A failure is only logged.</summary>
        public static void Prepare(Application app)
        {
            CopyBuilt();
            if (_done) return;
            _done = true; // one try per session: a failure must not slow down every click
            List<string> todo;
            try { todo = Files.Where(f => Find(f) == null && Tries(f) < 2).ToList(); if (todo.Count == 0) return; }
            catch (Exception ex) { Log.Write("Family cache: " + ex.Message); return; }
            var time = System.Diagnostics.Stopwatch.StartNew(); UI.ProgressWindow win = null; int n = 0;
            var tmp = Path.Combine(Path.GetTempPath(), "OokSteel", "upgrade-" + System.Diagnostics.Process.GetCurrentProcess().Id);
            try
            {
                Directory.CreateDirectory(tmp); Directory.CreateDirectory(Folder);
                foreach (var res in todo)
                    try
                    {
                        var src = Path.Combine(tmp, res); FamilyService.CopyResource(res, src);
                        bool current; using (var info = BasicFileInfo.Extract(src)) current = info.IsSavedInCurrentVersion;
                        var ready = src;
                        if (!current)
                        {
                            if (win == null) win = new UI.ProgressWindow(todo.Count, "Preparing the families for this Revit version, once", false);
                            win.Report(n, Path.GetFileNameWithoutExtension(res));
                            File.AppendAllText(PathOf(res) + ".try", "x");
                            ready = Path.Combine(tmp, "new-" + res); var d = app.OpenDocumentFile(src);
                            try { d.SaveAs(ready, new SaveAsOptions { OverwriteExistingFile = true, MaximumBackups = 1 }); } finally { d.Close(false); }
                        }
                        var part = PathOf(res) + ".part"; File.Copy(ready, part, true); // a power cut never leaves half a family under the final name
                        if (Find(res) == null) File.Move(part, PathOf(res)); else File.Delete(part);
                        File.Delete(PathOf(res) + ".try"); n++;
                    }
                    catch (Exception ex) { Log.Write("Family cache, " + res + ": " + ex); }
                // copies of older versions of the plugin
                var keep = new HashSet<string>(Files.SelectMany(f => new[] { PathOf(f), PathOf(f) + ".try" }), StringComparer.OrdinalIgnoreCase);
                foreach (var old in Directory.GetFiles(Folder).Where(f => !keep.Contains(f) && File.GetLastWriteTimeUtc(f) < DateTime.UtcNow.AddDays(-2))) File.Delete(old);
            }
            catch (Exception ex) { Log.Write("Family cache: " + ex); }
            finally
            {
                win?.Dispose();
                try { Directory.Delete(tmp, true); } catch (Exception ex) { Log.Write("Family cache, temporary files: " + ex.Message); }
            }
            Log.Write($"Family cache: {n} of {todo.Count} file(s) prepared for Revit {app.VersionNumber}, {time.ElapsedMilliseconds} ms");
        }

        /// <summary>Developer command "FamilyCacheTest": makes the cache anew and logs the Revit version of every copy and the time to open the
        /// base of the welds from the plugin and from the cache.</summary>
        public static Autodesk.Revit.UI.Result Test(Autodesk.Revit.UI.UIApplication ui)
        {
            var app = ui.Application; long Open(string path) { var t = System.Diagnostics.Stopwatch.StartNew(); var d = app.OpenDocumentFile(path); d.Close(false); return t.ElapsedMilliseconds; }
            foreach (var f in Files) { var p = PathOf(f); if (File.Exists(p)) File.Delete(p); }
            _done = false; Prepare(app); _done = false; Prepare(app); // the second call has nothing to do
            foreach (var res in Files)
            {
                var raw = Path.Combine(Path.GetTempPath(), "OokSteel", "test-" + res); FamilyService.CopyResource(res, raw); var made = Find(res);
                using (var a = BasicFileInfo.Extract(raw))
                    if (made == null) Log.Write($"CACHE FAIL {res}: no copy");
                    else using (var b = BasicFileInfo.Extract(made)) Log.Write($"CACHE {(b.IsSavedInCurrentVersion ? "PASS" : "FAIL")} {res}: {a.Format} -> {b.Format}, opened in {Open(raw)} ms before, {Open(made)} ms now");
                File.Delete(raw);
            }
            return Autodesk.Revit.UI.Result.Succeeded;
        }
    }
}
