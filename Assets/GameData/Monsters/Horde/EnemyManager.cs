using System.Collections.Generic;
using Unity.Collections;
using Unity.Jobs;
using Unity.Profiling;
using UnityEngine;
using UnityEngine.Rendering;

namespace MiningSimulator.Ores
{
    [DefaultExecutionOrder(-300)]
    [DisallowMultipleComponent]
    public sealed partial class EnemyManager : MonoBehaviour
    {
        [SerializeField] private Transform playerTarget;
        [SerializeField] private LayerMask climbableLayers;
        [SerializeField] private LayerMask groundAndEnemyLayers;
        [SerializeField, Min(1f)] private float maxRenderDistance = 150f;

        private const int InitialCapacity = 4096;
        private const int SliceCount = 3;
        private const float MinimumGroundNormal = .7f;
        private const float SwarmRadius = .72f;
        private const int CandidateLimitPerCell = 8;
        private static readonly ProfilerMarker GridMarker = new("Horde.Grid");
        private static readonly ProfilerMarker RayMarker = new("Horde.StaticRays");
        private static readonly ProfilerMarker MotionMarker = new("Horde.Motion");
        private static readonly ProfilerMarker RenderMarker = new("Horde.Instancing");
        private readonly HordeSpatialGrid grid = new();
        private readonly Plane[] viewPlanes = new Plane[6];
        private readonly Dictionary<(BakedClip clip, int layer), ClipBatches> renderBatches = new();
        private EnemyUnit[] units = new EnemyUnit[InitialCapacity];
        private Transform[] roots = new Transform[InitialCapacity];
        private Vector3[] positions = new Vector3[InitialCapacity];
        private Vector3[] scales = new Vector3[InitialCapacity];
        private Vector3[] directions = new Vector3[InitialCapacity];
        private Vector3[] wallNormals = new Vector3[InitialCapacity];
        private Vector3[] wallPoints = new Vector3[InitialCapacity];
        private Vector3[] lastGrounded = new Vector3[InitialCapacity];
        private float[] yRotations = new float[InitialCapacity];
        private float[] moveSpeeds = new float[InitialCapacity];
        private float[] climbSpeeds = new float[InitialCapacity];
        private float[] verticalVelocities = new float[InitialCapacity];
        private float[] cachedGroundY = new float[InitialCapacity];
        private float[] footHeights = new float[InitialCapacity];
        private float[] probeHeights = new float[InitialCapacity];
        private float[] climbDistances = new float[InitialCapacity];
        private float[] radii = new float[InitialCapacity];
        private float[] topOffsets = new float[InitialCapacity];
        private float[] distanceToTarget = new float[InitialCapacity];
        private bool[] isClimbingWall = new bool[InitialCapacity];
        private bool[] isClimbingSwarm = new bool[InitialCapacity];
        private bool[] sampled = new bool[InitialCapacity];
        private bool[] inView = new bool[InitialCapacity];
        private Matrix4x4[] renderMatrices = new Matrix4x4[InitialCapacity];
        private BakedClip[] activeClips = new BakedClip[InitialCapacity];
        private byte[] animStates = new byte[InitialCapacity];
        private float[] animTimers = new float[InitialCapacity];
        private float[] animSpeeds = new float[InitialCapacity];
        private float[] animPhases = new float[InitialCapacity];
        private int activeCount;
        private int tick;
        private int wallMask;
        private int groundMask;
        private bool canInstance;
        private bool gridDirty = true;
        private NativeArray<RaycastCommand> commands;
        private NativeArray<RaycastHit> hits;
        private int[] floorQueries;
        private int[] wallQueries;

        public static EnemyManager Instance { get; private set; }
        public int ActiveCount => activeCount;
        public int VisibleCount { get; private set; }
        public Transform PlayerTarget { get => playerTarget; set => playerTarget = value; }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetInstance() => Instance = null;

        private void Awake()
        {
            if (Instance && Instance != this)
            {
                enabled = false;
                return;
            }
            int environment = LayerMask.GetMask("Environment", "Terrain", "Ground", "Wall", "MapObstacle");
            wallMask = climbableLayers.value == 0 ? environment : climbableLayers.value & environment;
            groundMask = groundAndEnemyLayers.value == 0 ? environment : groundAndEnemyLayers.value & environment;
            canInstance = SystemInfo.supportsInstancing;
            Instance = this;
        }

