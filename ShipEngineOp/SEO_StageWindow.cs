using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using KSP.Localization;
using UnityEngine;

namespace ShipEngineOptimization
{
    public class SEO_StageWindow
    {
        public static List<StageConfig> stageList = new List<StageConfig>();
        public static Vector2 scrollPosition_fuelGlobal = Vector2.zero;
        public static Vector2 scrollPosition_eng = Vector2.zero;
        public static Vector2 scrollPosition_stages = Vector2.zero;

        public static HashSet<string> selectedFuelGlobal = new HashSet<string>();
        private static bool fuelDefaultsApplied;
        public static HashSet<string> selectedFuelStage = new HashSet<string>();

        //public static int selectedStageIndex;
        public static StageConfig selectedStageForEngine;

        // Long-running optimizer state: the UI shows progress instead of freezing mid-click.
        public static bool operationRunning;
        private static Rect operationWindowRect;
        public static float optimizationProgress;
        public static bool optimizationCancelled;
        public static string operationLabel = string.Empty;
        public static StageConfig selectedStageForPlanet;

        // Craft snapshot taken by "read current vessel", used for the before/after table.
        public static List<SEO_ShipReader.StageSnapshot> currentSnapshots = new List<SEO_ShipReader.StageSnapshot>();
        public static float currentTotalMass;
        private static Vector2 comparisonScroll;
        public static bool simplifyStages;
        /// <summary>Total delta-v the optimizer has to distribute across the selected stages.</summary>
        public static float targetTotalDv;
        /// <summary>Keep each stage's own TWR target instead of copying the first stage's.</summary>
        public static bool perStageTwr = true;
        //static int division = 7;

        // Label/field widths are fixed so rows line up in columns instead of drifting with text length.
        private const float labelWidth = 110f;
        private const float valueWidth = 130f;
        private const float inputLabelWidth = 150f;
        private const float inputWidth = 80f;
        private const float statLabelWidth = 96f;
        private const float statValueWidth = 62f;
        private static readonly Color warnColor = new Color(1f, 0.72f, 0.25f);

        /// <summary>Compact "before / after" table: current craft versus the optimizer result.</summary>
        private static void DrawComparisonTable()
        {
            if (currentSnapshots.Count == 0) return;
            float optimizedMass = CachedTotalMass();

            Recommendation preview = recommendations.Count > 0 ? recommendations[Mathf.Clamp(selectedRecommendation, 0, recommendations.Count - 1)] : null;
            float comparisonMass = preview != null ? preview.Mass : (resultValid ? optimizedMass : 0f);
            GUILayout.BeginVertical(GUI.skin.box, GUILayout.Width(560f));

            GUILayout.BeginHorizontal();
            GUILayout.Label(Localizer.Format("#LOC_SHIPENGOP_table_stage"), GUILayout.Width(28f));
            GUILayout.Label(Localizer.Format("#LOC_SHIPENGOP_table_dv"), GUILayout.Width(94f));
            GUILayout.Label(Localizer.Format("#LOC_SHIPENGOP_table_twr"), GUILayout.Width(80f));
            GUILayout.Label(Localizer.Format("#LOC_SHIPENGOP_table_mass"), GUILayout.Width(86f));
            GUILayout.Label(Localizer.Format("#LOC_SHIPENGOP_table_engine"));
            GUILayout.EndHorizontal();

            // Topmost stage first: matches how the rocket reads from the top down.
            comparisonScroll = GUILayout.BeginScrollView(comparisonScroll, GUILayout.Height(Math.Min(120f, 32f * currentSnapshots.Count + 6f)));
            for (int i = currentSnapshots.Count - 1; i >= 0; i--)
            {
                SEO_ShipReader.StageSnapshot snapshot = currentSnapshots[i];
                // Only show optimised values when they still describe the current inputs.
                bool previewRemoved = preview != null ? preview.Removed[i] : resultValid && stageList[i].targetDv <= 0f;
                bool hasResult = resultValid && i < stageList.Count && !previewRemoved;
                bool hasPreview = preview != null && i < preview.Stages.Length && !preview.Removed[i];
                float newDv = hasPreview ? preview.Stages[i].trueDv : (hasResult ? stageList[i].trueDv : 0f);
                float newTwr = hasPreview ? preview.Stages[i].trueTwr : (hasResult ? stageList[i].trueTwr : 0f);
                float newMass = hasPreview ? preview.Stages[i].stageWeight : (hasResult ? stageList[i].stageWeight : 0f);
                string newEngine = hasPreview ? preview.Stages[i].engineName : (hasResult ? stageList[i].engineName : string.Empty);
                bool showResult = hasResult || hasPreview;

                GUILayout.BeginHorizontal();
                GUILayout.Label(snapshot.Stage.ToString(), GUILayout.Width(28f));
                GUILayout.Label(previewRemoved ? Localizer.Format("#LOC_SHIPENGOP_stageRemoved") : (showResult ? FormatDelta(snapshot.Dv, newDv, "F0") : snapshot.Dv.ToString("F0")), GUILayout.Width(94f));
                GUILayout.Label(previewRemoved ? Localizer.Format("#LOC_SHIPENGOP_stageRemoved") : (showResult ? FormatDelta(snapshot.Twr, newTwr, "F2") : snapshot.Twr.ToString("F2")), GUILayout.Width(80f));
                GUILayout.Label(previewRemoved ? Localizer.Format("#LOC_SHIPENGOP_stageRemoved") : (showResult ? FormatDelta(snapshot.Mass, newMass, "G3") : snapshot.Mass.ToString("G3")), GUILayout.Width(86f));

                int newEngineCount = hasPreview ? preview.Stages[i].engineQty : (hasResult ? stageList[i].engineQty : 0);
                string engineText = EngineCell(snapshot.EngineName, newEngine);
                if (snapshot.EngineCount > 0) engineText += " × " + snapshot.EngineCount;
                if (showResult && newEngineCount > 0) engineText += " → " + newEngineCount;
                GUILayout.Label(previewRemoved ? Localizer.Format("#LOC_SHIPENGOP_stageRemoved") : engineText, GUILayout.Width(190f));
                GUILayout.EndHorizontal();
            }

            GUILayout.EndScrollView();
            GUILayout.BeginHorizontal();
            GUILayout.Label(Localizer.Format("#LOC_SHIPENGOP_table_total"), GUILayout.Width(160f));
            GUILayout.Label(FormatDelta(currentTotalMass, comparisonMass, "G4"));
            GUILayout.EndHorizontal();
            GUILayout.EndVertical();
        }

