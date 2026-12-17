using System.Collections.Generic;
using CtrlZed.Logic.Campaign;
using CtrlZed.Logic.Combat;
using CtrlZed.Logic.Economy;
using CtrlZed.Logic.Idle;
using UnityEngine;

namespace CtrlZed.UI.IdleShell
{
    /// <summary>
    /// A light 2D auto-battle used by <see cref="StubShellModel"/> so runs can be watched in the shell
    /// before the Phase 1 battle (RunController / SquadController / OSCore) is hooked up.
    /// Arena space: core at (0,0), edges at about ±1.
    /// </summary>
    internal sealed class StubRunSimulation
    {
        private sealed class Ship
        {
            public RunShipView View;
            public float MaxHp;
            public float Hp;
            public float Damage;
            public float FireInterval;
            public float FireTimer;
            public float Defense;
            public float[] SkillTimers;
            public float[] SkillCooldowns;
            public float Angle;
            public float X;
            public float Y;
            public float StealthTimer;
            public float ImmunityTimer;     // after a hit the ship ignores damage (real battle: PlayerCombat)
            public ShipStance Stance;       // squad orders, re-read from the model while fighting
            public TargetPriority Priority;
            public Enemy Target;
            public float RetargetTimer;
        }

        private sealed class Enemy
        {
            public RunEnemyView View;
            public float Hp;
            public float MaxHp;
            public float Speed;
            public float StunTimer;
            public float Attack;            // core damage per leak/contact, as a share of OS max HP
            public float Atk;               // flat hit on a ship: Atk - Defense, min 1 (real battle: CharacterBattleState)
            public Ship Target;             // null = heading for the core
            public float RetargetTimer;
            public float ContactTimer;
            public EnemyRole Role;
            public float AttackRange;       // ranged roles only (arena units)
            public float FireInterval;
            public float FireTimer;
            public float ShotSpeed;
            public bool Holding;            // ranged: stopped at range (hysteresis)
            public long Coins;              // paid on kill (StagePlan.CoinsForKill)
        }

        private sealed class Shot
        {
            public RunShotView View;
            public float VX, VY;
            public float Life;
            public float Damage;
        }

        // Enemy movement and firing come from the real battle's rules (CtrlZed.Logic.Combat.EnemyTactics).
        // Its distances are in world units; this arena is world / WorldPerArena.
        private static float AggroFor(EnemyRole role, float attackRange) =>
            (float)EnemyTactics.AggroRange(role, AggroRange * WorldPerArena, attackRange * WorldPerArena) / WorldPerArena;

        private static bool Advances(Enemy e, float distance, float contactStop, bool targetIsCore) =>
            EnemyTactics.Move(e.Role, distance, e.AttackRange, contactStop, targetIsCore, e.Holding) == EnemyMove.Advance;

        private const float SpawnRadius = 1.2f;
        private const float CoreRadius = 0.14f;
        private const float ShipRange = 0.75f;
        // Squad damage, matching the real battle (Phase 1): EnemyFollow / CharacterBattleState / PlayerCombat.
        public const float EnemyBaseAtk = 12f;          // per hit before Defense; scaled by wave and Power/rec
        public const float BossBaseAtk = 36f;
        public const float HitImmunitySeconds = 2f;     // PlayerCombat.immunityDuration
        private const float AggroRange = 0.57f;         // 4 world units in arena space
        private const float RetargetInterval = 0.5f;
        private const float ContactDistance = 0.14f;

        // Ranged enemies (real battle values in world units, / WorldPerArena for arena space).
        private const float WorldPerArena = 7f;
        private const float ShotLifetime = 4f;
        private const float ShotShipRadius = 0.6f / WorldPerArena;
        private const float ShotCoreRadius = 1.3f / WorldPerArena;
        // Enemy HP before the wave ramp. Tuned so a squad at recommended Power clears close to the
        // stage plan's par (StagePlanner.KillsPerSecondAtPar). Ship damage scales with Power / recommended.
        public const float EnemyBaseHp = 600f;
        /// <summary>Ship damage per shot at level-0 attack and Power = recommended (calibrated: 1-1 at 1.1× rec ≈ 490s vs par 550).</summary>
        public const float ShipBaseDamage = 140f;
        /// <summary>Enemy toughness in the first waves of a stage, so a run starts gently.</summary>
        private static float EarlyWaveHp(int wave) => wave <= 1 ? 0.6f : wave == 2 ? 0.8f : 1f;

