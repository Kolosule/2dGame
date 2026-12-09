using System.Collections.Generic;
using TMPro;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.UI;
using Game.Buffs.Core;

/// <summary>
/// One-click builder for the simple in-match HUD. Removes the legacy HUD objects from the open
/// scene's HUD canvas, builds a fresh labelled layout, and wires every display's serialized
/// references (PlayerHud, TeamScoreDisplay, MatchPhaseHud, HealthSegmentDisplay, CoinDisplay,
/// BuffIconDisplay x4, FlagStatusDisplay, NextUpgradeDisplay, RespawnCountdownDisplay, HudToastFeed, and
/// CTFGameManager.notificationText). Finishes by rebuilding the Tab scoreboard.
///
/// Layout (1920x1080 reference):
///   top    : [BLUE n | clock | n RED], flag status, Vanguard line,
///            Sudden Death banner, match message, unlock toast
///   centre : countdown; respawn countdown while dead; carrier objective hint above the bottom panels
///   bottom : left = health + coins, right = abilities + next unlock
///
/// Re-runnable and undo-friendly. All colours and sizes come from HudStyle. The scoreboard
/// component is kept. Flag arrows are rebuilt by FlagArrowHudBuilder.
/// </summary>
public static class SimpleHudBuilder
{
    private const string UndoLabel = "Rebuild Simple HUD";
    private const string RootName = "HUD";
    private const string ResultsName = "ResultsPanel";
    private const string GameplayScenePath = "Assets/Scenes/Gameplay.unity";

    // Names of objects created by earlier HUD builders / hand edits that this builder replaces.
    private static readonly string[] LegacyNames =
        { RootName, ResultsName, "PlayerHud", "UnlockToast", "SuddenDeathBanner", "NotificationText" };

    private static Sprite uiSprite;

