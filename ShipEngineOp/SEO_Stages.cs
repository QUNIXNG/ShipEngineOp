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
        public bool strictMode = false;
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

            if (shipSpecs.weightTotal == float.MaxValue || shipSpecs.weightTotal == 0)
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
            if (SEO_OptimizationCache.TryGetSelection(atm, truePayload, targetDv, targetTwr, constrainOp, filterT, qtyFilter, strictMode, surfaceGravity, out cached))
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
            SEO_OptimizationCache.StoreSelection(atm, truePayload, targetDv, targetTwr, constrainOp, filterT, qtyFilter, strictMode, surfaceGravity, stored);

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
            var point = StageMath.Solve(truePayload - reused * weight, weight, performance.thrust,
                SEO_Main.standardGravity * performance.isp, data.wdr, surfaceGravity, targetDv, targetTwr,
                constrainOp == 1, strictMode,
                minQty: Math.Max(1, reused));
            return (engineName, weight, data.wdr, point.Engines == 0 ? float.MaxValue : point.Wet,
                point.Twr, point.Dv, point.Fuel, point.Engines);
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
