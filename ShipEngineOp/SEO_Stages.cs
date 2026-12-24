using System;
using System.Collections.Generic;
using System.Linq;
using KSP.Localization;
using RealFuels;
using RealFuels.TechLevels;
using UnityEngine;



namespace ShipEngineOptimization
{
    public class StageConfig : IHasAtmData
    {
        //public int index;
        
        // input
        public float payloadMass;        
        public float targetDv;
        public float targetTwr;
        public float additionalMass;
        public int nextStageEngineQty;

        public float altitude { get; set; }
        public string planetNameStr { get; set; }

        public int constrainOp = 0; // 0 = constrain dv; 1 = constrain twr
        public int qtyFilter = 9;
        public bool filterT = false;
        public bool strictMode = true;
        public bool manualMode = false;
        public bool keepEngine = false;
        public bool includeInOp = false;
        /// <summary>Use vacuum isp / TWR for this stage instead of sea level.</summary>
        public bool useVacuum = true;
        /// <summary>Keep the engine that is already on this stage; only its delta-v is optimised.</summary>
        public bool lockEngine = false;
        /// <summary>Keep this stage's own TWR target even when per-stage TWR is switched off.</summary>
        public bool lockTwr = false;

        /// <summary>Leave this stage's delta-v alone when the optimiser runs.</summary>
        public bool lockDv = false;
        /// <summary>Payload this stage carries, measured from the craft; never overwritten by the chain.</summary>
        public float ownPayloadMass;

        /// <summary>Real KSP stage number for display.</summary>
        public int kspStage;
        internal SEO_ShipReader.StageSnapshot original;
        internal float ReferencePressure => SEO_OptimizationCache.GetAtmosphere(planetNameStr, altitude);
        internal float fuelUsed;

        internal string failureReason = string.Empty;
        // 不从候选库反查原船：径向、混装、限推发动机也使用 KSP 给出的整级性能。
        private void SolveOriginal()
        {
            var row = original;
            engineName = row.EngineName;
            stageWeight = float.MaxValue;
            ResetShipSpecs();
            if (row.EngineCount < 1 || !(row.FixedMass >= 0 && row.PropellantMass > 0 && row.Mass > row.PropellantMass) ||
                planetNameStr != Planetarium.fetch.Home.bodyName || !(additionalMass >= 0f) ||
                !(payloadMass > 0f && payloadMass < 1e6f)) return;
            if (filterT && row.EngineCount > qtyFilter)
            {
                failureReason = Localizer.Format("#LOC_SHIPENGOP_originalCountFail", kspStage, row.EngineCount, qtyFilter);
                return;
            }
            float twr = row.ReferenceTwr(ReferencePressure);
            if (payloadMass == row.CarriedMass && additionalMass == 0f && targetDv == row.Dv)
            {
                if (!(twr >= targetTwr))
                {
                    failureReason = Localizer.Format("#LOC_SHIPENGOP_originalTwrFail", kspStage, twr.ToString("F3"), targetTwr.ToString("F3"));
                    return;
                }
                stageWeight = row.Mass;
                trueDv = row.Dv;
                trueTwr = twr;
                engineQty = row.EngineCount;
                fuelUsed = row.PropellantMass;
                return;
            }
            double exhaust = row.Dv / Math.Log(row.Mass / (double)(row.Mass - row.PropellantMass));
            double dry = (double)payloadMass + additionalMass + row.FixedMass;
            double wet = dry * Math.Exp(targetDv / exhaust);
            if (wet - dry > row.PropellantMass + 0.00001)
                failureReason = Localizer.Format("#LOC_SHIPENGOP_originalFuelFail", kspStage);
            else if (wet > dry && !((float)(twr * row.Mass / wet) >= targetTwr))
                failureReason = Localizer.Format("#LOC_SHIPENGOP_originalTwrFail", kspStage,
                    (twr * row.Mass / wet).ToString("F3"), targetTwr.ToString("F3"));
            var point = StageMath.SolveFixed((double)payloadMass + additionalMass + row.FixedMass,
                row.PropellantMass, exhaust, (double)twr * row.Mass / row.EngineCount, 0, targetDv, targetTwr, row.EngineCount);
            if (point.Engines == 0 || (filterT && point.Engines > qtyFilter)) return;
            failureReason = string.Empty;
            engineQty = point.Engines;
            stageWeight = point.Wet;
            trueDv = point.Dv;
            trueTwr = point.Twr;
            fuelUsed = point.Fuel;
        }

