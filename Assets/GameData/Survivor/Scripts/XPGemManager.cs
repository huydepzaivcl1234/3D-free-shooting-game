using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace MiningSimulator.Ores
{
    // TopDownSurvivor moves the camera in LateUpdate at order 10000.
    [DefaultExecutionOrder(10001), DisallowMultipleComponent, RequireComponent(typeof(PlayerStats))]
    public sealed class XPGemManager : MonoBehaviour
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
        private PlayerWallet wallet;
        private Mesh mesh;
        private Material material, nearMaterial, farMaterial;
        private Camera view;
        private GameData.Player.Script.SurvivorDailyLoot chestLoot;
        private sealed class FreeChest
        {
            public Gem State;
            public GameObject Visual;
        }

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

        internal void Drop(Vector3 position, float xp)
        {
            if (xp <= 0f || !float.IsFinite(xp)) return;
            float groundY = terrain && terrain.TrySample(position, out var floor, out _)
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

        internal bool DropPickup(PickupType type, Vector3 point, float value)
        {
            if (!float.IsFinite(value) || value <= 0f || !float.IsFinite(point.sqrMagnitude)) return false;
            float floor = terrain && terrain.TrySample(point, out var surface, out _) ? surface.y + Hover : point.y;
            if (type == PickupType.FreeChest)
            {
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
            return chestLoot && !chestLoot.ClaimsInteract && chestLoot.TryPrepareFreeSupportReward(rewards);
        }

        private bool TryConsumeFreeChest(Vector3 center, Func<int, bool> open)
        {
            int nearest = -1;
            float best = FreeChestRadiusSquared;
            for (int i = 0; i < freeChests.Count; i++)
            {
                float distance = (freeChests[i].State.position - center).sqrMagnitude;
                if (distance > best) continue;
                best = distance;
                nearest = i;
            }
            if (nearest < 0) return false;
            var chest = freeChests[nearest];
            int rewards = (int)Math.Min(int.MaxValue, Math.Max(1d, Math.Floor(chest.State.xp)));
            if (!open(rewards)) return false;
            freeChests.RemoveAt(nearest);
            ReleaseFreeChestVisual(chest);
            return true;
        }

        private void ShowFreeChests()
        {
            if (freeChests.Count == 0) return;
            foreach (var chest in freeChests)
            {
                if (chest.Visual) continue;
                if (!chestLoot)
                    chestLoot = FindAnyObjectByType<GameData.Player.Script.SurvivorDailyLoot>(FindObjectsInactive.Include);
                var prefab = chestLoot && chestLoot.data ? chestLoot.data.abilityBoxPrefab : null;
                var source = prefab ? prefab.GetComponentInChildren<MeshFilter>(true) : null;
                var sourceRenderer = source ? source.GetComponent<MeshRenderer>() : null;
                GameObject visual;
                var point = chest.State.position - Vector3.up * Hover;
                if (source && source.sharedMesh && sourceRenderer)
                {
                    visual = new GameObject("Free Support Chest");
                    var chestMesh = source.sharedMesh;
                    visual.AddComponent<MeshFilter>().sharedMesh = chestMesh;
                    var renderer = visual.AddComponent<MeshRenderer>();
                    renderer.sharedMaterials = sourceRenderer.sharedMaterials;
                    string colorProperty = sourceRenderer.sharedMaterial && sourceRenderer.sharedMaterial.HasProperty("_BaseColor")
                        ? "_BaseColor" : "_Color";
                    if (sourceRenderer.sharedMaterial && sourceRenderer.sharedMaterial.HasProperty(colorProperty))
                    {
                        var tint = new MaterialPropertyBlock();
                        tint.SetColor(colorProperty, new Color(1f, .78f, .30f));
                        renderer.SetPropertyBlock(tint);
                    }
                    renderer.shadowCastingMode = ShadowCastingMode.Off;
                    renderer.receiveShadows = false;
                    var bounds = chestMesh.bounds;
                    float scale = .95f / Mathf.Max(.01f, Mathf.Max(bounds.size.x, bounds.size.y, bounds.size.z));
                    visual.transform.localScale = Vector3.one * scale;
                    visual.transform.position = point - new Vector3(bounds.center.x, bounds.min.y, bounds.center.z) * scale;
                }
                else
                {
                    visual = GameObject.CreatePrimitive(PrimitiveType.Cube);
                    visual.name = "Free Support Chest";
                    visual.GetComponent<Collider>().enabled = false;
                    visual.transform.localScale = new Vector3(.65f, .45f, .55f);
                    visual.transform.position = point + Vector3.up * .225f;
                }
                UnityEngine.SceneManagement.SceneManager.MoveGameObjectToScene(visual, gameObject.scene);
                chest.Visual = visual;
            }
        }

        private void ReleaseFreeChestVisual(FreeChest chest)
        {
            if (!chest.Visual) return;
            chest.Visual.SetActive(false);
            Destroy(chest.Visual);
        }

        private void ClearFreeChests()
        {
            foreach (var chest in freeChests) ReleaseFreeChestVisual(chest);
            freeChests.Clear();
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
            for (int i = 0; i < count; i++)
                gems[i].pullSpeed = Mathf.Max(gems[i].pullSpeed, 1.1f);
        }

        private void BindPickupAudio()
        {
            if (pickupAudio || !pickupSound) return;
            pickupAudio = FindAnyObjectByType<MiningAudioManager>();
            if (pickupAudio) pickupAudio.RegisterSfxSource(pickupSound, PickupChimeVolume);
        }

        private void PlayPickupChime()
        {
            if (!pickupSound) return;
            BindPickupAudio();
            if (pickupAudio && pickupAudio.SfxGain <= 0f) return;
            float interval = Time.time-lastChime;
            if (interval < .044f) return;
            pickupChain = interval > .33f ? 0 : Mathf.Min(9,pickupChain+1);
            lastChime = Time.time;
            pickupSound.pitch = 1f + pickupChain*.055f;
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
            if (pickups != null)
            {
                pickups.Step(dt, center, MagnetRadius * stats.PickupRangeMultiplier, out float awardedXp, out float awardedGold, out float heal, terrain:
                    NativeHordeRuntime.ActiveRun ? NativeHordeRuntime.ActiveRun.PickupTerrain : default);
                if (heal > 0f && health) health.Heal(health.MaxHealth * heal);
                if (awardedXp > 0f)
                {
                    stats.AddExperience(awardedXp);
                    XpCollected?.Invoke(awardedXp);
                }
                if (wallet && awardedGold > 0f) wallet.AddMoney(awardedGold * stats.GoldGainMultiplier);
                if (awardedGold > 0f || awardedXp > 0f) PlayPickupChime();
            }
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
            if (pickups != null && pickups.Count > 0)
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
            foreach (var chest in freeChests) result.Add(chest.State);
            return result;
        }

        internal void Restore(List<Gem> saved)
        {
            count = 0;
            ClearFreeChests();
            List<Gem> nativeSaved = null;
            if (saved != null)
            {
                foreach (var record in saved)
                {
                    var gem = record;
                    if (gem.xp <= 0f || !float.IsFinite(gem.xp) || !float.IsFinite(gem.position.sqrMagnitude)) continue;
                    if (gem.pickupType == (byte)PickupType.FreeChest)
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
            pickups?.Dispose();
            if (pickupSound) Destroy(pickupSound);
            if (material) Destroy(material);
            if (nearMaterial) Destroy(nearMaterial);
            if (farMaterial) Destroy(farMaterial);
        }
    }
}