        // Stub tuning: enemy shots hit the OS core for this share of their ship-hit damage. With full damage,
        // stages with several siege/shooter enemies (1-7+) drained the core faster than any squad could win.
        public const float CoreShotFactor = 0.1f;
        private static float FamilyHp(EnemyFamily f) => f switch
        {
            EnemyFamily.Botnet => 0.7f,      // swarm
            EnemyFamily.Malware => 1.3f,     // bruiser
            EnemyFamily.Spyware => 0.9f,
            _ => 1.1f,                       // ransomware
        };

        private static EnemyRole RoleFor(EnemyFamily f) =>
            f == EnemyFamily.Spyware ? EnemyRole.Shooter : f == EnemyFamily.Ransomware ? EnemyRole.Siege : EnemyRole.Charger;

        public readonly RunView View = new RunView();
        public readonly StageInfo Stage;
        public readonly bool Endless;
        /// <summary>Hub patrol: waves loop forever, no breach timer, never reports victory.</summary>
        public readonly bool Patrol;

        private readonly IRunSimHost _model;
        private readonly List<Ship> _ships = new List<Ship>();
        private readonly List<Enemy> _enemies = new List<Enemy>();
        private readonly List<Shot> _shots = new List<Shot>();
        private readonly float _strength;       // power / recommended, clamped
        private readonly StagePlan _plan;       // the real stage plan: waves, kill quotas, mix, par, coins
        private readonly float _osRegen;
        private readonly HashSet<string> _banes = new HashSet<string>();   // enemy classes with a +25% damage perk
        private readonly float _breachSlow;
        private readonly float _coinMult;
        private readonly BreachTimer _breach = new BreachTimer();
        private WavePlan _wave;                 // current campaign wave (null in Endless)
        private int _maxAlive;
        private int _killsThisWave;
        private int _killsNeeded;
        private float _spawnTimer;
        private float _spawnInterval;
        private bool _bossSpawned;
        private float _osHp;
        private float _time;
        // Static so ids stay unique across runs and patrol restarts (the arena keys enemies by id).
        private static int _nextEnemyId;
        private static int _nextShotId;
        private readonly EndlessScalingConfig _endlessConfig = new EndlessScalingConfig();

        public StubRunSimulation(IRunSimHost model, StageInfo stage, string label, bool endless, bool patrol = false)
        {
            _model = model;
            Stage = stage;
            Endless = endless;
            Patrol = patrol && !endless;
            int stageNumber = CampaignCatalog.StageNumber(stage.Id);
            _plan = StagePlanner.Build(stageNumber > 0 ? stageNumber : CampaignCatalog.StageCount);
            long power = model.Power;
            long rec = stage.RecommendedPower;
            _strength = Mathf.Clamp(power / (float)Mathf.Max(1, rec), 0.25f, 4f);
            _coinMult = model.HasPerk("coin_magnet") ? 1.15f : 1f;
            foreach (EnemyFamily f in new[] { EnemyFamily.Botnet, EnemyFamily.Malware, EnemyFamily.Spyware, EnemyFamily.Ransomware })
                if (model.HasPerk(StubCatalog.EnemyClassOf(f) + "_bane")) _banes.Add(StubCatalog.EnemyClassOf(f));
            _breachSlow = model.HasPerk("slow_breach") ? 1.2f : 1f;
            View.StageLabel = label;
            View.SectorName = StubCatalog.GetSector(stage.SectorId).Name;
            View.Wave = 1;
            View.WaveCount = endless ? 0 : _plan.Waves.Count;
            View.ParSeconds = endless || Patrol ? 0f : (float)_plan.ParSeconds;
            View.OsMaxHp = model.OsMaxHp;
            View.OsHp = View.OsMaxHp;
            View.Speed = 1;
            View.Power = power;
            View.RecommendedPower = rec;
            _osHp = View.OsMaxHp;
            _osRegen = (float)model.OsRegen;

            int slot = 0;
            foreach (StubCatalog.ClassDef def in StubCatalog.Classes)
            {
                if (!model.IsUnlocked(def.Class)) continue;
                ShipStats stats = model.GetShipStats(def.Class);
                ShipStats baseStats = model.GetBaseShipStats(def.Class);
                var ship = new Ship
                {
                    View = new RunShipView
                    {
                        Class = def.Class,
                        Hp01 = 1,
                        SkillNames = def.Skills,
                        SkillCooldown01 = new float[def.Skills.Length],
                    },
                    MaxHp = (float)stats.Health,
                    Hp = (float)stats.Health,
                    // Relative to the class's own level-0 attack, so any stat table (stand-in or game) plays the same.
                    Damage = ShipBaseDamage * _strength * (float)(stats.Attack / System.Math.Max(0.01, baseStats.Attack)),
                    FireInterval = 0.9f / (float)stats.FireRate,
                    Defense = (float)stats.Defense,
                    SkillTimers = new float[def.Skills.Length],
                    SkillCooldowns = new float[def.Skills.Length],
                    Angle = slot * Mathf.PI * 0.5f,
                    Stance = model.GetStance(def.Class),
                    Priority = model.GetPriority(def.Class),
                };
                ship.X = ship.View.X = Mathf.Cos(ship.Angle) * 0.45f;
                ship.Y = ship.View.Y = Mathf.Sin(ship.Angle) * 0.45f;
                for (int i = 0; i < def.Skills.Length; i++)
                {
                    int level = model.GetSkillLevel(def.Class, i);
                    ship.SkillCooldowns[i] = Mathf.Max(4f, 11f - level) + i * 2f;
                    ship.SkillTimers[i] = ship.SkillCooldowns[i] * 0.5f;
                }
                _ships.Add(ship);
                View.Ships.Add(ship.View);
                slot++;
            }

            BeginWave();
        }

