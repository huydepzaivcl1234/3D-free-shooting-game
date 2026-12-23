using System.Collections.Generic;
using UnityEngine;
using MiningSimulator.Ores;

namespace GameData.Player.Script
{
    public sealed partial class SurvivorAbilities
    {
        private sealed class CubeShot
        {
            public GameObject visual;
            public Transform pose;
            public CharacterHealth target;
            public uint targetLease;
            public EnemyHandle nativeTarget;
            public Vector3 destination;
            public float remaining, damage, radius;
            public int repeatLevel;
            public CombatDamageType type;
            public bool active;
        }
        private readonly List<CubeShot> cubeShots=new();
        private readonly List<CharacterHealth> cubeVictims=new();
        private readonly List<EnemyHandle> nativeCubeVictims = new(MonsterSpawnZone.MaximumLivingMonsters);
        private GameObject chargingCube;
        private Material cubeMaterial;
        private float cubeCharge;
        public int CubesLaunched {get;private set;}
        public int CubeLaunchSoundsPlayed {get;private set;}
        public int CubeImpactSoundsPlayed {get;private set;}
        private MiningAudioManager cubeAudio;
        private void PlayCubeSound(bool impact,Vector3 position)
        {
            cubeAudio=cubeAudio?cubeAudio:FindAnyObjectByType<MiningAudioManager>();var rule=Settings.epic.chargedCube;
            var clip=impact?(rule.impactSounds!=null&&rule.impactSounds.Length>0?rule.impactSounds[Random.Range(0,rule.impactSounds.Length)]:null):rule.launchSound;
            if(!cubeAudio||!clip)return;cubeAudio.PlayWorldSfx(clip,position,impact?rule.impactVolume:rule.launchVolume);
            if(impact)CubeImpactSoundsPlayed++;else CubeLaunchSoundsPlayed++;
        }
        public float CubeChargeProgress=>Mathf.Clamp01(cubeCharge/Mathf.Max(.1f,Settings.epic.chargedCube.chargeSeconds));
        public int ActiveCubeProjectiles
        {
            get
            {
                int count = 0;
                foreach (var shot in cubeShots) if (shot.active) count++;
                return count;
            }
        }

        private CubeShot AddCubeShot()
        {
            var shot = new CubeShot { visual = CreateCube("Arcane Cube - projectile", true) };
            shot.pose = shot.visual.transform;
            shot.visual.SetActive(false);
            cubeShots.Add(shot);
            return shot;
        }

        private CubeShot RentCubeShot()
        {
            foreach (var shot in cubeShots)
                if (!shot.active) return shot;
            return AddCubeShot();
        }
        private float CubeSizeMultiplier=>1+Mathf.Max(0,stats?stats.UpgradeBonus(SurvivorUpgradeId.ProjectileSize):0)*.01f;
        public float CubeBlastRadius=>Settings.epic.chargedCube.radius.At(Level(SurvivorUpgradeId.ChargedCube))*CubeSizeMultiplier;
        public float CubeFullSize=>Settings.epic.chargedCube.fullSize*(1+Settings.epic.chargedCube.sizePercent.At(Level(SurvivorUpgradeId.ChargedCube))*.01f)*CubeSizeMultiplier;

        private GameObject CreateCube(string name,bool withTrail=false)
        {
            if(combat&&combat.data&&combat.data.chargedCubePrefab){
                var imported=Instantiate(combat.data.chargedCubePrefab);imported.name=name;
                foreach(var part in imported.GetComponentsInChildren<MeshRenderer>(true))if(part.name.Contains("Trail"))part.gameObject.SetActive(withTrail);
                return imported;
            }
            if(!cubeMaterial){cubeMaterial=new Material(Shader.Find("Universal Render Pipeline/Unlit"));cubeMaterial.name="Arcane Cube (runtime)";}
            var go=GameObject.CreatePrimitive(PrimitiveType.Cube);go.name=name;
            var collider=go.GetComponent<Collider>();collider.enabled=false;Destroy(collider);
            go.GetComponent<Renderer>().sharedMaterial=cubeMaterial;
            return go;
        }
        private static Vector3 CubeTargetPoint(CharacterHealth target)
        {
            var collider=target.GetComponent<Collider>();
            return collider?collider.bounds.center:target.transform.position+Vector3.up*.6f;
        }
        private void TickCube(float dt)
        {
            dt=Mathf.Max(0,dt);
            int level=Level(SurvivorUpgradeId.ChargedCube);
            if(level<=0){ResetCube();return;}
            StepCubeShots(dt);
            var rule=Settings.epic.chargedCube;
            if (!chargingCube)
            {
                chargingCube = CreateCube("Arcane Cube - charging");
                if (!cubeAudio) cubeAudio = FindAnyObjectByType<MiningAudioManager>();
                // Prepare the regular shot and its repeat while the charge begins.
                while (cubeShots.Count < 2) AddCubeShot();
            }
            chargingCube.SetActive(true);
            if(cubeMaterial)cubeMaterial.color=rule.color;
            cubeCharge=Mathf.Min(Mathf.Max(.1f,rule.chargeSeconds),cubeCharge+dt);
            chargingCube.transform.position=transform.TransformPoint(rule.chargeOffset);
            chargingCube.transform.localScale=Vector3.one*(Mathf.Lerp(rule.startingSize,CubeFullSize,CubeChargeProgress)/Mathf.Max(1,rule.chargeSizeDivisor));
            chargingCube.transform.Rotate(Vector3.up,rule.rotationDegreesPerSecond*dt,Space.World);
            if(CubeChargeProgress<1)return;
            var target = Nearest(transform.position, combat.AttackRange, null);
            var native = NativeHordeRuntime.ActiveRun;
            var handle = native ? native.GetNearestEnemy(transform.position, combat.AttackRange) : default;
            Vector3 destination = target ? CubeTargetPoint(target) : default;
            if (native && native.TryHitCenter(handle, out var point) && (!target ||
                (point - transform.position).sqrMagnitude < (destination - transform.position).sqrMagnitude))
            {
                target = null;
                destination = point;
            }
            else handle = default;
            if (!target && handle.generation == 0) return;
            LaunchCube(target, handle, destination, rule.damage.At(level), 0);
            int repeat = RollAbilityRepeat();
            if (repeat > 0) LaunchCube(target, handle, destination, rule.damage.At(level), repeat);
            cubeCharge=0;chargingCube.SetActive(false);
        }

