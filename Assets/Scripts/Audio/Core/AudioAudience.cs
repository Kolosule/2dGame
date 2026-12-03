namespace Game.Audio.Core
{
    public static class AudioAudience
    {
        public static bool CanHearRemote(bool hasViewer, bool visibilityKnown, bool hidden,
                                         bool stealthed, bool sameKnownTeam, bool teammatesOnly = false)
        {
            return hasViewer && visibilityKnown && !hidden &&
                   (!(stealthed || teammatesOnly) || sameKnownTeam);
        }
    }
}
