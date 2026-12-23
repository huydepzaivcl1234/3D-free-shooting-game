using System;
using System.IO;
using System.Linq;
using MiningSimulator.Ores;
using UnityEditor;
using UnityEditor.Animations;
using UnityEditor.Build.Reporting;
using UnityEngine;
using Object = UnityEngine.Object;

internal static class FoeBossAuthoring
{
    private const string Folder = "Assets/GameData/Monsters/FoeBoss";
    private const string Resources = Folder + "/Resources/FoeBoss";
    private const string ModelPath = Folder + "/Model/Foe-2K-Final-Die-Only.fbx";
    private const string RightLeftPath = Folder + "/Model/Foe-Combo-Right-Left.fbx";
    private const string Vendor = "Assets/My_Assets/Nomadic_UV/Foe_Creature";
    private const string Settings = Resources + "/Foe Boss Settings.asset";

    [MenuItem("Survivor/Author Foe Boss Assets")]
    internal static void Create()
    {
        Directory.CreateDirectory(Resources);
        AssetDatabase.Refresh(ImportAssetOptions.ForceSynchronousImport);
        if (AssetImporter.GetAtPath(ModelPath) is not ModelImporter importer)
            throw new InvalidOperationException("Foe Boss source FBX is missing.");
        var modelMat = AssetDatabase.LoadAssetAtPath<Material>(Vendor + "/URP/MT/Foe_Creature.mat");
        if (!modelMat) throw new InvalidOperationException("Nomadic UV's original URP material is missing.");
        var clips = importer.defaultClipAnimations;
        if (clips.Length != 6) throw new InvalidOperationException($"Expected the six approved takes, found {clips.Length}.");
        foreach (var clip in clips)
        {
            clip.loopTime = clip.name.IndexOf("|Idle.", StringComparison.OrdinalIgnoreCase) >= 0 ||
                clip.name.IndexOf("|Run.", StringComparison.OrdinalIgnoreCase) >= 0;
            clip.loopPose = clip.loopTime;
            clip.lockRootHeightY = clip.lockRootPositionXZ = clip.lockRootRotation = true;
        }
        importer.clipAnimations = clips;
        importer.animationType = ModelImporterAnimationType.Generic;
        importer.avatarSetup = ModelImporterAvatarSetup.CreateFromThisModel;
        importer.materialImportMode = ModelImporterMaterialImportMode.None;
        importer.optimizeGameObjects = false;
        importer.generateMeshLods = false;
        importer.importBlendShapes = false;
        importer.animationCompression = ModelImporterAnimationCompression.Off;
        importer.importCameras = false;
        importer.importLights = false;
        importer.SaveAndReimport();
        var model = AssetDatabase.LoadAssetAtPath<GameObject>(ModelPath);
        var imported = AssetDatabase.LoadAllAssetsAtPath(ModelPath);
        var animations = imported.OfType<AnimationClip>().Where(c => !c.name.StartsWith("__preview__")).ToArray();
        Debug.Log("[FoeAssets] takes " + string.Join(", ", animations.Select(a => $"{a.name} ({a.length:F3}s)")));
        AnimationClip Find(string take) => animations.Single(c => c.name.IndexOf(take, StringComparison.OrdinalIgnoreCase) >= 0);
        var controllerPath = Folder + "/Foe Boss Animator.controller";
        var controller = AssetDatabase.LoadAssetAtPath<AnimatorController>(controllerPath);
        if (!controller) controller = AnimatorController.CreateAnimatorControllerAtPath(controllerPath);
        var stateMachine = controller.layers[0].stateMachine;
        var desired = new (string name, AnimationClip clip)[]
        {
            ("Idle", Find("|Idle.")), ("Run", Find("|Run.")), ("Combo", ImportRightLeft()),
            ("Cast", Find("Foe_Summon_Planted")), ("Die", Find("Foe_Die"))
        };
        foreach (var (name, clip) in desired)
        {
            var state = stateMachine.states.FirstOrDefault(s => s.state.name == name).state ?? stateMachine.AddState(name);
            state.motion = clip;
            if (name == "Idle") stateMachine.defaultState = state;
            EditorUtility.SetDirty(state);
        }
        EditorUtility.SetDirty(controller);
        EditorUtility.SetDirty(stateMachine);
        var data = AssetDatabase.LoadAssetAtPath<FoeBossData>(Settings);
        if (!data)
        {
            data = ScriptableObject.CreateInstance<FoeBossData>();
            AssetDatabase.CreateAsset(data, Settings);
        }
        data.comboSeconds = desired[2].clip.length;
        data.castSeconds = desired[3].clip.length;
        data.deathSeconds = desired[4].clip.length;
        if (!data.rewards)
        {
            // Match the first established shrine boss's reward tier rather than inventing a new run-economy curve.
            // A separate GameData reference allows this to be tuned later without changing the God Boss.
            data.rewards = AssetDatabase.LoadAssetAtPath<MonsterRewardData>(
                "Assets/GameData/Monsters/GodBoss/GodBossLootAndRewards.asset");
        }
        data.toxicOrb = EnsureOrb();
        var root = new GameObject("Foe Creature", typeof(CharacterController), typeof(CharacterHealth), typeof(FoeBossController));
        try
        {
            int enemyLayer = LayerMask.NameToLayer("Enemy");
            if (enemyLayer < 0) throw new InvalidOperationException("The Enemy layer is missing.");
            foreach (var t in root.GetComponentsInChildren<Transform>(true)) t.gameObject.layer = enemyLayer;
            var capsule = root.GetComponent<CharacterController>();
            capsule.height = 2.55f;
            capsule.radius = .66f;
            capsule.center = Vector3.up * (capsule.height * .5f);
            capsule.skinWidth = .055f;
            capsule.slopeLimit = 50f;
            capsule.stepOffset = .34f;

            var visual = (GameObject)PrefabUtility.InstantiatePrefab(model, root.transform);
            visual.name = "Foe Visual";
            visual.transform.localPosition = Vector3.up * .024f;
            visual.transform.localScale = Vector3.one * 1.42f;
            var joints = visual.GetComponentsInChildren<Transform>(true);
            var eye = joints.Single(t => t.name == "Eye");
            var top = joints.Single(t => t.name == "spine.003");
            var facing = Vector3.ProjectOnPlane(eye.position - top.position, Vector3.up);
            if (facing.sqrMagnitude < .001f) throw new InvalidOperationException("Could not orient Foe eye toward its forward vector.");
            visual.transform.rotation = Quaternion.FromToRotation(facing.normalized, Vector3.forward) * visual.transform.rotation;
            foreach (var t in joints) t.gameObject.layer = enemyLayer;
            var skin = visual.GetComponentsInChildren<SkinnedMeshRenderer>(true).Single();
            skin.sharedMaterial = modelMat;
            skin.updateWhenOffscreen = false;
            skin.localBounds = new Bounds(skin.localBounds.center, Vector3.Max(skin.localBounds.size, new Vector3(4.2f, 3.4f, 4.6f)));
            var mesh = skin.sharedMesh;
            ulong tris = 0;
            for (int i = 0; i < mesh.subMeshCount; i++) tris += mesh.GetIndexCount(i) / 3;
            if (tris != 1999 || skin.bones.Length != 24 || mesh.subMeshCount != 1)
                throw new InvalidOperationException($"Unexpected Unity import: {tris} tris, {skin.bones.Length} bones, {mesh.subMeshCount} submeshes.");

            var animator = visual.GetComponent<Animator>() ?? visual.AddComponent<Animator>();
            animator.avatar = imported.OfType<Avatar>().SingleOrDefault();
            animator.runtimeAnimatorController = controller;
            animator.applyRootMotion = false;
            animator.cullingMode = AnimatorCullingMode.CullUpdateTransforms;
            var foe = root.GetComponent<FoeBossController>();
            SetReference(foe, "data", data);
            SetReference(foe, "animator", animator);
            var health = new SerializedObject(root.GetComponent<CharacterHealth>());
            health.FindProperty("maxHealth").floatValue = data.startingHealth;
            health.FindProperty("regenAmount").floatValue = 0f;
            health.FindProperty("displayName").stringValue = "Foe Creature";
            health.ApplyModifiedPropertiesWithoutUndo();

            var prefab = PrefabUtility.SaveAsPrefabAsset(root, Resources + "/Foe Creature.prefab");
            data.prefab = prefab.GetComponent<FoeBossController>();
            EditorUtility.SetDirty(data);
            AssetDatabase.SaveAssets();
            Debug.Log($"[FoeAssets] verified Unity {tris} tris, {skin.bones.Length} bones, {mesh.subMeshCount} submesh; facing {facing.normalized}; clips {data.comboSeconds:F3}/{data.castSeconds:F3}/{data.deathSeconds:F3} sec.");
        }
        finally { Object.DestroyImmediate(root); }
    }


