using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Autodesk.Revit.ApplicationServices;
using Autodesk.Revit.DB;

namespace Ook.Steel.Core.Families
{
    /// <summary>
    /// One anchor with its washers, nuts and lower end, after Pavel's block "398" (2026-12-29): the block had one size and four anchors, here one anchor is one
    /// family instance and the plugin sets as many as the base needs. Face based, category Structural Connections, a void for the hole in the plate
    /// (depth "Grip"). Local Z out of the host face, the origin on the anchor axis. One family per diameter: "OOK_Anchor M24" (cast in: square washer, hole
    /// d + 6) and "OOK_Anchor M24 drilled" (round washer, smaller hole).
    /// </summary>
    public static class AnchorFamily
    {
        public const string Prefix = "OOK_Anchor";
        public static bool Is(string familyName) => familyName != null && familyName.StartsWith(Prefix, StringComparison.Ordinal);
        public static bool Is(Element e) => Is((e as FamilyInstance)?.Symbol?.FamilyName);
        public static string Name(int d, bool drilled) => Prefix + " M" + d + (drilled ? " drilled" : "");
        public static bool Drilled(AnchorKind k) => k == AnchorKind.Bonded || k == AnchorKind.Wedge;

        /// <summary>Instance sizes: from the host face up to the top of the rod and down to its lower end (to the upper side of the plate or hook there).</summary>
        public const string Above = "Rod Above", Below = "Rod Below", LevelNut = "Levelling Nut";

        static string PathOf(int d, bool drilled) => Path.Combine(Path.GetDirectoryName(WeldFamily.CachePath), "anchor1", Name(d, drilled) + ".rfa");

        /// <summary>OUTSIDE a transaction.</summary>
        public static Family Ensure(Document doc, int d, bool drilled)
        {
            string name = Name(d, drilled); var f = FamilyService.Find(doc, new[] { name }); if (f != null) return f;
            var path = PathOf(d, drilled);
            return FamilyService.LoadBuilt(doc, path, "Load anchor family", () => FamilyService.Find(doc, new[] { name }), () => Build(doc.Application, path, d, drilled)) ?? throw new OokException("Could not load the anchor family from " + path);
        }

        public static FamilySymbol Type(Document doc, int d, AnchorKind kind)
        {
            var f = FamilyService.Find(doc, new[] { Name(d, Drilled(kind)) }) ?? throw new OokException("Anchor family is not loaded: " + Name(d, Drilled(kind)));
            var s = FamilyService.Symbols(f).FirstOrDefault(x => x.Name == TypeName(kind)) ?? throw new OokException("Anchor family has no type " + TypeName(kind));
            if (!s.IsActive) s.Activate();
            return s;
        }
        static string TypeName(AnchorKind k) => k == AnchorKind.Plate ? "With plate" : k == AnchorKind.Hook ? "Hooked" : k == AnchorKind.Bonded ? "Bonded" : "Wedge";

        /// <summary>Mass of the whole set, kg.</summary>
        public static double Mass(int d, AnchorKind kind, double rod, bool lockNut, bool levelNut)
        {
            var a = AnchorSizes.All[d]; double Nut() => (0.866 * a.S * a.S - Math.PI / 4 * d * d) * a.M; double Round() => Math.PI / 4 * (a.D2 * a.D2 - d * d) * a.H; bool dr = Drilled(kind);
            double v = Math.PI / 4 * d * d * rod + (dr ? Round() : a.Plate * a.Plate * a.PlateT) + Nut() * (lockNut ? 2 : 1);
            if (levelNut) v += Nut() + Round();
            if (kind == AnchorKind.Plate) v += a.End * a.End * a.EndT + Nut();
            if (kind == AnchorKind.Hook) v += Math.PI / 4 * d * d * 4 * d;
            return v * 7.85e-6;
        }

