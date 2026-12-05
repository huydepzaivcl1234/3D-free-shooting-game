using System.Collections.Generic;
using UnityEngine;
using MiningSimulator.Ores;

namespace GameData.Player.Script
{
    public enum ProjectileElement { None, Fire, Ice }
    [DisallowMultipleComponent,RequireComponent(typeof(SurvivorAbilities))]
    public sealed partial class SurvivorAutoCombat : MonoBehaviour
    {
        [HideInInspector] public SurvivorCombatData data;
        [Header("SFX")]
        public AudioClip shotSfx;
        public AudioClip[] impactSfx=System.Array.Empty<AudioClip>();
        [Range(0,1)] public float shotVolume=.7f,impactVolume=.65f;
        private MiningAudioManager audioManager;
        private int lastImpact=-1;
        public int ShotSoundsPlayed{get;private set;}
        public int ImpactSoundsPlayed{get;private set;}
        public int IgniteSoundsPlayed{get;private set;}
        private AudioSource frostVoice;
        private float nextFrostSound;
        public int FrostSoundsPlayed{get;private set;}
        public void PlayFrostbite(Vector3 position)
        {
            var rule=Stats?Stats.AbilityData.epic.frostbite:SurvivorAbilityData.Fallback.epic.frostbite;
            if(!audioManager||!rule.sound||Time.time<nextFrostSound||frostVoice&&frostVoice.isPlaying)return;
            if(!frostVoice){var go=new GameObject("Frostbite SFX - single voice");go.transform.SetParent(pool.transform,false);frostVoice=go.AddComponent<AudioSource>();frostVoice.playOnAwake=false;frostVoice.loop=false;}
            frostVoice.transform.position=position;audioManager.RegisterWorldSfxSource(frostVoice,rule.volume);frostVoice.clip=rule.sound;frostVoice.pitch=1;frostVoice.Play();nextFrostSound=Time.time+rule.soundInterval;FrostSoundsPlayed++;
        }
        public void PlayIgnite(Vector3 position)
        {
            var rule=Stats?Stats.AbilityData.common.ignite:SurvivorAbilityData.Fallback.common.ignite;
            if(!audioManager||rule.sounds==null||rule.sounds.Length==0)return;
            var clip=rule.sounds[Random.Range(0,rule.sounds.Length)];
            if(clip){audioManager.PlayWorldSfx(clip,position,rule.volume);IgniteSoundsPlayed++;}
        }
        [Tooltip("Chọn PlayerArmature trong Scene và bật Gizmos để xem tầm đánh.")]
        public bool drawAttackRange = true;
        public Color attackRangeColor = new Color(1f, .75f, .1f, .8f);
        private PlayerStats stats;
        private PlayerStats Stats => stats ? stats : stats = GetComponent<PlayerStats>();
        private SurvivorCombatData Core => data;
        public float BaseDamage => Core && Core.energyOrb ? Core.energyOrb.baseDamage + (Stats ? Stats.UpgradeBonus(SurvivorUpgradeId.OrbDamage) : 0f) : Core ? Mathf.Max(0f, Core.damage) : data ? data.damage : 20f;
        public float AttackRange => (Core ? Mathf.Max(.1f, Core.range) : data ? data.range : 13f) * AttackRangeMultiplier;
        internal float AttackRangeMultiplier => (1f + (Stats ? Stats.UpgradeBonus(SurvivorUpgradeId.AttackRange) : 0f) * .01f) *
            (Stats ? Stats.OvertimeMultiplier : 1f);
        internal float WeaponReach(float localReach) => Mathf.Min(AttackRange, localReach * AttackRangeMultiplier);
        public float BaseFireRate => Core ? Mathf.Max(.01f,Core.attackSpeed) : data ? Mathf.Max(.01f,data.attackSpeed) : 1f/.65f;
        public float BaseProjectileSpeed => Core && Core.energyOrb ? Core.energyOrb.projectileSpeed * (1f + (Stats ? Stats.UpgradeBonus(SurvivorUpgradeId.OrbSpeed) : 0f) * .01f) : Core ? Mathf.Max(.1f, Core.projectileSpeed) : data ? data.projectileSpeed : 22f;
        private CharacterHealth health;
        private MiningCardSystem cards;
        private UiPanelCoordinator ui;
        private GameMainMenu menu;
        private readonly RaycastHit[] hits=new RaycastHit[96];
        private readonly List<Bolt> bolts=new();
        private readonly Dictionary<GameObject, Stack<Bolt>> freeBolts = new();
        private int allocatedBolts;
        private Mesh boltMesh;
        private readonly List<CharacterHealth> splash=new();
        private int enemyLayerMask;
        private readonly List<CharacterHealth> attackCandidates = new(128);
        private readonly List<EnemyHandle> nativeCandidates = new(NativeHordeRuntime.DefaultCapacity);
        private NativeHordeRuntime nativeHitSource;
        private int lastNativeHits;
        internal Vector3? NativeAimPoint { get; private set; }
        private List<CharacterHealth> volleyTargets;
        private Material material,impactMaterial;
        private readonly List<ImpactFlash> impacts=new();
        private sealed class ImpactParticles {public GameObject go;public ParticleSystem[] particles;public float remaining,duration;}
        private readonly List<ImpactParticles> impactParticles=new();
        public int ImpactParticlesPlayed {get;private set;}
        public int ImpactFlashesPlayed {get;private set;}
        public int ActiveImpactFlashes {get {int count=0;foreach(var flash in impacts)if(flash.go.activeSelf)count++;return count;}}
        private sealed class ImpactFlash {public GameObject go;public Transform transform;public Renderer renderer;public Color color;public float remaining,duration,size;}
        private MaterialPropertyBlock boltColor;
        private GameObject pool;
        private float nextAttack;
        private SurvivorAbilities abilities;
        public float ProjectileRadius=>(data && data.energyOrb ? data.energyOrb.radius : data ? data.projectileRadius : .1f) *
            (1f + (Stats ? Stats.UpgradeBonus(SurvivorUpgradeId.ProjectileSize) + Stats.UpgradeBonus(SurvivorUpgradeId.OrbSize) : 0f) * .01f) *
            (Stats ? Stats.WeaponSizeMultiplier : 1f);
        public CharacterHealth CurrentTarget {get;private set;}
        public int VolleysFired {get;private set;}
        public int HitsLanded {get;private set;}
        public int ActiveProjectiles
        {
            get
            {
                int count = 0;
                foreach (var bolt in bolts) if (bolt != null) count++;
                return count;
            }
        }
        public float EffectiveDamage=>Stats?Stats.CalculateSurvivorDamage(BaseDamage):BaseDamage;
        public float AttackInterval=>1f/ShotsPerSecond;
        public float ShotsPerSecond => OrbShotsPerSecond();
        internal float OrbShotsPerSecond(float bonusPercent = 0f)
        {
            float rate = Stats ? Stats.CalculateAttacksPerSecond(bonusPercent) : data ? data.AttacksPerSecond(bonusPercent) : BaseFireRate;
            return rate * (data && data.energyOrb ? Mathf.Max(.01f, data.energyOrb.fireRateMultiplier) : 1f);
        }
        public int TrueProjectileCount=>Stats&&Stats.UpgradeLevel(SurvivorUpgradeId.TrueBarrage)>0?Mathf.Clamp(Mathf.RoundToInt(Stats.AbilityData.epic.trueBarrage.projectileCount.At(Stats.UpgradeLevel(SurvivorUpgradeId.TrueBarrage))),0,SurvivorUpgradeData.LevelCap):0;
        private int ElementalProjectileCount=>(Stats&&Stats.UpgradeLevel(SurvivorUpgradeId.Burn)>0?1:0)+(Stats&&Stats.UpgradeLevel(SurvivorUpgradeId.Frostbite)>0?1:0);
        public int ProjectileCount=>OrbProjectileCount+ElementalProjectileCount+(Stats&&Stats.UpgradeLevel(SurvivorUpgradeId.TwinMagic)>0?1:0)+TrueProjectileCount;
        private int PoolLimit=>Mathf.Max(data.poolCapacity,ProjectileCount*Mathf.CeilToInt(AttackRange/Mathf.Max(.1f,ProjectileSpeed)/AttackInterval+2)+(Stats?Mathf.Clamp(Stats.AbilityData.common.orbBarrage.orbCount,1,99):5));
        public float ProjectileSpeed=>BaseProjectileSpeed*(Stats?Stats.GunBulletSpeedMultiplier:1);
        public bool CanAttack=>enabled&&data&&health&&health.Health>0&&Time.timeScale>0&&!(cards&&cards.IsChoosing)&&!(ui&&ui.BlocksGameplay)&&!(menu&&menu.IsOpen);
        private sealed class Bolt {public GameObject go,visual,prefab;public Transform transform;public Renderer renderer;public Color color;public TrailRenderer trail;public CharacterHealth target;public float damage,remaining;public bool secondary,canBounce,abilityProc,giant;public CombatDamageType type;public ProjectileElement element;public int spawnFrame,critTier;public uint targetLease;}