        private void Start()
        {
            foreach (var unit in FindObjectsByType<EnemyUnit>(FindObjectsInactive.Exclude))
                if (unit.isActiveAndEnabled) Register(unit);
        }

        private void OnDestroy()
        {
            if (Instance != this) return;
            while (activeCount > 0) Unregister(units[activeCount - 1]);
            if (commands.IsCreated) commands.Dispose();
            if (hits.IsCreated) hits.Dispose();
            Instance = null;
        }

        internal void Register(EnemyUnit unit)
        {
            if (unit.ManagerIndex >= 0) return;
            int index = activeCount;
            EnsureCapacity(index + 1);
            activeCount++;
            unit.ManagerIndex = index;
            units[index] = unit;
            roots[index] = unit.PositionRoot;
            positions[index] = roots[index].position;
            lastGrounded[index] = positions[index];
            scales[index] = unit.WorldScale;
            yRotations[index] = roots[index].eulerAngles.y;
            moveSpeeds[index] = unit.MoveSpeed;
            climbSpeeds[index] = unit.ClimbSpeed;
            footHeights[index] = unit.FootHeight;
            probeHeights[index] = unit.ProbeHeight;
            climbDistances[index] = unit.ClimbCheckDistance;
            radii[index] = unit.CapsuleRadius;
            capsulePadding = Mathf.Max(capsulePadding, unit.CapsuleRadius + unit.HorizontalCenterOffset);
            topOffsets[index] = unit.CapsuleTop;
            cachedGroundY[index] = positions[index].y;
            verticalVelocities[index] = 0f;
            isClimbingWall[index] = isClimbingSwarm[index] = sampled[index] = false;
            inView[index] = true;
            wallNormals[index] = Vector3.zero;
            renderMatrices[index] = roots[index].localToWorldMatrix;
            animPhases[index] = unit.MovePhase;
            PlayMove(unit);
            gridDirty = true;
        }

        internal void Unregister(EnemyUnit unit)
        {
            int index = unit.ManagerIndex;
            if (index < 0) return;
            int last = --activeCount;
            if (index != last)
            {
                units[index] = units[last];
                roots[index] = roots[last];
                positions[index] = positions[last];
                scales[index] = scales[last];
                directions[index] = directions[last];
                wallNormals[index] = wallNormals[last];
                wallPoints[index] = wallPoints[last];
                lastGrounded[index] = lastGrounded[last];
                yRotations[index] = yRotations[last];
                moveSpeeds[index] = moveSpeeds[last];
                climbSpeeds[index] = climbSpeeds[last];
                verticalVelocities[index] = verticalVelocities[last];
                cachedGroundY[index] = cachedGroundY[last];
                footHeights[index] = footHeights[last];
                probeHeights[index] = probeHeights[last];
                climbDistances[index] = climbDistances[last];
                radii[index] = radii[last];
                topOffsets[index] = topOffsets[last];
                distanceToTarget[index] = distanceToTarget[last];
                isClimbingWall[index] = isClimbingWall[last];
                isClimbingSwarm[index] = isClimbingSwarm[last];
                sampled[index] = sampled[last];
                inView[index] = inView[last];
                renderMatrices[index] = renderMatrices[last];
                activeClips[index] = activeClips[last];
                animStates[index] = animStates[last];
                animTimers[index] = animTimers[last];
                animSpeeds[index] = animSpeeds[last];
                animPhases[index] = animPhases[last];
                units[index].ManagerIndex = index;
            }
            roots[last] = null;
            units[last] = null;
            activeClips[last] = null;
            unit.ManagerIndex = -1;
            gridDirty = true;
        }

