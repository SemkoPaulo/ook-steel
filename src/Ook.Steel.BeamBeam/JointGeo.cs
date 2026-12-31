using System;
using System.Collections.Generic;
using System.Linq;
using Ook.Steel.Core;
using P3 = Ook.Steel.Core.UI.Iso.P3;

namespace Ook.Steel.BeamBeam
{
    /// <summary>A straight member: its section and where it runs, mm. P: a point on the middle line of the outline; A: along it (away from the joint once a joint
    /// is made of it); D: along the depth, W: across (a channel opens toward +W); T0, T1: ends of the location line along A, from P.</summary>
    public class Bar
    {
        public Sec C; public string Name = ""; public P3 P, A, D, W; public double T0, T1; public object Src;
        /// <summary>A column or a post (a vertical member).</summary>
        public bool Post;
        public Bar Copy() => (Bar)MemberwiseClone();
        public Bar Turned() { var b = Copy(); b.A = A * -1; b.T0 = -T1; b.T1 = -T0; return b; }
        public Bar Moved(double t) { var b = Copy(); b.P = P + A * t; b.T0 -= t; b.T1 -= t; return b; }
        /// <summary>Half of the section along a direction.</summary>
        public double Half(P3 dir) => Math.Abs(dir.Dot(D)) * C.H / 2 + Math.Abs(dir.Dot(W)) * C.B / 2;
        public P3 At(double u, double v, double w) => P + A * u + D * v + W * w;
        /// <summary>Where the line through (v, w) of the section meets the plane x = x0.</summary>
        public double Reach(double x0, double v = 0, double w = 0) => (x0 - P.X - v * D.X - w * W.X) / A.X;
        public Bar In(P3 o, P3 x, P3 y, P3 z) { P3 T(P3 d) => new P3(d.Dot(x), d.Dot(y), d.Dot(z)); var b = Copy(); b.P = T(P - o); b.A = T(A); b.D = T(D); b.W = T(W); return b; }
    }

    /// <summary>End: the secondary member ends at a face of the main one. Cross: one lies on the other. Over: two members meet end to end over the main one.
    /// Corner: both end at the same point.</summary>
    public enum Meet { End, Cross, Over, Corner }

    /// <summary>Two or three members at one place in the frame of the joint. End, Over and Corner: x along the secondary member away from the main one, y along the main
    /// member, z up (beside a post: across). Cross: z from the main member to the other one, y along the main member. The origin lies on the middle line of the main member.</summary>
    public class Joint
    {
        public Meet Kind; public Bar M, S, S2; public P3 O, X, Y, Z;   // the axes in the model
        public P3 Up;                                                    // the plumb line in the frame of the joint
        /// <summary>End: the secondary member meets the web side of the main one (its flange side otherwise). Cross: contact on the web side.</summary>
        public bool MWeb, SWeb;
        /// <summary>Angle to the square position: in the plane of x and y, and out of it.</summary>
        public double Skew, Slope;
        public Joint Other;   // both members end here: the same place with the members changed over
        public double Fx => M.Half(new P3(1, 0, 0));
        public double Fy => M.Half(new P3(0, 0, 1));
    }

    public static class JointGeo
    {
        public const double Near = 80;
        const double Deg = Math.PI / 180;
        static P3 V(double x, double y, double z) => new P3(x, y, z);
        static double Len(P3 a) => Math.Sqrt(a.Dot(a));

        /// <summary>Points where the two middle lines are nearest: t on a, s on b, and the distance along their common normal.</summary>
        static (double t, double s, double gap, P3 n) Cross(Bar a, Bar b)
        {
            var n = a.A.Cross(b.A); double k = n.Dot(n); if (k < 0.03) throw new OokException("The members run in one direction: they do not meet here.");
            var d = b.P - a.P; double t = d.Cross(b.A).Dot(n) / k, s = d.Cross(a.A).Dot(n) / k; var u = n.Unit(); return (t, s, d.Dot(u), u);
        }
        /// <summary>How far a point lies inside the ends of a member; negative: beyond its end.</summary>
        static double Inside(Bar a, double t) => Math.Min(t - a.T0, a.T1 - t);
        /// <summary>The member runs away from t toward its longer side.</summary>
        static Bar Away(Bar a, double t) => (a.T1 - t >= t - a.T0 ? a.Moved(t) : a.Moved(t).Turned());

