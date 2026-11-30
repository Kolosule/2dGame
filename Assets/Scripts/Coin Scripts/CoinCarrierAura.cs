using UnityEngine;
using Game.Hud.Core;

/// <summary>
/// Presentation-only gold halo and high-value sparkle trail, hidden during stealth.
/// Its separate renderer leaves the body's team tint, hit flash and death fade untouched.
/// </summary>
public class CoinCarrierAura : MonoBehaviour
{
    [Header("Wiring")]
    [Tooltip("Child glow SpriteRenderer, sorted behind the body sprite. See docs/coin-carrier-aura-wiring.md")]
    [SerializeField] private SpriteRenderer auraRenderer;

    [Header("Continuous growth")]
    [SerializeField, Min(1)] private int maxCoinValue = 50;
    [SerializeField, Range(0f, 1f)] private float minAlpha = 0.25f;
    [SerializeField, Range(0f, 1f)] private float maxAlpha = 0.7f;
    [Tooltip("Scale multipliers applied to the aura child's authored size")]
    [SerializeField, Min(0f)] private float minScale = 1.2f;
    [SerializeField, Min(0f)] private float maxScale = 1.9f;

    [Header("Pulse")]
    [SerializeField, Min(0f)] private float minPulseHz = 0.8f;
    [SerializeField, Min(0f)] private float maxPulseHz = 2f;
    [SerializeField, Range(0f, 1f)] private float pulseFraction = 0.2f;

    [Header("High-value trail")]
    [SerializeField] private Texture2D trailTexture;
    [SerializeField, Min(1)] private int trailValueThreshold = 50;
    [SerializeField, Min(0.1f)] private float trailEmissionRate = 6f;
    [SerializeField, Min(0.01f)] private float trailLifetime = 0.6f;
    [SerializeField, Min(0.01f)] private float trailSize = 0.2f;

    private const int MaxTrailParticles = 12;
    private const float MinTrailSpeed = 0.05f;
    private const float TeleportDistance = 2f;

    private NetworkedPlayerInventory inventory;
    private PlayerBuffs buffs;
    private PlayerStatsHandler stats;
    private Vector3 baseScale;
    private float pulsePhase;
    private ParticleSystem trail;
    private Material trailMaterial;
    private Vector3 previousPosition;
    private bool hasPreviousPosition;
    private float emissionElapsed;

    private void Awake()
    {
        if (DedicatedServerPresentation.IsHeadless)
        {
            enabled = false;
            return;
        }

        inventory = GetComponent<NetworkedPlayerInventory>();
        buffs = GetComponent<PlayerBuffs>();
        stats = GetComponent<PlayerStatsHandler>();
        if (auraRenderer == null || inventory == null || buffs == null || maxCoinValue <= 0)
        {
            Debug.LogError("CoinCarrierAura requires an aura renderer, inventory, buffs and a positive value cap.", this);
            enabled = false;
            return;
        }
        baseScale = auraRenderer.transform.localScale;
        auraRenderer.enabled = false;
        if (stats == null || trailTexture == null || auraRenderer.sharedMaterial == null ||
            trailValueThreshold <= 0 || trailEmissionRate <= 0f || trailLifetime <= 0f || trailSize <= 0f)
        {
            Debug.LogError("CoinCarrierAura requires player stats, a trail texture/material and positive trail settings.", this);
            enabled = false;
        }
    }

    private void OnDisable()
    {
        if (auraRenderer != null) auraRenderer.enabled = false;
        ClearTrail();
    }

    private void Update()
    {
        if (auraRenderer == null) return;

        // Fusion properties are unavailable before spawning and after despawning.
        if (!HasLivePresentationState())
        {
            auraRenderer.enabled = false;
            return;
        }

        int value = inventory.TotalCoinValue;
        auraRenderer.enabled = value > 0 && !buffs.IsStealthed;
        if (!auraRenderer.enabled) return;

        float intensity = AuraIntensity.Resolve(value, maxCoinValue);
        auraRenderer.transform.localScale = baseScale * Mathf.Lerp(minScale, maxScale, intensity);
        float hz = Mathf.Lerp(minPulseHz, maxPulseHz, intensity);
        // Accumulate phase so changing value/speed cannot jump the pulse.
        pulsePhase = Mathf.Repeat(pulsePhase + Time.deltaTime * hz, 1f);
        float pulse = 1f - pulseFraction * (0.5f + 0.5f * Mathf.Sin(pulsePhase * 2f * Mathf.PI));
        Color c = auraRenderer.color;
        c.a = Mathf.Lerp(minAlpha, maxAlpha, intensity) * pulse;
        auraRenderer.color = c;
    }

