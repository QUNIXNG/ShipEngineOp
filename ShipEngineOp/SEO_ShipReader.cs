using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;

namespace ShipEngineOptimization
{
    /// <summary>只读编辑器当前飞船的原版模拟结果，不创建第二个模拟器。</summary>
    public static class SEO_ShipReader
    {
        public static bool debugLog;

        public class StageSnapshot
        {
            public int Index, Stage, EngineCount;
            public string EngineName = string.Empty;
            public float Dv, Twr, Mass, PropellantMass, DvAsl, TwrAsl;
        }

        private static bool Positive(float value) => value > 0f && value < float.MaxValue;

        public static bool TryReadVacuumDv(out float dv)
        {
            dv = 0f;
            var ship = EditorLogic.fetch == null ? null : EditorLogic.fetch.ship;
            var simulation = ship?.vesselDeltaV;
            if (simulation == null || !simulation.IsReady || simulation.SimulationRunning) return false;
            dv = (float)simulation.TotalDeltaVVac;
            return Positive(dv);
        }

        public static bool TryRead(List<StageSnapshot> snapshots, out float payloadMass, out float totalMass)
        {
            snapshots.Clear();
            payloadMass = totalMass = 0f;
            if (!TryReadVacuumDv(out float totalDv)) return false;
            var ship = EditorLogic.fetch.ship;
            var rows = ship.vesselDeltaV.OperatingStageInfo;
            if (rows == null || ship.parts == null || ship.parts.Count == 0) return false;

            // 计算链由底级到顶级；显示时反向遍历。无推力的分离级不占行，保留原级号。
            var result = new List<StageSnapshot>();
            foreach (var row in rows.Where(r => r != null && Positive(r.deltaVinVac)).OrderByDescending(r => r.stage))
            {
                if (!Positive(row.startMass) || !Positive(row.TWRVac) || row.stage < 0 ||
                    (result.Count > 0 && result.Last().Stage == row.stage)) return false;
                var engines = row.enginesActiveInStage != null && row.enginesActiveInStage.Count > 0
                    ? row.enginesActiveInStage : row.enginesInStage;
                var parts = engines?.Select(e => e?.partInfo?.part).Where(p => p != null).Distinct().ToList();
                if (parts == null || parts.Count == 0)
                    parts = ship.parts.Where(p => p != null && p.inverseStage == row.stage && p.Modules.OfType<ModuleEngines>().Any()).ToList();
                result.Add(new StageSnapshot
                {
                    Index = result.Count, Stage = row.stage, Mass = row.startMass, PropellantMass = row.fuelMass,
                    Dv = row.deltaVinVac, DvAsl = row.deltaVatASL, Twr = row.TWRVac, TwrAsl = row.TWRASL,
                    EngineCount = parts.Count, EngineName = string.Join(" + ", parts.Select(p => p.partInfo?.title ?? p.name).Distinct())
                });
            }
            // 拒绝模拟刷新期间的半套数据，不把缺级或海平面读数当成真空数据。
            if (result.Count == 0 || Math.Abs(result.Sum(s => s.Dv) - totalDv) > Math.Max(0.5f, totalDv * 0.0001f)) return false;
            totalMass = ship.GetTotalMass();
            if (!Positive(totalMass)) return false;
            payloadMass = MeasurePayloadMass(ship);
            snapshots.AddRange(result);
            Debug.Log($"[ShipEngineOp] editor stages={string.Join(",", result.Select(s => s.Stage))} vacuumDv={totalDv:F1} mass={totalMass:F3} payload={payloadMass:F3}");
            return true;
        }

        /// <summary>从顶级发动机沿父节点找最上方推进剂罐；只计分界以上与根部相连的部件。</summary>
        public static float MeasurePayloadMass(ShipConstruct ship)
        {
            if (ship?.parts == null || ship.parts.Count == 0) return 0f;
            var engines = ship.parts.Where(p => p != null && p.inverseStage >= 0 && p.Modules.OfType<ModuleEngines>().Any()).ToList();
            if (engines.Count == 0) return ship.GetTotalMass();
            int top = engines.Min(p => p.inverseStage);
            var boundaries = new HashSet<Part>(engines);
            foreach (var engine in engines.Where(p => p.inverseStage == top))
            {
                var fuels = new HashSet<string>(engine.Modules.OfType<ModuleEngines>()
                    .SelectMany(e => e.propellants).Where(p => !p.ignoreForIsp).Select(p => p.name));
                Part tank = null;
                for (Part parent = engine.parent; parent != null; parent = parent.parent)
                {
                    if (parent.Modules.OfType<IStageSeparator>().Any()) break;
                    if (parent.Resources.Cast<PartResource>().Any(r => fuels.Contains(r.resourceName) && r.info != null && r.info.density > 0))
                        tank = parent;
                    else if (tank != null) break;
                }
                if (tank != null) boundaries.Add(tank);
            }
            float mass = 0f;
            foreach (var part in ship.parts)
            {
                if (part == null) continue;
                Part node = part;
                while (node != null && !boundaries.Contains(node)) node = node.parent;
                if (node == null) mass += part.mass + part.GetResourceMass();
            }
            return Positive(mass) ? mass : 0f;
        }

        public static bool ApplyToStageList(List<StageSnapshot> snapshots, float payloadMass)
        {
            if (snapshots.Count == 0 || !Positive(payloadMass)) return false;
            var rebuilt = new List<StageConfig>();
            foreach (var snapshot in snapshots)
            {
                // StageConfig 默认使用母星大气层顶；与真空 Δv、真空推重比同口径。
                rebuilt.Add(new StageConfig
                {
                    kspStage = snapshot.Stage, useVacuum = true, constrainOp = 0, includeInOp = true,
                    targetDv = snapshot.Dv, targetTwr = snapshot.Twr,
                    payloadMass = payloadMass, ownPayloadMass = payloadMass
                });
            }
            SEO_Main.payload = payloadMass;
            SEO_StageWindow.stageList = rebuilt;
            return true;
        }
    }
}
