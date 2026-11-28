using System.Collections.Generic;
using TMPro;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// One-click builder for the client-local settings window in MainMenu.unity, plus the Settings
/// buttons that open it from the main menu and the lobby screen. Wires every serialized reference
/// on SettingsPanel and VideoSettingsSection, and optionsButton / settingsPanel on both MainMenuUI
/// and LobbyScreenUI — one window instance serves both screens.
///
/// Layout (1920x1080 reference): a dimmed full-screen backdrop and a centred card holding the
/// title, the Audio / Video / Gameplay tabs, one row per setting (label | control | value), Reset
/// to Defaults bottom-left and Back bottom-right, plus a modal prompt for confirming display
/// changes. The main menu's Settings button sits under Host; the lobby's mirrors Upgrade Path.
///
/// Re-runnable and undo-friendly: replaces whatever an earlier run built. Surface and text colours
/// come from HudStyle; button colours match the existing menu buttons. Hand edits to built objects
/// are overwritten on the next rebuild.
/// </summary>
public static class SettingsMenuBuilder
{
    private const string UndoLabel = "Rebuild Settings Menu";
    private const string DialogTitle = "Settings Menu Builder";
    private const string MainMenuScenePath = "Assets/Scenes/MainMenu.unity";
    private const string RootName = "SettingsRoot";
    private const string ButtonName = "SettingsButton";

    // The existing menu buttons: Host blue, Join green, Upgrade Path grey.
    private static readonly Color PrimaryColor = new Color(0.25f, 0.45f, 0.95f, 1f);
    private static readonly Color ConfirmColor = new Color(0.30f, 0.75f, 0.35f, 1f);
    private static readonly Color SecondaryColor = new Color(0.35f, 0.35f, 0.40f, 1f);
    // Behind sliders, toggles and dropdowns, and behind an open dropdown list.
    private static readonly Color ControlColor = new Color(0.22f, 0.24f, 0.30f, 1f);
    private static readonly Color ListColor = new Color(0.16f, 0.17f, 0.22f, 1f);
    private static readonly Color PressedColor = new Color(0.19f, 0.35f, 0.75f, 1f);
    // Opaque and a shade lighter than the card, so the prompt reads as a layer above it.
    private static readonly Color DialogColor = new Color(0.17f, 0.18f, 0.24f, 1f);

    private const int TextSize = 24;
    private const int ValueSize = 22;

    private static readonly Vector2 CardSize = new Vector2(920f, 640f);
    private const float TabY = -104f;
    private const float TabPitch = 240f;
    private const float FirstRowY = 232f; // centre of the first setting row, below the card's top edge
    private const float RowPitch = 72f;
    private const float LabelX = 70f;
    private const float ControlX = 390f;
    private const float ControlWidth = 370f;
    private const float ValueX = 780f;

    private static Sprite uiSprite;
    private static Sprite backgroundSprite;
    private static Sprite inputFieldSprite;
    private static Sprite knobSprite;
    private static Sprite checkmarkSprite;
    private static Sprite dropdownSprite;
    private static Sprite maskSprite;

    [MenuItem("Tools/Main Menu/Rebuild Settings Menu")]
    public static void Build()
    {
        var menu = Object.FindFirstObjectByType<MainMenuUI>(FindObjectsInactive.Include);
        if (menu == null)
        {
            EditorUtility.DisplayDialog(DialogTitle,
                "No MainMenuUI found in the open scene.\n\nOpen " + MainMenuScenePath + " and run this again.",
                "OK");
            return;
        }

        var lobby = Object.FindFirstObjectByType<LobbyScreenUI>(FindObjectsInactive.Include);
        SettingsPanel panel = Build(menu, lobby, out string error);
        if (panel == null)
        {
            EditorUtility.DisplayDialog(DialogTitle, error, "OK");
            return;
        }

        EditorSceneManager.MarkSceneDirty(menu.gameObject.scene);
        Selection.activeGameObject = panel.gameObject;
        Debug.Log("[Settings] Settings menu rebuilt and wired" +
                  (lobby == null ? " (no LobbyScreenUI found: lobby button skipped)" : "") +
                  ". Save the scene (Ctrl+S).");
    }

