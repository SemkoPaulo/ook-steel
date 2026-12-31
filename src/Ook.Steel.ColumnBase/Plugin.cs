using System;
using System.Collections.Generic;
using System.Linq;
using Ook.Steel.Core;

namespace Ook.Steel.ColumnBase
{
    public class Plugin : IOokPlugin
    {
        public static readonly BaseNode[] Types = {
            new BaseNode("B1", "Base plate with 2 anchors", "Pinned. Base plate welded round the column end, two anchors in one line. The simplest base for light columns; the column has to be held until the grout sets."),
            new BaseNode("B2", "Base plate, 4 anchors inside the profile", "Pinned. Four anchors between the flanges: a small plate, and the column stands safely while it is erected. For I sections from about 400 deep."),
            new BaseNode("B3", "Base plate, 4 anchors outside", "Pinned. Four anchors in the corners of the plate, outside the column. For tubes and for I sections too shallow for anchors between the flanges."),
            new BaseNode("B4", "Thick base plate without ribs", "Rigid. A thick plate takes the moment by bending, 4 to 8 anchors outside the column. Little welding; the plate thickness has to be calculated."),
            new BaseNode("B5", "Base plate with ribs", "Rigid. Ribs between the anchors stiffen the plate, so it can be thinner. More welding than B4."),
            new BaseNode("B6", "Base with traverses", "Rigid. Two traverse plates along the column spread the load over a wide plate. For heavy columns with large moments."),
            new BaseNode("B7", "Base with anchor chairs", "Rigid. The anchors stand on chairs: ribs and a thick plate above the base plate. Long anchors stretch evenly; for large tension."),
            new BaseNode("V1", "Post welded to an embedded plate or to steel", "Pinned. The post is welded to a plate cast into the concrete, or to the steel it stands on. No anchors to set out."),
            new BaseNode("V2", "Two angles welded to the post", "Pinned. An angle on each side, welded to the post and anchored to the floor. The post is set out exactly before the anchors are drilled."),
            new BaseNode("V3", "Angles bolted to the post", "Pinned. An angle on each side or on one side only, bolted to the post and anchored to the floor. No welding; also for thin walls and galvanized posts."),
            new BaseNode("V4", "One angle on the inner side", "Pinned. One angle welded to the inner side of the post, the outer side stays free, for example for sandwich panels of a facade."),
            new BaseNode("V5", "Shoe with bolts through the post", "Pinned. A base plate with upright plates, the post is held by bolts. The shoe is fixed first, the post is set later."),
            new BaseNode("V6", "Post in front of the slab edge", "Pinned. The post runs down past the edge of the slab. One angle bolted to its inner flange, or two angles beside a tube, are anchored to the top of the slab.") };

        static bool Mine(string kind) => kind != null && kind.StartsWith(BaseNode.Prefix, StringComparison.Ordinal);
        static string CodeOf(string kind) => kind.Substring(BaseNode.Prefix.Length);

