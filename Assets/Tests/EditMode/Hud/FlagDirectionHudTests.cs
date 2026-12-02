using System;
using System.IO;
using System.Reflection;
using NUnit.Framework;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.TestTools;

public class FlagDirectionHudTests
{
    private const BindingFlags PrivateStatic = BindingFlags.Static | BindingFlags.NonPublic;
    private const BindingFlags PrivateInstance = BindingFlags.Instance | BindingFlags.NonPublic;
    private Type hudType;

    [OneTimeSetUp]
    public void FindTypes()
    {
        hudType = Type.GetType("FlagDirectionHud, Assembly-CSharp", true);
    }

    [TestCase(1920f, 1080f, 1400f, 800f)]
    [TestCase(1080f, 1920f, -900f, 1300f)]
    [TestCase(2560f, 1080f, 1800f, -700f)]
    [TestCase(1920f, 1080f, 1400f, 0f)]
    [TestCase(1920f, 1080f, -1400f, 0f)]
    [TestCase(1920f, 1080f, 0f, 900f)]
    [TestCase(1920f, 1080f, 0f, -900f)]
    public void ArrowPointsAtTargetAndEntireRotatedRectStaysInset(float width, float height, float x, float y)
    {
        Rect bounds = new Rect(-width / 2f, -height / 2f, width, height);
        CheckLayout(bounds, bounds, new Vector2(x, y), false, new Vector2(44f, 32f), 24f);
    }

    [Test]
    public void CanvasScalingAndAsymmetricSafeAreaPreserveDirection()
    {
        Rect viewport = new Rect(-480f, -270f, 960f, 540f);
        Rect safe = new Rect(-430f, -250f, 890f, 480f);
        CheckLayout(viewport, safe, new Vector2(700f, 400f), false, new Vector2(44f, 32f), 24f);
    }

    [TestCase(0.75f)]
    [TestCase(1f)]
    [TestCase(2f)]
    public void ProjectionThroughScaledCanvasAndOffsetViewportPointsAtScreenTarget(float scale)
    {
        var root = new GameObject("Scaled flag HUD", typeof(RectTransform), typeof(Canvas));
        var cameraRoot = new GameObject("Offset camera", typeof(Camera));
        try
        {
            var canvas = root.GetComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            canvas.scaleFactor = scale;
            Component hud = root.AddComponent(hudType);
            hudType.GetMethod("Awake", PrivateInstance).Invoke(hud, null);
            CreateArrow(hud, root.transform, "team1Arrow", out Component graphic);
            var rect = (RectTransform)graphic.transform;
            rect.sizeDelta = new Vector2(44f, 32f);
            Canvas.ForceUpdateCanvases();
            var camera = cameraRoot.GetComponent<Camera>();
            camera.rect = new Rect(0.1f, 0.2f, 0.7f, 0.6f);
            Rect pixels = camera.pixelRect;
            Vector2 screenTarget = pixels.max + new Vector2(300f, 80f);
            MethodInfo convert = hudType.GetMethod("TryCanvasRect", PrivateInstance);
            object[] args = { pixels, null, null };
            Assert.IsTrue((bool)convert.Invoke(hud, args));
            Rect bounds = (Rect)args[2];
            Assert.IsTrue(RectTransformUtility.ScreenPointToLocalPointInRectangle(
                (RectTransform)root.transform, screenTarget, null, out Vector2 target));
            Assert.IsTrue(Layout(bounds, bounds, target, false, rect.sizeDelta, 24f,
                out Vector2 position, out float angle));
            rect.localPosition = position;
            rect.localRotation = Quaternion.Euler(0, 0, angle);
            Vector2 screenPosition = RectTransformUtility.WorldToScreenPoint(null, rect.position);
            Vector2 screenRight = RectTransformUtility.WorldToScreenPoint(null, rect.TransformPoint(Vector3.right));
            Assert.Less(Vector2.Angle(screenRight - screenPosition, screenTarget - screenPosition), 0.1f);
            foreach (Vector2 corner in new[] { new Vector2(-1, -1), new Vector2(1, 1),
                         new Vector2(-1, 1), new Vector2(1, -1) })
            {
                Vector2 pixel = RectTransformUtility.WorldToScreenPoint(null,
                    rect.TransformPoint(Vector2.Scale(corner, rect.sizeDelta * 0.5f)));
                Assert.That(pixel.x, Is.InRange(pixels.xMin + 24f * scale - 0.1f, pixels.xMax - 24f * scale + 0.1f));
                Assert.That(pixel.y, Is.InRange(pixels.yMin + 24f * scale - 0.1f, pixels.yMax - 24f * scale + 0.1f));
            }
        }
        finally
        {
            UnityEngine.Object.DestroyImmediate(root);
            UnityEngine.Object.DestroyImmediate(cameraRoot);
        }
    }

