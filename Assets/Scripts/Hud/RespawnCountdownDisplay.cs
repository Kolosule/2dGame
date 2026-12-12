using UnityEngine;
using TMPro;
using Game.Hud.Core;

/// <summary>
/// Death-screen respawn countdown ("RESPAWNING IN 8" / "12.0s base + 3.0s deaths - 3.8s life bonus").
/// Shown only while the local player is dead. Reads the replicated respawn timer per frame (like the match
/// clock) but only reassigns text when the shown value changes.
/// </summary>
public class RespawnCountdownDisplay : MonoBehaviour, IHudBindable
{
    [SerializeField] private GameObject root;
    [SerializeField] private TextMeshProUGUI countdownText;
    [SerializeField] private TextMeshProUGUI breakdownText;

    private PlayerStatsHandler stats;
    private int lastSeconds = -1;
    private float lastTime = -1f;
    private float lastDeaths = -1f;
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
            lastTime = lastDeaths = lastBonus = -1f;
            return;
        }

        int seconds = RespawnReadout.CountdownSeconds(remaining.Value);
        if (seconds != lastSeconds && countdownText != null)
        {
            countdownText.text = seconds.ToString();
            lastSeconds = seconds;
        }

        float timeSeconds = stats.RespawnTimeSeconds;
        float deathSeconds = stats.RespawnDeathSeconds;
        float bonusSeconds = stats.RespawnBonusSeconds;
        if ((timeSeconds != lastTime || deathSeconds != lastDeaths || bonusSeconds != lastBonus) &&
            breakdownText != null)
        {
            breakdownText.text = RespawnReadout.Breakdown(timeSeconds, deathSeconds, bonusSeconds);
            lastTime = timeSeconds;
            lastDeaths = deathSeconds;
            lastBonus = bonusSeconds;
        }
    }
}
