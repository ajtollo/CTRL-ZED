using System.Text;
using CtrlZed.Logic.Campaign;
using CtrlZed.Logic.Combat;
using CtrlZed.Logic.Economy;
using CtrlZed.Logic.Meta;
using UnityEngine;
using UnityEngine.SceneManagement;

/// <summary>
/// DEV ONLY. Plain-text debug readout for the BattleTest sandbox scene, so a run can be watched
/// without the real game UI. Spawns itself only in a scene named "BattleTest".
/// Keys: 1/2/3 = run speed, R = retreat, [ ] = pick stage (next run), C = +5,000 coins, U = spend coins
/// on upgrades, F1-F4 = cycle a ship's stance, Shift+F1-F4 = cycle its target priority.
/// Shows the last error so a stalled start isn't silent. Uses the dev save slot (0).
/// </summary>
public class BattleTestOverlay : MonoBehaviour
{
    private const string SceneName = "BattleTest";

    private string lastError;
    private string lastRunEnd;
    private readonly StringBuilder sb = new();
    private GUIStyle style;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    private static void Bootstrap()
    {
        SceneManager.sceneLoaded -= OnSceneLoaded;
        SceneManager.sceneLoaded += OnSceneLoaded;
        OnSceneLoaded(SceneManager.GetActiveScene(), LoadSceneMode.Single);
    }

    private static void OnSceneLoaded(Scene scene, LoadSceneMode mode)
    {
        if (scene.name != SceneName || FindAnyObjectByType<BattleTestOverlay>() != null) return;
        new GameObject("[Dev] BattleTestOverlay").AddComponent<BattleTestOverlay>();
    }

    private void OnEnable() => Application.logMessageReceived += OnLog;
    private void OnDisable() => Application.logMessageReceived -= OnLog;

    private void OnLog(string message, string stackTrace, LogType type)
    {
        if (type == LogType.Exception || type == LogType.Error)
        {
            string firstFrame = stackTrace?.Split('\n')[0];
            lastError = $"{message}\n  at {firstFrame}";
        }
        if (message.StartsWith("[GameplayManager] Run ended")) lastRunEnd = message;
    }

    private void Update()
    {
        if (Input.GetKeyDown(KeyCode.Alpha1)) RunSpeed.Set(1);
        if (Input.GetKeyDown(KeyCode.Alpha2)) RunSpeed.Set(2);
        if (Input.GetKeyDown(KeyCode.Alpha3)) RunSpeed.Set(3);
        if (Input.GetKeyDown(KeyCode.R)) Gameplay()?.Retreat();

        var profile = ProfileService.Instance.Profile;
        if (profile == null) return;
        if (Input.GetKeyDown(KeyCode.LeftBracket)) StepStage(profile, -1);
        if (Input.GetKeyDown(KeyCode.RightBracket)) StepStage(profile, +1);
        if (Input.GetKeyDown(KeyCode.C)) profile.Wallet.AddCoins(5000);
        if (Input.GetKeyDown(KeyCode.U)) SpendOnUpgrades(profile);
        if (Input.GetKeyDown(KeyCode.D)) profile.Wallet.AddDrives(10);
        if (Input.GetKeyDown(KeyCode.P))
            foreach (var perk in profile.Perks)
                if (profile.TryUnlockPerk(perk.Id)) break;

        bool shift = Input.GetKey(KeyCode.LeftShift) || Input.GetKey(KeyCode.RightShift);
        var squad = profile.Squad;
        for (int i = 0; i < squad.Count && i < 4; i++)
        {
            if (!Input.GetKeyDown(KeyCode.F1 + i)) continue;
            string id = squad[i];
            if (shift) profile.SetPriority(id, (TargetPriority)(((int)profile.GetPriority(id) + 1) % 6));
            else profile.SetStance(id, (ShipStance)(((int)profile.GetStance(id) + 1) % 3));
        }
    }

    private static void StepStage(Profile profile, int dir)
    {
        int n = CampaignCatalog.StageNumber(profile.SelectedStageId) + dir;
        if (n >= 1 && n <= CampaignCatalog.StageCount) profile.SelectStage(CampaignCatalog.StageId(n));
    }

    /// <summary>Dev helper: buys the cheapest upgrade repeatedly until coins run out. Applies next run.</summary>
    private static void SpendOnUpgrades(Profile profile)
    {
        for (int guard = 0; guard < 500; guard++)
        {
            string bestId = null; Stat bestStat = Stat.Attack; long bestCost = long.MaxValue;
            foreach (var id in profile.Squad)
                foreach (Stat stat in System.Enum.GetValues(typeof(Stat)))
                {
                    long cost = profile.QuoteUpgrade(id, stat, 1).Cost;
                    if (cost < bestCost) { bestCost = cost; bestId = id; bestStat = stat; }
                }
            if (bestId == null || !profile.TryUpgrade(bestId, bestStat, 1)) break;
        }
    }

    private static IGameplayManager Gameplay() =>
        GameServices.Container != null ? ServiceLocator.TryGet<IGameplayManager>() : null;

