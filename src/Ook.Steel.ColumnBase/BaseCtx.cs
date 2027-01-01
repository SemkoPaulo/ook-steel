using System;
using System.Collections.Generic;
using System.Linq;
using Autodesk.Revit.DB;
using Autodesk.Revit.DB.Structure;
using Ook.Steel.Core;
using Ook.Steel.Core.UI;
using Ook.Steel.Core.Families;
using Ook.Steel.Core.Geometry;
using Ook.Steel.Core.Storage;
using P3 = Ook.Steel.Core.UI.Iso.P3;

namespace Ook.Steel.ColumnBase
{
    /// <summary>The place of a base in the model: the section of the column, its axis, and the concrete found under it.</summary>
    public class BaseCtx : BaseData
    {
        public FamilyInstance Column;
        /// <summary>Middle of the section outline at the top of the concrete; X along the depth of the section, Y across (a channel opens toward +Y).</summary>
        public XYZ O, X, Y;
        /// <summary>Axis of the column, pointing up.</summary>
        public XYZ Axis = XYZ.BasisZ;
        /// <summary>Slope of the axis: how far it runs sideways on one unit of height.</summary>
        XYZ Run => new XYZ(Axis.X / Axis.Z, Axis.Y / Axis.Z, 0);
        /// <summary>The same place with its origin where the axis crosses the level z (mm above the concrete): the end of a leaning column stands in the middle of its plate.</summary>
        public BaseCtx AtEnd(double z) { var r = (BaseCtx)MemberwiseClone(); r.O = O + Run * U.Ft(z); return r; }
        /// <summary>The foundation or floor that was found, and the level of its top; null: none.</summary>
        public Element Concrete;

        public XYZ Pt(P3 p) => O + X * U.Ft(p.X) + Y * U.Ft(p.Y) + XYZ.BasisZ * U.Ft(p.Z);
        public XYZ Dir(P3 d) => (X * d.X + Y * d.Y + XYZ.BasisZ * d.Z).Normalize();

        /// <summary>The foundation is looked for this far above and below the lower end of the column.</summary>
        const double Reach = 500;

        public static BaseCtx Of(Document doc, IList<Element> members, string code)
        {
            if (members.Count != 1) throw new OokException("Select one column.");
            if (!(members[0] is FamilyInstance col) || !Pairs.IsColumn(col)) throw new OokException("Select a structural column or a post (a vertical beam counts as one).");
            BaseCtx c; try { c = Measure.Of(col, "base section", () => Read(col)); } catch (OokException ex) when (!(ex is FixableException)) { throw new FixableException(ex.Message); }   // the same for all types: told to the user
            double low = ColumnBottom.Level(col), drawn = low - U.Ft(ColumnBottom.CutNow(doc, col));   // where it ended before the plugin
            var res = new BaseCtx { Column = col, C = c.C, Name = c.Name, X = c.X, Y = c.Y, Sides = c.Sides, Turn = c.Turn, Axis = c.Axis, Lean = c.Lean };
            // the point of the axis at a level: a leaning column has another one at every height
            XYZ On(double z) { var q = c.O + c.Run * (z - c.O.Z); return new XYZ(q.X, q.Y, 0); }
            var axis = On(drawn); double level = drawn;
            if (code == "V6") { if (Measure.Of(col, "slab beside", () => Beside(doc, res, axis, drawn)) is Found f) { level = f.Z; res.SlabEdge = f.Edge; res.Side0 = f.Side; res.Concrete = f.E; res.SlabT = f.T; } }
            else if (Measure.Of(col, "concrete below", () => Below(doc, res, axis, drawn)) is Found f)
            {
                level = f.Z; res.Concrete = f.E; res.Slab = f.Box; res.SlabT = f.T;
                // V4: the angle goes to the side where the floor runs on, away from the facade
                var sides = c.C.S == Shape.Q ? new[] { 0, 1, 2, 3 } : new[] { 0, 2 }; double Run(int i) => i == 0 ? f.Box[1] : i == 1 ? f.Box[3] : i == 2 ? -f.Box[0] : -f.Box[2];
                int best = sides[0]; foreach (var i in sides) if (Run(i) > Run(best) + 50) best = i; res.Side0 = res.Sides[best];
            }
            axis = On(level); res.O = new XYZ(axis.X, axis.Y, level); res.Now = U.Mm(drawn - level);
            if (BaseRules.Refuse(code, res) is string why) throw new OokException(why);
            if (code != "V6" && ColumnBottom.Fixed(col) is string stop) throw new FixableException(stop);
            return res;
        }

