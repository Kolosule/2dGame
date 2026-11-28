using UnityEngine;
using UnityEngine.UI;
using TMPro;
using Game.Hud.Core;
using Game.Buffs.Core;

/// <summary>
/// One ability card. Tier shows as plain text (LOCKED / LV n / MAX) plus optional colour, pips and
/// next-unlock fill. Active abilities (dash, stealth) keep a per-frame cooldown fill and an
/// optional READY / RECHARGING label.
///
/// Everything repaints off PlayerBuffs.BuffsChanged (which Scope 1 also raises on phase changes),
/// never by polling. Tier-ups are detected client-side here, inside that repaint.
/// </summary>
public class BuffIconDisplay : MonoBehaviour, IHudBindable
{
    [Header("Identity")]
    [SerializeField] private BuffId buffId;

    [Tooltip("Fallback max tier used only if the loadout config is unavailable.")]
    [SerializeField] private int maxTier = 3;

    [Tooltip("Name used on the card and in the unlock toast. Empty = HudStyle.BuffName(buffId).")]
    [SerializeField] private string displayName = "";

    [Header("Text (optional)")]
    [Tooltip("Buff name label on the card.")]
    [SerializeField] private TMP_Text nameText;

    [Tooltip("Plain tier readout: LOCKED / LV n / MAX.")]
    [SerializeField] private TMP_Text tierText;

    [Tooltip("READY / RECHARGING, for buffs with a cooldown radial (dash / stealth).")]
    [SerializeField] private TMP_Text cooldownText;

    [Tooltip("True when the ability can't be used at all until tier 1 (stealth). Hides READY while locked.")]
    [SerializeField] private bool requiresUnlock;

    [Header("Icon color/glow")]
    [Tooltip("Main icon image whose color is lerped by tier.")]
    [SerializeField] private Image icon;
    [SerializeField] private Color lockedColor = new Color(1f, 1f, 1f, 0.25f);
    [SerializeField] private Color accentColor = Color.yellow;

    [Header("Tier pips (index 0 = tier 1). Exact tier, not inferred from colour.")]
    [SerializeField] private Image[] pips;
    [SerializeField] private Color pipFilledColor = Color.white;
    [SerializeField] private Color pipEmptyColor = new Color(1f, 1f, 1f, 0.18f);

    [Header("Next-unlock progress")]
    [Tooltip("Image Type = Filled. fillAmount tracks progress toward this buff's next tier.")]
    [SerializeField] private Image nextUnlockFill;

    [Header("Cooldown fill (dash / stealth only)")]
    [Tooltip("Image Type = Filled (radial or horizontal). fillAmount 1 = ready. Leave null for passive buffs.")]
    [SerializeField] private Image cooldownRadial;

    [Header("Unlock toast")]
    [SerializeField] private HudToastFeed toastFeed;

    private PlayerBuffs buffs;
    private PlayerMovement movement;
    private TierUpEdge tierEdge;
    private int currentTier;
    // Last cooldown label painted: -1 none, 0 locked, 1 ready, 2 recharging.
    private int shownCooldownState = -1;

    public void Bind(HudContext ctx)
    {
        buffs = ctx.Buffs;
        movement = ctx.Inventory != null ? ctx.Inventory.GetComponent<PlayerMovement>() : null;
        if (buffs != null)
        {
            buffs.BuffsChanged += RepaintTier;
            buffs.StealthStateChanged += RepaintTier;
        }
        // The first RepaintTier primes the edge detector, so binding (and a late joiner arriving
        // already at tier 3) never toasts.
        RepaintTier();
    }

    public void Unbind()
    {
        if (buffs != null)
        {
            buffs.BuffsChanged -= RepaintTier;
            buffs.StealthStateChanged -= RepaintTier;
        }
        buffs = null;
        movement = null;
        tierEdge.Reset();
        shownCooldownState = -1;
    }

    private void RepaintTier()
    {
        if (buffs == null) return;

        int tier = buffs.TierOf(buffId);
        int max = buffs.MaxTier > 0 ? buffs.MaxTier : maxTier;
        currentTier = tier;

        if (icon != null)
            icon.color = Color.Lerp(lockedColor, accentColor, BuffTierVisual.Intensity01(tier, max));

        if (nameText != null) nameText.text = Name;
        if (tierText != null)
        {
            tierText.text = BuffTierVisual.TierLabel(tier, max);
            tierText.color = BuffTierVisual.IsLocked(tier) ? HudStyle.TextDim : HudStyle.Accent;
        }

        TierPipRow.Paint(pips, tier, max, pipFilledColor, pipEmptyColor);

        if (nextUnlockFill != null)
            nextUnlockFill.fillAmount = buffs.NextUnlockProgress01(buffId);

        // Sudden Death maxes every tier at once; the banner announces that, so a burst of four
        // toasts would be noise rather than information.
        bool suddenDeath = MatchManager.Instance != null && MatchManager.Instance.AllBuffsMaxed;
        if (tierEdge.Observe(tier) && !suddenDeath && toastFeed != null)
            toastFeed.Show($"{Name} {BuffTierVisual.TierLabel(tier, max)} UNLOCKED");
    }

    private string Name => string.IsNullOrEmpty(displayName) ? HudStyle.BuffName(buffId) : displayName;

    private void Update()
    {
        if (buffs == null || cooldownRadial == null) return;

        if (buffId == BuffId.QuickerDash && movement != null)
            cooldownRadial.fillAmount = movement.GetDashCooldownPercent();
        else if (buffId == BuffId.Stealth)
            cooldownRadial.fillAmount = buffs.StealthCooldownFill01();

        bool unusable = requiresUnlock && BuffTierVisual.IsLocked(currentTier);
        if (unusable) cooldownRadial.fillAmount = 0f;

        if (cooldownText != null)
        {
            int state = unusable ? 0 : cooldownRadial.fillAmount >= 1f ? 1 : 2;
            if (state != shownCooldownState)
            {
                cooldownText.text = state == 0 ? "" : state == 1 ? "READY" : "RECHARGING";
                cooldownText.color = state == 1 ? HudStyle.Good : HudStyle.TextDim;
                shownCooldownState = state;
            }
        }
    }

    private void OnDisable() => Unbind();
}
