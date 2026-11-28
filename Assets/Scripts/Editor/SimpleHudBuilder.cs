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
/// BuffIconDisplay x4, FlagStatusDisplay, NextUpgradeDisplay, HudToastFeed, and
/// CTFGameManager.notificationText). Finishes by rebuilding the Tab scoreboard.
///
/// Layout (1920x1080 reference):
///   top    : [BLUE n | clock | n RED], objective caption, flag status, Vanguard line,
///            Sudden Death banner, match message, unlock toast
///   centre : countdown; carrier objective hint above the bottom panels
///   bottom : left = health + coins, right = abilities + next unlock
///
/// Re-runnable and undo-friendly. All colours and sizes come from HudStyle. Flag edge arrows and
/// the scoreboard component are kept, not rebuilt from scratch.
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
        Undo.RegisterCreatedObjectUndo(root.gameObject, UndoLabel);

        var results = BuildResults(canvas.transform, out TextMeshProUGUI winner, out TextMeshProUGUI finalScore,
            out TextMeshProUGUI returnCountdown, out Button returnButton);
        Undo.RegisterCreatedObjectUndo(results, UndoLabel);

        // PlayerHud binds each display to the local player once it exists.
        var displays = new List<MonoBehaviour> { scores, status, coins, flags, nextUpgrade };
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
        var bar = Panel("TopBar", root, Top, new Vector2(0f, -12f), new Vector2(640f, 64f));

        var team1 = Label("Team1Score", bar, "BLUE  0", HudStyle.SizeLarge, HudStyle.Team1,
            TextAlignmentOptions.MidlineRight, true, Center, new Vector2(-195f, 0f), new Vector2(220f, 60f));
        timer = Label("MatchTimer", bar, "10:00", HudStyle.SizeLarge, HudStyle.Text,
            TextAlignmentOptions.Midline, true, Center, Vector2.zero, new Vector2(150f, 60f));
        var team2 = Label("Team2Score", bar, "0  RED", HudStyle.SizeLarge, HudStyle.Team2,
            TextAlignmentOptions.MidlineLeft, true, Center, new Vector2(195f, 0f), new Vector2(220f, 60f));

        // The score is coins deposited, but a capture decides the match: say both, always.
        Label("ObjectiveCaption", root, "TEAM COINS  ·  FIRST FLAG CAPTURE WINS", HudStyle.SizeTiny,
            HudStyle.TextDim, TextAlignmentOptions.Midline, true, Top, new Vector2(0f, -80f), new Vector2(700f, 24f));

        var vanguard = Label("VanguardLine", root, "TEAM VANGUARD LOCKED  ·  NORMAL DAMAGE HERE",
            HudStyle.SizeSmall, HudStyle.TextDim, TextAlignmentOptions.Midline, false, Top,
            new Vector2(0f, -146f), new Vector2(900f, 28f));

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
        var row = Rect("FlagStatus", root, Top, new Vector2(0f, -108f), new Vector2(1000f, 34f));
        var own = Label("YourFlag", row, "YOUR FLAG: SAFE", HudStyle.SizeBody, HudStyle.Text,
            TextAlignmentOptions.MidlineRight, true, Center, new Vector2(-270f, 0f), new Vector2(480f, 34f));
        var enemy = Label("EnemyFlag", row, "ENEMY FLAG: AT ENEMY BASE", HudStyle.SizeBody, HudStyle.Text,
            TextAlignmentOptions.MidlineLeft, true, Center, new Vector2(270f, 0f), new Vector2(480f, 34f));
        Label("Divider", row, "|", HudStyle.SizeBody, HudStyle.TextDim, TextAlignmentOptions.Midline, false,
            Center, Vector2.zero, new Vector2(20f, 34f));

        // Carrier hint sits low-centre, near the player's eyeline but clear of the bottom panels.
        var hint = Panel("CarrierObjective", root, Bottom, new Vector2(0f, 220f), new Vector2(760f, 52f));
        var hintText = Label("CarrierObjectiveText", hint, "TAKE THE FLAG TO YOUR BASE TO WIN",
            HudStyle.SizeBody, HudStyle.Accent, TextAlignmentOptions.Midline, true, Center, Vector2.zero,
            new Vector2(740f, 52f));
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
        var banner = Rect("SuddenDeathBanner", root, Top, new Vector2(0f, -184f), new Vector2(980f, 52f));
        var bannerBg = banner.gameObject.AddComponent<Image>();
        bannerBg.sprite = uiSprite;
        bannerBg.type = Image.Type.Sliced;
        bannerBg.color = new Color(0.55f, 0.06f, 0.10f, 0.92f);
        bannerBg.raycastTarget = false;
        Label("SuddenDeathText", banner, "SUDDEN DEATH  ·  NEXT CAPTURE WINS  ·  ALL ABILITIES MAXED",
            HudStyle.SizeBody, HudStyle.Text, TextAlignmentOptions.Midline, true, Center, Vector2.zero,
            new Vector2(960f, 52f));
        banner.gameObject.SetActive(false);
        suddenDeath = banner.gameObject;

        // CTFGameManager toggles this object on/off around each flag event.
        matchMessage = Label("MatchMessage", root, "BLUE FLAG HAS BEEN DROPPED!", 32, HudStyle.Text,
            TextAlignmentOptions.Midline, true, Top, new Vector2(0f, -250f), new Vector2(1200f, 44f));
        matchMessage.gameObject.SetActive(false);

        var toastRect = Rect("UnlockToast", root, Top, new Vector2(0f, -300f), new Vector2(900f, 44f));
        var group = toastRect.gameObject.AddComponent<CanvasGroup>();
        group.alpha = 0f;
        group.blocksRaycasts = false;
        group.interactable = false;
        var toastLabel = Label("UnlockToastLabel", toastRect, "QUICKER DASH LV 1 UNLOCKED", 30, HudStyle.Accent,
            TextAlignmentOptions.Midline, true, Center, Vector2.zero, new Vector2(900f, 44f));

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
        var rect = Rect("Countdown", root, Center, new Vector2(0f, 80f), new Vector2(700f, 220f));
        label = Label("CountdownLabel", rect, "MATCH STARTS IN", HudStyle.SizeLarge, HudStyle.TextDim,
            TextAlignmentOptions.Midline, true, Center, new Vector2(0f, 70f), new Vector2(700f, 50f));
        number = Label("CountdownNumber", rect, "3", HudStyle.SizeHuge + 24, HudStyle.Text,
            TextAlignmentOptions.Midline, true, Center, new Vector2(0f, -30f), new Vector2(700f, 140f));
        rect.gameObject.SetActive(false);
        countdownRoot = rect.gameObject;
    }

    private static HealthSegmentDisplay BuildStatusPanel(RectTransform root, out CoinDisplay coins)
    {
        const int segmentCount = 10;
        var panel = Panel("StatusPanel", root, BottomLeft, new Vector2(24f, 24f), new Vector2(460f, 176f));

        Label("HealthLabel", panel, "HEALTH", HudStyle.SizeTiny, HudStyle.TextDim, TextAlignmentOptions.MidlineLeft,
            true, TopLeft, new Vector2(16f, -10f), new Vector2(200f, 22f));

        var health = Rect("Health", panel, TopLeft, new Vector2(16f, -36f), new Vector2(428f, 28f));
        var segments = new Image[segmentCount];
        const float segW = 30f, segGap = 3f;
        for (int i = 0; i < segmentCount; i++)
        {
            var seg = Rect($"Segment{i + 1}", health, Left, new Vector2(i * (segW + segGap), 0f),
                new Vector2(segW, 24f));
            var img = seg.gameObject.AddComponent<Image>();
            img.sprite = uiSprite;
            img.type = Image.Type.Filled;
            img.fillMethod = Image.FillMethod.Horizontal;
            img.fillOrigin = (int)Image.OriginHorizontal.Left;
            img.color = HudStyle.Health;
            img.raycastTarget = false;
            segments[i] = img;
        }
        var healthText = Label("HealthText", health, "100 / 100", HudStyle.SizeSmall, HudStyle.Text,
            TextAlignmentOptions.MidlineRight, true, Right, Vector2.zero, new Vector2(90f, 28f));

        var healthDisplay = health.gameObject.AddComponent<HealthSegmentDisplay>();
        var hso = new SerializedObject(healthDisplay);
        SetArray(hso.FindProperty("segments"), segments);
        hso.FindProperty("litColor").colorValue = HudStyle.Health;
        hso.FindProperty("emptyColor").colorValue = HudStyle.Track;
        hso.FindProperty("healthText").objectReferenceValue = healthText;
        hso.ApplyModifiedPropertiesWithoutUndo();

        var coinRow = Rect("Coins", panel, TopLeft, new Vector2(16f, -86f), new Vector2(428f, 36f));
        var count = Label("CoinCount", coinRow, "COINS  0", HudStyle.SizeBody, HudStyle.Accent,
            TextAlignmentOptions.MidlineLeft, true, Left, Vector2.zero, new Vector2(180f, 36f));
        var value = Label("CoinValue", coinRow, "WORTH 0", HudStyle.SizeSmall, HudStyle.Text,
            TextAlignmentOptions.MidlineLeft, false, Left, new Vector2(190f, 0f), new Vector2(200f, 36f));
        Label("CoinHint", panel, "Deposit coins at your base to score and unlock abilities", HudStyle.SizeTiny,
            HudStyle.TextDim, TextAlignmentOptions.MidlineLeft, false, TopLeft, new Vector2(16f, -136f),
            new Vector2(428f, 24f));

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
        const float cardW = 160f, cardH = 92f, gap = 8f, pad = 16f;
        int cardCount = BuffUpgradePath.Order.Count;
        float width = pad * 2f + cardCount * cardW + (cardCount - 1) * gap;
        var panel = Panel("AbilitiesPanel", root, BottomRight, new Vector2(-24f, 24f), new Vector2(width, 176f));

        Label("AbilitiesLabel", panel, "ABILITIES", HudStyle.SizeTiny, HudStyle.TextDim,
            TextAlignmentOptions.MidlineLeft, true, TopLeft, new Vector2(pad, -10f), new Vector2(200f, 22f));

        var cards = new List<BuffIconDisplay>();
        for (int i = 0; i < cardCount; i++)
        {
            BuffId id = BuffUpgradePath.Order[i];
            cards.Add(BuildAbilityCard(panel, id, new Vector2(pad + i * (cardW + gap), -36f),
                new Vector2(cardW, cardH), toast));
        }

        var next = Label("NextUnlock", panel, "NEXT UNLOCK: EXTRA JUMP LV 1  ·  DEPOSIT 5 MORE",
            HudStyle.SizeSmall, HudStyle.Text, TextAlignmentOptions.MidlineLeft, true, TopLeft,
            new Vector2(pad, -136f), new Vector2(width - pad * 2f, 28f));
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
        var strip = Rect("AccentStrip", card, TopLeft, Vector2.zero, new Vector2(size.x, 4f)).gameObject
            .AddComponent<Image>();
        strip.color = HudStyle.Locked;
        strip.raycastTarget = false;

        var name = Label("Name", card, HudStyle.BuffName(id), HudStyle.SizeTiny, HudStyle.Text,
            TextAlignmentOptions.MidlineLeft, true, TopLeft, new Vector2(8f, -8f), new Vector2(size.x - 16f, 20f));
        var tier = Label("Tier", card, "LOCKED", HudStyle.SizeSmall, HudStyle.TextDim,
            TextAlignmentOptions.MidlineLeft, true, TopLeft, new Vector2(8f, -30f), new Vector2(size.x - 16f, 24f));

        TextMeshProUGUI cooldownText = null;
        Image cooldownFill = null;
        if (hasCooldown)
        {
            cooldownText = Label("Cooldown", card, "READY", 14, HudStyle.Good, TextAlignmentOptions.MidlineLeft,
                true, TopLeft, new Vector2(8f, -56f), new Vector2(size.x - 16f, 18f));
            cooldownFill = Bar("CooldownBar", card, new Vector2(8f, -78f), new Vector2(size.x - 16f, 6f), accent);
        }

        var display = card.gameObject.AddComponent<BuffIconDisplay>();
        var so = new SerializedObject(display);
        so.FindProperty("buffId").intValue = (int)id;
        so.FindProperty("displayName").stringValue = "";
        so.FindProperty("nameText").objectReferenceValue = name;
        so.FindProperty("tierText").objectReferenceValue = tier;
        so.FindProperty("cooldownText").objectReferenceValue = cooldownText;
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
        var card = Panel("ResultsContent", panel, Top, new Vector2(0f, -30f), new Vector2(900f, 250f));
        card.GetComponent<Image>().color = HudStyle.Card;

        winner = Label("WinnerText", card, "BLUE WINS!", HudStyle.SizeTitle + 8, HudStyle.Accent,
            TextAlignmentOptions.Midline, true, Top, new Vector2(0f, -12f), new Vector2(860f, 76f));
        finalScore = Label("FinalScoreText", card, "BLUE  0   —   0  RED", HudStyle.SizeLarge - 4, HudStyle.Text,
            TextAlignmentOptions.Midline, true, Top, new Vector2(0f, -88f), new Vector2(860f, 48f));
        returnCountdown = Label("ReturnCountdownText", card, "Returning to lobby in 20…", HudStyle.SizeSmall,
            HudStyle.TextDim, TextAlignmentOptions.Midline, false, Top, new Vector2(0f, -138f),
            new Vector2(860f, 30f));

        var buttonRect = Rect("ReturnToLobbyButton", card, Top, new Vector2(0f, -178f), new Vector2(300f, 54f));
        var buttonImage = buttonRect.gameObject.AddComponent<Image>();
        buttonImage.sprite = uiSprite;
        buttonImage.type = Image.Type.Sliced;
        buttonImage.color = new Color(0.20f, 0.45f, 0.85f, 1f);
        button = buttonRect.gameObject.AddComponent<Button>();
        button.targetGraphic = buttonImage;
        Label("ReturnToLobbyButtonLabel", buttonRect, "RETURN TO LOBBY", HudStyle.SizeSmall + 2, HudStyle.Text,
            TextAlignmentOptions.Midline, true, Center, Vector2.zero, new Vector2(300f, 54f));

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
