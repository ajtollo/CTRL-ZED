namespace CtrlZed.UI.IdleShell
{
    /// <summary>
    /// Put a MonoBehaviour implementing this on the shell's GameObject (or assign it to
    /// ShellController.modelProvider) to feed the UI from real game services.
    /// Without one, the shell runs on <see cref="StubShellModel"/>.
    /// </summary>
    public interface IShellModelProvider
    {
        IShellModel CreateModel();
    }
}