        private static void DrawRecommendationPanel()
        {
            if (operationRunning)
            {
                GUILayout.Label(operationLabel + " " + Mathf.RoundToInt(Mathf.Clamp01(optimizationProgress) * 100f) + " %");
                return;
            }
            if (recommendationSignature != ComputeStageSignature() && (recommendations.Count > 0 || optimizationMessage.Length > 0))
                SetStatus("#LOC_SHIPENGOP_inputsChanged");
            if (!string.IsNullOrEmpty(optimizationMessage))
            {
                GUILayout.Label(optimizationMessage, GUILayout.Width(560f));
                return;
            }
            if (recommendations.Count == 0) return;
            selectedRecommendation = Mathf.Clamp(selectedRecommendation, 0, recommendations.Count - 1);
            Recommendation current = recommendations[selectedRecommendation];
            GUILayout.BeginHorizontal();
            GUILayout.Label(Localizer.Format("#LOC_SHIPENGOP_recommendationSummary",
                selectedRecommendation + 1, recommendations.Count, current.ActiveStages, current.Mass.ToString("G4"),
                (current.BaselineMass - current.Mass).ToString("G4")), GUILayout.Width(410f));
            if (GUILayout.Button("<", GUILayout.Width(24f))) selectedRecommendation = (selectedRecommendation + recommendations.Count - 1) % recommendations.Count;
            if (GUILayout.Button(">", GUILayout.Width(24f))) selectedRecommendation = (selectedRecommendation + 1) % recommendations.Count;
            if (GUILayout.Button(Localizer.Format("#LOC_SHIPENGOP_applyRecommendation"), GUILayout.Width(130f)))
                ApplyRecommendation(current);
            GUILayout.EndHorizontal();
        }
        private static readonly List<Recommendation> recommendations = new List<Recommendation>();
        private static int selectedRecommendation;
        private static int recommendationSignature = int.MinValue;
        private static string optimizationMessage = string.Empty;

        private sealed class Recommendation
        {
            public StageConfig[] Stages;
            public float BaselineMass;
            public bool[] Removed;
            public float Mass;
            public int ActiveStages;
        }

        private static readonly Color vacuumTint = new Color(0.42f, 0.70f, 1f);
        private static readonly Color atmosphereTint = new Color(1f, 0.76f, 0.38f);

        private static string EngineCell(string current, string recommended)
        {
            string before = string.IsNullOrEmpty(current) ? "-" : Shorten(current);
            if (string.IsNullOrEmpty(recommended) || recommended == current) return before;
            return before + " → " + Shorten(recommended);
        }

        /// <summary>Drop the quoted suffix so long part titles fit on one row.</summary>
        private static string Shorten(string title)
        {
            if (string.IsNullOrEmpty(title)) return string.Empty;
            int cut = title.IndexOf('“');
            if (cut < 0) cut = title.IndexOf('"');
            string head = cut > 0 ? title.Substring(0, cut) : title;
            return head.Length > 15 ? head.Substring(0, 15) + "…" : head;
        }

        private static void ForgetComparison()
        {
            currentSnapshots.Clear();
            currentTotalMass = 0f;
            cachedSignature = resultSignature = null;
            recommendations.Clear();
            optimizationMessage = string.Empty;
        }

        private static void SetStatus(string key)
        {
            recommendations.Clear();
            recommendationSignature = ComputeStageSignature();
            optimizationMessage = Localizer.Format(key);
        }

        private static void ReadVessel()
        {
            if (operationRunning) return;
            var rows = new List<SEO_ShipReader.StageSnapshot>();
            if (!SEO_ShipReader.TryRead(rows, out float payload, out float mass))
            {
                SetStatus("#LOC_SHIPENGOP_readFailed");
                return;
            }
            if (!SEO_ShipReader.ApplyToStageList(rows, payload))
            {
                SetStatus("#LOC_SHIPENGOP_payloadUnknown");
                return;
            }
            ForgetComparison();
            currentSnapshots = rows;
            currentTotalMass = mass;
            targetTotalDv = rows.Sum(s => s.Dv);
            scrollPosition_stages = Vector2.zero;
            comparisonScroll = Vector2.zero;
            SEO_Main.showStageEngWindow = false;
            StartOptimization(CoOptimizeSelectedStages());
        }

        private static string FormatDelta(float before, float after, string format)
        {
            if (after <= 0f || float.IsInfinity(after) || after == float.MaxValue)
            {
                return before.ToString(format);
            }
            return before.ToString(format) + " → " + after.ToString(format);
        }

        /// <summary>Cheap signature of everything the optimizer reads, used to debounce auto runs.</summary>