        private void EnsureCapacity(int size)
        {
            if (!commands.IsCreated) AllocateRays(units.Length);
            if (size <= units.Length) return;
            int capacity = Mathf.NextPowerOfTwo(size);
            System.Array.Resize(ref units, capacity);
            System.Array.Resize(ref roots, capacity);
            System.Array.Resize(ref positions, capacity);
            System.Array.Resize(ref scales, capacity);
            System.Array.Resize(ref directions, capacity);
            System.Array.Resize(ref wallNormals, capacity);
            System.Array.Resize(ref wallPoints, capacity);
            System.Array.Resize(ref lastGrounded, capacity);
            System.Array.Resize(ref yRotations, capacity);
            System.Array.Resize(ref moveSpeeds, capacity);
            System.Array.Resize(ref climbSpeeds, capacity);
            System.Array.Resize(ref verticalVelocities, capacity);
            System.Array.Resize(ref cachedGroundY, capacity);
            System.Array.Resize(ref footHeights, capacity);
            System.Array.Resize(ref probeHeights, capacity);
            System.Array.Resize(ref climbDistances, capacity);
            System.Array.Resize(ref radii, capacity);
            System.Array.Resize(ref topOffsets, capacity);
            System.Array.Resize(ref distanceToTarget, capacity);
            System.Array.Resize(ref isClimbingWall, capacity);
            System.Array.Resize(ref isClimbingSwarm, capacity);
            System.Array.Resize(ref sampled, capacity);
            System.Array.Resize(ref inView, capacity);
            System.Array.Resize(ref renderMatrices, capacity);
            System.Array.Resize(ref activeClips, capacity);
            System.Array.Resize(ref animStates, capacity);
            System.Array.Resize(ref animTimers, capacity);
            System.Array.Resize(ref animSpeeds, capacity);
            System.Array.Resize(ref animPhases, capacity);
            AllocateRays(capacity);
        }

        private void AllocateRays(int capacity)
        {
            if (commands.IsCreated) commands.Dispose();
            if (hits.IsCreated) hits.Dispose();
            commands = new NativeArray<RaycastCommand>(capacity * 2, Allocator.Persistent, NativeArrayOptions.UninitializedMemory);
            hits = new NativeArray<RaycastHit>(capacity * 2, Allocator.Persistent, NativeArrayOptions.UninitializedMemory);
            floorQueries = new int[capacity];
            wallQueries = new int[capacity];
        }

        private void EnsureGrid()
        {
            if (!gridDirty) return;
            using var sample = GridMarker.Auto();
            grid.Rebuild(positions, activeCount);
            gridDirty = false;
        }

        public EnemyUnit GetNearestEnemy(Vector3 origin, float maxRange = 0f)
        {
            EnsureGrid();
            if (maxRange > 0f) return FindNearest(origin, maxRange);
            return FindNearest(origin, 5f) ?? FindNearest(origin, 16f) ?? FindNearest(origin, float.PositiveInfinity);
        }

        private EnemyUnit FindNearest(Vector3 origin, float radius)
        {
            float best = radius * radius;
            EnemyUnit nearest = null;
            if (radius > 32f)
            {
                for (int i = 0; i < activeCount; i++)
                    CheckNearest(i, origin, ref best, ref nearest);
                return nearest;
            }
            int minX = HordeSpatialGrid.Cell(origin.x - radius), maxX = HordeSpatialGrid.Cell(origin.x + radius);
            int minZ = HordeSpatialGrid.Cell(origin.z - radius), maxZ = HordeSpatialGrid.Cell(origin.z + radius);
            for (int z = minZ; z <= maxZ; z++)
                for (int x = minX; x <= maxX; x++)
                    for (int i = grid.Head(x, z); i >= 0; i = grid.Next(i))
                        CheckNearest(i, origin, ref best, ref nearest);
            return nearest;
        }

        private void CheckNearest(int i, Vector3 origin, ref float best, ref EnemyUnit nearest)
        {
            float distance = (positions[i] - origin).sqrMagnitude;
            if (distance >= best || !IsHostile(i)) return;
            best = distance;
            nearest = units[i];
        }

        public void QuerySphere(Vector3 center, float radius, List<EnemyUnit> results) => QueryTargets(center, radius, results);

        internal void QueryTargets(Vector3 center, float radius, List<EnemyUnit> results, bool planar = false, bool aimCenter = false)
        {
            results.Clear();
            if (!(radius >= 0f)) return;
            EnsureGrid();
            float squared = radius * radius;
            float search = radius + (aimCenter ? capsulePadding : 0f);
            if (search > 32f)
            {
                for (int i = 0; i < activeCount; i++)
                    AddTarget(i, center, squared, results, planar, aimCenter);
                return;
            }
            int minX = HordeSpatialGrid.Cell(center.x - search), maxX = HordeSpatialGrid.Cell(center.x + search);
            int minZ = HordeSpatialGrid.Cell(center.z - search), maxZ = HordeSpatialGrid.Cell(center.z + search);
            for (int z = minZ; z <= maxZ; z++)
                for (int x = minX; x <= maxX; x++)
                    for (int i = grid.Head(x, z); i >= 0; i = grid.Next(i))
                        AddTarget(i, center, squared, results, planar, aimCenter);
        }

