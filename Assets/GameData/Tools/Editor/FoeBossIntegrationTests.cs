#if UNITY_INCLUDE_TESTS
using System.Linq;
using System.Reflection;
using MiningSimulator.Ores;
using NUnit.Framework;
using UnityEditor.Animations;
using UnityEngine;

public sealed class FoeBossIntegrationTests
{
    const BindingFlags Hidden = BindingFlags.NonPublic | BindingFlags.Instance;
    FoeBossData data;
    GameObject fixture;
    CharacterHealth hero;
    FoeBossController foe;

    [SetUp] public void SetUp()
    {
        data = Resources.Load<FoeBossData>("FoeBoss/Foe Boss Settings");
        Assert.IsNotNull(data);
        fixture = new GameObject("Foe integration fixture (no save)");
        fixture.transform.position = new Vector3(940f, 12f, -940f);
    }

    [TearDown] public void TearDown()
    {
        if (fixture) Object.DestroyImmediate(fixture);
    }

    void LoadActors()
    {
        var target = new GameObject("Damage probe");
        target.transform.SetParent(fixture.transform, false);
        target.transform.localPosition = Vector3.forward * 2.3f;
        var body = target.AddComponent<CharacterController>();
        body.center = Vector3.up;
        hero = target.AddComponent<CharacterHealth>();
        typeof(CharacterHealth).GetMethod("OnEnable", Hidden).Invoke(hero, null);
        typeof(CharacterHealth).GetMethod("Awake", Hidden).Invoke(hero, null);
        hero.ConfigureDefenses(0, 0);
        hero.ConfigureSpawnHealth(2000);
        foe = Object.Instantiate(data.prefab, fixture.transform, false);
        foe.transform.localPosition = Vector3.zero;
        typeof(CharacterHealth).GetMethod("Awake", Hidden).Invoke(foe.GetComponent<CharacterHealth>(), null);
        typeof(FoeBossController).GetMethod("Awake", Hidden).Invoke(foe, null);
        typeof(FoeBossController).GetMethod("Initialize", Hidden).Invoke(foe, new object[] { null, hero, 6 });
        Physics.SyncTransforms();
        Assert.That(hero.Health, Is.EqualTo(2000f).Within(.001f));
    }

    [Test]
    public void LicensedMeshRigAndApprovedClipsAreInPrefab()
    {
        var mesh = data.prefab.GetComponentInChildren<SkinnedMeshRenderer>(true);
        Assert.That(mesh.sharedMesh.triangles.Length / 3, Is.EqualTo(1999));
        Assert.That(mesh.bones.Length, Is.EqualTo(24));
        Assert.That(mesh.sharedMesh.subMeshCount, Is.EqualTo(1));
        Assert.That(mesh.sharedMaterial.name, Is.EqualTo("Foe_Creature"));
        var animator = data.prefab.GetComponentInChildren<Animator>(true);
        Assert.IsFalse(animator.applyRootMotion);
        Assert.IsTrue(animator.avatar.isValid);
        var controller = (AnimatorController)animator.runtimeAnimatorController;
        var clips = controller.layers[0].stateMachine.states.ToDictionary(s => s.state.name, s => (AnimationClip)s.state.motion);
        Assert.That(clips["Run"].isLooping, Is.True);
        Assert.That(clips["Idle"].isLooping, Is.True);
        Assert.That(clips["Combo"].length, Is.EqualTo(154f / 60f).Within(.002f));
        Assert.That(clips["Combo"].name, Does.EndWith("Foe_Combo_Right_Left_15x"));
        Assert.That(clips["Cast"].length, Is.EqualTo(66f / 30f).Within(.002f));
        Assert.That(clips["Cast"].name, Does.EndWith("Foe_Summon_Planted"));
        Assert.That(clips["Die"].length, Is.EqualTo(45f / 30f).Within(.002f));
        Assert.That(clips["Die"].name, Does.EndWith("Foe_Die"));
        Assert.That(clips["Die"].isLooping, Is.False);
    }