        public static void DrawStageWindow(int windowID)
        {
            EnsureDefaultFuelSelection();
            if (GUI.Button(new Rect(SEO_Main.StageWndRect.size.x - 17, 2, 15, 15), "X", SEO_Main.smallButton))
            {
                SEO_Main.showStageWindow = false;
            }
            if (GUI.Button(new Rect(SEO_Main.StageWndRect.size.x - 32, 2, 15, 15), new GUIContent("?", Localizer.Format("#LOC_SHIPENGOP_tooltips_toggleTooltips")), SEO_Main.smallButton))
            {
                SEO_Main.showTooltip = !SEO_Main.showTooltip;
            }

            if (stageList.Count < 1)
            {
                stageList.Add(new StageConfig());
            }

            bool wasEnabled = GUI.enabled;
            GUI.enabled = wasEnabled && !operationRunning;
            GUILayout.BeginHorizontal();

            GUILayout.BeginVertical();
            GUILayout.Label(new GUIContent(Localizer.Format("#LOC_SHIPENGOP_stageWindow_propellantFilter"), Localizer.Format("#LOC_SHIPENGOP_tooltips_fuelFilter")));
            scrollPosition_fuelGlobal = GUILayout.BeginScrollView(scrollPosition_fuelGlobal, GUILayout.Width(300), GUILayout.Height(100));
            selectedFuelGlobal = GetFuelFilter(selectedFuelGlobal);
            GUILayout.EndScrollView();

            GUILayout.BeginHorizontal();
            //GUILayout.Space(20);
            GUILayout.Label("", GUILayout.ExpandWidth(true));
            SEO_Main.ToggleCareer();
            GUILayout.EndHorizontal();

            GUILayout.EndVertical();

            GUILayout.BeginVertical();

            SEO_Main.PayloadInput(ReadVessel);

            GUILayout.Label(new GUIContent(Localizer.Format("#LOC_SHIPENGOP_quickStart"), Localizer.Format("#LOC_SHIPENGOP_tooltips_quickStart")), GUILayout.Width(560f));

            RefreshStageSummaryCache();
            bool showCraft = currentSnapshots.Count > 0 && !resultValid;
            float totalDv = showCraft ? currentSnapshots.Sum(s => s.Dv) : cachedDv;
            float totalMass = showCraft ? currentTotalMass : cachedMass;

            GUILayout.BeginHorizontal();
            GUILayout.Label(Localizer.Format("#LOC_SHIPENGOP_stageWindow_totalDv"), GUILayout.Width(labelWidth));
            GUILayout.Label(totalDv.ToString("F0") + " " + Localizer.Format("#LOC_SHIPENGOP_units_metersPerSecond"), GUILayout.Width(valueWidth));
            GUILayout.EndHorizontal();

            GUILayout.BeginHorizontal();
            GUILayout.Label(Localizer.Format("#LOC_SHIPENGOP_shipSpecs_totalMass"), GUILayout.Width(labelWidth));
            GUILayout.Label(totalMass == float.MaxValue ? Localizer.Format("#LOC_SHIPENGOP_infinity") : (totalMass.ToString("G3") + " " + Localizer.Format("#LOC_SHIPENGOP_units_tons")), GUILayout.Width(valueWidth));
            GUILayout.EndHorizontal();

            GUILayout.BeginHorizontal();
            GUILayout.Label(new GUIContent(Localizer.Format("#LOC_SHIPENGOP_totalDvTarget"), Localizer.Format("#LOC_SHIPENGOP_tooltips_totalDvTarget")), GUILayout.Width(labelWidth));
            string shownDv = targetTotalDv <= 0f ? string.Empty : targetTotalDv.ToString("F0");
            string dvField = GUILayout.TextField(shownDv, 7, GUILayout.Width(inputWidth));
            if (dvField != shownDv && float.TryParse(dvField, out float parsedTotalDv) && parsedTotalDv > 0f)
                targetTotalDv = parsedTotalDv;
            if (GUILayout.Button(Localizer.Format("#LOC_SHIPENGOP_useCraftDv")))
            {
                if (SEO_ShipReader.TryReadVacuumDv(out float craftDv))
                {
                    targetTotalDv = craftDv;
                    SetStatus("#LOC_SHIPENGOP_dvRead");
                }
                else SetStatus("#LOC_SHIPENGOP_readFailed");
            }
            GUILayout.EndHorizontal();

            GUILayout.BeginHorizontal();
            bool perStageTwrNow = GUILayout.Toggle(perStageTwr,
                new GUIContent(Localizer.Format("#LOC_SHIPENGOP_perStageTwr"), Localizer.Format("#LOC_SHIPENGOP_tooltips_perStageTwr")));
            if (perStageTwrNow != perStageTwr) perStageTwr = perStageTwrNow;
            simplifyStages = GUILayout.Toggle(simplifyStages, new GUIContent(Localizer.Format("#LOC_SHIPENGOP_simplifyStages"), Localizer.Format("#LOC_SHIPENGOP_tooltips_simplifyStages")));
            GUILayout.EndHorizontal();

            GUILayout.BeginHorizontal();
            GUILayout.Box(Localizer.Format("#LOC_SHIPENGOP_stageWindow_selectedStages") + " " + CachedSelectedStageList());
            if (GUILayout.Button(Localizer.Format("#LOC_SHIPENGOP_stageWindow_optimizeStaging")))
                StartOptimization(CoOptimizeSelectedStages());
            GUILayout.EndHorizontal();
            DrawRecommendationPanel();
            DrawComparisonTable();

            GUILayout.EndVertical();

            GUILayout.EndHorizontal();

            GUILayout.Space(6);
            GUILayout.BeginVertical();

        //Stage List Starts
            scrollPosition_stages = GUILayout.BeginScrollView(scrollPosition_stages, GUILayout.Width(600), GUILayout.Height(360));

            // Draw top stage first, matching the comparison table and the rocket itself.
            for (int drawIndex = stageList.Count - 1; drawIndex >= 0; drawIndex--)
            {
                StageConfig stage = stageList[drawIndex];
                GUILayout.BeginHorizontal(GUILayout.Width(580)); // Begin stage title
                if (stageList.Count > 1)
                {
                    if (GUILayout.Button("-", GUILayout.Width(20)))
                    {
                        stageList.Remove(stage);
                        ForgetComparison();
                        GUILayout.EndHorizontal();
                        break;
                    }
                }
                GUILayout.Box(Localizer.Format("#LOC_SHIPENGOP_stageWindow_stage") + stage.kspStage);
                GUILayout.EndHorizontal(); // End stage title

                GUILayout.BeginHorizontal(); // Begin stage stats

                    GUILayout.BeginVertical(GUILayout.Width(235)); // Begin left side

                //stage.manualMode = GUILayout.Toggle(stage.manualMode, Localizer.Format("#LOC_SHIPENGOP_stageWindow_manualMode"));

                        GUILayout.BeginHorizontal();
                GUILayout.Label(Localizer.Format("#LOC_SHIPENGOP_stageWindow_desiredDv"), GUILayout.Width(inputLabelWidth));
                string targetDvStr = GUILayout.TextField(stage.targetDv.ToString("F0"), 6, GUILayout.Width(inputWidth));
                float typedDvValue;
                if (float.TryParse(targetDvStr, out typedDvValue) && Mathf.Abs(typedDvValue - stage.targetDv) >= 0.5f)
                {
                    // Editing the box by hand pins the stage, same as typing in the table.
                    stage.targetDv = Mathf.Max(1f, Mathf.Round(typedDvValue));
                    stage.lockDv = true;
                }
                        GUILayout.EndHorizontal();

                        GUILayout.BeginHorizontal();
                GUILayout.Label(Localizer.Format("#LOC_SHIPENGOP_stageWindow_desiredTwr"), GUILayout.Width(inputLabelWidth));
                string targetTwrStr = GUILayout.TextField(stage.targetTwr.ToString("F2"), 6, GUILayout.Width(inputWidth));
                float typedTwrValue;
                if (float.TryParse(targetTwrStr, out typedTwrValue) && typedTwrValue > 0f &&
                    Mathf.Abs(typedTwrValue - stage.targetTwr) >= 0.005f)
                {
                    stage.targetTwr = Mathf.Max(0.01f, Mathf.Round(typedTwrValue * 100f) / 100f);
                    stage.lockTwr = true;
                }
                        GUILayout.EndHorizontal();

                        GUILayout.BeginHorizontal();
                GUILayout.Label(new GUIContent(Localizer.Format("#LOC_SHIPENGOP_stageWindow_extraMass"), Localizer.Format("#LOC_SHIPENGOP_tooltips_extraMass")), GUILayout.Width(inputLabelWidth));
                string addiMassStr = GUILayout.TextField(stage.additionalMass.ToString(stage.additionalMass == 0 ? "F2" : ""), 7, GUILayout.Width(inputWidth));
                float.TryParse(addiMassStr, out stage.additionalMass);
                        GUILayout.EndHorizontal();

                        GUILayout.BeginHorizontal();
                //stage.strictMode = GUILayout.Toggle(stage.strictMode, new GUIContent(Localizer.Format("#LOC_SHIPENGOP_stageWindow_strictMode"), Localizer.Format("#LOC_SHIPENGOP_tooltips_strictMode")));
                stage.constrainOp = SetConstrain(stage.constrainOp);
                        GUILayout.EndHorizontal();

                        GUILayout.BeginHorizontal();
                stage.filterT = GUILayout.Toggle(stage.filterT, Localizer.Format("#LOC_SHIPENGOP_stageWindow_QtyFilter"));
                if (stage.filterT)
                {
                    stage.qtyFilter = Mathf.RoundToInt(GUILayout.HorizontalSlider(stage.qtyFilter, 1, 21, GUILayout.Width(80)));
                    GUILayout.Label(stage.qtyFilter.ToString());
                }
                        GUILayout.EndHorizontal();

                GUILayout.Space(3);
                SEO_Main.GetAtm(stage);

                    GUILayout.EndVertical(); // End left side

                GUILayout.Space(10);

                    GUILayout.BeginVertical(GUILayout.Width(320)); // Begin right side

                        GUILayout.BeginHorizontal();
                stage.manualMode = GUILayout.Toggle(stage.manualMode, Localizer.Format("#LOC_SHIPENGOP_stageWindow_manualMode"));
                stage.keepEngine = GUILayout.Toggle(stage.keepEngine, new GUIContent(Localizer.Format("#LOC_SHIPENGOP_stageWindow_keepEngine"), Localizer.Format("#LOC_SHIPENGOP_tooltips_asparagusStaging")));
                        GUILayout.EndHorizontal();

                if (drawIndex == stageList.Count - 1)
                { stage.keepEngine = false; }
                else if (stage.keepEngine)
                {
                    stage.includeInOp = stageList[drawIndex + 1].includeInOp;
                }
                //GUILayout.EndVertical();

                //GUILayout.Label(stage.engineName);
                if (stage.manualMode)
                {
                    if (GUILayout.Button(new GUIContent(stage.engineName, Localizer.Format("#LOC_SHIPENGOP_tooltips_stageEngineManualMode")), SEO_Main.engineNameButton, GUILayout.Width(320)))
                    {
                        //selectedFuelStage = selectedFuelGlobal;
                        selectedFuelStage.Clear();
                        selectedFuelStage.UnionWith(selectedFuelGlobal);
                        selectedStageForEngine = stage;
                        //selectedStageIndex = stageList.IndexOf(stage);
                        //stage.manualSelEngine = stage.engineName;
                        SEO_Main.showStageEngWindow = true;
                    }
                }
                else { GUILayout.Box(new GUIContent(stage.engineName, Localizer.Format("#LOC_SHIPENGOP_tooltips_stageEngineAutoMode")), SEO_Main.engineNameBox, GUILayout.Width(320)); }

                        GUILayout.BeginHorizontal(); // Begin right side columns
                            GUILayout.BeginVertical(GUILayout.Width(160)); // Begin right side column 1

                stage.strictMode = GUILayout.Toggle(stage.strictMode, new GUIContent(Localizer.Format("#LOC_SHIPENGOP_stageWindow_strictMode"), Localizer.Format("#LOC_SHIPENGOP_tooltips_strictMode")));
                GUILayout.Space(3);
                if (stage.stageWeight != float.MaxValue)
                {
                    GUILayout.BeginHorizontal();
                    GUILayout.Label(Localizer.Format("#LOC_SHIPENGOP_shipSpecs_engineQty"), GUILayout.Width(statLabelWidth));
                    GUILayout.Label(stage.engineQty.ToString(), GUILayout.Width(statValueWidth));
                    GUILayout.EndHorizontal();

                    GUILayout.BeginHorizontal();
                    GUILayout.Label(Localizer.Format("#LOC_SHIPENGOP_stageWindow_stageMass"), GUILayout.Width(statLabelWidth));
                    GUILayout.Label(stage.stageWeight.ToString("G3") + " " + Localizer.Format("#LOC_SHIPENGOP_units_tons"), GUILayout.Width(statValueWidth));
                    GUILayout.EndHorizontal();

                    if (stage.trueTwr < stage.targetTwr || stage.trueDv < stage.targetDv) { GUI.color = warnColor; }
                    GUILayout.BeginHorizontal();
                    GUILayout.Label(stage.constrainOp == 0 ? Localizer.Format("#LOC_SHIPENGOP_shipSpecs_twr") : Localizer.Format("#LOC_SHIPENGOP_shipSpecs_dv"), GUILayout.Width(statLabelWidth));
                    GUILayout.Label(stage.constrainOp == 0
                        ? stage.trueTwr.ToString("F2")
                        : stage.trueDv.ToString("F0") + " " + Localizer.Format("#LOC_SHIPENGOP_units_metersPerSecond"), GUILayout.Width(statValueWidth));
                    GUILayout.EndHorizontal();
                    GUI.color = Color.white;
                }
                            GUILayout.EndVertical(); // End right side column 1

                            GUILayout.BeginVertical(); // Begin right side column 2
                    
            stage.includeInOp = GUILayout.Toggle(stage.includeInOp, new GUIContent(Localizer.Format("#LOC_SHIPENGOP_stageWindow_includeInOp"), Localizer.Format("#LOC_SHIPENGOP_tooltips_includeOptimizing")));
            if (GUILayout.Button(new GUIContent(Localizer.Format("#LOC_SHIPENGOP_stageWindow_splitStage"), Localizer.Format("#LOC_SHIPENGOP_tooltips_automaticSplit")), GUILayout.Width(100), GUILayout.Height(60)))
            {
                StartOptimization(CoSplitSelectedStage(stage));
            }
                            GUILayout.EndVertical(); // End right side column 2
                
                        GUILayout.EndHorizontal(); // End right side columns

                    GUILayout.EndVertical(); // End right side

                GUILayout.EndHorizontal(); // End stage stats

                GUILayout.Space(5);
            }

            if (GUILayout.Button("+"))
            {
                stageList.Add(new StageConfig { kspStage = stageList.Max(s => s.kspStage) + 1 });
                ForgetComparison();
            }


            GUILayout.EndScrollView();
            GUILayout.EndVertical();
            GUI.enabled = wasEnabled;

            SEO_Main.DrawToolTip();
            GUI.DragWindow();
        }

