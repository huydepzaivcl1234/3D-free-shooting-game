using System;
using Unity.Collections;
using Unity.Mathematics;
using UnityEngine;

namespace MiningSimulator.Ores
{
    [Unity.Burst.BurstCompile]
    internal sealed class ForestPots : MonoBehaviour
    {
        internal static ForestPots Active { get; private set; }
        private const int Capacity = 30;
        private NativeArray<HordeGpuInstance> instances;
        private HordeIndirectBatch batch;
        private int count;
        private CharacterHealth actor;
        private XPGemManager pickups;
        private MiningAudioManager audioManager;
        private Camera view;
        private Bounds bounds;

        internal void Initialize(IProceduralArena arena, CharacterHealth player, System.Random random, Vector3? nearArch = null)
        {
            var shader = Shader.Find("Survivor/Horde/Indirect");
            if (!player || !player.TryGetComponent<PlayerStats>(out var stats) || !SystemInfo.supportsIndirectArgumentsBuffer ||
                !shader || !shader.isSupported) return;
            actor = player;
            view = Camera.main;
            pickups = XPGemManager.For(stats);
            audioManager = FindAnyObjectByType<MiningAudioManager>();
            pickups.PrepareNativePickups();
            instances = new NativeArray<HordeGpuInstance>(Capacity, Allocator.Persistent);
            batch = new HordeIndirectBatch(BuildPot(), Capacity, null, new Color(.74f,.36f,.19f), ownMesh:true);
            if (nearArch is { } landmark)
            {
                for (int side = -1; side <= 1; side += 2)
                {
                    var corner = landmark + Vector3.right * (side * 3.2f) + Vector3.forward * 2.1f;
                    if (arena.TryGetFlatSupport(corner,1f,out var ground,out _)) AddCluster(ground,3);
                }
            }
            for (int attempt = 0; count < Capacity && attempt < Capacity; attempt++)
            {
                if (!arena.TryGetDecorationSpot(random,.45f,2f,null,out var corner)) break;
                AddCluster(corner,random.Next(2,4));
            }

            void AddCluster(Vector3 corner, int number)
            {
                for (int j = 0; j < number && count < Capacity; j++)
                {
                    float angle = 2f * Mathf.PI * j / number;
                    Vector3 p = corner + new Vector3(Mathf.Cos(angle),0,Mathf.Sin(angle)) * .8f;
                    if (!arena.TryGetFlatSupport(p,.35f,out p,out _)) continue;
                    if (count == 0) bounds = new Bounds(p,Vector3.one*3f);
                    bounds.Encapsulate(new Bounds(p,Vector3.one*3f));
                    instances[count++] = new HordeGpuInstance { matrix = float4x4.TRS(p,quaternion.RotateY(angle),new float3(.9f+(float)random.NextDouble()*.2f)) };
                }
            }
            Active = this;
        }

        private void LateUpdate()
        {
            if (count == 0 || !actor) return;
            if (Time.deltaTime > 0 && actor.Health > 0 && !RunCheckpoint.IsRestoring)
            {
                float3 p = actor.transform.position;
                Strike(p,p,1.1f);
            }
            if (!view || !view.isActiveAndEnabled) view = Camera.main;
            batch.Draw(instances,count,view,bounds);
        }

        // Only 30 pots exist. Do the broad-phase in Burst, but leave swap-removal,
        // RNG and reward callbacks here, in their original descending order.
        [Unity.Burst.BurstCompile]
        private static uint CollectHits(ref NativeArray<HordeGpuInstance> pots, int count,
            in float3 from, in float3 to, float radius)
        {
            float3 delta = to-from;
            float inv = 1f/math.max(.00001f,math.lengthsq(delta));
            uint hits = 0;
            for (int i = 0; i < count; ++i)
            {
                float3 p = pots[i].matrix.c3.xyz + new float3(0,.45f,0);
                float t = math.saturate(math.dot(p-from,delta)*inv);
                if (math.distancesq(p,from+t*delta) < radius*radius) hits |= 1u << i;
            }
            return hits;
        }

        internal void Strike(float3 from,float3 to,float radius)
        {
            if (count == 0) return;
            uint hits = CollectHits(ref instances, count, from, to, radius);
            if (hits == 0) return;
            Vector3? soundPosition = null;
            for (int i=count-1;i>=0;i--)
            {
                if ((hits & (1u << i)) == 0) continue;
                float3 p = instances[i].matrix.c3.xyz + new float3(0,.45f,0);
                instances[i] = instances[--count];
                soundPosition ??= (Vector3)p;
                float roll = UnityEngine.Random.value;
                if (roll < .65f) pickups.DropPickup(PickupType.Gold,p,1f);
                else if (roll < .90f) pickups.DropPickup(PickupType.Heal,p,.15f);
                else pickups.DropPickup(PickupType.MagnetAll,p,1f);
            }
            if (soundPosition is { } position && audioManager)
                audioManager.PlayPotBreakSfx(position);
        }

        private static Mesh BuildPot()
        {
            const int sides = 9;
            float[] heights = {0,.13f,.49f,.68f,.74f,.78f,.68f};
            float[] radii = {.23f,.34f,.40f,.24f,.29f,.22f,.18f};
            var vertices = new Vector3[sides*heights.Length];
            var triangles = new int[sides*(heights.Length-1)*6];
            int t=0;
            for(int row=0;row<heights.Length;row++)
            for(int side=0;side<sides;side++)
            {
                int i=row*sides+side, next=row*sides+(side+1)%sides;
                float angle=side*2f*Mathf.PI/sides;
                vertices[i]=new Vector3(Mathf.Cos(angle)*radii[row],heights[row],Mathf.Sin(angle)*radii[row]);
                if(row==heights.Length-1) continue;
                triangles[t++]=i; triangles[t++]=i+sides; triangles[t++]=next;
                triangles[t++]=next; triangles[t++]=i+sides; triangles[t++]=next+sides;
            }
            var mesh=new Mesh { name="Terracotta pot",vertices=vertices,triangles=triangles };
            mesh.RecalculateNormals();
            mesh.RecalculateBounds();
            return mesh;
        }

        private void OnDestroy()
        {
            if (Active==this) Active=null;
            batch?.Dispose();
            if(instances.IsCreated) instances.Dispose();
        }
    }
}