        // output
        public string engineName;
        public float stageWeight;
        public int engineQty;
        public float trueDv { get; set; }
        public float trueTwr { get; set; }

        // internal
        private float surfaceGravity = SEO_Main.standardGravity;

        public StageConfig()
        {
            targetDv = 2400;
            targetTwr = 1f;
            additionalMass = 0f;

            SetPlanet(Planetarium.fetch.Home.bodyName);
            engineName = SEO_Main.emptyStr;
        }
        public StageConfig(float payloadMassInput, float targetTwrInput, float altitudeInput, string planetNameInput, int qtyFilterInput, bool filterTInput, bool strictModeInput)
        {
            payloadMass = payloadMassInput;
            targetTwr = targetTwrInput;
            SetPlanet(planetNameInput);
            altitude = altitudeInput;
            qtyFilter = qtyFilterInput;
            filterT = filterTInput;
            strictMode = strictModeInput;

            engineName = SEO_Main.emptyStr;
        }

        internal StageConfig Copy() => (StageConfig)MemberwiseClone();

        public StageConfig CloneStageWithPayload(float payload)
        {
            var copy = Copy();
            copy.payloadMass = copy.ownPayloadMass = payload;
            copy.targetDv = copy.additionalMass = 0f;
            copy.manualMode = copy.lockEngine = copy.keepEngine = false;
            copy.engineName = SEO_Main.emptyStr;
            return copy;
        }

        public void SetManualSelEngine(string engineNameInput)
        {
            engineName = engineNameInput;
            GetBestEngine();
        }

        public void SetPlanet(string planetInput)
        {
            var planet = FlightGlobals.Bodies.FirstOrDefault(b => b.bodyName == planetInput);
            if (planet == null) return;
            planetNameStr = planetInput;
            surfaceGravity = (float)(planet.gravParameter / (planet.Radius * planet.Radius));
            altitude = (float)planet.atmosphereDepth;
        }

        // 求解器按高度查气压；把参考压力换算成高度，应用后面板仍可手动微调。
        internal bool SetMissionEnvironment(bool launch, bool ascent)
        {
            var body = FlightGlobals.Bodies.FirstOrDefault(b => b.bodyName == planetNameStr);
            if (body == null || !(SEO_Main.standardAtm > 0f)) return false;
            float top = (float)body.atmosphereDepth;
            altitude = launch ? 0f : top;
            if (ascent && top > 0f)
            {
                float low = 0f, high = top;
                for (int i = 0; i < 22; i++)
                {
                    float mid = (low + high) / 2f;
                    if (FlightGlobals.getStaticPressure(mid, body) > 0.1 * SEO_Main.standardAtm) low = mid;
                    else high = mid;
                }
                altitude = low;
            }
            useVacuum = altitude >= top;
            return true;
        }

        internal void MatchEnvironment(StageConfig source)
        {
            planetNameStr = source.planetNameStr;
            surfaceGravity = source.surfaceGravity;
            altitude = source.altitude;
            useVacuum = source.useVacuum;
        }

        void ResetShipSpecs()
        {
            engineQty = 0;
            trueDv = 0;
            trueTwr = 0;
        }


