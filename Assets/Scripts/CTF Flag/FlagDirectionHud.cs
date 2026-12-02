using UnityEngine;

/// <summary>Local screen-edge indicators for carried and dropped flags. No network state is written.</summary>
[RequireComponent(typeof(Canvas))]
public class FlagDirectionHud : MonoBehaviour
{
    [System.Serializable]
    public class FlagArrow
    {
        public RectTransform arrow;
        public FlagArrowGraphic graphic;
        [System.NonSerialized] public bool reportedConfigurationError;
    }

    [SerializeField] private FlagArrow team1Arrow = new FlagArrow();
    [SerializeField] private FlagArrow team2Arrow = new FlagArrow();
    [SerializeField] private Camera viewCamera;
    [SerializeField, Min(0f)] private float edgeMargin = HudStyle.FlagArrowEdgeMargin;

    private RectTransform canvasRect;
    private Canvas hudCanvas;
    private bool reportedMissingArrow;

    private void Awake()
    {
        HideArrows();
        if (DedicatedServerPresentation.IsHeadless)
        {
            enabled = false;
            return;
        }

        canvasRect = transform as RectTransform;
        hudCanvas = GetComponent<Canvas>();
    }

    private void OnDisable() => HideArrows();

    private void LateUpdate()
    {
        Camera camera = viewCamera != null ? viewCamera : Camera.main;
        CTFGameManager manager = CTFGameManager.Instance;
        if (camera == null || !camera.isActiveAndEnabled || canvasRect == null ||
            hudCanvas == null || manager == null || TeamManager.Instance == null)
        {
            HideArrows();
            return;
        }

        Camera uiCamera = hudCanvas.renderMode == RenderMode.ScreenSpaceOverlay ? null : hudCanvas.worldCamera;
        Rect screenBounds = camera.pixelRect;
        Rect safeArea = Screen.safeArea;
        Rect safeScreenBounds = Rect.MinMaxRect(
            Mathf.Max(screenBounds.xMin, safeArea.xMin), Mathf.Max(screenBounds.yMin, safeArea.yMin),
            Mathf.Min(screenBounds.xMax, safeArea.xMax), Mathf.Min(screenBounds.yMax, safeArea.yMax));
        if (safeScreenBounds.width <= 0f || safeScreenBounds.height <= 0f ||
            !TryCanvasRect(screenBounds, uiCamera, out Rect viewport) ||
            !TryCanvasRect(safeScreenBounds, uiCamera, out Rect safeBounds))
        {
            HideArrows();
            return;
        }

        SetActive(team1Arrow, UpdateArrow(team1Arrow, manager.Team1Flag, camera, uiCamera, viewport, safeBounds));
        SetActive(team2Arrow, UpdateArrow(team2Arrow, manager.Team2Flag, camera, uiCamera, viewport, safeBounds));
    }

    private bool TryCanvasRect(Rect screen, Camera uiCamera, out Rect rect)
    {
        rect = default;
        if (!RectTransformUtility.ScreenPointToLocalPointInRectangle(canvasRect, screen.min, uiCamera,
                out Vector2 min) ||
            !RectTransformUtility.ScreenPointToLocalPointInRectangle(canvasRect, screen.max, uiCamera,
                out Vector2 max))
            return false;

        rect = Rect.MinMaxRect(
            Mathf.Max(min.x, canvasRect.rect.xMin), Mathf.Max(min.y, canvasRect.rect.yMin),
            Mathf.Min(max.x, canvasRect.rect.xMax), Mathf.Min(max.y, canvasRect.rect.yMax));
        return rect.width > 0f && rect.height > 0f;
    }