    [MenuItem("Tools/HUD/Rebuild Simple HUD")]
    public static void Build()
    {
        var phaseHud = Object.FindFirstObjectByType<MatchPhaseHud>(FindObjectsInactive.Include);
        Canvas canvas = phaseHud != null ? phaseHud.GetComponentInParent<Canvas>(true) : null;
        if (canvas == null) canvas = Object.FindFirstObjectByType<Canvas>(FindObjectsInactive.Include);
        if (canvas == null)
        {
            EditorUtility.DisplayDialog("Simple HUD Builder", "No Canvas found in the open scene.", "OK");
            return;
        }

        Undo.SetCurrentGroupName(UndoLabel);
        int group = Undo.GetCurrentGroup();
        uiSprite = AssetDatabase.GetBuiltinExtraResource<Sprite>("UI/Skin/UISprite.psd");

        if (phaseHud == null) phaseHud = Undo.AddComponent<MatchPhaseHud>(canvas.gameObject);
        var ctf = Object.FindFirstObjectByType<CTFGameManager>(FindObjectsInactive.Include);

        ConfigureScaler(canvas);
        RemoveLegacy(canvas, phaseHud, ctf);
        FlagArrowHudBuilder.Build(canvas);

        var root = Stretch(new GameObject(RootName, typeof(RectTransform)), canvas.transform);
        root.SetAsFirstSibling();
        var playerHud = root.gameObject.AddComponent<PlayerHud>();
        var liveHudGroup = root.gameObject.AddComponent<CanvasGroup>();
        liveHudGroup.blocksRaycasts = false;
        liveHudGroup.interactable = false;

        HudToastFeed toast = BuildMessages(root, out TextMeshProUGUI matchMessage, out GameObject suddenDeath);
        TeamScoreDisplay scores = BuildTopBar(root, toast, out TextMeshProUGUI timer);
        FlagStatusDisplay flags = BuildFlagStatus(root);
        BuildCountdown(root, out GameObject countdownRoot, out TextMeshProUGUI countdownLabel,
            out TextMeshProUGUI countdownNumber);
        var status = BuildStatusPanel(root, out CoinDisplay coins);
        var abilities = BuildAbilitiesPanel(root, toast, out NextUpgradeDisplay nextUpgrade);
        RespawnCountdownDisplay respawn = BuildRespawnCountdown(root);
        Undo.RegisterCreatedObjectUndo(root.gameObject, UndoLabel);

        var results = BuildResults(canvas.transform, out TextMeshProUGUI winner, out TextMeshProUGUI finalScore,
            out TextMeshProUGUI returnCountdown, out Button returnButton);
        Undo.RegisterCreatedObjectUndo(results, UndoLabel);

        // PlayerHud binds each display to the local player once it exists.
        var displays = new List<MonoBehaviour> { scores, status, coins, flags, nextUpgrade, respawn };
        displays.AddRange(abilities);
        var hudSo = new SerializedObject(playerHud);
        SetArray(hudSo.FindProperty("displays"), displays);
        hudSo.ApplyModifiedPropertiesWithoutUndo();

        var scoreboard = Object.FindFirstObjectByType<ScoreboardPanel>(FindObjectsInactive.Include);
        var phaseSo = new SerializedObject(phaseHud);
        phaseSo.FindProperty("countdownRoot").objectReferenceValue = countdownRoot;
        phaseSo.FindProperty("countdownText").objectReferenceValue = countdownNumber;
        phaseSo.FindProperty("countdownLabel").objectReferenceValue = countdownLabel;
        phaseSo.FindProperty("matchTimerRoot").objectReferenceValue = timer.gameObject;
        phaseSo.FindProperty("matchTimerText").objectReferenceValue = timer;
        phaseSo.FindProperty("suddenDeathRoot").objectReferenceValue = suddenDeath;
        phaseSo.FindProperty("liveHudGroup").objectReferenceValue = liveHudGroup;
        phaseSo.FindProperty("resultsPanel").objectReferenceValue = results;
        phaseSo.FindProperty("winnerText").objectReferenceValue = winner;
        phaseSo.FindProperty("finalScoreText").objectReferenceValue = finalScore;
        phaseSo.FindProperty("returnCountdownText").objectReferenceValue = returnCountdown;
        phaseSo.FindProperty("returnToLobbyButton").objectReferenceValue = returnButton;
        if (scoreboard != null) phaseSo.FindProperty("scoreboardPanel").objectReferenceValue = scoreboard;
        phaseSo.ApplyModifiedProperties();

        if (ctf != null)
        {
            var ctfSo = new SerializedObject(ctf);
            ctfSo.FindProperty("notificationText").objectReferenceValue = matchMessage;
            ctfSo.ApplyModifiedProperties();
        }

        // The scoreboard keeps its own builder; re-run it so it picks up HudStyle too.
        if (scoreboard != null) ScoreboardHudBuilder.Build();
        results.transform.SetAsLastSibling();

        Undo.CollapseUndoOperations(group);
        EditorSceneManager.MarkSceneDirty(canvas.gameObject.scene);
        Selection.activeGameObject = root.gameObject;

        Debug.Log("[HUD] Simple HUD rebuilt and wired" +
                  (ctf == null ? " (no CTFGameManager found: flag messages unwired)" : "") +
                  (scoreboard == null ? " (no ScoreboardPanel found: Tab board skipped)" : "") +
                  ". Save the scene (Ctrl+S).");
    }

    /// <summary>Batchmode entry: open Gameplay.unity, rebuild, save. Used from the command line.</summary>
    public static void BuildGameplaySceneBatch()
    {
        var scene = EditorSceneManager.OpenScene(GameplayScenePath, OpenSceneMode.Single);
        Build();
        if (!EditorSceneManager.SaveScene(scene))
            throw new System.Exception("[HUD] Failed to save " + GameplayScenePath);
    }

    // ---------------------------------------------------------------- setup / teardown

    private static void ConfigureScaler(Canvas canvas)
    {
        var scaler = canvas.GetComponent<CanvasScaler>();
        if (scaler == null) scaler = Undo.AddComponent<CanvasScaler>(canvas.gameObject);
        Undo.RecordObject(scaler, UndoLabel);
        scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
        scaler.referenceResolution = new Vector2(1920f, 1080f);
        scaler.screenMatchMode = CanvasScaler.ScreenMatchMode.MatchWidthOrHeight;
        scaler.matchWidthOrHeight = 0.5f;
    }

