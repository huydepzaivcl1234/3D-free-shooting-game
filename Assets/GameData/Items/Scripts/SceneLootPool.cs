using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.SceneManagement;
using Object = UnityEngine.Object;

namespace MiningSimulator.Ores
{
    // The pool owns visual/physics shells only. Loot amounts and courier claims
    // are always owned by the active pickup or the current run.
    internal sealed class SceneLootPool : MonoBehaviour
    {
        private const int MaxIdle = 192;
        private const float IdleSeconds = 15f;
        private static readonly Dictionary<Scene, SceneLootPool> pools = new();
        private readonly Dictionary<(Type, Object), Bucket> buckets = new();
        private Transform storage;
        private float nextTrim;
        internal int Stored { get; private set; }
        internal int Created { get; private set; }
        internal int Reused { get; private set; }
        internal int Discarded { get; private set; }

        internal sealed class Bucket
        {
            internal readonly Stack<Component> idle = new();
            internal SceneLootPool owner;
            internal int limit;
            internal float lastUse;
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetPools() => pools.Clear();

        internal static T Rent<T>(Scene scene, Object key, int capacity, out Bucket bucket) where T : Component
        {
            if (!pools.TryGetValue(scene, out var pool) || !pool)
            {
                var root = new GameObject("Scene loot pool");
                SceneManager.MoveGameObjectToScene(root, scene);
                pool = root.AddComponent<SceneLootPool>();
                var holder = new GameObject("Idle pickups");
                holder.SetActive(false);
                holder.transform.SetParent(root.transform, false);
                pool.storage = holder.transform;
                pools[scene] = pool;
            }
            var id = (typeof(T), key);
            if (!pool.buckets.TryGetValue(id, out bucket))
            {
                bucket = new Bucket { owner = pool, limit = capacity };
                pool.buckets.Add(id, bucket);
            }
            bucket.lastUse = Time.unscaledTime;
            while (bucket.idle.Count > 0)
            {
                var saved = (T)bucket.idle.Pop();
                pool.Stored--;
                if (!saved) continue;
                pool.Reused++;
                saved.transform.SetParent(pool.transform, false);
                saved.transform.localScale = Vector3.one;
                saved.transform.localRotation = Quaternion.identity;
                return saved;
            }
            var go = new GameObject(typeof(T).Name);
            go.SetActive(false);
            go.transform.SetParent(pool.transform, false);
            pool.Created++;
            return go.GetComponent<T>() ?? go.AddComponent<T>();
        }

        internal static void Return(Component item, ref Bucket lease)
        {
            var bucket = lease;
            lease = null;
            var go = item.gameObject;
            go.SetActive(false);
            var pool = bucket?.owner;
            if (!pool || !pool.storage || !go.scene.isLoaded)
            {
                Destroy(go);
                return;
            }
            if (bucket.idle.Count >= bucket.limit || pool.Stored >= MaxIdle)
            {
                pool.Discarded++;
                Destroy(go);
                return;
            }
            item.transform.SetParent(pool.storage, false);
            bucket.idle.Push(item);
            bucket.lastUse = Time.unscaledTime;
            pool.Stored++;
        }

        private void Update()
        {
            if (Stored == 0 || Time.unscaledTime < nextTrim) return;
            nextTrim = Time.unscaledTime + .5f;
            int budget = 8;
            foreach (var bucket in buckets.Values)
            {
                if (Time.unscaledTime - bucket.lastUse < IdleSeconds) continue;
                while (bucket.idle.Count > 2)
                {
                    var item = bucket.idle.Pop();
                    if (item) Destroy(item.gameObject);
                    Stored--;
                    Discarded++;
                    if (--budget == 0) return;
                }
            }
        }

        private void OnDestroy()
        {
            if (pools.TryGetValue(gameObject.scene, out var pool) && pool == this)
                pools.Remove(gameObject.scene);
            buckets.Clear();
        }
    }
}
