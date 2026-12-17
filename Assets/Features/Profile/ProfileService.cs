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
/// Saves whenever the profile changes (once per frame at most), on pause and on quit.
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

    private bool dirty;

    public static string PathFor(int slot) => Path.Combine(Application.persistentDataPath, $"profile_slot{slot}.json");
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
        if (Profile != null) { Save(); Profile.Changed -= OnProfileChanged; }

        Profile = new Profile(Catalog, Read(slot));
        // Before the save below moves the last-save time: coins earned while away wait for the UI to collect.
        var offline = Profile.CheckOfflineEarnings(DateTime.UtcNow);
        if (offline != null) Debug.Log($"[ProfileService] Offline earnings waiting: {offline.Value.Coins} coins for {offline.Value.CappedTime}");
        Profile.Changed += OnProfileChanged;
        ActiveSlot = slot;
        GameServices.Container.RegisterSingleton(this);
        Debug.Log($"[ProfileService] Loaded slot {slot}: {Profile.Coins} coins, {Profile.Drives} drives, stage {Profile.SelectedStageId}, power {Profile.Power}");
        Save();
        Changed?.Invoke();
    }

    public bool HasSlot(int slot) => File.Exists(PathFor(slot)) || (slot > 0 && File.Exists(LegacyPathFor(slot)));

    /// <summary>Reads a slot without loading it (for slot pickers). Null if empty.</summary>
    public SaveDataV2 PeekSlot(int slot) => HasSlot(slot) ? Read(slot) : null;

    public void DeleteSlot(int slot)
    {
        if (slot == ActiveSlot) { Profile.Changed -= OnProfileChanged; Profile = null; ActiveSlot = -1; }
        if (File.Exists(PathFor(slot))) File.Delete(PathFor(slot));
    }

    public void Save()
    {
        dirty = false;
        if (Profile == null || ActiveSlot < 0) return;
        try
        {
            Profile.Data.lastSaveUtcTicks = DateTime.UtcNow.Ticks;
            string path = PathFor(ActiveSlot);
            string temp = path + ".tmp";
            File.WriteAllText(temp, JsonUtility.ToJson(Profile.Data, true));
            if (File.Exists(path)) File.Replace(temp, path, null);
            else File.Move(temp, path);
        }
        catch (Exception e)
        {
            Debug.LogError($"[ProfileService] Save failed: {e.Message}");
        }
    }

    private static SaveDataV2 Read(int slot)
    {
        string path = PathFor(slot);
        if (File.Exists(path))
        {
            try
            {
                var data = JsonUtility.FromJson<SaveDataV2>(File.ReadAllText(path));
                if (data != null) return data;
            }
            catch (Exception e)
            {
                Debug.LogError($"[ProfileService] Slot {slot} is unreadable ({e.Message}); keeping a copy and starting fresh.");
                File.Copy(path, path + ".corrupt", overwrite: true);
            }
        }
        else if (slot > 0 && File.Exists(LegacyPathFor(slot)))
        {
            Debug.Log($"[ProfileService] Migrating old save slot{slot}.json (coins only).");
            return SaveMigration.FromLegacyJson(File.ReadAllText(LegacyPathFor(slot)), DateTime.UtcNow);
        }
        return SaveDataV2.CreateNew(DateTime.UtcNow);
    }

    private void OnProfileChanged()
    {
        dirty = true;
        Changed?.Invoke();
    }

    private void LateUpdate()
    {
        if (dirty) Save();
    }

    private void OnApplicationPause(bool paused)
    {
        if (paused) Save();
    }

    private void OnApplicationQuit() => Save();
}
