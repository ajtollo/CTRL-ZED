using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UIElements;

namespace CtrlZed.UI.IdleShell
{
    /// <summary>
    /// Sound effects for the Idle Shell: button clicks and UI actions, plus the arena battle
    /// (shots, kills, hits, skills). Combat sounds are rate-limited per kind, so a 3× run with
    /// many shots per frame stays readable, and play quieter during the hub patrol.
    /// </summary>
    public sealed class ShellSfx : MonoBehaviour
    {
        public enum Ui { Click, Tab, Deploy, Retreat, OpenMenu, CloseMenu, Purchase, Denied, Collect, StartGame, Speed, Popup, Warning }

        [Header("UI")]
        [SerializeField] private AudioClip click;
        [SerializeField] private AudioClip tab;
        [SerializeField] private AudioClip deploy;
        [SerializeField] private AudioClip retreat;
        [SerializeField] private AudioClip openMenu;
        [SerializeField] private AudioClip closeMenu;
        [SerializeField] private AudioClip purchase;
        [SerializeField] private AudioClip denied;
        [SerializeField] private AudioClip collect;
        [SerializeField] private AudioClip startGame;
        [SerializeField] private AudioClip speed;
        [SerializeField] private AudioClip popup;
        [SerializeField] private AudioClip warning;

        [Header("Combat")]
        [SerializeField] private AudioClip shot;
        [SerializeField] private AudioClip enemyKilled;
        [SerializeField] private AudioClip shipHit;
        [SerializeField] private AudioClip shipDown;
        [SerializeField] private AudioClip coreHit;
        [SerializeField] private AudioClip skillCast;

        [Header("Mix")]
        [Range(0f, 1f)] [SerializeField] private float uiVolume = 0.8f;
        [Range(0f, 1f)] [SerializeField] private float combatVolume = 0.6f;
        [Tooltip("Combat volume multiplier for the hub patrol battle playing behind the menus.")]
        [Range(0f, 1f)] [SerializeField] private float patrolVolume = 0.3f;

        private const int Voices = 10;
        private AudioSource[] _voices;
        private int _next;
        private readonly Dictionary<RunFx.Kind, float> _cooldown = new Dictionary<RunFx.Kind, float>();
        private bool _pendingClick;
        private Ui? _pendingUi;

        private void Awake() => EnsureVoices();

        private void EnsureVoices()
        {
            if (_voices != null) return;
            _voices = new AudioSource[Voices];
            for (int i = 0; i < Voices; i++)
            {
                AudioSource s = gameObject.AddComponent<AudioSource>();
                s.playOnAwake = false;
                s.loop = false;
                s.spatialBlend = 0f;
                _voices[i] = s;
            }
        }

        // ---------------------------------------------------------------- UI

        /// <summary>Plays a click for every enabled button pressed under <paramref name="root"/>.</summary>
        public void Attach(VisualElement root)
        {
            root.RegisterCallback<ClickEvent>(e =>
            {
                for (var el = e.target as VisualElement; el != null; el = el.parent)
                {
                    if (el is Button b)
                    {
                        if (b.enabledInHierarchy) _pendingClick = true;
                        return;
                    }
                    if (el == root) return;
                }
            }, TrickleDown.TrickleDown);
        }

        /// <summary>
        /// A UI action sound. Played at the end of the frame, in place of the generic click of the
        /// button that triggered it (hotkeys use the same call, so they sound the same as clicks).
        /// </summary>
        public void Play(Ui sound)
        {
            // The first specific sound of a frame wins; a later "Denied" still overrides (it explains a failed press).
            if (_pendingUi == null || sound == Ui.Denied) _pendingUi = sound;
        }

        private void LateUpdate()
        {
            if (_pendingUi is Ui ui) PlayUi(ui);
            else if (_pendingClick) PlayUi(Ui.Click);
            _pendingUi = null;
            _pendingClick = false;
        }

        private void PlayUi(Ui sound)
        {
            switch (sound)
            {
                case Ui.Click: Voice(click, 0.9f); break;
                case Ui.Tab: Voice(tab, 0.55f); break;
                case Ui.Deploy: Voice(deploy, 0.6f); break;
                case Ui.Retreat: Voice(retreat, 0.7f); break;
                case Ui.OpenMenu: Voice(openMenu, 1f); break;
                case Ui.CloseMenu: Voice(closeMenu, 0.9f); break;
                case Ui.Purchase: Voice(purchase, 0.4f, Random.Range(0.97f, 1.03f)); break;
                case Ui.Denied: Voice(denied, 0.9f); break;
                case Ui.Collect: Voice(collect, 0.5f); break;
                case Ui.StartGame: Voice(startGame, 1f); break;
                case Ui.Speed: Voice(speed, 1f); break;
                case Ui.Popup: Voice(popup, 0.8f); break;
                case Ui.Warning: Voice(warning, 0.7f); break;
            }

            void Voice(AudioClip clip, float gain, float pitch = 1f) => PlayClip(clip, uiVolume * gain, pitch);
        }

        // ---------------------------------------------------------------- combat

        /// <summary>Sounds for one frame of battle effects. <paramref name="patrol"/> = the quieter hub battle.</summary>
        public void PlayFx(List<RunFx> fx, bool patrol)
        {
            if (fx == null || fx.Count == 0) return;
            float vol = combatVolume * (patrol ? patrolVolume : 1f);
            foreach (RunFx f in fx)
            {
                switch (f.Type)
                {
                    case RunFx.Kind.ShipShot: Combat(f.Type, shot, 0.45f, 0.06f, 0.08f); break;
                    case RunFx.Kind.EnemyKilled: Combat(f.Type, enemyKilled, 0.7f, 0.05f, 0.1f); break;
                    case RunFx.Kind.ShipHit: Combat(f.Type, shipHit, 0.6f, 0.09f, 0.1f); break;
                    case RunFx.Kind.ShipDown: Combat(f.Type, shipDown, 0.9f, 0.1f, 0f); break;
                    case RunFx.Kind.CoreHit: Combat(f.Type, coreHit, 0.8f, 0.18f, 0.04f); break;
                    case RunFx.Kind.SkillCast: Combat(f.Type, skillCast, 0.7f, 0.08f, 0f); break;
                    case RunFx.Kind.PatrolReset: PlayClip(warning, uiVolume * 0.7f, 1f); break;
                }
            }

            void Combat(RunFx.Kind kind, AudioClip clip, float gain, float minGap, float pitchJitter)
            {
                float now = Time.unscaledTime;
                if (_cooldown.TryGetValue(kind, out float until) && now < until) return;
                _cooldown[kind] = now + minGap;
                PlayClip(clip, vol * gain, 1f + Random.Range(-pitchJitter, pitchJitter));
            }
        }

        // ---------------------------------------------------------------- voices

        /// <summary>Settings volume (master × sound FX, 0–1) on top of the levels set in the Inspector.</summary>
        public float Gain { get; set; } = 1f;

        private void PlayClip(AudioClip clip, float volume, float pitch)
        {
            volume *= Gain;
            if (clip == null || volume <= 0f) return;
            EnsureVoices();
            // Prefer a free voice; otherwise steal the next one in turn.
            AudioSource s = null;
            for (int i = 0; i < Voices && s == null; i++)
            {
                AudioSource v = _voices[(_next + i) % Voices];
                if (!v.isPlaying) s = v;
            }
            if (s == null) s = _voices[_next];
            _next = (_next + 1) % Voices;

            s.Stop();
            s.clip = clip;
            s.volume = volume;
            s.pitch = pitch;
            s.Play();
        }
    }
}