        /// <summary>Advances the battle. Returns an end reason when the run is over.</summary>
        public RunEndReason? Tick(float dt, List<RunFx> fx)
        {
            // Sub-step so 3× speed stays stable.
            while (dt > 0f)
            {
                float step = Mathf.Min(dt, 0.05f);
                dt -= step;
                RunEndReason? end = Step(step, fx);
                if (end.HasValue) return end;
            }
            return null;
        }

        private RunEndReason? Step(float dt, List<RunFx> fx)
        {
            _time += dt;
            View.Seconds = _time;

            // OS regen and the wave's breach timer (real rule: BreachTimer, configured per wave).
            _osHp = Mathf.Min(View.OsMaxHp, _osHp + _osRegen * dt);
            if (!Patrol)
            {
                double breach = _breach.Tick(dt, () => Random.value);
                if (breach > 0) { CoreFromBreach += (float)breach; HitCore((float)breach, fx); }
                View.BreachSeconds = (float)_breach.Remaining;
            }
            SpawnEnemies(dt);
            MoveShips(dt);
            MoveEnemies(dt, fx);
            MoveShots(dt, fx);
            ShipsFire(dt, fx);
            CastSkills(dt, fx);

            View.OsHp = Mathf.Max(0, Mathf.RoundToInt(_osHp));
            if (_osHp <= 0f) return RunEndReason.Defeat;

            // Losing every ship does not end the run (real battle: GameplayManager); only the OS falling does.

            // Wave progress.
            // Waves end on a kill quota; a boss wave also needs the boss dead.
            bool bossAlive = BossAlive;
            View.WaveProgress01 = Mathf.Clamp01(_killsThisWave / (float)_killsNeeded);
            if (IsBossWave && bossAlive) View.WaveProgress01 = Mathf.Min(View.WaveProgress01, 0.99f);

            bool waveDone = _killsThisWave >= _killsNeeded && !(IsBossWave && (!_bossSpawned || bossAlive));
            if (waveDone)
            {
                if (Patrol && View.Wave >= View.WaveCount)
                {
                    // Patrol loops the stage: back to wave 1.
                    View.PatrolLoop++;
                    View.Wave = 1;
                    BeginWave();
                }
                else if (!Endless && View.Wave >= View.WaveCount)
                {
                    return RunEndReason.Victory;
                }
                else
                {
                    View.Wave++;
                    BeginWave();
                }
            }
            return null;
        }