        private void AddTarget(int i, Vector3 center, float radiusSquared, List<EnemyUnit> results, bool planar, bool aimCenter)
        {
            Vector3 delta = (aimCenter ? units[i].AimCenter(positions[i]) : positions[i]) - center;
            if (planar) delta.y = 0f;
            if (delta.sqrMagnitude <= radiusSquared && IsHostile(i)) results.Add(units[i]);
        }

        private bool IsHostile(int i)
        {
            var bridge = units[i].Bridge;
            return bridge is null || (!bridge.IsSupportAlly && bridge.Health is { CombatEnabled: true, IsTargetable: true });
        }

        private void FixedUpdate()
        {
            if (activeCount == 0) return;
            EnsureGrid();
            int currentTick = tick++;
            bool hasTarget = playerTarget;
            Vector3 target = hasTarget ? playerTarget.position : Vector3.zero;

            using (RayMarker.Auto()) ProbeEnvironment(currentTick, hasTarget, target);

            using (MotionMarker.Auto())
            {
                float dt = Time.fixedDeltaTime;
                for (int i = 0; i < activeCount; i++)
                {
                    bool distant = !inView[i] && hasTarget && (positions[i] - target).sqrMagnitude > 900f;
                    if (distant && ((i ^ currentTick) & 1) != 0) continue;
                    Integrate(i, distant ? dt * 2f : dt);
                }
            }

            gridDirty = true;
        }

        private void ProbeEnvironment(int currentTick, bool hasTarget, Vector3 target)
        {
            var wallFilter = new QueryParameters(wallMask, false, QueryTriggerInteraction.Ignore, false);
            var floorFilter = new QueryParameters(groundMask, false, QueryTriggerInteraction.Ignore, false);
            int queryCount = 0;
            int slice = currentTick % SliceCount;
            for (int i = 0; i < activeCount; i++)
            {
                Vector3 direction = DirectionFor(units[i], positions[i], hasTarget, target, out float distance);
                directions[i] = direction;
                distanceToTarget[i] = distance;
                floorQueries[i] = wallQueries[i] = -1;
                if (sampled[i] && activeCount >= SliceCount && i % SliceCount != slice) continue;

                Vector3 position = positions[i];
                floorQueries[i] = queryCount;
                commands[queryCount++] = new RaycastCommand(position + Vector3.up * 1.5f, Vector3.down, floorFilter, 24f);
                if (distance <= .01f || climbSpeeds[i] <= 0f || climbDistances[i] <= 0f) continue;
                wallQueries[i] = queryCount;
                commands[queryCount++] = new RaycastCommand(position + Vector3.up * probeHeights[i], direction,
                    wallFilter, climbDistances[i]);
            }

            if (queryCount == 0) return;
            RaycastCommand.ScheduleBatch(commands.GetSubArray(0, queryCount), hits.GetSubArray(0, queryCount),
                64, 1).Complete();

            for (int i = 0; i < activeCount; i++)
            {
                if (floorQueries[i] < 0) continue;
                sampled[i] = true;
                wallNormals[i] = Vector3.zero;
                if (wallQueries[i] >= 0)
                {
                    var wall = hits[wallQueries[i]];
                    if (wall.colliderEntityId != EntityId.None && Mathf.Abs(wall.normal.y) < MinimumGroundNormal)
                    {
                        wallNormals[i] = new Vector3(wall.normal.x, 0f, wall.normal.z).normalized;
                        wallPoints[i] = wall.point;
                    }
                }

                var floor = hits[floorQueries[i]];
                cachedGroundY[i] = float.NegativeInfinity;
                if (floor.colliderEntityId != EntityId.None && floor.normal.y >= MinimumGroundNormal)
                {
                    float height = floor.point.y - footHeights[i];
                    if (height <= positions[i].y + .35f)
                    {
                        cachedGroundY[i] = height;
                        if (positions[i].y - height <= .35f)
                            lastGrounded[i] = new Vector3(positions[i].x, height, positions[i].z);
                    }
                }
            }
        }

