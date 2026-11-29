using System;
using UnityEngine;

namespace MiningSimulator.Ores
{
    [Serializable]
    public sealed class BakedClip
    {
        public string state;
        public Mesh[] frames = Array.Empty<Mesh>();
        [Min(1f)] public float fps = 8f;
        [Min(0f)] public float duration;
        public bool loop;
        public Mesh[] midFrames = Array.Empty<Mesh>();
        public Mesh[] farFrames = Array.Empty<Mesh>();
        public Material[] materials = Array.Empty<Material>();

        [NonSerialized] private float[] frameHeights;

        internal float FrameHeight(int frame)
        {
            if (frameHeights == null || frameHeights.Length != frames.Length)
            {
                frameHeights = new float[frames.Length];
                for (int i = 0; i < frames.Length; i++)
                    if (frames[i]) frameHeights[i] = frames[i].bounds.size.y;
            }
            return frameHeights[frame];
        }

        internal bool HasFrames => frames is { Length: > 0 };
        internal float Duration => duration > 0f ? duration : frames.Length / Mathf.Max(1f, fps);
    }

    [CreateAssetMenu(fileName = "Baked Animation", menuName = "Survivor/Enemies/Baked Animation")]
    public sealed class BakedAnimationData : ScriptableObject
    {
        public BakedClip[] clips = Array.Empty<BakedClip>();

        // Retain the original serialized fields so existing flipbooks continue to load.
        [HideInInspector] public Mesh[] frames = Array.Empty<Mesh>();
        [HideInInspector] public float fps = 8f;
        [HideInInspector] public Mesh[] midFrames = Array.Empty<Mesh>();
        [HideInInspector] public Mesh[] farFrames = Array.Empty<Mesh>();
        [HideInInspector] public Material[] materials = Array.Empty<Material>();
        [HideInInspector] public bool loop = true;

        [NonSerialized] private BakedClip legacy;

        public BakedClip FindClip(string state)
        {
            if (clips == null) return null;
            foreach (var clip in clips)
                if (clip != null && clip.state == state && clip.HasFrames) return clip;
            return null;
        }

        public BakedClip LegacyClip() => frames is { Length: > 0 }
            ? legacy ??= new BakedClip
            {
                state = "Move", frames = frames, fps = fps, loop = loop,
                midFrames = midFrames, farFrames = farFrames, materials = materials
            }
            : null;
    }
}
