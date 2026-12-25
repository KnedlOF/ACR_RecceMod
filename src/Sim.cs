// ACR Recce - a pretend car, for trying the app without the game and for the tests.
using System;
using System.Collections.Generic;
using System.Linq;

namespace AcrRecce
{
    public class SimSource : ISource
    {
        readonly List<double[]> _road; readonly double _len, _wander; readonly bool _mirror;
        public double S, Kmh; public string Track;
        public string Status { get { return ""; } }

        /// <summary>mirror: report the axes swapped, as a game may. wander: metres off the middle of the road.</summary>
        public SimSource(List<double[]> road, string track, double kmh, bool mirror, double wander)
        { _road = road; _len = road[road.Count - 1][3]; Track = track; Kmh = kmh; _mirror = mirror; _wander = wander; }

        /// <summary>A made-up road, for when no stage from the launcher is on this PC.</summary>
        public static List<double[]> MadeUp()
        {
            var r = new List<double[]>(); double x = 0, y = 0, h = 0, s = 0; var rnd = new Random(7);
            r.Add(new[] { x, y, 0, s });
            for (int c = 0; c < 40; c++)
            {
                double straight = 30 + rnd.Next(150), radius = new[] { 12, 20, 38, 75, 120, 180 }[rnd.Next(6)], angle = radius < 15 ? 2.6 : 0.4 + rnd.NextDouble() * 0.6; int d = rnd.Next(2) * 2 - 1;
                for (double t = 0; t < straight + radius * angle; t += 2)
                {
                    if (t > straight) h += d * 2 / radius;
                    x += 2 * Math.Cos(h); y += 2 * Math.Sin(h); s += 2; r.Add(new[] { x, y, 5 * Math.Sin(s / 300), s });
                }
            }
            return r;
        }

        double[] At(double d)
        {
            d = Math.Max(0, Math.Min(_len, d)); int lo = 0, hi = _road.Count - 1;
            while (hi - lo > 1) { int m = (lo + hi) / 2; if (_road[m][3] <= d) lo = m; else hi = m; }
            var a = _road[lo]; var b = _road[hi]; double t = (d - a[3]) / Math.Max(1e-9, b[3] - a[3]);
            return new[] { a[0] + (b[0] - a[0]) * t, a[1] + (b[1] - a[1]) * t, a[2] + (b[2] - a[2]) * t };
        }
        double Heading(double d) { var a = At(d - 3); var b = At(d + 3); return Math.Atan2(b[1] - a[1], b[0] - a[0]); }

        public void Move(double seconds) { S = Math.Min(_len, S + Kmh / 3.6 * seconds); }

        public Sample Read()
        {
            var p = At(S); double h = Heading(S), turn = Heading(S + 5) - Heading(S - 5);
            while (turn > Math.PI) turn -= 2 * Math.PI; while (turn < -Math.PI) turn += 2 * Math.PI;
            double side = _wander * Math.Sin(S / 35), x = p[0] - Math.Sin(h) * side, y = p[1] + Math.Cos(h) * side;
            return new Sample
            {
                Live = S < _len, X = _mirror ? y : x, Y = p[2], Z = _mirror ? x : y, SpeedKmh = Kmh, Distance = S, Track = Track, Car = "Practice car",
                Steer = Math.Max(-1, Math.Min(1, turn / 10 / 0.15))
            };
        }
    }
}
