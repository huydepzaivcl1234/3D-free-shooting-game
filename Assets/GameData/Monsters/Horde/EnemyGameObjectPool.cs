using System;
using System.Collections.Generic;
using UnityEngine;

namespace MiningSimulator.Ores
{
    public interface IPoolableEnemy
    {
        void OnSpawnFromPool();
        void OnReturnToPool();
    }

    [DisallowMultipleComponent]
    public sealed class EnemyGameObjectPool : MonoBehaviour
    {
        private static readonly Dictionary<GameObject, EnemyGameObjectPool> Owners = new();
        private readonly Dictionary<EntityId, Stack<GameObject>> prefabs = new();
        private readonly Dictionary<GameObject, EntityId> prefabByInstance = new();
        private readonly Dictionary<GameObject, Entry> entries = new();
        private readonly HashSet<EntityId> pooled = new();
        private readonly List<Entry> active = new();
        private readonly List<Entry> scheduled = new();
        private Transform storage;

        public int ActiveCount => active.Count;
        public int PooledCount => pooled.Count;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetOwners() => Owners.Clear();

        private sealed class Entry
        {
            public GameObject instance;
            public EntityId id;
            public int activeIndex = -1, scheduledIndex = -1;
            public float returnAt;
            public Vector3 scale;
            public IPoolableEnemy[] callbacks;
            public CharacterHealth health;
            public Body[] bodies;
            public Shape[] shapes;
            public Rig[] rigs;
            public Visual[] visuals;
        }

        private struct Body { public Rigidbody rigidbody; public RigidbodyConstraints constraints; public bool kinematic, gravity; }
        private struct Shape
        {
            public Collider collider;
            public bool enabled;
            public float height, radius, stepOffset;
            public Vector3 center;
        }
        private struct Rig
        {
            public Animator animator;
            public bool enabled;
            public float speed;
            public Vector3 position, scale;
            public Quaternion rotation;
        }
        private struct Visual
        {
            public Renderer renderer;
            public bool enabled, hidden;
            public List<Material> materials;
        }

        public void Prewarm(GameObject prefab, int count)
        {
            if (!prefab || count <= 0) return;
            EntityId key = prefab.GetEntityId();
            if (!prefabs.TryGetValue(key, out var bucket))
                prefabs.Add(key, bucket = new Stack<GameObject>(count));
            if (bucket.Count >= count) return;
            if (!storage)
            {
                storage = new GameObject("Inactive Enemies").transform;
                storage.SetParent(transform, false);
                storage.gameObject.SetActive(false);
            }
            int total = entries.Count + count - bucket.Count;
            if (active.Capacity < total) active.Capacity = total;
            if (scheduled.Capacity < total) scheduled.Capacity = total;
            while (bucket.Count < count)
            {
                var instance = Instantiate(prefab, storage);
                instance.SetActive(false);
                var entry = Capture(instance, prefab.transform.localScale);
                entries.Add(instance, entry);
                prefabByInstance.Add(instance, key);
                Owners.Add(instance, this);
                pooled.Add(entry.id);
                bucket.Push(instance);
            }
        }

        private static Entry Capture(GameObject instance, Vector3 scale)
        {
            var entry = new Entry { instance = instance, id = instance.GetEntityId(), scale = scale,
                health = instance.GetComponent<CharacterHealth>() };
            var callbacks = new List<IPoolableEnemy>(4);
            foreach (var behavior in instance.GetComponentsInChildren<MonoBehaviour>(true))
                if (behavior is IPoolableEnemy callback) callbacks.Add(callback);
            entry.callbacks = callbacks.ToArray();

            var bodies = instance.GetComponentsInChildren<Rigidbody>(true);
            entry.bodies = new Body[bodies.Length];
            for (int i = 0; i < bodies.Length; i++)
                entry.bodies[i] = new Body { rigidbody = bodies[i], constraints = bodies[i].constraints,
                    kinematic = bodies[i].isKinematic, gravity = bodies[i].useGravity };

            var shapes = instance.GetComponentsInChildren<Collider>(true);
            entry.shapes = new Shape[shapes.Length];
            for (int i = 0; i < shapes.Length; i++)
            {
                var shape = new Shape { collider = shapes[i], enabled = shapes[i].enabled };
                if (shape.collider is CharacterController motor)
                {
                    shape.height = motor.height;
                    shape.radius = motor.radius;
                    shape.center = motor.center;
                    shape.stepOffset = motor.stepOffset;
                }
                entry.shapes[i] = shape;
            }

            var animators = instance.GetComponentsInChildren<Animator>(true);
            entry.rigs = new Rig[animators.Length];
            for (int i = 0; i < animators.Length; i++)
            {
                var rig = animators[i];
                var tr = rig.transform;
                entry.rigs[i] = new Rig { animator = rig, enabled = rig.enabled, speed = rig.speed,
                    position = tr.localPosition, scale = tr.localScale, rotation = tr.localRotation };
            }

            var renderers = instance.GetComponentsInChildren<Renderer>(true);
            entry.visuals = new Visual[renderers.Length];
            for (int i = 0; i < renderers.Length; i++)
            {
                var materialSlots = new List<Material>();
                renderers[i].GetSharedMaterials(materialSlots);
                entry.visuals[i] = new Visual { renderer = renderers[i], enabled = renderers[i].enabled,
                    hidden = renderers[i].forceRenderingOff, materials = materialSlots };
            }
            return entry;
        }

