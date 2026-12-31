using System;
using System.Collections.Generic;
using System.Linq;

namespace Ook.Steel.Core.UI
{
    /// <summary>Choice of a side of a member in plan (Pavel 2026-12-31): the member as it stands in the model with its four faces, named after the sides of the
    /// ViewCube, in the cube's own English words as in Node Views. A side always belongs to a face of the member, so a member turned in plan keeps it. No Revit types.</summary>
    public class SidePlan
    {
        /// <summary>Direction of face 0 in the model, degrees counter-clockwise from +X (the right side of the cube); faces 1, 2, 3 follow every 90°.</summary>
        public double Turn;
        /// <summary>Outlines of the section, mm, face 0 toward +x; the second one is the hollow of a tube.</summary>
        public double[][] Outline = new double[0][];
        /// <summary>Distance of the faces 0 and 1 from the axis, mm.</summary>
        public double HalfX = 50, HalfY = 50;
        /// <summary>Faces that can be chosen, and why the others cannot.</summary>
        public bool[] On = { true, true, true, true }; public string Why = "";
        /// <summary>The window offers the side chosen last (while Revit runs) for the next new connection.</summary>
        public bool Keep;
        public static string Last;

        static readonly string[] Words = { "Right", "Back-Right", "Back", "Back-Left", "Left", "Front-Left", "Front", "Front-Right" };
        /// <summary>Nearest of eight directions: faces 90° apart never share a name.</summary>
        public static string NameOf(double deg) => Words[(((int)Math.Floor((deg + 22.501) / 45)) % 8 + 8) % 8];
        static double Off(double a, double b) { double d = Math.Abs(a - b) % 360; return d > 180 ? 360 - d : d; }
        public double Angle(int face) => Turn + 90 * face;
        public string Name(int face) => NameOf(Angle(face));
        public List<string> Names => Enumerable.Range(0, 4).Where(i => On[i]).Select(Name).ToList();
        /// <summary>The open face nearest to a side of the cube; off: how far it looks away from it, degrees. An unknown name gives the first open face.</summary>
        public int Face(string side, out double off)
        {
            var open = Enumerable.Range(0, 4).Where(i => On[i]).ToList(); off = 0; int same = open.FindIndex(i => Name(i) == side); if (same >= 0) return open[same];
            int w = Array.IndexOf(Words, side); if (w < 0) return open[0];
            int best = open.OrderBy(i => Math.Round(Off(Angle(i), 45 * w), 1)).First(); off = Off(Angle(best), 45 * w); return best;
        }
        /// <summary>A face looks to that side (up to 50° off): a post turned by 90° does not take over the side of the last one.</summary>
        public bool Nears(string side) { Face(side, out double off); return off <= 50; }
        public string Nearest(string side) => Name(Face(side, out _));

        // ---------- picture ----------
        const double Cx = Sketch.W / 2, Cy = Sketch.H / 2, Reach = 46;
        static readonly Ink3 Free = Ink3.Hex(0x7a9cc0), Off3 = Ink3.Hex(0xa0a0a0);
        /// <summary>The section in plan with its faces; the chosen one carries the part.</summary>
        public Sketch Picture(string side)
        {
            var s = Sketch.Plain(); double k = Reach / Math.Max(HalfX, HalfY), t = Turn * Math.PI / 180; var (fill, line) = Sketch.MemberColors(MemberKind.ColumnI);
            double[] Put(double[] q) { var r = new double[q.Length]; for (int i = 0; i + 1 < q.Length; i += 2) { double x = k * q[i], y = k * q[i + 1]; r[i] = Cx + x * Math.Cos(t) - y * Math.Sin(t); r[i + 1] = Cy - x * Math.Sin(t) - y * Math.Cos(t); } return r; }
            for (int i = 0; i < Outline.Length; i++) s.MemPoly(Put(Outline[i]), i == 0 ? fill : Sketch.Background, line);
            int now = Face(side, out _);
            for (int i = 0; i < 4; i++)
            {
                double r = (i % 2 == 0 ? HalfX : HalfY) + 3 / k, half = i % 2 == 0 ? HalfY : HalfX, a = i * Math.PI / 2, th = 11 / k; half = Math.Max(half, 14 / k);
                double[] At(params double[] q) { var o = new double[q.Length]; for (int j = 0; j < q.Length; j += 2) { o[j] = q[j] * Math.Cos(a) - q[j + 1] * Math.Sin(a); o[j + 1] = q[j] * Math.Sin(a) + q[j + 1] * Math.Cos(a); } return Put(o); }
                var pad = At(r, -half, r + th, -half, r + th, half, r, half);
                if (i == now) s.Poly(pad, Sketch.Plate, 0.85); else if (On[i]) s.Poly(pad, Free, 0.12, 1.2); else s.Poly(pad, Off3, 0.05, 0.8);
                // the name beyond the face, as far as its own size needs
                double g = Angle(i) * Math.PI / 180, far = k * r + 11 + 4 + Name(i).Length * 3.3 * Math.Abs(Math.Cos(g)) + 7 * Math.Abs(Math.Sin(g));
                s.Caption(Cx + Math.Cos(g) * far, Cy - Math.Sin(g) * far, Name(i), i == now ? Sketch.Plate : On[i] ? Sketch.DimInk : Off3, i == now);
            }
            return s;
        }
        /// <summary>Open face at a point of the picture (its own units); -1: none there.</summary>
        public int At(double x, double y)
        {
            double dx = x - Cx, dy = Cy - y; if (dx * dx + dy * dy < 100) return -1; double deg = Math.Atan2(dy, dx) * 180 / Math.PI;
            int i = Enumerable.Range(0, 4).OrderBy(f => Off(Angle(f), deg)).First(); return On[i] ? i : -1;
        }
    }
}