    /// <summary>
    /// Deletes the objects the old HUD was built from: known names directly under the canvas, plus
    /// whatever MatchPhaseHud / CTFGameManager / PlayerHud / HudToastFeed currently point at.
    /// Never touches the canvas itself, the flag arrows or the scoreboard.
    /// </summary>
    private static void RemoveLegacy(Canvas canvas, MatchPhaseHud phaseHud, CTFGameManager ctf)
    {
        var keep = new HashSet<GameObject> { canvas.gameObject };
        var scoreboard = Object.FindFirstObjectByType<ScoreboardPanel>(FindObjectsInactive.Include);
        if (scoreboard != null)
        {
            keep.Add(scoreboard.gameObject);
            var board = new SerializedObject(scoreboard).FindProperty("panelRoot").objectReferenceValue as GameObject;
            if (board != null) keep.Add(board);
        }
        var arrows = canvas.GetComponent<FlagDirectionHud>();
        if (arrows != null)
        {
            var so = new SerializedObject(arrows);
            foreach (var field in new[] { "team1Arrow", "team2Arrow" })
            {
                var rt = so.FindProperty(field + ".arrow").objectReferenceValue as RectTransform;
                if (rt != null) keep.Add(rt.gameObject);
            }
        }

        var doomed = new HashSet<GameObject>();
        foreach (Transform child in canvas.transform)
            if (System.Array.IndexOf(LegacyNames, child.name) >= 0) doomed.Add(child.gameObject);

        var phaseSo = new SerializedObject(phaseHud);
        foreach (var field in new[] { "countdownRoot", "matchTimerRoot", "suddenDeathRoot", "resultsPanel" })
            AddDoomed(doomed, phaseSo.FindProperty(field).objectReferenceValue as GameObject);
        foreach (var field in new[] { "countdownText", "matchTimerText" })
            AddDoomed(doomed, phaseSo.FindProperty(field).objectReferenceValue as Component);

        if (ctf != null)
            AddDoomed(doomed, new SerializedObject(ctf).FindProperty("notificationText").objectReferenceValue as Component);

        foreach (var hud in Object.FindObjectsByType<PlayerHud>(FindObjectsInactive.Include, FindObjectsSortMode.None))
            AddDoomed(doomed, hud);
        foreach (var feed in Object.FindObjectsByType<HudToastFeed>(FindObjectsInactive.Include, FindObjectsSortMode.None))
            AddDoomed(doomed, feed);

        foreach (var go in doomed)
        {
            if (go == null || keep.Contains(go)) continue;
            // Skip anything that would take a kept object down with it.
            bool holdsKept = false;
            foreach (var k in keep)
                if (k != null && k != go && k.transform.IsChildOf(go.transform)) { holdsKept = true; break; }
            if (holdsKept) continue;
            Undo.DestroyObjectImmediate(go);
        }
    }

    private static void AddDoomed(HashSet<GameObject> doomed, Component c)
    {
        if (c != null) doomed.Add(c.gameObject);
    }

    private static void AddDoomed(HashSet<GameObject> doomed, GameObject go)
    {
        if (go != null) doomed.Add(go);
    }

    // ---------------------------------------------------------------- sections

    private static TeamScoreDisplay BuildTopBar(RectTransform root, HudToastFeed toast, out TextMeshProUGUI timer)
    {
        var bar = Panel("TopBar", root, Top, new Vector2(0f, -8f), new Vector2(390f, 40f));

        var team1 = Label("Team1Score", bar, "BLUE  0", HudStyle.SizeLarge, HudStyle.Team1,
            TextAlignmentOptions.MidlineRight, true, Center, new Vector2(-124f, 0f), new Vector2(130f, 40f));
        timer = Label("MatchTimer", bar, "10:00", HudStyle.SizeLarge, HudStyle.Text,
            TextAlignmentOptions.Midline, true, Center, Vector2.zero, new Vector2(90f, 40f));
        var team2 = Label("Team2Score", bar, "0  RED", HudStyle.SizeLarge, HudStyle.Team2,
            TextAlignmentOptions.MidlineLeft, true, Center, new Vector2(124f, 0f), new Vector2(130f, 40f));

        var vanguard = Label("VanguardLine", root, "VANGUARD LOCKED", HudStyle.SizeTiny, HudStyle.TextDim,
            TextAlignmentOptions.Midline, false, Top, new Vector2(0f, -88f), new Vector2(500f, 16f));

        var display = bar.gameObject.AddComponent<TeamScoreDisplay>();
        var so = new SerializedObject(display);
        so.FindProperty("team1ScoreText").objectReferenceValue = team1;
        so.FindProperty("team2ScoreText").objectReferenceValue = team2;
        so.FindProperty("vanguardPips").arraySize = 0;
        so.FindProperty("vanguardProgressFill").objectReferenceValue = null;
        so.FindProperty("vanguardMilestoneText").objectReferenceValue = vanguard;
        so.FindProperty("toastFeed").objectReferenceValue = toast;
        so.ApplyModifiedPropertiesWithoutUndo();
        return display;
    }

