using System.Collections.Generic;
using Game.FogOfWar.Core;
using Game.FogOfWar.Vision;
using UnityEngine;
using UnityEngine.SceneManagement;

/// <summary>
/// Client-side, line-of-sight fog of war for the local player. Each frame it casts a ring of rays
/// (plus rays at every nearby occluder corner) from the local player's body against the occluder
/// layers, draws a drifting mist over everything outside the resulting visibility polygon, and
/// hides FogOfWarTargets the local player cannot see. The mist is lighter than the near-black sky
/// so fogged space reads as hazy while visible space stays crisp. Presentation only: replication,
/// AoI and gameplay are untouched, and the component disables itself on headless servers.
///
/// Place ONE in the Gameplay scene (Tools > Fog of War > Install Into Gameplay does this).
/// </summary>
[DefaultExecutionOrder(1000)] // After PlayerCamera.LateUpdate so the far ring covers this frame's view.
public class FogOfWarSystem : MonoBehaviour
{
    private const float CornerRayOffset = 0.0005f;
    private const float MinRaySeparation = 0.00005f;
    private const float FarMargin = 4f;
    private const int MistTextureSize = 128;
    private const int MistBaseCells = 4;
    private const int MistOctaves = 4;
    private const int MistSeed = 1337;

    [Header("Vision")]
    [Tooltip("Layers that block sight (walls and floors). Gameplay uses Ground.")]
    [SerializeField] private LayerMask occluderMask;

    [Tooltip("How far the local player can see when nothing blocks the view (world units). Keep " +
             "below PlayerController.areaOfInterestRadius (25) so revealed targets are replicated.")]
    [SerializeField, Min(1f)] private float visionRadius = 20f;

    [Tooltip("Evenly spaced rays per frame, in addition to the rays aimed at occluder corners.")]
    [SerializeField, Range(32, 1024)] private int uniformRayCount = 240;

    [Tooltip("How far past a wall's surface the view stays clear, so the facing side of a wall or " +
             "floor is lit instead of being cut off exactly at its edge.")]
    [SerializeField, Min(0f)] private float wallPenetration = 0.35f;

    [Header("Fog look")]
    [Tooltip("Unlit sprite material used to draw the fog mesh (vertex colors x mist texture).")]
    [SerializeField] private Material fogMaterial;

    [Tooltip("Mist color. Keep it lighter than the near-black sky so fogged space reads as hazy; " +
             "alpha is how strongly it covers terrain behind it.")]
    [SerializeField] private Color fogColor = new Color(0.24f, 0.28f, 0.39f, 0.75f);

    [Tooltip("0 = flat fog. Higher values make the mist patchier (density varies by this fraction).")]
    [SerializeField, Range(0f, 1f)] private float mistStrength = 0.55f;

    [Tooltip("World units per repeat of the mist pattern.")]
    [SerializeField, Min(1f)] private float mistTileSize = 16f;

    [Tooltip("How fast the mist pattern drifts (world units per second).")]
    [SerializeField] private Vector2 mistDrift = new Vector2(0.35f, 0.1f);

    [Tooltip("Softness of the fog edge just behind walls (world units).")]
    [SerializeField, Min(0.01f)] private float edgeFeather = 0.6f;

    [Tooltip("Softness of the fog edge at the vision radius (world units).")]
    [SerializeField, Min(0.01f)] private float rangeFeather = 3f;

    [SerializeField] private string sortingLayerName = "Default";

    [Tooltip("Above every world sprite (they use orders up to ~100), below the screen-space HUD.")]
    [SerializeField] private int sortingOrder = 500;

    [Header("Hidden entities")]
    [Tooltip("How long a target stays visible after leaving line of sight, to avoid edge flicker.")]
    [SerializeField, Min(0f)] private float revealLingerSeconds = 0.15f;

    private readonly List<float> cornerAngles = new List<float>(256);
    private readonly List<float> rayAngles = new List<float>(1024);
    private LineOfSightCaster caster;
    private FogMeshBuilder meshBuilder;
    private GameObject meshObject;
    private MeshRenderer meshRenderer;
    private Material mistMaterial;
    private Texture2D mistTexture;
    private Camera viewCamera;

    public float VisionRadius => visionRadius;

    private void Awake()
    {
        if (DedicatedServerPresentation.IsHeadless)
        {
            enabled = false;
            return;
        }
        if (fogMaterial == null || occluderMask.value == 0)
        {
            Debug.LogError("FogOfWarSystem needs a fog material and at least one occluder layer. " +
                           "Run Tools > Fog of War > Install Into Gameplay.", this);
            enabled = false;
            return;
        }

        caster = new LineOfSightCaster(occluderMask);
        meshBuilder = new FogMeshBuilder();
        mistTexture = FogNoiseTexture.Create(MistTextureSize, MistBaseCells, MistOctaves, MistSeed, mistStrength);
        mistMaterial = new Material(fogMaterial) { name = "FogOfWar (runtime)", mainTexture = mistTexture };

        // A separate root object keeps the mesh in world space regardless of this transform.
        meshObject = new GameObject("FogOfWar Mesh");
        SceneManager.MoveGameObjectToScene(meshObject, gameObject.scene);
        meshObject.AddComponent<MeshFilter>().sharedMesh = meshBuilder.Mesh;
        meshRenderer = meshObject.AddComponent<MeshRenderer>();
        meshRenderer.sharedMaterial = mistMaterial;
        meshRenderer.sortingLayerName = sortingLayerName;
        meshRenderer.sortingOrder = sortingOrder;
        meshRenderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        meshRenderer.receiveShadows = false;
        meshRenderer.enabled = false;
    }