    [Test]
    public void BehindCameraMirrorsTheProjectedTarget()
    {
        Rect viewport = new Rect(-960f, -540f, 1920f, 1080f);
        CheckLayout(viewport, viewport, new Vector2(-1500f, -900f), true, new Vector2(44f, 32f), 24f);
    }

    [TestCase(0f, 0f)]
    [TestCase(960f, 540f)]
    [TestCase(-960f, -540f)]
    public void VisibleTargetIncludingViewportBoundaryHidesArrow(float x, float y)
    {
        Rect bounds = new Rect(-960f, -540f, 1920f, 1080f);
        Assert.IsFalse(Layout(bounds, bounds, new Vector2(x, y), false, new Vector2(44f, 32f), 24f, out _, out _));
    }

    [Test]
    public void TargetInVisibleButUnsafeRegionStillHidesArrow()
    {
        Rect viewport = new Rect(0f, 0f, 1920f, 1080f);
        Rect safe = new Rect(100f, 0f, 1820f, 1080f);
        Assert.IsFalse(Layout(viewport, safe, new Vector2(50f, 500f), false,
            new Vector2(44f, 32f), 24f, out _, out _));
    }

    [Test]
    public void TooSmallSafeRegionHidesInsteadOfClipping()
    {
        Rect bounds = new Rect(0f, 0f, 30f, 30f);
        Assert.IsFalse(Layout(bounds, bounds, new Vector2(100f, 100f), false,
            new Vector2(44f, 32f), 24f, out _, out _));
    }

    [Test]
    public void CarrierMovementDropAndReturnChooseTheCorrectTarget()
    {
        var carrier = new GameObject("Carrier target");
        try
        {
            MethodInfo method = hudType.GetMethod("TryGetTarget", PrivateStatic);
            Type stateType = method.GetParameters()[0].ParameterType;
            Vector3 flagPosition = new Vector3(100f, 101.5f, 0f);
            carrier.transform.position = new Vector3(100f, 100f, 0f);
            object[] args = { Enum.Parse(stateType, "Carried"), carrier, flagPosition, null };
            Assert.IsTrue((bool)method.Invoke(null, args));
            Assert.AreEqual(carrier.transform.position, args[3]);
            carrier.transform.position = new Vector3(-200f, 30f, 0f);
            Assert.IsTrue((bool)method.Invoke(null, args));
            Assert.AreEqual(carrier.transform.position, args[3], "Must follow movement, not an old flag transform.");
            args[0] = Enum.Parse(stateType, "Dropped");
            Assert.IsTrue((bool)method.Invoke(null, args));
            Assert.AreEqual(flagPosition, args[3]);
            args[0] = Enum.Parse(stateType, "AtHome");
            Assert.IsFalse((bool)method.Invoke(null, args));
            args[0] = Enum.Parse(stateType, "Carried");
            args[1] = null;
            Assert.IsFalse((bool)method.Invoke(null, args), "An unresolved carrier must not leave a stale indicator.");
        }
        finally
        {
            UnityEngine.Object.DestroyImmediate(carrier);
        }
    }