    private static FlagStatusDisplay BuildFlagStatus(RectTransform root)
    {
        var row = Rect("FlagStatus", root, Top, new Vector2(0f, -66f), new Vector2(600f, 20f));
        var own = Label("YourFlag", row, "YOUR FLAG: SAFE", HudStyle.SizeSmall, HudStyle.Text,
            TextAlignmentOptions.MidlineRight, true, Center, new Vector2(-150f, 0f), new Vector2(280f, 20f));
        var enemy = Label("EnemyFlag", row, "ENEMY FLAG: AT BASE", HudStyle.SizeSmall, HudStyle.Text,
            TextAlignmentOptions.MidlineLeft, true, Center, new Vector2(150f, 0f), new Vector2(280f, 20f));
        Label("Divider", row, "|", HudStyle.SizeSmall, HudStyle.TextDim, TextAlignmentOptions.Midline, false,
            Center, Vector2.zero, new Vector2(20f, 20f));

        // Carrier hint sits low-centre, near the player's eyeline but clear of the bottom panels.
        var hint = Panel("CarrierObjective", root, Bottom, new Vector2(0f, 110f), new Vector2(340f, 28f));
        var hintText = Label("CarrierObjectiveText", hint, "BRING IT HOME TO WIN", HudStyle.SizeSmall,
            HudStyle.Accent, TextAlignmentOptions.Midline, true, Center, Vector2.zero, new Vector2(330f, 28f));
        hint.gameObject.SetActive(false);

        var display = row.gameObject.AddComponent<FlagStatusDisplay>();
        var so = new SerializedObject(display);
        so.FindProperty("ownFlagText").objectReferenceValue = own;
        so.FindProperty("enemyFlagText").objectReferenceValue = enemy;
        so.FindProperty("objectiveRoot").objectReferenceValue = hint.gameObject;
        so.FindProperty("objectiveText").objectReferenceValue = hintText;
        so.ApplyModifiedPropertiesWithoutUndo();
        return display;
    }

    private static HudToastFeed BuildMessages(RectTransform root, out TextMeshProUGUI matchMessage,
        out GameObject suddenDeath)
    {
        var banner = Rect("SuddenDeathBanner", root, Top, new Vector2(0f, -110f), new Vector2(420f, 28f));
        var bannerBg = banner.gameObject.AddComponent<Image>();
        bannerBg.sprite = uiSprite;
        bannerBg.type = Image.Type.Sliced;
        bannerBg.color = new Color(0.55f, 0.06f, 0.10f, 0.92f);
        bannerBg.raycastTarget = false;
        Label("SuddenDeathText", banner, "SUDDEN DEATH  ·  NEXT CAPTURE WINS", HudStyle.SizeSmall, HudStyle.Text,
            TextAlignmentOptions.Midline, true, Center, Vector2.zero, new Vector2(410f, 28f));
        banner.gameObject.SetActive(false);
        suddenDeath = banner.gameObject;

        // CTFGameManager toggles this object on/off around each flag event.
        matchMessage = Label("MatchMessage", root, "BLUE FLAG HAS BEEN DROPPED!", HudStyle.SizeBody, HudStyle.Text,
            TextAlignmentOptions.Midline, true, Top, new Vector2(0f, -146f), new Vector2(800f, 24f));
        matchMessage.gameObject.SetActive(false);

        var toastRect = Rect("UnlockToast", root, Top, new Vector2(0f, -172f), new Vector2(600f, 24f));
        var group = toastRect.gameObject.AddComponent<CanvasGroup>();
        group.alpha = 0f;
        group.blocksRaycasts = false;
        group.interactable = false;
        var toastLabel = Label("UnlockToastLabel", toastRect, "DASH LV 1 UNLOCKED", HudStyle.SizeBody,
            HudStyle.Accent, TextAlignmentOptions.Midline, true, Center, Vector2.zero, new Vector2(600f, 24f));

        var feed = toastRect.gameObject.AddComponent<HudToastFeed>();
        var so = new SerializedObject(feed);
        so.FindProperty("group").objectReferenceValue = group;
        so.FindProperty("label").objectReferenceValue = toastLabel;
        so.ApplyModifiedPropertiesWithoutUndo();
        return feed;
    }

