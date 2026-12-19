using System;
using RoR2;
using UnityEngine;
using UnityEngine.Networking;

namespace Riftmaw.Evolution;

// Optional solo playtest. Observe progression without modifying the host survivor.
internal sealed class MutationPreview : IDisposable
{
    private static readonly string[] Names = { "Dorsal Targeting", "Hardened Carapace", "Accelerated Regeneration",
        "Thermal Discharge", "Atomic Interception", "Focused Fission" };
    private Run run;
    private Mutation state;
    private float lastHit;
    private string lastPick;
    private GUIStyle label;

    internal MutationPreview()
    {
        GlobalEventManager.onCharacterDeathServer += Death;
        GlobalEventManager.onServerDamageDealt += Damage;
        TeleporterInteraction.onTeleporterChargedGlobal += Charged;
    }

    public void Dispose()
    {
        GlobalEventManager.onCharacterDeathServer -= Death;
        GlobalEventManager.onServerDamageDealt -= Damage;
        TeleporterInteraction.onTeleporterChargedGlobal -= Charged;
    }

    private CharacterBody Player()
    {
        if (!NetworkServer.active || !Run.instance || !RoR2Application.isInSinglePlayer) return null;
        if (run != Run.instance)
        {
            run = Run.instance;
            state = new Mutation(unchecked((int)run.seed));
            lastHit = float.NegativeInfinity;
            lastPick = null;
        }
        return LocalUserManager.GetFirstLocalUser()?.cachedBody;
    }

    private static bool Enemy(CharacterBody player, CharacterBody other) =>
        other && other.teamComponent && player.teamComponent &&
        TeamMask.GetEnemyTeams(player.teamComponent.teamIndex).HasTeam(other.teamComponent.teamIndex);

    private static bool Crowded(CharacterBody player)
    {
        int nearby = 0;
        foreach (var body in CharacterBody.readOnlyInstancesList)
            if (Enemy(player, body) && (body.corePosition - player.corePosition).sqrMagnitude <= 144f && ++nearby >= 4)
                return true;
        return false;
    }

    private void Death(DamageReport report)
    {
        var player = Player();
        var victim = report.victimBody;
        if (player && report.attackerBody == player && Enemy(player, victim))
            state.Kill(victim.isElite, victim.isBoss, victim.isFlying, Crowded(player));
    }

    private void Damage(DamageReport report)
    {
        var player = Player();
        var source = report.attackerBody;
        if (!player || report.victimBody != player || !Enemy(player, source) || report.damageDealt <= 0) return;
        float lost = Mathf.Min(report.damageDealt, report.combinedHealthBeforeDamage);
        state.Hit(lost / Mathf.Max(1f, player.healthComponent.fullCombinedHealth), source.isFlying,
            (source.corePosition - player.corePosition).sqrMagnitude > 225f, source.isBoss,
            Time.time - lastHit < 1.5f, Crowded(player));
        lastHit = Time.time;
    }

    private void Charged(TeleporterInteraction teleporter)
    {
        if (Player()) state.Teleporter(run.stageClearCount);
    }

    private bool Visible()
    {
        var body = Player();
        return body && body.healthComponent && body.healthComponent.alive && !PauseManager.isPaused &&
            !LocalUserManager.GetFirstLocalUser().isUIFocused;
    }

    internal void Update()
    {
        if (!Visible() || !state.Ready) return;
        if (state.Choices.Count == 0)
        {
            if (Input.GetKeyDown(KeyCode.F5)) state.Offer();
            return;
        }
        for (int i = 0; i < state.Choices.Count; i++)
        {
            if (!Input.GetKeyDown((KeyCode)((int)KeyCode.F2 + i))) continue;
            lastPick = Names[(int)state.Choices[i]];
            state.Choose(i);
            break;
        }
    }

    internal void Draw()
    {
        if (Event.current.type != EventType.Repaint || !Visible()) return;
        float scale = Mathf.Clamp(Screen.height / 900f, 0.7f, 1.6f);
        float x = Screen.width * 0.065f, y = Screen.height * 0.80f;
        label ??= new GUIStyle(GUI.skin.label) { fontStyle = FontStyle.Bold };
        label.fontSize = Mathf.RoundToInt(14 * scale);
        void Row(string text, float offset)
        {
            var rect = new Rect(x, y + offset * scale, 340 * scale, 25 * scale);
            GUI.color = new Color(.07f, .03f, .12f, .94f);
            GUI.DrawTexture(rect, Texture2D.whiteTexture);
            GUI.color = Color.white;
            rect.x += 7 * scale;
            GUI.Label(rect, text, label);
        }
        var original = GUI.color;
        var status = state.Form < 4 ? $"Mutation  {Math.Floor(state.Points)}/{state.Required}" : $"Adaptations  {state.Count}/4";
        Row($"PREVIEW    Form {state.Form}    {status}", 0);
        GUI.color = new Color(.79f, .32f, 1f);
        float fraction = state.Form < 4 ? (float)state.Points / state.Required : state.Count / 4f;
        GUI.DrawTexture(new Rect(x, y + 24 * scale, 340 * scale * fraction, 4 * scale), Texture2D.whiteTexture);
        if (state.Choices.Count > 0)
            for (int i = 0; i < state.Choices.Count; i++) Row($"F{i + 2}    {Names[(int)state.Choices[i]]}", (i - 3) * 25);
        else if (state.Ready) Row("F5    Choose adaptation", -25);
        else if (lastPick != null) Row("Selected    " + lastPick, -25);
        GUI.color = original;
    }
}
