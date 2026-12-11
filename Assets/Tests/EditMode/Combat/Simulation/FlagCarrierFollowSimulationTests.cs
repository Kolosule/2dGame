using System;
using System.Collections;
using System.Reflection;
using Fusion;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;
using Assert = NUnit.Framework.Assert;
using Object = UnityEngine.Object;

public class FlagCarrierFollowSimulationTests
{
    private const BindingFlags Members = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;
    private NetworkRunner runner;
    private NetworkBehaviour flag;
    private GameObject carrier;
    private Type flagType;
    private bool previousPresentationActive;
    private bool previousRoleResolved;
    private bool previousProcessIsHeadless;

    [UnitySetUp]
    public IEnumerator SetUp()
    {
        previousPresentationActive = (bool)PresentationField("active").GetValue(null);
        previousRoleResolved = (bool)PresentationField("roleResolved").GetValue(null);
        previousProcessIsHeadless = (bool)PresentationField("processIsHeadless").GetValue(null);
        yield return new EnterPlayMode();
        var runnerObject = new GameObject("Flag follow test runner");
        runner = runnerObject.AddComponent<NetworkRunner>();
        var sceneManager = runnerObject.AddComponent<NetworkSceneManagerDefault>();
        var start = runner.StartGame(new StartGameArgs
        {
            GameMode = GameMode.Single,
            SceneManager = sceneManager,
            Config = NetworkProjectConfig.Global
        });
        float deadline = Time.realtimeSinceStartup + 15f;
        while (!start.IsCompleted && Time.realtimeSinceStartup < deadline)
            yield return null;
        Assert.IsTrue(start.IsCompleted, "Offline Fusion startup timed out.");
        Assert.IsFalse(start.IsFaulted, start.Exception?.ToString());
        Assert.IsTrue(start.Result.Ok, start.Result.ToString());

        flagType = Type.GetType("Flag, Assembly-CSharp", true);
        var flagObject = new GameObject("Flag follow test flag");
        var networkObject = flagObject.AddComponent<NetworkObject>();
        flag = (NetworkBehaviour)flagObject.AddComponent(flagType);
        networkObject.NetworkedBehaviours = new[] { flag };
        networkObject.NestedObjects = Array.Empty<NetworkObject>();
        runner.RegisterSceneObjects(SceneRef.FromIndex(0), new[] { networkObject });
        Assert.IsTrue(networkObject.IsValid);

        carrier = new GameObject("Flag follow test carrier");
        flagType.GetField("carrierGameObject", Members).SetValue(flag, carrier);
        SetState("Carried");
    }

    [UnityTearDown]
    public IEnumerator TearDown()
    {
        if (runner != null)
        {
            var shutdown = runner.Shutdown();
            while (!shutdown.IsCompleted)
                yield return null;
        }
        if (flag != null) Object.DestroyImmediate(flag.gameObject);
        if (carrier != null) Object.DestroyImmediate(carrier);
        yield return new ExitPlayMode();
        PresentationField("active").SetValue(null, previousPresentationActive);
        PresentationField("roleResolved").SetValue(null, previousRoleResolved);
        PresentationField("processIsHeadless").SetValue(null, previousProcessIsHeadless);
    }

    [Test]
    public void CarriedFlagUsesThisFramesRenderedPositionInsteadOfTheSimulationStep()
    {
        for (int frame = 0; frame < 120; frame++)
        {
            float time = frame / 120f;
            Vector3 rendered = new Vector3(Mathf.Sin(time * 8f) * 10f, time * 3f, 0f);
            carrier.transform.position = new Vector3(Mathf.Floor(rendered.x), Mathf.Floor(rendered.y), 0f);
            InvokeIfPresent("Update");

            // Fusion interpolates the carrier after Update and before LateUpdate.
            carrier.transform.position = rendered;
            InvokeIfPresent("LateUpdate");

            Assert.That(Vector3.Distance(rendered + Vector3.up * 1.5f, flag.transform.position),
                Is.LessThan(0.0001f), $"Frame {frame}: the flag must not lag behind the rendered carrier.");
        }
    }

    [Test]
    public void DroppedAndReturnedFlagStopsFollowingTheCarrier()
    {
        carrier.transform.position = new Vector3(12f, 7f, 0f);
        InvokeIfPresent("Update");
        InvokeIfPresent("LateUpdate");
        Vector3 dropped = flag.transform.position;
        flagType.GetMethod("DropFlag", Members).Invoke(flag, null);
        carrier.transform.position = new Vector3(-20f, 30f, 0f);
        InvokeIfPresent("Update");
        InvokeIfPresent("LateUpdate");
        Assert.AreEqual(dropped, flag.transform.position);

        Vector3 home = new Vector3(40f, 10f, 0f);
        flagType.GetProperty("HomePosition").SetValue(flag, home);
        flagType.GetMethod("ReturnFlag", Members).Invoke(flag, new object[] { PlayerRef.None });
        carrier.transform.position = new Vector3(100f, 200f, 0f);
        InvokeIfPresent("Update");
        InvokeIfPresent("LateUpdate");
        Assert.AreEqual(home, flag.transform.position);
    }

    private void SetState(string state)
    {
        PropertyInfo property = flagType.GetProperty("CurrentState");
        property.SetValue(flag, Enum.Parse(property.PropertyType, state));
    }

    private void InvokeIfPresent(string name)
    {
        flagType.GetMethod(name, Members)?.Invoke(flag, null);
    }

    private static FieldInfo PresentationField(string name) =>
        Type.GetType("DedicatedServerPresentation, Assembly-CSharp", true)
            .GetField(name, BindingFlags.Static | BindingFlags.NonPublic);
}
