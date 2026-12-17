using UnityEngine;

/// <summary>
/// Run speed for the auto-battler (1x / 2x / 3x) via Time.timeScale.
/// GameplayManager resets it to 1x when a run ends and when the gameplay scene unloads.
/// </summary>
public static class RunSpeed
{
    public static readonly float[] Steps = { 1f, 2f, 3f };

    public static float Current { get; private set; } = 1f;

    /// <summary>Sets the speed, clamped to 1..3.</summary>
    public static void Set(float speed)
    {
        Current = Mathf.Clamp(speed, Steps[0], Steps[Steps.Length - 1]);
        Time.timeScale = Current;
    }

    /// <summary>Moves to the next step, wrapping 3x back to 1x. Returns the new speed.</summary>
    public static float Cycle()
    {
        int i = System.Array.IndexOf(Steps, Current);
        Set(Steps[(i + 1) % Steps.Length]);
        return Current;
    }

    public static void Reset() => Set(1f);
}
