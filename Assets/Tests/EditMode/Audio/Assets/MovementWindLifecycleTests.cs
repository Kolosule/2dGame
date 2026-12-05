using System;
using System.Reflection;
using NUnit.Framework;
using UnityEngine;

public class MovementWindLifecycleTests
{
    private GameObject managerObject;
    private GameObject playerObject;
    private GameObject nextPlayerObject;
    private Component manager;
    private Component player;
    private Component nextPlayer;
    private AudioSource source;
    private Type managerType;

    [SetUp]
    public void SetUp()
    {
        managerType = Type.GetType("AudioManager, Assembly-CSharp", true);
        Type movementType = Type.GetType("PlayerMovement, Assembly-CSharp", true);
        managerObject = new GameObject("wind test manager");
        playerObject = new GameObject("wind test player");
        nextPlayerObject = new GameObject("wind test next player");
        manager = managerObject.AddComponent(managerType);
        player = playerObject.AddComponent(movementType);
        nextPlayer = nextPlayerObject.AddComponent(movementType);
        source = managerObject.AddComponent<AudioSource>();
        SetField("config", Resources.Load<AudioConfig>("AudioConfig"));
        SetField("windSource", source);
    }

    [TearDown]
    public void TearDown()
    {
        UnityEngine.Object.DestroyImmediate(managerObject);
        UnityEngine.Object.DestroyImmediate(playerObject);
        UnityEngine.Object.DestroyImmediate(nextPlayerObject);
    }

    [Test]
    public void PreviousOwnerCannotStopReplacementOwnersWind()
    {
        Invoke("SetMovementWind", player, 40f);
        Invoke("SetMovementWind", nextPlayer, 28f);
        Invoke("StopMovementWind", player);

        Assert.AreSame(nextPlayer, GetField("windOwner"));
        Assert.That((float)GetField("windTarget"), Is.EqualTo(0.5f).Within(0.0001f));

        Invoke("StopMovementWind", nextPlayer);
        Assert.IsNull(GetField("windOwner"));
        Assert.AreEqual(0f, source.volume);
    }

    [Test]
    public void InvalidNetworkOwnerClearsWind()
    {
        Invoke("SetMovementWind", player, 40f);
        source.volume = 0.8f;
        Invoke("UpdateWind", 0.1f);

        Assert.IsNull(GetField("windOwner"));
        Assert.AreEqual(0f, source.volume);
    }

    private object GetField(string name) =>
        managerType.GetField(name, BindingFlags.Instance | BindingFlags.NonPublic).GetValue(manager);

    private void SetField(string name, object value) =>
        managerType.GetField(name, BindingFlags.Instance | BindingFlags.NonPublic).SetValue(manager, value);

    private void Invoke(string name, params object[] args) =>
        managerType.GetMethod(name, BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic)
            .Invoke(manager, args);
}
