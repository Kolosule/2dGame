namespace Game.FogOfWar.Core
{
    public enum FogTargetKind
    {
        Player,
        AiEnemy,
        Projectile,
        Coin,
    }

    /// <summary>
    /// Who the fog may hide from the local viewer. Team numbers follow TeamUtil.ToNumber
    /// (0 = unassigned or not yet replicated). Anything the viewer owns, and any player, AI or
    /// projectile on the viewer's own team, is never hidden. Enemy flag carriers are always
    /// revealed. Coins are neutral pickups, so they are always subject to line of sight.
    /// </summary>
    public static class FogTargetRules
    {
        public static bool AlwaysVisible(FogTargetKind kind, int viewerTeam, int targetTeam,
                                         bool ownedByViewer, bool carryingFlag)
        {
            if (ownedByViewer) return true;
            if (kind == FogTargetKind.Coin) return false;
            if (kind == FogTargetKind.Player && carryingFlag) return true;
            return viewerTeam != 0 && targetTeam == viewerTeam;
        }

        public static bool IsVisible(FogTargetKind kind, int viewerTeam, int targetTeam,
                                     bool ownedByViewer, bool carryingFlag, bool inLineOfSight)
        {
            return inLineOfSight || AlwaysVisible(kind, viewerTeam, targetTeam, ownedByViewer, carryingFlag);
        }
    }
}