        private void LaunchCube(CharacterHealth target, EnemyHandle handle, Vector3 destination, float damage, int repeat)
        {
            CubeShot shot = RentCubeShot();

            shot.target=target;shot.targetLease=target?target.PoolLease:0;shot.nativeTarget=handle;shot.destination=destination;shot.damage=damage;shot.radius=CubeBlastRadius;shot.type=Settings.epic.chargedCube.damageType;
            shot.repeatLevel = repeat;
            Vector3 origin = chargingCube.transform.position;
            if (repeat > 0) origin += transform.right * Mathf.Clamp(CubeFullSize * .35f, .15f, .6f);
            shot.pose.SetPositionAndRotation(origin,chargingCube.transform.rotation);
            shot.pose.localScale=Vector3.one*CubeFullSize;shot.visual.SetActive(true);shot.active=true;
            shot.remaining=Mathf.Max(.01f,Vector3.Distance(shot.pose.position,shot.destination)/Mathf.Max(.01f,combat.ProjectileSpeed));
            if (repeat == 0) PlayCubeSound(false,shot.pose.position);
            CubesLaunched++;
        }
        private void StepCubeShots(float dt)
        {
            foreach(var shot in cubeShots){if(!shot.active)continue;
                var native = NativeHordeRuntime.ActiveRun;
                if (native && native.TryHitCenter(shot.nativeTarget, out var current)) shot.destination = current;
                else
                {
                    shot.nativeTarget = default;
                    if (!shot.target || shot.target.PoolLease != shot.targetLease || !shot.target.IsTargetable)
                    {
                        var previous = shot.target;
                        shot.target = Nearest(shot.pose.position, combat.AttackRange, previous);
                        shot.targetLease = shot.target ? shot.target.PoolLease : 0;
                    }
                    if (shot.target) shot.destination = CubeTargetPoint(shot.target);
                    else if (native)
                    {
                        shot.nativeTarget = native.GetNearestEnemy(shot.pose.position, combat.AttackRange);
                        if (native.TryHitCenter(shot.nativeTarget, out var retarget)) shot.destination = retarget;
                    }
                }
                var direction=shot.destination-shot.pose.position;if(direction.sqrMagnitude>.0001f)shot.pose.rotation=Quaternion.LookRotation(direction);
                shot.pose.position=Vector3.Lerp(shot.pose.position,shot.destination,Mathf.Clamp01(dt/Mathf.Max(.0001f,shot.remaining)));
                shot.remaining-=dt;if(shot.remaining>0)continue;
                shot.active=false;shot.visual.SetActive(false);PlayCubeSound(true,shot.destination);cubeVictims.Clear();
                int critTier = CombatCritical.RollAbility(gameObject);
                float critMultiplier = stats ? stats.CriticalMultiplier : 2f;
                if (native)
                {
                    native.QuerySphere(shot.destination, shot.radius + 2f, nativeCubeVictims);
                    var world = native.Enemies;
                    foreach (var handle in nativeCubeVictims)
                    {
                        int i = world.Resolve(handle);
                        if (i < 0 || (native.TryHitCenter(handle, out var center) &&
                            (center - shot.destination).sqrMagnitude > shot.radius * shot.radius)) continue;
                        float damage = shot.damage + Mathf.Max(0f, world.maxHPs[i] - world.currentHPs[i]) * .1f;
                        if (shot.repeatLevel > 0) damage = RepeatedAbilityDamage(damage, shot.repeatLevel);
                        native.Damage(handle, CombatCritical.Scale(damage, critMultiplier, critTier), shot.type, gameObject, critTier);
                    }
                    nativeCubeVictims.Clear();
                }
                foreach(var target in CharacterHealth.HostileWorldBarActors)
                    if(target&&target.isActiveAndEnabled&&target.IsTargetable&&(CubeTargetPoint(target)-shot.destination).sqrMagnitude<=shot.radius*shot.radius)cubeVictims.Add(target);
                foreach (var target in cubeVictims)
                {
                    if (!target || !target.IsTargetable) continue;
                    float damage = shot.damage + Mathf.Max(0, target.MaxHealth - target.Health) * .1f;
                    if (shot.repeatLevel > 0) damage = RepeatedAbilityDamage(damage, shot.repeatLevel);
                    target.DealDamageWithTrueBonus(CombatCritical.Scale(damage, critMultiplier, critTier), shot.type, gameObject, 0, false, false, true, critTier);
                }
            }
        }
        private void ResetCube()
        {
            cubeCharge=0;if(chargingCube)chargingCube.SetActive(false);
            foreach(var shot in cubeShots){shot.active=false;if(shot.visual)shot.visual.SetActive(false);}
        }
        private void DestroyCube()
        {
            if(chargingCube)Destroy(chargingCube);
            foreach(var shot in cubeShots)if(shot.visual)Destroy(shot.visual);
            if(cubeMaterial)Destroy(cubeMaterial);
        }
    }
}