    private static void BuildCountdown(RectTransform root, out GameObject countdownRoot,
        out TextMeshProUGUI label, out TextMeshProUGUI number)
    {
        var rect = Rect("Countdown", root, Center, new Vector2(0f, 80f), new Vector2(400f, 120f));
        label = Label("CountdownLabel", rect, "MATCH STARTS IN", HudStyle.SizeBody, HudStyle.TextDim,
            TextAlignmentOptions.Midline, true, Center, new Vector2(0f, 40f), new Vector2(400f, 26f));
        number = Label("CountdownNumber", rect, "3", HudStyle.SizeHuge, HudStyle.Text,
            TextAlignmentOptions.Midline, true, Center, new Vector2(0f, -14f), new Vector2(400f, 84f));
        rect.gameObject.SetActive(false);
        countdownRoot = rect.gameObject;
    }

    /// <summary>
    /// Death-screen countdown. The display lives on an always-active holder and toggles the inner
    /// panel, so hiding the panel never stops the display's own LateUpdate.
    /// </summary>
    private static RespawnCountdownDisplay BuildRespawnCountdown(RectTransform root)
    {
        var holder = Rect("RespawnCountdown", root, Center, new Vector2(0f, 60f), new Vector2(460f, 150f));
        var panel = Panel("RespawnPanel", holder, Center, Vector2.zero, new Vector2(460f, 150f));
        Label("RespawnLabel", panel, "RESPAWNING IN", HudStyle.SizeBody, HudStyle.TextDim,
            TextAlignmentOptions.Midline, true, Top, new Vector2(0f, -12f), new Vector2(440f, 26f));
        var number = Label("RespawnNumber", panel, "8", HudStyle.SizeHuge, HudStyle.Text,
            TextAlignmentOptions.Midline, true, Center, new Vector2(0f, 2f), new Vector2(440f, 80f));
        var breakdown = Label("RespawnBreakdown", panel, "12.0s base - 3.8s life bonus", HudStyle.SizeSmall,
            HudStyle.Accent, TextAlignmentOptions.Midline, false, Bottom, new Vector2(0f, 12f),
            new Vector2(440f, 22f));
        panel.gameObject.SetActive(false);

        var display = holder.gameObject.AddComponent<RespawnCountdownDisplay>();
        var so = new SerializedObject(display);
        so.FindProperty("root").objectReferenceValue = panel.gameObject;
        so.FindProperty("countdownText").objectReferenceValue = number;
        so.FindProperty("breakdownText").objectReferenceValue = breakdown;
        so.ApplyModifiedPropertiesWithoutUndo();
        return display;
    }

