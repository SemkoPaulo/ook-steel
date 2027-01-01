using System;
using System.Collections.Generic;
using System.Linq;
using Autodesk.Revit.DB;
using Ook.Steel.Core;
using Ook.Steel.Core.Families;
using Ook.Steel.Core.Geometry;
using Ook.Steel.Core.Storage;
using Ook.Steel.Core.UI;
using P3 = Ook.Steel.Core.UI.Iso.P3;
using Sketch = Ook.Steel.Core.UI.Sketch;

namespace Ook.Steel.ColumnBase
{
    /// <summary>All bases B1–B7 and V1–V6: one builder that puts the parts list of BaseLayout into the model.</summary>
    public class BaseNode : IConnectionType, IDimViews, IMemberViews, ISwitchViews
    {
        public const string Prefix = "ColumnBase.";
        public readonly string Code;
        public BaseNode(string code, string title, string description) { Code = code; Title = title; Description = description; }

        public string Kind => Prefix + Code;
        public string Title { get; }
        public string Description { get; }
        public Sketch Preview => BaseCards.Of(Code, Shape.I);
        public Sketch PreviewFor(object ctx) => BaseCards.Of(Code, (ctx as BaseData)?.C.S ?? Shape.I);
        public bool ChannelBeams => false;
        public IList<(string name, Sketch sketch)> DimViews => BaseSketches.Of(Code, null);
        public IList<(string name, Sketch sketch)> DimViewsFor(object ctx) => BaseSketches.Of(Code, ctx as BaseData);
        public IList<(string name, Sketch sketch)> DimViewsFor(object ctx, ParamSet p) => BaseSketches.Of(Code, ctx as BaseData, p);
        public IList<(string prompt, BuiltInCategory cat)> MemberPrompts => new List<(string, BuiltInCategory)> { ("Click the column or the post", BuiltInCategory.OST_StructuralColumns) };

        public object Analyze(Document doc, IList<Element> members) => BaseCtx.Of(doc, members, Code);
        public ParamSet Defaults(Document doc, object ctx) => BaseRules.Defaults(Code, (BaseCtx)ctx);
        public List<FieldDef> Fields(Document doc, object ctx) => BaseRules.Fields(Code, (BaseCtx)ctx);
        public List<Check> Evaluate(object ctx, ParamSet p) => BaseRules.Evaluate(Code, (BaseCtx)ctx, p);

        static bool Angles(string code) => code == "V2" || code == "V3" || code == "V4" || code == "V6";
        static AngleSize Size(string name) => AngleFamily.Parse(name) ?? throw new OokException("Unknown angle size: " + name);

        public void Prepare(Document doc, ParamSet p)
        {
            FamilyService.PrepareStandard(doc, p.B("welds")); CutterFamily.Ensure(doc);
            var sizes = new List<AngleSize>(); if (Angles(Code)) sizes.Add(Size(p.S("angle"))); if (p.B("cage")) sizes.Add(Size(p.S("cgl")));
            if (sizes.Count > 0)
                using (var t = new Transaction(doc, "Load Ook angle families")) { t.Start(); foreach (var k in sizes.Select(a => (a.Equal, a.En)).Distinct()) AngleFamily.Ensure(doc, k.Equal, k.En); t.Commit(); }
            var b = new Builder(Code, new Sec(), p); if (Code != "V1") AnchorFamily.Ensure(doc, b.Dia, b.Drilled);
            if (Builder.Shapes[0] == p.S("psh")) RoundPlateFamily.Ensure(doc, new Builder(Code, new Sec { S = Shape.O }, p).PlateL);
        }

