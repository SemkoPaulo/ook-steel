using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Autodesk.Revit.DB;

namespace Ook.Steel.Core.Families
{
    /// <summary>Finds or loads the plate, bolt and weld families and their types.</summary>
    public static class FamilyService
    {
        public const string PlateFamily = "Plate (EN 10029)";
        /// <summary>All plate families the plugin knows: its own, the one of builds before v105 (Russian parameter names, nodes already built keep it),
        /// Pavel's own family.</summary>
        public static readonly string[] PlateNames = { PlateFamily, "Лист прокатный (EN 10029)", "Лист прокатный (ДСТУ 8540-2015)", "Plate" };
        /// <summary>Standard written to the plate types when the plugin loads its own plate family (Pavel 2026-12-22: European standards by default).
        /// New nodes always take this family, also when the project has another plate family (Pavel 2026-12-24); types already there keep the
        /// standard the user has typed.</summary>
        public const string PlateStandard = "EN 10029";
        /// <summary>The bolt family placed by the plugin: Pavel's "398" (2026-12-22) with sizes and names by EN ISO, see docs/DECISIONS.md.</summary>
        public const string BoltFamily = "Bolt EN ISO 4014";
        /// <summary>The same family with Russian parameter names, in nodes of v96–v104 and v105–v113.</summary>
        const string BoltFamilyOld = "Bolts (EN ISO 4014)", BoltFamily113 = "Bolt (EN ISO 4014)";
        /// <summary>Bolt families with a void for the hole.</summary>
        public static readonly string[] HoleBolts = { BoltFamily, BoltFamily113, BoltFamilyOld };
        /// <summary>All bolt families the plugin knows; the last two are in nodes built before v96.</summary>
        public static readonly string[] BoltNames = { BoltFamily, BoltFamily113, BoltFamilyOld, "Стальные болты", "Bolts" };
        /// <summary>A bolt or an anchor by the name of its family.</summary>
        public static bool IsBolt(string familyName) => BoltNames.Contains(familyName) || AnchorFamily.Is(familyName);
        /// <summary>A bolt or an anchor whose family cuts its own hole.</summary>
        public static bool CutsHole(string familyName) => HoleBolts.Contains(familyName) || AnchorFamily.Is(familyName);
        public const string WeldName = "OOK_Weld";
        public static readonly Guid ThicknessGuid = new Guid("293f055d-6939-4611-87b7-9a50d0c1f50e"); // Plate Thickness
        public static readonly Guid StandardGuid = new Guid("d8924108-c08b-4f04-bbec-f896c1e7ea54");  // Standard
        public static readonly Guid NameGuid = new Guid("ea936fdb-ad81-48e5-97d9-d5d4a2ece334");      // Profile Name
        public static readonly Guid ProfileGuid = new Guid("2c8d3e89-0389-4e13-ac2c-7f2c742ff546");   // Profile

        public static Family Find(Document doc, IEnumerable<string> names)
        {
            var fams = new FilteredElementCollector(doc).OfClass(typeof(Family)).Cast<Family>().ToList();
            foreach (var n in names) { var f = fams.FirstOrDefault(x => x.Name == n); if (f != null) return f; }
            return null;
        }

        public static bool HasResource(string res) => typeof(FamilyService).Assembly.GetManifestResourceInfo("Ook.Steel.Core." + res) != null;

        /// <summary>A file inside the plugin as a file on disk under the name the family gets; upgraded to this Revit when FamilyCache has it.</summary>
        public static string ExtractResource(string res, string fileName)
        {
            var dir = Path.Combine(Path.GetTempPath(), "OokSteel");
            Directory.CreateDirectory(dir);
            var path = Path.Combine(dir, fileName);
            if (FamilyCache.Find(res) is string ready) File.Copy(ready, path, true); else CopyResource(res, path);
            return path;
        }

        internal static void CopyResource(string res, string path)
        {
            using (var s = typeof(FamilyService).Assembly.GetManifestResourceStream("Ook.Steel.Core." + res))
            {
                if (s == null) throw new OokException("Embedded family not found: " + res);
                using (var f = File.Create(path)) s.CopyTo(f);
            }
        }

