namespace CtrlZed.Logic.Save
{
    /// <summary>
    /// Turns a <see cref="SaveDataV2"/> into text and back. The Unity side implements this
    /// with JsonUtility; the logic assembly stays engine-free.
    /// </summary>
    public interface ISaveSerializer
    {
        string Serialize(SaveDataV2 data);

        /// <summary>Returns null if the text cannot be parsed.</summary>
        SaveDataV2 Deserialize(string text);
    }
}
