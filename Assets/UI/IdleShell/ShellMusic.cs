using UnityEngine;

namespace CtrlZed.UI.IdleShell
{
    /// <summary>
    /// Background music for the idle shell. ShellController tells it which screen is showing
    /// (start, hub, battle, boss) and when a run ends; it crossfades between looping tracks and
    /// plays the clear / fail jingles. Uses unscaled time, so battle speed and pause don't affect fades.
    /// </summary>
    public sealed class ShellMusic : MonoBehaviour
    {
        public enum Track { None, Title, Hub, Battle, Boss }

        [Header("Loops")]
        [SerializeField] private AudioClip title;
        [SerializeField] private AudioClip hub;
        [SerializeField] private AudioClip battle;
        [SerializeField] private AudioClip boss;

        [Header("Jingles")]
        [SerializeField] private AudioClip stageClear;
        [SerializeField] private AudioClip runFailed;

        [Header("Mix")]
        [Range(0f, 1f)] [SerializeField] private float musicVolume = 0.8f;
        [Range(0f, 1f)] [SerializeField] private float jingleVolume = 0.9f;
        [Tooltip("Seconds for one track to fade into the next.")]
        [SerializeField] private float crossfade = 1.2f;

        private AudioSource _a, _b, _jingle;
        private AudioSource _current;        // the source fading in / playing
        private float _fadeSpeed;            // volume units per second
        private Track _track = Track.None;

        public Track Current => _track;

        private float _gain = 1f;
        private bool _snap;

        /// <summary>Settings volume (master × music, 0–1) on top of the levels set in the Inspector.</summary>
        public float Gain
        {
            get => _gain;
            set
            {
                float v = Mathf.Clamp01(value);
                if (Mathf.Approximately(v, _gain)) return;
                _gain = v;
                _snap = true;   // a slider moved: jump to the new level instead of fading
            }
        }

        private float Target => musicVolume * _gain;

        private void Awake() => EnsureSources();

        // ShellController can call in from its OnEnable before this Awake has run, so create on first use.
        private void EnsureSources()
        {
            if (_a != null) return;
            EnsureSingleListener();
            _a = MakeSource(loop: true);
            _b = MakeSource(loop: true);
            _jingle = MakeSource(loop: false);
            _jingle.volume = 1f;   // one-shots are scaled by the source volume; jingleVolume sets the level
            _current = _a;
        }

        /// <summary>
        /// Unity plays nothing without an AudioListener, and warns when there are several.
        /// Keeps exactly one enabled: the main camera's if it has one, otherwise the first found;
        /// if the scene has none, adds one to the main camera (or to this object).
        /// </summary>
        private void EnsureSingleListener()
        {
            AudioListener[] listeners = FindObjectsByType<AudioListener>(FindObjectsInactive.Exclude);
            Camera main = Camera.main;
            AudioListener keep = null;
            foreach (AudioListener l in listeners)
                if (l.enabled && main != null && l.gameObject == main.gameObject) { keep = l; break; }
            if (keep == null)
                foreach (AudioListener l in listeners)
                    if (l.enabled) { keep = l; break; }
            if (keep == null)
            {
                GameObject host = main != null ? main.gameObject : gameObject;
                keep = host.GetComponent<AudioListener>();
                if (keep == null) keep = host.AddComponent<AudioListener>();
                keep.enabled = true;
            }
            foreach (AudioListener l in listeners)
                if (l != keep && l.enabled) l.enabled = false;
        }

        private AudioSource MakeSource(bool loop)
        {
            var s = gameObject.AddComponent<AudioSource>();
            s.playOnAwake = false;
            s.loop = loop;
            s.spatialBlend = 0f;
            s.volume = 0f;
            return s;
        }

        /// <summary>Switches to a loop. Asking for the track already playing does nothing.</summary>
        public void Play(Track track)
        {
            if (track == _track) return;
            EnsureSources();
            _track = track;

            AudioClip clip = ClipFor(track);
            AudioSource next = _current == _a ? _b : _a;
            _current = next;
            _fadeSpeed = 1f / Mathf.Max(0.01f, crossfade);
            if (clip == null)
            {
                next.Stop();
                return;
            }
            next.clip = clip;
            next.volume = 0f;
            next.time = 0f;
            next.Play();
        }

        /// <summary>Fades the music out and plays the result jingle (none for a retreat).</summary>
        public void PlayRunEnd(RunEndReason reason)
        {
            EnsureSources();
            Play(Track.None);
            AudioClip clip = reason == RunEndReason.Victory ? stageClear
                           : reason == RunEndReason.Defeat ? runFailed
                           : null;
            if (clip != null) _jingle.PlayOneShot(clip, jingleVolume * _gain);
        }

        private AudioClip ClipFor(Track track)
        {
            switch (track)
            {
                case Track.Title: return title;
                case Track.Hub: return hub;
                case Track.Battle: return battle;
                case Track.Boss: return boss;
                default: return null;
            }
        }

        private void Update()
        {
            if (_a == null) return;
            float step = _fadeSpeed * Time.unscaledDeltaTime;
            AudioSource other = _current == _a ? _b : _a;

            if (_current.isPlaying)
            {
                if (_snap && !other.isPlaying) _current.volume = Target;
                else _current.volume = Mathf.MoveTowards(_current.volume, Target, step * Mathf.Max(Target, 0.01f));
            }
            _snap = false;

            if (other.isPlaying)
            {
                other.volume = Mathf.MoveTowards(other.volume, 0f, step * Mathf.Max(musicVolume, 0.01f));
                if (other.volume <= 0f) other.Stop();
            }
        }
    }
}
