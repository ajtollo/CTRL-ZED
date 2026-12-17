using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UIElements;

namespace CtrlZed.UI.IdleShell
{
    /// <summary>
    /// Draws the arena inside the shell: the OS core, the squad, enemies and hit effects.
    /// While idle the squad patrols around the core; during a run it mirrors <see cref="RunView"/>.
    /// When the real battle scene renders behind the UI, hide this layer and keep the HUD.
    /// </summary>
    internal sealed class ArenaView
    {
        private const float ShipSize = 88f;

        private readonly VisualElement _layer;
        private readonly VisualElement _ring;
        private readonly VisualElement _core;
        private readonly Label _coreLabel;
        private readonly VisualElement _actors;
        private readonly VisualElement _fxLayer;
        private readonly Dictionary<ShipClass, VisualElement> _ships = new Dictionary<ShipClass, VisualElement>();
        private readonly Dictionary<ShipClass, Vector2> _shipPos = new Dictionary<ShipClass, Vector2>();
        private readonly Dictionary<int, VisualElement> _enemies = new Dictionary<int, VisualElement>();
        private readonly HashSet<int> _seen = new HashSet<int>();
        private readonly Dictionary<int, VisualElement> _shots = new Dictionary<int, VisualElement>();
        private readonly List<int> _goneShots = new List<int>();
        private float _time;
        private float _dmgTextCooldown;

        public ArenaView(VisualElement layer)
        {
            _layer = layer;
            _ring = Ui.El("orbit-ring");
            _ring.pickingMode = PickingMode.Ignore;
            _core = Ui.El("core");
            _core.Add(Ui.El("core__inner"));
            _core.pickingMode = PickingMode.Ignore;
            _coreLabel = Ui.Text("OS · HP 0", "core-label");
            _actors = Ui.El("fill");
            _actors.pickingMode = PickingMode.Ignore;
            _fxLayer = Ui.El("fill");
            _fxLayer.pickingMode = PickingMode.Ignore;
            _layer.Add(_ring);
            _layer.Add(_core);
            _layer.Add(_coreLabel);
            _layer.Add(_actors);
            _layer.Add(_fxLayer);

            foreach (ShipClass c in new[] { ShipClass.Defender, ShipClass.Enforcer, ShipClass.Analyst, ShipClass.Hacker })
            {
                VisualElement token = Ui.El("ship-token", "ship-token--" + Fmt.ClassKey(c));
                VisualElement art = Ui.El("ship-token__art", "ship--" + Fmt.ClassKey(c));
                token.Add(art);
                token.Add(Ui.Text("LEADER", "pill", "pill--amber", "ship-token__tag"));
                token.pickingMode = PickingMode.Ignore;
                _actors.Add(token);
                _ships[c] = token;
                UiTween.Bob(art, 5f, 1.6f, (int)c * 0.35f);
            }
            UiTween.Pulse(_core, 0.05f, 1.4f);
        }

        private float Width => Safe(_layer.resolvedStyle.width);
        private float Height => Safe(_layer.resolvedStyle.height);

        private static float Safe(float v) => float.IsNaN(v) || v < 1f ? 1f : v;
        private Vector2 Center => new Vector2(Width * 0.5f, Height * 0.5f + 8f);
        private Vector2 Scale => new Vector2(Width * 0.42f, Height * 0.40f);

        private Vector2 ToPx(float x, float y) => Center + new Vector2(x * Scale.x, y * Scale.y);

        // Run space: ships fight within ~0.45 of the core, enemies spawn at 1.2. Map the ship
        // zone onto the orbit ring and stretch the rest so spawns land just inside the arena edge.
        private const float RunShipZone = 0.45f, RunSpawn = 1.2f;
        private const float ArenaShipRing = 0.72f, ArenaEdge = 1.12f;

