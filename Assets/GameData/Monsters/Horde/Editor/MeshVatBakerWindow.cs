using System;
using System.Collections.Generic;
using Survivor.CrowdPrototype;
using UnityEditor;
using UnityEngine;

namespace MiningSimulator.Ores.Editor
{
    public sealed class MeshVatBakerWindow : EditorWindow
    {
        private BakedAnimationData flipbook;
        private bool farMesh = true;

        [MenuItem("Tools/Bake SkinnedMesh VAT")]
        private static void Open() => GetWindow<MeshVatBakerWindow>("Horde VAT");

        private void OnGUI()
        {
            flipbook = (BakedAnimationData)EditorGUILayout.ObjectField("Move + Attack flipbook", flipbook, typeof(BakedAnimationData), false);
            farMesh = EditorGUILayout.Toggle("Use baked far LOD", farMesh);
            using (new EditorGUI.DisabledScope(!flipbook || EditorApplication.isPlayingOrWillChangePlaymode))
            {
                if (!GUILayout.Button("Bake VAT")) return;
                string path = EditorUtility.SaveFilePanelInProject("Save Horde VAT", "Horde VAT", "asset", "Select a new asset.");
                if (string.IsNullOrEmpty(path)) return;
                try { Selection.activeObject = Bake(flipbook, path, farMesh); }
                catch (Exception error) { Debug.LogException(error); }
            }
        }

        public static HordeVatData Bake(BakedAnimationData source, string path, bool farMesh)
        {
            if (AssetDatabase.LoadMainAssetAtPath(path)) throw new ArgumentException("Choose a new VAT asset path.");
            var move = source.FindClip("Move") ?? source.LegacyClip();
            if (move == null) throw new ArgumentException("Move frames are required.");
            var attack = source.FindClip("Attack");
            var walking = Frames(move, farMesh);
            var attacking = attack == null ? Array.Empty<Mesh>() : Frames(attack, farMesh);
            var mesh = walking[0];
            int width = mesh.vertexCount, rows = walking.Length + attacking.Length;
            if (width > SystemInfo.maxTextureSize || rows > SystemInfo.maxTextureSize)
                throw new ArgumentException("The VAT exceeds the texture size limit.");

            var pos = new Color[width * rows];
            var normals = new Color[pos.Length];
            int frame = 0;
            var indices = mesh.GetIndices(0);
            foreach (var set in new[] { walking, attacking })
                foreach (var sample in set)
                {
                    var vertex = sample.vertices;
                    var normal = sample.normals;
                    if (vertex.Length != width || normal.Length != width ||
                        !indices.AsSpan().SequenceEqual(sample.GetIndices(0)))
                        throw new ArgumentException("All VAT frames must share vertex and index ordering.");
                    for (int i = 0; i < width; i++)
                    {
                        pos[frame * width + i] = new Color(vertex[i].x, vertex[i].y, vertex[i].z, 1f);
                        normals[frame * width + i] = new Color(normal[i].x, normal[i].y, normal[i].z, 0f);
                    }
                    frame++;
                }

            var data = CreateInstance<HordeVatData>();
            data.mesh = mesh;
            data.shader = Shader.Find("Survivor/Horde/Indirect");
            data.moveFrames = walking.Length;
            data.attackFrames = attacking.Length;
            data.moveDuration = Duration(move);
            data.attackDuration = attack == null ? data.moveDuration : Duration(attack);
            data.albedo = move.materials is { Length: > 0 } && move.materials[0] ? move.materials[0].mainTexture as Texture2D : null;
            data.positions = Tex("Positions", width, rows, pos);
            data.normals = Tex("Normals", width, rows, normals);
            AssetDatabase.CreateAsset(data, path);
            AssetDatabase.AddObjectToAsset(data.positions, data);
            AssetDatabase.AddObjectToAsset(data.normals, data);
            AssetDatabase.SaveAssets();
            return data;
        }

        [MenuItem("Tools/Bake Horde Roster VAT")]
        public static void BakeRoster() => BakeRoster(null);

