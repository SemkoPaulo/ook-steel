using System;
using System.Collections.Generic;
using System.Linq;
using Ook.Steel.Core.Families;
using P3 = Ook.Steel.Core.UI.Iso.P3;

namespace Ook.Steel.Core
{
    // Parts of a connection as plain numbers (mm), without Revit types: the layouts of the categories are lists of them (column bases, beam to beam).
    /// <summary>Section of a member, mm: x along its depth, y across, the middle of its outline at 0. A channel opens toward +y.</summary>
    public class Sec
    {
        public Shape S; public double H, B, Tf, TfTip, Tw, R, Wall, Cr;
        /// <summary>Faces of the web along y (I and channel).</summary>
        public double Web0, Web1;
        /// <summary>Two channels, or a cold-formed profile with lips.</summary>
        public bool Pair;
        public bool Open => S == Shape.I || S == Shape.U;
        public double D => Math.Max(H, B);
        /// <summary>Thinnest wall that is welded.</summary>
        public double Thin => S == Shape.I || S == Shape.U ? Math.Min(TfTip, Tw) : Wall;
        /// <summary>Flange thickness at the distance s from the web face (tapered flanges).</summary>
        public double TfAt(double s) { double all = S == Shape.U ? B - Tw : (B - Tw) / 2; return all <= 0 ? Tf : Tf + (TfTip - Tf) * Math.Max(0, Math.Min(1, s / all)); }
        /// <summary>The steel of the section as rectangles x0, x1, y0, y1; a round tube gives none.</summary>
        public List<double[]> Rects()
        {
            double h = H / 2, b = B / 2; var l = new List<double[]>();
            if (S == Shape.Q) l.Add(new[] { -h, h, -b, b });
            if (Open) { l.Add(new[] { -h, -h + Tf, -b, b }); l.Add(new[] { h - Tf, h, -b, b }); l.Add(new[] { -h, h, Web0, Web1 }); }
            return l;
        }
        /// <summary>Distance of a point from the steel of the section; negative inside a tube.</summary>
        public double Clear(double x, double y) => S == Shape.O ? Math.Sqrt(x * x + y * y) - H / 2 : Rects().Min(r => Dist(r, x, y));
        public static double Dist(double[] r, double x, double y)
        {
            double dx = Math.Max(Math.Max(r[0] - x, x - r[1]), 0), dy = Math.Max(Math.Max(r[2] - y, y - r[3]), 0); return dx + dy > 0 ? Math.Sqrt(dx * dx + dy * dy) : -1;
        }
        public double Perimeter => S == Shape.O ? Math.PI * H : 2 * (H + B);
    }

    /// <summary>Rectangular plate: corner O, L along U, W along V, T along N = U × V. Cuts: corner (at the end of U, of V) with its legs along U and V.</summary>
    public class PPlate
    {
        public string Id, Role, Host; public P3 O, U, V; public double L, W, T;
        /// <summary>A disc of diameter L (= W).</summary>
        public bool Round;
        public List<(bool u, bool v, double cu, double cv)> Cuts = new List<(bool, bool, double, double)>();
        /// <summary>Planes that cut the plate off: a point and the normal of the side that goes.</summary>
        public readonly List<(P3 p, P3 n)> Planes = new List<(P3, P3)>();
        /// <summary>Boxes cut out from an edge: from p along dir (len) and along n (h), through the whole thickness.</summary>
        public readonly List<(P3 p, P3 n, P3 dir, double len, double h)> Slots = new List<(P3, P3, P3, double, double)>();
        public P3 N => U.Cross(V);
        public P3 P(double u, double v, double n) => O + U * u + V * v + N * n;
        public bool Upright => Math.Abs(N.Z) < 0.01;
        public double Z0 => new[] { O.Z, P(L, W, T).Z, P(L, 0, 0).Z, P(0, W, 0).Z }.Min();
        public double Z1 => new[] { O.Z, P(L, W, T).Z, P(L, 0, 0).Z, P(0, W, 0).Z }.Max();
        public PPlate Cut(bool u, bool v, double cu, double cv) { if (cu > 0.5 && cv > 0.5) Cuts.Add((u, v, cu, cv)); return this; }
        /// <summary>Distance in plan from the plate to a point.</summary>
        public double Plan(double x, double y)
        {
            var d = new P3(x, y, 0) - new P3(O.X, O.Y, 0); double res = 0;
            foreach (var (a, l) in new[] { (U, L), (V, W), (N, T) }) if (Math.Abs(a.Z) < 0.5) { double s = d.Dot(a), o = Math.Max(Math.Max(-s, s - l), 0); res += o * o; }
            return Math.Sqrt(res);
        }
    }
    public class PAngle { public string Id, Size; public double A, B, T; public P3 Heel, Axis, DirA, DirB; public double Len; public bool Cage; }
    /// <summary>Host: a plate or an angle. P on its upper face.</summary>
    public class PAnchor { public string Host; public P3 P; public int D; public double Grip, Above, Below; public P3 Hook; }
    public class PBolt { public string Host; public P3 P, N, Ref; public int D; public double Grip; }
    /// <summary>Host: a plate, an angle or "col". The triangle lies on the face with normal N, on the side Side of the line.</summary>
    public class PWeld { public string Host, What; public P3 Start, Dir, N, Side; public double Len; public int Leg; public bool Site; }
    public class PRing { public string Host; public P3 C; public double R; public int Leg; public bool Site; }
    /// <summary>Butt weld: a box from the face of the host with normal N, G thick, T along Side, Len along Dir.</summary>
    public class PButt { public string Host, What; public P3 Start, Dir, N, Side; public double Len, G, T; public bool Site; }

    /// <summary>Sizes of an angle by its name, without the family.</summary>
    public class AngleDims
    {
        public double A, B, T, R; public string Name;
        public static AngleDims Parse(string s) { var a = AngleFamily.Parse(s) ?? AngleFamily.Parse("L100x10"); return new AngleDims { A = a.Equal ? a.A : Math.Min(a.A, a.B), B = Math.Max(a.A, a.B), T = a.T, R = a.R, Name = a.Name }; }
    }
}
