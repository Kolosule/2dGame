using Fusion;
using TMPro;
using UnityEngine;
using Game.Hud.Core;

/// <summary>
/// "YOUR FLAG: SAFE   ENEMY FLAG: AT ENEMY BASE" line, plus a centre-screen objective hint while the
/// local player carries the enemy flag. Always phrased from the local player's side, so both teams
/// read the same words.
///
/// Reads already-replicated Flag state (State, CarrierPlayerRef) on the render path and repaints
/// only when the derived statuses change — no new networking, no per-frame string building.
/// </summary>
public class FlagStatusDisplay : MonoBehaviour, IHudBindable
{
    [SerializeField] private TextMeshProUGUI ownFlagText;
    [SerializeField] private TextMeshProUGUI enemyFlagText;

    [Tooltip("Shown only while the local player carries the enemy flag.")]
    [SerializeField] private GameObject objectiveRoot;
    [SerializeField] private TextMeshProUGUI objectiveText;

    private PlayerTeamData teamData;
    private NetworkObject localObject;

    // Packed (own, enemy, localCarries) of the last paint; -1 forces the first paint.
    private int lastKey = -1;

    public void Bind(HudContext ctx)
    {
        teamData = ctx.Team;
        localObject = ctx.Inventory != null ? ctx.Inventory.Object : null;
        lastKey = -1;
        if (objectiveRoot != null) objectiveRoot.SetActive(false);
    }

    public void Unbind()
    {
        teamData = null;
        localObject = null;
        lastKey = -1;
    }

    private void LateUpdate()
    {
        if (teamData == null || localObject == null) return;

        CTFGameManager ctf = CTFGameManager.Instance;
        if (ctf == null) return;

        Team team = teamData.Team;
        if (team != Team.Team1 && team != Team.Team2) return;

        Flag ownFlag = team == Team.Team1 ? ctf.Team1Flag : ctf.Team2Flag;
        Flag enemyFlag = team == Team.Team1 ? ctf.Team2Flag : ctf.Team1Flag;
        if (!IsLive(ownFlag) || !IsLive(enemyFlag)) return;

        FlagStatus own = ToStatus(ownFlag.State);
        FlagStatus enemy = ToStatus(enemyFlag.State);
        bool localCarries = enemyFlag.IsCarriedBy(localObject.InputAuthority);

        int key = (int)own | ((int)enemy << 2) | ((localCarries ? 1 : 0) << 4);
        if (key == lastKey) return;
        lastKey = key;

        if (ownFlagText != null)
        {
            ownFlagText.text = "YOUR FLAG: " + FlagStatusText.OwnFlag(own);
            ownFlagText.color = HudStyle.ToneColor(FlagStatusText.OwnFlagTone(own));
        }

        if (enemyFlagText != null)
        {
            enemyFlagText.text = "ENEMY FLAG: " + FlagStatusText.EnemyFlag(enemy, localCarries);
            enemyFlagText.color = HudStyle.ToneColor(FlagStatusText.EnemyFlagTone(enemy));
        }

        string objective = FlagStatusText.CarrierObjective(localCarries, own);
        if (objectiveText != null) objectiveText.text = objective;
        if (objectiveRoot != null) objectiveRoot.SetActive(objective.Length > 0);
    }

    private static bool IsLive(Flag flag) => flag != null && flag.Object != null && flag.Object.IsValid;

    private static FlagStatus ToStatus(Flag.FlagState state)
    {
        switch (state)
        {
            case Flag.FlagState.Carried: return FlagStatus.Carried;
            case Flag.FlagState.Dropped: return FlagStatus.Dropped;
            default: return FlagStatus.AtBase;
        }
    }

    private void OnDisable() => Unbind();
}
