using System.Collections.Generic;
using Unity.Burst;
using Unity.Collections;
using Unity.Mathematics;
using UnityEngine;
using UnityEngine.Rendering;

namespace MiningSimulator.Ores
{
    [BurstCompile]
    public sealed partial class XPGemManager
    {
        private const float StaminaPotionFraction = .01f;
        private readonly List<Gem> staminaPotions = new(Capacity);
        private GameData.Player.Script.AnimationRunMana stamina;
        private Mesh staminaPotionMesh;
        private Material staminaPotionMaterial;
        private bool staminaPotionVisualChecked;

        internal void DropStaminaPotion(Vector3 point)
        {
            if (!float.IsFinite(point.sqrMagnitude)) return;
            float floor = terrain && terrain.TrySamplePickupFloor(point, out var surface)
                ? surface.y + Hover : point.y + Hover;
            point.y = Mathf.Max(point.y + .6f, floor + .08f);
            StoreStaminaPotion(new Gem
            {
                pickupType = (byte)PickupType.Stamina,
                position = point, xp = StaminaPotionFraction, falling = true,
                fallStartY = point.y, groundY = floor
            });
        }

        private void StoreStaminaPotion(Gem potion)
        {
            if (staminaPotions.Count < Capacity)
            {
                staminaPotions.Add(potion);
                return;
            }
            // The list stores large save records. Reuse a compact snapshot until motion
            // changes a landing, and update a replaced slot immediately within the burst.
            if (!staminaLandingsReady)
            {
                if (!staminaLandings.IsCreated)
                    staminaLandings = new NativeArray<float3>(Capacity, Allocator.Persistent, NativeArrayOptions.UninitializedMemory);
                for (int i = 0; i < Capacity; ++i)
                    staminaLandings[i] = StaminaLanding(staminaPotions[i]);
                staminaLandingsReady = true;
            }
            float3 landing = StaminaLanding(potion);
            float3 player = transform.position;
            FindStaminaStack(staminaLandings, landing, player, out int closest, out int replace);
            var stack = staminaPotions[closest];
            if (replace < 0)
                stack.xp += potion.xp;
            else
            {
                stack.xp += staminaPotions[replace].xp;
                staminaPotions[replace] = potion;
                staminaLandings[replace] = landing;
            }
            staminaPotions[closest] = stack;
        }

        private NativeArray<float3> staminaLandings;
        private bool staminaLandingsReady;

        [BurstCompile(FloatMode = FloatMode.Strict)]
        private static void FindStaminaStack(in NativeArray<float3> positions, in float3 landing,
            in float3 player, out int closest, out int replace)
        {
            // First overlap wins. Otherwise move the farthest bottle into its
            // nearest neighbour before reusing its slot at the new kill.
            replace = 0;
            float farthestSq = -1f;
            for (int i = 0; i < positions.Length; ++i)
            {
                float3 p = positions[i];
                if (math.distancesq(p, landing) <= PickupRadius * PickupRadius)
                {
                    closest = i;
                    replace = -1;
                    return;
                }
                float d = math.distancesq(p, player);
                if (d <= farthestSq) continue;
                farthestSq = d;
                replace = i;
            }
            float3 origin = positions[replace];
            closest = replace == 0 ? 1 : 0;
            float nearestSq = float.PositiveInfinity;
            for (int i = 0; i < positions.Length; ++i)
            {
                if (i == replace) continue;
                float d = math.distancesq(positions[i], origin);
                if (d >= nearestSq) continue;
                nearestSq = d;
                closest = i;
            }
        }

        private static Vector3 StaminaLanding(in Gem potion) =>
            potion.falling ? new Vector3(potion.position.x, potion.groundY, potion.position.z) : potion.position;

        // A pulse targets the bottles already in the world, including falling ones.
        // Keep this separate from the miniboss's XP-only sweep.
        internal void MagnetizeStaminaPotions()
        {
            staminaLandingsReady = false;
            for (int i = 0; i < staminaPotions.Count; ++i)
            {
                var potion = staminaPotions[i];
                potion.falling = false;
                potion.pullSpeed = Mathf.Max(1.1f, potion.pullSpeed);
                staminaPotions[i] = potion;
            }
        }