        public void GetBestEngine()
        {
            fuelUsed = 0f;
            failureReason = string.Empty;
            if (original != null && lockEngine)
            {
                SolveOriginal();
                return;
            }
            if (!SEO_Main.engineData.ContainsKey(engineName))
            {
                //Debug.Log("career avtivated");
                engineName = SEO_Main.emptyStr;
            }

            if (targetDv == 0)
            {
                if (!manualMode && !lockEngine) engineName = SEO_Main.emptyStr;
                stageWeight = payloadMass;
                ResetShipSpecs();
                return;
            }
            else if (!(payloadMass > 0f && payloadMass < float.MaxValue))
            {
                if (!manualMode && !lockEngine) engineName = SEO_Main.emptyStr;
                stageWeight = float.MaxValue;
                ResetShipSpecs();
                return;
            }

            float truePayload = payloadMass + additionalMass;
            float atm = SEO_OptimizationCache.GetAtmosphere(planetNameStr, altitude);
            (string Name, float weight, float wdr, float weightTotal, float twr, float dv, float fuelMass, int qtyEng) shipSpecs;

            if (manualMode || lockEngine || keepEngine)
            {
                shipSpecs = GetShipSpecs(engineName, truePayload, atm);
            }
            else
            {
                shipSpecs = GetBestEngineSelection(truePayload, atm);
            }

            if (!(shipSpecs.weightTotal > 0f && shipSpecs.weightTotal < float.MaxValue && shipSpecs.twr >= targetTwr)
                || (filterT && shipSpecs.qtyEng > qtyFilter))
            {
                if (!manualMode && !lockEngine) engineName = shipSpecs.Name ?? SEO_Main.emptyStr;
                stageWeight = float.MaxValue;
                ResetShipSpecs();
            }
            else
            {
                engineName = shipSpecs.Name;
                stageWeight = shipSpecs.weightTotal;
                engineQty = shipSpecs.qtyEng;

                trueDv = shipSpecs.dv;
                trueTwr = shipSpecs.twr;
                fuelUsed = shipSpecs.fuelMass;
            }
        }

        /// <summary>
        /// Engine ranking is by far the most expensive step of an optimization run, and neighbouring
        /// allocations usually ask for almost the same thing. Cache just the winning configuration.
        /// </summary>
        private (string Name, float weight, float wdr, float weightTotal, float twr, float dv, float fuelMass, int qtyEng)
            GetBestEngineSelection(float truePayload, float atm)
        {
            SEO_StageWindow.EnsureDefaultFuelSelection();


            SEO_OptimizationCache.Selection cached;
            // 固定结构和燃料上限随原船改变，不能复用自由设计的选型缓存。
            if (original != null) return GetTopEngineList(SEO_StageWindow.selectedFuelGlobal).FirstOrDefault();
            if (SEO_OptimizationCache.TryGetSelection(atm, truePayload, targetDv, targetTwr, constrainOp, filterT, qtyFilter, strictMode || lockTwr, surfaceGravity, out cached))
            {
                return (cached.Name, cached.Weight, cached.Wdr, cached.WeightTotal, cached.Twr, cached.Dv, cached.FuelMass, cached.QtyEng);
            }

            var best = GetTopEngineList(SEO_StageWindow.selectedFuelGlobal).FirstOrDefault();

            SEO_OptimizationCache.Selection stored;
            stored.Name = best.Name;
            stored.Weight = best.weight;
            stored.Wdr = best.wdr;
            stored.WeightTotal = best.weightTotal;
            stored.Twr = best.twr;
            stored.Dv = best.dv;
            stored.FuelMass = best.fuelMass;
            stored.QtyEng = best.qtyEng;
            SEO_OptimizationCache.StoreSelection(atm, truePayload, targetDv, targetTwr, constrainOp, filterT, qtyFilter, strictMode || lockTwr, surfaceGravity, stored);

            return best;
        }

        public List<(string Name, float weight, float wdr, float weightTotal, float twr, float dv, float fuelMass, int qtyEng)> GetTopEngineList(HashSet<string> selectedFuel)
        {
            float truePayload = payloadMass + additionalMass;
            float atm = SEO_OptimizationCache.GetAtmosphere(planetNameStr, altitude);

            return selectedFuel
                .Where(fuel => SEO_Main.groupedEngines.ContainsKey(fuel))
                .SelectMany(fuel => SEO_Main.groupedEngines[fuel])
                .Where(engineName => !SEO_Main.blacklistEngines.Contains(engineName))
                .Select(engineName => GetShipSpecs(engineName, truePayload, atm))
                .Where(e => e.weightTotal < float.MaxValue)
                .Where(e => !filterT || e.qtyEng <= qtyFilter)
                .OrderBy(e => constrainOp == 0 ? e.weightTotal : e.fuelMass)
                .Take(10)
                .ToList();
        }

