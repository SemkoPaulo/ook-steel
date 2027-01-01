using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using Autodesk.Revit.DB;
using Autodesk.Revit.DB.Structure;
using Autodesk.Revit.UI;
using Ook.Steel.Core;
using Ook.Steel.Core.Geometry;
using Ook.Steel.Core.Storage;

namespace Ook.Steel.BeamBeam
{
    /// <summary>Developer command "BeamBeamTest [codes=G1,Q6] [min=10] [samples] [fields]": members of the sections in the active test model are drawn far from the model in the
    /// positions of Places, every type that suits them is built with its automatic sizes, checked, built again, deleted, and the members must be as before.
    /// Everything is rolled back; with "samples" one joint of every type stays in the model; with "fields" the rules of the dimensions window are tried on every type instead (as UiFields does).</summary>
    static class BeamBeamTest
    {
        /// <summary>One member of a place: I, U or Q section, its size, from and to in mm (z: middle of the section), post: drawn as a column. turn: about its axis, degrees.</summary>
        struct M { public char S; public double H; public XYZ A, B; public bool Post; public double Turn; }
        static M B(char s, double h, double ax, double ay, double az, double bx, double by, double bz, double turn = 0, bool post = false) => new M { S = s, H = h, A = new XYZ(ax, ay, az), B = new XYZ(bx, by, bz), Turn = turn, Post = post };
        static readonly double T30 = Math.Tan(Math.PI / 6), T15 = Math.Tan(Math.PI / 12);