    [Test]
    public void ClipPosesLeadWithTheRightHandThenSwitchToLeft()
    {
        var visual = Object.Instantiate(data.prefab, fixture.transform).GetComponentInChildren<Animator>(true);
        var c = (AnimatorController)visual.runtimeAnimatorController;
        var combo = (AnimationClip)c.layers[0].stateMachine.states.Single(s => s.state.name == "Combo").state.motion;
        var right = visual.GetComponentsInChildren<Transform>(true).Single(t => t.name == "finger.R");
        var left = visual.GetComponentsInChildren<Transform>(true).Single(t => t.name == "finger.L");
        var root = visual.GetComponentsInChildren<Transform>(true).Single(t => t.name == "Root");
        combo.SampleAnimation(visual.gameObject, data.rightHitSeconds);
        var fixedAt = root.position;
        Vector3 facing = visual.transform.parent.forward;
        Assert.That(Vector3.Dot(right.position - left.position, facing), Is.GreaterThan(.2f));
        combo.SampleAnimation(visual.gameObject, data.leftHitSeconds);
        Assert.That(Vector3.Dot(left.position - right.position, facing), Is.GreaterThan(.2f));
        Assert.That(Vector3.Distance(root.position, fixedAt), Is.LessThan(.005f));
    }

    [TestCase(30)]
    [TestCase(60)]
    [TestCase(120)]
    public void RightHitsFirstAndLeftHitsHalfASecondLaterWithoutRepeating(int frameRate)
    {
        LoadActors();
        var t = typeof(FoeBossController);
        var begin = t.GetMethod("Begin", Hidden);
        begin.Invoke(foe, new object[] { FoeBossController.Action.Combo, Animator.StringToHash("Base Layer.Combo") });
        var advance = t.GetMethod("AdvanceCombo", Hidden);
        var clock = t.GetField("clock", Hidden);
        var punches = new System.Collections.Generic.List<(float damage,float time)>();
        var speed = (float)t.GetProperty("CurrentPlaybackSpeed", Hidden).GetValue(foe);
        Assert.That(speed, Is.EqualTo(1.5f));
        Assert.That(data.rightHitSeconds, Is.LessThan(data.leftHitSeconds));
        Assert.That((data.leftHitSeconds - data.rightHitSeconds) / speed, Is.EqualTo(.5f).Within(1e-6f));
        System.Action<CharacterHealth,float,GameObject,bool,CombatDamageType> listener = (h, amount, source, basicAttack, type) =>
        {
            if (h==hero && source==foe.gameObject && type==CombatDamageType.Physical)
                punches.Add((amount, (float)clock.GetValue(foe)));
        };
        CharacterHealth.AnyDamaged += listener;
        try
        {
            for (int frame = 0; frame < 2*frameRate && foe.CurrentAction == FoeBossController.Action.Combo; ++frame)
            {
                clock.SetValue(foe,(float)frame/frameRate);
                advance.Invoke(foe,null);
            }
        }
        finally { CharacterHealth.AnyDamaged -= listener; }
        Assert.That(punches.Count, Is.EqualTo(2));
        Assert.That(punches[0].damage, Is.EqualTo(16f));
        Assert.That(punches[1].damage, Is.EqualTo(100f));
        Assert.That(punches[1].time - punches[0].time, Is.EqualTo(.5f).Within(1e-6f));
        Assert.That(foe.CurrentAction, Is.EqualTo(FoeBossController.Action.Pursue));
        Assert.That(t.GetProperty("CurrentPlaybackSpeed", Hidden).GetValue(foe), Is.EqualTo(1f));
    }

    [Test]
    public void OlderMidComboCheckpointFinishesWithoutReassigningItsAlreadyPlayedHits()
    {
        LoadActors();
        var t = typeof(FoeBossController);
        t.GetField("action", Hidden).SetValue(foe,FoeBossController.Action.Combo);
        t.GetField("clock", Hidden).SetValue(foe,2f);
        t.GetField("firstHit", Hidden).SetValue(foe,true);
        t.GetMethod("RestoreBossVisual", Hidden).Invoke(foe,null);
        Assert.That(foe.CurrentAction, Is.EqualTo(FoeBossController.Action.Pursue));
        Assert.That(t.GetField("firstHit", Hidden).GetValue(foe), Is.EqualTo(false));
        Assert.That(t.GetField("nextCombo", Hidden).GetValue(foe), Is.EqualTo(data.comboRecovery));
        Assert.That(hero.Health, Is.EqualTo(2000f));
    }

