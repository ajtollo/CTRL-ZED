using System.Collections.Generic;
using Cysharp.Threading.Tasks;

public interface ILevelManager
{
    LevelData activeLevel { get; set; }
    List<LevelData> allLevels { get; }

    UniTask Initialize();
    LevelData GetLevelByID(string id);
    List<LevelData> GetAllLevels();
    LevelData GetActiveLevel();

    /// <summary>
    /// Stage to play when none was selected: the first campaign level not yet cleared,
    /// or the first campaign level if all are cleared. Excludes the tutorial (levelID "0").
    /// </summary>
    LevelData GetDefaultLevel();
    UniTask LoadScene(GameState gameState);

    // Level unlock and completion
    bool IsLevelComplete(string levelID);
    bool IsLevelUnlocked(LevelData level);
    void MarkLevelComplete(string levelID);
    void LoadClearedLevels(List<string> clearedLevelIDs);
}