        public (string Name, float weight, float wdr, float weightTotal, float twr, float dv, float fuelMass, int qtyEng) GetShipSpecs(string engineName, float truePayload, float atm)
        {
            var data = SEO_Main.engineData[engineName];
            var performance = GetIspAndThrust(engineName, data.internalName, atm, data.modeIdx);
            var extra = SEO_Main.additionalWeight[engineName];
            float weight = data.weight + (extra.toggle ? extra.addiWeight : 0f);
            int reused = keepEngine ? nextStageEngineQty : 0;
            // Δv 统一按真空比冲计；推力取点火参考气压，两者不可混用。
            float exhaust = SEO_Main.standardGravity * GetIspAndThrust(engineName, data.internalName, 0f, data.modeIdx).isp;
            StageMath.Point point;
            if (original != null)
            {
                float structure = original.FixedMass - original.EngineMass;
                if (!(structure >= -0.00001f && original.EngineMass > 0 && additionalMass >= 0))
                    return (engineName, weight, data.wdr, float.MaxValue, 0, 0, 0, 0);
                point = StageMath.SolveFixed(truePayload + Math.Max(0, structure), original.PropellantMass,
                    exhaust, performance.thrust / surfaceGravity, weight, targetDv, targetTwr, 0);
            }
            else point = StageMath.Solve(truePayload - reused * weight, weight, performance.thrust,
                exhaust, data.wdr, surfaceGravity, targetDv, targetTwr, constrainOp == 1, true,
                minQty: Math.Max(1, reused));
            return (engineName, weight, data.wdr, point.Engines == 0 ? float.MaxValue : point.Wet,
                point.Twr, point.Dv, point.Fuel, point.Engines);
        }

        internal string PerformanceSummary()
        {
            float seaDv, seaTwr, vacuumTwr;
            if (original != null && lockEngine)
            {
                seaDv = trueDv * original.DvAsl / original.Dv;
                seaTwr = original.TwrAsl * original.Mass / stageWeight;
                vacuumTwr = original.Twr * original.Mass / stageWeight;
            }
            else
            {
                if (!SEO_Main.engineData.TryGetValue(engineName, out var data)) return string.Empty;
                var sea = GetIspAndThrust(engineName, data.internalName, 1f, data.modeIdx);
                var vacuum = GetIspAndThrust(engineName, data.internalName, 0f, data.modeIdx);
                seaDv = trueDv * sea.isp / vacuum.isp;
                seaTwr = engineQty * sea.thrust / (stageWeight * surfaceGravity);
                vacuumTwr = engineQty * vacuum.thrust / (stageWeight * surfaceGravity);
            }
            return Localizer.Format("#LOC_SHIPENGOP_planDetail", seaDv.ToString("F0"), seaTwr.ToString("F2"),
                trueDv.ToString("F0"), vacuumTwr.ToString("F2"), fuelUsed.ToString("F3"));
        }
        //float GetIsp(string internalName, float atm, int modeIdx)
        //{
        //    var part = PartLoader.LoadedPartsList.FirstOrDefault(p => p.name == internalName);
        //    if (part.partPrefab.Modules.Contains("ModuleEngines") || part.partPrefab.Modules.Contains("ModuleEnginesFX"))
        //    {
        //        if ( modeIdx == 0)
        //        {               
        //            var engineModule = part?.partPrefab?.Modules.GetModule<ModuleEngines>();

        //            if (part == null || engineModule == null) { return 0f; }

        //            //Debug.Log(internalName);
        //            //Debug.Log(part.title);
        //            //Debug.Log("atm = " + atm.ToString());
        //            return engineModule.atmosphereCurve.Evaluate(atm);
        //        }
        //        else
        //        {
        //            var multiModeModule = part.partPrefab.Modules.GetModule<MultiModeEngine>();

        //            string engineMode = modeIdx == 1 ? multiModeModule.primaryEngineID : multiModeModule.secondaryEngineID;

        //            //Debug.Log(part.title);
        //            var engineModule = part.partPrefab.FindModulesImplementing<ModuleEngines>().FirstOrDefault(e => e.engineID == engineMode);
        //            //Debug.Log(engineMode);
        //            //Debug.Log(engineModule.atmosphereCurve.Evaluate(atm));
        //            return engineModule.atmosphereCurve.Evaluate(atm);
        //        }
        //    }
        //    else
        //    { return GetIspRF(part, atm); }
        //}