        private float ProjectileCriticalChance(PlayerSupportUpgrades support) =>
            (Stats ? Stats.CriticalChance : (data ? data.criticalChancePercent : 0f) * .01f) +
            (support ? support.Level(SupportUpgradeId.ProjectileCrit) : 0) * .01f;
        private HomingRocketSystem rockets;

        private void Awake()
        {
            enemyLayerMask = LayerMask.GetMask("Enemy");
            audioManager=FindAnyObjectByType<MiningAudioManager>();
            foreach (var clip in impactSfx)
                if (clip && clip.loadState == AudioDataLoadState.Unloaded) clip.LoadAudioData();
            abilities=GetComponent<SurvivorAbilities>();stats=GetComponent<PlayerStats>();if(stats&&stats.CoreData)data=stats.CoreData;health=GetComponent<CharacterHealth>();
            cards=FindAnyObjectByType<MiningCardSystem>();ui=FindAnyObjectByType<UiPanelCoordinator>();menu=FindAnyObjectByType<GameMainMenu>();
            if(!data){enabled=false;return;}
            InitializeRapier();
            if (data.rocket && Stats) rockets = new HomingRocketSystem(data.rocket, Stats, gameObject);
            pool=new GameObject("Survivor Energy Projectiles");
            var shader=Shader.Find("Universal Render Pipeline/Unlit");
            material=new Material(shader){name="Survivor projectile runtime"};material.SetColor("_BaseColor",data.projectileColor);
            impactMaterial=new Material(shader){name="Survivor impact runtime"};
            impactMaterial.SetOverrideTag("RenderType","Transparent");impactMaterial.SetFloat("_Surface",1);impactMaterial.SetFloat("_SrcBlend",(float)UnityEngine.Rendering.BlendMode.SrcAlpha);impactMaterial.SetFloat("_DstBlend",(float)UnityEngine.Rendering.BlendMode.One);impactMaterial.SetFloat("_ZWrite",0);impactMaterial.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");impactMaterial.renderQueue=(int)UnityEngine.Rendering.RenderQueue.Transparent;
        }
        private Vector3 Origin=>transform.position+Vector3.up*1.0f;
        private static Vector3 Point(CharacterHealth target) => SurvivorTargetQuery.HitCenter(target);
        private void Update()
        {
            var native = NativeHordeRuntime.ActiveRun;
            if (nativeHitSource != native) { nativeHitSource = native; lastNativeHits = 0; }
            if (native)
            {
                HitsLanded += Mathf.Max(0, native.HitsApplied - lastNativeHits);
                lastNativeHits = native.HitsApplied;
            }
            NativeAimPoint = null;
            StepImpactFlashes(Time.deltaTime);
            if(!CanAttack){nextAttack=Time.time;CurrentTarget=null;if(!health||health.Health<=0){ClearBolts();ClearRapier();rockets?.Clear();}return;}
            StepBolts(Time.deltaTime);
            var alune=GetComponent<AlunePlayerEffect>();if(alune&&alune.IsStunned){nextAttack=Time.time;CurrentTarget=null;return;}
            TickRapier(native);
            if (rockets != null && Stats.RocketLevel > 0)
                rockets.Tick(native, transform.position, AttackRangeMultiplier, ShotsPerSecond / BaseFireRate, Time.deltaTime);
            float range = data.energyOrb ? OrbAcquireRange : AttackRange;
            if (native && (native.EnemyCount > 0 || data.energyOrb) && CharacterHealth.ActiveLegacyMonsters.Count == 0)
            {
                CurrentTarget = null;
                FireNativeVolley(native, range, range * range);
                return;
            }
            float nearest = range * range;
            bool firing = Time.time >= nextAttack;
            Vector3 position = transform.position;
            Vector3 origin = position + Vector3.up;
            SurvivorTargetQuery.Collect(attackCandidates, position, range);
            CurrentTarget = null;
            (volleyTargets ??= new()).Clear();
            foreach (var target in attackCandidates)
            {
                float distance = (target.transform.position - position).sqrMagnitude;
                if (!firing && distance > nearest) continue;
                Vector3 path = Point(target) - origin;
                if (FirstCollision(origin, path, path.magnitude, out var hit) && hit != target) continue;
                if (firing) volleyTargets.Add(target);
                if (distance <= nearest)
                {
                    nearest = distance;
                    CurrentTarget = target;
                }
            }
            attackCandidates.Clear();
            if (native && native.HostileCount > 0 && FireNativeVolley(native, range, nearest))
            {
                CurrentTarget = null;
                return;
            }
            if(!CurrentTarget || Time.time<nextAttack)return;
            float interval=AttackInterval;
            // Preserve cadence across target changes; a new encounter fires immediately.
            nextAttack=Time.time-nextAttack>interval?Time.time+interval:nextAttack+interval;
            VolleysFired++;
            if(audioManager&&shotSfx){audioManager.PlayWorldSfx(shotSfx,Origin,shotVolume);ShotSoundsPlayed++;}
            volleyTargets.Sort((a,b)=>(a.transform.position-transform.position).sqrMagnitude.CompareTo((b.transform.position-transform.position).sqrMagnitude));CurrentTarget=volleyTargets[0];
            int twin=Stats?Stats.UpgradeLevel(SurvivorUpgradeId.TwinMagic):0;
            int extras=TrueProjectileCount+(twin>0?1:0)+ElementalProjectileCount;
            Launch(CurrentTarget,EffectiveDamage,origin:Origin);
            if(twin>0)Launch(volleyTargets.Count>1?volleyTargets[1]:CurrentTarget,Stats.AbilityData.rare.twinMagic.flatDamage+Stats.AbilityData.rare.twinMagic.baseDamagePercent*.01f*BaseDamage,true,CombatDamageType.Magic,false,BonusProjectileOrigin(0,extras,CurrentTarget));
            int extra=TrueProjectileCount;
            for(int i=0;i<extra;i++){
                var target=volleyTargets.Count>1?volleyTargets[1+i%(volleyTargets.Count-1)]:CurrentTarget;
                Launch(target,EffectiveDamage*Stats.AbilityData.epic.trueBarrage.attackDamagePercent*.01f,true,CombatDamageType.True,false,BonusProjectileOrigin(i+(twin>0?1:0),extras,CurrentTarget));
            }
            int elementIndex=TrueProjectileCount+(twin>0?1:0);
            if(Stats&&Stats.UpgradeLevel(SurvivorUpgradeId.Burn)>0)Launch(CurrentTarget,EffectiveDamage,true,origin:BonusProjectileOrigin(elementIndex++,extras,CurrentTarget),element:ProjectileElement.Fire);
            if(Stats&&Stats.UpgradeLevel(SurvivorUpgradeId.Frostbite)>0)Launch(CurrentTarget,EffectiveDamage,true,origin:BonusProjectileOrigin(elementIndex,extras,CurrentTarget),element:ProjectileElement.Ice);
        }
        private bool FireNativeVolley(NativeHordeRuntime native, float range, float best)
        {
            Vector3 root = transform.position, origin = Origin;
            if (data.energyOrb) return FireEnergyOrbVolley(native, data.energyOrb, range, best);
            native.QuerySphere(root, range, nativeCandidates);
            foreach (var handle in nativeCandidates)
            {
                if (!native.TryPosition(handle, out var point)) continue;
                float distance = (point - root).sqrMagnitude;
                if (distance > best) continue;
                if (!native.TryHitCenter(handle, out point)) continue;
                if (!native.ClearShot(origin, point, ProjectileRadius)) continue;
                NativeAimPoint = point;
                best = distance;
            }
            nativeCandidates.Clear();
            if (!NativeAimPoint.HasValue) return false;
            if (Time.time < nextAttack) return true;
            var support = Stats ? Stats.Support : null;
            float crit = ProjectileCriticalChance(support);
            float impulse = support ? MonsterTerrainRules.StandardImpactSpeed *
                support.Scaled(SupportUpgradeId.ProjectileKnockback, 1f, .25f) * .01f : 0f;
            Vector3 direction = NativeAimPoint.Value - origin;
            float lifetime = Mathf.Max(.04f, range / ProjectileSpeed);
            var balance = Stats ? Stats.AbilityData : SurvivorAbilityData.Fallback;
            int ricochet = Stats ? Stats.UpgradeLevel(SurvivorUpgradeId.Ricochet) : 0;
            int split = Stats ? Stats.UpgradeLevel(SurvivorUpgradeId.SplitShot) : 0;
            var bounce = ricochet > 0 ? balance.uncommon.ricochet : balance.common.chainShot;
            var impact = new ProjectileManager.Impact
            {
                bounceRange = range,
                attackRange = range,
                bounceDamage = bounce.baseDamagePercent * .01f * BaseDamage + bounce.flatDamage.At(Mathf.Max(ricochet, split))
            };
            int bounces = ricochet > 0 || split > 0 ? 1 : 0;
            if (!native.Fire(origin, direction, ProjectileSpeed, ProjectileRadius, EffectiveDamage, lifetime,
                    gameObject, critChance: crit, critMult: Stats ? Stats.CriticalMultiplier : 2f, knockback: impulse, bounces: bounces, impact: impact, visual: ProjectilePrefab)) return false;
            FireNativeExtras(native, origin, direction, lifetime, balance, impact, ricochet);
            float interval = AttackInterval;
            nextAttack = Time.time - nextAttack > interval ? Time.time + interval : nextAttack + interval;
            VolleysFired++;
            if (audioManager && shotSfx) { audioManager.PlayWorldSfx(shotSfx, origin, shotVolume); ShotSoundsPlayed++; }
            return true;
        }