    /// <summary>Batchmode entry: open MainMenu.unity, rebuild, save. Used from the command line.</summary>
    public static void BuildMainMenuSceneBatch()
    {
        var scene = EditorSceneManager.OpenScene(MainMenuScenePath, OpenSceneMode.Single);
        var menu = Object.FindFirstObjectByType<MainMenuUI>(FindObjectsInactive.Include);
        if (menu == null) throw new System.Exception("[Settings] No MainMenuUI in " + MainMenuScenePath);

        var lobby = Object.FindFirstObjectByType<LobbyScreenUI>(FindObjectsInactive.Include);
        if (Build(menu, lobby, out string error) == null) throw new System.Exception("[Settings] " + error);
        if (!EditorSceneManager.SaveScene(scene))
            throw new System.Exception("[Settings] Failed to save " + MainMenuScenePath);

        Debug.Log("[Settings] Settings menu rebuilt and saved to " + MainMenuScenePath);
    }

    /// <summary>
    /// Builds the window under the main menu's canvas and points both screens at it. The lobby is
    /// optional. Returns null, with the reason in <paramref name="error"/>, when the main menu lacks
    /// what the window needs.
    /// </summary>
    public static SettingsPanel Build(MainMenuUI menu, LobbyScreenUI lobby, out string error)
    {
        error = null;
        var menuSo = new SerializedObject(menu);
        var menuPanel = menuSo.FindProperty("menuPanel").objectReferenceValue as GameObject;
        if (menuPanel == null)
        {
            error = "MainMenuUI has no menuPanel assigned. Assign it and run this again.";
            return null;
        }

        Canvas[] canvases = menuPanel.GetComponentsInParent<Canvas>(true);
        if (canvases.Length == 0)
        {
            error = "MainMenuUI's menuPanel is not under a Canvas.";
            return null;
        }
        Canvas canvas = canvases[canvases.Length - 1];

        SerializedObject lobbySo = lobby != null ? new SerializedObject(lobby) : null;
        var lobbyPanel = lobbySo != null ? lobbySo.FindProperty("lobbyPanel").objectReferenceValue as GameObject : null;

        Undo.SetCurrentGroupName(UndoLabel);
        int group = Undo.GetCurrentGroup();
        LoadSprites();

        RemovePrevious(canvas.transform, menuPanel.transform, lobbyPanel != null ? lobbyPanel.transform : null,
            menuSo, lobbySo);

        var root = Stretch(new GameObject(RootName, typeof(RectTransform)), canvas.transform);
        root.SetAsLastSibling();
        var panel = root.gameObject.AddComponent<SettingsPanel>();
        var video = root.gameObject.AddComponent<VideoSettingsSection>();
        BuildWindow(root, panel, video);
        SetUiLayer(root.gameObject);
        Undo.RegisterCreatedObjectUndo(root.gameObject, UndoLabel);

        menuSo.Update();
        Set(menuSo, "optionsButton", BuildMenuButton(menuSo, menuPanel.transform));
        Set(menuSo, "settingsPanel", panel);
        menuSo.ApplyModifiedProperties();

        if (lobbySo != null)
        {
            lobbySo.Update();
            Set(lobbySo, "optionsButton", lobbyPanel != null ? BuildLobbyButton(lobbySo, lobbyPanel.transform) : null);
            Set(lobbySo, "settingsPanel", panel);
            lobbySo.ApplyModifiedProperties();
        }

        Undo.CollapseUndoOperations(group);
        return panel;
    }

    // ---------------------------------------------------------------- teardown

    /// <summary>
    /// Deletes what an earlier run built: SettingsRoot under the canvas, SettingsButton under each
    /// screen's panel, and whatever the screens' settingsPanel / optionsButton fields point at.
    /// Never deletes anything holding the canvas, a screen's panel or a screen component.
    /// </summary>
    private static void RemovePrevious(Transform canvas, Transform menuPanel, Transform lobbyPanel,
        params SerializedObject[] screens)
    {
        var doomed = new HashSet<GameObject>();
        foreach (Transform child in canvas)
            if (child.name == RootName) doomed.Add(child.gameObject);
        AddNamedChildren(doomed, menuPanel, ButtonName);
        AddNamedChildren(doomed, lobbyPanel, ButtonName);

        var keep = new List<Transform> { canvas, menuPanel, lobbyPanel };
        foreach (var so in screens)
        {
            if (so == null) continue;
            keep.Add(((Component)so.targetObject).transform);
            foreach (var field in new[] { "settingsPanel", "optionsButton" })
                if (so.FindProperty(field).objectReferenceValue is Component c) doomed.Add(c.gameObject);
        }

        foreach (var go in doomed)
        {
            if (go == null || HoldsAny(go.transform, keep)) continue;
            Undo.DestroyObjectImmediate(go);
        }
    }

