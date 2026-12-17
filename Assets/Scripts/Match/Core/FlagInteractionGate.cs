namespace Game.Match.Core
{
    /// <summary>
    /// Pure server-authoritative eligibility rules for Capture the Flag interactions.
    /// Keeps pickup, return, carry-retention, and capture invariants consistent across
    /// Flag, CTFGameManager, and NetworkedHomeBase.
    /// </summary>
    public static class FlagInteractionGate
    {
        public static bool IsPlayerTeamNumber(int teamNumber)
        {
            return teamNumber == 1 || teamNumber == 2;
        }

        public static bool IsPlayerEligible(
            bool hasStateAuthority,
            bool isRealPlayer,
            bool isConnectedPlayer,
            bool isSpawnedCanonicalPlayer,
            bool isDead,
            float currentHealth,
            int playerTeamNumber)
        {
            if (!hasStateAuthority) return false;
            if (!isRealPlayer || !isConnectedPlayer || !isSpawnedCanonicalPlayer) return false;
            if (isDead || currentHealth <= 0f) return false;
            return IsPlayerTeamNumber(playerTeamNumber);
        }

        public static bool CanPlayerPickupFlag(
            bool isPlayActive,
            bool isPlayerEligible,
            int playerTeamNumber,
            int flagTeamNumber,
            bool isFlagAlreadyCarried)
        {
            if (!isPlayActive || !isPlayerEligible || isFlagAlreadyCarried) return false;
            if (!IsPlayerTeamNumber(flagTeamNumber)) return false;
            return playerTeamNumber != flagTeamNumber;
        }

        public static bool CanPlayerReturnFlag(
            bool isPlayActive,
            bool isPlayerEligible,
            int playerTeamNumber,
            int flagTeamNumber,
            bool isFlagDropped)
        {
            if (!isPlayActive || !isPlayerEligible || !isFlagDropped) return false;
            if (!IsPlayerTeamNumber(flagTeamNumber)) return false;
            return playerTeamNumber == flagTeamNumber;
        }

        public static bool CanRetainCarriedFlag(
            bool isPlayerEligible,
            int playerTeamNumber,
            int flagTeamNumber)
        {
            if (!isPlayerEligible) return false;
            if (!IsPlayerTeamNumber(flagTeamNumber)) return false;
            return playerTeamNumber != flagTeamNumber;
        }

        public static bool CanCaptureFlag(
            bool isPlayActive,
            bool isCarrierEligible,
            int carrierTeamNumber,
            int baseTeamNumber,
            bool carriesEnemyFlag,
            bool ownFlagAtHome)
        {
            if (!isPlayActive || !isCarrierEligible) return false;
            if (!IsPlayerTeamNumber(baseTeamNumber)) return false;
            if (carrierTeamNumber != baseTeamNumber) return false;
            return carriesEnemyFlag && ownFlagAtHome;
        }
    }
}