        /// <summary>Section and directions, without the place in height.</summary>
        static BaseCtx Read(FamilyInstance col)
        {
            var axis = Section.AxisOf(col, out _, out _); if (axis.Z < 0) axis = -axis; double lean = Math.Acos(Math.Min(1, axis.Z)) * 180 / Math.PI;
            if (lean > BaseData.LeanMax + 0.01) throw new FixableException($"The column leans by {U.F(Math.Round(lean, 1))}°: a base is made for up to {U.F(BaseData.LeanMax)}°.");
            var res = new BaseCtx { Axis = axis, Lean = Math.Round(lean, 3), Name = (col.Symbol?.FamilyName ?? "") + " " + col.Symbol?.Name }; var c = res.C = new Sec();
            double Rd(double ft) => Math.Round(U.Mm(ft), 2);
            double d = WeldRingFamily.RoundTubeD(col); XYZ centre;
            if (d > 0)
            {
                var cyl = GeoUtil.Cylinders(col, axis); centre = cyl[0].origin; c.S = Shape.O; c.H = c.B = d; double inner = cyl.Select(x => U.Mm(2 * x.r)).Where(x => x < d - 1).DefaultIfEmpty(0).Max(); c.Wall = Math.Round((d - inner) / 2, 2);
                var tr = col.GetTransform(); var x0 = new[] { tr.BasisX, tr.BasisY, tr.BasisZ }.OrderBy(b => Math.Abs(b.Z)).First(); res.X = new XYZ(x0.X, x0.Y, 0).Normalize(); res.Y = XYZ.BasisZ.CrossProduct(res.X);
            }
            else
            {
                var s = Section.Read(col); res.X = new XYZ(s.D.X, s.D.Y, 0).Normalize(); res.Y = XYZ.BasisZ.CrossProduct(res.X); double wc = (s.WMin + s.WMax) / 2; centre = s.Origin + s.D * ((s.DMin + s.DMax) / 2) + s.W * wc;
                if (s.Channel && (s.BackAtMax ? s.W : -s.W).DotProduct(res.Y) > 0) { res.X = -res.X; res.Y = -res.Y; }   // the back at −Y
                c.H = Rd(s.H); c.B = Rd(s.B); c.Pair = s.Built; double side = res.Y.DotProduct(s.W) > 0 ? 1 : -1;
                if (s.Box) { c.S = Shape.Q; c.Wall = Rd(s.WallT); c.Cr = Rd(s.CornerR); }
                else
                {
                    c.S = s.Channel ? Shape.U : Shape.I; c.Tw = Rd(s.Tw); c.R = Rd(s.Channel ? Math.Max(s.R, s.RootR) : s.R); double a = Rd(side * (s.Web1 - wc)), b = Rd(side * (s.Web2 - wc)); c.Web0 = Math.Min(a, b); c.Web1 = Math.Max(a, b);
                    if (Math.Abs(U.Mm(s.TfMax - s.TfMin)) > 1) throw new FixableException("The two flanges of this section have different thicknesses: not supported.");
                    // thickness at the web face and at the tip (tapered flanges)
                    double tip = s.Channel && s.BackAtMax ? s.WMin : s.WMax, root = s.Channel && s.BackAtMax ? s.Web1 : s.Web2; c.Tf = Rd(s.FlangeTAt(s.D, root)); c.TfTip = Rd(s.FlangeTAt(s.D, tip));
                }
            }
            res.O = centre;
            // the sides are faces of the section, named after the nearest side of the ViewCube; the four stay different at any angle
            res.Turn = Math.Round(Math.Atan2(res.X.Y, res.X.X) * 180 / Math.PI, 2); for (int i = 0; i < 4; i++) res.Sides[i] = SidePlan.NameOf(res.Turn + 90 * i);
            Log.Write($"Base: {res.Name}: {c.S} {U.F(c.H)}x{U.F(c.B)} tf={U.F(c.Tf)}/{U.F(c.TfTip)} tw={U.F(c.Tw)} r={U.F(c.R)} wall={U.F(c.Wall)}/{U.F(c.Cr)} web {U.F(c.Web0)}..{U.F(c.Web1)}{(c.Pair ? " built" : "")}, leans {U.F(Math.Round(lean, 2))}°, +x = {res.Sides[0]}");
            return res;
        }