        private bool IsBossWave => Endless ? EndlessScaling.IsBossWave(View.Wave) : _wave != null && _wave.IsBossWave;

        private bool BossAlive
        {
            get
            {
                foreach (Enemy e in _enemies)
                    if (e.View.IsBoss) return true;
                return false;
            }
        }

        private void BeginWave()
        {
            _killsThisWave = 0;
            _bossSpawned = false;
            if (Endless)
            {
                EndlessWaveParams p = EndlessScaling.GetWave(View.Wave, _endlessConfig);
                _killsNeeded = Mathf.Max(4, p.RequiredKills / 2);
                _spawnInterval = Mathf.Max(0.35f, p.SpawnInterval * 0.7f);
                _maxAlive = 6 + View.Wave / 3;
                _breach.Configure(20 * _breachSlow, View.OsMaxHp * 0.03, View.OsMaxHp * 0.04);
            }
            else
            {
                _wave = _plan.Waves[Mathf.Clamp(View.Wave - 1, 0, _plan.Waves.Count - 1)];
                _killsNeeded = _wave.KillQuota;
                _maxAlive = _wave.MaxAlive;
                _spawnInterval = (float)_wave.SpawnInterval;
                _breach.Configure(_wave.BreachInterval * _breachSlow, View.OsMaxHp * _wave.BreachMinFraction, View.OsMaxHp * _wave.BreachMaxFraction);
            }
            View.BreachSeconds = (float)_breach.Remaining;
            _spawnTimer = 0.5f;
        }

        private void SpawnEnemies(float dt)
        {
            if (IsBossWave && !_bossSpawned)
            {
                _bossSpawned = true;
                Spawn(boss: true);
            }
            // The field refills fast up to the wave's cap until the quota is covered.
            int pending = _killsNeeded - _killsThisWave - _enemies.Count;
            if (pending <= 0 || _enemies.Count >= _maxAlive) return;
            _spawnTimer -= dt;
            if (_spawnTimer > 0f) return;
            _spawnTimer = _spawnInterval;
            Spawn(boss: false);
        }

        private void Spawn(bool boss)
        {
            float angle = Random.Range(0f, Mathf.PI * 2f);
            float waveScale = Endless ? 1f + View.Wave * 0.08f : 1f + View.Wave * 0.05f;
            WavePlan wave = _wave ?? _plan.Waves[0];
            EnemyFamily family = boss ? wave.BossFamily : wave.PickFamily(Random.value);
            float hp = (boss ? 12f * EnemyBaseHp : EnemyBaseHp * FamilyHp(family) * (Endless ? 1f : EarlyWaveHp(View.Wave))) * waveScale;
            string cls = boss ? "boss" : StubCatalog.EnemyClassOf(family);
            // Bosses always charge in the stub, so a passive squad can still finish the stage.
            EnemyRole role = boss ? EnemyRole.Charger : RoleFor(family);
            var enemy = new Enemy
            {
                View = new RunEnemyView
                {
                    Id = _nextEnemyId++,
                    EnemyClass = cls,
                    IsBoss = boss,
                    X = Mathf.Cos(angle) * SpawnRadius,
                    Y = Mathf.Sin(angle) * SpawnRadius,
                    Hp01 = 1f,
                },
                Hp = hp,
                MaxHp = hp,
                Speed = (boss ? 0.05f : Random.Range(0.08f, 0.13f)) * (Endless ? 1f + View.Wave * 0.01f : 1f),
                Attack = boss ? 0.05f : 0.02f,      // long runs: leaks cost less each
                Atk = (boss ? BossBaseAtk : EnemyBaseAtk) * waveScale / _strength,
                Role = role,
                Coins = (long)Mathf.Round(_plan.CoinsForKill(family, boss) * _coinMult * (Endless ? 1f + View.Wave * 0.05f : 1f)),
            };
            if (role == EnemyRole.Shooter) SetRanged(enemy, range: 6f, interval: 1.8f, shotSpeed: 8f);
            else if (role == EnemyRole.Siege) SetRanged(enemy, range: 7.5f, interval: 2.5f, shotSpeed: 6f);
            _enemies.Add(enemy);
            View.Enemies.Add(enemy.View);
        }