    private static HealthSegmentDisplay BuildStatusPanel(RectTransform root, out CoinDisplay coins)
    {
        const int segmentCount = 10;
        const float pad = 8f, segW = 16f, segGap = 2f;
        var panel = Panel("StatusPanel", root, BottomLeft, new Vector2(16f, 16f), new Vector2(290f, 56f));

        var health = Rect("Health", panel, TopLeft, new Vector2(pad, -6f), new Vector2(290f - pad * 2f, 20f));
        Label("HealthLabel", health, "HP", HudStyle.SizeTiny, HudStyle.TextDim, TextAlignmentOptions.MidlineLeft,
            true, Left, Vector2.zero, new Vector2(24f, 20f));
        var segments = new Image[segmentCount];
        for (int i = 0; i < segmentCount; i++)
        {
            var seg = Rect($"Segment{i + 1}", health, Left, new Vector2(24f + i * (segW + segGap), 0f),
                new Vector2(segW, 12f));
            var img = seg.gameObject.AddComponent<Image>();
            img.sprite = uiSprite;
            img.type = Image.Type.Filled;
            img.fillMethod = Image.FillMethod.Horizontal;
            img.fillOrigin = (int)Image.OriginHorizontal.Left;
            img.color = HudStyle.Health;
            img.raycastTarget = false;
            segments[i] = img;
        }
        var healthText = Label("HealthText", health, "100/100", HudStyle.SizeSmall, HudStyle.Text,
            TextAlignmentOptions.MidlineRight, true, Right, Vector2.zero, new Vector2(64f, 20f));

        var healthDisplay = health.gameObject.AddComponent<HealthSegmentDisplay>();
        var hso = new SerializedObject(healthDisplay);
        SetArray(hso.FindProperty("segments"), segments);
        hso.FindProperty("litColor").colorValue = HudStyle.Health;
        hso.FindProperty("emptyColor").colorValue = HudStyle.Track;
        hso.FindProperty("healthText").objectReferenceValue = healthText;
        hso.ApplyModifiedPropertiesWithoutUndo();

        var coinRow = Rect("Coins", panel, TopLeft, new Vector2(pad, -30f), new Vector2(290f - pad * 2f, 20f));
        var count = Label("CoinCount", coinRow, "COINS 0", HudStyle.SizeSmall, HudStyle.Accent,
            TextAlignmentOptions.MidlineLeft, true, Left, Vector2.zero, new Vector2(90f, 20f));
        var value = Label("CoinValue", coinRow, "(0)", HudStyle.SizeTiny, HudStyle.TextDim,
            TextAlignmentOptions.MidlineLeft, false, Left, new Vector2(84f, 0f), new Vector2(60f, 20f));
        Label("CoinHint", coinRow, "DEPOSIT AT BASE", HudStyle.SizeTiny, HudStyle.TextDim,
            TextAlignmentOptions.MidlineRight, false, Right, Vector2.zero, new Vector2(130f, 20f));

        coins = coinRow.gameObject.AddComponent<CoinDisplay>();
        var cso = new SerializedObject(coins);
        cso.FindProperty("coinCountText").objectReferenceValue = count;
        cso.FindProperty("coinValueText").objectReferenceValue = value;
        cso.ApplyModifiedPropertiesWithoutUndo();
        return healthDisplay;
    }

    private static List<BuffIconDisplay> BuildAbilitiesPanel(RectTransform root, HudToastFeed toast,
        out NextUpgradeDisplay nextUpgrade)
    {
        const float cardW = 88f, cardH = 46f, gap = 4f, pad = 8f;
        int cardCount = BuffUpgradePath.Order.Count;
        float width = pad * 2f + cardCount * cardW + (cardCount - 1) * gap;
        var panel = Panel("AbilitiesPanel", root, BottomRight, new Vector2(-16f, 16f), new Vector2(width, 80f));

        var cards = new List<BuffIconDisplay>();
        for (int i = 0; i < cardCount; i++)
        {
            BuffId id = BuffUpgradePath.Order[i];
            cards.Add(BuildAbilityCard(panel, id, new Vector2(pad + i * (cardW + gap), -pad),
                new Vector2(cardW, cardH), toast));
        }

        var next = Label("NextUnlock", panel, "NEXT: JUMP LV 1 · 5 MORE", HudStyle.SizeTiny, HudStyle.Text,
            TextAlignmentOptions.MidlineLeft, true, TopLeft, new Vector2(pad, -cardH - pad - 4f),
            new Vector2(width - pad * 2f, 16f));
        nextUpgrade = next.gameObject.AddComponent<NextUpgradeDisplay>();
        var so = new SerializedObject(nextUpgrade);
        so.FindProperty("nextText").objectReferenceValue = next;
        so.ApplyModifiedPropertiesWithoutUndo();
        return cards;
    }

