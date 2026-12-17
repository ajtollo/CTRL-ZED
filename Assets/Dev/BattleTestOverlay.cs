using System.Text;
using UnityEngine;
using UnityEngine.SceneManagement;

/// <summary>
/// DEV ONLY. Plain-text debug readout for the BattleTest sandbox scene, so a run can be watched
/// without the real game UI. Spawns itself only in a scene named "BattleTest".
/// Keys: 1/2/3 = run speed, R = retreat. Shows the last error so a stalled start isn't silent.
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
        sb.AppendLine("<b>BATTLE TEST</b>  (1/2/3 speed, R retreat, click = fire boost)");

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
            var level = ServiceLocator.TryGet<ILevelManager>()?.activeLevel;
            sb.AppendLine($"Level: {level?.levelName ?? "none"}   State: {gm.CurrentState}   Speed: {RunSpeed.Current}x");

            var waves = ServiceLocator.TryGet<IWaveManager>() as WaveManager;
            var wave = waves != null ? waves.CurrentWave : null;
            if (wave != null)
                sb.AppendLine($"Wave {waves.waveIndex + 1}: {wave.GetKillCount()}/{wave.GetRequiredKills()} kills   Breach in {waves.Breach.Remaining:F1}s");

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

        GUI.Box(new Rect(10, 10, 520, 0.0f + style.CalcHeight(new GUIContent(sb.ToString()), 520)), sb.ToString(), style);
    }
}