        private Vector2 RunToArena(float x, float y)
        {
            var v = new Vector2(x, y);
            float r = v.magnitude;
            if (r < 0.0001f) return v;
            float mapped = r <= RunShipZone
                ? r * (ArenaShipRing / RunShipZone)
                : ArenaShipRing + (r - RunShipZone) / (RunSpawn - RunShipZone) * (ArenaEdge - ArenaShipRing);
            return v * (mapped / r);
        }

        private Vector2 RunToPx(float x, float y)
        {
            Vector2 a = RunToArena(x, y);
            return ToPx(a.x, a.y);
        }

        /// <summary>Squad patrolling the core while the player is in the hub.</summary>
        public void UpdateIdle(float dt, IReadOnlyList<ClassView> classes, LeaderMode mode, long osMaxHp)
        {
            _time += dt;
            LayoutCore();
            _coreLabel.text = $"OS · HP {Fmt.Number(osMaxHp)}";
            ClearEnemies();

            int unlockedCount = 0;
            ClassView nextLocked = null;
            foreach (ClassView c in classes)
            {
                if (c.Unlocked) unlockedCount++;
                else if (nextLocked == null || c.UnlockCostDrives < nextLocked.UnlockCostDrives) nextLocked = c;
            }

            int index = 0;
            foreach (ClassView c in classes)
            {
                VisualElement token = _ships[c.Class];
                Ui.Show(token, c.Unlocked || c == nextLocked);   // only the next ship to unlock waits in its slot
                token.EnableInClassList("ship-token--locked", !c.Unlocked);
                token.EnableInClassList("ship-token--down", false);
                token.Q(className: "ship-token__tag").EnableInClassList("hidden", !c.IsLeader);

                Vector2 target;
                if (!c.Unlocked)
                {
                    target = new Vector2(0f, 0.95f);   // parked below the core, waiting to be unlocked
                }
                else
                {
                    float spin = mode == LeaderMode.HoldCenter ? 0f : _time * 0.25f;
                    float angle = -Mathf.PI * 0.5f + index * (Mathf.PI * 2f / Mathf.Max(1, unlockedCount)) + spin;
                    float radius = mode == LeaderMode.HoldCenter ? 0.62f : 0.78f;
                    target = new Vector2(Mathf.Cos(angle) * radius, Mathf.Sin(angle) * radius);
                    index++;
                }
                MoveShip(c.Class, target, dt, 6f);
            }
        }

        /// <summary>Mirrors the run: ships, enemies, effects.</summary>
        public void UpdateRun(float dt, RunView run, IReadOnlyList<ClassView> classes, List<RunFx> fx)
        {
            _time += dt;
            _dmgTextCooldown -= dt;
            LayoutCore();
            _coreLabel.text = $"OS · {Fmt.Number(run.OsHp)} / {Fmt.Number(run.OsMaxHp)}";

            foreach (ClassView c in classes)
            {
                VisualElement token = _ships[c.Class];
                RunShipView ship = run.Ships.Find(s => s.Class == c.Class);
                Ui.Show(token, ship != null);
                if (ship == null) continue;
                token.EnableInClassList("ship-token--locked", false);
                token.EnableInClassList("ship-token--down", ship.Down);
                token.Q(className: "ship-token__tag").EnableInClassList("hidden", !c.IsLeader);
                MoveShip(c.Class, RunToArena(ship.X, ship.Y), dt, 12f);
            }

            // Enemies: add new, move existing, burst the ones that are gone.
            _seen.Clear();
            foreach (RunEnemyView e in run.Enemies)
            {
                _seen.Add(e.Id);
                if (!_enemies.TryGetValue(e.Id, out VisualElement el))
                {
                    el = Ui.El("enemy", "enemy--" + e.EnemyClass);
                    if (e.IsBoss) el.AddToClassList("enemy--big");
                    VisualElement hp = Ui.Bar("bar__fill--red", light: false);
                    hp.AddToClassList("enemy__hp");
                    el.Add(hp);
                    el.pickingMode = PickingMode.Ignore;
                    _actors.Add(el);
                    _enemies[e.Id] = el;
                    UiTween.Pop(el, 0f, 0.3f, 0.3f);
                }
                float size = e.IsBoss ? 96f : 46f;
                Vector2 p = RunToPx(e.X, e.Y);
                el.style.left = p.x - size * 0.5f;
                el.style.top = p.y - size * 0.5f;
                UiTween.Fill(el.Q(className: "bar"), e.Hp01, instant: true);
            }
            var gone = new List<int>();
            foreach (KeyValuePair<int, VisualElement> pair in _enemies)
                if (!_seen.Contains(pair.Key)) gone.Add(pair.Key);
            foreach (int id in gone)
            {
                UiTween.Burst(_enemies[id]);
                _enemies.Remove(id);
            }

            UpdateShots(run);
            foreach (RunFx f in fx) PlayFx(f, run);
        }