        /// <summary>The main member of a level place runs along y; z is given for the nominal depth and corrected (level tops, touching faces) after the members are drawn.</summary>
        static IEnumerable<(string name, string codes, char how, M[] m)> Places()
        {
            M main(char s, double h, double from = -2000) => B(s, h, 0, from, 0, 0, 2000, 0); M beam(char s, double h, double x0 = 0, double dir = 1, double dy = 0, double dz = 0) => B(s, h, x0 * dir, 0, 0, dir * 2000, dy, dz);
            const string g = "G1,G3,G4,G5,G6,G7,M2,M4";
            yield return ("level tops", g, 't', new[] { main('I', 400), beam('I', 200) });
            yield return ("gap of 200", "G1,G4,M4", 't', new[] { main('I', 400), beam('I', 300, 200) });
            yield return ("one depth", "G1,G3,G4,G5,G6,M4", 't', new[] { main('I', 300), beam('I', 300) });
            yield return ("both sides", g, 't', new[] { main('I', 400), beam('I', 240), beam('I', 240, 0, -1) });
            yield return ("low beam", "G1,G3,G4,G5,G6", 'c', new[] { main('I', 400), beam('I', 160) });
            yield return ("end of the main beam", "G1,G5,G6", 't', new[] { main('I', 300, 0), beam('I', 200) });
            yield return ("skew 30", "G1,G4,G5", 't', new[] { main('I', 400), beam('I', 200, 0, 1, 2000 * T30) });
            yield return ("skew 30, both sides", "G5", 't', new[] { main('I', 400), beam('I', 200, 0, 1, 2000 * T30), beam('I', 200, 0, -1, -2000 * T30) });
            yield return ("slope 15 up", "G1,G4", 'c', new[] { main('I', 400), beam('I', 200, 0, 1, 0, 2000 * T15) });
            yield return ("slope 15, both sides in one line", "G1,G4", 'c', new[] { main('I', 400), beam('I', 200, 0, 1, 0, -2000 * T15), beam('I', 200, 0, -1, 0, 2000 * T15) });
            yield return ("channels", "G1,G3,G5,G6", 't', new[] { main('U', 200), beam('U', 120) });
            yield return ("channel, from its back", "G1,G5,G6,Q1", 't', new[] { main('U', 200), beam('U', 120, 0, -1) });
            yield return ("tube main beam", "G8", 't', new[] { main('Q', 200), beam('I', 160) });
            yield return ("tube main beam, skew, both sides", "G8", 't', new[] { main('Q', 200), beam('I', 160, 0, 1, 2000 * T15), beam('I', 160, 0, -1, -2000 * T15) });
            yield return ("lying on it", "L1", 'o', new[] { main('I', 300), B('I', 200, -2000, 0, 0, 2000, 0, 0) });
            yield return ("two on it", "L2", 'o', new[] { main('I', 300), beam('I', 200), beam('I', 200, 0, -1) });
            // purlins: level, on a slope of 12°, with a gap of 10 mm for the plate (O), two that meet, one that ends on the axis of the rafter
            double z12 = 2000 * Math.Tan(Math.PI / 15); M slope(char s, double h) => B(s, h, 0, -2000, -z12, 0, 2000, z12); M run(char s, double h, double x0 = -2000, double x1 = 2000) => B(s, h, x0, 0, 0, x1, 0, 0);
            yield return ("channel purlin", "L4,L5,L1", 'o', new[] { main('I', 300), run('U', 200) });
            yield return ("channel purlin on a slope", "L4,L5,L1", 'o', new[] { slope('I', 300), run('U', 200) });
            yield return ("channel purlin on a slope, gap", "L5,L4,L6", 'O', new[] { slope('I', 300), run('U', 160) });
            yield return ("two channel purlins on a slope", "L4,L5", 'o', new[] { slope('I', 300), run('U', 200, 0), run('U', 200, -2000, 0) });
            yield return ("tube purlin", "L4,L6,Q4", 'o', new[] { main('I', 300), run('Q', 100) });
            yield return ("tube purlin on a slope, gap", "L6,L4", 'O', new[] { slope('I', 300), run('Q', 100) });
            yield return ("two tube purlins on a slope", "L4,L6", 'o', new[] { slope('I', 300), run('Q', 100, 0), run('Q', 100, -2000, 0) });
            yield return ("tube purlin on a tube, slope", "L4,Q4", 'o', new[] { slope('Q', 100), run('Q', 60) });
            yield return ("purlin that ends here", "L4,L5,L1", 'o', new[] { slope('I', 300), run('U', 200, 0) });
            yield return ("tube purlin that ends here", "L6,L4,Q4", 'o', new[] { slope('I', 300), run('Q', 100, 0) });
            yield return ("I purlin on a slope", "L1", 'o', new[] { slope('I', 300), run('I', 160) });
            yield return ("I purlin on a slope, gap", "L6,L1", 'O', new[] { slope('I', 300), run('I', 160) });
            yield return ("two I purlins on a slope", "L2", 'o', new[] { slope('I', 300), run('I', 160, 0), run('I', 160, -2000, 0) });
            yield return ("hung under it", "L3", 'u', new[] { main('I', 300), B('I', 200, -2000, 0, 0, 2000, 0, 0) });
            foreach (var h in new double[] { 60, 100 })
            {
                yield return ("tubes " + h, "Q1,Q2,Q3,Q6", 't', new[] { main('Q', 100), beam('Q', h) }); yield return ("tubes over " + h, "Q4", 'o', new[] { main('Q', 100), B('Q', h, -1500, 0, 0, 1500, 0, 0) });
                yield return ("post " + h + " at its side", "Q1,Q3,Q6", 'n', new[] { B('Q', 100, 0, 0, -1500, 0, 0, 1500, 0, true), beam('Q', h) });
                yield return ("post under a beam " + h, h < 100 ? "Q6" : "Q1,Q6", 'p', new[] { B('Q', 100, 0, 0, -2000, 0, 0, 0, 0, true), B('Q', h, -1500, 0, 0, 1500, 0, 0) });
                yield return ("post on a beam " + h, "Q1,Q6", 'P', new[] { B('Q', 100, -1500, 0, 0, 1500, 0, 0), B('Q', h, 0, 0, 0, 0, 0, 2000, 0, true) });
            }
            yield return ("tube to an I beam", "Q1,Q2", 'c', new[] { main('I', 300), beam('Q', 80) });
            yield return ("corner in plan", "Q5", 'n', new[] { main('Q', 100, 0), beam('Q', 100) });
            yield return ("frame corner", "Q5,Q1,Q6", 'n', new[] { B('Q', 100, 0, 0, -2000, 0, 0, 0, 0, true), beam('Q', 100) });
            yield return ("post on an I beam", "N1", 'P', new[] { B('I', 300, -2000, 0, 0, 2000, 0, 0), B('I', 120, 0, 0, 0, 0, 0, 2000, 0, true) });
            yield return ("tube post on an I beam", "N1", 'P', new[] { B('I', 300, -2000, 0, 0, 2000, 0, 0), B('Q', 100, 0, 0, 0, 0, 0, 2000, 0, true) });
            yield return ("channel at the side of a post", "Q7", 's', new[] { B('Q', 100, 0, 0, -1500, 0, 0, 1500, 0, true), B('U', 120, -1500, 0, 0, 1500, 0, 0) });
        }

