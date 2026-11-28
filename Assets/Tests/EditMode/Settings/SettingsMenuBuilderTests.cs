using System;
using System.Reflection;
using NUnit.Framework;
using UnityEngine;
using Object = UnityEngine.Object;

public class SettingsMenuBuilderTests
{
    private const BindingFlags InstanceFields = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;
    private const string ButtonName = "SettingsButton";

    private Type menuType;
    private Type lobbyType;
    private Type panelType;
    private MethodInfo build;
    private GameObject canvas;
    private GameObject screens;
    private GameObject menuPanel;
    private GameObject lobbyPanel;
    private Component menu;
    private Component lobby;

    [OneTimeSetUp]
    public void FindTypes()
    {
        // The builder lives in Assembly-CSharp-Editor and the screens in Assembly-CSharp, neither of
        // which a test assembly can reference.
        menuType = Type.GetType("MainMenuUI, Assembly-CSharp", true);
        lobbyType = Type.GetType("LobbyScreenUI, Assembly-CSharp", true);
        panelType = Type.GetType("SettingsPanel, Assembly-CSharp", true);
        build = Type.GetType("SettingsMenuBuilder, Assembly-CSharp-Editor", true)
            .GetMethod("Build", new[] { menuType, lobbyType, typeof(string).MakeByRefType() });
    }

    [SetUp]
    public void CreateScreens()
    {
        // MainMenu.unity's shape: both screen panels under one canvas, both screen components on a
        // separate root object.
        canvas = new GameObject("Canvas", typeof(RectTransform), typeof(Canvas));
        menuPanel = Child(canvas, "MenuPanel");
        lobbyPanel = Child(canvas, "LobbyPanel");
        screens = new GameObject("UIManager");
        menu = screens.AddComponent(menuType);
        lobby = screens.AddComponent(lobbyType);
        SetField(menu, "menuPanel", menuPanel);
        SetField(lobby, "lobbyPanel", lobbyPanel);
    }

    [TearDown]
    public void DestroyScreens()
    {
        Object.DestroyImmediate(screens);
        Object.DestroyImmediate(canvas);
    }

    [Test]
    public void Build_WiresBothScreensToOneFullyWiredWindow()
    {
        Component panel = Build();

        var video = (Component)GetField(panel, "video");
        AssertEveryReferenceAssigned(panel);
        AssertEveryReferenceAssigned(video);
        Assert.AreSame(panel.gameObject, video.gameObject);

        // SettingsPanel's scene requirement: its own object stays active, panelRoot is a child.
        var window = (GameObject)GetField(panel, "panelRoot");
        Assert.AreNotSame(panel.gameObject, window);
        Assert.IsTrue(window.transform.IsChildOf(panel.transform));
        Assert.IsTrue(panel.gameObject.activeSelf);
        Assert.IsFalse(window.activeSelf);
        Assert.IsFalse(((GameObject)GetField(video, "confirmPanel")).activeSelf);

        Assert.AreSame(panel, GetField(menu, "settingsPanel"));
        Assert.AreSame(panel, GetField(lobby, "settingsPanel"));
        Assert.AreSame(menuPanel.transform, ((Component)GetField(menu, "optionsButton")).transform.parent);
        Assert.AreSame(lobbyPanel.transform, ((Component)GetField(lobby, "optionsButton")).transform.parent);
    }

    [Test]
    public void Rebuild_ReplacesTheWindowAndButtonsRatherThanAddingMore()
    {
        Component first = Build();
        Component second = Build();

        Assert.IsTrue(first == null, "the first window should have been destroyed");
        Assert.AreEqual(1, canvas.GetComponentsInChildren(panelType, true).Length);
        Assert.AreSame(second, GetField(menu, "settingsPanel"));
        Assert.AreSame(second, GetField(lobby, "settingsPanel"));
        Assert.AreEqual(1, CountChildren(menuPanel.transform, ButtonName));
        Assert.AreEqual(1, CountChildren(lobbyPanel.transform, ButtonName));
    }

    private Component Build()
    {
        var args = new object[] { menu, lobby, null };
        var panel = (Component)build.Invoke(null, args);
        Assert.IsTrue(panel != null, (string)args[2]);
        return panel;
    }

    private static void AssertEveryReferenceAssigned(Component component)
    {
        foreach (FieldInfo field in component.GetType().GetFields(InstanceFields))
        {
            bool serialized = field.IsPublic || field.IsDefined(typeof(SerializeField), false);
            if (!serialized || !typeof(Object).IsAssignableFrom(field.FieldType)) continue;
            Assert.IsTrue((Object)field.GetValue(component) != null,
                component.GetType().Name + "." + field.Name + " was not wired");
        }
    }

    private static int CountChildren(Transform parent, string name)
    {
        int count = 0;
        foreach (Transform child in parent)
            if (child.name == name) count++;
        return count;
    }

    private static GameObject Child(GameObject parent, string name)
    {
        var child = new GameObject(name, typeof(RectTransform));
        child.transform.SetParent(parent.transform, false);
        return child;
    }

    private static object GetField(Component target, string field) =>
        target.GetType().GetField(field, InstanceFields).GetValue(target);

    private static void SetField(Component target, string field, object value) =>
        target.GetType().GetField(field, InstanceFields).SetValue(target, value);
}
