using System;
using System.Collections.Generic;
using System.Reflection;
using NUnit.Framework;
using UnityEngine;
using Object = UnityEngine.Object;

public class SettingsPanelNavigationTests
{
    private const BindingFlags PrivateInstance = BindingFlags.Instance | BindingFlags.NonPublic;
    private const BindingFlags PrivateStatic = BindingFlags.Static | BindingFlags.NonPublic;

    private readonly Dictionary<FieldInfo, object> originalStoreFields =
        new Dictionary<FieldInfo, object>();

    private Type panelType;
    private Type videoType;
    private Type storeType;
    private GameObject root;
    private GameObject window;
    private GameObject confirmPanel;
    private Component panel;
    private Component video;
    private int closedCount;

    [OneTimeSetUp]
    public void FindTypes()
    {
        panelType = Type.GetType("SettingsPanel, Assembly-CSharp", true);
        videoType = Type.GetType("VideoSettingsSection, Assembly-CSharp", true);
        storeType = Type.GetType("SettingsStore, Assembly-CSharp", true);
    }

    [SetUp]
    public void OpenPanel()
    {
        // Memory-only store seed, as in VideoSettingsCountdownTests: zero-sized previews and reverts
        // leave the editor's display alone, and with no controls nothing writes real PlayerPrefs.
        SeedStoreField("loaded", true);
        SeedStoreField("resolutionWidth", 0);
        SeedStoreField("resolutionHeight", 0);
        SeedStoreField("displayMode", (int)FullScreenMode.Windowed);

        root = new GameObject(nameof(SettingsPanelNavigationTests));
        root.SetActive(false);
        panel = root.AddComponent(panelType);
        video = root.AddComponent(videoType);
        window = Child("Window");
        window.SetActive(false);
        confirmPanel = Child("Confirm");
        confirmPanel.SetActive(false);
        SetField(panel, "panelRoot", window);
        SetField(panel, "video", video);
        SetField(video, "confirmPanel", confirmPanel);

        closedCount = 0;
        panelType.GetMethod("Open").Invoke(panel, new object[] { (Action)(() => closedCount++) });
    }

    [TearDown]
    public void RestoreState()
    {
        Object.DestroyImmediate(root);
        foreach (var entry in originalStoreFields)
            entry.Key.SetValue(null, entry.Value);
        originalStoreFields.Clear();
    }

    [Test]
    public void Back_WithNothingToBackOutOf_ClosesTheWindow()
    {
        Invoke(panelType, panel, "Back");

        Assert.IsFalse(window.activeSelf);
        Assert.AreEqual(1, closedCount);
    }

    [Test]
    public void Back_WithPendingDisplayChange_RevertsItBeforeClosing()
    {
        Invoke(videoType, video, "BeginConfirm", 0, 0, (int)FullScreenMode.ExclusiveFullScreen);
        Assert.IsTrue(confirmPanel.activeSelf);

        Invoke(panelType, panel, "Back");

        Assert.IsFalse((bool)videoType.GetField("awaitingConfirm", PrivateInstance).GetValue(video));
        Assert.IsFalse(confirmPanel.activeSelf);
        Assert.IsTrue(window.activeSelf);
        Assert.AreEqual(0, closedCount);

        Invoke(panelType, panel, "Back");

        Assert.IsFalse(window.activeSelf);
        Assert.AreEqual(1, closedCount);
    }

    [Test]
    public void ShowTab_TintsOnlyTheOpenTabsButton()
    {
        Type buttonType = Type.GetType("UnityEngine.UI.Button, UnityEngine.UI", true);
        Type imageType = Type.GetType("UnityEngine.UI.Image, UnityEngine.UI", true);
        string[] fields = { "audioTabButton", "videoTabButton", "gameplayTabButton" };
        var graphics = new Component[fields.Length];
        for (int i = 0; i < fields.Length; i++)
        {
            GameObject tab = Child(fields[i]);
            graphics[i] = tab.AddComponent(imageType);
            Component button = tab.AddComponent(buttonType);
            buttonType.GetProperty("targetGraphic").SetValue(button, graphics[i]);
            SetField(panel, fields[i], button);
        }

        Invoke(panelType, panel, "ShowTab", 1);

        var selected = (Color)panelType.GetField("selectedTabColor", PrivateInstance).GetValue(panel);
        var idle = (Color)panelType.GetField("idleTabColor", PrivateInstance).GetValue(panel);
        Assert.AreNotEqual(selected, idle);
        Assert.AreEqual(idle, Tint(graphics[0]));
        Assert.AreEqual(selected, Tint(graphics[1]));
        Assert.AreEqual(idle, Tint(graphics[2]));
    }

    private static Color Tint(Component graphic) =>
        (Color)graphic.GetType().GetProperty("color").GetValue(graphic);

    private static void Invoke(Type type, Component target, string method, params object[] args) =>
        type.GetMethod(method, PrivateInstance | BindingFlags.Public).Invoke(target, args);

    private static void SetField(Component target, string field, object value) =>
        target.GetType().GetField(field, PrivateInstance).SetValue(target, value);

    private GameObject Child(string name)
    {
        var child = new GameObject(name, typeof(RectTransform));
        child.transform.SetParent(root.transform, false);
        return child;
    }

    private void SeedStoreField(string name, object value)
    {
        FieldInfo field = storeType.GetField(name, PrivateStatic);
        originalStoreFields.Add(field, field.GetValue(null));
        field.SetValue(null, value);
    }
}