    private static void AddNamedChildren(HashSet<GameObject> doomed, Transform parent, string name)
    {
        if (parent == null) return;
        foreach (Transform child in parent)
            if (child.name == name) doomed.Add(child.gameObject);
    }

    private static bool HoldsAny(Transform candidate, List<Transform> keep)
    {
        foreach (var k in keep)
            if (k != null && k.IsChildOf(candidate)) return true;
        return false;
    }

    // ---------------------------------------------------------------- window

    private static void BuildWindow(RectTransform root, SettingsPanel panel, VideoSettingsSection video)
    {
        var window = Stretch(new GameObject("SettingsWindow", typeof(RectTransform)), root);
        // A raycast target, so nothing behind the window reacts to clicks.
        Fill(Stretch(new GameObject("Backdrop", typeof(RectTransform)), window), HudStyle.Backdrop, true);

        var card = Panel("Card", window, Center, Vector2.zero, CardSize, HudStyle.Card);
        Label("Title", card, "SETTINGS", HudStyle.SizeTitle, HudStyle.Text, TextAlignmentOptions.Midline, true,
            Top, new Vector2(0f, -28f), new Vector2(CardSize.x - 80f, 52f));

        Button audioTabButton = TabButton("AudioTabButton", card, "AUDIO", -TabPitch);
        Button videoTabButton = TabButton("VideoTabButton", card, "VIDEO", 0f);
        Button gameplayTabButton = TabButton("GameplayTabButton", card, "GAMEPLAY", TabPitch);
        Fill(Rect("TabDivider", card, Top, new Vector2(0f, -176f), new Vector2(CardSize.x - 120f, 2f)),
            HudStyle.Track, false);

        var audioTab = Stretch(new GameObject("AudioTab", typeof(RectTransform)), card);
        Slider master = SliderRow(audioTab, 0, "Master Volume", "Master", out TextMeshProUGUI masterValue);
        Slider music = SliderRow(audioTab, 1, "Music", "Music", out TextMeshProUGUI musicValue);
        Slider sfx = SliderRow(audioTab, 2, "Sound Effects", "Sfx", out TextMeshProUGUI sfxValue);
        Slider ui = SliderRow(audioTab, 3, "Interface", "Ui", out TextMeshProUGUI uiValue);
        Button audioReset = ResetButton("AudioResetButton", audioTab);

        // Dropdown captions are samples; VideoSettingsSection repopulates every list when the
        // window opens.
        var videoTab = Stretch(new GameObject("VideoTab", typeof(RectTransform)), card);
        TMP_Dropdown resolution = DropdownRow(videoTab, 0, "Resolution", "Resolution", "1920 x 1080");
        TMP_Dropdown displayMode = DropdownRow(videoTab, 1, "Display Mode", "DisplayMode", "Fullscreen (Borderless)");
        Toggle vsync = ToggleRow(videoTab, 2, "VSync", "VSync");
        TMP_Dropdown fpsCap = DropdownRow(videoTab, 3, "Frame Rate Limit", "FpsCap", "Uncapped");
        Button videoReset = ResetButton("VideoResetButton", videoTab);

        var gameplayTab = Stretch(new GameObject("GameplayTab", typeof(RectTransform)), card);
        Slider shake = SliderRow(gameplayTab, 0, "Camera Shake", "CameraShake", out TextMeshProUGUI shakeValue);
        Toggle damageNumbers = ToggleRow(gameplayTab, 1, "Damage Numbers", "DamageNumbers");
        Button gameplayReset = ResetButton("GameplayResetButton", gameplayTab);

        Button close = MakeButton("CloseButton", card, BottomRight, new Vector2(-60f, 40f), new Vector2(200f, 56f),
            "Back", PrimaryColor, TextSize, false);

        // Built last so it draws over the card.
        GameObject confirmPanel = BuildConfirmPrompt(window, out TextMeshProUGUI countdown, out Button keep,
            out Button revert);

        var panelSo = new SerializedObject(panel);
        Set(panelSo, "panelRoot", window.gameObject);
        Set(panelSo, "closeButton", close);
        Set(panelSo, "audioTabButton", audioTabButton);
        Set(panelSo, "videoTabButton", videoTabButton);
        Set(panelSo, "gameplayTabButton", gameplayTabButton);
        Set(panelSo, "audioTab", audioTab.gameObject);
        Set(panelSo, "videoTab", videoTab.gameObject);
        Set(panelSo, "gameplayTab", gameplayTab.gameObject);
        Set(panelSo, "masterSlider", master);
        Set(panelSo, "musicSlider", music);
        Set(panelSo, "sfxSlider", sfx);
        Set(panelSo, "uiSlider", ui);
        Set(panelSo, "masterValueLabel", masterValue);
        Set(panelSo, "musicValueLabel", musicValue);
        Set(panelSo, "sfxValueLabel", sfxValue);
        Set(panelSo, "uiValueLabel", uiValue);
        Set(panelSo, "audioResetButton", audioReset);
        Set(panelSo, "cameraShakeSlider", shake);
        Set(panelSo, "cameraShakeValueLabel", shakeValue);
        Set(panelSo, "damageNumbersToggle", damageNumbers);
        Set(panelSo, "gameplayResetButton", gameplayReset);
        Set(panelSo, "video", video);
        panelSo.ApplyModifiedPropertiesWithoutUndo();

        var videoSo = new SerializedObject(video);
        Set(videoSo, "resolutionDropdown", resolution);
        Set(videoSo, "displayModeDropdown", displayMode);
        Set(videoSo, "vsyncToggle", vsync);
        Set(videoSo, "fpsCapDropdown", fpsCap);
        Set(videoSo, "videoResetButton", videoReset);
        Set(videoSo, "confirmPanel", confirmPanel);
        Set(videoSo, "confirmCountdownLabel", countdown);
        Set(videoSo, "confirmKeepButton", keep);
        Set(videoSo, "confirmRevertButton", revert);
        videoSo.ApplyModifiedPropertiesWithoutUndo();

        // Saved in the state SettingsPanel.Open shows: Audio tab open, prompt hidden.
        Color selected = panelSo.FindProperty("selectedTabColor").colorValue;
        Color idle = panelSo.FindProperty("idleTabColor").colorValue;
        audioTabButton.targetGraphic.color = selected;
        videoTabButton.targetGraphic.color = idle;
        gameplayTabButton.targetGraphic.color = idle;
        videoTab.gameObject.SetActive(false);
        gameplayTab.gameObject.SetActive(false);
        confirmPanel.SetActive(false);
        // Hidden in the editor so it doesn't cover the menu; SettingsPanel.Open shows it.
        window.gameObject.SetActive(false);
    }