        /// <summary>Enemy projectiles: add new, move existing, drop the ones that hit or expired.</summary>
        private void UpdateShots(RunView run)
        {
            _seen.Clear();
            foreach (RunShotView shot in run.Shots)
            {
                _seen.Add(shot.Id);
                if (!_shots.TryGetValue(shot.Id, out VisualElement el))
                {
                    el = Ui.El("enemy-shot");
                    if (shot.Siege) el.AddToClassList("enemy-shot--siege");
                    el.pickingMode = PickingMode.Ignore;
                    _fxLayer.Add(el);
                    _shots[shot.Id] = el;
                }
                float size = shot.Siege ? 14f : 10f;
                Vector2 p = RunToPx(shot.X, shot.Y);
                el.style.left = p.x - size * 0.5f;
                el.style.top = p.y - size * 0.5f;
            }
            _goneShots.Clear();
            foreach (KeyValuePair<int, VisualElement> pair in _shots)
                if (!_seen.Contains(pair.Key)) _goneShots.Add(pair.Key);
            foreach (int id in _goneShots)
            {
                _shots[id].RemoveFromHierarchy();
                _shots.Remove(id);
            }
        }

        /// <summary>Idle coin pickups while in the hub.</summary>
        public void PlayIdleFx(List<RunFx> fx)
        {
            foreach (RunFx f in fx)
                if (f.Type == RunFx.Kind.EnemyKilled) FloatText($"+{Fmt.Number(f.Amount)}", ToPx(f.X, f.Y), "float-text");
        }

        public void ClearEnemies()
        {
            foreach (VisualElement shot in _shots.Values) shot.RemoveFromHierarchy();
            _shots.Clear();
            if (_enemies.Count == 0) return;
            foreach (VisualElement e in _enemies.Values)
            {
                UiTween.KillAll(e);
                e.RemoveFromHierarchy();
            }
            _enemies.Clear();
        }

