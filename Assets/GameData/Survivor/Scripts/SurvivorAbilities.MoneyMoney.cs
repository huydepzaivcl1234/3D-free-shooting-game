using MiningSimulator.Ores;
using Unity.Collections;
using Unity.Mathematics;
using UnityEngine;

namespace GameData.Player.Script
{
    public sealed partial class SurvivorAbilities
    {
        private const int MoneyCoinCount = 10;
        private const float MoneyAttackRange = 10f;
        private const float MoneyShotInterval = .12f;

        private struct MoneyCoin
        {
            public Vector3 position;
            public bool spent;
        }

        private readonly MoneyCoin[] moneyCoins = new MoneyCoin[MoneyCoinCount];
        private PlayerWallet moneyWallet;
        private float moneyCredit, moneyFlightTime, moneyShotCooldown, moneyAngle, moneyDamage;
        private int moneyRemaining, moneyInFlight = -1;
        private EnemyHandle moneyTarget;
        private CharacterHealth moneyLegacyTarget;
        private uint moneyTargetLease;
        private int moneyCoinCount;
        private HordeIndirectBatch moneyBatch;
        private NativeArray<HordeGpuInstance> moneyInstances;
        private Camera moneyView;

        private void OnMoneyEarned(float amount)
        {
            if (health && health.Health > 0f && Level(SurvivorUpgradeId.MoneyMoney) > 0)
                moneyCredit += amount;
        }

        private void TickMoneyCoins(float dt)
        {
            if (dt <= 0f) return;
            moneyCoinCount = 0;
            int level = Level(SurvivorUpgradeId.MoneyMoney);
            if (level == 0) return;

            var rule = Settings.moneyMoney;
            if (moneyRemaining == 0)
            {
                float goldCost = Mathf.Max(1f, rule.goldPerRing);
                if (moneyCredit < goldCost) return;
                moneyCredit -= goldCost;
                System.Array.Clear(moneyCoins, 0, moneyCoins.Length);
                moneyRemaining = MoneyCoinCount;
                moneyInFlight = -1;
                moneyAngle = moneyShotCooldown = 0f;
                moneyDamage = rule.damagePerLevel * level + stats.Damage * rule.attackDamagePercent * .01f;
            }

            var native = NativeHordeRuntime.ActiveRun;
            var world = native ? native.Enemies : null;
            if (moneyInstances.IsCreated && (!moneyView || !moneyView.isActiveAndEnabled))
                moneyView = Camera.main;

            moneyShotCooldown = Mathf.Max(0f, moneyShotCooldown - dt);
            moneyAngle = Mathf.Repeat(moneyAngle + dt * rule.turnsPerSecond * Mathf.PI * 2f, Mathf.PI * 2f);
            Vector3 center = transform.position + Vector3.up * .7f;
            for (int i = 0; i < moneyCoins.Length; i++)
            {
                if (moneyCoins[i].spent || i == moneyInFlight) continue;
                float angle = moneyAngle + i * (Mathf.PI * 2f / MoneyCoinCount);
                Vector3 point = center + new Vector3(Mathf.Cos(angle), 0f, Mathf.Sin(angle)) * rule.radius;
                float ground = native ? native.RocketGround(point) : float.NaN;
                if (float.IsFinite(ground)) point.y = Mathf.Max(point.y, ground + .38f);
                moneyCoins[i].position = point;
            }

            if (moneyInFlight >= 0)
                MoveMoneyShot(world, rule, dt);

            if (moneyInFlight < 0 && moneyRemaining > 0 && moneyShotCooldown <= 0f && FindMoneyTarget(world, out _))
            {
                for (int i = 0; i < moneyCoins.Length; i++)
                {
                    if (moneyCoins[i].spent) continue;
                    moneyInFlight = i;
                    moneyFlightTime = 2.5f;
                    moneyShotCooldown = MoneyShotInterval;
                    break;
                }
            }

            for (int i = 0; i < moneyCoins.Length; i++)
                if (!moneyCoins[i].spent) AddMoneyCoinVisual(moneyCoins[i].position, i);
        }

