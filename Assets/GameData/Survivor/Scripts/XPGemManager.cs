using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace MiningSimulator.Ores
{
    // TopDownSurvivor moves the camera in LateUpdate at order 10000.
    [DefaultExecutionOrder(10001), DisallowMultipleComponent, RequireComponent(typeof(PlayerStats))]
    public sealed partial class XPGemManager : MonoBehaviour
    {
        internal static event Action<float> XpCollected;

        internal const int Capacity = 250;
        private const float Hover = .25f;
        private const float PickupRadius = .8f;
        private const float MagnetRadius = 5.5f;
        private const float FallDuration = .55f;

        [Serializable]
        public struct Gem
        {
            public Vector3 position;
            public float xp, pullSpeed;
            public int merges;
            public bool falling, magnetized;
            public byte pickupType;
            public GameData.Player.Script.Shipment shipment;
            public float fallTime, fallStartY, groundY;
            public bool nativeMotion;
            public Vector3 nativeVelocity;
            public byte nativeBounce;
            public float nativeRecoil, nativePhase;
            [NonSerialized] public Vector3 trailNear, trailFar;
            [NonSerialized] public bool hasTrail;
        }

        private readonly Gem[] gems = new Gem[Capacity];
        private readonly Matrix4x4[] matrices = new Matrix4x4[Capacity];
        private readonly Matrix4x4[] nearTrail = new Matrix4x4[Capacity];
        private readonly Matrix4x4[] farTrail = new Matrix4x4[Capacity];
        private int count;
        private PlayerStats stats;
        private CharacterHealth health;
        private TerrainGenerator terrain;
        private PickupManager pickups;
        internal PickupManager.RewardScope BatchRewards() => new(pickups);
        private PlayerWallet wallet;
        private Mesh mesh;
        private Material material, nearMaterial, farMaterial;
        private Camera view;
        private GameData.Player.Script.SurvivorDailyLoot chestLoot;
        internal sealed class FreeChest
        {
            public Gem State;
            public bool InFlight;
            public GameObject Visual;
            internal SceneLootPool.Bucket lease;
        }

        internal IReadOnlyList<FreeChest> CourierChests => freeChests;
        internal const float ChestHover = Hover;
        private const float FreeChestRadiusSquared = .81f;
        private const float PickupChimeVolume = .43f;
        private readonly List<FreeChest> freeChests = new();
        private Func<int, bool> openFreeChest;
        private bool nativePickupsUnavailable;
        private MiningAudioManager pickupAudio;
        private AudioSource pickupSound;
        private AudioClip pickupChime;
        private float lastChime = -10f;
        private int pickupChain;

        internal static XPGemManager For(PlayerStats player) =>
            player.TryGetComponent<XPGemManager>(out var manager) ? manager : player.gameObject.AddComponent<XPGemManager>();

        private void Awake()
        {
            stats = GetComponent<PlayerStats>();
            stamina = GetComponent<GameData.Player.Script.AnimationRunMana>();
            health = GetComponent<CharacterHealth>();
            terrain = FindAnyObjectByType<TerrainGenerator>();
            wallet = GetComponent<PlayerWallet>();
            if (!wallet) wallet = FindAnyObjectByType<PlayerWallet>();
            openFreeChest = TryOpenFreeChest;
            pickupChime = Resources.Load<AudioClip>("SurvivorItemPickupChime");
            if (pickupChime)
            {
                pickupSound = gameObject.AddComponent<AudioSource>();
                pickupSound.playOnAwake = false;
                pickupSound.spatialBlend = 0f;
                pickupSound.clip = pickupChime;
                pickupSound.volume = PickupChimeVolume;
                BindPickupAudio();
            }
        }

        private static readonly Unity.Profiling.ProfilerMarker DropRewardsMarker = new("Horde.DropRewards");

        internal void DropRewards(Vector3 position, ref float xp, ref float gold)
        {
            using var sample = DropRewardsMarker.Auto();
            if (!float.IsFinite(xp) || !float.IsFinite(gold) || !PrepareNativePickups()) return;
            float ground = terrain && terrain.TrySamplePickupFloor(position, out var floor)
                ? floor.y + Hover : position.y;
            position.y = Mathf.Max(position.y, ground + .08f);
            if (xp > 0f && gold > 0f && pickups.TryMergePair(position, xp, gold))
            {
                xp = gold = 0f;
                return;
            }
            if (xp > 0f && pickups.Spawn(PickupType.XP, position, xp, ground, true)) xp = 0f;
            if (gold > 0f && pickups.Spawn(PickupType.Gold, position, gold, ground, true)) gold = 0f;
        }

        internal void Drop(Vector3 position, float xp)
        {
            if (xp <= 0f || !float.IsFinite(xp)) return;
            float groundY = terrain && terrain.TrySamplePickupFloor(position, out var floor)
                ? floor.y + Hover : position.y;
            position.y = Mathf.Max(position.y, groundY + .08f);
            if (PrepareNativePickups() && pickups.Spawn(PickupType.XP, position, xp, groundY, drop: true)) return;
            Store(new Gem { position = position, xp = xp, falling = true, fallStartY = position.y, groundY = groundY });
        }

        internal bool PrepareNativePickups()
        {
            if (pickups != null) return true;
            if (nativePickupsUnavailable) return false;
            var billboardShader = Resources.Load<Shader>("SurvivorPickupBillboard");
            if (!HordeIndirectBatch.SupportsDefaultShader() || (billboardShader && !billboardShader.isSupported))
            {
                nativePickupsUnavailable = true;
                return false;
            }
            try
            {
                pickups = new PickupManager(480);
                return true;
            }
            catch (Exception ex) when (ex is ArgumentException or InvalidOperationException or NotSupportedException)
            {
                nativePickupsUnavailable = true;
                Debug.LogWarning($"Indirect pickups are unavailable; using CPU XP and support chests. {ex.Message}", this);
                return false;
            }
        }

        internal bool DropPickup(PickupType type, Vector3 point, float value, bool shareChest = true)
        {
            if (!float.IsFinite(value) || value <= 0f || !float.IsFinite(point.sqrMagnitude)) return false;
            float floor = terrain && terrain.TrySamplePickupFloor(point, out var surface) ? surface.y + Hover : point.y;
            if (type == PickupType.FreeChest)
            {
                if (shareChest && CoopRoom.Playing && !CoopRoom.Guest) CoopRoom.Current.ShareChest(-1, point, false);
                // A progression reward must not be merged into a remote chest by a graphics buffer limit.
                point.y = floor;
                freeChests.Add(new FreeChest
                {
                    State = new Gem { pickupType = (byte)type, position = point, groundY = floor, xp = value }
                });
                return true;
            }
            if (!PrepareNativePickups()) return false;
            point.y = Mathf.Max(point.y, floor + .08f);
            return pickups.Spawn(type, point, value, floor, drop: true);
        }

        private bool TryOpenFreeChest(int rewards)
        {
            if (!chestLoot)
                chestLoot = FindAnyObjectByType<GameData.Player.Script.SurvivorDailyLoot>(FindObjectsInactive.Include);
            return chestLoot && !chestLoot.ClaimsPaidChestInteract && chestLoot.TryPrepareFreeSupportReward(rewards);
        }

        private int FindNearbyFreeChest(Vector3 center)
        {
            int nearest = -1;
            float best = FreeChestRadiusSquared;
            for (int i = 0; i < freeChests.Count; i++)
            {
                if (freeChests[i].State.shipment == GameData.Player.Script.Shipment.Reserved) continue;
                float distance = (freeChests[i].State.position - center).sqrMagnitude;
                if (distance > best) continue;
                best = distance;
                nearest = i;
            }
            return nearest;
        }

        internal bool HasNearbyFreeChest => isActiveAndEnabled &&
            FindNearbyFreeChest(transform.position + Vector3.up * .8f) >= 0;

        internal Transform NearbyFreeChestVisual()
        {
            if (!isActiveAndEnabled) return null;
            int index = FindNearbyFreeChest(transform.position + Vector3.up * .8f);
            var visual = index >= 0 ? freeChests[index].Visual : null;
            return visual && visual.activeInHierarchy ? visual.transform : null;
        }

        private bool TryConsumeFreeChest(Vector3 center, Func<int, bool> open)
        {
            int nearest = FindNearbyFreeChest(center);
            if (nearest < 0) return false;
            return ConsumeAt(nearest, open);
        }

        internal bool DeliverFreeChest(FreeChest chest, Func<int, bool> open)
        {
            int index = freeChests.IndexOf(chest);
            return index >= 0 && ConsumeAt(index, open);
        }

        private bool ConsumeAt(int nearest, Func<int, bool> open)
        {
            var chest = freeChests[nearest];
            int rewards = (int)Math.Min(int.MaxValue, Math.Max(1d, Math.Floor(chest.State.xp)));
            if (!open(rewards)) return false;
            freeChests.RemoveAt(nearest);
            if (CoopRoom.Playing) GameSaveHost.RequestCheckpoint();
            ReleaseFreeChestVisual(chest);
            return true;
        }

        private void ShowFreeChests()
        {
            if (freeChests.Count == 0) return;
            foreach (var chest in freeChests)
            {
                if (chest.InFlight) continue;
                if (chest.Visual)
                {
                    if (!chest.Visual.activeSelf) chest.Visual.SetActive(true);
                    continue;
                }
                if (!chestLoot)
                    chestLoot = FindAnyObjectByType<GameData.Player.Script.SurvivorDailyLoot>(FindObjectsInactive.Include);
                var prefab = chestLoot && chestLoot.data ? chestLoot.data.prefab : null;
                var point = chest.State.position - Vector3.up * Hover;
                var root = SceneLootPool.Rent<Transform>(gameObject.scene, prefab, 24, out chest.lease);
                root.position = point;
                if (root.childCount == 0)
                {
                    root.name = "Free Support Chest";
                    var visual = GameData.Player.Script.SurvivorChestVisual.CreateDroppedModel(prefab,
                        new Color(1f, .78f, .30f));
                    if (!visual)
                    {
                        visual = GameObject.CreatePrimitive(PrimitiveType.Cube);
                        visual.GetComponent<Collider>().enabled = false;
                        visual.transform.localScale = new Vector3(.65f, .45f, .55f);
                        visual.transform.position = Vector3.up * .225f;
                    }
                    visual.transform.SetParent(root, false);
                }
                chest.Visual = root.gameObject;
                chest.Visual.SetActive(true);
            }
        }

        private void OnDisable()
        {
            // These visual objects belong to the scene pool, not children of the moving player.
            foreach (var chest in freeChests)
                if (chest.Visual) chest.Visual.SetActive(false);
        }

        private void ReleaseFreeChestVisual(FreeChest chest)
        {
            if (!chest.Visual) return;
            var visual = chest.Visual;
            chest.Visual = null;
            if (gameObject.scene.isLoaded) SceneLootPool.Return(visual.transform, ref chest.lease);
        }

        private void ClearFreeChests()
        {
            foreach (var chest in freeChests) ReleaseFreeChestVisual(chest);
            freeChests.Clear();
        }

        private readonly NearbyLoot<int> extraStacks = new(Capacity * 2);

        private void StackExtraDrops(float dt)
        {
            int total = count + staminaPotions.Count;
            if (!extraStacks.Begin(total, dt)) return;
            for (int i = 0; i < total; i++)
            {
                bool bottle = i >= count;
                var drop = bottle ? staminaPotions[i - count] : gems[i];
                if (drop.falling || drop.pullSpeed > 0f || drop.magnetized) continue;
                int target = extraStacks.FindOrAdd(i, drop.position, bottle ? 1 : 0);
                if (target < 0) continue;
                var stack = bottle ? staminaPotions[target - count] : gems[target];
                stack.xp += drop.xp;
                if (!float.IsFinite(stack.xp)) continue;
                stack.merges += drop.merges + 1;
                if (bottle)
                {
                    staminaPotions[target - count] = stack;
                    int last = staminaPotions.Count - 1;
                    staminaPotions[i - count] = staminaPotions[last];
                    staminaPotions.RemoveAt(last);
                    staminaLandingsReady = false;
                }
                else
                {
                    gems[target] = stack;
                    gems[i] = gems[--count];
                }
                total--;
                i--;
            }
        }

        private void Store(Gem gem)
        {
            if (count < Capacity)
            {
                gems[count++] = gem;
                return;
            }

            int closest = 0;
            float nearest = float.PositiveInfinity;
            for (int i = 0; i < count; i++)
            {
                float distance = (gems[i].position - gem.position).sqrMagnitude;
                if (distance >= nearest) continue;
                nearest = distance;
                closest = i;
            }
            gems[closest].xp += gem.xp;
            gems[closest].merges += gem.merges + 1;
        }

        public void MagnetizeAllGems()
        {
            pickups?.MagnetizeAll();
            MagnetizeCpuGems();
        }

        private void MagnetizeCpuGems()
        {
            for (int i = 0; i < count; i++)
            {
                gems[i].falling = false;
                gems[i].pullSpeed = Mathf.Max(gems[i].pullSpeed, 1.1f);
            }
        }

        private void BindPickupAudio()
        {
            if (pickupAudio || !pickupSound) return;
            pickupAudio = FindAnyObjectByType<MiningAudioManager>();
            if (pickupAudio) pickupAudio.RegisterSfxSource(pickupSound, PickupChimeVolume);
        }

        private void PlayPickupChime(bool magnet = false)
        {
            if (!pickupSound) return;
            BindPickupAudio();
            if (pickupAudio && pickupAudio.SfxGain <= 0f) return;
            float interval = Time.time-lastChime;
            if (!magnet && interval < .044f) return;
            pickupChain = interval > .33f ? 0 : Mathf.Min(9,pickupChain+1);
            lastChime = Time.time;
            pickupSound.pitch = magnet ? 1.65f : 1f + pickupChain*.055f;
            pickupSound.Play();
        }

        private void Update()
        {
            float dt = Time.deltaTime;
            if (dt <= 0f || RunCheckpoint.IsRestoring || (health && !health.IsTargetable)) return;
            Vector3 center = transform.position + Vector3.up * .8f;
            if (freeChests.Count > 0 && UnityEngine.InputSystem.Keyboard.current?.eKey.wasPressedThisFrame == true &&
                TryConsumeFreeChest(center, openFreeChest))
                chestLoot.CommitFreeSupportPickup();
            if (staminaPotions.Count > 0) StepStaminaPotions(dt, center);
            if (pickups != null)
            {
                pickups.Step(dt, center, MagnetRadius * stats.PickupRangeMultiplier, out float awardedXp, out float awardedGold, out float heal, out bool magnet, terrain:
                    NativeHordeRuntime.ActiveRun ? NativeHordeRuntime.ActiveRun.PickupTerrain : default);
                if (heal > 0f && health) health.Heal(health.MaxHealth * heal);
                if (awardedXp > 0f)
                {
                    stats.AddExperience(awardedXp);
                    XpCollected?.Invoke(awardedXp);
                }
                if (wallet && awardedGold > 0f) wallet.AddMoney(awardedGold * stats.GoldGainMultiplier);
                if (magnet)
                {
                    MagnetizeCpuGems();
                    MagnetizeStaminaPotions();
                }
                if (magnet || awardedGold > 0f || awardedXp > 0f) PlayPickupChime(magnet);
            }
            StackExtraDrops(dt);
            if (count == 0) return;
            float collected = 0f;
            for (int i = count - 1; i >= 0; i--)
            {
                ref Gem gem = ref gems[i];
                if (gem.falling)
                {
                    gem.fallTime = Mathf.Min(FallDuration, gem.fallTime + dt);
                    float t = gem.fallTime / FallDuration;
                    Vector3 previous = gem.position;
                    gem.position.y = Mathf.Lerp(gem.fallStartY, gem.groundY, t * t);
                    UpdateTrail(ref gem, previous, dt);
                    if (t < 1f) continue;
                    gem.falling = false;
                    gem.hasTrail = false;
                }
                float distance = (gem.position - center).sqrMagnitude;
                if (distance > PickupRadius * PickupRadius)
                {
                    if (gem.pullSpeed <= 0f)
                    {
                        float range = MagnetRadius * stats.PickupRangeMultiplier;
                        if (distance > range * range) continue;
                        gem.pullSpeed = .9f;
                    }
                    Vector3 previous = gem.position;
                    gem.pullSpeed = Mathf.Min(18f, gem.pullSpeed + 14f * dt);
                    gem.position = Vector3.MoveTowards(gem.position, center, gem.pullSpeed * dt);
                    UpdateTrail(ref gem, previous, dt);
                    if ((gem.position - center).sqrMagnitude > PickupRadius * PickupRadius) continue;
                }
                collected += gem.xp;
                gem = gems[--count];
            }
            if (collected > 0f)
            {
                stats.AddExperience(collected);
                XpCollected?.Invoke(collected);
                PlayPickupChime();
            }
        }

        private static void UpdateTrail(ref Gem gem, Vector3 previous, float dt)
        {
            if (!gem.hasTrail) gem.trailNear = gem.trailFar = previous;
            gem.hasTrail = true;
            gem.trailFar = Vector3.Lerp(gem.trailFar, gem.trailNear, Mathf.Min(1f, dt * 13f));
            gem.trailNear = Vector3.Lerp(gem.trailNear, previous, Mathf.Min(1f, dt * 22f));
        }

        private void LateUpdate()
        {
            ShowFreeChests();
            DrawStaminaPotions();
            if (pickups != null && (pickups.Count > 0 || pickups.NeedsFirstDraw))
            {
                if (!view || !view.isActiveAndEnabled) view = Camera.main;
                var bounds = terrain ? terrain.HordeBakeBounds : new Bounds(transform.position, Vector3.one * 300f);
                bounds.Expand(10f);
                pickups.Draw(view, bounds, Time.time);
            }
            if (count == 0) return;
            if (!mesh && !material) CreateVisual();
            if (!view || !view.isActiveAndEnabled) view = Camera.main;
            if (!material || !mesh || !view) return;
            float bob = Mathf.Sin(Time.time * 3f) * .12f;
            Quaternion align = Quaternion.Euler(90f, 0f, 0f);
            int trailCount = 0;
            Vector3 min = gems[0].position, max = min;
            for (int i = 0; i < count; i++)
            {
                ref Gem gem = ref gems[i];
                min = Vector3.Min(min, gem.position);
                max = Vector3.Max(max, gem.position);
                bool moving = gem.falling || gem.pullSpeed > 0f;
                Vector3 position = gem.position + Vector3.up * (moving ? 0f : bob);
                Vector3 cameraDirection = view.transform.position - position;
                var facing = Quaternion.LookRotation(cameraDirection.sqrMagnitude > .0001f ? cameraDirection : -view.transform.forward,
                    view.transform.up);
                float angle = gem.falling ? gem.fallTime / FallDuration * 360f : 0f;
                var rotation = facing * Quaternion.AngleAxis(angle, Vector3.forward) * align;
                float scale = .85f * Mathf.Min(2.2f, 1f + gem.merges * .08f);
                matrices[i] = Matrix4x4.TRS(position, rotation, Vector3.one * scale);
                if (!moving || !gem.hasTrail || (position - gem.trailNear).sqrMagnitude < .0016f) continue;
                nearTrail[trailCount] = Matrix4x4.TRS(gem.trailNear, rotation, Vector3.one * (scale * .73f));
                farTrail[trailCount] = Matrix4x4.TRS(gem.trailFar, rotation, Vector3.one * (scale * .48f));
                min = Vector3.Min(min, gem.trailFar);
                max = Vector3.Max(max, gem.trailFar);
                trailCount++;
            }
            var parameters = new RenderParams(material)
            {
                shadowCastingMode = ShadowCastingMode.Off,
                receiveShadows = false,
                camera = view,
                worldBounds = new Bounds((min + max) * .5f, max - min + Vector3.one * 2f)
            };
            Graphics.RenderMeshInstanced(parameters, mesh, 0, matrices, count);
            if (trailCount > 0 && nearMaterial && farMaterial)
            {
                parameters.material = farMaterial;
                Graphics.RenderMeshInstanced(parameters, mesh, 0, farTrail, trailCount);
                parameters.material = nearMaterial;
                Graphics.RenderMeshInstanced(parameters, mesh, 0, nearTrail, trailCount);
            }
        }

        private void CreateVisual()
        {
            var shard = Resources.Load<GameObject>("Megabonk_XP_Shard_2D");
            if (!shard) return;
            mesh = shard.GetComponentInChildren<MeshFilter>().sharedMesh;
            var source = shard.GetComponentInChildren<MeshRenderer>().sharedMaterial;
            material = new Material(source) { name = "XP shard billboard", enableInstancing = true };
            var unlit = Shader.Find("Universal Render Pipeline/Unlit");
            if (unlit) material.shader = unlit;
            material.SetFloat("_Cull", (float)CullMode.Off);
            nearMaterial = CreateTrailMaterial(.27f);
            farMaterial = CreateTrailMaterial(.12f);
        }

        private Material CreateTrailMaterial(float alpha)
        {
            var result = new Material(material) { name = "XP shard trail", enableInstancing = true };
            result.SetOverrideTag("RenderType", "Transparent");
            result.SetFloat("_Surface", 1f);
            result.SetFloat("_SrcBlend", (float)BlendMode.SrcAlpha);
            result.SetFloat("_DstBlend", (float)BlendMode.One);
            result.SetFloat("_ZWrite", 0f);
            result.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
            result.renderQueue = (int)RenderQueue.Transparent;
            var color = result.GetColor("_BaseColor");
            color.a = alpha;
            result.SetColor("_BaseColor", color);
            return result;
        }

        internal List<Gem> Capture()
        {
            var result = pickups != null ? pickups.Capture() : new List<Gem>(count);
            for (int i = 0; i < count; i++) result.Add(gems[i]);
            result.AddRange(staminaPotions);
            foreach (var chest in freeChests) result.Add(chest.State);
            return result;
        }

        internal void Restore(List<Gem> saved)
        {
            count = 0;
            extraStacks.Reset();
            staminaLandingsReady = false;
            staminaPotions.Clear();
            ClearFreeChests();
            List<Gem> nativeSaved = null;
            if (saved != null)
            {
                foreach (var record in saved)
                {
                    var gem = record;
                    if (gem.xp <= 0f || !float.IsFinite(gem.xp) || !float.IsFinite(gem.position.sqrMagnitude)) continue;
                    if (gem.pickupType == (byte)PickupType.Stamina)
                        StoreStaminaPotion(gem);
                    else if (gem.pickupType == (byte)PickupType.FreeChest)
                    {
                        // Old native saves use the same DTO; bring resting height and count forward.
                        if (gem.nativeMotion && float.IsFinite(gem.groundY)) gem.position.y = gem.groundY;
                        gem.falling = false;
                        gem.nativeMotion = false;
                        freeChests.Add(new FreeChest { State = gem });
                    }
                    else if (gem.pickupType != (byte)PickupType.OpenedChest && PrepareNativePickups())
                        (nativeSaved ??= new List<Gem>()).Add(gem);
                    else if (gem.pickupType == (byte)PickupType.XP)
                    {
                        if (gem.nativeMotion && gem.falling) gem.fallStartY = gem.position.y;
                        Store(gem);
                    }
                }
            }
            pickups?.Restore(nativeSaved);
        }

        internal static void Reground(List<Gem> saved, TerrainGenerator terrain)
        {
            if (saved == null) return;
            for (int i = 0; i < saved.Count; i++)
            {
                var gem = saved[i];
                if (!terrain.TrySample(gem.position, out var floor, out _)) continue;
                gem.position = floor + Vector3.up * Hover;
                gem.falling = false;
                gem.groundY = gem.position.y;
                gem.nativeVelocity = Vector3.zero;
                saved[i] = gem;
            }
        }

        private void OnDestroy()
        {
            ClearFreeChests();
            if (staminaLandings.IsCreated) staminaLandings.Dispose();
            pickups?.Dispose();
            if (pickupSound) Destroy(pickupSound);
            if (material) Destroy(material);
            if (nearMaterial) Destroy(nearMaterial);
            if (farMaterial) Destroy(farMaterial);
            if (staminaPotionMesh) Destroy(staminaPotionMesh);
            if (staminaPotionMaterial) Destroy(staminaPotionMaterial);
        }
    }
}