    [Test]
    public void ColorFollowsFlagOwnerAndMissingConfigurationIsDiagnosed()
    {
        Type managerType = Type.GetType("TeamManager, Assembly-CSharp", true);
        Type dataType = Type.GetType("TeamData, Assembly-CSharp", true);
        Type teamType = Type.GetType("Team, Assembly-CSharp", true);
        FieldInfo singleton = managerType.GetField("<Instance>k__BackingField", PrivateStatic);
        object previous = singleton.GetValue(null);
        var root = new GameObject("Flag colors", typeof(RectTransform), typeof(Canvas));
        root.SetActive(false);
        var managerRoot = new GameObject("Arrow test teams");
        managerRoot.SetActive(false);
        var team1 = ScriptableObject.CreateInstance(dataType);
        var team2 = ScriptableObject.CreateInstance(dataType);
        try
        {
            Component hud = root.AddComponent(hudType);
            Component manager = managerRoot.AddComponent(managerType);
            dataType.GetField("teamID").SetValue(team1, "Team1");
            dataType.GetField("teamID").SetValue(team2, "Team2");
            Color first = new Color(0.13f, 0.63f, 0.97f, 1f);
            Color second = new Color(0.93f, 0.2f, 0.16f, 1f);
            dataType.GetField("teamColor").SetValue(team1, first);
            dataType.GetField("teamColor").SetValue(team2, second);
            managerType.GetField("team1Data", PrivateInstance).SetValue(manager, team1);
            managerType.GetField("team2Data", PrivateInstance).SetValue(manager, team2);
            singleton.SetValue(null, manager);
            object arrow = CreateArrow(hud, root.transform, "team1Arrow", out Component graphic);
            MethodInfo apply = hudType.GetMethod("TryApplyColor", PrivateInstance);
            PropertyInfo color = graphic.GetType().GetProperty("color");
            Assert.IsTrue((bool)apply.Invoke(hud, new[] { arrow, Enum.Parse(teamType, "Team1") }));
            Assert.AreEqual(first, color.GetValue(graphic));
            Assert.IsTrue((bool)apply.Invoke(hud, new[] { arrow, Enum.Parse(teamType, "Team2") }));
            Assert.AreEqual(second, color.GetValue(graphic));
            managerType.GetField("team2Data", PrivateInstance).SetValue(manager, null);
            LogAssert.Expect(LogType.Error, "[FlagDirectionHud] Missing TeamData for flag owner Team2.");
            Assert.IsFalse((bool)apply.Invoke(hud, new[] { arrow, Enum.Parse(teamType, "Team2") }));
            Assert.IsFalse((bool)apply.Invoke(hud, new[] { arrow, Enum.Parse(teamType, "Team2") }));
        }
        finally
        {
            singleton.SetValue(null, previous);
            UnityEngine.Object.DestroyImmediate(root);
            UnityEngine.Object.DestroyImmediate(managerRoot);
            UnityEngine.Object.DestroyImmediate(team1);
            UnityEngine.Object.DestroyImmediate(team2);
        }
    }

    [Test]
    public void MissingDependenciesAndDisableHidePreviouslyVisibleArrows()
    {
        var root = new GameObject("Arrow cleanup", typeof(RectTransform), typeof(Canvas));
        root.SetActive(false);
        try
        {
            Component hud = root.AddComponent(hudType);
            CreateArrow(hud, root.transform, "team1Arrow", out Component first);
            CreateArrow(hud, root.transform, "team2Arrow", out Component second);
            hudType.GetMethod("LateUpdate", PrivateInstance).Invoke(hud, null);
            Assert.IsFalse(first.gameObject.activeSelf);
            Assert.IsFalse(second.gameObject.activeSelf);
            first.gameObject.SetActive(true);
            second.gameObject.SetActive(true);
            hudType.GetMethod("OnDisable", PrivateInstance).Invoke(hud, null);
            Assert.IsFalse(first.gameObject.activeSelf);
            Assert.IsFalse(second.gameObject.activeSelf);
        }
        finally
        {
            UnityEngine.Object.DestroyImmediate(root);
        }
    }