        private void MoveMoneyShot(HordeDataWorld world, SurvivorAbilityData.MoneyOrbit rule, float dt)
        {
            moneyFlightTime -= dt;
            if (moneyFlightTime <= 0f || !GetMoneyTargetPoint(world, out var aim))
            {
                // Return an interrupted shot to the orbit so it can fire again.
                moneyInFlight = -1;
                return;
            }

            ref var coin = ref moneyCoins[moneyInFlight];
            coin.position = Vector3.MoveTowards(coin.position, aim, rule.flightSpeed * dt);
            if ((coin.position - aim).sqrMagnitude > rule.hitRadius * rule.hitRadius) return;

            if (moneyTarget.generation != 0)
                world.Damage(moneyTarget, moneyDamage, CombatDamageType.Physical, gameObject, float3.zero, abilityProc: true);
            else
                moneyLegacyTarget.DealDamageWithTrueBonus(moneyDamage, CombatDamageType.Physical, gameObject, 0f, abilityProc: true);
            coin.spent = true;
            moneyRemaining--;
            moneyInFlight = -1;
        }

        private bool FindMoneyTarget(HordeDataWorld world, out Vector3 aim)
        {
            Vector3 origin = transform.position;
            moneyTarget = world?.GetNearestEnemy(origin, MoneyAttackRange) ?? default;
            moneyLegacyTarget = null;
            if (moneyTarget.generation == 0)
            {
                moneyLegacyTarget = Nearest(origin, MoneyAttackRange, null);
                moneyTargetLease = moneyLegacyTarget ? moneyLegacyTarget.PoolLease : 0;
            }
            return GetMoneyTargetPoint(world, out aim);
        }

        private bool GetMoneyTargetPoint(HordeDataWorld world, out Vector3 aim)
        {
            int dense = world?.Resolve(moneyTarget) ?? -1;
            if (dense >= 0)
            {
                aim = world.HitCenter(dense);
                return true;
            }
            if (moneyLegacyTarget && moneyLegacyTarget.IsTargetable && moneyLegacyTarget.PoolLease == moneyTargetLease)
            {
                aim = moneyLegacyTarget.transform.position + Vector3.up * .8f;
                return true;
            }
            aim = default;
            return false;
        }

        private void AddMoneyCoinVisual(Vector3 point, int index)
        {
            if (!moneyInstances.IsCreated || !moneyView) return;
            float3 towardCamera = moneyView.orthographic ? -moneyView.transform.forward : moneyView.transform.position - point;
            int spin = (int)(Time.time * 9f + index) & 3;
            moneyInstances[moneyCoinCount++] = new HordeGpuInstance
            {
                matrix = float4x4.TRS(point, quaternion.LookRotationSafe(towardCamera, math.up()), new float3(.54f)),
                pose = new float4(4 + (spin == 3 ? 1 : spin), 0f, 0f, 0f)
            };
        }

        private void InitializeMoneyCoins()
        {
            var atlas = Resources.Load<Texture2D>("SurvivorPickupAtlas");
            var shader = Resources.Load<Shader>("SurvivorPickupBillboard");
            if (!atlas || !shader || !shader.isSupported || !SystemInfo.supportsIndirectArgumentsBuffer) return;
            moneyInstances = new NativeArray<HordeGpuInstance>(MoneyCoinCount, Allocator.Persistent);
            moneyBatch = new HordeIndirectBatch(PickupManager.BuildBillboard(), MoneyCoinCount, atlas, Color.white,
                ownMesh: true, cutoff: .36f, shaderOverride: shader);
        }

        private void DrawMoneyCoins()
        {
            if (moneyBatch == null || moneyCoinCount == 0 || !health || health.Health <= 0f) return;
            var bounds = new Bounds((Vector3)moneyInstances[0].matrix.c3.xyz, Vector3.one);
            for (int i = 1; i < moneyCoinCount; i++)
                bounds.Encapsulate((Vector3)moneyInstances[i].matrix.c3.xyz);
            bounds.Expand(1f);
            moneyBatch.Draw(moneyInstances, moneyCoinCount, moneyView, bounds);
        }

        private void ResetMoneyCoins()
        {
            moneyRemaining = 0;
            moneyInFlight = -1;
            moneyTarget = default;
            moneyLegacyTarget = null;
            moneyCoinCount = 0;
            moneyCredit = 0f;
        }
    }
}