        public static void DrawStageEngineWindow(int windowID)
        {
            if (GUI.Button(new Rect(SEO_Main.StageEngWndRect.size.x - 17, 2, 15, 15), "X", SEO_Main.smallButton))
            {
                SEO_Main.showStageEngWindow = false;
            }
            if (GUI.Button(new Rect(SEO_Main.StageEngWndRect.size.x - 32, 2, 15, 15), "?", SEO_Main.smallButton))
            {
                SEO_Main.showTooltip = !SEO_Main.showTooltip;
            }

            GUILayout.BeginVertical(GUILayout.Width(250));

            GUILayout.Label(Localizer.Format("#LOC_SHIPENGOP_stageWindow_propellantFilterManualMode"));
            scrollPosition_fuelGlobal = GUILayout.BeginScrollView(scrollPosition_fuelGlobal, GUILayout.Width(300), GUILayout.Height(100));
            //SEO_StageWindow fuelGlobalRef = new SEO_StageWindow();
            //selectedFuelStage = fuelGlobalRef.GetFuelFilter(selectedFuelStage);
            selectedFuelStage = GetFuelFilter(selectedFuelStage);
            GUILayout.EndScrollView();

            GUILayout.Space(20);

            //var topEngineList = stageList[selectedStageIndex].GetTopEngineList(selectedFuelStage);
            var topEngineList = selectedStageForEngine.GetTopEngineList(selectedFuelStage);

            GUILayout.Label(Localizer.Format("#LOC_SHIPENGOP_stageWindow_engineConfig"));
            scrollPosition_eng = GUILayout.BeginScrollView(scrollPosition_eng, GUILayout.Width(300), GUILayout.Height(500));
            foreach (var engine in topEngineList)
            {
                if (GUILayout.Button(engine.Name, SEO_Main.engineNameButton))
                {
                    //stageList[selectedStageIndex].SetManualSelEngine(engine.Name);
                    selectedStageForEngine.SetManualSelEngine(engine.Name);
                    SEO_Main.showStageEngWindow = false;
                    //selectedEngineInGross = engine.Name;
                    //showAssignEngine = true;
                }

                GUILayout.BeginHorizontal();
                GUILayout.Box(Localizer.Format("#LOC_SHIPENGOP_shipSpecs_totalMass") + engine.weightTotal.ToString("G3") + " " + Localizer.Format("#LOC_SHIPENGOP_units_tons"));
                GUILayout.Box(Localizer.Format("#LOC_SHIPENGOP_shipSpecs_fuelMass") + engine.fuelMass.ToString("G3") + " " + Localizer.Format("#LOC_SHIPENGOP_units_tons"));
                GUILayout.EndHorizontal();

                GUILayout.BeginHorizontal();
                GUILayout.Box(Localizer.Format("#LOC_SHIPENGOP_shipSpecs_engineQty") + engine.qtyEng.ToString());

                //if (engine.twr < stageList[selectedStageIndex].targetTwr) { GUI.color = Color.red; }
                if (engine.twr < selectedStageForEngine.targetTwr) { GUI.color = Color.red; }
                GUILayout.Box(selectedStageForEngine.constrainOp == 0 ?
                    //GUILayout.Box(stageList[selectedStageIndex].constrainOp == 0 ?
                    (Localizer.Format("#LOC_SHIPENGOP_shipSpecs_twr") + engine.twr.ToString("F2")) :
                    (Localizer.Format("#LOC_SHIPENGOP_shipSpecs_dv") + engine.dv.ToString("F0") + " " + Localizer.Format("#LOC_SHIPENGOP_units_metersPerSecond")));
                GUI.color = Color.white;

                GUILayout.EndHorizontal();

                GUILayout.Space(8);
            }

            GUILayout.EndScrollView();

            GUILayout.EndVertical();

            GUI.DragWindow();
        }