    [Test]
    public void GameplayHasRebuiltArrowsAndBuilderDoesNotDuplicateThem()
    {
        var scene = EditorSceneManager.OpenScene("Assets/Scenes/Gameplay.unity",
            UnityEditor.SceneManagement.OpenSceneMode.Additive);
        try
        {
            Component hud = null;
            foreach (GameObject root in scene.GetRootGameObjects())
            {
                hud = root.GetComponentInChildren(hudType, true);
                if (hud != null) break;
            }

            Assert.IsNotNull(hud);
            CheckWiring(hud);
            Type builder = Type.GetType("FlagArrowHudBuilder, Assembly-CSharp-Editor", true);
            MethodInfo build = builder.GetMethod("Build", new[] { typeof(Canvas) });
            build.Invoke(null, new object[] { hud.GetComponent<Canvas>() });
            build.Invoke(null, new object[] { hud.GetComponent<Canvas>() });
            CheckWiring(hud);
            int arrows = 0;
            foreach (Transform child in hud.transform)
                if (child.name == "Team1FlagArrow" || child.name == "Team2FlagArrow") arrows++;
            Assert.AreEqual(2, arrows);
        }
        finally
        {
            EditorSceneManager.CloseScene(scene, true);
        }
    }

    [Test]
    public void RebuiltGraphicsRenderBothTeamColorsWithContrastingOutlines()
    {
        var root = new GameObject("Flag arrow rendering");
        var texture = new RenderTexture(960, 540, 24);
        var image = new Texture2D(960, 540, TextureFormat.RGB24, false);
        RenderTexture previous = RenderTexture.active;
        try
        {
            var cameraObject = new GameObject("Arrow preview camera", typeof(Camera));
            cameraObject.transform.SetParent(root.transform, false);
            var camera = cameraObject.GetComponent<Camera>();
            camera.enabled = false;
            camera.clearFlags = CameraClearFlags.SolidColor;
            camera.backgroundColor = new Color(0.015f, 0.018f, 0.03f, 1f);
            camera.orthographic = true;
            camera.cullingMask = 1 << 5;
            camera.targetTexture = texture;
            var canvasObject = new GameObject("Preview canvas", typeof(RectTransform), typeof(Canvas));
            canvasObject.layer = 5;
            canvasObject.transform.SetParent(root.transform, false);
            var canvas = canvasObject.GetComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceCamera;
            canvas.worldCamera = camera;
            canvas.planeDistance = 1f;
            Color[] colors = { new Color(0.13f, 0.63f, 0.97f, 1f), new Color(0.93f, 0.2f, 0.16f, 1f) };
            Type graphicType = Type.GetType("FlagArrowGraphic, Assembly-CSharp", true);
            for (int i = 0; i < 2; i++)
            {
                var arrow = new GameObject("Rendered arrow", typeof(RectTransform), graphicType);
                arrow.layer = 5;
                var rect = (RectTransform)arrow.transform;
                rect.SetParent(canvas.transform, false);
                rect.sizeDelta = new Vector2(88f, 64f);
                rect.anchoredPosition = new Vector2(i == 0 ? -250f : 250f, 0f);
                rect.localRotation = Quaternion.Euler(0f, 0f, i == 0 ? 145f : -35f);
                graphicType.GetProperty("color").SetValue(arrow.GetComponent(graphicType), colors[i]);
            }
            Canvas.ForceUpdateCanvases();
            camera.Render();
            RenderTexture.active = texture;
            image.ReadPixels(new Rect(0, 0, 960, 540), 0, 0);
            image.Apply();
            int blue = 0, red = 0, outline = 0;
            foreach (Color pixel in image.GetPixels())
            {
                if (pixel.b > 0.7f && pixel.b > pixel.r * 2f) blue++;
                if (pixel.r > 0.7f && pixel.r > pixel.b * 2f) red++;
                if (pixel.r < 0.04f && pixel.g < 0.04f && pixel.b < 0.06f) outline++;
            }
            Assert.Greater(blue, 400, "The blue flag's arrow fill must render visibly.");
            Assert.Greater(red, 400, "The red flag's arrow fill must render visibly.");
            Assert.Greater(outline, 400, "The arrows must have a contrasting dark outline.");
            string output = Environment.GetEnvironmentVariable("FLAG_ARROW_PREVIEW");
            if (!string.IsNullOrEmpty(output)) File.WriteAllBytes(output, image.EncodeToPNG());
        }
        finally
        {
            RenderTexture.active = previous;
            UnityEngine.Object.DestroyImmediate(root);
            texture.Release();
            UnityEngine.Object.DestroyImmediate(texture);
            UnityEngine.Object.DestroyImmediate(image);
        }
    }

