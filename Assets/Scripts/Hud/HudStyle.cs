using UnityEngine;
using Game.Buffs.Core;
using Game.Hud.Core;

/// <summary>
/// Every visual constant of the in-match HUD in one place: colours, font sizes, buff names.
/// Read by the runtime displays (tones, names) and by SimpleHudBuilder (layout), so a future art
/// pass starts here instead of hunting through scene objects.
/// </summary>
public static class HudStyle
{
    // Surfaces
    public static readonly Color Panel = new Color(0.04f, 0.05f, 0.08f, 0.72f);
    public static readonly Color Track = new Color(1f, 1f, 1f, 0.14f);
    public static readonly Color Backdrop = new Color(0f, 0f, 0f, 0.75f);
    public static readonly Color Card = new Color(0.12f, 0.13f, 0.18f, 0.96f);

    // Text
    public static readonly Color Text = Color.white;
    public static readonly Color TextDim = new Color(0.70f, 0.73f, 0.80f);
    public static readonly Color Accent = new Color(1f, 0.84f, 0.35f);

    // Meaning
    public static readonly Color Team1 = new Color(0.30f, 0.55f, 1f);
    public static readonly Color Team2 = new Color(1f, 0.32f, 0.32f);
    public static readonly Color Health = new Color(0.35f, 0.90f, 0.45f);
    public static readonly Color Good = new Color(0.45f, 0.95f, 0.55f);
    public static readonly Color Warning = new Color(1f, 0.80f, 0.25f);
    public static readonly Color Danger = new Color(1f, 0.30f, 0.30f);
    public static readonly Color Locked = new Color(1f, 1f, 1f, 0.25f);

    public static readonly Color FlagArrowOutline = new Color(0.02f, 0.025f, 0.04f, 1f);
    public static readonly Vector2 FlagArrowSize = new Vector2(44f, 32f);
    public const float FlagArrowEdgeMargin = 24f;

    // Font sizes (1920x1080 reference). Kept small so the HUD stays out of the playfield.
    public const int SizeHuge = 72;
    public const int SizeTitle = 40;
    public const int SizeLarge = 28;
    public const int SizeBody = 18;
    public const int SizeSmall = 15;
    public const int SizeTiny = 12;

    public static Color ToneColor(HudTone tone)
    {
        switch (tone)
        {
            case HudTone.Good: return Good;
            case HudTone.Warning: return Warning;
            case HudTone.Danger: return Danger;
            default: return Text;
        }
    }

    public static string BuffName(BuffId id)
    {
        switch (id)
        {
            case BuffId.ExtraJump: return "JUMP";
            case BuffId.QuickerDash: return "DASH";
            case BuffId.Stealth: return "STEALTH";
            case BuffId.FlagRunner: return "RUNNER";
            default: return id.ToString().ToUpperInvariant();
        }
    }

    /// <summary>Per-ability accent, so each card reads apart from the others regardless of team.</summary>
    public static Color BuffAccent(BuffId id)
    {
        switch (id)
        {
            case BuffId.ExtraJump: return new Color(0.40f, 0.85f, 1f);
            case BuffId.QuickerDash: return new Color(1f, 0.84f, 0.35f);
            case BuffId.Stealth: return new Color(0.75f, 0.55f, 1f);
            case BuffId.FlagRunner: return new Color(0.45f, 0.95f, 0.55f);
            default: return Accent;
        }
    }
}