        /// <summary>A copy of a family inside the plugin that is opened to build another one; copies left by earlier Revit sessions are removed.</summary>
        internal static string ExtractBase(string res, string prefix)
        {
            var dir = Path.Combine(Path.GetTempPath(), "OokSteel");
            if (Directory.Exists(dir))
                foreach (var old in Directory.GetFiles(dir, prefix + "*.rfa").Where(x => File.GetLastWriteTimeUtc(x) < DateTime.UtcNow.AddDays(-2)))
                    try { File.Delete(old); } catch (Exception ex) { Log.Write("Old file not removed: " + ex.Message); }
            return ExtractResource(res, prefix + System.Diagnostics.Process.GetCurrentProcess().Id + ".rfa");
        }

        /// <summary>Revit 2027 can close by itself when an add-in saves family after family (fault of Autodesk, REVIT-252520, in AdpSDKCore.dll; 1 Jan 2027).
        /// There a family that is not ready yet goes from the family editor straight into the project, no file is saved and none is kept.</summary>
        static bool Direct => typeof(Document).Assembly.GetName().Version.Major >= 27;

        /// <summary>Developer command "NoFiles on": ready families are not used, so that a test sees every family go in from the editor.</summary>
        internal static bool NoFiles;

        static Document _into; static Family _loaded; static string _name;

        /// <summary>The family built and loaded without a file, or null: then it is saved and loaded as in the older versions.</summary>
        static Family BuiltInto(Document doc, string path, Action build)
        {
            var time = System.Diagnostics.Stopwatch.StartNew(); _into = doc; _loaded = null; _name = Path.GetFileNameWithoutExtension(path);
            try { build(); } catch (Exception ex) { Log.Write("Family not loaded from the editor, it is saved first: " + _name + ": " + ex); _loaded = null; }
            finally { _into = null; }
            var f = _loaded; _loaded = null; if (f != null) Log.Write($"Family loaded without a file: {f.Name}, {time.ElapsedMilliseconds} ms"); return f;
        }

        /// <summary>The end of every builder: saves the family under 'path', or loads it at once into the project that waits for it (LoadBuilt).</summary>
        internal static void Finish(Document fd, string path)
        {
            if (_into == null)
            {
                Directory.CreateDirectory(Path.GetDirectoryName(path)); fd.SaveAs(path, new SaveAsOptions { OverwriteExistingFile = true, MaximumBackups = 1 });
                Log.Write("Family saved to " + path); return;
            }
            // a family begun from a Revit template is called "Family1" until it is saved and could overwrite one of that name in the project
            if (string.IsNullOrEmpty(fd.PathName)) throw new OokException("the family has no name yet");
            var f = fd.LoadFamily(_into, new AsBuilt());
            if (f.Name != _name) using (var t = new Transaction(_into, "Name of the family")) { t.Start(); f.Name = _name; if (t.Commit() != TransactionStatus.Committed) throw new OokException("Revit did not accept the name of the family."); }
            _loaded = f;
        }

        class AsBuilt : IFamilyLoadOptions
        {
            public bool OnFamilyFound(bool inUse, out bool overwrite) { overwrite = true; return true; }
            public bool OnSharedFamilyFound(Family shared, bool inUse, out FamilySource source, out bool overwrite) { source = FamilySource.Family; overwrite = true; return true; }
        }

        /// <summary>Loads a family that the plugin builds itself and keeps in 'path' for the next projects; built first when there is none.
        /// A kept file that Revit cannot load (damaged by a power cut while it was saved) is built once more. OUTSIDE a transaction.</summary>
        internal static Family LoadBuilt(Document doc, string path, string title, Func<Family> find, Action build)
        {
            while (true)
            {
                bool kept = !NoFiles && File.Exists(path);
                if (!kept && Direct && BuiltInto(doc, path, build) is Family at) return at;
                if (!kept) build();
                try
                {
                    Family f;
                    using (var t = new Transaction(doc, title))
                    {
                        t.Start(); if (!doc.LoadFamily(path, out f)) f = find();
                        if (t.Commit() != TransactionStatus.Committed) f = null;
                    }
                    if (f != null || !kept) return f;
                    Log.Write("Family not loaded, it is built again: " + path);
                }
                catch (Exception ex) when (kept) { Log.Write("Family not loaded, it is built again: " + path + ": " + ex.Message); }
                File.Delete(path);  // the second round builds the file, so it always ends
            }
        }

