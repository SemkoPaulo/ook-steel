using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using Autodesk.Revit.DB;
using Autodesk.Revit.DB.Structure;
using Autodesk.Revit.UI;
using Ook.Steel.Core;
using Ook.Steel.Core.Families; using Ook.Steel.Core.Geometry;
using Ook.Steel.Core.Storage;

namespace Ook.Steel.ColumnBase
{
    /// <summary>Developer command "BaseTest [codes=B1,V6] [size=100,200] [min=10] [lean=2.5] [samples]": columns of the sections in the active test model are drawn on slabs far
    /// from the model, every base is built with its automatic sizes, checked, rebuilt with its options, deleted, and the column must be as before. Everything is
    /// rolled back; with "samples" one base of every type and section shape stays in the model.</summary>
    static class BaseTest
    {
        public static void Run(UIApplication ui, string arg)
        {
            var doc = ui.ActiveUIDocument.Document; if (doc.Title.IndexOf("test", StringComparison.OrdinalIgnoreCase) < 0) { Log.Write("BAD BaseTest runs only in a model with \"test\" in its name; open now: " + doc.Title); return; } Log.Write("BASETEST in " + doc.Title); string Opt(string k) => arg.Split(' ').Where(x => x.StartsWith(k + "=", StringComparison.Ordinal)).Select(x => x.Substring(k.Length + 1)).FirstOrDefault();
            var codes = Opt("codes")?.Split(',').ToList() ?? BaseRules.Codes.ToList(); var sizes = (Opt("size") ?? "100,140,200,300,400").Split(',').Select(double.Parse).ToList(); double limit = double.TryParse(Opt("min"), out var lm) ? lm : 12; bool keep = arg.Contains("samples"); if (keep) codes = BaseRules.Codes.ToList();   // always all samples: some alone would come to stand on the others
            double lean = double.TryParse(Opt("lean"), System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out var ln) ? ln : 0;
            string stop = Path.Combine(Path.GetDirectoryName(Log.PathName), "ook-stop.txt"); if (File.Exists(stop)) File.Delete(stop);
            var time = Stopwatch.StartNew(); bool quiet = Flow.Quiet; Flow.Quiet = true; int ok = 0, bad = 0, n = 0; var refused = new Dictionary<string, int>(); var shown = new HashSet<string>();
            void Say(string s) => Log.Write("BASETEST " + s); void Bad(string s) { bad++; Log.Write("BAD BaseTest " + s); }
            Say(arg + " start"); List<(double h, string file)> posts = null; if (arg.Contains("posts") || keep) using (new Unattended(ui)) posts = TestPost.Files(ui.Application, 100, 300);   // "posts": only square tubes made for the test (few models have them as columns)
            using (new Unattended(ui))
            using (var all = new TransactionGroup(doc, "Ook base test"))
                try
                {
                    all.Start(); if (keep) Say("old samples removed: " + Samples.Clear(doc, c => BaseRules.Codes.Contains(c) && codes.Contains(c))); if (keep && Samples.InTheWay(doc, 57000, 57000, 105000, 80000) is var way && way > 0 && Opt("codes") == null) throw new OokException(way + " members stand where the samples go.");
                    var level = new FilteredElementCollector(doc).OfClass(typeof(Level)).Cast<Level>().OrderBy(l => Math.Abs(l.Elevation)).First(); var floor = Slab(doc); var made = new List<FamilySymbol>();
                    if (posts != null) using (var t = new Transaction(doc, "test posts")) { SelfTest.Quiet(t); t.Start(); foreach (var (_, file) in posts) if (doc.LoadFamily(file, out var fam)) made.Add((FamilySymbol)doc.GetElement(fam.GetFamilySymbolIds().First())); t.Commit(); }
                    // samples: every type on every shape it takes, columns about 300 deep, posts about 100
                    var list = keep ? codes.SelectMany(c => Sections(doc, sizes).Concat(made).GroupBy(s => s.Id).Select(g => g.First()).OrderBy(s => Math.Abs(Size(s) - (c[0] == 'B' ? 300 : 100))).Select(s => (sym: s, codes: new List<string> { c }))).ToList() : (posts != null ? made : Sections(doc, sizes)).Select(s => (sym: s, codes)).ToList(); int row = 0;
                    var thick = keep ? Thick(doc, floor) : floor;
                    foreach (var (sym, some) in list)
                    {
                        if (time.Elapsed.TotalMinutes > limit || File.Exists(stop)) { Say("NOT DONE: " + sym.Name); break; }
                        foreach (var code in some)
                        {
                            string name = $"{code} {sym.FamilyName} {sym.Name}"; var tg = new TransactionGroup(doc, "one base"); int spot = keep ? row : n;
                            try
                            {
                                tg?.Start(); var at = new XYZ(U.Ft((keep ? 60000 : 200000) + 3000 * (spot % 13)), U.Ft((keep ? 60000 : 200000) + 3000 * (spot / 13)), level.Elevation); double turn = keep ? 0 : n % 3 * 35;
                                FamilyInstance col; double low = code == "V6" ? 1000 : 0, half;
                                using (var t = new Transaction(doc, "test column"))
                                {
                                    SelfTest.Quiet(t); t.Start(); if (!sym.IsActive) sym.Activate();
                                    col = doc.Create.NewFamilyInstance(at, sym, level, StructuralType.Column); col.get_Parameter(BuiltInParameter.FAMILY_TOP_LEVEL_PARAM)?.Set(level.Id); col.get_Parameter(BuiltInParameter.FAMILY_TOP_LEVEL_OFFSET_PARAM)?.Set(U.Ft(1500)); col.get_Parameter(BuiltInParameter.FAMILY_BASE_LEVEL_OFFSET_PARAM)?.Set(U.Ft(-low));
                                    if (turn > 0) ElementTransformUtils.RotateElement(doc, col.Id, Line.CreateBound(at, at + XYZ.BasisZ), turn * Math.PI / 180); doc.Regenerate();
                                    if (lean > 0) { Lean(doc, col, lean, n * 50); if (col.get_BoundingBox(null) is BoundingBoxXYZ lb) at = new XYZ(at.X, at.Y, lb.Min.Z); }
                                    var bb = col.get_BoundingBox(null); var mid = (bb.Min + bb.Max) / 2; half = 0;
                                    if (code == "V6") try { var c0 = BaseCtx.Of(doc, new List<Element> { col }, code); half = U.Ft(c0.C.H / 2 + 30); mid = new XYZ(c0.O.X, c0.O.Y, 0) + c0.X * (half + U.Ft(700)); Floor(doc, floor, level, mid, c0.X); } catch (OokException) { }
                                    else Floor(doc, thick, level, mid, XYZ.BasisX);
                                    if (t.Commit() != TransactionStatus.Committed) throw new OokException("Test column not placed.");
                                }
                                n++; One(doc, code, col, name, keep, shown);
                                if (keep) { tg.Assimilate(); row++; } else tg.RollBack();
                            }
                            catch (Refused ex) { string k = code + ": " + ex.Message; refused[k] = refused.TryGetValue(k, out var q) ? q + 1 : 1; }
                            catch (Exception ex) { if (!(ex is OokException)) Log.Write(ex.ToString()); Bad(name + ": " + ex.Message); }
                            finally { if (tg != null && tg.HasStarted() && !tg.HasEnded()) tg.RollBack(); tg?.Dispose(); Flow.Warnings.Clear(); }
                        }
                    }
                    if (keep) all.Assimilate();
                }
                catch (Exception ex) { Log.Write(ex.ToString()); Bad("broken: " + ex.Message); }
                finally { if (all.HasStarted() && !all.HasEnded()) all.RollBack(); Flow.Quiet = quiet; Flow.Warnings.Clear(); }
            foreach (var kv in refused) Say($"not suitable ×{kv.Value}: {kv.Key}");
            Say($"done: {ok} good, {bad} bad, {n} tried, {time.Elapsed.TotalMinutes:0.0} min");

            void One(Document d, string code, FamilyInstance col, string name, bool stay, HashSet<string> kinds)
            {
                var type = (BaseNode)Registry.Types[BaseNode.Prefix + code]; var m = new List<Element> { col }; BaseCtx c; try { c = (BaseCtx)type.Analyze(d, m); } catch (OokException ex) { throw new Refused(ex.Message); }
                if (arg.Contains("shots")) { Ook.Steel.Core.UI.UiShots.Sides(d, type, c, Path.Combine(Path.GetDirectoryName(Log.PathName), "ui-shots"), Bad); return; }   // the window only
                if (stay && !kinds.Add(code + c.C.S)) throw new Refused("shown already");
                double was = ColumnBottom.Level(col), vol = Volume(col); double? top = c.Concrete?.get_BoundingBox(null)?.Max.Z; var errs = new List<string>(); if (c.Concrete == null) errs.Add("the slab was not found");
                var p = AutoSize.Defaults(type, d, c); var weak = type.Evaluate(c, p).Where(k => k.Level >= Severity.Warning).Select(k => k.Text).ToList(); Flow.Warnings.Clear();
                var rec = Flow.Run(d, type, m, p, null, type.Title); errs.AddRange(Verify(d, rec, "build")); Place("build"); if (stay) Samples.Show(d, code + " " + Shaped(c.C.S), type.Title, rec, new[] { col, c.Concrete }); string notes = string.Join(" ¦ ", Flow.Warnings.Distinct());
                if (!stay)
                {
                    // analysed again as Edit does it: the concrete and the old lower end are found although the column is shorter
                    var c2 = (BaseCtx)type.Analyze(d, m); if (Math.Abs(U.Mm(c2.O.Z - c.O.Z)) > 0.1 || Math.Abs(c2.Now - c.Now) > 0.1) errs.Add($"after the build another level is read: {U.F(U.Mm(c2.O.Z - c.O.Z))}, {U.F(c2.Now)} / {U.F(c.Now)}");
                    if (BaseRules.Fields(code, c).Any(f => f.Key == "key"))
                    {
                        var q = new ParamSet(rec.Params); q.Set("key", true); q.Set("cage", true); q.Set("cg2", true); type.Evaluate(c, q); rec = Flow.Run(d, type, m, q, rec, type.Title); errs.AddRange(Verify(d, rec, "with key and cage")); Place("rebuild");
                    }
                    // round tube: every shape of the plate, chosen in the window
                    if (BaseRules.Fields(code, c).Any(f => f.Key == "psh")) foreach (var (nk, sh) in new[] { (2, ""), (1, ""), (1, "Octagonal"), (1, "Square"), (0, "Round"), (0, "Octagonal"), (0, "Square") })
                    {
                        string stage = Builder.Numbers[nk] + " " + sh; var rule = new ConnTemplate { Kind = type.Kind, Name = "", Values = new ParamSet(p) { ["nk"] = Builder.Numbers[nk] }, Auto = new HashSet<string>(BaseRules.Fields(code, c).Where(f => f.Kind == FieldKind.Number || f.Key == "psh" && sh == "").Select(f => f.Key)) };
                        if (sh != "") rule.Values["psh"] = sh; var q = AutoSize.Resolve(rule, type, d, c); q.Remove(Templates.Key); type.Evaluate(c, q);
                        if (Check.Blocking(type.Evaluate(c, q), q) is Check no) { if (c.C.H > 200) errs.Add(stage + ": " + no.Text); continue; }   // 8 anchors do not fit round a thin post
                        rec = Flow.Run(d, type, m, q, rec, type.Title); errs.AddRange(Verify(d, rec, stage)); Place(stage);
                        var bp = rec.Parts.Select(d.GetElement).OfType<FamilyInstance>().First(f => f.get_Parameter(ShopParams.RoleGuid)?.AsString() == PartRole.End); bool disc = sh == "" || sh == "Round"; string size = bp.get_Parameter(ShopParams.SizeGuid)?.AsString() ?? "";
                        if (RoundPlateFamily.Is(bp) != disc || size.Contains("Ø") != disc) errs.Add($"{stage}: plate {bp.Symbol.FamilyName}, size '{size}'"); else if (disc) Say($"{name} {stage}: {bp.Symbol.FamilyName}, {size}, {bp.get_Parameter(ShopParams.MassGuid)?.AsValueString()}");
                    }
                    // at the edge of the foundation, towards every side in turn
                    if (BaseRules.Fields(code, c).Any(f => f.Key == "edge")) foreach (var side in c.EdgePlan().Names)
                    {
                        var rule = new ConnTemplate { Kind = type.Kind, Name = "", Values = new ParamSet(p) { ["face"] = side, ["edge"] = "1" }, Auto = new HashSet<string>(BaseRules.Fields(code, c).Where(f => f.Kind == FieldKind.Number).Select(f => f.Key)) };
                        var q = AutoSize.Resolve(rule, type, d, c); q.Remove(Templates.Key); if (Check.Blocking(type.Evaluate(c, q), q) is Check no) { errs.Add("edge " + side + ": " + no.Text); continue; } rec = Flow.Run(d, type, m, q, rec, type.Title); errs.AddRange(Verify(d, rec, "edge " + side)); Place("edge " + side);
                    }
                    // one angle on every side in turn (V3 with its tick), as chosen in the window
                    if (code == "V3" || code == "V4") foreach (var side in c.Plan().Names)
                    {
                        var rule = new ConnTemplate { Kind = type.Kind, Name = "", Values = new ParamSet(p) { ["face"] = side, ["one"] = "1" }, Auto = new HashSet<string>(BaseRules.Fields(code, c).Where(f => f.Kind == FieldKind.Number).Select(f => f.Key)) };
                        var q = AutoSize.Resolve(rule, type, d, c); q.Remove(Templates.Key); type.Evaluate(c, q); rec = Flow.Run(d, type, m, q, rec, type.Title); errs.AddRange(Verify(d, rec, "side " + side)); Place("side " + side);
                    }
                    if (Check.Blocking(type.Evaluate((BaseCtx)type.Analyze(d, m), rec.Params), rec.Params) is Check e) errs.Add("check after the build: " + e.Text);
                    var parts = rec.Parts.ToList(); using (var t = new Transaction(d, "delete")) { SelfTest.Quiet(t); t.Start(); type.Restore(d, rec); Flow.DeleteParts(d, rec); if (t.Commit() != TransactionStatus.Committed) errs.Add("not deleted"); }
                    if (parts.Any(i => d.GetElement(i) != null)) errs.Add("parts left after deleting"); if (Math.Abs(U.Mm(ColumnBottom.Level(col) - was)) > 0.05 || Math.Abs(Volume(col) - vol) > 1e-6) errs.Add("the column is not as before");
                }
                string info = weak.Count > 0 ? " | auto sizes: " + string.Join(" | ", weak) : ""; if (notes != "") info += " | notes: " + notes;
                if (errs.Count > 0) Bad(name + ": " + string.Join(" | ", errs.Distinct().Take(8)) + info); else { ok++; Say("OK " + name + info); }

                // a column at 3° leans over the leg of its weld by less than half a millimetre: Revit counts that as an overlap
                IEnumerable<string> Verify(Document q, ConnectionRecord r, string stage) => SelfTest.Verify(q, r, stage).Where(e => !(c.Leans && e.Contains(" overlaps ") && e.Contains("Weld") && e.Contains(Ids.Value(col.Id).ToString()) && Volume3(e) < 6 * (c.C.H + c.C.B)));
                double Volume3(string e) { var v = System.Text.RegularExpressions.Regex.Match(e, @"by ([\d.,]+) mm³"); return v.Success && U.TryParse(v.Groups[1].Value, out var x) ? x : 1e9; }
                void Place(string stage)
                {
                    var l = BaseRules.Of(code, c, rec.Params).Make(); if (l.Bottom is double z && Math.Abs(U.Mm(ColumnBottom.Level(col) - c.O.Z) - z) > 0.5) errs.Add(stage + ": lower end at the wrong level");
                    if (rec.Params.B("grout") && !rec.Parts.Any(i => d.GetElement(i) is Autodesk.Revit.DB.Floor)) errs.Add(stage + ": the grout is no floor");
                    if (top is double old && Math.Abs(U.Mm(c.Concrete.get_BoundingBox(null).Max.Z - old)) > 0.1) errs.Add(stage + ": the concrete has moved");
                    if (Volume(col) > vol + 1e-6 && !(c.Leans && code == "V1")) errs.Add(stage + ": the column has grown");
                }
            }
        }
        /// <summary>Leans a column about its foot by so many degrees, toward the direction az (degrees in plan).</summary>
        static void Lean(Document doc, FamilyInstance col, double deg, double az)
        {
            var bb = col.get_BoundingBox(null); var foot = ((LocationPoint)col.Location).Point; double a = az * Math.PI / 180, h = bb.Max.Z - bb.Min.Z; foot = new XYZ(foot.X, foot.Y, bb.Min.Z);
            var p = col.get_Parameter(BuiltInParameter.SLANTED_COLUMN_TYPE_PARAM); if (p == null || p.IsReadOnly) throw new OokException("this column cannot lean"); p.Set((int)SlantedOrVerticalColumnType.CT_EndPoint); doc.Regenerate();
            ((LocationCurve)col.Location).Curve = Line.CreateBound(foot, foot + new XYZ(Math.Cos(a), Math.Sin(a), 0) * (h * Math.Tan(deg * Math.PI / 180)) + XYZ.BasisZ * h); doc.Regenerate();
        }
        sealed class Refused : OokException { public Refused(string m) : base(m) { } }
        static double Volume(Element e) => GeoUtil.Solids(e).Sum(s => s.Volume);