        /// <summary>The place that shows a type best as a sample; the others take the first one.</summary>
        static readonly Dictionary<string, string> Best = new Dictionary<string, string> { ["Q1"] = "tubes 100", ["Q2"] = "tubes 100", ["Q3"] = "tubes 100", ["Q6"] = "tubes 100", ["Q4"] = "tubes over 100", ["Q5"] = "frame corner", ["N1"] = "tube post on an I beam",
            ["L4"] = "channel purlin on a slope", ["L5"] = "channel purlin on a slope", ["L6"] = "tube purlin on a slope, gap" };

        public static void Run(UIApplication ui, string arg)
        {
            var doc = ui.ActiveUIDocument.Document; if (doc.Title.IndexOf("test", StringComparison.OrdinalIgnoreCase) < 0) { Log.Write("BAD BeamBeamTest runs only in a model with \"test\" in its name; open now: " + doc.Title); return; } Log.Write("BEAMTEST in " + doc.Title); string Opt(string k) => arg.Split(' ').Where(x => x.StartsWith(k + "=", StringComparison.Ordinal)).Select(x => x.Substring(k.Length + 1)).FirstOrDefault();
            var codes = Opt("codes")?.Split(',').ToList(); double limit = double.TryParse(Opt("min"), out var lm) ? lm : 12; bool keep = arg.Contains("samples"); if (keep) codes = null;   // always all samples: some alone would come to stand on the others
           
            string stop = Path.Combine(Path.GetDirectoryName(Log.PathName), "ook-stop.txt"); if (File.Exists(stop)) File.Delete(stop);
            var time = Stopwatch.StartNew(); bool quiet = Flow.Quiet; Flow.Quiet = true; int ok = 0, bad = 0, n = 0; var done = new HashSet<string>();
            void Say(string s) => Log.Write("BEAMTEST " + s); void Bad(string s) { bad++; Log.Write("BAD BeamBeamTest " + s); }
            Say(arg + " start"); var posts = new List<(double, string)>(); if (!arg.Contains("framed")) using (new Unattended(ui)) posts = TestPost.Files(ui.Application, 60, 100);   // small posts: columns made for the test, or ("framed") beams drawn upright
            using (new Unattended(ui))
            using (var all = new TransactionGroup(doc, "Ook beam to beam test"))
                try
                {
                    all.Start(); if (keep) Say("old samples removed: " + Samples.Clear(doc, c => JointRules.Codes.Contains(c) && codes?.Contains(c) != false)); if (keep && codes == null && Samples.InTheWay(doc, 57000, 87000, 105000, 105000) is var way && way > 0) throw new OokException(way + " members stand where the samples go."); var level = new FilteredElementCollector(doc).OfClass(typeof(Level)).Cast<Level>().OrderBy(l => Math.Abs(l.Elevation)).First(); var found = new Dictionary<string, FamilySymbol>();
                    foreach (var (h, file) in posts) using (var t = new Transaction(doc, "test post")) { SelfTest.Quiet(t); t.Start(); if (doc.LoadFamily(file, out var fam)) found["Q " + h + true] = (FamilySymbol)doc.GetElement(fam.GetFamilySymbolIds().First()); t.Commit(); }
                    foreach (var (place, list, how, ms) in Places())
                        foreach (var code in list.Split(',').Where(c => codes?.Contains(c) != false && !(keep && (done.Contains(c) || Best.TryGetValue(c, out var b) && b != place))))
                        {
                            if (time.Elapsed.TotalMinutes > limit || File.Exists(stop)) { Say("NOT DONE: " + code + ", " + place); continue; }
                            int spot = keep ? Array.IndexOf(JointRules.Codes, code) : n + 1; string name = code + ", " + place; var tg = keep ? null : new TransactionGroup(doc, "one joint"); var made = new List<Element>(); n++; bool built = false;
                            try
                            {
                                tg?.Start(); var at = new XYZ(U.Ft((keep ? 60000 : 300000) + 6000 * (spot % 8)), U.Ft((keep ? 90000 : 300000) + 6000 * (spot / 8)), level.Elevation + U.Ft(4000));
                                using (var t = new Transaction(doc, "test members")) { SelfTest.Quiet(t); t.Start(); foreach (var m in ms) Find(doc, level, at, m, found); /* trying out the sections rolls back: a member already drawn would lose its solid */ made = ms.Select(m => (Element)Draw(doc, level, at, m, found)).ToList(); doc.Regenerate(); Set(doc, made, how); if (t.Commit() != TransactionStatus.Committed) throw new OokException("Test members not placed."); }
                                if (arg.Contains("fields")) { if (done.Add(code)) Ook.Steel.Core.UI.UiShots.Fields(ui, code, new[] { JointPairs.Order(made[0], made[1]) }); continue; }
                                One(code, made, name + " (" + string.Join(" + ", made.Select(e => ((FamilyInstance)e).Symbol.Name)) + ")"); built = true; done.Add(code);
                            }
                            catch (Exception ex) { if (!(ex is OokException)) Log.Write(ex.ToString()); Bad(name + ": " + ex.Message); }
                            finally
                            {
                                if (tg != null) { if (tg.HasStarted() && !tg.HasEnded()) tg.RollBack(); tg.Dispose(); }
                                else if (!built && made.Count > 0) using (var t = new Transaction(doc, "drop")) { t.Start(); doc.Delete(made.Select(e => e.Id).ToList()); t.Commit(); }
                                Flow.Warnings.Clear();
                            }
                        }
                    if (keep) all.Assimilate();
                }
                catch (Exception ex) { Log.Write(ex.ToString()); Bad("broken: " + ex.Message); }
                finally { if (all.HasStarted() && !all.HasEnded()) all.RollBack(); Flow.Quiet = quiet; Flow.Warnings.Clear(); }
            Say($"done: {ok} good, {bad} bad, {n} tried, {time.Elapsed.TotalMinutes:0.0} min");

            void One(string code, List<Element> made, string name)
            {
                var type = (JointNode)Registry.Types[JointNode.Prefix + code]; var m = JointPairs.Order(made[0], made[1]).ToList(); var errs = new List<string>();
                var before = made.Select(Print).ToList(); var c = (JointCtx)type.Analyze(doc, m); Log.Write($"BEAMTEST card {JointCards.Variant(code, c)}: skew {c.J.Skew:0.#}, slope {c.J.Slope:0.#}"); if (made.Count == 3 && !c.Two && code != "L1") errs.Add("the opposite beam was not found");
                var p = AutoSize.Defaults(type, doc, c); var weak = type.Evaluate(c, p).Where(k => k.Level >= Severity.Warning).Select(k => k.Text).ToList(); if (Check.Blocking(type.Evaluate(c, p), p) is Check no) errs.Add("automatic sizes blocked: " + no.Text); Flow.Warnings.Clear();
                var rec = Flow.Run(doc, type, m, p, null, type.Title); errs.AddRange(Parts(rec, "build")); Straight("build"); if (keep) Samples.Show(doc, code, type.Title, rec, made); string notes = string.Join(" ¦ ", Flow.Warnings.Distinct()), first = string.Join(";", made.Select(Print));
                if (!keep)
                {
                    var again = rec.Members.Select(doc.GetElement).ToList(); var c2 = (JointCtx)type.Analyze(doc, again); if (c2.Two != c.Two || (c2.J.O - c.J.O).Dot(c2.J.O - c.J.O) > 0.01 || Math.Abs(c2.J.S.T0 - c.J.S.T0) > 0.1 || Math.Abs(c2.J.M.T0 - c.J.M.T0) > 0.1) errs.Add($"after the build the members are read in another way: {U.F(c2.J.S.T0)} / {U.F(c.J.S.T0)}, {U.F(c2.J.M.T0)} / {U.F(c.J.M.T0)}");
                    rec = Flow.Run(doc, type, again, new ParamSet(rec.Params), rec, type.Title); errs.AddRange(Parts(rec, "rebuild")); string second = string.Join(";", made.Select(Print)); if (first != second) errs.Add("built again the members differ: " + first + " / " + second);
                    // the tick for a second line of bolts, with the sizes the window gives
                    if (type.Fields(doc, c).Any(f => f.Key == "bl2"))
                    {
                        var rule = new ConnTemplate { Kind = type.Kind, Name = "", Values = new ParamSet(p) { ["bl2"] = "1" }, Auto = new HashSet<string>(type.Fields(doc, c).Where(f => f.Kind == FieldKind.Number).Select(f => f.Key)) }; var q = AutoSize.Resolve(rule, type, doc, c); q.Remove(Templates.Key); int bolts = JointRules.Of(code, c, p).Make().Bolts.Count;
                        if (Check.Blocking(type.Evaluate(c, q), q) is Check n2) Say(name + " two lines: " + n2.Text); else { rec = Flow.Run(doc, type, m, q, rec, type.Title); errs.AddRange(Parts(rec, "two lines")); int now = JointRules.Of(code, c, q).Make().Bolts.Count; Log.Write($"BEAMTEST {name}: bolts {bolts} > {now}"); }
                    }
                    var parts = rec.Parts.ToList(); using (var t = new Transaction(doc, "delete")) { SelfTest.Quiet(t); t.Start(); type.Restore(doc, rec); Flow.DeleteParts(doc, rec); if (t.Commit() != TransactionStatus.Committed) errs.Add("not deleted"); }
                    if (parts.Any(i => doc.GetElement(i) != null)) errs.Add("parts left after deleting"); for (int i = 0; i < made.Count; i++) if (!Same(Print(made[i]), before[i])) errs.Add($"member {i + 1} is not as before: {before[i]} / {Print(made[i])}");
                }
                string info = weak.Count > 0 ? " | auto sizes: " + string.Join(" | ", weak) : ""; if (notes != "") info += " | notes: " + notes;
                if (errs.Count > 0) Bad(name + ": " + string.Join(" | ", errs.Distinct().Take(8)) + info); else { ok++; Say("OK " + name + info); }

                // the groove round a mitred corner is a bead on top of the seam, and at the rounded corner of a tube the groove is open wider: both are meant so
                IEnumerable<string> Parts(ConnectionRecord r, string stage) => SelfTest.Verify(doc, r, stage).Where(e => !(e.Contains("OOK_WeldButt") && (code == "Q5" && e.Contains("(faces 0 / ") || code == "Q1" && System.Text.RegularExpressions.Regex.Match(e, @"stands ([\d.]+) mm off") is var w && w.Success && double.Parse(w.Groups[1].Value, System.Globalization.CultureInfo.InvariantCulture) < 0.75 * c.J.M.C.Cr)));
                // members may only become shorter or longer: the axis stays
                void Straight(string stage) { for (int i = 0; i < made.Count; i++) if (Axis(made[i]) != before[i].Split('|')[0]) errs.Add(stage + ": member " + (i + 1) + " has moved off its axis"); }
            }
        }