        /// <summary>Half of a member toward the other one when it rests on it; turned about its axis it still counts as lying there (the types then ask to turn it back).</summary>
        static double Resting(Bar b, P3 n) => Math.Max(Math.Abs(n.Dot(b.D)) * b.C.H, Math.Abs(n.Dot(b.W)) * b.C.B) / 2;
        /// <summary>The place where two members meet; second: another member that comes from the other side (null: none).
        /// Throws with the reason when they do not meet in this way.</summary>
        public static Joint Of(Bar a, Bar b, Meet want, Bar second = null)
        {
            var (ta, tb, gap, n) = Cross(a, b); double sin = Math.Max(0.2, Len(a.A.Cross(b.A))); bool stacked = Math.Abs(gap) > Resting(a, n) + Resting(b, n) - 3;
            double ia = Inside(a, ta), ib = Inside(b, tb), wa = b.Half(a.A) / sin, wb = a.Half(b.A) / sin;   // half width of the other member along this one
            if (ia < -Pairs.ReachMm - wa || ib < -Pairs.ReachMm - wb) throw new OokException("The members do not reach each other (a gap of up to 250 mm is fine).");
            bool endA = ia <= wa + Near, endB = ib <= wb + Near;
            if (stacked)
            {
                if (want == Meet.Cross) return Crossed(a, b, ta, tb, n * Math.Sign(gap));
                if (want == Meet.Over && second != null) return OverMain(a, b, second, ta, tb);
                throw new OokException(want == Meet.Over ? "Two beams are needed that meet end to end over the main beam." : "One member lies on the other: they do not meet at one level.");
            }
            if (want == Meet.Cross || want == Meet.Over) throw new OokException("The members are at one level: this type is for a member that lies on the other one.");
            if (!endA && !endB) throw new OokException("Both members run through each other. Split one of them at this place first.");
            if (want == Meet.Corner)
            {
                if (!endA || !endB) throw new OokException("For a corner both members have to end here.");
                return Corner(a, b, ta, tb, gap);
            }
            // the member that covers the place more runs through; at a tie the deeper one, then the first one
            bool aMain = !endA || endB && (ia - wa > ib - wb + 5 || Math.Abs(ia - wa - ib + wb) <= 5 && a.C.D >= b.C.D - 0.5);
            var j = aMain ? Ended(a, b, ta, tb, second) : Ended(b, a, tb, ta, second);
            if (endA && endB && second == null) try { j.Other = aMain ? Ended(b, a, tb, ta, null) : Ended(a, b, ta, tb, null); } catch (OokException) { }
            return j;
        }
        /// <summary>Which of the two is the main member; null: they do not meet at one level.</summary>
        public static Bar Main(Bar a, Bar b) { try { return Of(a, b, Meet.End).M.Src == a.Src ? a : b; } catch (OokException) { return null; } }

        static Joint Frame(Meet kind, Bar m, Bar s, Bar s2, P3 o, P3 x, P3 y, P3 z) =>
            new Joint { Kind = kind, O = o, X = x, Y = y, Z = z, M = m.In(o, x, y, z), S = s.In(o, x, y, z), S2 = s2?.In(o, x, y, z), Up = V(x.Z, y.Z, z.Z) };