        // ---------------- concrete ----------------
        sealed class Found { public Element E; public double Z, T, Edge; public double[] Box; public string Side; }

        static bool IsConcrete(Element e, ElementId but)
        {
            if (e.Id == but || e.Category == null) return false; var cat = (BuiltInCategory)Ids.Value(e.Category.Id);
            if (cat == BuiltInCategory.OST_StructuralFoundation || cat == BuiltInCategory.OST_Floors || cat == BuiltInCategory.OST_Walls) return true;
            return e is FamilyInstance f && (f.StructuralMaterialType == StructuralMaterialType.Concrete || f.StructuralMaterialType == StructuralMaterialType.PrecastConcrete);   // pedestals, ground beams
        }

        /// <summary>Level tops of concrete elements near a box, with their outlines (world, feet).</summary>
        static IEnumerable<(Element e, double z, List<XYZ> loop)> Tops(Document doc, XYZ min, XYZ max, ElementId but)
        {
            var cats = new[] { BuiltInCategory.OST_StructuralFoundation, BuiltInCategory.OST_Floors, BuiltInCategory.OST_Walls, BuiltInCategory.OST_StructuralColumns, BuiltInCategory.OST_StructuralFraming };
            foreach (var e in new FilteredElementCollector(doc).WherePasses(new ElementMulticategoryFilter(cats)).WhereElementIsNotElementType().WherePasses(new BoundingBoxIntersectsFilter(new Outline(min, max))).ToList())
            {
                if (!IsConcrete(e, but) || e.DemolishedPhaseId != ElementId.InvalidElementId) continue;
                List<FaceInfo> faces; try { faces = GeoUtil.PlanarFaces(e); } catch (Exception ex) { Log.Write($"Concrete {Ids.Value(e.Id)}: {ex.Message}"); continue; }
                foreach (var f in faces.Where(f => f.Normal.Z > 0.9999 && f.Origin.Z >= min.Z && f.Origin.Z <= max.Z))
                {
                    // the outer loop is the longest one
                    List<XYZ> loop = null; double most = 0;
                    foreach (var cl in f.Face.GetEdgesAsCurveLoops())
                    {
                        double len = cl.GetExactLength(); if (len <= most) continue; most = len;
                        loop = cl.SelectMany(x => { var q = x.Tessellate(); return q.Take(q.Count - 1); }).Select(f.ToWorld.OfPoint).ToList();
                    }
                    if (loop != null && loop.Count > 2) yield return (e, f.Origin.Z, loop);
                }
            }
        }

        /// <summary>Distances from p along d at which a line crosses the outline (feet, sorted).</summary>
        static List<double> Hits(List<XYZ> loop, XYZ p, XYZ d)
        {
            var res = new List<double>();
            for (int i = 0; i < loop.Count; i++)
            {
                XYZ a = loop[i] - p, b = loop[(i + 1) % loop.Count] - p; double sa = d.X * a.Y - d.Y * a.X, sb = d.X * b.Y - d.Y * b.X; if (sa >= 0 == sb >= 0) continue;
                var q = a + (b - a) * (sa / (sa - sb)); res.Add(q.X * d.X + q.Y * d.Y);
            }
            res.Sort(); return res;
        }

        static double Depth(Element e, double z) { var bb = e.get_BoundingBox(null); return bb == null ? 0 : U.Mm(z - bb.Min.Z); }