        private void Integrate(int i, float dt)
        {
            Vector3 before = positions[i];
            Vector3 direction = directions[i];
            Vector3 rawStep = direction * Mathf.Min(distanceToTarget[i], moveSpeeds[i] * dt);
            var separated = SwarmStep(i, before, direction, out float swarmGround, out bool climbSwarm);
            Vector3 step = rawStep + separated * dt;
            Vector3 wallNormal = wallNormals[i];
            bool climbWall = Vector3.Dot(direction, wallNormal) < -.05f;
            isClimbingWall[i] = climbWall;
            isClimbingSwarm[i] = climbSwarm;
            Vector3 next = before;
            if (climbWall)
            {
                float clearance = Mathf.Max(0f, Vector3.Dot(before - wallPoints[i], wallNormal) - radii[i]);
                float inward = Vector3.Dot(step, wallNormal);
                if (inward < -clearance) step += wallNormal * (-inward - clearance);
            }
            if (climbWall || climbSwarm)
            {
                verticalVelocities[i] = 0f;
                next.y += climbSpeeds[i] * dt;
            }
            else
            {
                float floor = Mathf.Max(cachedGroundY[i], swarmGround);
                verticalVelocities[i] -= 25f * dt;
                next.y += verticalVelocities[i] * dt;
                if (next.y <= floor)
                {
                    next.y = floor;
                    verticalVelocities[i] = 0f;
                }
                else if (float.IsNegativeInfinity(floor) && next.y < lastGrounded[i].y - 1.5f)
                {
                    next = lastGrounded[i];
                    step = Vector3.zero;
                    cachedGroundY[i] = next.y;
                    verticalVelocities[i] = 0f;
                    sampled[i] = false;
                }
            }

            next += step;
            float yaw = yRotations[i];
            if (distanceToTarget[i] > .01f)
                yaw = Mathf.Atan2(direction.x, direction.z) * Mathf.Rad2Deg;
            bool turned = Mathf.Abs(Mathf.DeltaAngle(yRotations[i], yaw)) > 2f;
            if ((next - before).sqrMagnitude < .00000001f && !turned) return;

            positions[i] = next;
            if (turned) yRotations[i] = yaw;
            var rotation = Quaternion.Euler(0f, yRotations[i], 0f);
            roots[i].SetPositionAndRotation(next, rotation);
            renderMatrices[i] = Matrix4x4.TRS(next, rotation, scales[i]);
        }

        private Vector3 SwarmStep(int i, Vector3 position, Vector3 direction, out float support, out bool climbing)
        {
            support = float.NegativeInfinity;
            climbing = false;
            Vector3 repel = Vector3.zero;
            int cx = HordeSpatialGrid.Cell(position.x), cz = HordeSpatialGrid.Cell(position.z);
            float feet = position.y + footHeights[i];
            for (int dz = -1; dz <= 1; dz++)
            {
                for (int dx = -1; dx <= 1; dx++)
                {
                    int inspected = 0;
                    for (int other = grid.Head(cx + dx, cz + dz); other >= 0 && inspected < CandidateLimitPerCell; other = grid.Next(other))
                    {
                        if (i == other) continue;
                        inspected++;
                        Vector3 otherPosition = positions[other];
                        float baseDifference = position.y - otherPosition.y;
                        if (baseDifference > topOffsets[other] + .4f || baseDifference < -topOffsets[i]) continue;
                        float x = otherPosition.x - position.x;
                        float z = otherPosition.z - position.z;
                        float squared = x * x + z * z;
                        if (squared > SwarmRadius * SwarmRadius) continue;
                        float top = otherPosition.y + topOffsets[other];
                        float radius = radii[i] + radii[other];

                        if (squared < radius * radius * .37f && feet >= top - .26f)
                        {
                            support = Mathf.Max(support, top - footHeights[i]);
                            continue;
                        }
                        if (squared < .000025f)
                        {
                            if (Mathf.Abs(baseDifference) < .45f)
                                repel.x += (i & 1) == 0 ? .12f : -.12f;
                            continue;
                        }
                        float distance = Mathf.Sqrt(squared);
                        float front = (x * direction.x + z * direction.z) / distance;
                        if (front > .45f && distance <= climbDistances[i] && feet < top - .08f &&
                            baseDifference >= -.2f && climbSpeeds[i] > 0f)
                            climbing = true;
                        if (Mathf.Abs(baseDifference) < .45f && distance < radius)
                        {
                            float strength = (radius - distance) * .25f / distance;
                            repel.x -= x * strength;
                            repel.z -= z * strength;
                        }
                    }
                }
            }
            return Vector3.ClampMagnitude(repel, .55f);
        }