        static int SetConstrain(int oldConstrain)
        {
            GUIContent[] constrainGrid = new GUIContent[]
            {
                new GUIContent(SEO_GraphWindow.constrainOpStr[0], Localizer.Format("#LOC_SHIPENGOP_tooltips_constrainDv")),
                new GUIContent(SEO_GraphWindow.constrainOpStr[1], Localizer.Format("#LOC_SHIPENGOP_tooltips_constrainTwr"))
            };
            //int xSelection = GUILayout.SelectionGrid(oldConstrain, SEO_GraphWindow.constrainOpStr, 2);
            int xSelection = GUILayout.SelectionGrid(oldConstrain, constrainGrid, 2);
            if (xSelection != oldConstrain)
            {
                return xSelection;
            }

            return oldConstrain;
        }

        /// <summary>
        /// Auto mode needs at least one propellant group selected. Players almost never realise that,
        /// so preselect every usable group once instead of silently returning "no engine".
        /// </summary>
        /// <summary>Engine data was rebuilt (career filter, propellant ratios): drop stale fuel picks.</summary>
        public static void NotifyEngineDataRefreshed()
        {
            if (SEO_Main.groupedEngines == null) return;

            selectedFuelGlobal.RemoveWhere(fuel => !SEO_Main.groupedEngines.ContainsKey(fuel));
            selectedFuelStage.RemoveWhere(fuel => !SEO_Main.groupedEngines.ContainsKey(fuel));

            // If the rebuilt table invalidated every pick, fall back to selecting everything again.
            if (selectedFuelGlobal.Count == 0) fuelDefaultsApplied = false;

            cachedSignature = null;
        }

        public static void EnsureDefaultFuelSelection()
        {
            if (fuelDefaultsApplied) return;
            if (SEO_Main.groupedEngines == null || SEO_Main.groupedEngines.Count == 0) return;
            if (SEO_Main.fuelTypes == null || SEO_Main.fuelTypes.Length == 0) return;

            foreach (var fuel in SEO_Main.fuelTypes)
            {
                if (!SEO_Main.groupedEngines.ContainsKey(fuel)) continue;
                string first = SEO_Main.groupedEngines[fuel].FirstOrDefault();
                if (first == null || !SEO_Main.engineData.ContainsKey(first)) continue;
                if (SEO_Main.engineData[first].wdr == 1f) continue;
                if (fuel.IndexOf("IntakeAir", StringComparison.OrdinalIgnoreCase) >= 0) continue;
                selectedFuelGlobal.Add(fuel);
            }

            fuelDefaultsApplied = true;
        }

        public static HashSet<string> GetFuelFilter(HashSet<string> selectedFuelOld)
        {

            foreach (var fuel in SEO_Main.fuelTypes)
            {
                //if (fuel == "None") continue;
                if (!SEO_Main.groupedEngines.ContainsKey(fuel)) { continue; }
                else if (SEO_Main.engineData[SEO_Main.groupedEngines[fuel].FirstOrDefault()].wdr == 1f) { continue; }

                bool wasSelected = selectedFuelOld.Contains(fuel);
                //bool isSelectedNow = GUILayout.Toggle(wasSelected, fuel);
                string displayName = SEO_Main.propellantDisplayNames.ContainsKey(fuel) ? SEO_Main.propellantDisplayNames[fuel] : fuel;
                bool isSelectedNow = GUILayout.Toggle(wasSelected, displayName);

                if (isSelectedNow && !wasSelected)
                    selectedFuelOld.Add(fuel);
                else if (!isSelectedNow && wasSelected)
                    selectedFuelOld.Remove(fuel);
                if (isSelectedNow != wasSelected && ReferenceEquals(selectedFuelOld, selectedFuelGlobal))
                    SEO_OptimizationCache.InvalidateSelections();
            }

            return selectedFuelOld;
        }

        //static void FindOptimalStaging(float dvSum, StageConfig stage0, StageConfig stage1, List<StageConfig> stageListInternal)
        //{
        //    List<float> domains = new List<float> { 0f };
        //    for (int i = 1; i < division; i++)
        //    {
        //        domains.Add(i * (dvSum / division));
        //    }
        //    domains.Add(dvSum - 0.1f);

        //    //List<StageConfig> stageListInternal = new List<StageConfig> { stage0, stage1 };
        //    List<(float dv, float totalMass)> minimunList = new List<(float, float)>();

        //    for (int iter = 0; iter < division; iter++)
        //    {
        //        var stageZero = GetOptimalStageZero(dvSum, domains[iter], domains[iter+1], stage0, stage1, stageListInternal);
        //        minimunList.Add(stageZero);
        //    }

        //    float optimalStageZeroDv = Mathf.Floor(minimunList.OrderBy(s => s.totalMass).First().dv);
        //    stage0.targetDv = optimalStageZeroDv;
        //    stage1.targetDv = dvSum - optimalStageZeroDv;

        //    Debug.Log("[ShipEngineOp] dv minimum: " + string.Join(", ", minimunList.Select(s => s.dv)));
        //    Debug.Log("[ShipEngineOp] mass minimum: " + string.Join(", ", minimunList.Select(s => s.totalMass)));
        //}

        //static (float, float) GetOptimalStageZero(float dvSum, float left, float right, StageConfig stage0, StageConfig stage1, List<StageConfig> mockStages)
        //{
        //    float tolerance = 0.1f;

        //    while (right - left > tolerance)
        //    {
        //        float stage0_dv0 = left + (right - left) / 3;
        //        float stage0_dv1 = right - (right - left) / 3;

        //        stage0.targetDv = stage0_dv0;
        //        stage1.targetDv = dvSum - stage0_dv0;
        //        float totalMass_0 = GetTotalWeight(mockStages);

        //        stage0.targetDv = stage0_dv1;
        //        stage1.targetDv = dvSum - stage0_dv1;
        //        float totalMass_1 = GetTotalWeight(mockStages);

        //        if (totalMass_0 < totalMass_1)
        //        {
        //            right = stage0_dv1; // Minimum is in the left third
        //        }
        //        else
        //        {
        //            left = stage0_dv0; // Minimum is in the right third
        //        }
        //    }

        //    float optimalDv = (left + right) / 2;
        //    stage0.targetDv = optimalDv;
        //    stage1.targetDv = dvSum - optimalDv;

        //    float minTotalMass = GetTotalWeight(mockStages);

        //    return (optimalDv,  minTotalMass);
        //}

        /// <summary>Runs a long operation on the addon so it spans frames instead of freezing the editor.</summary>
        public static void StartOptimization(IEnumerator routine)
        {
            if (operationRunning || routine == null) return;

            operationRunning = true;
            optimizationCancelled = false;
            optimizationProgress = 0f;
            var operation = CoRunOperation(routine);
            if (SEO_Main.instance != null)
                SEO_Main.instance.StartCoroutine(operation);
            else
                while (operation.MoveNext()) { }
        }