    /// <summary>
    /// Modal: its dim layer swallows clicks, so the only ways out are Keep, Revert, Esc or letting
    /// the countdown run out.
    /// </summary>
    private static GameObject BuildConfirmPrompt(RectTransform window, out TextMeshProUGUI countdown,
        out Button keep, out Button revert)
    {
        var prompt = Stretch(new GameObject("ConfirmPanel", typeof(RectTransform)), window);
        Fill(prompt, HudStyle.Backdrop, true);

        var dialog = Panel("ConfirmDialog", prompt, Center, Vector2.zero, new Vector2(640f, 230f), DialogColor);
        countdown = Label("ConfirmCountdownLabel", dialog, "Keep these display settings? Reverting in 10s", 26,
            HudStyle.Text, TextAlignmentOptions.Midline, false, Top, new Vector2(0f, -32f), new Vector2(580f, 80f));
        countdown.textWrappingMode = TextWrappingModes.Normal;

        keep = MakeButton("ConfirmKeepButton", dialog, Bottom, new Vector2(-110f, 36f), new Vector2(190f, 56f),
            "Keep", ConfirmColor, TextSize, false);
        revert = MakeButton("ConfirmRevertButton", dialog, Bottom, new Vector2(110f, 36f), new Vector2(190f, 56f),
            "Revert", SecondaryColor, TextSize, false);
        return prompt.gameObject;
    }

    // ---------------------------------------------------------------- screen buttons

    /// <summary>Under Host, with Host's size and font and the same spacing as Join -> Host.</summary>
    private static Button BuildMenuButton(SerializedObject menuSo, Transform menuPanel)
    {
        var rt = Rect(ButtonName, menuPanel, Center, new Vector2(0f, -200f), new Vector2(400f, 70f));
        int fontSize = 28;

        var host = menuSo.FindProperty("hostButton").objectReferenceValue as Button;
        var join = menuSo.FindProperty("joinButton").objectReferenceValue as Button;
        if (host != null && host.transform.parent == menuPanel)
        {
            var hostRt = (RectTransform)host.transform;
            float pitch = join != null && join.transform.parent == menuPanel
                ? ((RectTransform)join.transform).anchoredPosition.y - hostRt.anchoredPosition.y
                : hostRt.rect.height + 20f;
            rt.anchorMin = hostRt.anchorMin;
            rt.anchorMax = hostRt.anchorMax;
            rt.pivot = hostRt.pivot;
            rt.sizeDelta = hostRt.sizeDelta;
            rt.anchoredPosition = hostRt.anchoredPosition - new Vector2(0f, pitch);
            fontSize = LabelSize(host, fontSize);
        }

        var button = ButtonOn(rt, "Settings", SecondaryColor, fontSize, false);
        SetUiLayer(button.gameObject);
        Undo.RegisterCreatedObjectUndo(button.gameObject, UndoLabel);
        return button;
    }

