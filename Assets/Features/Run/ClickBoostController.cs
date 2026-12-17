using CtrlZed.Logic.Combat;
using UnityEngine;
using UnityEngine.EventSystems;

/// <summary>
/// Turns left clicks during a run into a squad fire-rate boost (see <see cref="ClickBoost"/>).
/// Clicks on UI elements don't count. Weapons read <see cref="FireRateBoost.Multiplier"/>.
/// Uses unscaled time so the boost feels the same at 1x/2x/3x run speed.
/// </summary>
public class ClickBoostController : MonoBehaviour
{
    [SerializeField] private float gainPerClick = 0.08f;
    [SerializeField] private float maxMultiplier = 2.5f;
    [SerializeField] private float decayDelay = 0.3f;
    [SerializeField] private float decayPerSecond = 0.6f;

    private ClickBoost boost;
    private IGameplayManager gameplayManager;

    public float Meter => boost != null ? (float)boost.Meter : 0f;
    public float Multiplier => FireRateBoost.Multiplier;

    public static ClickBoostController Create(Transform parent = null)
    {
        var go = new GameObject("ClickBoost");
        if (parent != null) go.transform.SetParent(parent, false);
        return go.AddComponent<ClickBoostController>();
    }

    private void Awake()
    {
        boost = new ClickBoost(new ClickBoostConfig
        {
            GainPerClick = gainPerClick,
            MaxMultiplier = maxMultiplier,
            DecayDelay = decayDelay,
            DecayPerSecond = decayPerSecond,
        });
        GameServices.Container.RegisterSingleton(this);
    }

    private void Update()
    {
        gameplayManager ??= ServiceLocator.TryGet<IGameplayManager>();
        bool playing = gameplayManager != null && gameplayManager.CurrentState == GameplayState.Playing;

        if (!playing)
        {
            boost.Reset();
        }
        else
        {
            if (Input.GetMouseButtonDown(0) && !IsPointerOverUI())
                boost.RegisterClick();
            boost.Tick(Time.unscaledDeltaTime);
        }

        FireRateBoost.Multiplier = (float)boost.Multiplier;
    }

    private static bool IsPointerOverUI() =>
        EventSystem.current != null && EventSystem.current.IsPointerOverGameObject();

    private void OnDestroy() => FireRateBoost.Multiplier = 1f;
}

/// <summary>Squad-wide fire-rate multiplier read by player weapons. 1 = normal.</summary>
public static class FireRateBoost
{
    public static float Multiplier { get; set; } = 1f;
}
