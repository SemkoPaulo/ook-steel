using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Autodesk.Revit.DB;
using Ook.Steel.Core.Geometry;

namespace Ook.Steel.Core.Families
{
    /// <summary>
    /// Round plate (Pavel 2027-01-01: base plates with 8 anchors and cap plates of round columns are round). Made from the embedded plate family, so types, shared
    /// parameters, material and category are the same and schedules, colours and ship marks take it like any other plate; only the solid is a disc round the
    /// origin. "Part Length" is the diameter, "Part Width" follows it. The diameter is a labelled dimension; where Revit does not take that, a family with the
    /// diameter built in is made ("… D1000"). Built on first use, kept beside the weld family.
    /// </summary>
    public static class RoundPlateFamily
    {
        public const string Prefix = "Round Plate (EN 10029)";
        public static bool Is(string familyName) => familyName != null && familyName.StartsWith(Prefix, StringComparison.Ordinal);
        public static bool Is(Element e) => Is((e as FamilyInstance)?.Symbol?.FamilyName);
        static string Fixed(double d) => Prefix + " D" + U.F(Math.Round(d, 2));
        static string PathOf(string name) => Path.Combine(Path.GetDirectoryName(WeldFamily.CachePath), "round1", name + ".rfa");

        static bool _failed;   // one try per session
        /// <summary>The family for a plate of diameter d, mm. OUTSIDE a transaction.</summary>
        public static void Ensure(Document doc, double d)
        {
            if (Find(doc, d) != null) return;
            if (!_failed)
                try { if (Load(doc, Prefix, 0) != null) return; }
                catch (Exception ex) { Log.Write("Round plate with a free diameter, a fixed one is used: " + ex.Message); }
            _failed = true;
            if (Load(doc, Fixed(d), d) == null) throw new OokException("Could not load the round plate family.");
        }
        static Family Load(Document doc, string name, double d)
        {
            var path = PathOf(name); return FamilyService.LoadBuilt(doc, path, "Load round plate family", () => FamilyService.Find(doc, new[] { name }), () => Build(doc, path, d));
        }
        public static Family Find(Document doc, double d) => FamilyService.Find(doc, new[] { Prefix, Fixed(d) });

        static List<Solid> Shape(Element form, bool refs = false) => Native.Keep(form.get_Geometry(new Options { ComputeReferences = refs })).OfType<Solid>().Where(s => s.Volume > 1e-9).ToList();

