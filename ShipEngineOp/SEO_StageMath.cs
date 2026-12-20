using System;

namespace ShipEngineOptimization
{
    // Masses in tonnes, thrust in kN, velocities in m/s. Zero engines marks an infeasible point.
    internal static class StageMath
    {
        internal struct Point
        {
            public int Engines;
            public float Wet, Fuel, Dv, Twr;
        }

        // fixedQty is used by the graph. A stage instead solves for the continuous engine
        // count, rounds once, then holds either delta-v or TWR fixed at that integer count.
        internal static Point Solve(double payload, double engine, double thrust, double exhaust,
            double wdr, double gravity, double dv, double twr, bool lockTwr, bool strict,
            int fixedQty = 0, int minQty = 1)
        {
            if (!(payload > 0 && engine > 0 && thrust > 0 && exhaust > 0 && gravity > 0 && wdr > 1)
                || fixedQty < 0 || minQty < 1 || (fixedQty > 0 && fixedQty < minQty) || !(twr >= 0) || (lockTwr && twr == 0)) return default(Point);

            // With B = payload + engines, tank wet mass T and wet/dry ratio wdr,
            // R = (B + T) / (B + T/wdr). Solve for wet mass per unit B.
            double factor = 0;
            if (!lockTwr || fixedQty == 0)
            {
                double ratio = Math.Exp(dv / exhaust);
                if (!(ratio > 1 && ratio < wdr)) return default(Point);
                factor = ratio * (wdr - 1) / (wdr - ratio);
            }

            int qty = fixedQty;
            if (qty == 0)
            {
                double demand = gravity * twr * factor;
                double margin = thrust - engine * demand;
                if (!(margin > 0)) return default(Point);
                double count = payload * demand / margin;
                if (!(count <= int.MaxValue)) return default(Point);
                qty = Math.Max(minQty, (int)(strict ? Math.Ceiling(count) : Math.Round(count)));
                if (fixedQty == 0 && lockTwr && qty * thrust <= (payload + qty * engine) * gravity * twr && qty < int.MaxValue)
                    qty++;
            }

            double basis = payload + qty * engine;
            double wet = lockTwr ? qty * thrust / (gravity * twr) : basis * factor;
            double fuel = (wet - basis) * (1 - 1 / wdr);
            double actualDv = exhaust * Math.Log(wet / (wet - fuel));
            double actualTwr = qty * thrust / (wet * gravity);
            if (!(wet < float.MaxValue && fuel > 0 && actualDv > 0 && actualDv < float.MaxValue
                && actualTwr > 0 && actualTwr < float.MaxValue)) return default(Point);
            return new Point { Engines = qty, Wet = (float)wet, Fuel = (float)fuel,
                Dv = (float)actualDv, Twr = (float)actualTwr };
        }
    }
}