        private static void SetRanged(Enemy e, float range, float interval, float shotSpeed)
        {
            e.AttackRange = range / WorldPerArena;
            e.FireInterval = interval;
            e.ShotSpeed = shotSpeed / WorldPerArena;
            e.FireTimer = Random.Range(0.3f, interval);   // stagger first shots
        }

        /// <summary>
        /// Ships follow their squad orders (real rules: ShipTactics). The stance sets the guard ring, how far
        /// from the core they engage and how close they fight; the priority picks the target, with enemies
        /// about to reach the core always first. Orders are re-read while fighting, so changes apply mid-run.
        /// </summary>
        private void MoveShips(float dt)
        {
            foreach (Ship s in _ships)
            {
                if (s.StealthTimer > 0) s.StealthTimer -= dt;
                if (s.ImmunityTimer > 0) s.ImmunityTimer -= dt;
                if (s.View.Down) continue;

                s.RetargetTimer -= dt;
                if (s.RetargetTimer <= 0f || (s.Target != null && !_enemies.Contains(s.Target)))
                {
                    s.RetargetTimer = RetargetInterval;
                    s.Stance = _model.GetStance(s.View.Class);
                    s.Priority = _model.GetPriority(s.View.Class);
                    s.Target = PickTarget(s);
                }

                StanceSettings st = ShipTactics.Settings(s.Stance);
                float guard = (float)st.GuardRadius / WorldPerArena;
                float engage = (float)st.EngageRadius / WorldPerArena;
                float keep = Mathf.Min((float)st.KeepDistance / WorldPerArena, ShipRange * 0.85f);

                Vector2 desired;
                if (s.Target != null)
                {
                    // Close to the stance's fighting distance, without leaving its engage radius.
                    Vector2 target = new Vector2(s.Target.View.X, s.Target.View.Y);
                    Vector2 away = new Vector2(s.X, s.Y) - target;
                    desired = target + (away.sqrMagnitude > 0.0001f ? away.normalized : Vector2.right) * keep;
                    if (desired.magnitude > engage) desired = desired.normalized * engage;
                }
                else
                {
                    // Idle: hold a slot on the stance's guard ring, drifting slowly round the core.
                    float a = s.Angle + _time * 0.2f;
                    desired = new Vector2(Mathf.Cos(a), Mathf.Sin(a)) * guard;
                }
                s.X = Mathf.MoveTowards(s.X, desired.x, dt * 0.8f);
                s.Y = Mathf.MoveTowards(s.Y, desired.y, dt * 0.8f);
                s.View.X = s.X;
                s.View.Y = s.Y;
            }
        }

        private readonly List<TargetCandidate> _candidates = new List<TargetCandidate>();

        private Enemy PickTarget(Ship s)
        {
            _candidates.Clear();
            foreach (Enemy e in _enemies)
            {
                float toShip = Mathf.Sqrt(Dist2(e.View.X, e.View.Y, s.X, s.Y)) * WorldPerArena;
                float toCore = Mathf.Sqrt(e.View.X * e.View.X + e.View.Y * e.View.Y) * WorldPerArena;
                _candidates.Add(new TargetCandidate(toShip, toCore, e.Role, e.Hp, e.View.IsBoss));
            }
            int i = ShipTactics.PickTarget(_candidates, s.Priority, ShipTactics.Settings(s.Stance).EngageRadius);
            return i >= 0 ? _enemies[i] : null;
        }