        /// <summary>Must be called inside a transaction.</summary>
        public static Family EnsurePlate(Document doc)
        {
            var f = Find(doc, new[] { PlateFamily });
            if (f != null) return f;
            var p = ExtractResource("Plate.rfa", PlateFamily + ".rfa");
            if (!doc.LoadFamily(p, out f)) throw new OokException("Could not load the plate family.");
            foreach (var s in Symbols(f)) { SetText(s, ParamNames.Standard, PlateStandard); SetText(s, ParamNames.Description, "Hot-rolled steel plate"); }
            Log.Write("Loaded plate family " + f.Name);
            return f;
        }

        public static Family EnsureBolts(Document doc)
        {
            var f = Find(doc, new[] { BoltFamily });
            if (f != null) return f;
            var p = ExtractResource("Bolts.rfa", BoltFamily + ".rfa");
            if (!doc.LoadFamily(p, out f)) throw new OokException("Could not load the bolt family.");
            Log.Write("Loaded bolt family " + f.Name);
            return f;
        }

        /// <summary>Loads everything a connection needs, each in its own transaction (call outside a transaction).
        /// Shared by every connection type.</summary>
        public static void PrepareStandard(Document doc, bool welds)
        {
            if (welds) WeldFamily.Ensure(doc);
            using (var t = new Transaction(doc, "Load Ook families"))
            {
                t.Start(); EnsurePlate(doc); EnsureBolts(doc); t.Commit();
            }
        }

        public static IEnumerable<FamilySymbol> Symbols(Family f) =>
            f.GetFamilySymbolIds().Select(id => f.Document.GetElement(id)).OfType<FamilySymbol>();

        public static double? TypeLength(FamilySymbol s, string name)
        {
            var p = s.LookupParameter(name);
            if (p == null || p.StorageType != StorageType.Double) return null;
            return p.AsDouble();
        }

        /// <summary>Bolt set dimensions (mm) as in the bolt family: s across flats, e = s·2/√3 across corners, k head (EN ISO 4014),
        /// m nut height (EN ISO 4032), h washer thickness, d1/d2 washer inner/outer (EN ISO 7089). The sizes offered by the plugin.</summary>
        public static readonly Dictionary<int, (double s, double e, double k, double m, double h, double d1, double d2)> Iso =
            new Dictionary<int, (double, double, double, double, double, double, double)>
        {
            [10] = Set(16, 6.4, 8.4, 2, 10.5, 20), [12] = Set(18, 7.5, 10.8, 2.5, 13, 24), [16] = Set(24, 10, 14.8, 3, 17, 30),
            [20] = Set(30, 12.5, 18, 3, 21, 37), [24] = Set(36, 15, 21.5, 4, 25, 44), [27] = Set(41, 17, 23.8, 4, 28, 50), [30] = Set(46, 18.7, 25.6, 4, 31, 56),
        };
        static (double, double, double, double, double, double, double) Set(double s, double k, double m, double h, double d1, double d2) =>
            (s, s * 2 / Math.Sqrt(3), k, m, h, d1, d2);

        static int? SymD(FamilySymbol s) { var d = TypeLength(s, "d"); return d.HasValue ? (int?)(int)Math.Round(U.Mm(d.Value)) : null; }

        /// <summary>Bolt diameters (mm) offered by the plugin.</summary>
        public static List<int> BoltSizes(Document doc) => Iso.Keys.OrderBy(x => x).ToList();

        public static FamilySymbol BoltType(Document doc, int dMm)
        {
            var s = Symbols(EnsureBolts(doc)).FirstOrDefault(x => SymD(x) == dMm && !BlindBolt.Is(x)) ?? throw new OokException($"Bolt family has no type for M{dMm}.");
            if (!s.IsActive) s.Activate();
            return s;
        }