        private void FireNativeExtras(NativeHordeRuntime native, Vector3 origin, Vector3 direction, float lifetime,
            SurvivorAbilityData balance, ProjectileManager.Impact impact, int ricochet)
        {
            if (Stats)
            {
                int twin = Stats.UpgradeLevel(SurvivorUpgradeId.TwinMagic);
                if (twin > 0)
                    native.Fire(origin, direction, ProjectileSpeed, ProjectileRadius, balance.rare.twinMagic.flatDamage +
                        balance.rare.twinMagic.baseDamagePercent * .01f * BaseDamage, lifetime, gameObject, CombatDamageType.Magic, visual: ProjectilePrefab);
                for (int i = 0; i < TrueProjectileCount; i++)
                    native.Fire(origin, direction, ProjectileSpeed, ProjectileRadius, EffectiveDamage *
                        balance.epic.trueBarrage.attackDamagePercent * .01f, lifetime, gameObject, CombatDamageType.True, visual: ProjectilePrefab);
                int burn = Stats.UpgradeLevel(SurvivorUpgradeId.Burn);
                if (burn > 0)
                {
                    var rule = balance.common.ignite;
                    var fire = impact;
                    fire.burnDamage = rule.flatDamage.At(burn);
                    fire.burnMaxHealth = rule.enemyMaxHealthPercent * .01f;
                    fire.burnInterval = rule.tickInterval;
                    fire.burnDuration = rule.duration;
                    native.Fire(origin, direction, ProjectileSpeed, ProjectileRadius, EffectiveDamage, lifetime,
                        gameObject, bounces: ricochet > 0 ? 1 : 0, impact: fire, visual: data.fireProjectilePrefab ? data.fireProjectilePrefab : ProjectilePrefab);
                }
                int frost = Stats.UpgradeLevel(SurvivorUpgradeId.Frostbite);
                if (frost > 0)
                {
                    var rule = balance.epic.frostbite;
                    var ice = impact;
                    ice.slowDuration = rule.duration;
                    ice.slowMultiplier = 1f - rule.slowPercent * .01f;
                    ice.damageTaken = rule.damageTakenPercent.At(frost) * .01f;
                    native.Fire(origin, direction, ProjectileSpeed, ProjectileRadius, EffectiveDamage, lifetime,
                        gameObject, bounces: ricochet > 0 ? 1 : 0, impact: ice, visual: data.iceProjectilePrefab ? data.iceProjectilePrefab : ProjectilePrefab);
                }
            }
        }

