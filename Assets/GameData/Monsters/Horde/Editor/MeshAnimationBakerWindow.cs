using System;
using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.SceneManagement;

namespace MiningSimulator.Ores.Editor
{
    public sealed class MeshAnimationBakerWindow : EditorWindow
    {
        [SerializeField] private GameObject target;
        [SerializeField] private AnimationClip[] clips = new AnimationClip[2];
        [SerializeField, Min(1)] private int sampleFps = 8;
        [SerializeField] private string outputFolder = "Assets/GameData/Monsters/Horde/Baked";

        [MenuItem("Tools/Bake SkinnedMesh Flipbook")]
        private static void Open() => GetWindow<MeshAnimationBakerWindow>("Mesh Flipbook Baker");

        private void OnGUI()
        {
            target = (GameObject)EditorGUILayout.ObjectField("Target", target, typeof(GameObject), true);
            var fields = new SerializedObject(this);
            EditorGUILayout.PropertyField(fields.FindProperty(nameof(clips)), true);
            fields.ApplyModifiedProperties();
            EditorGUILayout.HelpBox("First clip: Move. Second clip: Attack (optional). Extra clips use their asset names.", MessageType.Info);
            sampleFps = Mathf.Clamp(EditorGUILayout.IntField("Sample FPS", sampleFps), 1, 60);
            outputFolder = EditorGUILayout.TextField("Output folder", outputFolder);

            using (new EditorGUI.DisabledScope(!target || clips == null || clips.Length == 0 || !clips[0] || EditorApplication.isPlayingOrWillChangePlaymode))
            {
                if (GUILayout.Button("Bake Flipbook"))
                {
                    try
                    {
                        var data = Bake(target, clips, sampleFps, outputFolder);
                        Selection.activeObject = data;
                        EditorGUIUtility.PingObject(data);
                    }
                    catch (Exception error)
                    {
                        Debug.LogException(error);
                        EditorUtility.DisplayDialog("Bake failed", error.Message, "OK");
                    }
                }
            }
        }

        public static BakedAnimationData Bake(GameObject source, AnimationClip animation, int rate, string folder)
        {
            return Bake(source, new[] { animation }, rate, folder);
        }

        public static BakedAnimationData Bake(GameObject source, AnimationClip[] animations, int rate, string folder)
        {
            if (!source || animations == null || animations.Length == 0 || !animations[0])
                throw new ArgumentException("Assign a target and a Move clip.");
            if (rate < 1 || rate > 60) throw new ArgumentOutOfRangeException(nameof(rate));
            if (EditorApplication.isPlayingOrWillChangePlaymode || AnimationMode.InAnimationMode())
                throw new InvalidOperationException("Exit Play Mode and animation preview before baking.");
            if (!source.GetComponentInChildren<SkinnedMeshRenderer>(true))
                throw new ArgumentException("The target has no SkinnedMeshRenderer.");

            EnsureAssetFolder(folder);
            string name = SafeFileName(source.name + " - Flipbook");
            string destination = AssetDatabase.GenerateUniqueAssetPath(folder + "/" + name);
            AssetDatabase.CreateFolder(folder, Path.GetFileName(destination));
            if (!AssetDatabase.IsValidFolder(destination))
                throw new IOException("Could not create " + destination);

            try
            {
                var data = CreateInstance<BakedAnimationData>();
                AssetDatabase.CreateAsset(data, destination + "/Flipbook.asset");
                var baked = new List<BakedClip>();
                var instances = new Dictionary<Material, Material>();
                for (int i = 0; i < animations.Length; i++)
                {
                    var animation = animations[i];
                    if (!animation) continue;
                    string state = i == 0 ? "Move" : i == 1 ? "Attack" : animation.name;
                    if (baked.Exists(clip => clip.state == state))
                        throw new ArgumentException("Duplicate animation state " + state);
                    string clipFolder = $"{i:D2} {SafeFileName(state)}";
                    AssetDatabase.CreateFolder(destination, clipFolder);
                    baked.Add(BakeClip(source, animation, rate, data, instances, state, destination + "/" + clipFolder));
                }
                data.clips = baked.ToArray();
                EditorUtility.SetDirty(data);
                AssetDatabase.SaveAssets();
                return data;
            }
            catch
            {
                AssetDatabase.DeleteAsset(destination);
                throw;
            }
        }

