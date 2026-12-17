using System.Runtime.CompilerServices;

// The real-game adapter (Assets/UI/IdleShellGame, in Assembly-CSharp because it talks to the game's
// services) reuses the shell's display text and formatting: StubCatalog names, Fmt, StubShellModel helpers.
[assembly: InternalsVisibleTo("Assembly-CSharp")]