        public Vector3 BonusProjectileOrigin(int index,int count,CharacterHealth target)
        {
            Vector3 forward=Vector3.ProjectOnPlane(target?Point(target)-Origin:transform.forward,Vector3.up).normalized;
            if(forward.sqrMagnitude<.001f)forward=transform.forward;
            Vector3 right=Vector3.Cross(Vector3.up,forward);
            float angle=(count<=1?90f:Mathf.Lerp(60f,300f,Mathf.Clamp01((float)index/(count-1))))*Mathf.Deg2Rad;
            float radius=Mathf.Max(.9f,ProjectileRadius*2f)*(Stats?Stats.BodySizeMultiplier:1f);
            return Origin+(right*Mathf.Sin(angle)+forward*Mathf.Cos(angle))*radius+Vector3.up*(.1f*(index%3));
        }
        private bool FirstCollision(Vector3 origin, Vector3 direction, float distance, out CharacterHealth target)
        {
            target = null;
            if (distance <= 0f) return false;
            direction /= distance;
            float nearest = distance + .001f;
            float radius = ProjectileRadius;
            var manager = EnemyManager.Instance;
            int layers = data.hitLayers;
            // This roster supplies every hostile on the Enemy layer through the grid.
            int physicsLayers = manager && CharacterHealth.ActiveLegacyMonsters.Count == 0 &&
                MonsterSpawnZone.HasHordeOnlyRoster(gameObject.scene) ? layers & ~enemyLayerMask : layers;
            int count = Physics.SphereCastNonAlloc(origin, radius, direction, hits, distance, physicsLayers,
                QueryTriggerInteraction.Collide);
            bool blocked = false;
            for (int i = 0; i < count; i++)
            {
                var hit = hits[i];
                if (hit.distance >= nearest || hit.transform.IsChildOf(transform) || MonsterHitbox.IgnoreShot(hit.collider)) continue;
                var victim = hit.collider.GetComponentInParent<CharacterHealth>();
                if (victim && SurvivorTargetQuery.UsesGrid(victim)) continue;
                if (hit.collider.isTrigger && (!victim || !victim.IsMonster)) continue;
                nearest = hit.distance;
                target = victim;
                blocked = true;
            }
            if (manager && manager.CastProjectile(origin, direction, nearest, radius, layers, out var horde, out _))
            {
                target = horde;
                return true;
            }
            return blocked;
        }
        public GameObject ProjectilePrefab
        {
            get{
                var style=data.projectileAppearance;
                if(style==ProjectileAppearance.Automatic)style=ProjectileAppearance.Normal;
                return style==ProjectileAppearance.Ice?data.iceProjectilePrefab:style==ProjectileAppearance.Fire?data.fireProjectilePrefab:style==ProjectileAppearance.Toxic?data.toxicProjectilePrefab:data.normalProjectilePrefab;
            }
        }
        public void Launch(CharacterHealth target,float damage,bool secondary=false,CombatDamageType type=CombatDamageType.Physical,bool canBounce=true,Vector3? origin=null,bool abilityProc=false,ProjectileElement element=ProjectileElement.None)
        {
            if (!target || !target.IsTargetable || !pool) return;
            var support = Stats ? Stats.Support : null;
            bool giant = false;
            if (support)
            {
                int level = support.Level(SupportUpgradeId.GiantProjectile);
                giant = level > 0 && Random.value < .1f;
                if (giant) damage = damage * 1.35f + EffectiveDamage * .15f + level - 1;
            }
            float chance = ProjectileCriticalChance(support);
            int tier = chance > 0f ? CombatCritical.RollTier(chance, Random.value) : 0;
            LaunchBolt(target, CombatCritical.Scale(damage, Stats ? Stats.CriticalMultiplier : 2f, tier), secondary, type, canBounce, origin, abilityProc, element, giant, tier);
        }

