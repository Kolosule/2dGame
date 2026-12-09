using UnityEngine;
using TMPro;
using Game.Hud.Core;

/// <summary>
/// Death-screen respawn countdown ("RESPAWNING IN 8" / "12.0s base - 3.8s life bonus"). Shown only
/// while the local player is dead. Reads the replicated respawn timer per frame (like the match
/// clock) but only reassigns text when the shown value changes.
/// </summary>
public class RespawnCountdownDisplay : MonoBehaviour, IHudBindable
{
    [SerializeField] private GameObject root;
    [SerializeField] private TextMeshProUGUI countdownText;
    [SerializeField] private TextMeshProUGUI breakdownText;

    private PlayerStatsHandler stats;
    private int lastSeconds = -1;
    private float lastBase = -1f;
    private float lastBonus = -1f;

    public void Bind(HudContext ctx)
    {
        stats = ctx.Stats;
        Refresh();
    }

    public void Unbind()
    {
        stats = null;
        if (root != null) root.SetActive(false);
    }

    private void LateUpdate() => Refresh();

    private void Refresh()
    {
        float? remaining = stats != null && stats.Object != null && stats.Object.IsValid
            ? stats.RespawnTimeRemaining
            : null;

        bool show = remaining.HasValue;
        if (root != null && root.activeSelf != show) root.SetActive(show);
        if (!show)
        {
            lastSeconds = -1;
            lastBase = lastBonus = -1f;
            return;
        }

        int seconds = RespawnReadout.CountdownSeconds(remaining.Value);
        if (seconds != lastSeconds && countdownText != null)
        {
            countdownText.text = seconds.ToString();
            lastSeconds = seconds;
        }

        float baseSeconds = stats.RespawnBaseSeconds;
        float bonusSeconds = stats.RespawnBonusSeconds;
        if ((baseSeconds != lastBase || bonusSeconds != lastBonus) && breakdownText != null)
        {
            breakdownText.text = RespawnReadout.Breakdown(baseSeconds, bonusSeconds);
            lastBase = baseSeconds;
            lastBonus = bonusSeconds;
        }
    }
}