    private void OnGUI()
    {
        style ??= new GUIStyle(GUI.skin.box)
        {
            alignment = TextAnchor.UpperLeft,
            fontSize = 14,
            richText = true,
            wordWrap = true,
        };

        sb.Clear();
        sb.AppendLine("<b>BATTLE TEST</b>  1/2/3 speed · R retreat · click = fire boost");
        sb.AppendLine("[ ] stage (next run) · C +5k coins · D +10 drives · U spend on upgrades · P buy next perk · F1-F4 stance · Shift+F1-F4 priority");

        var profile = ProfileService.Instance.Profile;
        if (profile != null)
        {
            string sel = profile.SelectedStageId;
            long rec = profile.Campaign.HasStage(sel) ? profile.Campaign.GetStage(sel).RecommendedPower : 0;
            var best = profile.BestSeconds(sel);
            sb.AppendLine($"<b>Profile</b> (dev slot): {profile.Coins:N0} coins · {profile.Drives} drives · power {profile.Power:N0}");
            sb.AppendLine($"Selected stage {sel} (rec. power {rec:N0}) · best {(best.HasValue ? RunRewardCollector.FormatTime(best.Value) : "--")} · cleared {profile.Data.clearedStageIds.Count}/10");
            var owned = new System.Collections.Generic.List<string>();
            foreach (var perk in profile.Perks) if (profile.IsPerkUnlocked(perk.Id)) owned.Add(perk.Name);
            sb.AppendLine($"Perks: {(owned.Count > 0 ? string.Join(", ", owned) : "none")} (next run)   In this run: {RunPerks.Active.Count}");
            var squad = profile.Squad;
            for (int i = 0; i < squad.Count; i++)
            {
                string id = squad[i];
                var st = profile.GetShipStats(id);
                string lead = id == profile.Leader ? " (leader)" : "";
                sb.AppendLine($"  F{i + 1} {id}{lead}: {profile.GetStance(id)} / {profile.GetPriority(id)} · ATK {st.Attack:F0} HP {st.Health:F0} DEF {st.Defense:F0} RATE x{st.FireRate:F2}");
            }
        }

        var initiator = GameInitiator.Instance;
        if (initiator == null) sb.AppendLine("GameInitiator: <color=red>missing</color>");
        else if (!initiator.isFinished) sb.AppendLine("GameInitiator: <color=yellow>loading...</color>");

        var gm = Gameplay();
        if (gm == null)
        {
            sb.AppendLine("GameplayManager: <color=yellow>not registered yet</color>");
        }
        else
        {
            var run = ServiceLocator.TryGet<RunRewardCollector>();
            string stage = run?.StageId ?? "none";
            sb.AppendLine($"<b>Run</b> stage {stage}   State: {gm.CurrentState}   Speed: {RunSpeed.Current}x");
            if (run != null && run.Stage != null)
                sb.AppendLine($"Time {RunRewardCollector.FormatTime(run.Seconds)} / par {RunRewardCollector.FormatTime(run.Stage.ParSeconds)} · +{run.Coins:N0} coins · {run.Kills} kills · +{run.DrivesOnOffer} drive on first clear");

            var waves = ServiceLocator.TryGet<IWaveManager>() as WaveManager;
            var wave = waves != null ? waves.CurrentWave : null;
            if (wave != null)
            {
                string boss = wave.Plan != null && wave.Plan.IsBossWave ? (wave.BossAlive ? "  <color=orange>BOSS alive</color>" : "  boss down") : "";
                int total = waves.GetWaveConfig()?.Count ?? 0;
                sb.AppendLine($"Wave {waves.waveIndex + 1}/{total}: {wave.GetKillCount()}/{wave.GetRequiredKills()} kills in {wave.Elapsed:F0}s   Breach in {waves.Breach.Remaining:F1}s{boss}");
            }
            if (run?.Result != null)
            {
                var r = run.Result;
                sb.AppendLine($"<color=lime>Paid: +{r.Coins:N0} coins, +{r.Drives} drives{(r.FirstClear ? " (first clear)" : "")}, time {RunRewardCollector.FormatTime(r.Seconds)}{(r.NewBestTime ? " NEW BEST" : "")}</color>");
            }

            var core = ServiceLocator.TryGet<OSCore>();
            if (core != null) sb.AppendLine($"OS HP: {core.CurrentHealth:F0}/{core.MaxHealth:F0}");

            var ships = ServiceLocator.TryGet<IFollowerManager>()?.GetShips();
            if (ships != null)
            {
                int alive = 0;
                foreach (var s in ships) if (s != null && !s.isDead) alive++;
                sb.AppendLine($"Ships: {alive}/{ships.Count} alive   Enemies: {ServiceLocator.TryGet<IEnemyManager>()?.ActiveEnemyCount ?? 0}");
            }

            var boost = ServiceLocator.TryGet<ClickBoostController>();
            if (boost != null) sb.AppendLine($"Fire boost: {boost.Multiplier:F2}x  (meter {boost.Meter:P0})");
        }

        if (lastRunEnd != null) sb.AppendLine($"<color=cyan>{lastRunEnd}</color>");
        if (lastError != null) sb.AppendLine($"<color=red>Last error: {lastError}</color>");

        GUI.Box(new Rect(10, 10, 640, 0.0f + style.CalcHeight(new GUIContent(sb.ToString()), 640)), sb.ToString(), style);
    }
}