        /// <summary>The same axis, and ends within 1 mm: where two members are joined, Revit itself leaves a gap of 1 mm or none.</summary>
        static bool Same(string a, string b)
        {
            if (a == b) return true; var p = a.Split('|'); var q = b.Split('|'); double N(string s) => double.Parse(s, System.Globalization.CultureInfo.InvariantCulture); var l = p[1].Split(new[] { ".." }, StringSplitOptions.None).Select(N).ToArray(); var m = q[1].Split(new[] { ".." }, StringSplitOptions.None).Select(N).ToArray();
            return p[0] == q[0] && Math.Abs(l[0] - m[0]) < 1.05 && Math.Abs(l[1] - m[1]) < 1.05 && Math.Abs(N(p[2]) - N(q[2])) < 0.0025 * N(q[2]);
        }
        static string Axis(Element e) { var a = Section.AxisOf(e, out var o, out _); if (a.Z < -1e-6 || Math.Abs(a.Z) < 1e-6 && (a.X < -1e-6 || Math.Abs(a.X) < 1e-6 && a.Y < 0)) a = -a; o = o - a * o.DotProduct(a); return $"{R(a.X * 1000)},{R(a.Y * 1000)},{R(a.Z * 1000)} {R(U.Mm(o.X))},{R(U.Mm(o.Y))},{R(U.Mm(o.Z))}"; }
        static string R(double v) => (Math.Round(v, 1) + 0.0).ToString("0.0", System.Globalization.CultureInfo.InvariantCulture).Replace("-0.0", "0.0");
        /// <summary>Axis, volume and ends of the solid: what has to come back after deleting.</summary>
        static string Print(Element e) { var a = Section.AxisOf(e, out _, out _); double lo = 1e9, hi = -1e9, vol = 0; foreach (var s in GeoUtil.Solids(e)) { vol += s.Volume; foreach (Edge g in s.Edges) foreach (var q in g.Tessellate()) { double t = U.Mm(q.DotProduct(a)); lo = Math.Min(lo, t); hi = Math.Max(hi, t); } } return $"{Axis(e)}|{R(lo)}..{R(hi)}|{R(vol * 28316.8)}"; }