    /// <summary>Bottom-right, mirroring the Upgrade Path button bottom-left.</summary>
    private static Button BuildLobbyButton(SerializedObject lobbySo, Transform lobbyPanel)
    {
        var rt = Rect(ButtonName, lobbyPanel, BottomRight, new Vector2(-40f, 40f), new Vector2(220f, 50f));
        int fontSize = 24;

        var upgrade = lobbySo.FindProperty("loadoutToggleButton").objectReferenceValue as Button;
        if (upgrade != null && upgrade.transform.parent == lobbyPanel)
        {
            var src = (RectTransform)upgrade.transform;
            rt.anchorMin = new Vector2(1f - src.anchorMax.x, src.anchorMin.y);
            rt.anchorMax = new Vector2(1f - src.anchorMin.x, src.anchorMax.y);
            rt.pivot = new Vector2(1f - src.pivot.x, src.pivot.y);
            rt.sizeDelta = src.sizeDelta;
            rt.anchoredPosition = new Vector2(-src.anchoredPosition.x, src.anchoredPosition.y);
            fontSize = LabelSize(upgrade, fontSize);
        }

        var button = ButtonOn(rt, "Settings", SecondaryColor, fontSize, false);
        SetUiLayer(button.gameObject);
        Undo.RegisterCreatedObjectUndo(button.gameObject, UndoLabel);
        return button;
    }

    private static int LabelSize(Button button, int fallback)
    {
        var label = button.GetComponentInChildren<TMP_Text>(true);
        return label != null ? Mathf.RoundToInt(label.fontSize) : fallback;
    }

    // ---------------------------------------------------------------- rows

    private static float RowY(int row) => -(FirstRowY + RowPitch * row);

    /// <summary>Left edge at x, vertically centred on the row.</summary>
    private static RectTransform RowRect(string name, Transform tab, float x, int row, Vector2 size) =>
        Rect(name, tab, TopLeft, new Vector2(0f, 0.5f), new Vector2(x, RowY(row)), size);

    private static void RowLabel(Transform tab, int row, string text, string name)
    {
        Text(RowRect(name + "Label", tab, LabelX, row, new Vector2(ControlX - LabelX - 20f, 48f)), text,
            TextSize, HudStyle.Text, TextAlignmentOptions.MidlineLeft, false);
    }

    private static Slider SliderRow(Transform tab, int row, string label, string name, out TextMeshProUGUI value)
    {
        RowLabel(tab, row, label, name);
        Slider slider = MakeSlider(RowRect(name + "Slider", tab, ControlX, row, new Vector2(ControlWidth, 28f)));
        value = Text(RowRect(name + "Value", tab, ValueX, row, new Vector2(80f, 48f)), "100%", ValueSize,
            HudStyle.TextDim, TextAlignmentOptions.MidlineLeft, false);
        return slider;
    }

    private static Toggle ToggleRow(Transform tab, int row, string label, string name)
    {
        RowLabel(tab, row, label, name);
        var rt = RowRect(name + "Toggle", tab, ControlX, row, new Vector2(40f, 40f));
        var background = Stretch(new GameObject("Background", typeof(RectTransform)), rt);
        Image backgroundImage = Sliced(background, uiSprite, ControlColor);
        // The built-in checkmark sprite is dark grey and tinting can't lighten it, so "on" is an
        // accent fill inside the box instead.
        var check = StretchRect("Checkmark", background, new Vector2(7f, 7f), new Vector2(-7f, -7f));
        Image checkImage = Sliced(check, uiSprite, PrimaryColor);
        checkImage.raycastTarget = false;

        var toggle = rt.gameObject.AddComponent<Toggle>();
        toggle.targetGraphic = backgroundImage;
        toggle.graphic = checkImage;
        toggle.isOn = true;
        return toggle;
    }

