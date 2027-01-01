using System;
using System.Collections.Generic;
using System.Linq;
using Autodesk.Revit.DB;
using Ook.Steel.Core;
using Ook.Steel.Core.Families;
using Ook.Steel.Core.Geometry;
using P3 = Ook.Steel.Core.UI.Iso.P3;

namespace Ook.Steel.BeamBeam
{
    /// <summary>A joint read from the model: the members as bars, and the way from the frame of the joint to the model.</summary>
    public class JointCtx : JointData
    {
        /// <summary>The members in the order of the connection; the opposite beam last.</summary>
        public List<Element> E = new List<Element>();

        public static XYZ Pt(Joint j, P3 p) { var q = j.O + j.X * p.X + j.Y * p.Y + j.Z * p.Z; return new XYZ(U.Ft(q.X), U.Ft(q.Y), U.Ft(q.Z)); }
        public static XYZ Dir(Joint j, P3 p) { var q = j.X * p.X + j.Y * p.Y + j.Z * p.Z; return new XYZ(q.X, q.Y, q.Z).Normalize(); }
        static P3 Mm(XYZ p) => new P3(U.Mm(p.X), U.Mm(p.Y), U.Mm(p.Z));
        static P3 V(XYZ p) => new P3(p.X, p.Y, p.Z);

        /// <summary>A member as a bar in model coordinates, mm.</summary>
        public static Bar Read(Element e) => Measure.Of(e, "bar", () => ReadNow(e)).Copy();
        static Bar ReadNow(Element e)
        {
            var fi = e as FamilyInstance ?? throw new OokException("A member is not a family instance."); if (e.Location is LocationCurve lc && !(lc.Curve is Line)) throw new OokException("Curved members are not supported.");
            var axis = Section.AxisOf(e, out var o, out _); var b = new Bar { A = V(axis), Src = e, Name = (fi.Symbol?.FamilyName ?? "") + " " + fi.Symbol?.Name, Post = Pairs.IsColumn(e) }; double d = WeldRingFamily.RoundTubeD(e); XYZ mid;
            if (d > 0)
            {
                mid = GeoUtil.Cylinders(e, axis)[0].origin; b.C = new Sec { S = Shape.O, H = d, B = d }; var t = Math.Abs(axis.Z) < 0.7 ? XYZ.BasisZ : XYZ.BasisX; t = (t - axis * t.DotProduct(axis)).Normalize(); b.D = V(t); b.W = V(axis.CrossProduct(t));
            }
            else
            {
                var s = Section.Read(e); double side = s.Channel && s.BackAtMax ? -1 : 1; b.C = SecRead.Of(s, side); b.D = V(s.D); b.W = V(s.W * side); mid = s.Origin + s.D * ((s.DMin + s.DMax) / 2) + s.W * ((s.WMin + s.WMax) / 2);
                if (s.Box && Math.Abs(s.WallD - s.WallW) > U.Ft(0.3)) b.C.Pair = true;
            }
            mid = mid - axis * (mid - o).DotProduct(axis); b.P = Mm(mid); b.T0 = U.Mm(MemberEnds.Drawn(e, 0)); b.T1 = U.Mm(MemberEnds.Drawn(e, 1)); Log.Write($"Bar {Ids.Value(e.Id)} {b.Name}: {b.C.S} {U.F(b.C.H)}x{U.F(b.C.B)} tf={U.F(b.C.Tf)}/{U.F(b.C.TfTip)} tw={U.F(b.C.Tw)} r={U.F(b.C.R)} wall={U.F(b.C.Wall)}/{U.F(b.C.Cr)}, {U.F(b.T0)}..{U.F(b.T1)}");
            return b;
        }

