using NUnit.Framework;
using Game.Match.Core;

public class MatchResolverTests
{
    [TestCase(1, "BLUE WINS!")]
    [TestCase(2, "RED WINS!")]
    [TestCase(0, "DRAW")]
    [TestCase(99, "DRAW")] // any non-1/2 -> draw label
    public void WinnerLabel_MapsWinnerToText(int winner, string expected)
    {
        Assert.AreEqual(expected, MatchResolver.WinnerLabel(winner));
    }
}