    private static TMP_Dropdown DropdownRow(Transform tab, int row, string label, string name, string sample)
    {
        RowLabel(tab, row, label, name);
        GameObject go = TMP_DefaultControls.CreateDropdown(new TMP_DefaultControls.Resources
        {
            standard = uiSprite,
            background = backgroundSprite,
            inputField = inputFieldSprite,
            knob = knobSprite,
            checkmark = checkmarkSprite,
            dropdown = dropdownSprite,
            mask = maskSprite,
        });
        go.name = name + "Dropdown";
        var rt = (RectTransform)go.transform;
        rt.SetParent(tab, false);
        rt.anchorMin = rt.anchorMax = TopLeft;
        rt.pivot = new Vector2(0f, 0.5f);
        rt.sizeDelta = new Vector2(ControlWidth, 48f);
        rt.anchoredPosition = new Vector2(ControlX, RowY(row));

        var dropdown = go.GetComponent<TMP_Dropdown>();
        StyleDropdown(dropdown);
        dropdown.ClearOptions();
        dropdown.AddOptions(new List<string> { sample });
        return dropdown;
    }

    /// <summary>
    /// Restyles TMP's default dropdown for the dark card: larger text and items, readable hover.
    /// The built-in arrow and checkmark sprites are dark grey and tinting can't lighten them, so
    /// the arrow becomes a light chevron and the current option is marked with a light dot.
    /// </summary>
    private static void StyleDropdown(TMP_Dropdown dropdown)
    {
        dropdown.targetGraphic.color = ControlColor;

        StyleText(dropdown.captionText, ValueSize);
        dropdown.captionText.rectTransform.offsetMin = new Vector2(14f, 4f);
        dropdown.captionText.rectTransform.offsetMax = new Vector2(-44f, -4f);

        var arrow = (RectTransform)dropdown.transform.Find("Arrow");
        Object.DestroyImmediate(arrow.GetComponent<Image>());
        arrow.sizeDelta = new Vector2(24f, 24f);
        arrow.anchoredPosition = new Vector2(-22f, 0f);
        ChevronStroke(arrow, -3.5f, -45f);
        ChevronStroke(arrow, 3.5f, 45f);

        // Maximum list height; TMP_Dropdown shrinks it to fit shorter lists.
        RectTransform template = dropdown.template;
        template.sizeDelta = new Vector2(0f, 300f);
        template.GetComponent<Image>().color = ListColor;
        template.GetComponent<ScrollRect>().scrollSensitivity = 30f;

        var scrollbar = template.Find("Scrollbar").GetComponent<Scrollbar>();
        scrollbar.GetComponent<Image>().color = ListColor;
        scrollbar.handleRect.GetComponent<Image>().color = SecondaryColor;

        var content = (RectTransform)template.Find("Viewport/Content");
        content.sizeDelta = new Vector2(0f, 48f);
        var item = (RectTransform)content.Find("Item");
        item.sizeDelta = new Vector2(0f, 40f);

        // A white item background lets the colour block alone decide each state's shade, so hover
        // reads clearly against the list.
        var itemToggle = item.GetComponent<Toggle>();
        itemToggle.targetGraphic.color = Color.white;
        ColorBlock colors = itemToggle.colors;
        colors.normalColor = ListColor;
        colors.highlightedColor = PrimaryColor;
        colors.pressedColor = PressedColor;
        colors.selectedColor = ControlColor;
        colors.disabledColor = ListColor;
        itemToggle.colors = colors;

        var checkmark = (RectTransform)item.Find("Item Checkmark");
        checkmark.sizeDelta = new Vector2(10f, 10f);
        checkmark.anchoredPosition = new Vector2(18f, 0f);
        var checkmarkImage = checkmark.GetComponent<Image>();
        checkmarkImage.sprite = knobSprite;
        checkmarkImage.color = HudStyle.Text;

        StyleText(dropdown.itemText, ValueSize);
        dropdown.itemText.rectTransform.offsetMin = new Vector2(38f, 1f);
        dropdown.itemText.rectTransform.offsetMax = new Vector2(-10f, -2f);
    }

    /// <summary>One arm of the dropdown's "v": a short light bar, rotated about its centre.</summary>
    private static void ChevronStroke(Transform arrow, float x, float angle)
    {
        var stroke = Rect("Stroke", arrow, Center, new Vector2(x, 0f), new Vector2(10f, 3f));
        stroke.localRotation = Quaternion.Euler(0f, 0f, angle);
        Fill(stroke, HudStyle.Text, false);
    }