    [TestCase(0f, 0, 1000f, 10f)]
    [TestCase(59.99f, 0, 1000f, 10f)]
    [TestCase(60f, 1, 1200f, 11f)]
    [TestCase(359.99f, 5, 2000f, 15f)]
    [TestCase(360f, 6, 2200f, 16f)]
    public void StatsSnapshotAtCompletedMinute(float time, int min, float hp, float right)
    {
        Assert.AreEqual(min, typeof(FoeBossData).GetMethod("CompletedMinutes", BindingFlags.Static | BindingFlags.NonPublic).Invoke(null,new object[] { time }));
        Assert.AreEqual(hp, typeof(FoeBossData).GetMethod("HealthFor", Hidden).Invoke(data,new object[] { min }));
        Assert.AreEqual(right, typeof(FoeBossData).GetMethod("RightFor", Hidden).Invoke(data,new object[] { min }));
        Assert.AreEqual(2f, data.moveSpeed);
    }


    [TestCase(0f, 0f, 2.64f, true)]
    [TestCase(0f, 0f, 2.65f, false)]
    [TestCase(2.63f, 0f, .06f, true)]
    [TestCase(-2.63f, 0f, .06f, true)]
    [TestCase(2f, 0f, -.06f, false)]
    [TestCase(-2f, 0f, -.06f, false)]
    [TestCase(0f, 1.09f, 1f, true)]
    [TestCase(0f, 1.11f, 1f, false)]
    [TestCase(0f, -1.11f, 1f, false)]
    public void WarningFootprintMatchesTheHitSectorAtFrontSidesAndElevation(float x, float y, float z, bool expected)
    {
        var s = typeof(FoeBossController).Assembly.GetType("MiningSimulator.Ores.FoeMeleeSector");
        var method = s.GetMethod("Contains", BindingFlags.Static | BindingFlags.NonPublic);
        bool Hit(Vector3 f, Vector3 p) => (bool)method.Invoke(null, new object[] {
            Vector3.zero, f, p, data.meleeRange, data.meleeTargetElevation });
        var p = new Vector3(x,y,z);
        Assert.AreEqual(expected, Hit(Vector3.forward,p));
        var turned = Quaternion.Euler(0,90f,0);
        Assert.AreEqual(expected, Hit(turned * Vector3.forward,turned * p));
    }

    [Test]
    public void RealDamageUsesTheSameSemicircleAndTerrainCover()
    {
        LoadActors();
        Assert.That(data.meleeRange, Is.EqualTo(2.64f).Within(.0001f));
        Assert.That(data.poisonMinimumRange, Is.EqualTo(2.75f));
        var t = typeof(FoeBossController);
        t.GetField("lockedForward", Hidden).SetValue(foe, Vector3.forward);
        var punch = t.GetMethod("TryPunch", Hidden);
        void Try(Vector3 at)
        {
            hero.transform.localPosition = at;
            Physics.SyncTransforms();
            punch.Invoke(foe, new object[] { 100f });
        }
        Try(new Vector3(2.50f, 0, .22f)); // ≈85 degrees; outside old ±70 tuning.
        Assert.AreEqual(1900f, hero.Health);
        Try(new Vector3(2.55f, 0, -.10f));
        Try(new Vector3(0, 0, 2.68f));
        Try(new Vector3(0, 1.20f, 2.25f));
        Assert.AreEqual(1900f, hero.Health);
        var wall = GameObject.CreatePrimitive(PrimitiveType.Cube);
        wall.layer = LayerMask.NameToLayer("MapObstacle");
        wall.transform.SetParent(fixture.transform, false);
        wall.transform.localScale = new Vector3(2.2f,2.8f,.22f);
        wall.transform.localPosition = new Vector3(0,1.4f,1.2f);
        Try(new Vector3(0,0,2.4f));
        Assert.AreEqual(1900f, hero.Health, "A world obstacle blocks even in the visible attack sector.");
        Object.DestroyImmediate(wall);
        Try(new Vector3(0,0,2.4f));
        Assert.AreEqual(1800f, hero.Health);
    }