        /// <param name="d">diameter built in, mm; 0: free</param>
        static void Build(Document doc, string path, double d)
        {
            Log.Write("Building round plate family " + Path.GetFileName(path)); var part = path + ".part.rfa";
            var fd = doc.Application.OpenDocumentFile(FamilyService.ExtractBase("Plate.rfa", "OOK_PlateBase_"));
            try
            {
                using (var t = new Transaction(fd, "Round plate"))
                {
                    SelfTest.Quiet(t); t.Start(); var fm = fd.FamilyManager;
                    var old = new FilteredElementCollector(fd).OfClass(typeof(GenericForm)).Cast<GenericForm>().ToList();
                    var mat = old.Where(g => g.IsSolid).Select(g => g.get_Parameter(BuiltInParameter.MATERIAL_ID_PARAM)).Where(q => q != null).Select(q => fm.GetAssociatedFamilyParameter(q)).FirstOrDefault(q => q != null);
                    fd.Delete(old.Select(g => g.Id).ToList());
                    // the corner cuts have nothing to cut any more; one that a formula still needs goes in a later round
                    for (int round = 0; round < 3; round++)
                        foreach (var q in fm.Parameters.Cast<FamilyParameter>().Where(q => q.Definition.Name.StartsWith("Corner Cut", StringComparison.Ordinal)).ToList())
                            using (var st = new SubTransaction(fd))
                                try { st.Start(); fm.RemoveParameter(q); st.Commit(); } catch (Exception) { if (st.HasStarted() && !st.HasEnded()) st.RollBack(); }
                    var pl = ParamNames.Get(fm, ParamNames.PlateLength) ?? throw new OokException("no length parameter"); var pw = ParamNames.Get(fm, ParamNames.PlateWidth) ?? throw new OokException("no width parameter");
                    var th = fm.get_Parameter(FamilyService.ThicknessGuid) ?? throw new OokException("no thickness parameter");
                    double start = d > 0 ? d : 400;
                    if (d > 0) fm.SetFormula(pl, U.F(d) + " mm"); else fm.Set(pl, U.Ft(start));
                    fm.SetFormula(pw, pl.Definition.Name);

                    var plane = SketchPlane.Create(fd, Plane.CreateByNormalAndOrigin(XYZ.BasisZ, XYZ.Zero)); double r = U.Ft(start / 2);
                    Extrusion Disc(bool whole)
                    {
                        var loop = new CurveArray(); int n = whole ? 1 : 2;
                        for (int i = 0; i < n; i++) loop.Append(Arc.Create(XYZ.Zero, r, i * 2 * Math.PI / n, (i + 1) * 2 * Math.PI / n, XYZ.BasisX, XYZ.BasisY));
                        var prof = new CurveArrArray(); prof.Append(loop); var x = fd.FamilyCreate.NewExtrusion(true, prof, plane, U.Ft(20)); x.StartOffset = 0;
                        fm.AssociateElementParameterToFamilyParameter(x.get_Parameter(BuiltInParameter.EXTRUSION_END_PARAM), th);
                        if (mat != null) fm.AssociateElementParameterToFamilyParameter(x.get_Parameter(BuiltInParameter.MATERIAL_ID_PARAM), mat);
                        fd.Regenerate(); return x;
                    }
                    bool Right(Element form, double dia)
                    {
                        double want = Math.PI * Math.Pow(U.Ft(dia / 2), 2) * (fm.CurrentType.AsDouble(th) ?? 0), got = Shape(form).Sum(s => s.Volume); return want > 0 && Math.Abs(got / want - 1) < 1e-3;
                    }
                    if (d > 0) { if (!Right(Disc(false), d)) throw new OokException("the disc has wrong sizes"); }
                    else if (!Free()) throw new OokException("the diameter cannot be driven by a parameter");

                    bool Free()
                    {
                        var view = new FilteredElementCollector(fd).OfClass(typeof(ViewPlan)).Cast<ViewPlan>().FirstOrDefault(v => !v.IsTemplate) ?? throw new OokException("no plan view in the family");
                        foreach (bool whole in new[] { true, false })
                            foreach (bool sketch in new[] { true, false })
                                using (var st = new SubTransaction(fd))
                                {
                                    string way = (whole ? "one circle" : "two arcs") + ", " + (sketch ? "sketch" : "edges");
                                    try
                                    {
                                        st.Start(); var form = Disc(whole);
                                        var arcs = sketch ? form.Sketch.Profile.Cast<CurveArray>().SelectMany(a => a.Cast<Curve>()).Select(c => c.Reference).ToList()
                                            : Shape(form, true).SelectMany(s => s.Edges.Cast<Edge>()).Where(e => e.AsCurve() is Arc a && Math.Abs(a.Center.Z) < 1e-6).Select(e => e.Reference).ToList();
                                        if (arcs.Count == 0 || arcs.Any(a => a == null)) throw new OokException("no references");
                                        for (int i = 0; i < arcs.Count; i++) { double f = (2 * i + 1) * Math.PI / arcs.Count + 0.3; fd.FamilyCreate.NewDiameterDimension(view, arcs[i], new XYZ(r * Math.Cos(f), r * Math.Sin(f), 0)).FamilyLabel = pl; }
                                        foreach (double dia in new[] { 1000.0, 150, 674.25, 400 })
                                        {
                                            fm.Set(pl, U.Ft(dia)); fd.Regenerate(); if (!Right(form, dia)) throw new OokException($"the disc does not follow the diameter {U.F(dia)}");
                                            var bb = form.get_BoundingBox(null); if (Math.Abs(U.Mm(bb.Min.X + bb.Max.X)) > 0.5 || Math.Abs(U.Mm(bb.Min.Y + bb.Max.Y)) > 0.5) throw new OokException("the disc moves off the origin");
                                        }
                                        st.Commit(); Log.Write("Round plate: diameter by " + way); return true;
                                    }
                                    catch (Exception ex) { Log.Write($"Round plate, {way}: {ex.Message}"); if (st.HasStarted() && !st.HasEnded()) st.RollBack(); }
                                }
                        return false;
                    }
                    if (t.Commit() != TransactionStatus.Committed) throw new OokException("Revit did not accept the family.");
                }
                Directory.CreateDirectory(Path.GetDirectoryName(path));
                fd.SaveAs(part, new SaveAsOptions { OverwriteExistingFile = true, MaximumBackups = 1 }); fd.Close(false); fd = null;
                File.Move(part, path);   // a power cut never leaves half a family under the final name
                Log.Write("Round plate family saved to " + path);
            }
            finally { try { fd?.Close(false); } catch (Exception ex) { Log.Write("Round plate family not closed: " + ex.Message); } }
        }
    }
}