        public Element Build(Document doc, object ctx, ParamSet p, ConnectionRecord rec)
        {
            var c = (BaseCtx)ctx; var b = BaseRules.Of(Code, c, p); var l = b.Make(); var made = new Dictionary<string, Element> { ["col"] = c.Column }; Element main = null; rec.State.Remove(Marks.CageKey);
            if (l.Plates.Count == 0 && l.Angles.Count == 0 && l.Welds.Count == 0 && l.Rings.Count == 0) throw new OokException("Without welds this base has no parts: switch on \"Build welds\".");
            if (l.Bottom is double z) { ColumnBottom.Set(doc, c, c.O.Z + U.Ft(z), rec); c = c.AtEnd(z); }
            void Keep(Element e, string id = null) { rec.Parts.Add(e.Id); if (id != null) made[id] = e; if (main == null) main = e; }
            Element Host(string id) => made.TryGetValue(id, out var e) ? e : throw new OokException("Part not built: " + id);

            foreach (var q in l.Plates)
            {
                var f = new LocalFrame { O = c.Pt(q.O), U = c.Dir(q.U), V = c.Dir(q.V), N = c.Dir(q.N) }; var inside = c.Pt(q.P(q.L / 2, q.W / 2, 0));
                // a plate takes a face parallel to it as its host; radial ribs find none and stand on their own reference plane
                var host = q.Host == null ? null : Host(q.Host); if (host != null && GeoUtil.FaceAt(host, f.N, inside, U.Ft(2000)) == null && GeoUtil.FaceAt(host, -f.N, inside, U.Ft(2000)) == null) host = null;
                var fi = Place.Plate(doc, host, f, q.L, q.W, q.T, inside, 0, q.Round).As(q.Role); Keep(fi, q.Id);
                foreach (var (u, v, cu, cv) in q.Cuts) Place.Chamfer(doc, fi, c.Pt(q.P(u ? q.L : 0, v ? q.W : 0, q.T / 2)), f.U, cu, cv);
            }
            var cage = new List<ElementId>(); var level = l.Angles.Count > 0 ? Place.LevelFor(doc, c.Column, c.O) : null;
            foreach (var a in l.Angles) { var fi = Place.Angle(doc, a, c.Pt(a.Heel), c.Dir(a.Axis), c.Dir(a.DirA), c.Dir(a.DirB), level); Keep(fi, a.Id); if (a.Cage) cage.Add(fi.Id); }
            if (cage.Count > 0) rec.State[Marks.CageKey] = ConnectionStore.Join(cage);
            doc.Regenerate();
            foreach (var a in l.Anchors) Keep(Place.Anchor(doc, Host(a.Host), c.Pt(a.P), XYZ.BasisZ, c.Dir(a.Hook), a.D, b.Kind, a.Grip, a.Above, a.Below, p.B("lock"), b.LevelNut));
            foreach (var o in l.Bolts) { var s = AnchorSizes.All[o.D]; Keep(Place.Bolt(doc, Host(o.Host), c.Pt(o.P), c.Dir(o.N), c.Dir(o.Ref), o.D, o.Grip, Detailing.BoltLength(o.Grip, s.H, s.M, o.D))); }
            foreach (var w in l.Welds) if (Place.Weld(doc, Host(w.Host), c.Pt(w.Start), c.Dir(w.Dir), c.Dir(w.N), c.Dir(w.Side), w.Len, w.Leg, w.Site) is FamilyInstance fw) Keep(fw);
            foreach (var r in l.Rings)
                if (Place.WeldRing(doc, Host(r.Host), c.Pt(r.C), XYZ.BasisZ, c.X, 2 * Math.PI, r.R, r.Leg, r.Site) is FamilyInstance fr) Keep(fr); else Flow.Warnings.Add("The weld round the tube was not built: its family is missing");
            if (l.Grout != null && Grout(doc, c, b, l) is Element g) Keep(g);
            return main;
        }

        public void Restore(Document doc, ConnectionRecord rec) => ColumnBottom.Restore(doc, rec);

