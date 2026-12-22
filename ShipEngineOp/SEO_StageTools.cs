using System;
using System.Collections.Generic;
using System.Linq;
using KSP.Localization;
using UnityEngine;

namespace ShipEngineOptimization
{
    public partial class SEO_StageWindow
    {
        private static void SetStageLock(StageConfig stage, int mode)
        {
            stage.lockDv = mode == 1;
            stage.lockTwr = mode == 2;
            // 分级窗口始终按 Δv 求质量；锁推重比只增加下限，不切换为固定推重比反求 Δv。
            stage.constrainOp = 0;
        }

        private static void DrawStageLock(StageConfig stage)
        {
            int mode = stage.lockDv ? 1 : stage.lockTwr ? 2 : 0;
            int choice = GUILayout.SelectionGrid(mode, new[] {
                new GUIContent(Localizer.Format("#LOC_SHIPENGOP_lockAuto")),
                new GUIContent(Localizer.Format("#LOC_SHIPENGOP_lockDv"), Localizer.Format("#LOC_SHIPENGOP_tooltips_lockDv")),
                new GUIContent(Localizer.Format("#LOC_SHIPENGOP_lockTwr"), Localizer.Format("#LOC_SHIPENGOP_tooltips_lockTwr"))
            }, 3, GUILayout.Width(235f));
            if (choice != mode) SetStageLock(stage, choice);
        }

        // 手填的行保留，均分和按比例只填其余行。比例取写入前各级目标，不用上一次试算值。
        private sealed class DvDraft
        {
            public readonly List<StageConfig> Rows;
            public readonly float Total;
            public readonly float[] Values;
            private readonly string[] Inputs;
            private readonly float[] original;
            private readonly bool[] locked, edited, percent;
            private const float Tolerance = 0.01f;

            public DvDraft(List<StageConfig> rows, float total, bool showTargets = false)
            {
                Rows = rows;
                Total = total;
                original = rows.Select(s => s.targetDv).ToArray();
                locked = rows.Select(s => s.lockDv).ToArray();
                edited = new bool[rows.Count];
                percent = new bool[rows.Count];
                Values = rows.Select(s => showTargets || s.lockDv ? s.targetDv : 0f).ToArray();
                Inputs = new string[rows.Count];
            }

            public bool Matches(List<StageConfig> rows, float total)
            {
                if (Total != total || rows.Count != Rows.Count) return false;
                for (int i = 0; i < rows.Count; i++)
                    if (rows[i] != Rows[i] || rows[i].lockDv != locked[i] || rows[i].targetDv != original[i]) return false;
                return true;
            }

            public float Remaining => Total - Values.Sum();
            public bool CanWrite => Rows.Count > 0 && Total > 0f && Values.All(v => v > 0f) && Math.Abs(Remaining) <= Tolerance;

            public string Display(int i, bool asPercent)
            {
                if (edited[i] && asPercent == percent[i]) return Inputs[i];
                if (Values[i] == 0f || float.IsNaN(Values[i]) || (asPercent && Total <= 0f)) return "";
                return (asPercent ? Values[i] * 100.0 / Total : Values[i]).ToString("0.##");
            }

            public void Edit(int i, string input, bool asPercent)
            {
                if (locked[i]) return;
                if (input.Length == 0)
                {
                    edited[i] = false;
                    Values[i] = 0f;
                    return;
                }
                edited[i] = true;
                percent[i] = asPercent;
                Inputs[i] = input;
                float number;
                bool valid = float.TryParse(input, System.Globalization.NumberStyles.AllowDecimalPoint,
                    System.Globalization.CultureInfo.CurrentCulture, out number) && number > 0f && !float.IsInfinity(number);
                Values[i] = valid ? (asPercent ? Total * (number / 100f) : number) : float.NaN;
            }

            public bool Fill(bool proportional)
            {
                var free = new List<int>();
                double available = Total, weight = 0;
                for (int i = 0; i < Rows.Count; i++)
                {
                    if (locked[i] || edited[i])
                    {
                        if (!(Values[i] > 0f)) return false;
                        available -= Values[i];
                    }
                    else
                    {
                        free.Add(i);
                        weight += proportional ? Math.Max(0f, original[i]) : 1f;
                    }
                }
                if (free.Count == 0 || !(available > 0 && weight > 0)) return false;
                if (proportional && free.Any(i => !(original[i] > 0f))) return false;
                foreach (int i in free)
                    Values[i] = (float)(available * (proportional ? original[i] : 1f) / weight);
                Values[free[free.Count - 1]] += Remaining;
                return CanWrite;
            }

            public bool Write()
            {
                if (!CanWrite || !Matches(Rows, Total) || Rows.Any(s => !s.includeInOp)) return false;
                for (int i = 0; i < Rows.Count; i++)
                    if (!locked[i]) Rows[i].targetDv = Values[i];
                return true;
            }
        }

        private static DvDraft draft;
        private static bool showPercent, fillFailed, draftWritten;
        private static Vector2 toolScroll, windowScroll;

