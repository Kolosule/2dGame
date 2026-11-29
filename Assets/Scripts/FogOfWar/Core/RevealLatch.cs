namespace Game.FogOfWar.Core
{
    /// <summary>
    /// Keeps a target shown for a short linger after it leaves line of sight, so a target grazing a
    /// wall corner does not flicker. A target that has never been seen starts hidden.
    /// </summary>
    public struct RevealLatch
    {
        private bool seen;
        private float lastSeenTime;

        public bool Evaluate(bool inSight, float now, float lingerSeconds)
        {
            if (inSight)
            {
                seen = true;
                lastSeenTime = now;
                return true;
            }
            return seen && now - lastSeenTime <= lingerSeconds;
        }

        public void Reset()
        {
            seen = false;
            lastSeenTime = 0f;
        }
    }
}
