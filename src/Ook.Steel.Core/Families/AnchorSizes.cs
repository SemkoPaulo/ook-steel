using System.Collections.Generic;
using System.Linq;
using System;

namespace Ook.Steel.Core.Families
{
    /// <summary>Sizes of anchor sets (mm), without Revit types, so that the layouts can be tested outside Revit. Nut EN ISO 4032, washer EN ISO 7089; the square
    /// washers and the plates at the lower end are usual sizes, no standard sets them.</summary>
    public static class AnchorSizes
    {
        public class Set { public int D; public double S, M, H, D2, Plate, PlateT, End, EndT; public double E => S * 2 / Math.Sqrt(3); }
        /// <summary>d: across flats, nut, washer, washer Ø, square washer over the base plate (side, thickness), plate at the lower end (side, thickness).</summary>
        static readonly double[][] Data = {
            new double[] { 10, 16, 8.4, 2, 20, 35, 5, 50, 8 }, new double[] { 12, 18, 10.8, 2.5, 24, 40, 6, 60, 8 }, new double[] { 16, 24, 14.8, 3, 30, 50, 8, 80, 10 }, new double[] { 20, 30, 18, 3, 37, 60, 8, 100, 12 },
            new double[] { 24, 36, 21.5, 4, 44, 70, 10, 120, 15 }, new double[] { 27, 41, 23.8, 4, 50, 75, 12, 130, 20 }, new double[] { 30, 46, 25.6, 4, 56, 80, 12, 150, 20 }, new double[] { 36, 55, 31, 5, 66, 95, 15, 160, 25 },
            new double[] { 42, 65, 34, 8, 78, 110, 20, 180, 30 }, new double[] { 48, 75, 38, 8, 92, 120, 20, 200, 30 }, new double[] { 56, 85, 45, 10, 105, 135, 25, 240, 35 }, new double[] { 64, 95, 51, 10, 115, 150, 25, 260, 40 } };
        public static readonly Dictionary<int, Set> All = Data.ToDictionary(r => (int)r[0], r => new Set { D = (int)r[0], S = r[1], M = r[2], H = r[3], D2 = r[4], Plate = r[5], PlateT = r[6], End = r[7], EndT = r[8] });
        public static double Pitch(int d) => d <= 10 ? 1.5 : d <= 12 ? 1.75 : d <= 16 ? 2 : d <= 22 ? 2.5 : d <= 27 ? 3 : d <= 33 ? 3.5 : d <= 39 ? 4 : d <= 45 ? 4.5 : d <= 52 ? 5 : d <= 60 ? 5.5 : 6;
        /// <summary>Hole in the base plate: d + 6 for anchors cast in with the concrete (SCI P460), the clearance of EN 1992-4 Table 6.1 for anchors set into drilled holes.</summary>
        public static double Hole(int d, bool drilled) => !drilled ? d + 6 : d <= 24 ? d + 2 : d <= 30 ? d + 3 : d + 4;
    }

    public enum AnchorKind { Plate, Hook, Bonded, Wedge }
}