        static void Build(Application app, string path, int d, bool drilled)
        {
            Log.Write("Building anchor family " + Name(d, drilled));
            var a = AnchorSizes.All[d]; double hole = AnchorSizes.Hole(d, drilled); var fd = WeldFamily.NewDoc(app);
            try
            {
                using (var t = new Transaction(fd, "Build anchor"))
                {
                    SelfTest.Quiet(t); t.Start();
                    try { fd.OwnerFamily.FamilyCategory = fd.Settings.Categories.get_Item(BuiltInCategory.OST_StructConnections); }
                    catch (Exception ex) { Log.Write("Could not set Structural Connections category: " + ex.Message); }
                    var voids = fd.OwnerFamily.get_Parameter(BuiltInParameter.FAMILY_ALLOW_CUT_WITH_VOIDS); if (voids != null && !voids.IsReadOnly) voids.Set(1);

                    var fm = fd.FamilyManager; var kinds = drilled ? new[] { AnchorKind.Bonded, AnchorKind.Wedge } : new[] { AnchorKind.Plate, AnchorKind.Hook };
                    if (fm.CurrentType == null) fm.NewType(TypeName(kinds[0])); else if (fm.CurrentType.Name != TypeName(kinds[0])) fm.RenameCurrentType(TypeName(kinds[0]));
                    FamilyParameter Len(string n, bool inst) => fm.AddParameter(n, GroupTypeId.Geometry, SpecTypeId.Length, inst);
                    FamilyParameter Yes(string n, bool inst) => fm.AddParameter(n, GroupTypeId.Geometry, SpecTypeId.Boolean.YesNo, inst);
                    FamilyParameter Formula(string n, string f) { var q = Len(n, true); fm.SetFormula(q, f); return q; }
                    FamilyParameter grip = Len(ParamNames.Grip, true), above = Len(Above, true), below = Len(Below, true), total = Len(ParamNames.BoltLength, true);
                    var mass = fm.AddParameter(ParamNames.BoltMass, GroupTypeId.General, SpecTypeId.Mass, true);
                    FamilyParameter lockNut = Yes(ParamNames.LockNut, true), level = Yes(LevelNut, true), isFirst = Yes(TypeName(kinds[0]), false), isSecond = Yes(TypeName(kinds[1]), false);
                    var mat = fm.AddParameter("Anchor Material", GroupTypeId.Materials, SpecTypeId.Reference.Material, false);
                    var sizes = new (string n, double v)[] { ("d", d), ("s", a.S), ("e", a.E), ("m", a.M), ("h", a.H), ("d2", drilled ? a.D2 : a.Plate), (ParamNames.HoleDiameter, hole) }.Select(x => (p: Len(x.n, false), x.v)).ToList();
                    fm.Set(grip, U.Ft(70)); fm.Set(above, U.Ft(60)); fm.Set(below, U.Ft(500)); fm.Set(total, U.Ft(560)); fm.Set(lockNut, 1); fm.Set(level, 1);

                    var plane = SketchPlane.Create(fd, Plane.CreateByNormalAndOrigin(XYZ.BasisZ, XYZ.Zero));
                    CurveArray Circle(double r) { var c = new CurveArray(); foreach (var k in new[] { 0, 1 }) c.Append(Arc.Create(XYZ.Zero, U.Ft(r), k * Math.PI, (k + 1) * Math.PI, XYZ.BasisX, XYZ.BasisY)); return c; }
                    CurveArray Poly(params double[] xy)
                    {
                        var c = new CurveArray(); int n = xy.Length / 2; XYZ P(int i) => new XYZ(U.Ft(xy[2 * (i % n)]), U.Ft(xy[2 * (i % n) + 1]), 0);
                        for (int i = 0; i < n; i++) c.Append(Line.CreateBound(P(i), P(i + 1))); return c;
                    }
                    CurveArray Rect(double x0, double x1, double y0, double y1) => Poly(x0, y0, x1, y0, x1, y1, x0, y1);
                    CurveArray Hex() => Poly(Enumerable.Range(0, 6).SelectMany(i => new[] { a.E / 2 * Math.Cos(i * Math.PI / 3), a.E / 2 * Math.Sin(i * Math.PI / 3) }).ToArray());
                    // z from z0 to z1 (mm), or from and to family parameters
                    Extrusion Body(bool solid, double z0, double z1, FamilyParameter from, FamilyParameter to, FamilyParameter shown, params CurveArray[] loops)
                    {
                        var prof = new CurveArrArray(); foreach (var l in loops) prof.Append(l);
                        var x = fd.FamilyCreate.NewExtrusion(solid, prof, plane, U.Ft(z1)); x.StartOffset = U.Ft(z0);
                        void Tie(BuiltInParameter b, FamilyParameter q) { if (q != null) fm.AssociateElementParameterToFamilyParameter(x.get_Parameter(b), q); }
                        Tie(BuiltInParameter.EXTRUSION_START_PARAM, from); Tie(BuiltInParameter.EXTRUSION_END_PARAM, to);
                        if (solid) { Tie(BuiltInParameter.MATERIAL_ID_PARAM, mat); Tie(BuiltInParameter.IS_VISIBLE_PARAM, shown); }
                        return x;
                    }
                    string N(double v) => U.F(v) + " mm";
                    // the void first: a void made after the solids would cut them
                    var g0 = Formula("Grip Bottom", $"-1 * {ParamNames.Grip}"); var gv = Formula("Hole Bottom", $"-1 * {ParamNames.Grip} - 1 mm");
                    Body(false, -71, 1, gv, null, null, Circle(hole / 2));
                    double tw = drilled ? a.H : a.PlateT;
                    Body(true, 0, tw, null, null, null, drilled ? Circle(a.D2 / 2) : Rect(-a.Plate / 2, a.Plate / 2, -a.Plate / 2, a.Plate / 2), Circle(d / 2.0 + 0.5));
                    Body(true, tw, tw + a.M, null, null, null, Hex());
                    Body(true, tw + a.M + 0.5, tw + 2 * a.M + 0.5, null, null, lockNut, Hex());
                    var rod0 = Formula("Rod Bottom", $"-1 * {Below}"); Body(true, -500, 60, rod0, above, null, Circle(d / 2.0));
                    if (!drilled)
                    {
                        var l1 = Formula("Levelling 1", $"-1 * {ParamNames.Grip} - {N(a.H)}"); var l2 = Formula("Levelling 2", $"-1 * {ParamNames.Grip} - {N(a.H + a.M)}");
                        Body(true, -70 - a.H, -70, l1, g0, level, Circle(a.D2 / 2), Circle(d / 2.0 + 0.5)); Body(true, -70 - a.H - a.M, -70 - a.H, l2, l1, level, Hex());
                        var e1 = Formula("End 1", $"-1 * {Below} - {N(a.EndT)}"); var e2 = Formula("End 2", $"-1 * {Below} - {N(a.EndT + a.M)}"); var e3 = Formula("End 3", $"-1 * {Below} - {N(a.EndT + a.M + 5)}");
                        Body(true, -500 - a.EndT, -500, e1, rod0, isFirst, Rect(-a.End / 2, a.End / 2, -a.End / 2, a.End / 2)); Body(true, -500 - a.EndT - a.M, -500 - a.EndT, e2, e1, isFirst, Hex());
                        Body(true, -505 - a.EndT - a.M, -500 - a.EndT - a.M, e3, e2, isFirst, Circle(d / 2.0));
                        var k1 = Formula("Hook Bottom", $"-1 * {Below} - {N(d)}"); Body(true, -500 - d, -500, k1, rod0, isSecond, Rect(-d / 2.0, 4 * d, -d / 2.0, d / 2.0));
                    }
                    else
                    {
                        var c1 = Formula("Cone Top", $"-1 * {Below} + {N(1.5 * d)}"); Body(true, -500, -500 + 1.5 * d, rod0, c1, isSecond, Circle(d / 2.0 + 0.8), Circle(d / 2.0));
                    }
                    var m = (Material)fd.GetElement(Material.Create(fd, "Anchor Steel")); m.UseRenderAppearanceForShading = false; m.Color = new Color(48, 50, 54);
                    Shared(fd, fm);
                    foreach (var k in kinds)
                    {
                        if (fm.CurrentType.Name != TypeName(k)) fm.NewType(TypeName(k));
                        foreach (var (p, v) in sizes) fm.Set(p, U.Ft(v));
                        fm.Set(isFirst, k == kinds[0] ? 1 : 0); fm.Set(isSecond, k == kinds[1] ? 1 : 0); fm.Set(mat, m.Id);
                        string norm = drilled ? "ETA of the maker" : "EN ISO 4032", what = (k == AnchorKind.Plate ? "Anchor with plate" : k == AnchorKind.Hook ? "Hooked anchor" : k == AnchorKind.Bonded ? "Bonded anchor" : "Wedge anchor") + " M" + d;
                        foreach (var (g, v) in new[] { (FamilyService.StandardGuid, norm), (FamilyService.NameGuid, what) }) if (fm.get_Parameter(g) is FamilyParameter q) fm.Set(q, v);
                    }
                    DetailLevels.Set(fd);
                    if (t.Commit() != TransactionStatus.Committed) throw new OokException("Revit did not accept the family.");
                }
                Directory.CreateDirectory(Path.GetDirectoryName(path));
                fd.SaveAs(path, new SaveAsOptions { OverwriteExistingFile = true });
            }
            finally { fd.Close(false); }
            Log.Write("Anchor family saved to " + path);
        }

