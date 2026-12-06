using System.Collections;
using UnityEngine;
using Game.Combat.Core;

/// <summary>
/// Brief white flash on a target's SpriteRenderer when it is hit. Cosmetic and
/// local — spawned by HitFeedback on the attacker's client only. The coroutine
/// lives on the target so rapid repeated hits simply restart it.
/// </summary>
public class HitFlash : MonoBehaviour
{
    [SerializeField] private SpriteRenderer spriteRenderer;
    [SerializeField] private float flashDuration = 0.1f;

    private Color baseColor;
    private Coroutine running;
    private static readonly int HitFlashId = Shader.PropertyToID("_HitFlash");
    private MaterialPropertyBlock flashProperties;

    private void Awake()
    {
        if (DedicatedServerPresentation.IsHeadless)
        {
            enabled = false;
            return;
        }

        if (spriteRenderer == null)
            spriteRenderer = GetComponentInChildren<SpriteRenderer>();
        if (spriteRenderer != null)
        {
            baseColor = spriteRenderer.color;
            if (spriteRenderer.sharedMaterial != null && spriteRenderer.sharedMaterial.HasProperty(HitFlashId))
                flashProperties = new MaterialPropertyBlock();
        }
    }

    public void PlayFlash()
    {
        if (!isActiveAndEnabled || spriteRenderer == null) return;
        if (running != null) StopCoroutine(running);
        running = StartCoroutine(FlashRoutine());
    }

    private IEnumerator FlashRoutine()
    {
        float elapsed = 0f;
        while (elapsed < flashDuration)
        {
            float t = FlashCurve.Intensity(elapsed, flashDuration);
            SetFlash(t);
            elapsed += Time.deltaTime;
            yield return null;
        }
        SetFlash(0f);
        running = null;
    }

    private void OnDisable()
    {
        if (running == null) return;
        StopCoroutine(running);
        running = null;
        if (spriteRenderer != null) SetFlash(0f);
    }

    private void SetFlash(float intensity)
    {
        if (flashProperties == null)
        {
            spriteRenderer.color = Color.Lerp(baseColor, Color.white, intensity);
            return;
        }

        // The player material flashes after recoloring, without touching team materials or stealth/death alpha.
        if (intensity <= 0f)
        {
            spriteRenderer.SetPropertyBlock(null);
            return;
        }

        flashProperties.Clear();
        flashProperties.SetFloat(HitFlashId, intensity);
        spriteRenderer.SetPropertyBlock(flashProperties);
    }
}