        private static void BakeRoster(MonsterRewardData selected)
        {
            if (EditorApplication.isPlayingOrWillChangePlaymode) throw new InvalidOperationException("Exit Play Mode before baking.");
            const string folder = "Assets/GameData/Monsters/Horde/Resources";
            var mushroom = AssetDatabase.LoadAssetAtPath<HordeSpeciesData>(folder + "/Native Horde Mushroom.asset");
            var settings = AssetDatabase.LoadAssetAtPath<MonsterSpawnSettings>("Assets/GameData/Spawning/MonsterSpawnSettings.asset");
            var prefabs = new Dictionary<MonsterRewardData, MushroomMonster>();
            foreach (MonsterSpawnWorld world in Enum.GetValues(typeof(MonsterSpawnWorld)))
                foreach (var entry in settings.EntriesFor(world)) Add(entry?.prefab);
            Add(settings.overtimeEnemy);
            foreach (string guid in AssetDatabase.FindAssets("t:Prefab", new[] { "Assets/Prefabs/Monsters", "Assets/GameData/Monsters" }))
            {
                var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(AssetDatabase.GUIDToAssetPath(guid));
                if (prefab && prefab.TryGetComponent<MushroomMonster>(out var monster)) Add(monster);
            }
            void Add(MushroomMonster actor)
            {
                if (actor && actor.SpeciesData) prefabs.TryAdd(actor.SpeciesData, actor);
            }

            var shader = Shader.Find("Survivor/Horde/Indirect");
            var baked = new List<string>();
            foreach (var (rewards, prefab) in prefabs)
            {
                if (selected && selected != rewards) continue;
                string path = rewards == mushroom.rewards ? AssetDatabase.GetAssetPath(mushroom) : folder + "/Native " + prefab.name + ".asset";

                var created = new List<UnityEngine.Object>();
                try
                {
                    var bakedSpecies = CrowdSpeciesBaker.BakeSpecies(rewards, prefab.gameObject, shader, created, combatClips: true,
                        useScaledSkin: prefab != settings.overtimeEnemy);
                    var visual = bakedSpecies.visuals;
                    var data = AssetDatabase.LoadAssetAtPath<HordeSpeciesData>(path);
                    if (!data)
                    {
                        data = CreateInstance<HordeSpeciesData>();
                        data.modelScale = Mathf.Abs(prefab.transform.localScale.x);
                        data.moveSpeed = rewards.combat.moveSpeed;
                        if (prefab.TryGetComponent<CharacterController>(out var motor))
                        {
                            data.radius = motor.radius * data.modelScale;
                            data.height = motor.height * data.modelScale;
                        }
                        AssetDatabase.CreateAsset(data, path);
                    }
                    data.name = "Native " + prefab.name;
                    data.prefabName = prefab.name;
                    data.rewards = rewards;
                    if (prefab.TryGetComponent<MonsterRangedAttack>(out var ranged))
                    {
                        var muzzle = new SerializedObject(ranged).FindProperty("muzzle").objectReferenceValue as Transform;
                        if (muzzle) data.projectileMuzzle = prefab.transform.InverseTransformPoint(muzzle.position);
                    }
                    data.flies = prefab == settings.overtimeEnemy;
                    var vat = data.vat;
                    if (!vat || AssetDatabase.GetAssetPath(vat) != path)
                    {
                        vat = CreateInstance<HordeVatData>();
                        vat.name = prefab.name + " VAT";
                        AssetDatabase.AddObjectToAsset(vat, data);
                    }
                    T Store<T>(T updated, T previous) where T : UnityEngine.Object
                    {
                        if (previous && AssetDatabase.GetAssetPath(previous) == path)
                        {
                            EditorUtility.CopySerialized(updated, previous);
                            EditorUtility.SetDirty(previous);
                            return previous;
                        }
                        AssetDatabase.AddObjectToAsset(updated, data);
                        return updated;
                    }
                    // CopySerialized can leave Unity's uploaded vertex streams on the previous layout.
                    var obsoleteMesh = vat.mesh;
                    vat.mesh = visual.meshes[0];
                    vat.mesh.name = prefab.name + " original topology";
                    AssetDatabase.AddObjectToAsset(vat.mesh, data);
                    vat.shader = shader;
                    vat.albedo = null;
                    vat.sourceMaterials = bakedSpecies.sourceMaterials;
                    vat.positions = Store(visual.positions, vat.positions);
                    vat.normals = Store(visual.normals, vat.normals);
                    vat.packedVertexWidth = vat.positions.width;
                    vat.rowsPerFrame = vat.positions.height / (visual.framesPerClip * 2);
                    vat.moveFrames = visual.framesPerClip;
                    vat.attackFrames = data.flies ? 0 : visual.framesPerClip;
                    vat.moveDuration = visual.clipLengths[0];
                    vat.attackDuration = visual.clipLengths[1];
                    data.vat = vat;
                    EditorUtility.SetDirty(vat);
                    EditorUtility.SetDirty(data);
                    if (obsoleteMesh && AssetDatabase.GetAssetPath(obsoleteMesh) == path)
                        DestroyImmediate(obsoleteMesh, allowDestroyingAssets: true);
                    baked.Add(prefab.name);
                }
                finally
                {
                    foreach (var asset in created)
                        if (asset && !EditorUtility.IsPersistent(asset)) DestroyImmediate(asset);
                }
            }
            AssetDatabase.SaveAssets();
            Debug.Log("Native Horde roster: " + string.Join(", ", baked));
        }

        private static float Duration(BakedClip clip) => clip.duration > 0f ? clip.duration : clip.frames.Length / Mathf.Max(1f, clip.fps);

        private static Mesh[] Frames(BakedClip clip, bool far) =>
            far && clip.farFrames?.Length == clip.frames.Length ? clip.farFrames : clip.frames;

        private static Texture2D Tex(string name, int width, int height, Color[] pixels)
        {
            var tex = new Texture2D(width, height, TextureFormat.RGBAHalf, false, true)
            { name = name, filterMode = FilterMode.Point, wrapMode = TextureWrapMode.Clamp };
            tex.SetPixels(pixels);
            tex.Apply(false, true);
            return tex;
        }
    }
}