        static ElementId Slab(Document doc) => new FilteredElementCollector(doc).OfClass(typeof(FloorType)).Cast<FloorType>().Where(t => t.Category != null && Ids.Value(t.Category.Id) == (long)BuiltInCategory.OST_Floors && t.GetCompoundStructure() != null)
            .OrderBy(t => Math.Abs(U.Mm(t.GetCompoundStructure().GetWidth()) - 300)).First().Id;
        static void Floor(Document doc, ElementId type, Level level, XYZ mid, XYZ x)
        {
            double r = U.Ft(700); var y = XYZ.BasisZ.CrossProduct(x); var m = new XYZ(mid.X, mid.Y, level.Elevation); var q = new[] { m - x * r - y * r, m + x * r - y * r, m + x * r + y * r, m - x * r + y * r }; var loop = new CurveLoop();
            for (int i = 0; i < 4; i++) loop.Append(Line.CreateBound(q[i], q[(i + 1) % 4])); Autodesk.Revit.DB.Floor.Create(doc, new List<CurveLoop> { loop }, type, level.Id); doc.Regenerate();
        }

        /// <summary>Of every steel column family in the project the types nearest to these sizes.</summary>
        static string Shaped(Shape s) => s == Shape.I ? "I section" : s == Shape.U ? "channel" : s == Shape.Q ? "square tube" : "round tube";
        /// <summary>A slab deep enough for every anchor.</summary>
        static ElementId Thick(Document doc, ElementId from)
        {
            const string name = "Ook sample slab 1000"; var old = new FilteredElementCollector(doc).OfClass(typeof(FloorType)).FirstOrDefault(t => t.Name == name); if (old != null) return old.Id;
            using (var t = new Transaction(doc, "sample slab")) { SelfTest.Quiet(t); t.Start(); var ft = (FloorType)((FloorType)doc.GetElement(from)).Duplicate(name); var cs = ft.GetCompoundStructure(); var ls = cs.GetLayers(); int i = Enumerable.Range(0, ls.Count).OrderByDescending(k => ls[k].Width).First(); cs.SetLayerWidth(i, ls[i].Width + U.Ft(1000) - cs.GetWidth()); ft.SetCompoundStructure(cs); t.Commit(); return ft.Id; }
        }
        static double Size(FamilySymbol s) { var m = System.Text.RegularExpressions.Regex.Match(s.Name, @"\d+([.,]\d+)?"); double v = m.Success ? double.Parse(m.Value.Replace(',', '.'), System.Globalization.CultureInfo.InvariantCulture) : 0; return v < 41 ? v * 10 : v; }
        static List<FamilySymbol> Sections(Document doc, List<double> sizes)
        {
            var res = new List<FamilySymbol>();
            foreach (var f in new FilteredElementCollector(doc).OfClass(typeof(FamilySymbol)).OfCategory(BuiltInCategory.OST_StructuralColumns).Cast<FamilySymbol>().GroupBy(s => s.Family.Id))
            {
                var mat = f.First().Family.StructuralMaterialType; if (mat == StructuralMaterialType.Concrete || mat == StructuralMaterialType.PrecastConcrete || mat == StructuralMaterialType.Wood) continue;
                res.AddRange(sizes.Select(z => f.OrderBy(s => Math.Abs(Size(s) - z)).First()).GroupBy(s => s.Id).Select(g => g.First()));
            }
            return res;
        }
    }
}