    private static BuffIconDisplay BuildAbilityCard(RectTransform panel, BuffId id, Vector2 pos, Vector2 size,
        HudToastFeed toast)
    {
        bool hasCooldown = id == BuffId.QuickerDash || id == BuffId.Stealth;
        Color accent = HudStyle.BuffAccent(id);

        var card = Rect("Ability_" + id, panel, TopLeft, pos, size);
        var bg = card.gameObject.AddComponent<Image>();
        bg.sprite = uiSprite;
        bg.type = Image.Type.Sliced;
        bg.color = HudStyle.Card;
        bg.raycastTarget = false;

        // Top strip is the colour cue: dim while locked, the ability's accent once unlocked.
        var strip = Rect("AccentStrip", card, TopLeft, Vector2.zero, new Vector2(size.x, 3f)).gameObject
            .AddComponent<Image>();
        strip.color = HudStyle.Locked;
        strip.raycastTarget = false;

        var name = Label("Name", card, HudStyle.BuffName(id), HudStyle.SizeTiny, HudStyle.Text,
            TextAlignmentOptions.MidlineLeft, true, TopLeft, new Vector2(6f, -5f), new Vector2(size.x - 12f, 14f));
        var tier = Label("Tier", card, "LOCKED", HudStyle.SizeTiny, HudStyle.TextDim,
            TextAlignmentOptions.MidlineLeft, true, TopLeft, new Vector2(6f, -20f), new Vector2(size.x - 12f, 14f));

        // Cooldown is the bar alone: full = ready, empty while stealth is still locked.
        Image cooldownFill = hasCooldown
            ? Bar("CooldownBar", card, new Vector2(6f, -size.y + 8f), new Vector2(size.x - 12f, 3f), accent)
            : null;

        var display = card.gameObject.AddComponent<BuffIconDisplay>();
        var so = new SerializedObject(display);
        so.FindProperty("buffId").intValue = (int)id;
        so.FindProperty("displayName").stringValue = "";
        so.FindProperty("nameText").objectReferenceValue = name;
        so.FindProperty("tierText").objectReferenceValue = tier;
        so.FindProperty("cooldownText").objectReferenceValue = null;
        so.FindProperty("requiresUnlock").boolValue = id == BuffId.Stealth;
        so.FindProperty("icon").objectReferenceValue = strip;
        so.FindProperty("lockedColor").colorValue = HudStyle.Locked;
        so.FindProperty("accentColor").colorValue = accent;
        so.FindProperty("pips").arraySize = 0;
        so.FindProperty("nextUnlockFill").objectReferenceValue = null;
        so.FindProperty("cooldownRadial").objectReferenceValue = cooldownFill;
        so.FindProperty("toastFeed").objectReferenceValue = toast;
        so.ApplyModifiedPropertiesWithoutUndo();
        return display;
    }

    private static GameObject BuildResults(Transform canvas, out TextMeshProUGUI winner,
        out TextMeshProUGUI finalScore, out TextMeshProUGUI returnCountdown, out Button button)
    {
        var panel = Stretch(new GameObject(ResultsName, typeof(RectTransform)), canvas);
        // No backdrop: MatchPhaseHud draws this above the auto-shown scoreboard, whose own backdrop
        // already dims the HUD. A dim layer here would dim the scoreboard as well.

        // Top card; the scoreboard (auto-shown in PostMatch) fills the space below it.
        var card = Panel("ResultsContent", panel, Top, new Vector2(0f, -20f), new Vector2(520f, 160f));
        card.GetComponent<Image>().color = HudStyle.Card;

        winner = Label("WinnerText", card, "BLUE WINS!", HudStyle.SizeTitle, HudStyle.Accent,
            TextAlignmentOptions.Midline, true, Top, new Vector2(0f, -8f), new Vector2(500f, 48f));
        finalScore = Label("FinalScoreText", card, "BLUE  0   —   0  RED", HudStyle.SizeBody + 4, HudStyle.Text,
            TextAlignmentOptions.Midline, true, Top, new Vector2(0f, -56f), new Vector2(500f, 30f));
        returnCountdown = Label("ReturnCountdownText", card, "Returning to lobby in 20…", HudStyle.SizeSmall,
            HudStyle.TextDim, TextAlignmentOptions.Midline, false, Top, new Vector2(0f, -88f),
            new Vector2(500f, 20f));

        var buttonRect = Rect("ReturnToLobbyButton", card, Top, new Vector2(0f, -116f), new Vector2(200f, 34f));
        var buttonImage = buttonRect.gameObject.AddComponent<Image>();
        buttonImage.sprite = uiSprite;
        buttonImage.type = Image.Type.Sliced;
        buttonImage.color = new Color(0.20f, 0.45f, 0.85f, 1f);
        button = buttonRect.gameObject.AddComponent<Button>();
        button.targetGraphic = buttonImage;
        Label("ReturnToLobbyButtonLabel", buttonRect, "RETURN TO LOBBY", HudStyle.SizeSmall, HudStyle.Text,
            TextAlignmentOptions.Midline, true, Center, Vector2.zero, new Vector2(200f, 34f));
        // Hidden in the editor so it doesn't cover the HUD; MatchPhaseHud shows it in PostMatch.
        panel.gameObject.SetActive(false);
        return panel.gameObject;
    }

