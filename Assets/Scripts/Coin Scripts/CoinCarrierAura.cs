using UnityEngine;
using Game.Hud.Core;

/// <summary>
/// Presentation-only gold halo driven by replicated carried value, hidden during stealth.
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

    private NetworkedPlayerInventory inventory;
    private PlayerBuffs buffs;
    private Vector3 baseScale;
    private float pulsePhase;

    private void Awake()
    {
        if (DedicatedServerPresentation.IsHeadless)
        {
            enabled = false;
            return;
        }

        inventory = GetComponent<NetworkedPlayerInventory>();
        buffs = GetComponent<PlayerBuffs>();
        if (auraRenderer == null || inventory == null || buffs == null || maxCoinValue <= 0)
        {
            Debug.LogError("CoinCarrierAura requires an aura renderer, inventory, buffs and a positive value cap.", this);
            enabled = false;
            return;
        }
        baseScale = auraRenderer.transform.localScale;
        auraRenderer.enabled = false;
    }

    private void OnDisable()
    {
        if (auraRenderer != null) auraRenderer.enabled = false;
    }

    private void Update()
    {
        if (auraRenderer == null) return;

        // Fusion properties are unavailable before spawning and after despawning.
        if (DedicatedServerPresentation.IsHeadless || inventory == null ||
            inventory.Object == null || !inventory.Object.IsValid ||
            buffs == null || buffs.Object == null || !buffs.Object.IsValid)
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
}