        private static BakedClip BakeClip(GameObject source, AnimationClip animation, int rate,
            BakedAnimationData data, Dictionary<Material, Material> instances, string state, string destination)
        {
            Scene scene = default;
            var snapshots = new List<Mesh>();
            bool sampling = false;
            try
            {
                scene = EditorSceneManager.NewPreviewScene();
                var clone = Instantiate(source);
                SceneManager.MoveGameObjectToScene(clone, scene);
                Transform animationRoot = FindAnimationRoot(clone, animation);
                Matrix4x4 restRoot = clone.transform.worldToLocalMatrix * animationRoot.localToWorldMatrix;
                var renderers = clone.GetComponentsInChildren<SkinnedMeshRenderer>(true);
                var sources = new List<(SkinnedMeshRenderer renderer, Mesh mesh)>();
                var materialSlots = new List<Material>();
                foreach (var renderer in renderers)
                {
                    if (!renderer.sharedMesh || !renderer.enabled || !renderer.gameObject.activeSelf) continue;
                    var snapshot = new Mesh { indexFormat = IndexFormat.UInt32 };
                    snapshots.Add(snapshot);
                    sources.Add((renderer, snapshot));

                    var materials = renderer.sharedMaterials;
                    for (int slot = 0; slot < renderer.sharedMesh.subMeshCount; slot++)
                        materialSlots.Add(materials.Length > 0 ? materials[Mathf.Min(slot, materials.Length - 1)] : null);
                }
                if (sources.Count == 0) throw new ArgumentException("No enabled skinned meshes to bake.");

                bool loop = state == "Move" || (state != "Attack" && animation.isLooping);
                int samples = Mathf.Max(1, Mathf.CeilToInt(animation.length * rate)) + (loop ? 0 : 1);
                var clip = new BakedClip
                {
                    state = state, fps = rate, duration = animation.length, loop = loop,
                    frames = new Mesh[samples], materials = new Material[materialSlots.Count]
                };
                for (int i = 0; i < materialSlots.Count; i++)
                {
                    var material = materialSlots[i];
                    if (!material) continue;
                    if (!instances.TryGetValue(material, out var copy))
                    {
                        copy = new Material(material) { name = material.name + " (Horde)", enableInstancing = true };
                        AssetDatabase.AddObjectToAsset(copy, data);
                        instances.Add(material, copy);
                    }
                    clip.materials[i] = copy;
                }

                var combine = new CombineInstance[materialSlots.Count];
                AnimationMode.StartAnimationMode();
                sampling = true;
                for (int frame = 0; frame < samples; frame++)
                {
                    AnimationMode.BeginSampling();
                    try
                    {
                        AnimationMode.SampleAnimationClip(animationRoot.gameObject, animation, Mathf.Min(animation.length, (float)frame / rate));
                    }
                    finally { AnimationMode.EndSampling(); }

                    int slot = 0;
                    Matrix4x4 inverse = clone.transform.worldToLocalMatrix;
                    foreach (var (renderer, snapshot) in sources)
                    {
                        renderer.BakeMesh(snapshot, false);
                        Matrix4x4 basis = renderer.transform.IsChildOf(animationRoot) || renderer.transform == animationRoot
                            ? restRoot * animationRoot.worldToLocalMatrix : inverse;
                        Matrix4x4 toRoot = basis * renderer.transform.localToWorldMatrix;
                        for (int submesh = 0; submesh < snapshot.subMeshCount; submesh++)
                            combine[slot++] = new CombineInstance
                            {
                                mesh = snapshot,
                                subMeshIndex = submesh,
                                transform = toRoot
                            };
                    }

                    var mesh = new Mesh { name = $"Frame {frame:D04}", indexFormat = IndexFormat.UInt32 };
                    mesh.CombineMeshes(combine, false, true);
                    mesh.RecalculateBounds();
                    AssetDatabase.CreateAsset(mesh, destination + $"/{frame:D04}.asset");
                    clip.frames[frame] = mesh;
                }

                return clip;
            }
            finally
            {
                if (sampling) AnimationMode.StopAnimationMode();
                foreach (var snapshot in snapshots) DestroyImmediate(snapshot);
                if (scene.IsValid()) EditorSceneManager.ClosePreviewScene(scene);
            }
        }

        private static Transform FindAnimationRoot(GameObject clone, AnimationClip animation)
        {
            var paths = new HashSet<string>(StringComparer.Ordinal);
            foreach (var binding in AnimationUtility.GetCurveBindings(animation))
                if (!string.IsNullOrEmpty(binding.path)) paths.Add(binding.path);
            Transform best = clone.transform;
            int bestScore = Score(best);
            var animators = clone.GetComponentsInChildren<Animator>(true);
            if (paths.Count == 0 && animators.Length == 1) return animators[0].transform;
            foreach (var animator in animators)
            {
                int score = Score(animator.transform);
                if (score <= bestScore) continue;
                best = animator.transform;
                bestScore = score;
            }
            return best;

            int Score(Transform root)
            {
                int matches = 0;
                foreach (string path in paths)
                    if (root.Find(path)) matches++;
                return matches;
            }
        }

        private static void EnsureAssetFolder(string path)
        {
            if (string.IsNullOrEmpty(path) || (path != "Assets" && !path.StartsWith("Assets/", StringComparison.Ordinal)))
                throw new ArgumentException("Place the output inside Assets.");
            string[] pieces = path.Split('/');
            foreach (string piece in pieces)
                if (string.IsNullOrWhiteSpace(piece) || piece is "." or ".." || SafeFileName(piece) != piece)
                    throw new ArgumentException("The output contains an invalid folder name.");

            string parent = "Assets";
            for (int i = 1; i < pieces.Length; i++)
            {
                string next = parent + "/" + pieces[i];
                if (!AssetDatabase.IsValidFolder(next)) AssetDatabase.CreateFolder(parent, pieces[i]);
                if (!AssetDatabase.IsValidFolder(next)) throw new IOException("Could not create " + next);
                parent = next;
            }
        }

        private static string SafeFileName(string name)
        {
            foreach (char character in Path.GetInvalidFileNameChars())
                name = name.Replace(character, '_');
            return name.Trim().TrimEnd('.');
        }
    }
}