        private void LaunchBolt(CharacterHealth target, float damage, bool secondary, CombatDamageType type,
            bool canBounce, Vector3? origin, bool abilityProc, ProjectileElement element, bool giant, int critTier)
        {
            if (!target || !target.IsTargetable || !pool) return;
            var prefab=element==ProjectileElement.Fire?data.fireProjectilePrefab:element==ProjectileElement.Ice?data.iceProjectilePrefab:ProjectilePrefab;
            int limit = PoolLimit;
            Bolt bolt=RentBolt(prefab, limit);
            if(bolt==null)
            {
                if(allocatedBolts>=limit)return;
                GameObject go;
                if (!boltMesh)
                {
                    go = GameObject.CreatePrimitive(PrimitiveType.Sphere);
                    boltMesh = go.GetComponent<MeshFilter>().sharedMesh;
                    var collider = go.GetComponent<Collider>();
                    collider.enabled = false;
                    Destroy(collider);
                }
                else
                {
                    go = new GameObject("Energy bolt", typeof(MeshFilter), typeof(MeshRenderer));
                    go.GetComponent<MeshFilter>().sharedMesh = boltMesh;
                }
                go.name="Energy bolt";go.transform.SetParent(pool.transform);
                go.transform.localScale=Vector3.one*data.projectileRadius*2;go.GetComponent<Renderer>().sharedMaterial=material;
                var trail=go.AddComponent<TrailRenderer>();trail.sharedMaterial=material;trail.time=data.projectileTrailSeconds;trail.startWidth=data.projectileRadius*data.projectileTrailWidth;trail.endWidth=0;trail.minVertexDistance=.04f;trail.shadowCastingMode=UnityEngine.Rendering.ShadowCastingMode.Off;
                bolt=new Bolt{go=go,transform=go.transform,renderer=go.GetComponent<Renderer>(),trail=trail};
                allocatedBolts++;
            }
            if(bolt.prefab!=prefab){if(bolt.visual)Destroy(bolt.visual);bolt.visual=prefab?Instantiate(prefab,bolt.transform,false):null;bolt.prefab=prefab;}
            bolt.renderer.enabled=!prefab;bolt.trail.enabled=!prefab;
            Vector3 start=origin??Origin;
            bolt.spawnFrame=Time.frameCount;bolt.go.SetActive(true);bolt.transform.position=start;var direction=Point(target)-start;if(direction.sqrMagnitude>.0001f)bolt.transform.rotation=Quaternion.LookRotation(direction);
            bolt.target=target;bolt.targetLease=target.PoolLease;bolt.damage=damage;bolt.secondary=secondary;bolt.type=type;bolt.canBounce=canBounce;bolt.abilityProc=abilityProc;bolt.element=element;
            bolt.giant = giant;
            bolt.critTier = critTier;
            float radius = ProjectileRadius * (giant ? 1.35f : 1f);
            bolt.transform.localScale = Vector3.one * radius * 2f;
            bolt.trail.time = data.projectileTrailSeconds;
            bolt.trail.startWidth = radius * data.projectileTrailWidth;
            Color color=abilityProc?Color.cyan:type==CombatDamageType.True?Color.white:type==CombatDamageType.Magic?new Color(.55f,.65f,1f):secondary?new Color(1f,.9f,.3f):data.projectileColor;
            if(prefab)color=prefab==data.iceProjectilePrefab?new Color(.5f,.95f,1):prefab==data.fireProjectilePrefab?new Color(1,.6f,.08f):prefab==data.toxicProjectilePrefab?new Color(.5f,1,.08f):new Color(.5f,.7f,1);
            boltColor??=new MaterialPropertyBlock();boltColor.SetColor("_BaseColor",color);bolt.color=color;bolt.renderer.SetPropertyBlock(boltColor);
            bolt.trail.SetPropertyBlock(boltColor);bolt.trail.startColor=bolt.trail.endColor=Color.white;
            bolt.remaining=Mathf.Max(.03f,Vector3.Distance(Point(target),start)/ProjectileSpeed);bolt.trail.Clear();
            bolts.Add(bolt);
        }

