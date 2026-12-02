using Game.Audio.Core;
using NUnit.Framework;

public class AudioAudienceTests
{
    [TestCase(false, true, false, false, false, false)]
    [TestCase(true, false, false, false, false, false)]
    [TestCase(true, true, true, false, false, false)]
    [TestCase(true, true, false, true, false, false)]
    [TestCase(true, true, false, true, true, true)]
    [TestCase(true, true, false, false, false, true)]
    public void RemoteAudioRequiresVisibleSourceAndDoesNotRevealEnemyStealth(
        bool viewer, bool known, bool hidden, bool stealth, bool teammate, bool expected)
    {
        Assert.AreEqual(expected, AudioAudience.CanHearRemote(viewer, known, hidden, stealth, teammate));
    }

    [Test]
    public void StealthExitIsOnlyAudibleToTeammatesEvenAfterStealthEnds()
    {
        Assert.IsFalse(AudioAudience.CanHearRemote(true, true, false, false, false, teammatesOnly: true));
        Assert.IsTrue(AudioAudience.CanHearRemote(true, true, false, false, true, teammatesOnly: true));
    }
}