        private static IEnumerator CoRunOperation(IEnumerator routine)
        {
            // Drive nested searches the same way in the editor and in the inline fallback.
            var pending = new Stack<IEnumerator>();
            pending.Push(routine);
            try
            {
                while (pending.Count > 0 && !optimizationCancelled)
                {
                    var current = pending.Peek();
                    bool advanced;
                    try { advanced = current.MoveNext(); }
                    catch (Exception error)
                    {
                        Debug.LogException(error);
                        recommendations.Clear();
                        optimizationMessage = Localizer.Format("#LOC_SHIPENGOP_optimizeError");
                        break;
                    }
                    if (!advanced) pending.Pop();
                    else if (current.Current is IEnumerator child) pending.Push(child);
                    else yield return current.Current;
                }
            }
            finally
            {
                if (optimizationCancelled) optimizationMessage = Localizer.Format("#LOC_SHIPENGOP_optimizeCancelled");
                operationRunning = false;
                optimizationCancelled = false;
                optimizationProgress = 1f;
                operationLabel = string.Empty;
            }
        }

        /// <summary>Auto-optimize every stage marked "include in optimization".</summary>
        /// <summary>Search allocations on copies and retain feasible stage-count recommendations.</summary>
        private static IEnumerator CoOptimizeSelectedStages()
        {
            operationLabel = Localizer.Format("#LOC_SHIPENGOP_stageWindow_optimizeStaging");
            var editorStages = stageList;
            RefreshStageSummaryCache();
            int start = ComputeStageSignature();
            var sourceStages = editorStages.Select(s => s.Copy()).ToList();
            recommendations.Clear();
            optimizationMessage = string.Empty;
            recommendationSignature = start;
            yield return null;

            List<StageConfig> selected = sourceStages.Where(s => s.includeInOp).ToList();
            List<StageConfig> optimizable = selected.Where(s => !s.lockDv).ToList();
            float lockedDv = selected.Where(s => s.lockDv).Sum(s => s.targetDv);
            if (optimizable.Count == 0)
            {
                optimizationMessage = Localizer.Format("#LOC_SHIPENGOP_optimizeNoStages");
                yield break;
            }

            float totalDv = (targetTotalDv > 0f ? targetTotalDv : selected.Sum(s => s.targetDv)) - lockedDv;
            if (!(totalDv >= AutoStageOptimizer.MinStageDv * (simplifyStages ? 1 : optimizable.Count) && totalDv < float.MaxValue))
            {
                optimizationMessage = Localizer.Format("#LOC_SHIPENGOP_optimizeInvalidDv");
                recommendations.Clear();
                yield break;
            }

            foreach (StageConfig stage in optimizable)
            {
                stage.constrainOp = 0;
                if (!perStageTwr && !stage.lockTwr && stage != optimizable.First())
                {
                    stage.targetTwr = optimizable.First().targetTwr;
                    stage.MatchEnvironment(optimizable.First());
                }
            }

            float originalMass = currentSnapshots.Count > 0 ? currentTotalMass : GetTotalWeight(sourceStages);
            bool hasFeasible = false;
            var found = new List<Recommendation>();
            int minimumKept = simplifyStages ? 1 : optimizable.Count;
            for (int keptCount = minimumKept; keptCount <= optimizable.Count; keptCount++)
            {
                if (optimizationCancelled || editorStages != stageList || start != ComputeStageSignature()) yield break;
                if (totalDv < keptCount * AutoStageOptimizer.MinStageDv) continue;
                if (optimizable.Skip(keptCount).Any(s => s.lockEngine || s.lockTwr || s.keepEngine || s.manualMode)) continue;

                var candidate = sourceStages.Select(s => s.Copy()).ToList();
                var candidateOpt = candidate.Where(s => s.includeInOp && !s.lockDv).ToList();
                foreach (StageConfig stage in candidateOpt)
                {
                    stage.targetDv = candidateOpt.IndexOf(stage) == 0 ? totalDv : 0f;
                    stage.constrainOp = 0;
                    if (!perStageTwr && !stage.lockTwr && stage != candidateOpt.First())
                        stage.MatchEnvironment(candidateOpt.First());
                }

                for (int i = candidateOpt.Count - 1; i >= keptCount; i--)
                    candidate.Remove(candidateOpt[i]);
                candidateOpt = candidate.Where(s => s.includeInOp && !s.lockDv).ToList();
                float candidateDv = candidateOpt.Sum(s => s.targetDv);
                if (candidateOpt.Count > 1)
                {
                    yield return CoOptimizeStages(candidateOpt, candidate, candidateDv);
                    if (optimizationCancelled || editorStages != stageList || start != ComputeStageSignature()) yield break;
                    if (!candidateOpt.All(s => s.targetDv >= AutoStageOptimizer.MinStageDv)) continue;
                }

                float mass = GetTotalWeight(candidate);
                if (!(mass > 0f && mass < 1e6f)) continue;
                // Rebuild the selected proposal in original stage order, then solve it once so
                // preview statistics match the plan that ApplyRecommendation will install.
                // Rebuild the selected proposal in original stage order. GetTotalWeight solves
                // the copied stages again, so the preview uses the exact post-apply values.
                var aligned = sourceStages.Select(s => s.Copy()).ToArray();
                for (int i = 0; i < sourceStages.Count; i++)
                {
                    StageConfig source = sourceStages[i];
                    if (!source.includeInOp || source.lockDv) continue;
                    int optIndex = optimizable.IndexOf(source);
                    if (optIndex < keptCount)
                    {
                        StageConfig solved = candidateOpt[optIndex];
                        aligned[i].targetDv = solved.targetDv;
                        aligned[i].targetTwr = solved.targetTwr;
                        aligned[i].constrainOp = solved.constrainOp;
                        aligned[i].MatchEnvironment(solved);
                    }
                    else aligned[i].targetDv = 0f;
                }
                float alignedMass = GetTotalWeight(aligned.ToList());
                if (!(alignedMass > 0f && alignedMass < 1e6f)) continue;
                hasFeasible = true;
                if (alignedMass >= originalMass - 0.0001f) continue;
                found.Add(new Recommendation { Stages = aligned, Removed = aligned.Select(s => s.includeInOp && !s.lockDv && s.targetDv <= 0f).ToArray(), Mass = alignedMass, BaselineMass = originalMass, ActiveStages = aligned.Count(s => s.targetDv > 0f) });
                yield return null;
            }

            if (optimizationCancelled || editorStages != stageList || start != ComputeStageSignature()) yield break;
            recommendations.Clear();
            if (found.Count == 0)
            {
                optimizationMessage = !hasFeasible
                    ? Localizer.Format("#LOC_SHIPENGOP_optimizeNoFeasible")
                    : Localizer.Format("#LOC_SHIPENGOP_optimizeNoCandidate");
                yield break;
            }

            recommendations.AddRange(found.OrderBy(r => r.Mass).ThenByDescending(r => r.ActiveStages));
            selectedRecommendation = 0;
            optimizationMessage = string.Empty;
            recommendationSignature = ComputeStageSignature();
        }

        private static void ApplyRecommendation(Recommendation recommendation)
        {
            if (recommendation == null || recommendation.Stages == null || recommendation.Stages.Length != stageList.Count) return;
            for (int i = 0; i < stageList.Count; i++)
            {
                StageConfig current = stageList[i];
                StageConfig proposed = recommendation.Stages[i];
                if (!current.includeInOp || current.lockDv) continue;
                current.targetDv = proposed.targetDv;
                current.targetTwr = proposed.targetTwr;
                current.constrainOp = proposed.constrainOp;
                current.MatchEnvironment(proposed);
            }
            cachedSignature = null;
            resultSignature = ComputeStageSignature();
            RefreshStageSummaryCache();
            SetStatus(resultValid ? "#LOC_SHIPENGOP_planApplied" : "#LOC_SHIPENGOP_optimizeNoFeasible");
        }