        private GameObject PrefabKey(GameObject prefab) => prefab ? prefab : pool;

        private Bolt RentBolt(GameObject prefab, int limit)
        {
            if (freeBolts.TryGetValue(PrefabKey(prefab), out var matching) && matching.Count > 0)
                return matching.Pop();
            if (allocatedBolts < limit) return null;
            foreach (var bucket in freeBolts.Values)
                if (bucket.Count > 0) return bucket.Pop();
            return null;
        }

        private void ReleaseBolt(int index)
        {
            var bolt = bolts[index];
            bolts[index] = null;
            bolt.target = null;
            bolt.go.SetActive(false);
            var key = PrefabKey(bolt.prefab);
            if (!freeBolts.TryGetValue(key, out var bucket))
                freeBolts.Add(key, bucket = new Stack<Bolt>());
            bucket.Push(bolt);
        }

        private void StepBolts(float dt)
        {
            int activeAtStart = bolts.Count;
            for(int index=0;index<activeAtStart && index<bolts.Count;index++)
            {
                var b=bolts[index];if(b==null||b.spawnFrame==Time.frameCount)continue;
                var target=b.target;
                if(!target||target.PoolLease!=b.targetLease||!target.isActiveAndEnabled||!target.IsTargetable){
                    // Bonus bolts can outlive the enemy killed by an earlier bolt.
                    target=b.secondary?SurvivorAbilities.Nearest(b.transform.position,AttackRange,target):null;
                    if(!target){ReleaseBolt(index);continue;}
                    b.target=target;b.targetLease=target.PoolLease;b.remaining=Mathf.Max(.03f,Vector3.Distance(Point(target),b.transform.position)/ProjectileSpeed);
                }
                Vector3 destination=Point(target);Vector3 incoming=b.transform.position-destination;if(incoming.sqrMagnitude>.0001f)b.transform.rotation=Quaternion.LookRotation(-incoming);
                // A locked shot meets its target at the scheduled arrival, even after a sharp turn.
                b.transform.position=Vector3.Lerp(b.transform.position,destination,Mathf.Clamp01(dt/Mathf.Max(.001f,b.remaining)));
                b.remaining-=dt;
                float radius = ProjectileRadius * (b.giant ? 1.35f : 1f);
                if(b.remaining>0 && Vector3.SqrMagnitude(b.transform.position-destination)>radius*radius)continue;
                Vector3 hitPoint=b.transform.position;Vector3 flashPoint=ImpactSurface(target,destination,incoming);
                // Damage/death callbacks may remove the victim; release the slot before spawning a bounce.
                float damage=b.damage;int critTier=b.critTier;bool secondary=b.secondary,canBounce=b.canBounce,proc=b.abilityProc;var type=b.type;var element=b.element;var impactColor=b.color;
                ReleaseBolt(index);
                float dealt=target.DealDamageWithTrueBonus(damage,type,gameObject,0,!secondary,false,proc,critTier, weaponHit: data.energyOrb && !secondary && !proc);
                if(dealt>0)
                {
                    HitsLanded++;PlayContactImpact(flashPoint,incoming,impactColor);
                    if(abilities)abilities.ProjectileHit(target,damage,dealt,secondary,canBounce,hitPoint,element);
                    var support = Stats ? Stats.Support : null;
                    if (support && target && target.IsTargetable)
                    {
                        float push = support.Scaled(SupportUpgradeId.ProjectileKnockback, 1f, .25f);
                        if (push > 0f) PlayerSupportUpgrades.Knockback(target, target.transform.position + incoming,
                            MonsterTerrainRules.StandardImpactSpeed * push * .01f);
                    }
                    // Larger projectiles damage every target overlapping their impact sphere.
                    if(radius > ProjectileRadius || Stats&&Stats.UpgradeLevel(SurvivorUpgradeId.ProjectileSize)>0)
                    {
                        SurvivorTargetQuery.Collect(splash, hitPoint, radius, aimCenter: true, exclude: target);
                        foreach(var other in splash)if(other&&other.IsTargetable)other.DealDamageWithTrueBonus(damage,type,gameObject,0f,critTier:critTier);
                    }
                }
            }
            // Compact after hit callbacks because a bounce can rent the released slot in the same frame.
            int write = 0;
            for (int read = 0; read < bolts.Count; read++)
                if (bolts[read] != null) bolts[write++] = bolts[read];
            if (write < bolts.Count) bolts.RemoveRange(write, bolts.Count - write);
        }
        private static Vector3 ImpactSurface(CharacterHealth target,Vector3 center,Vector3 incoming)
        {
            var direction=incoming.sqrMagnitude>.0001f?incoming.normalized:Vector3.back;
            var collider=target.GetComponent<Collider>();
            if(collider)return collider.ClosestPoint(center+direction*(collider.bounds.extents.magnitude+1));
            // GPU actors have no collider; place feedback on their visible front, not inside the mesh.
            return center+direction*(.45f*Mathf.Max(.1f,target.transform.lossyScale.x));
        }
        public void PlaySwordImpact(CharacterHealth target,Vector3 contact,Vector3 incoming,Color color)
        {
            PlayContactImpact(contact,incoming,color,.24f);
        }
        internal void PlaySupportShieldBreak(Vector3 point)
        {
            ShowImpactFlash(point, new Color(.76f, .41f, 1f), .85f);
            ShowImpactParticles(point, Vector3.up);
        }