    private static void StyleText(TMP_Text text, int fontSize)
    {
        text.fontSize = fontSize;
        text.color = HudStyle.Text;
        text.alignment = TextAlignmentOptions.MidlineLeft;
        text.textWrappingMode = TextWrappingModes.NoWrap;
        text.overflowMode = TextOverflowModes.Ellipsis;
    }

    private static Slider MakeSlider(RectTransform rt)
    {
        // GameObject > UI > Slider's structure, with insets sized for a 28 px round handle so the
        // fill always ends under the handle's centre.
        Sliced(StretchRect("Background", rt, new Vector2(0f, 0.25f), new Vector2(1f, 0.75f), Vector2.zero, Vector2.zero),
            backgroundSprite, ControlColor);

        var fillArea = StretchRect("Fill Area", rt, new Vector2(0f, 0.25f), new Vector2(1f, 0.75f),
            new Vector2(7f, 0f), new Vector2(-21f, 0f));
        var fill = (RectTransform)new GameObject("Fill", typeof(RectTransform)).transform;
        fill.SetParent(fillArea, false);
        fill.sizeDelta = new Vector2(14f, 0f);
        Sliced(fill, uiSprite, PrimaryColor);

        var handleArea = StretchRect("Handle Slide Area", rt, new Vector2(14f, 0f), new Vector2(-14f, 0f));
        var handle = (RectTransform)new GameObject("Handle", typeof(RectTransform)).transform;
        handle.SetParent(handleArea, false);
        handle.sizeDelta = new Vector2(28f, 0f);
        var handleImage = handle.gameObject.AddComponent<Image>();
        handleImage.sprite = knobSprite;
        handleImage.color = HudStyle.Text;

        var slider = rt.gameObject.AddComponent<Slider>();
        slider.fillRect = fill;
        slider.handleRect = handle;
        slider.targetGraphic = handleImage;
        slider.direction = Slider.Direction.LeftToRight;
        slider.value = 1f;
        return slider;
    }

    private static Button TabButton(string name, Transform card, string text, float x) =>
        MakeButton(name, card, Top, new Vector2(x, TabY), new Vector2(220f, 52f), text, Color.white, TextSize, true);

    private static Button ResetButton(string name, Transform tab) =>
        MakeButton(name, tab, BottomLeft, new Vector2(60f, 40f), new Vector2(260f, 56f), "Reset to Defaults",
            SecondaryColor, TextSize, false);

    // ---------------------------------------------------------------- primitives

    private static readonly Vector2 Center = new Vector2(0.5f, 0.5f);
    private static readonly Vector2 Top = new Vector2(0.5f, 1f);
    private static readonly Vector2 Bottom = new Vector2(0.5f, 0f);
    private static readonly Vector2 TopLeft = new Vector2(0f, 1f);
    private static readonly Vector2 BottomLeft = new Vector2(0f, 0f);
    private static readonly Vector2 BottomRight = new Vector2(1f, 0f);

    /// <summary>Anchor and pivot share one point, so pos is the offset of that edge/corner.</summary>
    private static RectTransform Rect(string name, Transform parent, Vector2 anchor, Vector2 pos, Vector2 size) =>
        Rect(name, parent, anchor, anchor, pos, size);

    private static RectTransform Rect(string name, Transform parent, Vector2 anchor, Vector2 pivot, Vector2 pos,
        Vector2 size)
    {
        var rt = (RectTransform)new GameObject(name, typeof(RectTransform)).transform;
        rt.SetParent(parent, false);
        rt.anchorMin = rt.anchorMax = anchor;
        rt.pivot = pivot;
        rt.sizeDelta = size;
        rt.anchoredPosition = pos;
        return rt;
    }

    private static RectTransform Stretch(GameObject go, Transform parent) =>
        StretchRect((RectTransform)go.transform, parent, Vector2.zero, Vector2.one, Vector2.zero, Vector2.zero);

    private static RectTransform StretchRect(string name, Transform parent, Vector2 offsetMin, Vector2 offsetMax) =>
        StretchRect(name, parent, Vector2.zero, Vector2.one, offsetMin, offsetMax);

    private static RectTransform StretchRect(string name, Transform parent, Vector2 anchorMin, Vector2 anchorMax,
        Vector2 offsetMin, Vector2 offsetMax) =>
        StretchRect((RectTransform)new GameObject(name, typeof(RectTransform)).transform, parent, anchorMin,
            anchorMax, offsetMin, offsetMax);