        private static Vector3 DirectionFor(EnemyUnit unit, Vector3 position, bool hasTarget, Vector3 target,
            out float distance)
        {
            distance = 0f;
            var bridge = unit.Bridge;
            if (bridge && bridge.Owner)
            {
                var combatTarget = bridge.Target;
                if (!combatTarget || !combatTarget.IsTargetable || bridge.HoldMovement) return Vector3.zero;
                target = combatTarget.transform.position;
            }
            else if (!hasTarget) return Vector3.zero;

            Vector3 direction = target - position;
            direction.y = 0f;
            distance = direction.magnitude;
            return distance > .01f ? direction / distance : Vector3.zero;
        }

        internal void PlayMove(EnemyUnit unit)
        {
            int i = unit.ManagerIndex;
            if (i < 0) return;
            activeClips[i] = unit.MoveClip;
            animStates[i] = 0;
            animTimers[i] = unit.MoveClip != null ? animPhases[i] * unit.MoveClip.Duration : 0f;
            animSpeeds[i] = 1f;
        }

        internal void PlayAttack(EnemyUnit unit, BakedClip clip, float speed)
        {
            int i = unit.ManagerIndex;
            if (i < 0 || clip == null) return;
            activeClips[i] = clip;
            animStates[i] = 1;
            animTimers[i] = 0f;
            animSpeeds[i] = Mathf.Max(.01f, speed);
        }

        internal BakedClip ClipFor(int i) => i >= 0 ? activeClips[i] : null;
        internal bool PlayingAttack(int i) => i >= 0 && animStates[i] == 1;

        internal int ResolveFrame(int i)
        {
            if (i < 0 || activeClips[i] == null) return -1;
            var clip = activeClips[i];
            return Mathf.Min(Mathf.FloorToInt(animTimers[i] * clip.fps), clip.frames.Length - 1);
        }

        private void Update()
        {
            float now = Time.time;
            float dt = Time.deltaTime;
            for (int i = 0; i < activeCount;)
            {
                var unit = units[i];
                var clip = activeClips[i];
                if (clip != null)
                {
                    float time = animTimers[i] + dt * animSpeeds[i];
                    if (animStates[i] == 1 && time >= clip.Duration) PlayMove(unit);
                    else animTimers[i] = time < clip.Duration ? time : time % clip.Duration;
                }
                if (dt > 0f && unit.Bridge) unit.Bridge.Tick(now, dt);
                if (i < activeCount && units[i] == unit) i++;
            }
        }

        private Camera renderCamera;

