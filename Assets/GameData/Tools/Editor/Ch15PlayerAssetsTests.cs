#if UNITY_INCLUDE_TESTS
using System.Linq;
using GameData.Player.Script;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;

public sealed class Ch15PlayerAssetsTests
{
    private static SkinnedMeshRenderer Scout => AssetDatabase.LoadAssetAtPath<GameObject>(
        "Assets/GameData/Player/Resources/ScoutAppearance.prefab").GetComponentInChildren<SkinnedMeshRenderer>(true);

    [Test]
    public void ScoutMeshFitsRigAndTriangleBudget()
    {
        var mesh = Scout.sharedMesh;
        Assert.That(mesh.vertexCount, Is.GreaterThan(100));
        Assert.That(mesh.triangles.Length / 3, Is.InRange(2000, 2600));
        Assert.That(mesh.subMeshCount, Is.EqualTo(1));
        Assert.That(mesh.bounds.size.magnitude, Is.LessThan(5f));
        Assert.That(mesh.vertices.All(v => float.IsFinite(v.x) && float.IsFinite(v.y) && float.IsFinite(v.z)), Is.True);
    }

    [Test]
    public void ScoutBindingsMatchSkeleton()
    {
        var renderer = Scout;
        Assert.That(renderer.sharedMesh.bindposes.Length, Is.EqualTo(34));
        Assert.That(renderer.bones.Length, Is.EqualTo(renderer.sharedMesh.bindposes.Length));
        Assert.That(renderer.bones.All(b => b != null), Is.True);
        foreach (var side in new[] { "Left", "Right" })
            Assert.That(renderer.bones.Any(b => b.name == "mixamorig:" + side + "Foot"), Is.True);
    }

    [Test]
    public void ScoutSkinWeightsAreNormalized()
    {
        var mesh = Scout.sharedMesh;
        int count = mesh.bindposes.Length;
        Assert.That(mesh.boneWeights.Length, Is.EqualTo(mesh.vertexCount));
        Assert.That(mesh.boneWeights.All(w => Mathf.Abs(w.weight0 + w.weight1 + w.weight2 + w.weight3 - 1f) < .02f &&
            (uint)w.boneIndex0 < count && (uint)w.boneIndex1 < count && (uint)w.boneIndex2 < count && (uint)w.boneIndex3 < count), Is.True);
    }

    [Test]
    public void ScoutUsesTunicShader()
    {
        Assert.That(Scout.sharedMaterial.shader.name, Is.EqualTo("Just Survival/Scout"));
        Assert.That(Scout.sharedMaterial.GetFloat("_ScoutTunic"), Is.EqualTo(1f));
    }

    [Test]
    public void ScoutUsesAuthoredAtlas()
    {
        var atlas = AssetDatabase.LoadAssetAtPath<Texture2D>("Assets/GameData/Player/Models/HoodedScout/Motion/Scout2500.png");
        Assert.That(atlas, Is.Not.Null);
        Assert.That(Scout.sharedMaterial.GetTexture("_BaseMap"), Is.SameAs(atlas));
    }

    [TestCase(0)]
    [TestCase(1)]
    [TestCase(2)]
    [TestCase(3)]
    [TestCase(4)]
    public void GrassFootstepsContainAudio(int index)
    {
        var clip = AssetDatabase.LoadAssetAtPath<AudioClip>("Assets/GameData/Audio/SFX/Player/Grass/footstep_grass_00" + index + ".ogg");
        Assert.That(clip, Is.Not.Null);
        Assert.That(clip.channels, Is.EqualTo(1));
        Assert.That(clip.length, Is.InRange(.02f, 2f));
        clip.LoadAudioData();
        var samples = new float[clip.samples];
        Assert.That(clip.GetData(samples, 0), Is.True);
        Assert.That(samples.Any(v => Mathf.Abs(v) > .001f), Is.True);
    }

    [Test]
    public void GameplayUsesFiveDistinctBootsAndSeparateLanding()
    {
        var data = AssetDatabase.LoadAssetAtPath<MiningSimulator.Ores.SurfaceAudioData>(
            "Assets/GameData/Audio/SurfaceAudio.asset");
        var grass = data.surfaces.Single(s => s.surface == MiningSimulator.Ores.GroundSurface.Grass);
        Assert.AreEqual(5, grass.footsteps.Length);
        Assert.AreEqual(5, grass.footsteps.Distinct().Count());
        CollectionAssert.AreEqual(grass.footsteps, data.fallbackSteps);
        Assert.AreEqual(grass.landing, data.fallbackLanding);
        CollectionAssert.DoesNotContain(grass.footsteps, grass.landing);
        Assert.AreNotEqual(grass.landing, grass.jump);
        foreach (var clip in grass.footsteps.Append(grass.landing))
        {
            Assert.IsNotNull(clip);
            Assert.AreEqual(1, clip.channels);
            Assert.IsTrue(clip.preloadAudioData);
            Assert.That(clip.length, Is.InRange(.08f, .5f));
            var samples = new float[clip.samples];
            Assert.IsTrue(clip.GetData(samples, 0));
            Assert.IsTrue(samples.Take(clip.frequency / 40).Any(x => Mathf.Abs(x) > .01f),
                clip.name + " has a delayed attack");
        }
    }

    [Test]
    public void BothWeaponsKeepReloadTimingAndSubtleCameraKick()
    {
        foreach (string path in new[] { "Assets/GameData/Player/Weapons/PistolWeaponData.asset", "Assets/GameData/Player/Weapons/Rifle/RifleWeaponData.asset" })
        {
            var data = AssetDatabase.LoadAssetAtPath<PistolWeaponData>(path);
            Assert.That(data, Is.Not.Null);
            Assert.That(data.cameraRecoilDegrees, Is.InRange(.05f, .5f));
            Assert.That(data.handKickback, Is.GreaterThan(0));
            Assert.That(data.reloadSeconds, Is.GreaterThan(0));
        }
    }

    [Test]
    public void PistolKeepsAuthoredReloadClip()
    {
        var data = AssetDatabase.LoadAssetAtPath<PistolWeaponData>("Assets/GameData/Player/Weapons/PistolWeaponData.asset");
        Assert.That(data.reloadProfile, Is.Not.Null);
        Assert.That(data.reloadProfile.authoredClip, Is.Not.Null);
    }
}
#endif