    private bool UpdateArrow(FlagArrow indicator, Flag flag, Camera camera, Camera uiCamera,
        Rect viewport, Rect safeBounds)
    {
        if (indicator == null || indicator.arrow == null || indicator.graphic == null)
        {
            ReportConfigurationError(indicator, "Arrow RectTransform and FlagArrowGraphic must be wired.");
            return false;
        }
        if (flag == null || flag.Object == null || !flag.Object.IsValid)
            return false;

        Flag.FlagState state = flag.State;
        if (!TryGetTarget(state, flag.Carrier, flag.transform.position, out Vector3 worldTarget))
            return false;
        Vector3 screenTarget = camera.WorldToScreenPoint(worldTarget);
        if (!RectTransformUtility.ScreenPointToLocalPointInRectangle(canvasRect, screenTarget, uiCamera,
                out Vector2 target) ||
            !TryCalculateLayout(viewport, safeBounds, target, screenTarget.z <= 0f,
                indicator.arrow.rect.size, edgeMargin, out Vector2 position, out float angle))
            return false;

        if (!TryApplyColor(indicator, flag.OwningTeamEnum))
            return false;
        indicator.arrow.localPosition = new Vector3(position.x, position.y, 0f);
        indicator.arrow.localRotation = Quaternion.Euler(0f, 0f, angle);
        return true;
    }

    private static bool TryGetTarget(Flag.FlagState state, GameObject carrier, Vector3 flagPosition,
        out Vector3 target)
    {
        target = flagPosition;
        if (state == Flag.FlagState.Dropped) return true;
        if (state != Flag.FlagState.Carried || carrier == null) return false;
        // A carried flag includes a decorative height offset; aim at the player itself.
        target = carrier.transform.position;
        return true;
    }

    private bool TryApplyColor(FlagArrow indicator, Team owningTeam)
    {
        TeamData data = TeamManager.Instance != null ? TeamManager.Instance.GetTeamData(owningTeam) : null;
        if (data == null)
        {
            ReportConfigurationError(indicator, "Missing TeamData for flag owner " + owningTeam + ".");
            return false;
        }
        indicator.graphic.color = data.teamColor;
        indicator.reportedConfigurationError = false;
        return true;
    }

    private void ReportConfigurationError(FlagArrow indicator, string message)
    {
        if (indicator != null && indicator.reportedConfigurationError) return;
        if (indicator == null && reportedMissingArrow) return;
        Debug.LogError("[FlagDirectionHud] " + message, this);
        if (indicator != null) indicator.reportedConfigurationError = true;
        else reportedMissingArrow = true;
    }

    private static bool TryCalculateLayout(Rect viewport, Rect safeBounds, Vector2 target, bool behind,
        Vector2 graphicSize, float margin, out Vector2 position, out float angle)
    {
        position = default;
        angle = 0f;
        if (!behind && target.x >= viewport.xMin && target.x <= viewport.xMax &&
            target.y >= viewport.yMin && target.y <= viewport.yMax)
            return false;

        if (behind) target = 2f * viewport.center - target;
        Vector2 direction = target - safeBounds.center;
        if (direction.sqrMagnitude < 0.000001f) direction = Vector2.up;
        direction.Normalize();
        angle = Mathf.Atan2(direction.y, direction.x) * Mathf.Rad2Deg;

        // Reserve the rotated graphic's full extents, not just its unrotated width/height.
        Vector2 extents = new Vector2(
            Mathf.Abs(direction.x) * graphicSize.x + Mathf.Abs(direction.y) * graphicSize.y,
            Mathf.Abs(direction.y) * graphicSize.x + Mathf.Abs(direction.x) * graphicSize.y) * 0.5f;
        Vector2 half = safeBounds.size * 0.5f - extents - Vector2.one * Mathf.Max(0f, margin);
        if (half.x <= 0f || half.y <= 0f) return false;
        float distance = Mathf.Min(
            half.x / Mathf.Max(Mathf.Abs(direction.x), 0.000001f),
            half.y / Mathf.Max(Mathf.Abs(direction.y), 0.000001f));
        position = safeBounds.center + direction * distance;
        return true;
    }

    private void HideArrows()
    {
        SetActive(team1Arrow, false);
        SetActive(team2Arrow, false);
    }

    private static void SetActive(FlagArrow indicator, bool active)
    {
        if (indicator != null && indicator.arrow != null && indicator.arrow.gameObject.activeSelf != active)
            indicator.arrow.gameObject.SetActive(active);
    }
}
