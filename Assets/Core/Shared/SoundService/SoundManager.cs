using System.Collections.Generic;
using Cysharp.Threading.Tasks;
using UnityEngine;

public class SoundManager : MonoBehaviour, ISoundService
{
    [SerializeField] private List<CategorizedSound> soundEntries = new List<CategorizedSound>();

    [Header("Music")]
    [Tooltip("Seconds a new music track takes to fade in.")]
    [SerializeField] private float musicFadeIn = 1.2f;

    private Dictionary<SoundCategory, Dictionary<SoundType, AudioClip>> categoryMap;
    private Dictionary<SoundCategory, AudioSource> categorySources;
    private Dictionary<SoundCategory, float> categoryVolumes;
    // Volume asked for by the last Play/PlayLoop call, before the category volume is applied.
    private Dictionary<SoundCategory, float> playVolumes;
    // Bumped whenever a fade starts or a source is restarted, so older fades stop touching it.
    private Dictionary<SoundCategory, int> fadeTokens;

    public void Initialize()
    {
        categorySources = new Dictionary<SoundCategory, AudioSource>();
        categoryVolumes = new Dictionary<SoundCategory, float>();
        playVolumes = new Dictionary<SoundCategory, float>();
        fadeTokens = new Dictionary<SoundCategory, int>();

        foreach (SoundCategory category in System.Enum.GetValues(typeof(SoundCategory)))
        {
            var source = gameObject.AddComponent<AudioSource>();
            source.playOnAwake = false;
            source.spatialBlend = 0f; // music and UI sounds are 2D

            if (category == SoundCategory.BGM)
                source.loop = true;

            categorySources[category] = source;
            categoryVolumes[category] = 1f;
            playVolumes[category] = 1f;
            fadeTokens[category] = 0;
        }

        BuildSoundMaps();
    }

    private void BuildSoundMaps()
    {
        categoryMap = new Dictionary<SoundCategory, Dictionary<SoundType, AudioClip>>();

        foreach (var entry in soundEntries)
        {
            if (!categoryMap.ContainsKey(entry.category))
                categoryMap[entry.category] = new Dictionary<SoundType, AudioClip>();

            categoryMap[entry.category][entry.soundType] = entry.clip;
        }
    }

    private bool TryGetClip(SoundCategory category, SoundType type, out AudioClip clip)
    {
        clip = null;

        if (categoryMap == null)
        {
            Debug.LogWarning("[SoundManager] Not initialized. Call Initialize() first.");
            return false;
        }

        if (categoryMap.TryGetValue(category, out var typeDict) &&
            typeDict.TryGetValue(type, out clip) && clip != null)
        {
            return true;
        }

        Debug.LogWarning($"[SoundManager] Clip not found: {category}/{type}");
        return false;
    }

    private AudioSource GetSource(SoundCategory category)
    {
        if (categorySources.TryGetValue(category, out var source))
            return source;

        Debug.LogWarning($"[SoundManager] No AudioSource for category: {category}");
        return null;
    }

    private float TargetVolume(SoundCategory category) => playVolumes[category] * categoryVolumes[category];

    private int NextFadeToken(SoundCategory category) => ++fadeTokens[category];

    /// <summary>
    /// Starts a music track. The same track already playing keeps going (only its volume changes),
    /// so moving between screens that share a track never restarts it. A new track fades in.
    /// </summary>
    private void PlayMusic(SoundCategory category, AudioClip clip, float volume)
    {
        var source = GetSource(category);
        if (source == null) return;

        playVolumes[category] = volume;

        if (source.isPlaying && source.clip == clip)
        {
            FadeTo(category, TargetVolume(category), 0.5f).Forget();
            return;
        }

        NextFadeToken(category);
        source.clip = clip;
        source.loop = true;
        source.volume = 0f;
        source.Play();
        FadeTo(category, TargetVolume(category), musicFadeIn).Forget();
    }