    private static AnimationClip ImportRightLeft()
    {
        if (AssetImporter.GetAtPath(RightLeftPath) is not ModelImporter importer)
            throw new InvalidOperationException("Foe right-left animation FBX not found.");
        var definitions = importer.defaultClipAnimations;
        if (definitions.Length != 1) throw new InvalidOperationException($"Expected one right-left take; got {definitions.Length}.");
        var clip = definitions[0];
        clip.name = "Foe_Combo_Right_Left_15x";
        clip.loopTime = clip.loopPose = false;
        clip.lockRootRotation = clip.lockRootHeightY = clip.lockRootPositionXZ = true;
        importer.clipAnimations = definitions;
        importer.animationType = ModelImporterAnimationType.Generic;
        importer.avatarSetup = ModelImporterAvatarSetup.NoAvatar;
        importer.preserveHierarchy = true;
        importer.animationCompression = ModelImporterAnimationCompression.Off;
        importer.importCameras = importer.importLights = false;
        importer.optimizeGameObjects = false;
        importer.SaveAndReimport();
        var take = AssetDatabase.LoadAllAssetsAtPath(RightLeftPath).OfType<AnimationClip>()
            .Single(c => !c.name.StartsWith("__preview__"));
        if (Mathf.Abs(take.length - 154f / 60f) > .002f)
            throw new InvalidOperationException($"Right-left duration mismatch: {take.length}.");
        return take;
    }