        /// <summary>Bolt type for a diameter and a length, "M20x65": schedules count bolts by type, and the name and the standard are type values
        /// that the user may change (Pavel 2026-12-23). The name is "Bolt M20" without the length: his schedule joins it with the length ("Bolt M20" x 65).
        /// A new size takes over the wording of the sizes that the project already has.</summary>
        public static FamilySymbol BoltType(Document doc, int dMm, double lengthMm)
        {
            string name = $"M{dMm}x{U.F(lengthMm)}"; var all = Symbols(EnsureBolts(doc)).ToList();
            var s = all.FirstOrDefault(x => x.Name == name);
            if (s == null)
            {
                s = (FamilySymbol)BoltType(doc, dMm).Duplicate(name); Log.Write("Created bolt type " + name);
                var like = all.FirstOrDefault(x => System.Text.RegularExpressions.Regex.IsMatch(x.Name, @"^M\d+x\d+$") && Schedules.Split(Text(x, NameGuid)).HasValue);
                // "Bolt M20 HV" of the user gives "Bolt M24 HV"
                string Like() { var (pre, size) = Schedules.Split(Text(like, NameGuid)).Value; return pre + dMm + size.TrimStart("0123456789".ToCharArray()); }
                if (s.get_Parameter(NameGuid) is Parameter p && !p.IsReadOnly) p.Set(like == null ? Lang.T("Bolt") + " M" + dMm : Like());
                if (like != null && s.get_Parameter(StandardGuid) is Parameter q && !q.IsReadOnly) q.Set(Text(like, StandardGuid) ?? "");
                if (like != null) foreach (var g in new[] { ShopParams.ClassGuid }) if (s.get_Parameter(g) is Parameter c && !c.IsReadOnly) c.Set(Text(like, g) ?? "");
                SetText(s, "Bolt Designation", "Bolt EN ISO 4014 " + name);
                s.get_Parameter(BuiltInParameter.ALL_MODEL_DESCRIPTION)?.Set($"Bolt EN ISO 4014 {name}, nut EN ISO 4032 M{dMm}, washers EN ISO 7089 {dMm}");
            }
            Name(s, "EN ISO 4014", Lang.T("Bolt") + " M" + dMm);
            if (!s.IsActive) s.Activate();
            return s;
        }

        static string Text(Element e, Guid g) => e.get_Parameter(g)?.AsString();

        /// <summary>Fills the standard and the name of a type (or of the placed part when the project keeps them there) where they are empty; what
        /// the user typed stays.</summary>
        public static void Name(FamilySymbol s, string standard, string name, FamilyInstance placed = null)
        {
            foreach (var (g, v) in new[] { (StandardGuid, standard), (NameGuid, name) })
            {
                var p = s.get_Parameter(g) ?? placed?.get_Parameter(g);
                if (p != null && !p.IsReadOnly && p.StorageType == StorageType.String && string.IsNullOrEmpty(p.AsString())) p.Set(v);
            }
        }

        static void SetText(Element e, string name, string value)
        {
            var p = ParamNames.Get(e, name);
            if (p != null && !p.IsReadOnly && p.StorageType == StorageType.String) p.Set(value);
        }

        /// <summary>Plate type with the given thickness (mm); duplicates an existing type when missing.</summary>
        /// <param name="roundMm">diameter of a round plate, whose family has to be there already (RoundPlateFamily.Ensure); 0: a plate with corners</param>
        public static FamilySymbol PlateType(Document doc, double tMm, double roundMm = 0)
        {
            var f = roundMm > 0 ? RoundPlateFamily.Find(doc, roundMm) ?? throw new OokException("Round plate family is not loaded.") : EnsurePlate(doc);
            var syms = Symbols(f).ToList();
            foreach (var s in syms)
            {
                var p = s.get_Parameter(ThicknessGuid);
                if (p != null && Math.Abs(U.Mm(p.AsDouble()) - tMm) < 0.01) { if (!s.IsActive) s.Activate(); return s; }
            }
            var src = syms.FirstOrDefault(s => s.get_Parameter(ThicknessGuid) != null)
                      ?? throw new OokException("Plate family has no thickness parameter.");
            var name = "t" + (tMm < 10 ? "0" : "") + U.F(tMm);
            var exist = syms.FirstOrDefault(s => s.Name == name);
            if (exist != null) name += "_ook";
            var ns = (FamilySymbol)src.Duplicate(name);
            ns.get_Parameter(ThicknessGuid).Set(U.Ft(tMm));
            // the wording of the type it is made from: "—20" gives "—25", "PL 20" (typed by the user) gives "PL 25"
            string old = U.F(U.Mm(src.get_Parameter(ThicknessGuid).AsDouble()));
            foreach (var g in new[] { NameGuid, ProfileGuid })
                if (ns.get_Parameter(g) is Parameter q && !q.IsReadOnly) { var w = Text(src, g); q.Set(w != null && w.EndsWith(old, StringComparison.Ordinal) ? w.Substring(0, w.Length - old.Length) + U.F(tMm) : "—" + U.F(tMm)); }
            if (!ns.IsActive) ns.Activate();
            Log.Write("Created plate type " + name);
            return ns;
        }
    }
}
