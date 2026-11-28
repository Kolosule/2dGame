using System.Collections.Generic;

namespace Game.Hud.Core
{
    /// <summary>Pure selection of the upgrade a player will unlock next. Engine-free.</summary>
    public static class NextUpgrade
    {
        /// <summary>
        /// Index of the smallest positive threshold (the deposit total that unlocks it soonest), or
        /// -1 when every entry is 0 / negative, meaning nothing is left to unlock. Ties go to the
        /// earliest index, matching the fixed upgrade-path order.
        /// </summary>
        public static int IndexOfSoonest(IReadOnlyList<int> thresholds)
        {
            if (thresholds == null) return -1;

            int best = -1;
            for (int i = 0; i < thresholds.Count; i++)
            {
                int t = thresholds[i];
                if (t <= 0) continue;
                if (best < 0 || t < thresholds[best]) best = i;
            }
            return best;
        }
    }
}