        (float isp, float thrust) GetIspAndThrust(string name, string internalName, float atm, int modeIdx)
        {
            int engineId = SEO_OptimizationCache.GetEngineId(name);
            int atmBucket = SEO_OptimizationCache.QuantizeAtmosphere(atm);

            SEO_OptimizationCache.EnginePerformance cached;
            if (SEO_OptimizationCache.TryGetEngine(engineId, atmBucket, modeIdx, out cached))
                return (cached.Isp, cached.Thrust);

            var part = SEO_OptimizationCache.GetPart(internalName);
            float realIsp;
            float realThrust;
            if (part == null || part.partPrefab == null) return (0f, 0f);

            if (part.partPrefab.Modules.Contains("ModuleEngines") || part.partPrefab.Modules.Contains("ModuleEnginesFX"))
            {
                ModuleEngines engineModule = null;
                if (modeIdx == 0)
                {
                    engineModule = part.partPrefab.Modules.GetModule<ModuleEngines>();
                }
                else
                {
                    var multiModeModule = part.partPrefab.Modules.GetModule<MultiModeEngine>();
                    if (multiModeModule == null) return (0f, 0f);

                    string engineMode = modeIdx == 1 ? multiModeModule.primaryEngineID : multiModeModule.secondaryEngineID;
                    engineModule = part.partPrefab.FindModulesImplementing<ModuleEngines>().FirstOrDefault(e => e.engineID == engineMode);
                }

                if (engineModule == null) return (0f, 0f);

                float seaLevelIsp = engineModule.atmosphereCurve.Evaluate(0);
                if (seaLevelIsp == 0f) return (0f, 0f);
                realIsp = engineModule.atmosphereCurve.Evaluate(atm);
                realThrust = (realIsp / seaLevelIsp) * engineModule.maxThrust;
                SEO_OptimizationCache.StoreEngine(engineId, atmBucket, modeIdx, realIsp, realThrust);
                return (realIsp, realThrust);
            }
            else
            { return GetIspAndThrustRF(name, part, atm, modeIdx); }
        }

        (float isp, float thrust) GetIspAndThrustRF(string name, AvailablePart part, float atm, int modeIdx)
        {
            int engineId = SEO_OptimizationCache.GetEngineId(name);
            int atmBucket = SEO_OptimizationCache.QuantizeAtmosphere(atm);

            SEO_OptimizationCache.EnginePerformance cached;
            if (SEO_OptimizationCache.TryGetEngine(engineId, atmBucket, modeIdx, out cached))
                return (cached.Isp, cached.Thrust);

            var moduleConfig = part.partPrefab.Modules.GetModule<ModuleEngineConfigs>();
            if (moduleConfig == null || moduleConfig.configs == null || modeIdx >= moduleConfig.configs.Count) return (0f, 0f);
            var config = moduleConfig.configs[modeIdx];
            float realIsp;
            float realThrust;
            float maxIsp;
            //var config = part.partPrefab.Modules.GetModule<ModuleEngineConfigs>().configs[modeIdx];
            ConfigNode atmosphereCurveNode = config.GetNode("atmosphereCurve");
            if (atmosphereCurveNode != null)
            {
                FloatCurve atmCurve = new FloatCurve();
                atmCurve.Load(atmosphereCurveNode);

                maxIsp = atmCurve.Evaluate(0);
                realIsp = atmCurve.Evaluate(atm);

            }
            else
            {
                TechLevel cTL = new TechLevel();
                ConfigNode techNodes = moduleConfig.techNodes;

                if (!cTL.Load(config, techNodes, moduleConfig.engineType, moduleConfig.techLevel))
                    cTL = null;

                float.TryParse(config.GetValue("IspV"), out float ispV);
                float.TryParse(config.GetValue("IspSL"), out float ispSL);

                FloatCurve newAtmoCurve = Utilities.Mod(cTL.AtmosphereCurve, ispSL, ispV);

                maxIsp = newAtmoCurve.Evaluate(0);
                realIsp = newAtmoCurve.Evaluate(atm);
            }
            realThrust = SEO_Main.engineData[name].thrust * realIsp / maxIsp;

            if (maxIsp > 0f) SEO_OptimizationCache.StoreEngine(engineId, atmBucket, modeIdx, realIsp, realThrust);
            return (realIsp,  realThrust);
        }

        float GetIspRF (AvailablePart part, float atm)
        {
            var engineModuleRF = part?.partPrefab?.Modules.GetModule<ModuleEnginesRF>();
            return engineModuleRF.atmCurveIsp.Evaluate(atm);
        }

    }
}
