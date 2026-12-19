using System;
using System.Globalization;
using System.IO;
using System.Linq;
using BepInEx;
using BepInEx.Logging;
using RoR2;
using UnityEngine.SceneManagement;
using Path = System.IO.Path;

namespace Riftmaw;

internal sealed class PlaytestLog : IDisposable
{
    private static PlaytestLog current;
    private readonly ManualLogSource logger;
    private StreamWriter archive;
    private Cast active;
    private int castCount;
    private string inventory;
    private bool archiveFailed;

    internal PlaytestLog(ManualLogSource logger)
    {
        this.logger = logger;
        current = this;
        Run.onRunStartGlobal += RunStart;
        Run.onClientGameOverGlobal += GameOver;
        Stage.onStageStartGlobal += StageStart;
        CharacterBody.onBodyInventoryChangedGlobal += InventoryChanged;
        GlobalEventManager.onServerDamageDealt += Damage;
        logger.LogInfo("PLAYTEST logging enabled for solo Godzilla runs");
    }

    public void Dispose()
    {
        Run.onRunStartGlobal -= RunStart;
        Run.onClientGameOverGlobal -= GameOver;
        Stage.onStageStartGlobal -= StageStart;
        CharacterBody.onBodyInventoryChangedGlobal -= InventoryChanged;
        GlobalEventManager.onServerDamageDealt -= Damage;
        archive?.Dispose();
        if (current == this) current = null;
    }

    private static bool Solo => Run.instance && RoR2Application.isInSinglePlayer;

    private static bool LocalGodzilla(CharacterBody body) =>
        Solo && body && body == LocalUserManager.GetFirstLocalUser()?.cachedBody && body.GetComponent<Reactor>();

    private void Write(FormattableString message)
    {
        if (!Solo) return;
        string line = FormattableString.Invariant($"PLAYTEST t={Run.instance.GetRunStopwatch():F2} ") +
            message.ToString(CultureInfo.InvariantCulture);
        logger.LogInfo(line);
        if (archiveFailed) return;
        try
        {
            if (archive == null)
            {
                string directory = Path.Combine(Paths.BepInExRootPath, "GodzillaPlaytest");
                Directory.CreateDirectory(directory);
                string name = $"Combat-{DateTime.UtcNow:yyyyMMdd-HHmmss-fff}-{Guid.NewGuid():N}.log";
                archive = new StreamWriter(Path.Combine(directory, name)) { AutoFlush = true };
            }
            archive.WriteLine(line);
        }
        catch (Exception error) when (error is IOException || error is UnauthorizedAccessException)
        {
            archiveFailed = true;
            logger.LogWarning($"PLAYTEST archive unavailable, using BepInEx log: {error.Message}");
        }
    }

    internal static Cast Begin(CharacterBody body, Reactor reactor, string skill, DamageSource source)
    {
        if (current == null || !LocalGodzilla(body)) return null;
        current.InventoryChanged(body);
        var cast = new Cast(current, ++current.castCount, skill, body, source);
        current.active = cast;
        current.Write($"CAST {cast.Id} start skill={skill} heat={reactor.Heat:F1} hp={body.healthComponent.combinedHealth:F1} damageStat={body.damage:F1} attackSpeed={body.attackSpeed:F2}");
        return cast;
    }

    private void RunStart(Run run)
    {
        active = null;
        castCount = 0;
        inventory = null;
        if (Solo) Write($"RUN start seed={run.seed} difficulty={run.selectedDifficulty}");
    }

    private void StageStart(Stage stage)
    {
        if (Solo) Write($"STAGE {Run.instance.stageClearCount + 1} scene={SceneManager.GetActiveScene().name}");
    }

    private void GameOver(Run run, RunReport report)
    {
        if (Solo) Write($"RUN end result={report.gameEnding} cleared={run.stageClearCount}");
    }

    private void InventoryChanged(CharacterBody body)
    {
        if (!LocalGodzilla(body) || !body.inventory) return;
        var inv = body.inventory;
        string snapshot = $"equipment={inv.currentEquipmentIndex} items=" + string.Join(",",
            inv.itemAcquisitionOrder.Select(item => $"{ItemCatalog.GetItemDef(item)?.name ?? item.ToString()}:{inv.GetItemCountEffective(item)}"));
        if (inventory == snapshot) return;
        inventory = snapshot;
        Write($"INVENTORY {snapshot}");
    }

    private void Damage(DamageReport report)
    {
        var victim = report.victimBody;
        var attacker = report.attackerBody;
        if (LocalGodzilla(victim))
        {
            var reactor = victim.GetComponent<Reactor>();
            string attacking = active != null && active.Body == victim ? active.Skill : "none";
            string distance = attacker ? UnityEngine.Vector3.Distance(attacker.corePosition, victim.corePosition)
                .ToString("F1", CultureInfo.InvariantCulture) : "unknown";
            Write($"TAKEN from={attacker?.baseNameToken ?? "environment"} damage={report.damageDealt:F1} hp={report.victim.combinedHealth:F1} heat={reactor.Heat:F1} during={attacking} distance={distance}");
        }

        if (!LocalGodzilla(attacker) || attacker == victim) return;
        var info = report.damageInfo;
        bool direct = active != null && active.Body == attacker && active.Source == info.damageType.damageSource
            && info.procChainMask.Equals(default(ProcChainMask)) && info.dotIndex == DotController.DotIndex.None;
        string target = victim ? victim.baseNameToken : "unknown";
        if (direct)
        {
            active.Hits++;
            active.Damage += report.damageDealt;
            float height = victim ? victim.corePosition.y - attacker.footPosition.y : 0f;
            float range = victim ? UnityEngine.Vector3.Distance(attacker.corePosition, victim.corePosition) : 0f;
            Write($"HIT cast={active.Id} target={target} damage={report.damageDealt:F1} targetHp={report.victim.combinedHealth:F1} crit={info.crit} proc={info.procCoefficient:F2} range={range:F1} height={height:F1}");
        }
        else
        {
            Write($"OTHER_DAMAGE target={target} damage={report.damageDealt:F1} source={info.damageType.damageSource} dot={info.dotIndex}");
        }
    }

    internal sealed class Cast
    {
        private readonly PlaytestLog log;
        internal readonly int Id;
        internal readonly string Skill;
        internal readonly CharacterBody Body;
        internal readonly DamageSource Source;
        internal int Hits;
        internal float Damage;
        private int beamTicks;

        internal Cast(PlaytestLog log, int id, string skill, CharacterBody body, DamageSource source)
        {
            this.log = log;
            Id = id;
            Skill = skill;
            Body = body;
            Source = source;
        }

        internal void Contact(string kind, float heat) => log.Write($"CAST {Id} contact kind={kind} heat={heat:F1}");

        internal void BeamTick() => beamTicks++;

        internal void End(float duration, float heat)
        {
            if (Solo) log.Write($"CAST {Id} end skill={Skill} duration={duration:F2} beamTicks={beamTicks} hits={Hits} damage={Damage:F1} heat={heat:F1}");
            if (log.active == this) log.active = null;
        }
    }
}