        private void PlayFx(RunFx f, RunView run)
        {
            switch (f.Type)
            {
                case RunFx.Kind.ShipShot:
                    Laser(_shipPos.TryGetValue(f.Ship, out Vector2 from) ? from : Center, RunToPx(f.X, f.Y), f.Ship);
                    if (_dmgTextCooldown <= 0f)
                    {
                        _dmgTextCooldown = 0.12f;
                        FloatText(Fmt.Number(f.Amount), RunToPx(f.X, f.Y) + new Vector2(Random.Range(-10f, 10f), -20f), "float-text", "float-text--dmg");
                    }
                    break;
                case RunFx.Kind.EnemyKilled:
                    if (f.Amount > 0) FloatText($"+{Fmt.Number(f.Amount)}", RunToPx(f.X, f.Y), "float-text");
                    break;
                case RunFx.Kind.CoreHit:
                    UiTween.ScreenShake(_core, 6f, 0.3f);
                    _core.AddToClassList("core--hit");
                    _core.schedule.Execute(() => _core.RemoveFromClassList("core--hit")).StartingIn(180);
                    FloatText($"-{Fmt.Number(f.Amount)}", Center + new Vector2(-14f, -90f), "float-text", "float-text--dmg");
                    break;
                case RunFx.Kind.SkillCast:
                    if (_shipPos.TryGetValue(f.Ship, out Vector2 at))
                        FloatText(f.Text, at + new Vector2(-30f, -70f), "float-text", "float-text--skill");
                    if (_ships.TryGetValue(f.Ship, out VisualElement token)) UiTween.Punch(token, 0.18f, 0.35f);
                    break;
                case RunFx.Kind.ShipHit:
                    if (_shipPos.TryGetValue(f.Ship, out Vector2 hitAt))
                        FloatText($"-{Fmt.Number(f.Amount)}", hitAt + new Vector2(18f, -46f), "float-text", "float-text--hurt");
                    if (_ships.TryGetValue(f.Ship, out VisualElement hit))
                    {
                        UiTween.ScreenShake(hit, 4f, 0.2f);
                        hit.AddToClassList("ship-token--hit");
                        hit.schedule.Execute(() => hit.RemoveFromClassList("ship-token--hit")).StartingIn(160);
                    }
                    break;
                case RunFx.Kind.ShipDown:
                    if (_ships.TryGetValue(f.Ship, out VisualElement down)) UiTween.ScreenShake(down, 10f, 0.4f);
                    break;
            }
        }

        private void LayoutCore()
        {
            Vector2 c = Center;
            _core.style.left = c.x - 75f;
            _core.style.top = c.y - 75f;
            _coreLabel.style.left = c.x - 60f;
            _coreLabel.style.top = c.y + 84f;
            Vector2 r = Scale * 0.78f;
            _ring.style.left = c.x - r.x;
            _ring.style.top = c.y - r.y;
            _ring.style.width = r.x * 2f;
            _ring.style.height = r.y * 2f;
        }

        private void MoveShip(ShipClass c, Vector2 arenaTarget, float dt, float sharpness)
        {
            Vector2 target = ToPx(arenaTarget.x, arenaTarget.y);
            Vector2 cur = _shipPos.TryGetValue(c, out Vector2 p) ? p : target;
            cur = Vector2.Lerp(cur, target, 1f - Mathf.Exp(-sharpness * dt));
            _shipPos[c] = cur;
            VisualElement token = _ships[c];
            token.style.left = cur.x - ShipSize * 0.5f;
            token.style.top = cur.y - ShipSize * 0.5f;
        }

        private void Laser(Vector2 from, Vector2 to, ShipClass ship)
        {
            Vector2 d = to - from;
            float len = d.magnitude;
            if (len < 4f) return;
            VisualElement beam = Ui.El("laser");
            beam.pickingMode = PickingMode.Ignore;
            beam.style.left = from.x;
            beam.style.top = from.y;
            beam.style.width = len;
            beam.style.rotate = new Rotate(new Angle(Mathf.Atan2(d.y, d.x) * Mathf.Rad2Deg, AngleUnit.Degree));
            beam.style.backgroundColor = ClassColor(ship);
            _fxLayer.Add(beam);
            beam.schedule.Execute(() => beam.RemoveFromHierarchy()).StartingIn(90);
        }

        private void FloatText(string text, Vector2 at, params string[] classes)
        {
            Label label = Ui.Text(text, classes);
            label.pickingMode = PickingMode.Ignore;
            label.style.left = at.x;
            label.style.top = at.y;
            _fxLayer.Add(label);
            UiTween.FloatAway(label, 42f, 0.9f);
        }

        private static Color ClassColor(ShipClass c)
        {
            switch (c)
            {
                case ShipClass.Defender: return new Color32(0xA6, 0xF0, 0x4A, 0xFF);
                case ShipClass.Enforcer: return new Color32(0xFF, 0x4F, 0xA3, 0xFF);
                case ShipClass.Analyst: return new Color32(0xFF, 0xC2, 0x3D, 0xFF);
                default: return new Color32(0x2E, 0xE6, 0xF0, 0xFF);
            }
        }
    }
}
