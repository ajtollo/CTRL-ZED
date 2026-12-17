using Cysharp.Threading.Tasks;
using UnityEngine;

/// <summary>
/// State for gameplay setup and initial animations.
/// </summary>
public class GameplayStartState : GameplayStateBase
{
    public GameplayStartState(GameplayManager manager) : base(manager) { }

    public override async UniTask Enter()
    {
        Debug.Log("[GameplayState] Entering Start State");

        if (!Manager.IsGameActive)
        {
            Manager.SetupLevelInternal();
        }

        var gameplayUI = ServiceLocator.Get<GameplayUIController>();
        if (gameplayUI != null)
        {
            await gameplayUI.StartStateUIAnimation();
        }

        Manager.IsGameActive = true;

        // Fully automatic: no start button needed, the next wave begins on its own.
        Manager.QueueAutoStart();
    }

    public override void Update()
    {
        // Wait for player to start wave
    }
}
