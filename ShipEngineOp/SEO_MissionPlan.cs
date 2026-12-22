using System;
using System.Collections.Generic;

namespace ShipEngineOptimization
{
    internal static class MissionPlan
    {
        internal enum Mode { GroundLaunch, VacuumManeuver }

        internal static IEnumerable<bool[]> KeepMasks(int stageCount, bool allowAdjacentMerges)
        {
            if (stageCount < 1) yield break;
            var all = new bool[stageCount];
            for (int i = 0; i < stageCount; i++) all[i] = true;
            yield return all;
            if (!allowAdjacentMerges) yield break;
            // 每个方案只合并一对相邻级，不动起飞级和末级，避免组合爆炸。
            for (int i = 1; i < stageCount - 1; i++)
            {
                var keep = (bool[])all.Clone();
                keep[i] = false;
                yield return keep;
            }
        }

        // Removed intermediate stages transfer Δv to the next retained stage toward the terminal stage.
        internal static double[] MergeAllocation(bool[] keep, double[] allocation)
        {
            if (keep == null || allocation == null || keep.Length != allocation.Length) return null;
            var merged = new double[keep.Length];
            int recipient = -1;
            for (int i = keep.Length - 1; i >= 0; i--)
            {
                if (keep[i]) recipient = i;
                if (recipient < 0) return null;
                if (double.IsNaN(allocation[i]) || double.IsInfinity(allocation[i]) || allocation[i] < 0) return null;
                merged[recipient] += allocation[i];
            }
            for (int i = 0; i < merged.Length; i++) if (!keep[i]) merged[i] = 0;
            return merged;
        }

        internal static bool IsFeasible(Mode mode, double[] actualTwrs, double minimumLaunchTwr)
        {
            if (actualTwrs == null || actualTwrs.Length == 0) return false;
            for (int i = 0; i < actualTwrs.Length; i++)
                if (!(actualTwrs[i] > 0) || double.IsNaN(actualTwrs[i]) || double.IsInfinity(actualTwrs[i])) return false;
            return mode != Mode.GroundLaunch || (minimumLaunchTwr > 0 && actualTwrs[0] >= minimumLaunchTwr);
        }

        // 设计余量而非轨迹预测：起飞级保留总预算的 20%，其余地面任务级各 5%。
        internal static float MinimumDv(Mode mode, int index, int count, float budget)
        {
            if (mode == Mode.VacuumManeuver || count == 1) return AutoStageOptimizer.MinStageDv;
            float share = index == 0 ? 0.20f : Math.Min(0.05f, 0.60f / (count - 1));
            return Math.Max(AutoStageOptimizer.MinStageDv, (float)Math.Ceiling(budget * share));
        }
    }
}