        static FamilyInstance Draw(Document doc, Level level, XYZ at, M m, Dictionary<string, FamilySymbol> found)
        {
            return Place(doc, level, at, m, Find(doc, level, at, m, found));
        }
        static FamilySymbol Find(Document doc, Level level, XYZ at, M m, Dictionary<string, FamilySymbol> found)
        {
            string key = m.S + " " + m.H + m.Post; if (!found.TryGetValue(key, out var sym)) found[key] = sym = Pick(doc, level, at, m) ?? (m.Post ? Pick(doc, level, at, new M { S = m.S, H = m.H, A = m.A, B = m.B, Turn = m.Turn }) : null); if (sym == null) throw new OokException($"no {(m.Post ? "column" : "beam")} {m.S} {m.H} in the model");
            return sym;
        }
        static FamilyInstance Place(Document doc, Level level, XYZ at, M m, FamilySymbol sym)
        {
            if (!sym.IsActive) sym.Activate(); XYZ a = at + new XYZ(U.Ft(m.A.X), U.Ft(m.A.Y), U.Ft(m.A.Z)), b = at + new XYZ(U.Ft(m.B.X), U.Ft(m.B.Y), U.Ft(m.B.Z)); FamilyInstance e;
            if (!m.Post || Ids.Value(sym.Category.Id) == (long)BuiltInCategory.OST_StructuralFraming) return doc.Create.NewFamilyInstance(Line.CreateBound(a, b), sym, level, StructuralType.Beam);
            e = doc.Create.NewFamilyInstance(new XYZ(a.X, a.Y, level.Elevation), sym, level, StructuralType.Column); e.get_Parameter(BuiltInParameter.FAMILY_TOP_LEVEL_PARAM)?.Set(level.Id); e.get_Parameter(BuiltInParameter.FAMILY_TOP_LEVEL_OFFSET_PARAM)?.Set(b.Z - level.Elevation); e.get_Parameter(BuiltInParameter.FAMILY_BASE_LEVEL_OFFSET_PARAM)?.Set(a.Z - level.Elevation); return e;
        }
        /// <summary>The steel type of this shape in the model whose depth is nearest to the wanted one.</summary>
        static FamilySymbol Pick(Document doc, Level level, XYZ at, M m)
        {
            double Size(FamilySymbol s) { var x = System.Text.RegularExpressions.Regex.Match(s.Name, @"\d+([.,]\d+)?"); double v = x.Success ? double.Parse(x.Value.Replace(',', '.'), System.Globalization.CultureInfo.InvariantCulture) : 0; return v < 41 ? v * 10 : v; }
            var parts = Pairs.Parts(doc); FamilySymbol best = null; double off = 1e9; var shape = m.S == 'I' ? Shape.I : m.S == 'U' ? Shape.U : Shape.Q;
            foreach (var f in new FilteredElementCollector(doc).OfClass(typeof(FamilySymbol)).OfCategory(m.Post ? BuiltInCategory.OST_StructuralColumns : BuiltInCategory.OST_StructuralFraming).Cast<FamilySymbol>().Where(s => !s.Family.Name.StartsWith("Ook", StringComparison.OrdinalIgnoreCase)).GroupBy(s => s.Family.Id).ToList())
            {
                var mat = f.First().Family.StructuralMaterialType; if (mat == StructuralMaterialType.Concrete || mat == StructuralMaterialType.PrecastConcrete || mat == StructuralMaterialType.Wood) continue;
                var s = f.OrderBy(x => Math.Abs(Size(x) - m.H)).First(); if (Math.Abs(Size(s) - m.H) >= off && best != null) continue;
                using (var t = new SubTransaction(doc))
                {
                    t.Start();
                    try { var e = Place(doc, level, at + new XYZ(0, 0, U.Ft(20000)), m, s); doc.Regenerate(); var c = JointCtx.Read(e).C; if (c.S == shape && !c.Pair && Math.Abs(c.H - m.H) < off) { off = Math.Abs(c.H - m.H); best = s; } } catch (Exception ex) when (!(ex is OutOfMemoryException)) { Log.Write($"{s.FamilyName} {s.Name}: {ex.Message}"); }
                    t.RollBack();
                }
            }
            return best;
        }