        static Joint Ended(Bar m, Bar s, double tm, double ts, Bar second)
        {
            m = m.Moved(tm); s = Away(s, ts); var x = new[] { m.D, m.D * -1, m.W, m.W * -1 }.OrderByDescending(d => d.Dot(s.A)).First(); if (x.Dot(s.A) < 0.45) throw new OokException("The angle between the members is too sharp for this category.");
            bool web = Math.Abs(x.Dot(m.W)) > 0.5; var z = web ? m.D : m.W;
            if (Math.Abs(z.Z) >= 0.3) { if (z.Z < 0) z = z * -1; } else if (z.Cross(x).Z < 0) z = z * -1;
            var y = z.Cross(x); if (m.A.Dot(y) < 0) m = m.Turned(); var j = Frame(Meet.End, m, s, second == null ? null : AwayFrom(second, m.P), m.P, x, y, z); j.MWeb = web;
            // the point of the secondary line over the middle of the main member
            j.S = j.S.Moved(j.S.Reach(0)); Angles(j); if (j.S2 != null) j.S2 = j.S2.Moved(j.S2.Reach(0));
            return j;
        }
        static Bar AwayFrom(Bar b, P3 at) => Away(b, (at - b.P).Dot(b.A));
        static void Angles(Joint j) { j.Skew = Math.Atan2(j.S.A.Y, j.S.A.X) / Deg; j.Slope = Math.Asin(Math.Max(-1, Math.Min(1, j.S.A.Z))) / Deg; }

        static Joint Crossed(Bar m, Bar s, double tm, double ts, P3 z)
        {
            m = m.Moved(tm); s = s.Moved(ts); var y = (m.A - z * m.A.Dot(z)).Unit(); var x = y.Cross(z); if (s.A.Dot(x) < 0) s = s.Turned();
            var j = Frame(Meet.Cross, m, s, null, m.P, x, y, z); j.MWeb = Math.Abs(j.M.W.Z) > 0.7; j.SWeb = Math.Abs(j.S.W.Z) > 0.7; Angles(j); return j;
        }
        static Joint OverMain(Bar m, Bar s, Bar s2, double tm, double ts)
        {
            m = m.Moved(tm); s = Away(s, ts); var o = m.P; var z = s.P - o; z = z.Unit(); var y = (m.A - z * m.A.Dot(z)).Unit(); var x = y.Cross(z); if (s.A.Dot(x) < 0) { y = y * -1; x = x * -1; }
            var j = Frame(Meet.Over, m, s, AwayFrom(s2, o), o, x, y, z); j.MWeb = Math.Abs(j.M.W.Z) > 0.7; j.SWeb = Math.Abs(j.S.W.Z) > 0.7; Angles(j); return j;
        }
        static Joint Corner(Bar m, Bar s, double tm, double ts, double gap)
        {
            if (Math.Abs(gap) > 1) throw new OokException($"The middle lines of the members do not meet ({U.F(Math.Round(Math.Abs(gap), 1))} mm apart): no mitred corner.");
            m = Away(m, tm); s = Away(s, ts); if (Math.Abs(m.A.Dot(s.A)) > 0.71) throw new OokException("Corner sharper than 45°: use another type.");
            var x = s.A; var z = x.Cross(m.A).Unit(); if (z.Z < -0.3) z = z * -1; var y = z.Cross(x); var j = Frame(Meet.Corner, m, s, null, m.P, x, y, z); Angles(j); return j;
        }

        /// <summary>Does c come to the same place from the other side as s does: one line, opposite way, one web plane?</summary>
        public static bool Opposite(Bar m, Bar s, Bar c, bool over)
        {
            try
            {
                var j = Of(m, s, over ? Meet.Cross : Meet.End); if (!over && j.M.Src != m.Src) return false; var (tm, tc, gap, _) = Cross(m, c); if (Inside(m, tm) < -1) return false;
                var o = m.P + m.A * tm; var a = Away(c, tc); var x = Away(s, (o - s.P).Dot(s.A)); if (a.A.Dot(x.A) > -0.9995) return false;
                var off = c.P - s.P; off = off - x.A * off.Dot(x.A); if (Math.Abs(off.Dot(m.A)) > 1.5) return false;   // the webs in one line
                double most = m.Half(a.A) + Near; if (Inside(c, tc) > most || Inside(c, tc) < -Pairs.ReachMm - most) return false;
                var n = m.A.Cross(c.A).Unit(); bool stacked = Math.Abs(gap) > Resting(m, n) + Resting(c, n) - 3; return stacked == over && (!over || Math.Sign((c.P + c.A * tc - o).Dot(n)) == Math.Sign((s.P + x.A * ((o - s.P).Dot(x.A)) - o).Dot(n)));
            }
            catch (OokException) { return false; }
        }
    }
}