        public void Register()
        {
            foreach (var t in Types) { Registry.Add(t); Registry.Codes[t.Kind] = t.Code; }
            // the hooks of Registry are single functions: the ones for beams stay as they are, bases are answered here
            var before = Registry.BeforeBuild; Registry.BeforeBuild = (doc, ctx, rec) => !Mine(rec.Kind) && before?.Invoke(doc, ctx, rec) == true;
            var shorter = Registry.TopShort; Registry.TopShort = (doc, ctx, rec) => Mine(rec.Kind) ? 0 : shorter?.Invoke(doc, ctx, rec) ?? 0;
            var slope = Registry.Slope; Registry.Slope = (kind, ctx) => Mine(kind) ? (double.NaN, 0, null) : slope?.Invoke(kind, ctx) ?? (double.NaN, 0, null);
            var card = Registry.Card; Registry.Card = (kind, ctx, many) => Mine(kind) ? BaseCards.Of(CodeOf(kind), (ctx as BaseData)?.C.S ?? Usual(CodeOf(kind))) : card?.Invoke(kind, ctx, many);
            var sample = Registry.Sample; if (sample != null) Registry.Sample = (kind, top, way) => Mine(kind) ? (null, null, null) : sample(kind, top, way);
            var slopes = Registry.Slopes; Registry.Slopes = ctx => ctx is BaseData ? "" : slopes?.Invoke(ctx) ?? "";
            var titled = Registry.Titled; Registry.Titled = (kind, ctx) => Mine(kind) ? null : titled?.Invoke(kind, ctx);
            var beside = Registry.Beside; if (beside != null) Registry.Beside = (doc, t, ctx, others) => Mine(t.Kind) ? (null, null) : beside(doc, t, ctx, others.Where(o => !Mine(o.type.Kind)).ToList());
            var advice = Registry.Advice; if (advice != null) Registry.Advice = (a, b, pairs) => Mine(a.Kind) || Mine(b.Kind) ? new List<string>() : advice(a, b, pairs);
            var deeper = Registry.Deeper; if (deeper != null) Registry.Deeper = (doc, t, ctx, check) => Mine(t.Kind) ? null : deeper(doc, t, ctx, check);
            var best = Registry.Recommend; Registry.Recommend = (fits, ctxOf) => { var l = fits.ToList(); return l.Any(t => Mine(t.Kind)) ? Recommend(l, ctxOf) : best?.Invoke(l, ctxOf) ?? new Dictionary<string, string>(); };
            Registry.Groups["ColumnBase"] = new Registry.TypeGroups { Ask = "Base for:", Names = new[] { "Columns", "Posts" }, Takes = (kind, i) => i == 0 ? !BaseRules.PostOnly(CodeOf(kind)) : BaseRules.ForPost(CodeOf(kind)), First = ctx => (ctx as BaseData)?.Post == true ? 1 : 0 };
            Loader.Commands["ColumnBase"] = ui => Flow.CreateSingle(ui, "Column Base", Types); Loader.ArgCommands["BaseTest"] = BaseTest.Run;
            System.Threading.Tasks.Task.Run(() => { foreach (var t in Types) try { BaseCards.Of(t.Code, Usual(t.Code)); } catch (Exception ex) { Log.Write("Card " + t.Code + ": " + ex.Message); } });
        }
        /// <summary>Section on the card without picked members: the one the type is most used for.</summary>
        static Shape Usual(string code) => code == "B3" || code == "V5" ? Shape.Q : Shape.I;

        /// <summary>One pinned and one rigid type for columns, one of the simple ones for posts; the first whose automatic sizes pass every check.</summary>
        static Dictionary<string, string> Recommend(List<IConnectionType> fits, Func<IConnectionType, object> ctxOf)
        {
            var res = new Dictionary<string, string>(); var all = fits.OfType<BaseNode>().ToDictionary(t => t.Code);
            void First(params (string code, bool ok, string why)[] list)
            {
                foreach (var (code, ok, why) in list)
                    if (ok && all.TryGetValue(code, out var t) && ctxOf(t) is BaseCtx c)
                        try { if (t.Evaluate(c, AutoSize.Defaults(t, c.Column.Document, c)).All(k => k.Level < Severity.Warning)) { res[t.Kind] = why; return; } } catch (OokException) { }
            }
            var any = fits.Select(ctxOf).OfType<BaseCtx>().FirstOrDefault(); if (any == null) return res; var s = any.C; bool post = any.Post;
            if (post)
            {
                First(("V2", s.S != Shape.O, "simple, set out on site, drilled anchors"), ("V3", s.S != Shape.O, "no welding on the thin wall, drilled anchors"), ("B3", true, "four anchors, stands safely during erection"), ("B1", true, "the simplest base plate"));
                if (all.TryGetValue("V6", out var v6) && ctxOf(v6) is BaseCtx e && !double.IsNaN(e.SlabEdge) && e.Now < -20) First(("V6", true, "the post runs past the edge of a slab"));
            }
            else
                First(("B2", s.S == Shape.I && s.H >= 390, "small plate, stands safely during erection (SCI P460)"), ("B3", true, "four anchors, stands safely during erection (SCI P460)"));   // P460: inside the profile from about 400 deep, outside for smaller ones
            if (!post) First(("B4", s.D <= 300.5, "little welding"), ("B5", true, "ribs keep the plate thinner"), ("B4", true, "little welding"));
            return res;
        }
    }
}