        /// <summary>Concrete under the axis whose top is nearest to the lower end of the column.</summary>
        static Found Below(Document doc, BaseCtx c, XYZ axis, double z)
        {
            double r = U.Ft(Reach), s = U.Ft(20); Found best = null; double off = double.MaxValue;
            foreach (var (e, top, loop) in Tops(doc, new XYZ(axis.X - s, axis.Y - s, z - r), new XYZ(axis.X + s, axis.Y + s, z + r), c.Column.Id))
            {
                double Run(XYZ d) { var h = Hits(loop, axis, d); return h.Count(x => x > 0) % 2 == 0 ? double.NaN : h.First(x => x > 0); }
                double[] run = { Run(-c.X), Run(c.X), Run(-c.Y), Run(c.Y) }; if (run.Any(double.IsNaN)) continue;   // the axis is not over this face
                double dz = Math.Abs(top - z); if (dz >= off - 1e-6) continue;
                off = dz; best = new Found { E = e, Z = top, T = Depth(e, top), Box = new[] { -U.Mm(run[0]), U.Mm(run[1]), -U.Mm(run[2]), U.Mm(run[3]) } };
            }
            if (best != null) Log.Write($"Base: concrete {Ids.Value(best.E.Id)} at {U.F(U.Mm(best.Z - z))} mm from the lower end, {string.Join(" ", best.Box.Select(x => U.F(Math.Round(x))))}"); else Log.Write("Base: no concrete found under the column");
            return best;
        }

        /// <summary>V6: the lowest floor whose edge runs beside the post.</summary>
        static Found Beside(Document doc, BaseCtx c, XYZ axis, double z)
        {
            const double near = 400; double s = U.Ft(near + Math.Max(c.C.H, c.C.B)), hi = c.Column.get_BoundingBox(null)?.Max.Z ?? z + 10; Found best = null;
            var sides = c.C.S == Shape.Q ? new[] { 0, 1, 2, 3 } : new[] { 0, 2 }; var dirs = new[] { c.X, c.Y, -c.X, -c.Y };
            foreach (var (e, top, loop) in Tops(doc, new XYZ(axis.X - s, axis.Y - s, z - U.Ft(20)), new XYZ(axis.X + s, axis.Y + s, hi - U.Ft(200)), c.Column.Id))
                foreach (var i in sides)
                {
                    var h = Hits(loop, axis, dirs[i]).Where(x => x > 0).ToList(); if (h.Count == 0 || h.Count % 2 == 1) continue;   // the slab lies under the axis or not on this side
                    double edge = U.Mm(h[0]), face = (i % 2 == 0 ? c.C.H : c.C.B) / 2; if (edge < face - 1 || edge > face + near) continue;
                    if (best == null || top < best.Z - 1e-3 || top < best.Z + 1e-3 && edge < best.Edge) best = new Found { E = e, Z = top, T = Depth(e, top), Edge = edge, Side = c.Sides[i] };
                }
            if (best != null) Log.Write($"Base: slab {Ids.Value(best.E.Id)} beside the post on side {best.Side}, edge at {U.F(Math.Round(best.Edge, 1))} mm from the axis");
            return best;
        }
    }

    /// <summary>The lower end of a column: it is shortened from below by the base plate and its grout and gets its length back when the base is deleted. The
    /// column never moves: only its base offset, start or end extension changes, or a void cuts it where a foundation would move with it.</summary>
    internal static class ColumnBottom
    {
        const string Mode = "bot.mode", Cut = "bot.cut";

        /// <summary>Lowest point of the column (feet).</summary>
        public static double Level(Element col) => Measure.Of(col, "bottom", () =>
        {
            double z = double.MaxValue; foreach (var so in GeoUtil.Solids(col)) foreach (Edge e in so.Edges) foreach (var q in e.Tessellate()) z = Math.Min(z, q.Z);
            if (z == double.MaxValue) throw new OokException("Column geometry not found."); return z;
        });

