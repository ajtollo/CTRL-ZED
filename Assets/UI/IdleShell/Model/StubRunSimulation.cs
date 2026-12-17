using System.Collections.Generic;
using CtrlZed.Logic.Campaign;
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
        }

        private sealed class Shot
        {
            public RunShotView View;
            public float VX, VY;
            public float Life;
            public float Damage;
        }

        // Mirror of CtrlZed.Logic.Combat.EnemyTactics (Phase 1, not on this branch yet).
        // Switch to the real class once it lands; the rules below are copied from it.
        internal enum EnemyRole { Charger = 0, Shooter = 1, Siege = 2 }

        private static class Tactics
        {
            public const float HoldFraction = 0.85f;
            public const float AggroMargin = 1f / WorldPerArena;
            public static bool IsRanged(EnemyRole r) => r != EnemyRole.Charger;
            public static bool TargetsShips(EnemyRole r) => r != EnemyRole.Siege;

            public static float AggroRange(EnemyRole r, float baseAggro, float attackRange) =>
                r == EnemyRole.Siege ? 0f : r == EnemyRole.Shooter ? Mathf.Max(baseAggro, attackRange + AggroMargin) : baseAggro;

            /// <summary>True = advance. Chargers go to contact (all the way into the core, so they leak);
            /// ranged enemies stop at HoldFraction of range and hold until the target leaves range.</summary>
            public static bool Advance(EnemyRole r, float distance, float attackRange, float contactStop, bool targetIsCore, bool holding)
            {
                if (!IsRanged(r)) return distance > (targetIsCore ? 0f : contactStop);
                return distance > (holding ? attackRange : attackRange * HoldFraction);
            }

            public static bool CanFire(EnemyRole r, float distance, float attackRange) =>
                IsRanged(r) && attackRange > 0f && distance <= attackRange;
        }

        private const float SpawnRadius = 1.2f;
        private const float CoreRadius = 0.14f;
        private const float ShipRange = 0.75f;
        private const float BreachInterval = 14f;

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
        // A share of non-boss spawns use the sector's second enemy type, so waves mix roles.
        private const float MixedSpawnChance = 0.25f;

        private static EnemyRole RoleFor(string enemyClass) =>
            enemyClass == "spyware" ? EnemyRole.Shooter : enemyClass == "ransomware" ? EnemyRole.Siege : EnemyRole.Charger;

        private static string SecondaryClass(string main) => main switch
        {
            "spyware" => "malware",
            "malware" => "spyware",
            "ransomware" => "botnet",
            _ => "ransomware",
        };

        public readonly RunView View = new RunView();
        public readonly StageInfo Stage;
        public readonly bool Endless;
        /// <summary>Hub patrol: waves loop forever, no breach timer, never reports victory.</summary>
        public readonly bool Patrol;

        private readonly StubShellModel _model;
        private readonly List<Ship> _ships = new List<Ship>();
        private readonly List<Enemy> _enemies = new List<Enemy>();
        private readonly List<Shot> _shots = new List<Shot>();
        private readonly float _strength;       // power / recommended, clamped
        private readonly string _enemyClass;
        private readonly long _coinsPerKill;
        private readonly bool _bossStage;
        private readonly float _osRegen;
        private readonly float _bossDamageMult;
        private readonly float _breachInterval;
        private readonly float _coinMult;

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

        public StubRunSimulation(StubShellModel model, StageInfo stage, StubCatalog.SectorDef sector, string label, int globalIndex, bool endless, bool patrol = false)
        {
            _model = model;
            Stage = stage;
            Endless = endless;
            Patrol = patrol && !endless;
            _bossStage = stage.IsBoss && !endless;
            _enemyClass = sector.EnemyClass;

            long power = model.Power;
            long rec = stage.RecommendedPower;
            _strength = Mathf.Clamp(power / (float)Mathf.Max(1, rec), 0.25f, 4f);
            _coinsPerKill = 6 + 4 * globalIndex;
            _coinMult = model.HasPerk("coin_magnet") ? 1.15f : 1f;
            bool bane = model.HasPerk(sector.EnemyClass + "_bane");
            _bossDamageMult = bane ? 1.25f : 1f;
            _breachInterval = BreachInterval * (model.HasPerk("slow_breach") ? 1.2f : 1f);

            View.StageLabel = label;
            View.SectorName = sector.Name;
            View.Wave = 1;
            View.WaveCount = endless ? 0 : (_bossStage ? 4 : 5);
            View.OsMaxHp = model.OsMaxHp;
            View.OsHp = View.OsMaxHp;
            View.Speed = 1;
            View.BreachSeconds = _breachInterval;
            View.Power = power;
            View.RecommendedPower = rec;
            _osHp = View.OsMaxHp;
            _osRegen = (float)model.OsRegen;

            int slot = 0;
            foreach (StubCatalog.ClassDef def in StubCatalog.Classes)
            {
                if (!model.IsUnlocked(def.Class)) continue;
                ShipStats stats = model.GetShipStats(def.Class);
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
                    Damage = 34f * _strength * (float)(stats.Attack / 12.0) * _bossDamageMult,
                    FireInterval = 0.9f / (float)stats.FireRate,
                    Defense = (float)stats.Defense,
                    SkillTimers = new float[def.Skills.Length],
                    SkillCooldowns = new float[def.Skills.Length],
                    Angle = slot * Mathf.PI * 0.5f,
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

            // OS regen and breach timer.
            _osHp = Mathf.Min(View.OsMaxHp, _osHp + _osRegen * dt);
            if (!Patrol) View.BreachSeconds -= dt;
            if (View.BreachSeconds <= 0f)
            {
                View.BreachSeconds = _breachInterval;
                float breach = View.OsMaxHp * 0.07f / Mathf.Sqrt(_strength);
                HitCore(breach, fx);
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
            View.WaveProgress01 = _bossStage && IsBossWave
                ? (_bossSpawned && _enemies.Count == 0 ? 1f : BossProgress())
                : Mathf.Clamp01(_killsThisWave / (float)_killsNeeded);

            bool waveDone = IsBossWave ? _bossSpawned && _enemies.Count == 0 : _killsThisWave >= _killsNeeded;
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
                    if (_enemies.Count == 0) return RunEndReason.Victory;
                }
                else
                {
                    View.Wave++;
                    BeginWave();
                }
            }
            return null;
        }

        private bool IsBossWave => _bossStage ? View.Wave == View.WaveCount : (Endless && EndlessScaling.IsBossWave(View.Wave));

        private float BossProgress()
        {
            foreach (Enemy e in _enemies)
                if (e.View.IsBoss) return 1f - e.Hp / e.MaxHp;
            return _bossSpawned ? 1f : 0f;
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
            }
            else
            {
                _killsNeeded = 6 + View.Wave * 2;
                _spawnInterval = Mathf.Max(0.45f, 1.3f - View.Wave * 0.12f);
            }
            _spawnTimer = 0.5f;
        }

        private void SpawnEnemies(float dt)
        {
            if (IsBossWave)
            {
                if (_bossSpawned) return;
                _bossSpawned = true;
                Spawn(boss: true);
                return;
            }
            int pending = _killsNeeded - _killsThisWave - _enemies.Count;
            if (pending <= 0) return;
            _spawnTimer -= dt;
            if (_spawnTimer > 0f) return;
            _spawnTimer = _spawnInterval;
            Spawn(boss: false);
        }

        private void Spawn(bool boss)
        {
            float angle = Random.Range(0f, Mathf.PI * 2f);
            float waveScale = Endless ? 1f + View.Wave * 0.08f : 1f + View.Wave * 0.05f;
            float hp = (boss ? 1200f : 100f) * waveScale;
            string cls = boss ? "boss" : (Random.value < MixedSpawnChance ? SecondaryClass(_enemyClass) : _enemyClass);
            EnemyRole role = boss ? EnemyRole.Charger : RoleFor(cls);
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
                Attack = boss ? 0.08f : 0.06f,
                Atk = (boss ? BossBaseAtk : EnemyBaseAtk) * waveScale / _strength,
                Role = role,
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

        private void MoveShips(float dt)
        {
            LeaderMode mode = _model.LeaderMode;
            ShipClass leader = _model.Leader;
            Enemy nearestToCore = NearestEnemy(0, 0, 10f);
            for (int i = 0; i < _ships.Count; i++)
            {
                Ship s = _ships[i];
                float targetX, targetY;
                switch (mode)
                {
                    case LeaderMode.HoldCenter:
                        targetX = Mathf.Cos(s.Angle) * 0.3f;
                        targetY = Mathf.Sin(s.Angle) * 0.3f;
                        break;
                    case LeaderMode.Chase when nearestToCore != null:
                        float offset = s.View.Class == leader ? 0f : 0.15f;
                        targetX = nearestToCore.View.X * 0.7f + Mathf.Cos(s.Angle) * offset;
                        targetY = nearestToCore.View.Y * 0.7f + Mathf.Sin(s.Angle) * offset;
                        break;
                    default:
                        float a = s.Angle + _time * 0.35f;
                        targetX = Mathf.Cos(a) * 0.45f;
                        targetY = Mathf.Sin(a) * 0.45f;
                        break;
                }
                s.X = Mathf.MoveTowards(s.X, targetX, dt * 0.8f);
                s.Y = Mathf.MoveTowards(s.Y, targetY, dt * 0.8f);
                s.View.X = s.X;
                s.View.Y = s.Y;
                if (s.StealthTimer > 0) s.StealthTimer -= dt;
                if (s.ImmunityTimer > 0) s.ImmunityTimer -= dt;
            }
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
                            HitCore(View.OsMaxHp * e.Attack / Mathf.Sqrt(_strength), fx);
                        }
                        continue;
                    }
                    // Leak: hits the core and is gone (not a kill).
                    HitCore(View.OsMaxHp * e.Attack / Mathf.Sqrt(_strength), fx);
                    RemoveEnemy(i);
                    continue;
                }
                // Every ~0.5s pick the nearest alive, visible ship in aggro range; otherwise the core.
                e.RetargetTimer -= dt;
                if (e.RetargetTimer <= 0f || (e.Target != null && !CanTarget(e.Target)))
                {
                    e.RetargetTimer = RetargetInterval;
                    e.Target = Tactics.TargetsShips(e.Role)
                        ? NearestTargetableShip(pos, Tactics.AggroRange(e.Role, AggroRange, e.AttackRange))
                        : null;
                }

                bool targetIsCore = e.Target == null;
                Vector2 targetPos = targetIsCore ? Vector2.zero : new Vector2(e.Target.X, e.Target.Y);
                Vector2 to = targetPos - pos;
                float d = to.magnitude;
                float contactStop = ContactDistance * 0.85f;
                Vector2 next = pos;
                if (Tactics.Advance(e.Role, d, e.AttackRange, contactStop, targetIsCore, e.Holding))
                {
                    e.Holding = false;
                    float stopAt = Tactics.IsRanged(e.Role) ? e.AttackRange * Tactics.HoldFraction : (targetIsCore ? 0f : contactStop);
                    float travel = Mathf.Min(e.Speed * dt, Mathf.Max(0f, d - stopAt));
                    if (d > 0.0001f) next = pos + to / d * travel;
                    // Reached the hold point this step: hold from here (hysteresis starts now).
                    if (Tactics.IsRanged(e.Role) && d - travel <= stopAt + 0.0001f) e.Holding = true;
                }
                else if (Tactics.IsRanged(e.Role)) e.Holding = true;
                e.View.X = next.x;
                e.View.Y = next.y;

                // Ranged: fire whenever the target is in range (straight shots, not homing).
                if (Tactics.CanFire(e.Role, d, e.AttackRange))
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
                    HitCore(shot.Damage, fx);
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
                Enemy target = NearestEnemy(s.X, s.Y, ShipRange);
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
            target.Hp -= damage;
            target.View.Hp01 = Mathf.Clamp01(target.Hp / target.MaxHp);
            fx.Add(new RunFx { Type = RunFx.Kind.ShipShot, Ship = from.View.Class, X = target.View.X, Y = target.View.Y, Amount = Mathf.RoundToInt(damage) });
            if (target.Hp > 0f) return;

            int index = _enemies.IndexOf(target);
            long coins = (long)Mathf.Round(_coinsPerKill * (target.View.IsBoss ? 20 : 1) * _coinMult);
            View.CoinsEarned += coins;
            View.Kills++;
            _killsThisWave++;
            fx.Add(new RunFx { Type = RunFx.Kind.EnemyKilled, X = target.View.X, Y = target.View.Y, Amount = coins });
            if (index >= 0) RemoveEnemy(index);
        }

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