    // ---------------------------------------------------------------- primitives

    private static readonly Vector2 Center = new Vector2(0.5f, 0.5f);
    private static readonly Vector2 Top = new Vector2(0.5f, 1f);
    private static readonly Vector2 Bottom = new Vector2(0.5f, 0f);
    private static readonly Vector2 Left = new Vector2(0f, 0.5f);
    private static readonly Vector2 Right = new Vector2(1f, 0.5f);
    private static readonly Vector2 TopLeft = new Vector2(0f, 1f);
    private static readonly Vector2 BottomLeft = new Vector2(0f, 0f);
    private static readonly Vector2 BottomRight = new Vector2(1f, 0f);

    /// <summary>Anchor and pivot share one point, so pos is the offset of that edge/corner.</summary>
    private static RectTransform Rect(string name, Transform parent, Vector2 anchor, Vector2 pos, Vector2 size)
    {
        var go = new GameObject(name, typeof(RectTransform));
        go.layer = LayerMask.NameToLayer("UI");
        var rt = (RectTransform)go.transform;
        rt.SetParent(parent, false);
        rt.anchorMin = rt.anchorMax = anchor;
        rt.pivot = anchor;
        rt.sizeDelta = size;
        rt.anchoredPosition = pos;
        return rt;
    }

    private static RectTransform Stretch(GameObject go, Transform parent)
    {
        go.layer = LayerMask.NameToLayer("UI");
        var rt = (RectTransform)go.transform;
        rt.SetParent(parent, false);
        rt.anchorMin = Vector2.zero;
        rt.anchorMax = Vector2.one;
        rt.offsetMin = Vector2.zero;
        rt.offsetMax = Vector2.zero;
        return rt;
    }

    private static RectTransform Panel(string name, Transform parent, Vector2 anchor, Vector2 pos, Vector2 size)
    {
        var rt = Rect(name, parent, anchor, pos, size);
        var img = rt.gameObject.AddComponent<Image>();
        img.sprite = uiSprite;
        img.type = Image.Type.Sliced;
        img.color = HudStyle.Panel;
        img.raycastTarget = false;
        return rt;
    }

    private static TextMeshProUGUI Label(string name, Transform parent, string sample, int fontSize, Color color,
        TextAlignmentOptions align, bool bold, Vector2 anchor, Vector2 pos, Vector2 size)
    {
        var rt = Rect(name, parent, anchor, pos, size);
        var t = rt.gameObject.AddComponent<TextMeshProUGUI>();
        t.text = sample;
        t.fontSize = fontSize;
        t.color = color;
        t.alignment = align;
        t.fontStyle = bold ? FontStyles.Bold : FontStyles.Normal;
        t.textWrappingMode = TextWrappingModes.NoWrap;
        t.overflowMode = TextOverflowModes.Overflow;
        t.raycastTarget = false;
        return t;
    }

    /// <summary>Track + left-to-right filled bar; returns the fill Image.</summary>
    private static Image Bar(string name, Transform parent, Vector2 topLeftPos, Vector2 size, Color color)
    {
        var track = Rect(name, parent, TopLeft, topLeftPos, size);
        var trackImg = track.gameObject.AddComponent<Image>();
        trackImg.color = HudStyle.Track;
        trackImg.raycastTarget = false;

        var fill = Stretch(new GameObject(name + "Fill", typeof(RectTransform)), track);
        var img = fill.gameObject.AddComponent<Image>();
        // Image.Type.Filled is ignored without a sprite, so the bar would always draw full.
        img.sprite = uiSprite;
        img.type = Image.Type.Filled;
        img.fillMethod = Image.FillMethod.Horizontal;
        img.fillOrigin = (int)Image.OriginHorizontal.Left;
        img.fillAmount = 1f;
        img.color = color;
        img.raycastTarget = false;
        return img;
    }

    private static void SetArray<T>(SerializedProperty prop, IList<T> items) where T : Object
    {
        prop.arraySize = items.Count;
        for (int i = 0; i < items.Count; i++)
            prop.GetArrayElementAtIndex(i).objectReferenceValue = items[i];
    }
}