    private static RectTransform StretchRect(RectTransform rt, Transform parent, Vector2 anchorMin, Vector2 anchorMax,
        Vector2 offsetMin, Vector2 offsetMax)
    {
        rt.SetParent(parent, false);
        rt.anchorMin = anchorMin;
        rt.anchorMax = anchorMax;
        rt.offsetMin = offsetMin;
        rt.offsetMax = offsetMax;
        return rt;
    }

    private static RectTransform Panel(string name, Transform parent, Vector2 anchor, Vector2 pos, Vector2 size,
        Color color)
    {
        var rt = Rect(name, parent, anchor, pos, size);
        Sliced(rt, uiSprite, color).raycastTarget = false;
        return rt;
    }

    private static Image Fill(RectTransform rt, Color color, bool raycastTarget)
    {
        var image = rt.gameObject.AddComponent<Image>();
        image.color = color;
        image.raycastTarget = raycastTarget;
        return image;
    }

    private static Image Sliced(RectTransform rt, Sprite sprite, Color color)
    {
        var image = rt.gameObject.AddComponent<Image>();
        image.sprite = sprite;
        image.type = Image.Type.Sliced;
        image.color = color;
        return image;
    }

    private static Button MakeButton(string name, Transform parent, Vector2 anchor, Vector2 pos, Vector2 size,
        string text, Color color, int fontSize, bool bold) =>
        ButtonOn(Rect(name, parent, anchor, pos, size), text, color, fontSize, bold);

    private static Button ButtonOn(RectTransform rt, string text, Color color, int fontSize, bool bold)
    {
        var image = Sliced(rt, uiSprite, color);
        var button = rt.gameObject.AddComponent<Button>();
        button.targetGraphic = image;
        // Centred on the font's line metrics like the scene's existing buttons, so labels share a
        // baseline whatever their descenders.
        Text(Stretch(new GameObject(rt.name + "Label", typeof(RectTransform)), rt), text, fontSize, HudStyle.Text,
            TextAlignmentOptions.Center, bold);
        return button;
    }

    private static TextMeshProUGUI Label(string name, Transform parent, string text, int fontSize, Color color,
        TextAlignmentOptions align, bool bold, Vector2 anchor, Vector2 pos, Vector2 size) =>
        Text(Rect(name, parent, anchor, pos, size), text, fontSize, color, align, bold);

    private static TextMeshProUGUI Text(RectTransform rt, string text, int fontSize, Color color,
        TextAlignmentOptions align, bool bold)
    {
        var t = rt.gameObject.AddComponent<TextMeshProUGUI>();
        t.text = text;
        t.fontSize = fontSize;
        t.color = color;
        t.alignment = align;
        t.fontStyle = bold ? FontStyles.Bold : FontStyles.Normal;
        t.textWrappingMode = TextWrappingModes.NoWrap;
        t.overflowMode = TextOverflowModes.Overflow;
        t.raycastTarget = false;
        return t;
    }

    private static void SetUiLayer(GameObject go)
    {
        int layer = LayerMask.NameToLayer("UI");
        foreach (Transform t in go.GetComponentsInChildren<Transform>(true))
            t.gameObject.layer = layer;
    }

    /// <summary>Fails loudly when a field was renamed, instead of leaving a control silently unwired.</summary>
    private static void Set(SerializedObject so, string field, Object value)
    {
        SerializedProperty property = so.FindProperty(field);
        if (property == null)
            throw new System.InvalidOperationException(
                so.targetObject.GetType().Name + " has no serialized field '" + field + "'. Update SettingsMenuBuilder.");
        property.objectReferenceValue = value;
    }

    private static void LoadSprites()
    {
        uiSprite = AssetDatabase.GetBuiltinExtraResource<Sprite>("UI/Skin/UISprite.psd");
        backgroundSprite = AssetDatabase.GetBuiltinExtraResource<Sprite>("UI/Skin/Background.psd");
        inputFieldSprite = AssetDatabase.GetBuiltinExtraResource<Sprite>("UI/Skin/InputFieldBackground.psd");
        knobSprite = AssetDatabase.GetBuiltinExtraResource<Sprite>("UI/Skin/Knob.psd");
        checkmarkSprite = AssetDatabase.GetBuiltinExtraResource<Sprite>("UI/Skin/Checkmark.psd");
        dropdownSprite = AssetDatabase.GetBuiltinExtraResource<Sprite>("UI/Skin/DropdownArrow.psd");
        maskSprite = AssetDatabase.GetBuiltinExtraResource<Sprite>("UI/Skin/UIMask.psd");
    }
}