        private static void DrawDvCalculator()
        {
            var rows = stageList.Where(s => s.includeInOp).ToList();
            float total = targetTotalDv > 0f ? targetTotalDv : rows.Sum(s => s.targetDv);
            if (draft == null || !draft.Matches(rows, total))
            {
                draft = new DvDraft(rows, total);
                fillFailed = draftWritten = false;
            }
            GUILayout.BeginVertical(GUI.skin.box, GUILayout.MinWidth(260f), GUILayout.ExpandWidth(true));
            toolScroll = GUILayout.BeginScrollView(toolScroll, GUILayout.MinHeight(250f), GUILayout.ExpandHeight(true));
            GUILayout.Label(Localizer.Format("#LOC_SHIPENGOP_dvCalc", total.ToString("0.##")));
            showPercent = GUILayout.SelectionGrid(showPercent ? 1 : 0, new[] { "m/s", "%" }, 2) == 1;
            for (int i = rows.Count - 1; i >= 0; i--)
            {
                GUILayout.BeginHorizontal();
                GUILayout.Label(Localizer.Format("#LOC_SHIPENGOP_stageWindow_stage") + " " + rows[i].kspStage, GUILayout.Width(70f));
                string shown = draft.Display(i, showPercent);
                if (rows[i].lockDv) GUILayout.Label(shown + "  " + Localizer.Format("#LOC_SHIPENGOP_lockDv"));
                else
                {
                    string value = GUILayout.TextField(shown, 12, GUILayout.Width(88f));
                    if (value != shown)
                    {
                        draft.Edit(i, value, showPercent);
                        fillFailed = draftWritten = false;
                    }
                    GUILayout.Label(shown.Length == 0 ? "" : draft.Display(i, !showPercent) + (showPercent ? " m/s" : "%"));
                }
                GUILayout.EndHorizontal();
            }
            float remaining = draft.Remaining;
            GUILayout.Label(float.IsNaN(remaining) ? Localizer.Format("#LOC_SHIPENGOP_dvInvalid") :
                Localizer.Format("#LOC_SHIPENGOP_dvRemaining", remaining.ToString("0.##")));
            GUILayout.BeginHorizontal();
            bool even = GUILayout.Button(Localizer.Format("#LOC_SHIPENGOP_dvEven"));
            bool ratio = GUILayout.Button(Localizer.Format("#LOC_SHIPENGOP_dvRatio"));
            if (even || ratio) { fillFailed = !draft.Fill(ratio); draftWritten = false; }
            GUILayout.EndHorizontal();
            GUILayout.BeginHorizontal();
            if (GUILayout.Button(Localizer.Format("#LOC_SHIPENGOP_dvReset")))
            {
                draft = new DvDraft(rows, total);
                fillFailed = draftWritten = false;
            }
            bool enabled = GUI.enabled;
            GUI.enabled = enabled && draft.CanWrite;
            if (GUILayout.Button(Localizer.Format("#LOC_SHIPENGOP_dvWrite")) && draft.Write())
            {
                draft = new DvDraft(rows, total, true);
                draftWritten = true;
                fillFailed = false;
                GUI.FocusControl(null);
            }
            GUI.enabled = enabled;
            GUILayout.EndHorizontal();
            GUILayout.Label(Localizer.Format(fillFailed ? "#LOC_SHIPENGOP_dvFillFailed" :
                draftWritten ? "#LOC_SHIPENGOP_dvWritten" : "#LOC_SHIPENGOP_dvHelp"));
            GUILayout.EndScrollView();
            GUILayout.EndVertical();
        }

        private static Vector2 resizeOffset, requestedSize;

        public static Rect ShowWindow(Rect rect)
        {
            if (requestedSize.x > 0f)
            {
                rect.size = requestedSize;
                requestedSize = Vector2.zero;
            }
            rect.width = Mathf.Clamp(rect.width, Mathf.Min(920f, Screen.width), Screen.width);
            rect.height = Mathf.Clamp(rect.height, Mathf.Min(480f, Screen.height), Screen.height);
            rect.x = Mathf.Clamp(rect.x, 0, Screen.width - rect.width);
            rect.y = Mathf.Clamp(rect.y, 0, Screen.height - rect.height);
            SEO_Main.StageWndRect = rect;
            // 外框由拖拽决定，布局只负责内容，不能把返回的尺寸带到下一帧。
            Rect moved = GUI.Window(9013, rect, DrawStageWindow, Localizer.Format("#LOC_SHIPENGOP_stageWindowTitle"));
            rect.x = Mathf.Clamp(moved.x, 0, Screen.width - rect.width);
            rect.y = Mathf.Clamp(moved.y, 0, Screen.height - rect.height);
            return rect;
        }

        private static void DrawWindowGrip(Rect rect)
        {
            var grip = new Rect(rect.width - 21f, rect.height - 21f, 20f, 20f);
            GUI.Box(grip, "//");
            int id = GUIUtility.GetControlID(9013, FocusType.Passive);
            Event e = Event.current;
            switch (e.GetTypeForControl(id))
            {
                case EventType.MouseDown:
                    if (e.button != 0 || !grip.Contains(e.mousePosition)) break;
                    GUIUtility.hotControl = id;
                    resizeOffset = rect.size - e.mousePosition;
                    e.Use();
                    break;
                case EventType.MouseDrag:
                    if (GUIUtility.hotControl != id) break;
                    requestedSize = e.mousePosition + resizeOffset;
                    requestedSize.x = Mathf.Clamp(requestedSize.x, 1f, Screen.width - rect.x);
                    requestedSize.y = Mathf.Min(requestedSize.y, Screen.height - rect.y);
                    e.Use();
                    break;
                case EventType.MouseUp:
                    if (GUIUtility.hotControl != id) break;
                    GUIUtility.hotControl = 0;
                    e.Use();
                    break;
            }
            GUI.DragWindow(new Rect(0f, 0f, rect.width - 36f, 21f));
        }
    }
}