    [Test]
    public void ContactRigReachMatchesTheGameplayRadius()
    {
        var inst = Object.Instantiate(data.prefab, fixture.transform);
        var visual = inst.GetComponentInChildren<Animator>(true);
        var c = (AnimatorController)visual.runtimeAnimatorController;
        var combo = (AnimationClip)c.layers[0].stateMachine.states.Single(s => s.state.name == "Combo").state.motion;
        var right = visual.GetComponentsInChildren<Transform>(true).Single(t => t.name == "finger.R");
        var left = visual.GetComponentsInChildren<Transform>(true).Single(t => t.name == "finger.L");
        foreach (var impact in new[]{(hand:right, time:data.rightHitSeconds),(hand:left, time:data.leftHitSeconds)})
        {
            combo.SampleAnimation(visual.gameObject, impact.time);
            var length = Vector3.ProjectOnPlane(impact.hand.position-inst.transform.position, Vector3.up).magnitude;
            Assert.That(length, Is.EqualTo(data.meleeRange).Within(.015f));
        }
    }

    [Test]
    public void TelegraphAndDamageMarkerReuseOnlyTwoUnshadowedFourVertexMeshes()
    {
        var t=typeof(FoeBossController).Assembly.GetType("MiningSimulator.Ores.FoePunchCue");
        var effect=t.GetMethod("Create", BindingFlags.Static | BindingFlags.NonPublic).Invoke(null,new object[] {fixture.transform});
        Assert.IsNotNull(effect, "Resources shader must compile in the actual project's URP renderer.");
        try
        {
            var renderers=fixture.GetComponentsInChildren<MeshRenderer>(true);
            Assert.AreEqual(2,renderers.Length);
            Assert.IsTrue(renderers.All(r=>!r.enabled && !r.receiveShadows &&
                r.shadowCastingMode==UnityEngine.Rendering.ShadowCastingMode.Off &&
                r.GetComponent<MeshFilter>().sharedMesh.vertexCount==4));
            t.GetMethod("SetSector", Hidden).Invoke(effect,new object[] {Vector3.forward, Vector3.up, data.meleeRange});
            t.GetMethod("ShowSector", Hidden).Invoke(effect,new object[] {fixture.transform.position,Vector3.forward,.45f,0f});
            var visible = renderers.Single(r=>r.enabled);
            Assert.That(visible.transform.localScale.z, Is.EqualTo(data.meleeRange));
            t.GetMethod("HideSector", Hidden).Invoke(effect,null);
            Assert.IsTrue(renderers.All(r=>!r.enabled));
        }
        finally { ((System.IDisposable)effect).Dispose(); }
    }

    [TestCase(.50f, 0f, false)]
    [TestCase(.49f, .249f, true)]
    [TestCase(.49f, .250f, false)]
    [TestCase(.10f, .9f, false)]
    public void EliteThresholdIsStrictlyBelowHalfAndTwentyFivePercentPerCast(float hp, float roll, bool expected)
    {
        Assert.AreEqual(expected,typeof(FoeBossData).GetMethod("RollsElite", Hidden).Invoke(data,new object[] { hp,roll }));
        Assert.AreEqual(.5f, data.summonDelayAfterRaise);
        Assert.That((float)typeof(FoeBossData).GetProperty("SummonAt", Hidden).GetValue(data), Is.EqualTo(38f/30f).Within(.0001f));
    }