    [MenuItem("Survivor/Author Foe Right-Left Combo")]
    internal static void UpdateRightLeft()
    {
        var newTake = ImportRightLeft();
        var data = AssetDatabase.LoadAssetAtPath<FoeBossData>(Settings);
        var controller = AssetDatabase.LoadAssetAtPath<AnimatorController>(Folder + "/Foe Boss Animator.controller");
        if (!data || !controller) throw new InvalidOperationException("Author the Foe base asset first.");
        var state = controller.layers[0].stateMachine.states.Single(s => s.state.name == "Combo").state;
        var newBones = AnimationUtility.GetCurveBindings(newTake).Select(x => x.path).ToHashSet();
        var prefabBones = data.prefab.GetComponentInChildren<Animator>(true);
        // Mesh-only transform bindings can be absent from the animation-only FBX. All actual bones must bind.
        var skin = data.prefab.GetComponentInChildren<SkinnedMeshRenderer>(true);
        foreach (var bone in skin.bones)
        {
            var path = AnimationUtility.CalculateTransformPath(bone, prefabBones.transform);
            if (!newBones.Contains(path)) throw new InvalidOperationException("Missing animation binding: " + path);
        }
        state.motion = newTake;
        data.comboAttackSpeed = 1.5f;
        data.rightHitSeconds = 56f / 60f;
        data.leftHitSeconds = 101f / 60f;
        data.comboSeconds = newTake.length;
        EditorUtility.SetDirty(state);
        EditorUtility.SetDirty(controller);
        EditorUtility.SetDirty(data);
        AssetDatabase.SaveAssets();
        Debug.Log($"[FoeRL] 24 bound rig bones; clip {newTake.name}, {newTake.length:F4}s @ {newTake.frameRate}fps. " +
            $"Runtime hit times {data.rightHitSeconds / data.comboAttackSpeed:F5}/{data.leftHitSeconds / data.comboAttackSpeed:F5}s.");
    }

    private static void SetReference(Object target, string property, Object value)
    {
        var serialized = new SerializedObject(target);
        serialized.FindProperty(property).objectReferenceValue = value;
        serialized.ApplyModifiedPropertiesWithoutUndo();
    }

    private static GameObject EnsureOrb()
    {
        var path = Folder + "/Foe Toxic Orb.prefab";
        var existing = AssetDatabase.LoadAssetAtPath<GameObject>(path);
        if (existing) return existing;
        var shader = Shader.Find("Universal Render Pipeline/Unlit");
        if (!shader) throw new InvalidOperationException("URP Unlit not found.");
        var mat = new Material(shader);
        mat.SetColor("_BaseColor", new Color(.45f, 1.2f, .095f, 1f));
        AssetDatabase.CreateAsset(mat, Folder + "/Foe Toxic Orb.mat");
        var sphere = GameObject.CreatePrimitive(PrimitiveType.Sphere);
        try
        {
            sphere.name = "Foe Toxic Orb";
            sphere.transform.localScale = Vector3.one * .60f;
            Object.DestroyImmediate(sphere.GetComponent<Collider>());
            var renderer = sphere.GetComponent<MeshRenderer>();
            renderer.sharedMaterial = mat;
            renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            renderer.receiveShadows = false;
            return PrefabUtility.SaveAsPrefabAsset(sphere, path);
        }
        finally { Object.DestroyImmediate(sphere); }
    }
}