        // ---------------- grout ----------------
        /// <summary>Grout under the base plate: a floor of a type "Grout 50" (Pavel 2027-01-01), open round the anchors and the shear key. It is no steel part.</summary>
        static Element Grout(Document doc, BaseCtx c, Builder b, Layout l)
        {
            var look = new SolidOptions(Material(doc), ElementId.InvalidElementId);
            Solid Prism(IList<XYZ> pts, double h) { var loop = new CurveLoop(); for (int i = 0; i < pts.Count; i++) loop.Append(Line.CreateBound(pts[i], pts[(i + 1) % pts.Count])); return GeometryCreationUtilities.CreateExtrusionGeometry(new List<CurveLoop> { loop }, XYZ.BasisZ, U.Ft(h), look); }
            Solid Box(double x0, double x1, double y0, double y1) => Prism(new[] { c.Pt(new P3(x0, y0, 0)), c.Pt(new P3(x1, y0, 0)), c.Pt(new P3(x1, y1, 0)), c.Pt(new P3(x0, y1, 0)) }, l.GroutT);
            Solid Disc(P3 at, double rad) { var m = c.Pt(at); var loop = new CurveLoop(); foreach (var k in new[] { 0, 1 }) loop.Append(Arc.Create(m, U.Ft(rad), k * Math.PI, (k + 1) * Math.PI, XYZ.BasisX, XYZ.BasisY)); return GeometryCreationUtilities.CreateExtrusionGeometry(new List<CurveLoop> { loop }, XYZ.BasisZ, U.Ft(l.GroutT), look); }
            var s = l.Round ? Disc(new P3((l.Grout[0] + l.Grout[2]) / 2, (l.Grout[1] + l.Grout[5]) / 2, 0), (l.Grout[2] - l.Grout[0]) / 2) : Prism(Enumerable.Range(0, l.Grout.Length / 2).Select(i => c.Pt(new P3(l.Grout[2 * i], l.Grout[2 * i + 1], 0))).ToList(), l.GroutT);
            var holes = new List<Solid>(); double r = b.LevelNut ? b.An.Plate / 2 + 0.5 : b.Hole / 2;
            foreach (var (x, y) in l.At)
                if (b.LevelNut) holes.Add(Box(x - r, x + r, y - r, y + r));
                else holes.Add(Disc(new P3(x, y, 0), r));
            if (l.Plates.Any(q => q.Id == "key0")) { double k = b.P.D("keyw") / 2 + b.Kr + 1; holes.Add(Box(-k, k, -k, k)); }
            foreach (var h in holes)
                try { s = Native.Keep(BooleanOperationsUtils.ExecuteBooleanOperation(s, h, BooleanOperationsType.Difference)) ?? s; } catch (Exception ex) { Log.Write("Grout hole: " + ex.Message); }
            using (var st = new SubTransaction(doc))
                try { st.Start(); var f = GroutFloor(doc, c, s, l.GroutT); st.Commit(); return f; }
                catch (Exception ex) { Log.Write("Grout as a floor: " + ex.Message); if (st.HasStarted() && !st.HasEnded()) st.RollBack(); }
            var ds = DirectShape.CreateElement(doc, new ElementId(BuiltInCategory.OST_GenericModel)); ds.ApplicationId = "Ook Steel"; ds.Name = "Grout";
            ds.SetShape(new List<GeometryObject> { s }); return ds;
        }
        /// <summary>The grout as a floor: its outline and openings are the edges of the top of the solid.</summary>
        static Floor GroutFloor(Document doc, BaseCtx c, Solid s, double t)
        {
            var loops = s.Faces.OfType<PlanarFace>().Where(f => f.FaceNormal.Z > 0.999).SelectMany(f => f.GetEdgesAsCurveLoops()).ToList(); double top = c.O.Z + U.Ft(t); var level = Place.LevelFor(doc, c.Column, c.O);
            var fl = Floor.Create(doc, loops, GroutType(doc, t), level.Id); doc.Regenerate(); var off = fl.get_Parameter(BuiltInParameter.FLOOR_HEIGHTABOVELEVEL_PARAM);
            double At() => fl.get_BoundingBox(null)?.Max.Z ?? throw new OokException("no geometry");
            off.Set(off.AsDouble() + top - At()); foreach (var k in new[] { BuiltInParameter.WALL_ATTR_ROOM_BOUNDING, BuiltInParameter.FLOOR_PARAM_IS_STRUCTURAL }) if (fl.get_Parameter(k) is Parameter q && !q.IsReadOnly) q.Set(0); doc.Regenerate();
            double vol = GeoUtil.Solids(fl).Sum(x => x.Volume); if (Math.Abs(U.Mm(At() - top)) > 0.1 || Math.Abs(vol - s.Volume) > 0.01 * s.Volume) throw new OokException($"top {U.F(U.Mm(At() - top))} mm off, volume {vol / s.Volume:0.000} of the right one");
            return fl;
        }
        /// <summary>Floor type "Grout 50": one layer of this thickness. The texts of the type it is copied from do not belong to it.</summary>
        static ElementId GroutType(Document doc, double t)
        {
            string name = "Grout " + U.F(t); var all = new FilteredElementCollector(doc).OfClass(typeof(FloorType)).Cast<FloorType>().Where(x => !x.IsFoundationSlab && x.GetCompoundStructure() != null).ToList();
            bool Fits(FloorType x) => x.Name.StartsWith(name, StringComparison.Ordinal) && Math.Abs(U.Mm(x.GetCompoundStructure().GetWidth()) - t) < 0.01; if (all.FirstOrDefault(Fits) is FloorType old) return old.Id;
            if (all.Count == 0) throw new OokException("the project has no floor type"); string free = name; for (int i = 2; all.Any(x => x.Name == free); i++) free = name + " (" + i + ")";
            var type = (FloorType)all[0].Duplicate(free); var cs = CompoundStructure.CreateSingleLayerCompoundStructure(MaterialFunctionAssignment.Structure, U.Ft(t), Material(doc)); cs.EndCap = EndCapCondition.NoEndCap; type.SetCompoundStructure(cs);
            foreach (Parameter q in type.Parameters) if (q.StorageType == StorageType.String && !q.IsReadOnly && !string.IsNullOrEmpty(q.AsString()) && q.Id != new ElementId(BuiltInParameter.ALL_MODEL_TYPE_NAME) && q.Id != new ElementId(BuiltInParameter.SYMBOL_NAME_PARAM)) try { q.Set(""); } catch (Exception ex) { Log.Write("Grout type: " + ex.Message); }
            Log.Write("Created floor type " + free); return type.Id;
        }
        static ElementId Material(Document doc)
        {
            const string name = "Grout"; var old = new FilteredElementCollector(doc).OfClass(typeof(Material)).FirstOrDefault(m => m.Name == name); if (old != null) return old.Id;
            try { var id = Autodesk.Revit.DB.Material.Create(doc, name); var m = (Material)doc.GetElement(id); m.Color = new Color(185, 174, 154); m.MaterialClass = "Concrete"; return id; }
            catch (Exception ex) { Log.Write("Grout material: " + ex.Message); return ElementId.InvalidElementId; }
        }
    }
}