        private void MoveEnemies(float dt, List<RunFx> fx)
        {
            for (int i = _enemies.Count - 1; i >= 0; i--)
            {
                Enemy e = _enemies[i];
                if (e.StunTimer > 0f)
                {
                    e.StunTimer -= dt;
                    continue;
                }
                Vector2 pos = new Vector2(e.View.X, e.View.Y);
                float dist = pos.magnitude;
                // Only chargers reach the core; shooters and siege hold at range and never leak.
                if (e.Role == EnemyRole.Charger && dist <= CoreRadius + (e.View.IsBoss ? 0.12f : 0f))
                {
                    if (e.View.IsBoss)
                    {
                        e.ContactTimer -= dt;
                        if (e.ContactTimer <= 0f)
                        {
                            e.ContactTimer = 1f;
                            { float hit = View.OsMaxHp * e.Attack / Mathf.Sqrt(_strength); CoreFromBoss += hit; HitCore(hit, fx); }
                        }
                        continue;
                    }
                    // Leak: hits the core and is gone (not a kill).
                    { float hit = View.OsMaxHp * e.Attack / Mathf.Sqrt(_strength); CoreFromLeaks += hit; HitCore(hit, fx); }
                    RemoveEnemy(i);
                    continue;
                }
                // Every ~0.5s pick the nearest alive, visible ship in aggro range; otherwise the core.
                e.RetargetTimer -= dt;
                if (e.RetargetTimer <= 0f || (e.Target != null && !CanTarget(e.Target)))
                {
                    e.RetargetTimer = RetargetInterval;
                    e.Target = EnemyTactics.TargetsShips(e.Role)
                        ? NearestTargetableShip(pos, AggroFor(e.Role, e.AttackRange))
                        : null;
                }

                bool targetIsCore = e.Target == null;
                Vector2 targetPos = targetIsCore ? Vector2.zero : new Vector2(e.Target.X, e.Target.Y);
                Vector2 to = targetPos - pos;
                float d = to.magnitude;
                float contactStop = ContactDistance * 0.85f;
                Vector2 next = pos;
                if (Advances(e, d, contactStop, targetIsCore))
                {
                    e.Holding = false;
                    float stopAt = EnemyTactics.IsRanged(e.Role) ? e.AttackRange * (float)EnemyTactics.HoldFraction : (targetIsCore ? 0f : contactStop);
                    float travel = Mathf.Min(e.Speed * dt, Mathf.Max(0f, d - stopAt));
                    if (d > 0.0001f) next = pos + to / d * travel;
                    // Reached the hold point this step: hold from here. The stub can land exactly on the point,
                    // where float error would otherwise keep Move() returning Advance.
                    if (EnemyTactics.IsRanged(e.Role) && d - travel <= stopAt + 0.0001f) e.Holding = true;
                }
                else if (EnemyTactics.IsRanged(e.Role)) e.Holding = true;
                e.View.X = next.x;
                e.View.Y = next.y;

                // Ranged: fire whenever the target is in range (straight shots, not homing).
                if (EnemyTactics.CanFire(e.Role, d, e.AttackRange))
                {
                    e.FireTimer -= dt;
                    if (e.FireTimer <= 0f)
                    {
                        e.FireTimer = e.FireInterval;
                        FireShot(e, next, targetPos);
                    }
                }

                // Contact: any alive, visible ship touching the enemy takes one flat hit,
                // then is immune for HitImmunitySeconds however many enemies touch it.
                foreach (Ship s in _ships)
                {
                    if (!CanTarget(s) || s.ImmunityTimer > 0f) continue;
                    float dx = s.X - e.View.X, dy = s.Y - e.View.Y;
                    if (dx * dx + dy * dy > ContactDistance * ContactDistance) continue;
                    DamageShip(s, e.Atk, fx);
                }
            }
        }

        /// <summary>One hit on a ship: max(1, atk - Defense), then HitImmunitySeconds of immunity.</summary>
        private void DamageShip(Ship s, float atk, List<RunFx> fx)
        {
            float dmg = Mathf.Max(1f, atk - s.Defense);
            s.Hp -= dmg;
            s.ImmunityTimer = HitImmunitySeconds;
            fx.Add(new RunFx { Type = RunFx.Kind.ShipHit, Ship = s.View.Class, X = s.X, Y = s.Y, Amount = Mathf.RoundToInt(dmg) });
            if (s.Hp <= 0f)
            {
                s.Hp = 0f;
                s.View.Down = true;
                fx.Add(new RunFx { Type = RunFx.Kind.ShipDown, Ship = s.View.Class, X = s.X, Y = s.Y });
            }
            s.View.Hp01 = s.Hp / s.MaxHp;
        }

        private void FireShot(Enemy e, Vector2 from, Vector2 at)
        {
            Vector2 dir = at - from;
            float len = dir.magnitude;
            if (len < 0.0001f) return;
            dir /= len;
            var shot = new Shot
            {
                View = new RunShotView { Id = _nextShotId++, X = from.x, Y = from.y, Siege = e.Role == EnemyRole.Siege },
                VX = dir.x * e.ShotSpeed,
                VY = dir.y * e.ShotSpeed,
                Life = ShotLifetime,
                Damage = e.Atk,
            };
            _shots.Add(shot);
            View.Shots.Add(shot.View);
        }