    [Test]
    public void PunchesUseLockedFrontAndDoPhysicalDamage()
    {
        LoadActors();
        var punch = typeof(FoeBossController).GetMethod("TryPunch", Hidden);
        typeof(FoeBossController).GetField("lockedForward", Hidden).SetValue(foe, Vector3.forward);
        Assert.AreEqual(2200f, foe.Health.MaxHealth);
        Assert.IsTrue(foe.Health.IsMonster);
        int count = 0;
        CombatDamageType kind = default;
        System.Action<CharacterHealth,float,GameObject,bool,CombatDamageType> listener = (h, amt, src, crit, type) =>
        { if (h == hero) { ++count; kind = type; } };
        CharacterHealth.AnyDamaged += listener;
        try
        {
            punch.Invoke(foe, new object[] { hero.MaxHealth * data.leftMaxHealthFraction });
            Assert.That(hero.Health, Is.EqualTo(1900f).Within(.001f));
            Assert.AreEqual(CombatDamageType.Physical, kind);
            punch.Invoke(foe, new object[] { data.rightDamage + data.rightDamagePerMinute * foe.MinutesAtSummon });
            Assert.That(hero.Health, Is.EqualTo(1884f).Within(.001f));
            hero.transform.localPosition = Vector3.back * 2.3f;
            punch.Invoke(foe, new object[] { 100f });
            hero.transform.localPosition = Vector3.forward * 3f;
            punch.Invoke(foe, new object[] { 100f });
            Assert.AreEqual(2, count);
        }
        finally { CharacterHealth.AnyDamaged -= listener; }
    }

    [Test]
    public void ForwardOrbDefersExactlyThreeMagicTicksAndStops()
    {
        LoadActors();
        var t = typeof(FoeBossController);
        t.GetField("lockedForward", Hidden).SetValue(foe, Vector3.forward);
        t.GetMethod("LaunchOrb", Hidden).Invoke(foe, null);
        t.GetMethod("TickOrb", Hidden).Invoke(foe, new object[] { .4f });
        var poison = hero.GetComponent("FoePoisonStatus");
        Assert.That(poison, Is.Not.Null, "Forward ball should apply the actual status after physical sweep.");
        poison.GetType().GetMethod("Awake", Hidden).Invoke(poison, null);
        var step = poison.GetType().GetMethod("Advance", Hidden);
        int count = 0;
        System.Action<CharacterHealth,float,GameObject,bool,CombatDamageType> listener = (h, amt, src, crit, type) =>
        { if (h == hero && src == foe.gameObject && type == CombatDamageType.Magic) ++count; };
        CharacterHealth.AnyDamaged += listener;
        try
        {
            step.Invoke(poison, new object[] { .499f });
            Assert.AreEqual(2000f, hero.Health);
            step.Invoke(poison, new object[] { .001f });
            Assert.AreEqual(1995f, hero.Health);
            step.Invoke(poison, new object[] { .5f });
            Assert.AreEqual(1990f, hero.Health);
            step.Invoke(poison, new object[] { .5f });
            Assert.AreEqual(1985f, hero.Health);
            step.Invoke(poison, new object[] { 1f });
            Assert.AreEqual(1985f, hero.Health);
            Assert.AreEqual(3, count);
        }
        finally { CharacterHealth.AnyDamaged -= listener; }
    }

    [Test]
    public void ForwardOrbIsBlockedByTerrain()
    {
        LoadActors();
        var blocker = GameObject.CreatePrimitive(PrimitiveType.Cube);
        blocker.transform.SetParent(fixture.transform, false);
        blocker.transform.localPosition = Vector3.forward * 1.15f + Vector3.up;
        Physics.SyncTransforms();
        var t = typeof(FoeBossController);
        t.GetField("lockedForward", Hidden).SetValue(foe, Vector3.forward);
        t.GetMethod("LaunchOrb", Hidden).Invoke(foe, null);
        t.GetMethod("TickOrb", Hidden).Invoke(foe, new object[] { .4f });
        Assert.IsNull(hero.GetComponent("FoePoisonStatus"));
        Assert.That(t.GetField("orbRemaining", Hidden).GetValue(foe), Is.EqualTo(0f));
    }
}
#endif