        private static IEnumerator CoSplitSelectedStage(StageConfig stage)
        {
            operationLabel = Localizer.Format("#LOC_SHIPENGOP_stageWindow_splitStage");
            if (stage.keepEngine || stage.manualMode || stage.lockDv || stage.lockEngine) yield break;
            RefreshStageSummaryCache();
            int start = ComputeStageSignature();
            int index = stageList.IndexOf(stage);
            if (index < 0) yield break;
            float budget = stage.targetDv;
            float bestWeight = cachedMass;
            List<StageConfig> best = null;
            // Bound the search even if the fuel filter makes every split infeasible.
            const int MaxSplitStages = 16;
            for (int count = 2; count <= MaxSplitStages && budget >= count * AutoStageOptimizer.MinStageDv; count++)
            {
                yield return null;
                if (optimizationCancelled || start != ComputeStageSignature() || stageList.IndexOf(stage) != index) yield break;
                var trial = stageList.Select(s => s.Copy()).ToList();
                trial[index].constrainOp = 0;
                for (int i = 1; i < count; i++) trial.Insert(index, trial[index].CloneStageWithPayload(0f));
                var split = trial.GetRange(index, count);
                yield return CoOptimizeStages(split, trial, budget);
                if (optimizationCancelled) yield break;
                if (split.Any(s => s.targetDv < AutoStageOptimizer.MinStageDv)) continue;
                float weight = GetTotalWeight(trial);
                if (weight >= bestWeight) break;
                best = split;
                bestWeight = weight;
            }
            if (best == null || optimizationCancelled || start != ComputeStageSignature() || stageList.IndexOf(stage) != index) yield break;
            stage.constrainOp = 0;
            stage.targetDv = best.Last().targetDv;
            var additions = best.Take(best.Count - 1).ToList();
            int next = stageList.Max(s => s.kspStage) + 1;
            foreach (var addition in additions) addition.kspStage = next++;
            stageList.InsertRange(index, additions);
            ForgetComparison();
            RefreshStageSummaryCache();
        }

        /// <summary>Localized label with a plain-text fallback when the tag is missing.</summary>
        private static string CancelLabel()
        {
            string text = Localizer.Format("#LOC_SHIPENGOP_cancel");
            return string.IsNullOrEmpty(text) || text.StartsWith("#") ? "Cancel" : text;
        }

        /// <summary>Progress window shown while an optimization is running.</summary>
        public static void DrawOperationOverlay()
        {
            if (!operationRunning) return;

            if (operationWindowRect.width < 1f)
            {
                operationWindowRect = new Rect((Screen.width - 320f) * 0.5f, (Screen.height - 96f) * 0.5f, 320f, 96f);
            }
            operationWindowRect = GUILayout.Window(0x5E01, operationWindowRect, DrawOperationWindow,
                Localizer.Format("#LOC_SHIPENGOP_mainWindowTitle"));
        }

        private static void DrawOperationWindow(int id)
        {
            GUILayout.Space(4f);
            GUILayout.Label(string.IsNullOrEmpty(operationLabel)
                ? Localizer.Format("#LOC_SHIPENGOP_mainWindowTitle")
                : operationLabel);
            GUILayout.Label(Mathf.RoundToInt(Mathf.Clamp01(optimizationProgress) * 100f) + " %");
            GUILayout.Space(4f);
            if (GUILayout.Button(CancelLabel()))
            {
                optimizationCancelled = true;
            }
            GUI.DragWindow();
        }

        public static void PsoSelectedStages(List<StageConfig> optimizingStages, List<StageConfig> mockStageList)
        {
            float totalDv = optimizingStages.Sum(s => s.targetDv);
            if (totalDv <= 0) { return; }

            int totalVariables = optimizingStages.Count();
            int numParticles = 50;
            int maxIterations = 1000;
            float inertiaWeight = 0.729f;
            float cognitiveWeight = 1.49445f;
            float socialWeight = 1.49445f;
            float fitnessTolerance = 1e-3f;
            int consecutiveConvergedIterations = 10;

            Debug.Log("Starting deterministic stage-distribution optimization...");
            Debug.Log($"Constraint: x1 + ... + x{totalVariables} = {totalDv:F2}");
            Debug.Log("--------------------------------------------------");


            float[] optimizedAllocation;
            try
            {
                optimizedAllocation = AutoStageOptimizer.Optimize(
                    optimizingStages, stages => GetTotalWeight(mockStageList));
            }
            catch (Exception optimizerException)
            {
                Debug.LogWarning("[ShipEngineOp] Deterministic optimizer failed; falling back to PSO. " + optimizerException);

                PsoOptimizer psoOptimizer = new PsoOptimizer(totalVariables, numParticles, maxIterations,
                                                            inertiaWeight, cognitiveWeight, socialWeight,
                                                            totalDv, fitnessTolerance, consecutiveConvergedIterations);
                psoOptimizer.Optimize(optimizingStages, mockStageList);
                optimizedAllocation = psoOptimizer.GlobalBestPosition;
            }

            Debug.Log("Optimization complete.");
            ApplyOptimizedAllocation(optimizingStages, mockStageList, optimizedAllocation, totalDv);
        }

        /// <summary>
        /// Incremental variant used by the editor UI: the search is advanced a bit per frame so the
        /// game keeps rendering a progress bar instead of locking up.
        /// </summary>
        public static IEnumerator CoOptimizeStages(
            List<StageConfig> optimizingStages, List<StageConfig> mockStageList, float totalDv)
        {
            if (optimizingStages.Count < 2 || totalDv < AutoStageOptimizer.MinStageDv * optimizingStages.Count) yield break;

            AutoStageOptimizer.Run run = null;
            try
            {
                run = new AutoStageOptimizer.Run(optimizingStages, stages => GetTotalWeight(mockStageList));
            }
            catch (Exception optimizerException)
            {
                Debug.LogWarning("[ShipEngineOp] Optimizer setup failed; running synchronously. " + optimizerException);
            }

            if (run != null)
            {
                while (!run.Finished)
                {
                    if (optimizationCancelled) { run.Cancel(); yield break; }
                    run.Step(400);
                    optimizationProgress = run.Progress;
                    yield return null;
                }
            }

            if (optimizationCancelled) { run?.Cancel(); yield break; }
            if (run != null && !run.HasValidResult) yield break;
            float[] allocation = run != null ? run.Best : null;
            if (allocation == null)
            {
                PsoSelectedStages(optimizingStages, mockStageList);
                yield break;
            }

            ApplyOptimizedAllocation(optimizingStages, mockStageList, allocation, totalDv);
        }