        /// <summary>By how much (mm) a base of this plugin has shortened the column now.</summary>
        public static double CutNow(Document doc, Element col) => ConnectionStore.All(doc).Where(r => r.State.ContainsKey(Mode) && r.Members.Count > 0 && r.Members[0] == col.Id).Select(r => r.State.D(Cut)).FirstOrDefault();

        /// <summary>Reason why the lower end cannot be set, or null.</summary>
        public static string Fixed(FamilyInstance col) =>
            col.get_Parameter(BuiltInParameter.COLUMN_BASE_ATTACHED_PARAM)?.AsInteger() == 1 ? "The column base is attached to another element (Attach Top/Base): detach it first." : null;

        static int LowEnd(Line ln) => ln.GetEndPoint(1).Z < ln.GetEndPoint(0).Z ? 1 : 0;
        static Parameter Ext(FamilyInstance fi, int end) => fi.get_Parameter(end == 0 ? BuiltInParameter.START_EXTENSION : BuiltInParameter.END_EXTENSION);
        /// <summary>How far (mm) the lower end is from level: the height between its highest and lowest corner.</summary>
        static double Skew(Element col)
        {
            var ends = GeoUtil.PlanarFaces(col).Where(f => f.Normal.Z < -0.9).ToList(); if (ends.Count == 0) return 0; double low = ends.Min(f => f.Origin.Z) + U.Ft(150), a = double.MaxValue, b = double.MinValue;
            foreach (var f in ends.Where(f => f.Origin.Z < low)) foreach (var cl in f.Face.GetEdgesAsCurveLoops()) foreach (var q in cl.SelectMany(x => x.Tessellate())) { double z = f.ToWorld.OfPoint(q).Z; a = Math.Min(a, z); b = Math.Max(b, z); }
            return b > a ? U.Mm(b - a) : 0;
        }
        /// <summary>A plate that the column family itself has at its lower end (many ready-made families draw one): how far (mm) it reaches above the lowest point, and its
        /// size in plan; 0: none. It is what stands out of the section near the lower end.</summary>
        static (double high, double l, double b) OwnPlate(BaseCtx c, Element col)
        {
            const double near = 200; double low = Level(col), top = low, x0 = 0, x1 = 0, y0 = 0, y1 = 0;
            foreach (var so in GeoUtil.Solids(col)) foreach (Edge e in so.Edges) foreach (var q in e.Tessellate())
            {
                if (U.Mm(q.Z - low) > near) continue; var d = q - c.O; d -= c.Axis * d.DotProduct(c.Axis); double x = U.Mm(d.DotProduct(c.X)), y = U.Mm(d.DotProduct(c.Y));
                if (Math.Abs(x) < c.C.H / 2 + 3 && Math.Abs(y) < c.C.B / 2 + 3) continue;
                top = Math.Max(top, q.Z); x0 = Math.Min(x0, x); x1 = Math.Max(x1, x); y0 = Math.Min(y0, y); y1 = Math.Max(y1, y);
            }
            return x1 - x0 + y1 - y0 > 0 ? (Math.Max(0.1, U.Mm(top - low)), x1 - x0, y1 - y0) : (0, 0, 0);
        }
        static Parameter Style(Element col) => col.get_Parameter(BuiltInParameter.SLANTED_COLUMN_BASE_CUT_STYLE);
        static Parameter Longer(Element col) => col.get_Parameter(BuiltInParameter.SLANTED_COLUMN_BASE_EXTENSION);
        static double? TopOf(Element e) => e?.get_BoundingBox(null)?.Max.Z;

