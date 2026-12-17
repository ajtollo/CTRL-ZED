using System;
using System.IO;
using CtrlZed.Logic.Meta;
using CtrlZed.Logic.Save;
using UnityEngine;

/// <summary>
/// Owns the active save slot's <see cref="Profile"/> (coins, Drives, upgrades, unlocks, campaign,
/// best times, ship orders) and writes it to disk. Lives for the whole session (DontDestroyOnLoad).
///
/// Slots 1–3 are player slots (profile_slot{n}.json). Slot 0 is the dev sandbox used when a battle
/// scene is played directly in the editor. A player slot with no v2 file but an old slot{n}.json
/// is migrated: a fresh profile that keeps the old coins.
///
/// Saving:
///  - Important changes (purchases, unlocks, run payouts, settings) are written at the end of the frame.
///  - Routine changes (coin and Drive gains, e.g. every patrol kill) are written at most every
///    <see cref="RoutineSaveDelay"/> seconds, so patrol doesn't hit the disk on every kill.
///  - Always on load, on pause (app backgrounded) and on quit.
/// Each save goes to a temp file first and is then swapped in; the previous save is kept as
/// profile_slot{n}.json.bak and loaded if the main file is ever missing or unreadable.
/// </summary>
public class ProfileService : MonoBehaviour
{
    public const int DevSlot = 0;
    public const int SlotCount = 3;

    private static ProfileService instance;

    public static ProfileService Instance
    {
        get
        {
            if (instance == null)
            {
                var go = new GameObject("ProfileService");
                DontDestroyOnLoad(go);
                instance = go.AddComponent<ProfileService>();
            }
            return instance;
        }
    }

    /// <summary>Raised after any profile change or slot load.</summary>
    public event Action Changed;

    public GameCatalog Catalog { get; } = GameCatalog.CreateDefault();
    public Profile Profile { get; private set; }
    public int ActiveSlot { get; private set; } = -1;
    public bool IsLoaded => Profile != null;

    /// <summary>Longest a routine change (coin gain) waits before it's written, in real seconds.</summary>
    public const float RoutineSaveDelay = 5f;

    private bool dirty;
    private bool urgent;
    private float dirtySince;

    public static string PathFor(int slot) => Path.Combine(Application.persistentDataPath, $"profile_slot{slot}.json");
    public static string BackupPathFor(int slot) => PathFor(slot) + ".bak";
    private static string LegacyPathFor(int slot) => Path.Combine(Application.persistentDataPath, $"slot{slot}.json");

    /// <summary>Returns the loaded profile, loading the dev slot if none is loaded yet.</summary>
    public Profile EnsureLoaded()
    {
        if (Profile == null) LoadSlot(DevSlot);
        return Profile;
    }

    public void LoadSlot(int slot)
    {
        if (slot < 0 || slot > SlotCount) throw new ArgumentOutOfRangeException(nameof(slot));
        if (Profile != null) { Save(); Profile.Changed -= OnProfileChanged; Profile.ImportantChanged -= OnImportantChange; }

        Profile = new Profile(Catalog, Read(slot));
        // Before the save below moves the last-save time: coins earned while away wait for the UI to collect.
        var offline = Profile.CheckOfflineEarnings(DateTime.UtcNow);
        if (offline != null) Debug.Log($"[ProfileService] Offline earnings waiting: {offline.Value.Coins} coins for {offline.Value.CappedTime}");
        Profile.Changed += OnProfileChanged;
        Profile.ImportantChanged += OnImportantChange;
        ActiveSlot = slot;
        GameServices.Container.RegisterSingleton(this);
        Debug.Log($"[ProfileService] Loaded slot {slot}: {Profile.Coins} coins, {Profile.Drives} drives, stage {Profile.SelectedStageId}, power {Profile.Power}");
        Save();
        Changed?.Invoke();
    }

    public bool HasSlot(int slot) => File.Exists(PathFor(slot)) || File.Exists(BackupPathFor(slot)) || (slot > 0 && File.Exists(LegacyPathFor(slot)));

    /// <summary>Reads a slot without loading it (for slot pickers). Null if empty.</summary>
    public SaveDataV2 PeekSlot(int slot) => HasSlot(slot) ? Read(slot) : null;

    public void DeleteSlot(int slot)
    {
        if (slot == ActiveSlot)
        {
            Profile.Changed -= OnProfileChanged;
            Profile.ImportantChanged -= OnImportantChange;
            Profile = null;
            ActiveSlot = -1;
            dirty = urgent = false;
        }
        foreach (var file in new[] { PathFor(slot), BackupPathFor(slot), PathFor(slot) + ".tmp" })
            if (File.Exists(file)) File.Delete(file);
    }

    public void Save()
    {
        dirty = false;
        urgent = false;
        if (Profile == null || ActiveSlot < 0) return;
        try
        {
            Profile.Data.lastSaveUtcTicks = DateTime.UtcNow.Ticks;
            string path = PathFor(ActiveSlot);
            string temp = path + ".tmp";
            File.WriteAllText(temp, JsonUtility.ToJson(Profile.Data, true));
            // Swap in the new save; the old one becomes the backup.
            if (File.Exists(path)) File.Replace(temp, path, BackupPathFor(ActiveSlot));
            else File.Move(temp, path);
        }
        catch (Exception e)
        {
            Debug.LogError($"[ProfileService] Save failed: {e.Message}");
        }
    }

    private SaveDataV2 Read(int slot)
    {
        string path = PathFor(slot);
        if (File.Exists(path))
        {
            if (TryParse(path, out var data, out string error)) return data;

            // Keep the bad file for inspection and move it out of the way, so the next save doesn't
            // turn it into the backup.
            Debug.LogError($"[ProfileService] Slot {slot} save is unreadable ({error}); kept as {Path.GetFileName(path)}.corrupt.");
            File.Copy(path, path + ".corrupt", overwrite: true);
            File.Delete(path);
        }

        string backup = BackupPathFor(slot);
        if (File.Exists(backup))
        {
            if (TryParse(backup, out var data, out string error))
            {
                Debug.LogWarning($"[ProfileService] Slot {slot}: loaded the backup save (the previous save before the last one).");
                return data;
            }
            Debug.LogError($"[ProfileService] Slot {slot} backup is unreadable too ({error}).");
        }

        if (slot > 0 && File.Exists(LegacyPathFor(slot)))
        {
            Debug.Log($"[ProfileService] Migrating old save slot{slot}.json (coins only).");
            return SaveMigration.FromLegacyJson(File.ReadAllText(LegacyPathFor(slot)), DateTime.UtcNow);
        }
        return Profile.NewSave(Catalog, DateTime.UtcNow);
    }

    private static bool TryParse(string path, out SaveDataV2 data, out string error)
    {
        data = null;
        error = null;
        try
        {
            string json = File.ReadAllText(path);
            if (string.IsNullOrWhiteSpace(json)) { error = "file is empty"; return false; }
            data = JsonUtility.FromJson<SaveDataV2>(json);
            if (data == null) { error = "no data"; return false; }
            return true;
        }
        catch (Exception e)
        {
            error = e.Message;
            return false;
        }
    }

    private void OnProfileChanged()
    {
        if (!dirty) dirtySince = Time.unscaledTime;
        dirty = true;
        Changed?.Invoke();
    }

    private void OnImportantChange() => urgent = true;

    private void LateUpdate()
    {
        if (dirty && (urgent || Time.unscaledTime - dirtySince >= RoutineSaveDelay)) Save();
    }

    private void OnApplicationPause(bool paused)
    {
        if (paused) Save();
    }

    private void OnApplicationQuit() => Save();
}
