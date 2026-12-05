using Game.Audio.Core;
using Fusion;
using UnityEngine;

/// <summary>
/// The only audio surface gameplay code touches. Deliberately narrow and void-returning: a caller
/// cannot obtain, hold, or leak an AudioSource, which is what makes the voice budget enforceable
/// rather than advisory.
///
/// Every method is safe to call unconditionally — before boot, in the menu, and on the dedicated
/// server, where no AudioManager exists at all. Do NOT wrap these in null or platform checks at
/// the call site.
/// </summary>
public static class Audio
{
    /// <summary>Updates the local player's continuous movement wind on the presentation path.</summary>
    public static void SetMovementWind(NetworkBehaviour source, float speed)
    {
        if (DedicatedServerPresentation.IsHeadless || source == null || source.Object == null ||
            !source.Object.IsValid || !source.HasInputAuthority) return;
#if !UNITY_SERVER
        AudioManager.Instance?.SetMovementWind(source, speed);
#endif
    }

    public static void StopMovementWind(NetworkBehaviour source)
    {
        if (DedicatedServerPresentation.IsHeadless || source == null) return;
#if !UNITY_SERVER
        AudioManager.Instance?.StopMovementWind(source);
#endif
    }

    /// <summary>Plays an owned event locally, or a visible remote event at its world position.</summary>
    public static void PlayFor(AudioCueId id, NetworkBehaviour source, Vector3 position)
    {
        if (DedicatedServerPresentation.IsHeadless || source == null || source.Object == null ||
            !source.Object.IsValid) return;
        if (source.HasInputAuthority) Play2D(id);
        else if (CanHearRemote(source)) PlayAt(id, position);
    }

    /// <summary>Remote events fail closed until the local viewer and source visibility are known.</summary>
    public static bool CanHearRemote(NetworkBehaviour source, bool teammatesOnly = false)
    {
        if (DedicatedServerPresentation.IsHeadless || source == null || source.Object == null ||
            !source.Object.IsValid || source.Runner == null) return false;
        if (!source.Runner.TryGetPlayerObject(source.Runner.LocalPlayer, out NetworkObject viewer) ||
            viewer == null || !viewer.IsValid) return false;

        FogOfWarTarget target = source.GetComponent<FogOfWarTarget>();
        if (target == null) return false;

        PlayerBuffs buffs = source.GetComponent<PlayerBuffs>();
        bool stealthed = buffs != null && buffs.IsStealthed;
        bool sameTeam = false;
        if (stealthed || teammatesOnly)
        {
            PlayerTeamData theirs = source.GetComponent<PlayerTeamData>();
            PlayerTeamData ours = viewer.GetComponent<PlayerTeamData>();
            sameTeam = theirs != null && ours != null && theirs.Team != Team.None &&
                       ours.Team != Team.None && theirs.Team == ours.Team;
        }
        return AudioAudience.CanHearRemote(true, target.HasVisibilityFor(viewer), target.IsHidden,
                                           stealthed, sameTeam, teammatesOnly);
    }

    /// <summary>World event at a position: attenuated and panned by distance from the camera, and
    /// culled entirely when off-screen. Use for anything another player caused.</summary>
    public static void PlayAt(AudioCueId id, Vector3 worldPosition)
    {
        if (DedicatedServerPresentation.IsHeadless) return;
#if !UNITY_SERVER
        AudioManager.Instance?.PlayAt(id, worldPosition);
#endif
    }

    /// <summary>Flat, full-volume, centred. Use for the local player's OWN actions — they should
    /// feel immediate and should not fade as the camera drifts.</summary>
    public static void Play2D(AudioCueId id)
    {
        if (DedicatedServerPresentation.IsHeadless) return;
#if !UNITY_SERVER
        AudioManager.Instance?.Play2D(id);
#endif
    }

    /// <summary>Flat, on the UI bus, from a pool combat can never starve. Always local-only.</summary>
    public static void PlayUi(AudioCueId id)
    {
        if (DedicatedServerPresentation.IsHeadless) return;
#if !UNITY_SERVER
        AudioManager.Instance?.PlayUi(id);
#endif
    }
}