        /// <summary>Puts the lower end at the level z (feet) and measures the result.</summary>
        public static void Set(Document doc, BaseCtx c, double z, ConnectionRecord rec)
        {
            var col = c.Column; if (Fixed(col) is string why) throw new OokException(why);
            if (ConnectionStore.All(doc).Any(r => r.Id != rec.Id && r.State.ContainsKey(Mode) && r.Members.Count > 0 && r.Members[0] == col.Id)) throw new OokException("This column already has a base.");
            double was = Level(col), delta = z - was; bool leans = c.Lean > 0.03; var own = OwnPlate(c, col); if (own.high == 0 && Math.Abs(U.Mm(delta)) < 0.05 && !(leans && Skew(col) > 0.05)) return;
            double? concrete = TopOf(c.Concrete); string mode; double steep = c.Axis.Z;   // along the axis = height / steep
            void Back() { Restore(doc, rec); }
            if (leans && own.high == 0 && Style(col) is Parameter st && !st.IsReadOnly && st.StorageType == StorageType.Integer)
            {
                // Revit's own level cut of a slanted column (0 square to the axis, 1 level, 2 plumb); the result is measured
                int first = st.AsInteger(), best = first; double least = Skew(col);
                if (first != 1 && least > 0.05) try { if (st.Set(1)) { doc.Regenerate(); double k = Skew(col); if (k < least - 1e-6) { least = k; best = 1; } } } catch (Exception ex) { Log.Write("Cut style: " + ex.Message); }
                if (st.AsInteger() != best) { st.Set(best); doc.Regenerate(); }
                if (best != first) rec.State["bot.style"] = first.ToString();
                Log.Write($"Base: cut style {first} -> {best}, end out of level by {U.F(Math.Round(least, 2))} mm");
            }
            double rest = Math.Max(own.high, leans ? Skew(col) : 0); bool level = rest <= 0.05; if (level) rest = 0; else rest += 5;   // what stands out below the level z is cut by a void
            delta = z - U.Ft(rest) - Level(col);
            bool Slide()   // the base extension of a slanted column: its location line stays as it is
            {
                if (!leans || !(Longer(col) is Parameter lg) || lg.IsReadOnly || lg.StorageType != StorageType.Double) return false;
                double from = lg.AsDouble(), more = delta;
                for (int i = 0; i < 2 && Math.Abs(U.Mm(more)) > 0.05; i++) { if (!lg.Set(lg.AsDouble() - more / steep)) break; doc.Regenerate(); more = z - U.Ft(rest) - Level(col); }
                if (Math.Abs(U.Mm(more)) > 0.3) { lg.Set(from); doc.Regenerate(); Log.Write($"Base: the base extension does not reach the level ({U.F(U.Mm(more))} mm)"); return false; }
                rec.State.Set("bot.ext", from); return true;
            }
            if (Slide()) rec.State[Mode] = mode = "slant";
            else if (col.Location is LocationCurve lc && lc.Curve is Line ln)
            {
                int end = LowEnd(ln); var ext = col.StructuralType != StructuralType.Column ? Ext(col, end) : null; var q = ln.GetEndPoint(end);
                rec.State["bot.end"] = end.ToString(); rec.State.Set("bot.x", q.X); rec.State.Set("bot.y", q.Y); rec.State.Set("bot.z", q.Z);
                if (ext != null)
                {
                    bool join = StructuralFramingUtils.IsJoinAllowedAtEnd(col, end); rec.State.Set("bot.join", join); rec.State.Set("bot.ext", ext.AsDouble());
                    if (join) { StructuralFramingUtils.DisallowJoinAtEnd(col, end); doc.Regenerate(); delta = z - U.Ft(rest) - Level(col); }
                }
                if (ext != null && !ext.IsReadOnly) { mode = "ext"; rec.State[Mode] = mode; ext.Set(ext.AsDouble() - delta / steep); }
                else { mode = "curve"; rec.State[Mode] = mode; var a = ln.GetEndPoint(0); var b = ln.GetEndPoint(1); var up = c.Axis * (delta / steep); lc.Curve = end == 0 ? Line.CreateBound(a + up, b) : Line.CreateBound(a, b + up); }
            }
            else
            {
                var off = col.get_Parameter(BuiltInParameter.FAMILY_BASE_LEVEL_OFFSET_PARAM); if (off == null || off.IsReadOnly) throw new OokException("The base offset of the column cannot be changed.");
                rec.State.Set("bot.off", off.AsDouble()); rec.State[Mode] = mode = "offset"; off.Set(off.AsDouble() + delta);
            }
            doc.Regenerate();
            // an isolated foundation hangs on the lower end of its column: it must stay where it is
            if (concrete is double old && TopOf(c.Concrete) is double now && Math.Abs(U.Mm(now - old)) > 0.1)
            {
                Back(); if (Math.Abs(U.Mm((TopOf(c.Concrete) ?? old) - old)) > 0.1) throw new OokException("The foundation moved with the column and did not come back.");
                if (delta < 0) throw new OokException("The foundation hangs on the lower end of the column: the column cannot be lengthened without moving it.");
                if (!Place.CutByPlane(doc, col, new XYZ(c.O.X, c.O.Y, z), -XYZ.BasisZ, XYZ.BasisX, false)) throw new OokException("The foundation hangs on the lower end of the column, and Revit could not cut the column either.");
                rec.State[Mode] = "void"; doc.Regenerate(); Flow.Warnings.Add("The foundation hangs on the lower end of the column. The column was cut by a void, so that the foundation stays in place");
            }
            else if (!level)
            {
                if (!Place.CutByPlane(doc, col, c.O + (c.Axis * ((z - c.O.Z) / steep)), -XYZ.BasisZ, c.X, false)) throw new OokException(own.high > 0 ? "The column family has a plate of its own at the lower end, and Revit could not cut it off. Switch that plate off in the properties of the column." : "Revit could not cut the lower end of the inclined column level.");
                doc.Regenerate();
            }
            if (leans && Skew(col) > 0.5) throw new OokException("Revit could not cut the lower end of the inclined column level.");
            if (own.high > 0)
            {
                Log.Write($"Base: the column family has its own plate {U.F(Math.Round(own.l))} x {U.F(Math.Round(own.b))} x {U.F(Math.Round(own.high, 1))}: cut off"); if (OwnPlate(c, col).high > 0) throw new OokException("The column family has a plate of its own at the lower end, and Revit could not cut it off. Switch that plate off in the properties of the column.");
                Flow.Warnings.Add($"The column family has a plate of its own at the lower end ({U.F(Math.Round(own.l))} × {U.F(Math.Round(own.b))}): it was cut off");
            }
            double got = Level(col); rec.State.Set(Cut, U.Mm(got - was));
            Log.Write($"Column {Ids.Value(col.Id)} bottom moved {U.F(U.Mm(got - was))} mm ({rec.State[Mode]})");
            if (Math.Abs(U.Mm(got - z)) > 0.5) throw new OokException($"Revit did not set the lower end of the column ({U.F(U.Mm(got - z))} mm off).");
        }