        /// <summary>Shots fly straight and hit the first alive, visible ship they touch, else the core.</summary>
        private void MoveShots(float dt, List<RunFx> fx)
        {
            for (int i = _shots.Count - 1; i >= 0; i--)
            {
                Shot shot = _shots[i];
                shot.Life -= dt;
                shot.View.X += shot.VX * dt;
                shot.View.Y += shot.VY * dt;
                bool gone = shot.Life <= 0f;

                if (!gone)
                {
                    foreach (Ship s in _ships)
                    {
                        if (!CanTarget(s)) continue;
                        float dx = s.X - shot.View.X, dy = s.Y - shot.View.Y;
                        if (dx * dx + dy * dy > ShotShipRadius * ShotShipRadius) continue;
                        if (s.ImmunityTimer <= 0f) DamageShip(s, shot.Damage, fx);
                        gone = true;   // blocked by the first ship it touches
                        break;
                    }
                }
                if (!gone && shot.View.X * shot.View.X + shot.View.Y * shot.View.Y <= ShotCoreRadius * ShotCoreRadius)
                {
                    CoreFromShots += shot.Damage * CoreShotFactor; HitCore(shot.Damage * CoreShotFactor, fx);
                    gone = true;
                }
                if (gone)
                {
                    View.Shots.Remove(shot.View);
                    _shots.RemoveAt(i);
                }
            }
        }

        private static bool CanTarget(Ship s) => !s.View.Down && s.StealthTimer <= 0f;

        private Ship NearestTargetableShip(Vector2 from, float range)
        {
            Ship best = null;
            float bestSq = range * range;
            foreach (Ship s in _ships)
            {
                if (!CanTarget(s)) continue;
                float dx = s.X - from.x, dy = s.Y - from.y;
                float sq = dx * dx + dy * dy;
                if (sq <= bestSq) { bestSq = sq; best = s; }
            }
            return best;
        }

        private void ShipsFire(float dt, List<RunFx> fx)
        {
            foreach (Ship s in _ships)
            {
                if (s.View.Down) continue;
                s.FireTimer -= dt;
                if (s.FireTimer > 0f) continue;
                Enemy target = s.Target != null && _enemies.Contains(s.Target)
                    && Dist2(s.Target.View.X, s.Target.View.Y, s.X, s.Y) <= ShipRange * ShipRange
                    ? s.Target
                    : NearestEnemy(s.X, s.Y, ShipRange);
                if (target == null) continue;
                s.FireTimer = s.FireInterval;
                DamageEnemy(target, s.Damage, s, fx);
            }
        }

        private void CastSkills(float dt, List<RunFx> fx)
        {
            foreach (Ship s in _ships)
            {
                if (s.View.Down) continue;
                for (int i = 0; i < s.SkillTimers.Length; i++)
                {
                    s.SkillTimers[i] = Mathf.Max(0f, s.SkillTimers[i] - dt);
                    s.View.SkillCooldown01[i] = s.SkillTimers[i] / s.SkillCooldowns[i];
                    if (s.SkillTimers[i] > 0f || !SkillWants(s, i)) continue;
                    s.SkillTimers[i] = s.SkillCooldowns[i];
                    ApplySkill(s, i, fx);
                    fx.Add(new RunFx { Type = RunFx.Kind.SkillCast, Ship = s.View.Class, X = s.X, Y = s.Y, Text = s.View.SkillNames[i], Amount = i });
                }
            }
        }

        private bool SkillWants(Ship s, int index)
        {
            int near = CountEnemiesNear(s.X, s.Y, 0.35f);
            switch (s.View.Class)
            {
                case ShipClass.Defender:
                    return index == 0 ? LowestAlly() is Ship low && low.Hp / low.MaxHp < 0.6f : near >= 2;
                case ShipClass.Enforcer:
                    return index == 0 ? NearestEnemy(s.X, s.Y, ShipRange) != null : near >= 3;
                case ShipClass.Analyst:
                    return index == 0 ? _enemies.Count > 0 : _enemies.Count < 2 && !(IsBossWave && _bossSpawned);
                default:
                    return index == 0 ? s.Hp / s.MaxHp < 0.4f : near >= 3;
            }
        }