        private void PlayContactImpact(Vector3 point,Vector3 incoming,Color color,float size=0)
        {
            ShowImpactFlash(point,color,size);ShowImpactParticles(point,incoming);
            PlayImpactSound(point);
        }

        private float nextHordeImpactSound;

        internal void PlayHordeImpact(Vector3 point)
        {
            if (Time.unscaledTime < nextHordeImpactSound) return;
            PlayImpactSound(point);
            nextHordeImpactSound = Time.unscaledTime + .045f;
        }

        private void PlayImpactSound(Vector3 point)
        {
            if (!audioManager || impactSfx.Length == 0) return;
            int sample = impactSfx.Length == 1 ? 0 : Random.Range(0, impactSfx.Length - 1);
            if (impactSfx.Length > 1 && sample >= lastImpact) sample++;
            for (int i = 0; i < impactSfx.Length; i++, sample = (sample + 1) % impactSfx.Length)
            {
                if (!impactSfx[sample]) continue;
                lastImpact = sample;
                audioManager.PlayWorldSfx(impactSfx[sample], point, impactVolume);
                ImpactSoundsPlayed++;
                return;
            }
        }
        private void ShowImpactParticles(Vector3 point,Vector3 incoming)
        {
            if(!data.impactParticlePrefab||!pool)return;
            ImpactParticles slot=null;foreach(var item in impactParticles)if(!item.go.activeSelf){slot=item;break;}
            if(slot==null){
                if(impactParticles.Count>=Mathf.Max(8,data.poolCapacity))return;
                var go=Instantiate(data.impactParticlePrefab,pool.transform);go.name="Attack hit particles";go.SetActive(false);
                slot=new ImpactParticles{go=go,particles=go.GetComponentsInChildren<ParticleSystem>(true)};
                foreach(var particle in slot.particles){var main=particle.main;main.loop=false;main.stopAction=ParticleSystemStopAction.None;slot.duration=Mathf.Max(slot.duration,main.startDelay.constantMax+main.duration+main.startLifetime.constantMax);}
                impactParticles.Add(slot);
            }
            slot.go.transform.SetPositionAndRotation(point,Quaternion.LookRotation(incoming.sqrMagnitude>.0001f?incoming.normalized:Vector3.up));slot.go.transform.localScale=Vector3.one*data.impactParticleScale;slot.remaining=slot.duration;slot.go.SetActive(true);
            foreach(var particle in slot.particles){particle.Stop(false,ParticleSystemStopBehavior.StopEmittingAndClear);particle.Play(false);}ImpactParticlesPlayed++;
        }
        private void ShowImpactFlash(Vector3 point,Color color,float sizeOverride=0)
        {
            if(data.impactFlashSeconds<=0||!impactMaterial)return;
            ImpactFlash flash=null;foreach(var item in impacts)if(!item.go.activeSelf){flash=item;break;}
            if(flash==null){
                if(impacts.Count>=Mathf.Max(8,data.poolCapacity))return;
                var go=GameObject.CreatePrimitive(PrimitiveType.Sphere);go.name="Projectile hit flash";go.transform.SetParent(pool.transform,false);
                var collider=go.GetComponent<Collider>();collider.enabled=false;Destroy(collider);
                var renderer=go.GetComponent<Renderer>();renderer.sharedMaterial=impactMaterial;renderer.shadowCastingMode=UnityEngine.Rendering.ShadowCastingMode.Off;renderer.receiveShadows=false;
                flash=new ImpactFlash{go=go,transform=go.transform,renderer=renderer};impacts.Add(flash);
            }
            flash.color=Color.Lerp(color,Color.white,.65f);flash.duration=flash.remaining=data.impactFlashSeconds;flash.size=sizeOverride>0?sizeOverride:ProjectileRadius*2*data.impactFlashSize;
            flash.transform.position=point;flash.transform.localScale=Vector3.one*flash.size;flash.go.SetActive(true);SetImpactColor(flash,1);ImpactFlashesPlayed++;
        }
        private void SetImpactColor(ImpactFlash flash,float alpha)
        {
            boltColor??=new MaterialPropertyBlock();var color=flash.color;color.a=alpha;boltColor.SetColor("_BaseColor",color);flash.renderer.SetPropertyBlock(boltColor);
        }
        private void StepImpactFlashes(float dt)
        {
            foreach(var effect in impactParticles)if(effect.go.activeSelf){effect.remaining-=dt;if(effect.remaining<=0)effect.go.SetActive(false);}
            foreach(var flash in impacts){
                if(!flash.go.activeSelf)continue;flash.remaining=Mathf.Max(0,flash.remaining-dt);
                if(flash.remaining<=0){flash.go.SetActive(false);continue;}
                float progress=1-flash.remaining/flash.duration;flash.transform.localScale=Vector3.one*(flash.size*Mathf.Lerp(1,1.45f,progress));SetImpactColor(flash,1-progress);
            }
        }
        private void OnDrawGizmosSelected()
        {
            if(!drawAttackRange)return;
            Color previous=Gizmos.color;
            Gizmos.color=new Color(attackRangeColor.r,attackRangeColor.g,attackRangeColor.b,.25f);
            Gizmos.DrawWireSphere(transform.position,AttackRange);
#if UNITY_EDITOR
            Color previousHandles=UnityEditor.Handles.color;
            UnityEditor.Handles.color=attackRangeColor;
            UnityEditor.Handles.DrawWireDisc(transform.position+Vector3.up*.03f,Vector3.up,AttackRange);
            UnityEditor.Handles.Label(transform.position+Vector3.right*AttackRange+Vector3.up*.15f,$"Attack range: {AttackRange:0.##} m");
            UnityEditor.Handles.color=previousHandles;
#endif
            if(CurrentTarget){Gizmos.color=attackRangeColor;Gizmos.DrawLine(Origin,Point(CurrentTarget));}
            Gizmos.color=previous;
        }
        private void ClearBolts(){foreach(var effect in impactParticles)if(effect.go)effect.go.SetActive(false);foreach(var flash in impacts)if(flash.go)flash.go.SetActive(false);for(int i=0;i<bolts.Count;i++)if(bolts[i]!=null)ReleaseBolt(i);bolts.Clear();}
        private void OnDisable(){rockets?.Clear();ClearRapier();CurrentTarget=null;ClearBolts();if(frostVoice)frostVoice.Stop();}
        private void OnDestroy(){rockets?.Dispose();DisposeRapier();if(pool)Destroy(pool);if(material)Destroy(material);if(impactMaterial)Destroy(impactMaterial);}
    }
}