        public static void Restore(Document doc, ConnectionRecord rec)
        {
            if (!rec.State.TryGetValue(Mode, out var mode) || rec.Members.Count < 1 || !(doc.GetElement(rec.Members[0]) is FamilyInstance col)) return;
            int end = rec.State.I("bot.end");
            if (mode == "offset") col.get_Parameter(BuiltInParameter.FAMILY_BASE_LEVEL_OFFSET_PARAM)?.Set(rec.State.D("bot.off"));
            else if (mode == "slant") Longer(col)?.Set(rec.State.D("bot.ext"));
            else if (mode == "ext") { var p = Ext(col, end); if (p != null && !p.IsReadOnly) p.Set(rec.State.D("bot.ext")); }
            else if (mode == "curve" && col.Location is LocationCurve lc)
            {
                var q = new XYZ(rec.State.D("bot.x"), rec.State.D("bot.y"), rec.State.D("bot.z")); lc.Curve = end == 0 ? Line.CreateBound(q, lc.Curve.GetEndPoint(1)) : Line.CreateBound(lc.Curve.GetEndPoint(0), q);
            }   // void: the cutter is deleted with the parts
            if (rec.State.ContainsKey("bot.style")) Style(col)?.Set(rec.State.I("bot.style"));
            if (rec.State.B("bot.join") && !StructuralFramingUtils.IsJoinAllowedAtEnd(col, end)) StructuralFramingUtils.AllowJoinAtEnd(col, end);
            foreach (var k in rec.State.Keys.Where(k => k.StartsWith("bot.", StringComparison.Ordinal)).ToList()) rec.State.Remove(k);
            doc.Regenerate();
        }
    }
}
