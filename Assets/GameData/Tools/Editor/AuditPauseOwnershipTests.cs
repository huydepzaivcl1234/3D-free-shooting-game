#if UNITY_INCLUDE_TESTS
using System.Reflection;
using MiningSimulator.Ores;
using NUnit.Framework;
using UnityEngine;

public sealed class AuditPauseOwnershipTests
{
    private const BindingFlags InstanceMembers = BindingFlags.Instance | BindingFlags.NonPublic;
    private const float GameplayClock = .73f;
    private GameObject owner;
    private UiPanelCoordinator coordinator;
    private float previousClock;
    private bool previousRestoreState;

    [SetUp]
    public void SetUp()
    {
        previousClock = Time.timeScale;
        previousRestoreState = RunCheckpoint.IsRestoring;
        RunCheckpoint.IsRestoring = false;
        Time.timeScale = GameplayClock;
        owner = new GameObject("Isolated audit clock test") { hideFlags = HideFlags.HideAndDontSave };
        coordinator = owner.AddComponent<UiPanelCoordinator>();
    }

    [TearDown]
    public void TearDown()
    {
        if (owner) Object.DestroyImmediate(owner);
        RunCheckpoint.IsRestoring = previousRestoreState;
        Time.timeScale = previousClock;
    }

    private void Rune(bool open) => typeof(UiPanelCoordinator)
        .GetMethod("SetRuneSessionPause", InstanceMembers).Invoke(coordinator, new object[] { open });

    private void Menu(bool open) => typeof(UiPanelCoordinator)
        .GetProperty("mainMenuOpen", InstanceMembers).SetValue(coordinator, open);

    [Test]
    public void MenuRetainsPauseWhenRuneSessionEnds()
    {
        Rune(true);
        Assert.That(Time.timeScale, Is.Zero);
        Assert.That(coordinator.BlocksGameplay, Is.False, "Rune movement uses an unscaled clock.");
        Menu(true);
        Rune(false);
        Assert.That(Time.timeScale, Is.Zero, "Rune exit must not unpause a live menu.");
        Menu(false);
        Assert.That(Time.timeScale, Is.EqualTo(GameplayClock));
    }

    [Test]
    public void RuneRetainsPauseWhenMenuCloses()
    {
        Rune(true);
        Menu(true);
        Menu(false);
        Assert.That(coordinator.BlocksGameplay, Is.False);
        Assert.That(Time.timeScale, Is.Zero);
        Rune(false);
        Assert.That(Time.timeScale, Is.EqualTo(GameplayClock));
    }

    [Test]
    public void CheckpointRestoreHoldsClockAfterOverlayCloses()
    {
        Menu(true);
        RunCheckpoint.IsRestoring = true;
        Menu(false);
        Assert.That(coordinator.BlocksGameplay, Is.True);
        Assert.That(Time.timeScale, Is.Zero);
        RunCheckpoint.IsRestoring = false;
        typeof(UiPanelCoordinator).GetMethod("SyncCheckpointPause", InstanceMembers).Invoke(coordinator, null);
        Assert.That(Time.timeScale, Is.EqualTo(GameplayClock));
    }
}
#endif