        /// <summary>The joint of a type between the members (two in any order, or three when it was built with an opposite beam).</summary>
        public static JointCtx Of(Document doc, IList<Element> members, string code)
        {
            if (members.Count < 2) throw new OokException("Select two members that meet."); var a = Read(members[0]); var b = Read(members[1]); var meet = JointRules.MeetOf(code); bool purlin = JointRules.Purlin(code), over = meet == Meet.Over || purlin;
            if (over && JointData.Above(a, b)) (a, b) = (b, a);
            Bar c = members.Count > 2 ? Read(members[2]) : null; var j = new JointCtx(); bool found = false;
            if (c == null && JointRules.Both(code))
            {
                Bar m = a, s = b; if (!over && JointGeo.Main(a, b) is Bar main && main.Src == b.Src) (m, s) = (b, a);
                c = Opposite(doc, m, s, over); found = c != null;
                if (found && Connected(doc, m, c)) { if (code == "G5" || code == "G6" || over) throw new OokException($"The opposite beam {Ids.Value(((Element)c.Src).Id)} already has a connection: delete it first."); c = null; found = false; }
            }
            if (found)
                try { j.Set(code, a, b, c); }
                catch (OokException) when (!over && Fits(code, a, b)) { c = null; found = false; j = new JointCtx(); j.Set(code, a, b, null); }   // the opposite beam does not suit this type: it stays for a joint of its own
            else j.Set(code, a, b, c);
            if (found && Flow.Mass && Ids.Value(((Element)c.Src).Id) is long id && members.All(e => Ids.Value(e.Id) != id) && id < Ids.Value(((Element)j.J.S.Src).Id)) throw new OokException("Built together with beam " + id + " (one connection for both beams).");
            j.E = members.Take(2).ToList(); if (j.J.S2 != null) j.E.Add((Element)j.J.S2.Src); return j;
        }
        static bool Fits(string code, Bar a, Bar b) { try { JointData.Of(code, a, b); return true; } catch (OokException) { return false; } }
        static bool Connected(Document doc, Bar m, Bar c) { var k = Pairs.Connected(doc); ElementId x = ((Element)m.Src).Id, y = ((Element)c.Src).Id; return k.Contains(Pairs.Key(x, y)) || k.Contains(Pairs.Key(y, x)); }

        /// <summary>The beam that comes to the same place from the other side.</summary>
        static Bar Opposite(Document doc, Bar m, Bar s, bool over)
        {
            var e = (Element)m.Src; if (e.get_BoundingBox(null) == null || !(((Element)s.Src).get_BoundingBox(null) is BoundingBoxXYZ bs)) return null; var pad = new XYZ(1, 1, 1) * U.Ft(Pairs.ReachMm + 100); var parts = Measure.Of(doc, "parts", () => Pairs.Parts(doc));
            // near the secondary beam, which is as good as near the joint: the exact test follows
            foreach (var x in new FilteredElementCollector(doc).OfCategory(BuiltInCategory.OST_StructuralFraming).WhereElementIsNotElementType().WherePasses(new BoundingBoxIntersectsFilter(new Outline(bs.Min - pad, bs.Max + pad))).Where(q => q.Id != e.Id && q.Id != ((Element)s.Src).Id && !parts.Contains(Ids.Value(q.Id))))
                try { var c = Read(x); if (JointGeo.Opposite(m, s, c, over)) return c; if (Math.Abs(c.A.Dot(s.A)) > 0.999) Log.Write($"Not the opposite beam of {Ids.Value(((Element)s.Src).Id)}: {Ids.Value(x.Id)} at {U.F(c.P.X)},{U.F(c.P.Y)},{U.F(c.P.Z)} {U.F(c.T0)}..{U.F(c.T1)}; that one at {U.F(s.P.X)},{U.F(s.P.Y)},{U.F(s.P.Z)} {U.F(s.T0)}..{U.F(s.T1)}"); } catch (OokException) { } catch (Exception ex) { Log.Write("Opposite beam " + Ids.Value(x.Id) + ": " + ex.Message); }
            return null;
        }
    }
}
