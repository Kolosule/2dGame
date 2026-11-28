using TMPro;
using UnityEngine;
using Game.Buffs.Core;
using Game.Hud.Core;

/// <summary>
/// "NEXT UNLOCK: QUICKER DASH LV 1 · DEPOSIT 8 MORE" — tells the player exactly what their next
/// coin deposit buys and how far away it is. Repaints on PlayerBuffs.BuffsChanged only (raised on
/// deposits and phase changes), never per frame.
/// </summary>
public class NextUpgradeDisplay : MonoBehaviour, IHudBindable
{
    [SerializeField] private TextMeshProUGUI nextText;

    private PlayerBuffs buffs;
    private int[] thresholds;

    public void Bind(HudContext ctx)
    {
        buffs = ctx.Buffs;
        if (buffs == null) return;
        buffs.BuffsChanged += Repaint;
        Repaint();
    }

    public void Unbind()
    {
        if (buffs != null) buffs.BuffsChanged -= Repaint;
        buffs = null;
    }

    private void Repaint()
    {
        if (buffs == null || nextText == null) return;

        int count = BuffUpgradePath.Order.Count;
        if (thresholds == null || thresholds.Length != count) thresholds = new int[count];
        for (int i = 0; i < count; i++)
            thresholds[i] = buffs.NextUnlockThreshold(BuffUpgradePath.Order[i]);

        int next = NextUpgrade.IndexOfSoonest(thresholds);
        if (next < 0)
        {
            nextText.text = buffs.MaxTier > 0 ? "ALL ABILITIES UNLOCKED" : "";
            return;
        }

        BuffId id = BuffUpgradePath.Order[next];
        int remaining = Mathf.Max(1, thresholds[next] - buffs.TotalDepositedValue);
        nextText.text = $"NEXT UNLOCK: {HudStyle.BuffName(id)} LV {buffs.TierOf(id) + 1}  ·  " +
                        $"DEPOSIT {remaining} MORE";
    }

    private void OnDisable() => Unbind();
}
