using UnityEngine;

/// <summary>Local-only world-space presentation for the predicted ranged charge.</summary>
[RequireComponent(typeof(PlayerCombat))]
public class RangedChargeBar : MonoBehaviour
{
    [SerializeField] private float height = 1.65f;
    [SerializeField] private float width = 1.2f;
    [SerializeField] private float thickness = 0.1f;
    [SerializeField] private Color backgroundColor = new Color(0f, 0f, 0f, 0.8f);
    [SerializeField] private Color fillColor = new Color(1f, 0.85f, 0.2f, 1f);

    private PlayerCombat combat;
    private GameObject bar;
    private LineRenderer fill;
    private Material material;

    private void Awake() => combat = GetComponent<PlayerCombat>();

    private void LateUpdate()
    {
        if (!combat.TryGetRangedChargeProgress(out float progress))
        {
            if (bar != null) bar.SetActive(false);
            return;
        }

        if (bar == null) CreateBar();
        if (bar == null) return;

        bar.SetActive(true);
        // The player flips its root scale when facing left; keep the fill left-to-right.
        bar.transform.localScale = new Vector3(transform.lossyScale.x < 0f ? -1f : 1f, 1f, 1f);
        fill.SetPosition(1, new Vector3(-width * 0.5f + width * progress, 0f, 0f));
    }

    private void CreateBar()
    {
        Shader shader = Shader.Find("Sprites/Default");
        if (shader == null)
        {
            Debug.LogError("RangedChargeBar: Sprites/Default shader is unavailable.", this);
            enabled = false;
            return;
        }

        material = new Material(shader);
        bar = new GameObject("RangedChargeBar");
        bar.transform.SetParent(transform, false);
        bar.transform.localPosition = Vector3.up * height;

        LineRenderer background = CreateLine("Background", backgroundColor, thickness * 1.5f, 100);
        background.SetPosition(0, new Vector3(-width * 0.5f, 0f, 0f));
        background.SetPosition(1, new Vector3(width * 0.5f, 0f, 0f));
        fill = CreateLine("Fill", fillColor, thickness, 101);
        fill.SetPosition(0, new Vector3(-width * 0.5f, 0f, 0f));
    }

    private LineRenderer CreateLine(string lineName, Color color, float lineWidth, int sortingOrder)
    {
        var lineObject = new GameObject(lineName);
        lineObject.transform.SetParent(bar.transform, false);
        var line = lineObject.AddComponent<LineRenderer>();
        line.useWorldSpace = false;
        line.positionCount = 2;
        line.sharedMaterial = material;
        line.startWidth = lineWidth;
        line.endWidth = lineWidth;
        line.startColor = color;
        line.endColor = color;
        line.sortingOrder = sortingOrder;
        return line;
    }

    private void OnDisable()
    {
        if (bar != null) bar.SetActive(false);
    }

    private void OnDestroy()
    {
        if (material != null) Destroy(material);
    }
}