        /// <summary>Moves the test members so that they stand as the place asks: t level tops, c middle lines at one level, o the others on the first one (O: 10 mm above it), u under it,
        /// n middle lines meet, p the first (a post) ends under the second, P the second (a post) stands on the first, s the second beside the first.</summary>
        static void Set(Document doc, List<Element> e, char how)
        {
            var a = JointCtx.Read(e[0]); var up = new Ook.Steel.Core.UI.Iso.P3(0, 0, 1); void Move(Element x, double dx, double dy, double dz) { if (Math.Abs(dx) + Math.Abs(dy) + Math.Abs(dz) > 0.01) ElementTransformUtils.MoveElement(doc, x.Id, new XYZ(U.Ft(dx), U.Ft(dy), U.Ft(dz))); }
            // on the main member, turned with it about its own axis as a purlin on a rafter is
            void Lay(Element x, double gap)
            {
                var n = Math.Abs(a.D.Z) >= Math.Abs(a.W.Z) ? a.D : a.W; if (n.Z < 0) n = n * -1; double deg = Math.Acos(Math.Min(1, n.Z)); var b = JointCtx.Read(x);
                if (deg > 0.001) foreach (var v in new[] { deg, -deg }) { x.get_Parameter(BuiltInParameter.STRUCTURAL_BEND_DIR_ANGLE).Set(v); doc.Regenerate(); b = JointCtx.Read(x); if (Math.Max(Math.Abs(b.D.Dot(n)), Math.Abs(b.W.Dot(n))) > 0.99999) break; }
                double at = a.P.Z + (b.P.Y - a.P.Y) * a.A.Z / a.A.Y; Move(x, 0, 0, at + (a.Half(n) + b.Half(n) + gap) / n.Z - b.P.Z);
            }
            // beams that Revit has joined while they were drawn would pull each other along and keep the cut of the old place
            void Joins(bool on) { foreach (var x in e.OfType<FamilyInstance>().Where(x => x.StructuralType == StructuralType.Beam)) foreach (var i in new[] { 0, 1 }) if (on) StructuralFramingUtils.AllowJoinAtEnd(x, i); else StructuralFramingUtils.DisallowJoinAtEnd(x, i); doc.Regenerate(); }
            Joins(false); a = JointCtx.Read(e[0]);
            foreach (var x in e.Skip(1))
            {
                var b = JointCtx.Read(x); double ha = a.Half(up), hb = b.Half(up), za = a.P.Z, zb = b.P.Z; if (Math.Abs(b.A.Z) > 0.02 && !b.Post) zb = (b.P + b.A * ((a.P.X - b.P.X) / b.A.X)).Z;
                switch (how)
                {
                    case 't': Move(x, 0, 0, za + ha - zb - hb); break; case 'c': Move(x, 0, 0, za - zb); break; case 'o': case 'O': Lay(x, how == 'O' ? 10 : 0); break; case 'u': Move(x, 0, 0, za - ha - hb - zb); break;
                    case 'n': if (!a.Post) Move(x, 0, 0, za - zb); else Move(x, 0, a.P.Y - b.P.Y, 0); break;
                    case 'p': { double top = Math.Max((a.P + a.A * a.T0).Z, (a.P + a.A * a.T1).Z); Move(x, 0, a.P.Y - b.P.Y, top + hb - zb); break; }
                    case 'P': { double low = Math.Min((b.P + b.A * b.T0).Z, (b.P + b.A * b.T1).Z); var foot = Ids.Value(x.Category.Id) == (long)BuiltInCategory.OST_StructuralColumns ? x.get_Parameter(BuiltInParameter.FAMILY_BASE_LEVEL_OFFSET_PARAM) : null; foot?.Set(foot.AsDouble() + U.Ft(za + ha - low)); Move(x, 0, a.P.Y - b.P.Y, foot == null ? za + ha - low : 0); break; }
                    case 's': { double side = b.W.Y > 0 ? 1 : -1; Move(x, 0, a.P.Y + side * (a.Half(new Ook.Steel.Core.UI.Iso.P3(0, 1, 0)) + b.C.B / 2) - b.P.Y, 0); break; }
                }
            }
            Joins(true);
        }
    }
}