        private void StepStaminaPotions(float dt, Vector3 center)
        {
            staminaLandingsReady = false;
            if (!stamina) return;
            double collected = 0;
            float range = MagnetRadius * (stats ? stats.PickupRangeMultiplier : 1f);
            float rangeSqr = range * range;
            for (int i = staminaPotions.Count - 1; i >= 0; i--)
            {
                var potion = staminaPotions[i];
                float moveTime = dt;
                if (potion.falling)
                {
                    moveTime = Mathf.Max(0f, potion.fallTime + dt - FallDuration);
                    potion.fallTime = Mathf.Min(FallDuration, potion.fallTime + dt);
                    float progress = potion.fallTime / FallDuration;
                    potion.position.y = Mathf.Lerp(potion.fallStartY, potion.groundY, progress * progress);
                    potion.falling = potion.fallTime < FallDuration;
                    staminaPotions[i] = potion;
                    if (potion.falling) continue;
                }
                float distanceSqr = (potion.position - center).sqrMagnitude;
                if (potion.pullSpeed <= 0f && distanceSqr > rangeSqr) continue;
                if (distanceSqr > PickupRadius * PickupRadius)
                {
                    potion.pullSpeed = Mathf.Min(24f, Mathf.Max(1.1f, potion.pullSpeed) + 22f * moveTime);
                    potion.position = Vector3.MoveTowards(potion.position, center, potion.pullSpeed * moveTime);
                    staminaPotions[i] = potion;
                    if ((potion.position - center).sqrMagnitude > PickupRadius * PickupRadius) continue;
                }

                if (!(potion.xp > 0f) || !float.IsFinite(potion.xp)) continue;
                collected += potion.xp;
                int last = staminaPotions.Count - 1;
                staminaPotions[i] = staminaPotions[last];
                staminaPotions.RemoveAt(last);
            }
            if (collected <= 0) return;
            stamina.CollectStaminaPotions(collected);
            PlayPickupChime();
        }

        // The release build can strip INSTANCING_ON for a shader referenced only
        // by a material created at runtime. Batch the icons into one ordinary draw
        // instead, with fixed UVs / indices and a reused vertex buffer.
        private Vector3[] staminaVertices;

        private void CreateStaminaBillboards()
        {
            staminaPotionVisualChecked = true;
            var shader = Resources.Load<Shader>("SurvivorStaminaPotionBillboard");
            var texture = Resources.Load<Texture2D>("SurvivorStaminaPotion");
            if (!shader || !texture) return;
            staminaPotionMaterial = new Material(shader) { mainTexture = texture };
            staminaVertices = new Vector3[4 * Capacity];
            var uv = new Vector2[4 * Capacity];
            var indices = new int[6 * Capacity];
            for (int i = 0; i < Capacity; ++i)
            {
                int v = 4 * i, t = 6 * i;
                uv[v] = Vector2.zero;
                uv[v + 1] = Vector2.right;
                uv[v + 2] = Vector2.one;
                uv[v + 3] = Vector2.up;
                indices[t] = indices[t + 3] = v;
                indices[t + 1] = indices[t + 5] = v + 2;
                indices[t + 2] = v + 1;
                indices[t + 4] = v + 3;
            }
            staminaPotionMesh = new Mesh { name = "Stamina bottle billboards" };
            staminaPotionMesh.MarkDynamic();
            staminaPotionMesh.vertices = staminaVertices;
            staminaPotionMesh.uv = uv;
            staminaPotionMesh.SetTriangles(indices, 0, false);
        }

        private void DrawStaminaPotions()
        {
            int visible = staminaPotions.Count;
            if (visible == 0) return;
            if (!staminaPotionVisualChecked) CreateStaminaBillboards();
            if (!staminaPotionMaterial) return;
            if (!view || !view.isActiveAndEnabled) view = Camera.main;
            if (!view) return;

            var right = view.transform.right * .36f;
            var up = view.transform.up * .36f;
            float phase = Time.time * 4f;
            Vector3 min = staminaPotions[0].position, max = min;
            for (int i = 0; i < visible; ++i)
            {
                var potion = staminaPotions[i];
                var point = potion.position;
                point.y += .35f; // Draw above the coins and XP at the same kill site.
                if (!potion.falling && potion.pullSpeed <= 0f) point.y += Mathf.Sin(phase + i * 2.4f) * .045f;
                min = Vector3.Min(min, point);
                max = Vector3.Max(max, point);
                int v = 4 * i;
                staminaVertices[v] = point - right - up;
                staminaVertices[v + 1] = point + right - up;
                staminaVertices[v + 2] = point + right + up;
                staminaVertices[v + 3] = point - right + up;
            }

            var bounds = new Bounds((min + max) * .5f, max - min + Vector3.one * 2f);
            staminaPotionMesh.SetVertices(staminaVertices, 0, staminaVertices.Length, MeshUpdateFlags.DontRecalculateBounds);
            staminaPotionMesh.SetSubMesh(0, new SubMeshDescriptor(0, visible * 6)
                { vertexCount = visible * 4, bounds = bounds }, MeshUpdateFlags.DontRecalculateBounds);
            staminaPotionMesh.bounds = bounds;
            var parameters = new RenderParams(staminaPotionMaterial)
            {
                shadowCastingMode = ShadowCastingMode.Off, receiveShadows = false, camera = view,
                worldBounds = bounds
            };
            Graphics.RenderMesh(parameters, staminaPotionMesh, 0, Matrix4x4.identity);
        }
    }
}
