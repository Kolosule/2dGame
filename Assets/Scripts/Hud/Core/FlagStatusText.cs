namespace Game.Hud.Core
{
    /// <summary>Where a flag is right now, independent of Fusion's Flag.FlagState.</summary>
    public enum FlagStatus { AtBase, Carried, Dropped }

    /// <summary>How urgent a HUD line is. Runtime code maps tones to colours (see HudStyle).</summary>
    public enum HudTone { Normal, Good, Warning, Danger }

    /// <summary>
    /// Pure wording for the flag status line and the carrier objective hint, always phrased from
    /// the LOCAL player's point of view ("your flag" / "enemy flag") so it reads the same for both
    /// teams. Engine-free so it is unit-testable.
    /// </summary>
    public static class FlagStatusText
    {
        public static string OwnFlag(FlagStatus status)
        {
            switch (status)
            {
                case FlagStatus.Carried: return "STOLEN!";
                case FlagStatus.Dropped: return "DROPPED - TOUCH TO RETURN";
                default: return "SAFE";
            }
        }

        public static string EnemyFlag(FlagStatus status, bool carriedByLocalPlayer)
        {
            switch (status)
            {
                case FlagStatus.Carried: return carriedByLocalPlayer ? "YOU HAVE IT!" : "TEAMMATE HAS IT";
                case FlagStatus.Dropped: return "DROPPED - GRAB IT";
                default: return "AT ENEMY BASE";
            }
        }

        public static HudTone OwnFlagTone(FlagStatus status)
        {
            switch (status)
            {
                case FlagStatus.Carried: return HudTone.Danger;
                case FlagStatus.Dropped: return HudTone.Warning;
                default: return HudTone.Normal;
            }
        }

        public static HudTone EnemyFlagTone(FlagStatus status)
        {
            switch (status)
            {
                case FlagStatus.Carried: return HudTone.Good;
                case FlagStatus.Dropped: return HudTone.Warning;
                default: return HudTone.Normal;
            }
        }

        /// <summary>
        /// Instruction for the player carrying the enemy flag, or empty when they aren't. A capture
        /// only counts while the carrier's own flag is home, so the hint says so when it isn't.
        /// </summary>
        public static string CarrierObjective(bool localCarriesEnemyFlag, FlagStatus ownFlag)
        {
            if (!localCarriesEnemyFlag) return "";
            return ownFlag == FlagStatus.AtBase
                ? "TAKE THE FLAG TO YOUR BASE TO WIN"
                : "YOUR FLAG MUST BE HOME BEFORE YOU CAN CAPTURE";
        }
    }
}