        /// <summary>Turns a raw Δv allocation into per-stage integers and tidies up the result.</summary>
        private static void ApplyOptimizedAllocation(
            List<StageConfig> optimizingStages, List<StageConfig> mockStageList,
            float[] optimizedAllocation, float totalDv)
        {
            const float floor = AutoStageOptimizer.MinStageDv;
            if (optimizedAllocation == null || optimizedAllocation.Length != optimizingStages.Count ||
                totalDv < floor * optimizingStages.Count || optimizedAllocation.Any(x => !(x >= floor))) return;

            // Round within the remaining budget, always reserving the other stages' minima.
            float remaining = totalDv;
            for (int i = 0; i < optimizingStages.Count - 1; i++)
            {
                float max = remaining - floor * (optimizingStages.Count - 1 - i);
                float dv = Mathf.Clamp(Mathf.Round(optimizedAllocation[i]), floor, max);
                optimizingStages[i].targetDv = dv;
                remaining -= dv;
            }
            optimizingStages.Last().targetDv = remaining;
            RefineIntegerAllocation(optimizingStages, mockStageList);
            // Integer rounding can cross an engine-count or feasibility boundary.
            if (GetTotalWeight(mockStageList) == float.MaxValue)
            {
                for (int i = 0; i < optimizingStages.Count; i++) optimizingStages[i].targetDv = optimizedAllocation[i];
                GetTotalWeight(mockStageList);
            }
        }

        private static void RefineIntegerAllocation(
            List<StageConfig> optimizingStages, List<StageConfig> mockStageList)
        {
            // Keep every stage above the optimizer's own floor; a 20 m/s stage is dead weight.
            const float MinStageDv = AutoStageOptimizer.MinStageDv;
            const int MaxRefinePasses = 8;

            if (optimizingStages.Count < 2) return;

            float currentWeight = GetTotalWeight(mockStageList);
            if (currentWeight >= float.MaxValue) return;

            for (int pass = 0; pass < MaxRefinePasses; pass++)
            {
                bool improved = false;

                for (int i = 0; i < optimizingStages.Count - 1; i++)
                {
                    StageConfig left = optimizingStages[i];
                    StageConfig right = optimizingStages[i + 1];

                    float savedLeft = left.targetDv;
                    float savedRight = right.targetDv;

                    left.targetDv = savedLeft - 1f;
                    right.targetDv = savedRight + 1f;
                    float shifted = left.targetDv >= MinStageDv ? GetTotalWeight(mockStageList) : float.MaxValue;

                    if (shifted < currentWeight)
                    {
                        currentWeight = shifted;
                        improved = true;
                        continue;
                    }

                    left.targetDv = savedLeft + 1f;
                    right.targetDv = savedRight - 1f;
                    if (right.targetDv >= MinStageDv)
                    {
                        shifted = GetTotalWeight(mockStageList);
                        if (shifted < currentWeight)
                        {
                            currentWeight = shifted;
                            improved = true;
                            continue;
                        }
                    }

                    left.targetDv = savedLeft;
                    right.targetDv = savedRight;
                    GetTotalWeight(mockStageList);
                }

                if (!improved) break;
            }

            GetTotalWeight(mockStageList);
        }

        /// <summary>False once an input changed; the optimised column is stale until the next run.</summary>
        private static bool resultValid;

        /// <summary>Signature the last successful allocation belongs to.</summary>
        private static int? resultSignature;

        private static int? cachedSignature;
        private static float cachedMass = float.MaxValue;
        private static float cachedDv;
        private static string cachedSelectedStages = string.Empty;

        /// <summary>
        /// OnGUI runs several times per frame; recomputing the vessel mass means a full engine
        /// re-selection for every stage, so only redo it when an input actually changed.
        /// </summary>
        private static int ComputeStageSignature()
        {
            unchecked
            {
                int hash = 17;
                hash = hash * 31 + SEO_OptimizationCache.Version;
                hash = hash * 31 + stageList.Count;
                hash = hash * 31 + SEO_Main.payload.GetHashCode();
                hash = hash * 31 + targetTotalDv.GetHashCode();
                hash = hash * 31 + perStageTwr.GetHashCode();
                hash = hash * 31 + simplifyStages.GetHashCode();

                for (int i = 0; i < stageList.Count; i++)
                {
                    StageConfig stage = stageList[i];
                    hash = hash * 31 + stage.targetDv.GetHashCode();
                    hash = hash * 31 + stage.targetTwr.GetHashCode();
                    hash = hash * 31 + stage.additionalMass.GetHashCode();
                    hash = hash * 31 + stage.altitude.GetHashCode();
                    hash = hash * 31 + stage.constrainOp;
                    hash = hash * 31 + stage.qtyFilter;
                    hash = hash * 31 + (stage.manualMode ? 1 : 0);
                    hash = hash * 31 + (stage.keepEngine ? 2 : 0);
                    hash = hash * 31 + (stage.includeInOp ? 4 : 0);
                    hash = hash * 31 + (stage.filterT ? 8 : 0);
                    hash = hash * 31 + (stage.planetNameStr != null ? stage.planetNameStr.GetHashCode() : 0);
                    hash = hash * 31 + stage.strictMode.GetHashCode();
                    hash = hash * 31 + stage.lockDv.GetHashCode();
                    hash = hash * 31 + stage.lockTwr.GetHashCode();
                    hash = hash * 31 + stage.lockEngine.GetHashCode();
                    hash = hash * 31 + stage.useVacuum.GetHashCode();
                    if (stage.manualMode || stage.lockEngine)
                        hash = hash * 31 + (stage.engineName?.GetHashCode() ?? 0);
                }

                return hash;
            }
        }

        private static void RefreshStageSummaryCache()
        {
            int signature = ComputeStageSignature();
            if (signature == cachedSignature) return;

            cachedMass = GetTotalWeight(stageList);
            cachedDv = stageList.Sum(s => s.trueDv);
            cachedSignature = ComputeStageSignature();
            resultValid = cachedMass < float.MaxValue && cachedSignature == resultSignature;
            if (!resultValid) resultSignature = null;
            cachedSelectedStages = string.Join(
                Localizer.Format("#LOC_SHIPENGOP_joint"),
                stageList.Where(s => s.includeInOp).Select(s => s.kspStage).OrderBy(n => n));
        }

        private static float CachedTotalDv()
        {
            RefreshStageSummaryCache();
            return cachedDv;
        }

        private static float CachedTotalMass()
        {
            RefreshStageSummaryCache();
            return cachedMass;
        }

        private static string CachedSelectedStageList()
        {
            RefreshStageSummaryCache();
            return cachedSelectedStages;
        }

        public static float GetTotalWeight(List<StageConfig> mockStages)
        {
            // stageList index 0 is the stage that fires first (the bottom one), so the payload
            // chain has to run from the top down: each stage lifts the fully loaded stage above it.
            float payload = SEO_Main.payload;
            if (mockStages.Count == 0 || !(payload > 0f && payload < 1e6f)) return float.MaxValue;
            StageConfig upper = null;
            for (int idx = mockStages.Count - 1; idx >= 0; idx--)
            {
                var stage = mockStages[idx];
                stage.payloadMass = payload;
                if (stage.keepEngine && stage.targetDv > 0f)
                {
                    if (upper == null || (stage.lockEngine && stage.engineName != upper.engineName))
                        return float.MaxValue;
                    stage.nextStageEngineQty = upper.engineQty;
                    stage.engineName = upper.engineName;
                }
                stage.GetBestEngine();
                if (!(stage.stageWeight > 0f && stage.stageWeight < 1e6f)) stage.stageWeight = float.MaxValue;
                payload = stage.stageWeight;
                if (stage.targetDv > 0f) upper = stage;
                if (SEO_ShipReader.debugLog)
                    Debug.Log(string.Format("[ShipEngineOp] chain idx={0} payload={1:F3} dv={2:F1} qty={3} engine={4} weight={5:F3}",
                        idx, stage.payloadMass, stage.targetDv, stage.engineQty, stage.engineName, stage.stageWeight));
            }
            return payload;
        }
    }
}