    private void OnDisable()
    {
        if (meshRenderer != null) meshRenderer.enabled = false;
        FogOfWarTarget.RevealAll();
    }

    private void OnDestroy()
    {
        if (meshObject != null) Destroy(meshObject);
        if (mistMaterial != null) Destroy(mistMaterial);
        if (mistTexture != null) Destroy(mistTexture);
        meshBuilder?.Dispose();
    }

    private void LateUpdate()
    {
        if (caster == null) return;

        FogOfWarTarget viewer = FindLocalViewer();
        if (viewer == null)
        {
            // No local player yet (joining) or spectating: show the map without fog.
            meshRenderer.enabled = false;
            FogOfWarTarget.RevealAll();
            return;
        }

        Vector2 origin = ResolveOrigin(viewer);
        UpdateFogMesh(origin);
        UpdateTargets(origin, viewer);
    }

    private static FogOfWarTarget FindLocalViewer()
    {
        IReadOnlyList<FogOfWarTarget> targets = FogOfWarTarget.Active;
        for (int i = 0; i < targets.Count; i++)
        {
            FogOfWarTarget target = targets[i];
            if (target.Kind == FogTargetKind.Player && target.IsLocallyControlled) return target;
        }
        return null;
    }

    /// <summary>
    /// The viewer's eyes. While dead the camera is already gliding to the respawn point, so sight
    /// follows the camera rather than the corpse.
    /// </summary>
    private Vector2 ResolveOrigin(FogOfWarTarget viewer)
    {
        if (viewer.IsDead && ResolveCamera() != null) return viewCamera.transform.position;
        return viewer.Center;
    }

    private Camera ResolveCamera()
    {
        if (viewCamera == null || !viewCamera.isActiveAndEnabled) viewCamera = Camera.main;
        return viewCamera;
    }

    private void UpdateFogMesh(Vector2 origin)
    {
        float far = ResolveFarDistance(origin);
        caster.GatherCornerAngles(origin, visionRadius, cornerAngles);
        VisionAngles.Build(rayAngles, uniformRayCount, cornerAngles, CornerRayOffset, MinRaySeparation);

        // Mesh vertex colors are not color-space converted (unlike SpriteRenderer.color), so convert
        // the authored sRGB fog color here or the fog renders washed-out in a Linear project.
        Color32 fog = QualitySettings.activeColorSpace == ColorSpace.Linear ? fogColor.linear : fogColor;
        Color32 clear = fog;
        clear.a = 0;
        float z = transform.position.z;

        // Wrapped so the offset stays small (float precision) over long sessions.
        Vector2 drift = new Vector2(Mathf.Repeat(-mistDrift.x * Time.time, mistTileSize),
                                    Mathf.Repeat(-mistDrift.y * Time.time, mistTileSize));
        meshBuilder.Begin(drift, mistTileSize);
        for (int i = 0; i < rayAngles.Count; i++)
        {
            float angle = rayAngles[i];
            var direction = new Vector2(Mathf.Cos(angle), Mathf.Sin(angle));
            bool blocked = caster.CastRay(origin, direction, visionRadius, out float hitDistance);
            FogRing.Resolve(blocked, hitDistance, visionRadius, wallPenetration, edgeFeather, rangeFeather,
                            out float inner, out float outer);
            meshBuilder.AddRay(origin, direction, inner, outer, far, z, clear, fog);
        }
        meshBuilder.Commit();
        meshRenderer.enabled = true;
    }

    /// <summary>Distance the solid fog must reach to cover every corner of the camera view.</summary>
    private float ResolveFarDistance(Vector2 origin)
    {
        float far = visionRadius + FarMargin;
        Camera cam = ResolveCamera();
        if (cam == null) return far * 4f;
        if (!cam.orthographic) return Mathf.Max(far, cam.farClipPlane);

        float halfHeight = cam.orthographicSize;
        float halfWidth = halfHeight * cam.aspect;
        float toCamera = Vector2.Distance(cam.transform.position, origin);
        return Mathf.Max(far, toCamera + Mathf.Sqrt(halfWidth * halfWidth + halfHeight * halfHeight) + FarMargin);
    }

    private void UpdateTargets(Vector2 origin, FogOfWarTarget viewer)
    {
        int viewerTeam = viewer.TeamNumber;
        float now = Time.time;
        IReadOnlyList<FogOfWarTarget> targets = FogOfWarTarget.Active;

        for (int i = 0; i < targets.Count; i++)
        {
            FogOfWarTarget target = targets[i];
            if (target == viewer)
            {
                target.SetViewerVisibility(false, viewer);
                continue;
            }
            if (!target.IsSpawned)
            {
                target.SetViewerVisibility(true, viewer);
                continue;
            }

            bool alwaysVisible = FogTargetRules.AlwaysVisible(target.Kind, viewerTeam, target.TeamNumber,
                                                              target.IsLocallyControlled, target.IsCarryingFlag);
            bool inSight = !alwaysVisible &&
                           caster.CanSee(origin, visionRadius, target.Center, target.HalfHeight);
            bool visible = target.EvaluateLatch(alwaysVisible || inSight, now, revealLingerSeconds);
            target.SetViewerVisibility(!visible, viewer);
        }
    }
}