        /// <summary>Standard and Profile Name, the shared parameters that bolt schedules list. Without them the anchor still works.</summary>
        static void Shared(Document fd, FamilyManager fm)
        {
            var app = fd.Application; string old = null, tmp = Path.Combine(Path.GetTempPath(), "OokSteel_anchor_" + Guid.NewGuid().ToString("N") + ".txt");
            try
            {
                old = app.SharedParametersFilename; File.WriteAllText(tmp, ""); app.SharedParametersFilename = tmp;
                var grp = (app.OpenSharedParameterFile() ?? throw new OokException("Shared parameter file could not be opened.")).Groups.Create("Ook");
                foreach (var (g, n) in new[] { (FamilyService.StandardGuid, ParamNames.Standard), (FamilyService.NameGuid, ParamNames.ProfileName) })
                    fm.AddParameter((ExternalDefinition)grp.Definitions.Create(new ExternalDefinitionCreationOptions(n, SpecTypeId.String.Text) { GUID = g }), GroupTypeId.IdentityData, false);
            }
            catch (Exception ex) { Log.Write("Anchor family, shared parameters: " + ex.Message); }
            finally
            {
                try { if (old != null) app.SharedParametersFilename = old; } catch (Exception ex) { Log.Write("Shared parameter file not restored: " + ex.Message); }
                try { File.Delete(tmp); } catch { }
            }
        }
    }
}
