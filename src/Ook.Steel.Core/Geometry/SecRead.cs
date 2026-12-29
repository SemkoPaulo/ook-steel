using System;

namespace Ook.Steel.Core.Geometry
{
    /// <summary>The measured section of a member as plain numbers (Sec), shared by the categories that build from a parts list.</summary>
    public static class SecRead
    {
        /// <summary>side: +1 when y of the result runs along s.W, -1 when it runs against it (the back of a channel has to lie at -y).</summary>
        public static Sec Of(Section s, double side)
        {
            double Rd(double ft) => Math.Round(U.Mm(ft), 2); double wc = (s.WMin + s.WMax) / 2;
            var c = new Sec { H = Rd(s.H), B = Rd(s.B), Pair = s.Built };
            if (s.Box) { c.S = Shape.Q; c.Wall = Rd(s.WallT); c.Cr = Rd(s.CornerR); return c; }
            c.S = s.Channel ? Shape.U : Shape.I; c.Tw = Rd(s.Tw); c.R = Rd(s.Channel ? Math.Max(s.R, s.RootR) : s.R); double a = Rd(side * (s.Web1 - wc)), b = Rd(side * (s.Web2 - wc)); c.Web0 = Math.Min(a, b); c.Web1 = Math.Max(a, b);
            if (Math.Abs(U.Mm(s.TfMax - s.TfMin)) > 1) throw new FixableException("The two flanges of this section have different thicknesses: not supported.");
            // thickness at the web face and at the tip (tapered flanges)
            double tip = s.Channel && s.BackAtMax ? s.WMin : s.WMax, root = s.Channel && s.BackAtMax ? s.Web1 : s.Web2; c.Tf = Rd(s.FlangeTAt(s.D, root)); c.TfTip = Rd(s.FlangeTAt(s.D, tip));
            return c;
        }
    }
}
