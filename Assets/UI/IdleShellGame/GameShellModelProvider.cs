using CtrlZed.UI.IdleShell;
using UnityEngine;

/// <summary>
/// Put on the idle shell's GameObject and assign to ShellController.modelProvider to run the shell on
/// the real game (<see cref="GameShellModel"/>: ProfileService saves and the game's economy).
/// Untick <see cref="useGameModel"/> (menu: CTRL-ZED ▸ Idle Shell ▸ Use Stand-in Model) to go back to
/// the stand-in <see cref="StubShellModel"/> with its own PlayerPrefs saves, e.g. to try UI changes
/// without touching real saves.
/// </summary>
public sealed class GameShellModelProvider : MonoBehaviour, IShellModelProvider
{
    [Tooltip("On: the real game (ProfileService saves, game economy). Off: the stand-in StubShellModel.")]
    public bool useGameModel = true;

    public IShellModel CreateModel() => useGameModel ? new GameShellModel() : null;   // null → StubShellModel
}