    /// <summary>Fades a category's source to a volume. Returns false if a newer fade or track took over.</summary>
    private async UniTask<bool> FadeTo(SoundCategory category, float target, float duration)
    {
        var source = GetSource(category);
        if (source == null) return false;

        int token = NextFadeToken(category);
        float start = source.volume;
        float elapsed = 0f;

        while (elapsed < duration)
        {
            // Unscaled time: fades keep working while the game is paused (timeScale 0).
            elapsed += Time.unscaledDeltaTime;
            await UniTask.Yield(PlayerLoopTiming.Update);
            if (source == null || fadeTokens[category] != token) return false;
            source.volume = Mathf.Lerp(start, target, elapsed / duration);
        }

        source.volume = target;
        return true;
    }

    #region ISoundService Implementation

    public void Play(SoundCategory category, SoundType type, float volume = 1f)
    {
        if (!TryGetClip(category, type, out var clip)) return;

        if (category == SoundCategory.BGM)
        {
            PlayMusic(category, clip, volume);
            return;
        }

        var source = GetSource(category);
        if (source == null) return;

        // One-shot for SFX and jingles, full control for Status
        if (category == SoundCategory.Status)
        {
            NextFadeToken(category);
            playVolumes[category] = volume;
            source.clip = clip;
            source.loop = false;
            source.volume = TargetVolume(category);
            source.Play();
        }
        else
        {
            source.PlayOneShot(clip, volume * categoryVolumes[category]);
        }
    }

    public void PlayLoop(SoundCategory category, SoundType type, float volume = 1f)
    {
        if (!TryGetClip(category, type, out var clip)) return;

        if (category == SoundCategory.BGM)
        {
            PlayMusic(category, clip, volume);
            return;
        }

        var source = GetSource(category);
        if (source == null) return;

        NextFadeToken(category);
        playVolumes[category] = volume;
        source.clip = clip;
        source.loop = true;
        source.volume = TargetVolume(category);
        source.Play();
    }

    public void Stop(SoundCategory category)
    {
        var source = GetSource(category);
        if (source == null) return;

        NextFadeToken(category);
        source.Stop();
        source.clip = null;
    }

    public void StopAll()
    {
        foreach (var category in categorySources.Keys)
        {
            Stop(category);
        }
    }

    public void Pause(SoundCategory category)
    {
        var source = GetSource(category);
        if (source == null) return;

        if (source.isPlaying)
        {
            source.Pause();
        }
    }

    public void Resume(SoundCategory category)
    {
        var source = GetSource(category);
        if (source == null) return;

        source.UnPause();
    }

    public void SetCategoryVolume(SoundCategory category, float volume)
    {
        categoryVolumes[category] = Mathf.Clamp01(volume);

        // Update the playing source, keeping the volume its track was started with
        if (categorySources.TryGetValue(category, out var source) && source.isPlaying)
        {
            NextFadeToken(category);
            source.volume = TargetVolume(category);
        }
    }

    public float GetCategoryVolume(SoundCategory category)
    {
        return categoryVolumes.TryGetValue(category, out var volume) ? volume : 1f;
    }

    public async UniTask FadeOut(SoundCategory category, float duration = 1f)
    {
        var source = GetSource(category);
        if (source == null || !source.isPlaying) return;

        // Stop only if no newer track or fade took over while this one ran
        if (await FadeTo(category, 0f, duration))
        {
            source.Stop();
            source.clip = null;
        }
    }

    public async UniTask PlayForDuration(SoundCategory category, SoundType type, float duration, float volume = 1f)
    {
        PlayLoop(category, type, volume);
        await UniTask.Delay((int)(duration * 1000));
        await FadeOut(category, 0.5f);
    }

    public bool IsPlaying(SoundCategory category)
    {
        var source = GetSource(category);
        return source != null && source.isPlaying;
    }

    #endregion
}