        private void ApplySkill(Ship s, int index, List<RunFx> fx)
        {
            switch (s.View.Class)
            {
                case ShipClass.Defender when index == 0:
                    Ship low = LowestAlly();
                    if (low != null) { low.Hp = Mathf.Min(low.MaxHp, low.Hp + low.MaxHp * 0.3f); low.View.Hp01 = low.Hp / low.MaxHp; }
                    break;
                case ShipClass.Defender:
                    _osHp = Mathf.Min(View.OsMaxHp, _osHp + View.OsMaxHp * 0.03f);
                    break;
                case ShipClass.Enforcer when index == 0:
                    Enemy tough = Toughest(s.X, s.Y, ShipRange);
                    if (tough != null) DamageEnemy(tough, tough.MaxHp * 0.25f, s, fx);
                    break;
                case ShipClass.Enforcer:
                    foreach (Enemy e in _enemies)
                        if (Dist2(e.View.X, e.View.Y, s.X, s.Y) < 0.16f) e.StunTimer = 2f;
                    break;
                case ShipClass.Analyst:
                    foreach (Ship ally in _ships) ally.FireTimer = 0f;
                    break;
                default:
                    if (index == 0) s.StealthTimer = 3f;
                    else { s.X = -s.X * 0.5f; s.Y = -s.Y * 0.5f; s.View.X = s.X; s.View.Y = s.Y; }
                    break;
            }
        }

        private void DamageEnemy(Enemy target, float damage, Ship from, List<RunFx> fx)
        {
            if (_banes.Contains(target.View.EnemyClass)) damage *= 1.25f;
            target.Hp -= damage;
            target.View.Hp01 = Mathf.Clamp01(target.Hp / target.MaxHp);
            fx.Add(new RunFx { Type = RunFx.Kind.ShipShot, Ship = from.View.Class, X = target.View.X, Y = target.View.Y, Amount = Mathf.RoundToInt(damage) });
            if (target.Hp > 0f) return;

            int index = _enemies.IndexOf(target);
            long coins = target.Coins;
            View.CoinsEarned += coins;
            View.Kills++;
            _killsThisWave++;
            fx.Add(new RunFx { Type = RunFx.Kind.EnemyKilled, X = target.View.X, Y = target.View.Y, Amount = coins });
            if (index >= 0) RemoveEnemy(index);
        }

        // Core damage by source, for balancing (read by tests and tuning scripts).
        internal float CoreFromLeaks, CoreFromShots, CoreFromBreach, CoreFromBoss;

        private void HitCore(float damage, List<RunFx> fx)
        {
            _osHp -= damage;
            fx.Add(new RunFx { Type = RunFx.Kind.CoreHit, Amount = Mathf.RoundToInt(damage) });
        }

        private void RemoveEnemy(int index)
        {
            View.Enemies.Remove(_enemies[index].View);
            _enemies.RemoveAt(index);
        }

        private Enemy NearestEnemy(float x, float y, float range)
        {
            Enemy best = null;
            float bestD = range * range;
            foreach (Enemy e in _enemies)
            {
                float d = Dist2(e.View.X, e.View.Y, x, y);
                if (d < bestD) { bestD = d; best = e; }
            }
            return best;
        }

        private Enemy Toughest(float x, float y, float range)
        {
            Enemy best = null;
            foreach (Enemy e in _enemies)
                if (Dist2(e.View.X, e.View.Y, x, y) < range * range && (best == null || e.Hp > best.Hp)) best = e;
            return best;
        }

        private int CountEnemiesNear(float x, float y, float range)
        {
            int n = 0;
            foreach (Enemy e in _enemies)
                if (Dist2(e.View.X, e.View.Y, x, y) < range * range) n++;
            return n;
        }

        private Ship LowestAlly()
        {
            Ship best = null;
            foreach (Ship s in _ships)
                if (!s.View.Down && (best == null || s.Hp / s.MaxHp < best.Hp / best.MaxHp)) best = s;
            return best;
        }

        private static float Dist2(float ax, float ay, float bx, float by)
        {
            float dx = ax - bx, dy = ay - by;
            return dx * dx + dy * dy;
        }

    }
}