    private bool HasLivePresentationState()
    {
        return !DedicatedServerPresentation.IsHeadless && inventory != null &&
            inventory.Object != null && inventory.Object.IsValid &&
            buffs != null && buffs.Object != null && buffs.Object.IsValid;
    }

    private void LateUpdate()
    {
        UpdateTrail(Time.deltaTime);
    }

    private void UpdateTrail(float deltaTime)
    {
        if (!HasLivePresentationState() || stats == null ||
            stats.Object == null || !stats.Object.IsValid || stats.IsDead ||
            inventory.TotalCoinValue < trailValueThreshold || buffs.IsStealthed)
        {
            ClearTrail();
            return;
        }

        Vector3 position = transform.position;
        if (!hasPreviousPosition)
        {
            previousPosition = position;
            hasPreviousPosition = true;
            return;
        }

        float distance = Vector2.Distance(position, previousPosition);
        previousPosition = position;
        if (distance > TeleportDistance)
        {
            ClearTrail();
            return;
        }
        if (deltaTime <= 0f) return;

        float interval = 1f / trailEmissionRate;
        // Movement ticks can leave unchanged render frames between position updates.
        // Keep at most one emission ready, but only emit on observed movement.
        emissionElapsed = Mathf.Min(emissionElapsed + deltaTime, interval);
        if (distance <= MinTrailSpeed * deltaTime || emissionElapsed < interval) return;
        emissionElapsed = 0f;
        if (trail == null) CreateTrail();
        if (!trail.isPlaying) trail.Play();
        trail.Emit(1);
    }

    private void CreateTrail()
    {
        var child = new GameObject("CoinTrail");
        child.layer = gameObject.layer;
        child.transform.SetParent(transform, false);
        child.transform.localPosition = auraRenderer.transform.localPosition;
        trail = child.AddComponent<ParticleSystem>();
        trail.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
        var main = trail.main;
        main.playOnAwake = false;
        main.loop = true;
        main.simulationSpace = ParticleSystemSimulationSpace.World;
        main.scalingMode = ParticleSystemScalingMode.Shape;
        main.startLifetime = trailLifetime;
        main.startSize = trailSize;
        main.startSpeed = 0f;
        main.startRotation = new ParticleSystem.MinMaxCurve(0f, Mathf.PI * 2f);
        main.maxParticles = MaxTrailParticles;
        main.cullingMode = ParticleSystemCullingMode.AlwaysSimulate;
        Color gold = Color.Lerp(auraRenderer.color, Color.white, 0.25f);
        gold.a = 1f;
        main.startColor = gold;
        var emission = trail.emission;
        emission.enabled = false;
        var shape = trail.shape;
        shape.enabled = false;
        var fade = new Gradient();
        fade.SetKeys(
            new[] { new GradientColorKey(Color.white, 0f), new GradientColorKey(Color.white, 1f) },
            new[] { new GradientAlphaKey(1f, 0f), new GradientAlphaKey(0f, 1f) });
        var colorOverLifetime = trail.colorOverLifetime;
        colorOverLifetime.enabled = true;
        colorOverLifetime.color = fade;
        trailMaterial = new Material(auraRenderer.sharedMaterial);
        trailMaterial.mainTexture = trailTexture;
        var renderer = trail.GetComponent<ParticleSystemRenderer>();
        renderer.sharedMaterial = trailMaterial;
        renderer.sortingLayerID = auraRenderer.sortingLayerID;
        renderer.sortingOrder = auraRenderer.sortingOrder;
    }

    private void ClearTrail()
    {
        if (trail != null && (trail.isPlaying || trail.particleCount > 0))
            trail.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
        hasPreviousPosition = false;
        emissionElapsed = 0f;
    }

    private void OnDestroy()
    {
        if (trailMaterial != null) Destroy(trailMaterial);
        if (trail != null) Destroy(trail.gameObject);
    }
}