        private void LateUpdate()
        {
            using var sample = RenderMarker.Auto();
            VisibleCount = 0;
            if (activeCount == 0) return;
            if (!renderCamera || !renderCamera.isActiveAndEnabled || !renderCamera.CompareTag("MainCamera"))
                renderCamera = Camera.main;
            Camera view = renderCamera;
            bool perspective = view && !view.orthographic;
            Vector3 eye = view ? view.transform.position : Vector3.zero;
            Vector3 forward = view ? view.transform.forward : Vector3.forward;
            float resolutionScale = view ? view.pixelHeight * .5f / (perspective
                ? Mathf.Tan(view.fieldOfView * .5f * Mathf.Deg2Rad) : view.orthographicSize) : float.PositiveInfinity;
            float rangeSquared = maxRenderDistance * maxRenderDistance;
            if (view) GeometryUtility.CalculateFrustumPlanes(view, viewPlanes);
            BakedClip lastClip = null;
            int lastLayer = -1;
            ClipBatches batches = null;

            for (int i = 0; i < activeCount; i++)
            {
                int frame = ResolveFrame(i);
                if (frame < 0) continue;
                Vector3 fromEye = positions[i] - eye;
                float radius = Mathf.Max(.5f, topOffsets[i]);
                inView[i] = !view || (fromEye.sqrMagnitude <= rangeSquared && InFrustum(positions[i], radius));
                if (!inView[i]) continue;
                var unit = units[i];
                var clip = activeClips[i];
                if (canInstance)
                {
                    float depth = perspective ? Mathf.Max(.1f, Vector3.Dot(fromEye, forward)) : 1f;
                    float pixels = resolutionScale / depth * clip.FrameHeight(frame) * Mathf.Abs(scales[i].y);
                    int layer = unit.RenderLayer;
                    if (lastClip != clip || lastLayer != layer)
                    {
                        var key = (clip, layer);
                        if (!renderBatches.TryGetValue(key, out batches))
                        {
                            batches = new ClipBatches(clip, layer);
                            renderBatches.Add(key, batches);
                        }
                        lastClip = clip;
                        lastLayer = layer;
                    }
                    var batch = batches.ForFrame(frame, pixels);
                    if (batch != null)
                    {
                        unit.UseInstancedRendering();
                        batch.Add(renderMatrices[i]);
                        VisibleCount++;
                        continue;
                    }
                }
                if (clip.frames[frame]) unit.DrawFallback(clip.frames[frame], clip.materials);
            }

            foreach (var entry in renderBatches) entry.Value.Submit();
        }

        private bool InFrustum(Vector3 center, float radius)
        {
            foreach (var plane in viewPlanes)
                if (plane.GetDistanceToPoint(center) < -radius) return false;
            return true;
        }

        private sealed class ClipBatches
        {
            private readonly RenderBatch[] full, mid, far;

            public ClipBatches(BakedClip clip, int layer)
            {
                full = Create(clip.frames, clip.materials, layer);
                mid = Create(clip.midFrames, clip.materials, layer);
                far = Create(clip.farFrames, clip.materials, layer);
            }

            public RenderBatch ForFrame(int frame, float pixels)
            {
                var lod = pixels < 48f ? far : pixels < 96f ? mid : full;
                return (frame < lod.Length ? lod[frame] : null) ?? full[frame];
            }

            public void Submit()
            {
                foreach (var batch in full) batch?.Submit();
                foreach (var batch in mid) batch?.Submit();
                foreach (var batch in far) batch?.Submit();
            }

            private static RenderBatch[] Create(Mesh[] frames, Material[] materials, int layer)
            {
                if (frames == null) return System.Array.Empty<RenderBatch>();
                var batches = new RenderBatch[frames.Length];
                for (int i = 0; i < batches.Length; i++)
                    if (frames[i]) batches[i] = RenderBatch.Create(frames[i], materials, layer);
                return batches;
            }
        }

        private sealed class RenderBatch
        {
            // URP Lit stores both transform matrices in the instance data.
            private const int Capacity = 511;
            private readonly Matrix4x4[] matrices = new Matrix4x4[Capacity];
            private readonly Mesh mesh;
            private readonly RenderParams[] parameters;
            private int count;

            private RenderBatch(Mesh mesh, Material[] materials, int layer)
            {
                this.mesh = mesh;
                parameters = new RenderParams[mesh.subMeshCount];
                for (int i = 0; i < parameters.Length; i++)
                    parameters[i] = new RenderParams(materials[i])
                    {
                        layer = layer,
                        shadowCastingMode = ShadowCastingMode.Off,
                        receiveShadows = false,
                        lightProbeUsage = LightProbeUsage.Off
                    };
            }

            public static RenderBatch Create(Mesh mesh, Material[] materials, int layer)
            {
                if (materials == null || materials.Length < mesh.subMeshCount) return null;
                for (int i = 0; i < mesh.subMeshCount; i++)
                    if (!materials[i] || !materials[i].enableInstancing) return null;
                return new RenderBatch(mesh, materials, layer);
            }

            public void Add(Matrix4x4 matrix)
            {
                matrices[count++] = matrix;
                if (count == Capacity) Submit();
            }

            public void Submit()
            {
                if (count == 0) return;
                for (int i = 0; i < parameters.Length; i++)
                    Graphics.RenderMeshInstanced(parameters[i], mesh, i, matrices, count);
                count = 0;
            }
        }
    }
}