        public GameObject Spawn(GameObject prefab, Vector3 pos, Quaternion rot)
        {
            if (!prefab || !prefabs.TryGetValue(prefab.GetEntityId(), out var bucket)) return null;
            while (bucket.Count != 0)
            {
                var instance = bucket.Pop();
                var entry = entries[instance];
                if (!pooled.Remove(entry.id)) continue;
                if (!instance)
                {
                    entries.Remove(instance);
                    prefabByInstance.Remove(instance);
                    Owners.Remove(instance);
                    continue;
                }

                var tr = instance.transform;
                tr.SetParent(transform, false);
                tr.localScale = entry.scale;
                tr.SetPositionAndRotation(pos, rot);
                foreach (var body in entry.bodies)
                {
                    var rigidbody = body.rigidbody;
                    if (!rigidbody) continue;
                    rigidbody.isKinematic = body.kinematic;
                    rigidbody.useGravity = body.gravity;
                    rigidbody.constraints = body.constraints;
                    if (!body.kinematic)
                    {
                        rigidbody.linearVelocity = Vector3.zero;
                        rigidbody.angularVelocity = Vector3.zero;
                    }
                }
                foreach (var shape in entry.shapes)
                {
                    if (!shape.collider) continue;
                    if (shape.collider is CharacterController motor)
                    {
                        motor.radius = shape.radius;
                        motor.height = shape.height;
                        motor.center = shape.center;
                        motor.stepOffset = shape.stepOffset;
                    }
                    shape.collider.enabled = shape.enabled;
                }
                foreach (var visual in entry.visuals)
                {
                    if (!visual.renderer) continue;
                    visual.renderer.enabled = visual.enabled;
                    visual.renderer.forceRenderingOff = visual.hidden;
                    visual.renderer.SetSharedMaterials(visual.materials);
                    visual.renderer.SetPropertyBlock(null);
                }
                foreach (var rig in entry.rigs)
                {
                    if (!rig.animator) continue;
                    var rigTransform = rig.animator.transform;
                    if (rigTransform != tr)
                    {
                        rigTransform.SetLocalPositionAndRotation(rig.position, rig.rotation);
                        rigTransform.localScale = rig.scale;
                    }
                    rig.animator.enabled = rig.enabled;
                    rig.animator.speed = rig.speed;
                }

                entry.activeIndex = active.Count;
                active.Add(entry);
                instance.SetActive(true);
                foreach (var rig in entry.rigs)
                {
                    if (!rig.animator || !rig.animator.isActiveAndEnabled || !rig.animator.runtimeAnimatorController) continue;
                    rig.animator.Rebind();
                    rig.animator.Update(0f);
                }
                foreach (var callback in entry.callbacks) callback.OnSpawnFromPool();
                return instance;
            }
            return null;
        }

        public void Return(GameObject instance)
        {
            if (ReferenceEquals(instance, null) || !entries.TryGetValue(instance, out var entry) ||
                entry.activeIndex < 0 || !pooled.Add(entry.id)) return;
            RemoveScheduled(entry);
            int index = entry.activeIndex;
            int last = active.Count - 1;
            active[index] = active[last];
            active[index].activeIndex = index;
            active.RemoveAt(last);
            entry.activeIndex = -1;
            if (!instance)
            {
                pooled.Remove(entry.id);
                entries.Remove(instance);
                prefabByInstance.Remove(instance);
                Owners.Remove(instance);
                return;
            }
            if (entry.health) entry.health.InvalidatePoolLease();
            instance.SetActive(false);
            foreach (var callback in entry.callbacks) callback.OnReturnToPool();
            // During spawner shutdown Unity disallows reparenting its children.
            // Spawn restores the active parent when this lease is used again.
            if (storage && gameObject.activeInHierarchy) instance.transform.SetParent(storage, false);
            prefabs[prefabByInstance[instance]].Push(instance);
        }

        public void ReturnAll()
        {
            while (active.Count != 0) Return(active[active.Count - 1].instance);
        }

        private void RemoveScheduled(Entry entry)
        {
            int index = entry.scheduledIndex;
            if (index < 0) return;
            int last = scheduled.Count - 1;
            scheduled[index] = scheduled[last];
            scheduled[index].scheduledIndex = index;
            scheduled.RemoveAt(last);
            entry.scheduledIndex = -1;
        }

        private void LateUpdate()
        {
            float now = Time.time;
            for (int i = scheduled.Count - 1; i >= 0; i--)
            {
                var entry = scheduled[i];
                if (now >= entry.returnAt || !entry.instance) Return(entry.instance);
            }
        }

        internal static bool IsPooledEnemy(GameObject instance) => Owners.ContainsKey(instance);

        internal static void ReturnOrDestroy(GameObject instance, float delay = 0f)
        {
            if (!instance) return;
            if (!Owners.TryGetValue(instance, out var owner) || !owner)
            {
                Destroy(instance, delay);
                return;
            }
            var entry = owner.entries[instance];
            if (entry.activeIndex < 0) return;
            float at = Time.time + Mathf.Max(0f, delay);
            if (entry.scheduledIndex >= 0) { entry.returnAt = Mathf.Min(entry.returnAt, at); return; }
            entry.returnAt = at;
            entry.scheduledIndex = owner.scheduled.Count;
            owner.scheduled.Add(entry);
        }

        private void OnDestroy()
        {
            foreach (var entry in entries.Keys) Owners.Remove(entry);
        }
    }
}

