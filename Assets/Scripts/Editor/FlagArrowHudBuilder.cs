using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

public static class FlagArrowHudBuilder
{
    private const string UndoLabel = "Rebuild Flag Arrows";
    private const string GameplayScenePath = "Assets/Scenes/Gameplay.unity";

    [MenuItem("Tools/HUD/Rebuild Flag Arrows")]
    public static void Build()
    {
        var hud = Object.FindFirstObjectByType<FlagDirectionHud>(FindObjectsInactive.Include);
        var canvas = hud != null ? hud.GetComponent<Canvas>() : null;
        if (canvas == null)
        {
            Debug.LogError("[FlagArrowHudBuilder] No flag HUD canvas found in the open scene.");
            return;
        }
        Undo.SetCurrentGroupName(UndoLabel);
        int group = Undo.GetCurrentGroup();
        Build(canvas);
        Undo.CollapseUndoOperations(group);
    }

    public static void Build(Canvas canvas)
    {
        var hud = canvas.GetComponent<FlagDirectionHud>();
        if (hud == null) hud = Undo.AddComponent<FlagDirectionHud>(canvas.gameObject);
        var settings = new SerializedObject(hud);
        BuildArrow(canvas, settings.FindProperty("team1Arrow"), "Team1FlagArrow");
        BuildArrow(canvas, settings.FindProperty("team2Arrow"), "Team2FlagArrow");
        settings.FindProperty("edgeMargin").floatValue = HudStyle.FlagArrowEdgeMargin;
        settings.ApplyModifiedProperties();
        EditorSceneManager.MarkSceneDirty(canvas.gameObject.scene);
    }

    private static void BuildArrow(Canvas canvas, SerializedProperty property, string name)
    {
        var previous = property.FindPropertyRelative("arrow").objectReferenceValue as RectTransform;
        if (previous != null) Undo.DestroyObjectImmediate(previous.gameObject);
        else
        {
            Transform legacy = canvas.transform.Find(name);
            if (legacy != null) Undo.DestroyObjectImmediate(legacy.gameObject);
        }
        var root = new GameObject(name, typeof(RectTransform), typeof(CanvasRenderer), typeof(FlagArrowGraphic));
        Undo.RegisterCreatedObjectUndo(root, UndoLabel);
        root.layer = canvas.gameObject.layer;
        var rect = (RectTransform)root.transform;
        rect.SetParent(canvas.transform, false);
        rect.anchorMin = rect.anchorMax = rect.pivot = new Vector2(0.5f, 0.5f);
        rect.sizeDelta = HudStyle.FlagArrowSize;
        rect.localScale = Vector3.one;
        var graphic = root.GetComponent<FlagArrowGraphic>();
        graphic.raycastTarget = false;
        root.SetActive(false);
        property.FindPropertyRelative("arrow").objectReferenceValue = rect;
        property.FindPropertyRelative("graphic").objectReferenceValue = graphic;
    }

    public static void BuildGameplaySceneBatch()
    {
        var scene = EditorSceneManager.OpenScene(GameplayScenePath, OpenSceneMode.Single);
        Build();
        if (!EditorSceneManager.SaveScene(scene))
            throw new System.InvalidOperationException("[FlagArrowHudBuilder] Failed to save " + GameplayScenePath);
    }
}