    private void CheckWiring(Component hud)
    {
        var settings = new SerializedObject(hud);
        foreach (string field in new[] { "team1Arrow", "team2Arrow" })
        {
            var arrow = settings.FindProperty(field);
            var rect = arrow.FindPropertyRelative("arrow").objectReferenceValue as RectTransform;
            var graphic = arrow.FindPropertyRelative("graphic").objectReferenceValue as Component;
            Assert.IsNotNull(rect);
            Assert.IsNotNull(graphic);
            Assert.AreSame(rect.gameObject, graphic.gameObject);
            Assert.IsFalse(rect.gameObject.activeSelf);
            Assert.AreEqual(Vector3.one, rect.localScale);
            Assert.AreEqual(new Vector2(0.5f, 0.5f), rect.pivot);
            Assert.IsFalse((bool)graphic.GetType().GetProperty("raycastTarget").GetValue(graphic));
        }
    }

    private object CreateArrow(Component hud, Transform parent, string field, out Component graphic)
    {
        var root = new GameObject(field, typeof(RectTransform));
        root.transform.SetParent(parent, false);
        graphic = root.AddComponent(Type.GetType("FlagArrowGraphic, Assembly-CSharp", true));
        FieldInfo arrowField = hudType.GetField(field, PrivateInstance);
        object arrow = Activator.CreateInstance(arrowField.FieldType);
        arrowField.FieldType.GetField("arrow").SetValue(arrow, root.transform);
        arrowField.FieldType.GetField("graphic").SetValue(arrow, graphic);
        arrowField.SetValue(hud, arrow);
        return arrow;
    }

    private void CheckLayout(Rect viewport, Rect safe, Vector2 target, bool behind, Vector2 size, float margin)
    {
        Assert.IsTrue(Layout(viewport, safe, target, behind, size, margin, out Vector2 position, out float angle));
        Vector2 expectedTarget = behind ? 2f * viewport.center - target : target;
        Vector2 direction = new Vector2(Mathf.Cos(angle * Mathf.Deg2Rad), Mathf.Sin(angle * Mathf.Deg2Rad));
        Assert.Less(Vector2.Angle(direction, expectedTarget - position), 0.05f);
        foreach (Vector2 corner in new[] { new Vector2(-1, -1), new Vector2(-1, 1),
                     new Vector2(1, -1), new Vector2(1, 1) })
        {
            Vector2 point = position + (Vector2)(Quaternion.Euler(0, 0, angle) *
                Vector2.Scale(corner, size * 0.5f));
            Assert.That(point.x, Is.InRange(safe.xMin + margin - 0.01f, safe.xMax - margin + 0.01f));
            Assert.That(point.y, Is.InRange(safe.yMin + margin - 0.01f, safe.yMax - margin + 0.01f));
        }
    }

    private bool Layout(Rect viewport, Rect safe, Vector2 target, bool behind, Vector2 size, float margin,
        out Vector2 position, out float angle)
    {
        object[] args = { viewport, safe, target, behind, size, margin, null, null };
        bool result = (bool)hudType.GetMethod("TryCalculateLayout", PrivateStatic).Invoke(null, args);
        position = (Vector2)args[6];
        angle = (float)args[7];
        return result;
    }
}
