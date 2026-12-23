#if UNITY_INCLUDE_TESTS
using System.Reflection;
using MiningSimulator.Ores;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;

public sealed class MiningHudModalTests
{
    private GameObject canvas;
    private UiPanelCoordinator coordinator;
    [SetUp] public void Setup()
    {
        canvas = new GameObject("Test HUD", typeof(RectTransform), typeof(Canvas));
        coordinator = canvas.AddComponent<UiPanelCoordinator>();
        var shop = Make("Shop");
        var settings = new SerializedObject(coordinator);
        settings.FindProperty("shopPanel").objectReferenceValue = shop;
        settings.ApplyModifiedPropertiesWithoutUndo();
    }
    private RectTransform Make(string name)
    {
        var obj = new GameObject(name, typeof(RectTransform), typeof(UnityEngine.UI.Image), typeof(CanvasGroup));
        obj.transform.SetParent(canvas.transform, false);
        return (RectTransform)obj.transform;
    }
    private void SetVisible(bool visible) => typeof(UiPanelCoordinator)
        .GetMethod("SetBasePanelsImmediately", BindingFlags.NonPublic | BindingFlags.Instance)
        .Invoke(coordinator, new object[] { visible });
    [TearDown] public void Cleanup() => Object.DestroyImmediate(canvas);
    [Test] public void StaminaAndNewHudHideAndRestoreAuthoredState()
    {
        var stamina = Make("Player Stamina Bar").GetComponent<CanvasGroup>();
        stamina.alpha = 0.65f; stamina.interactable = false; stamina.blocksRaycasts = false;
        var stats = Make("Player Stats Button").GetComponent<CanvasGroup>();
        SetVisible(false);
        Assert.That(stamina.alpha, Is.Zero);
        Assert.That(stats.alpha, Is.Zero);
        Assert.That(stats.blocksRaycasts, Is.False);
        SetVisible(true);
        Assert.That(stamina.alpha, Is.EqualTo(0.65f));
        Assert.That(stamina.interactable, Is.False);
        Assert.That(stamina.blocksRaycasts, Is.False);
        Assert.That(stats.alpha, Is.EqualTo(1));
    }
    [TestCase("Order", 277f, true)]
    [TestCase("Back", 132f, false)]
    public void CourierPressOnlyScalesArtwork(string name, float width, bool primary)
    {
        var host = Make("Courier");
        host.gameObject.SetActive(false);
        var panel = host.gameObject.AddComponent<GameData.Player.Script.SurvivorChestRewardPanel>();
        var factory = panel.GetType().GetMethod("MakeCourierButton", BindingFlags.Instance | BindingFlags.NonPublic);
        var button = (UnityEngine.UI.Button)factory.Invoke(panel, new object[] { host, name, 0f, width, primary, null });
        var punch = new SerializedObject(button.GetComponent<SmoothButtonPunch>());
        var animated = (RectTransform)punch.FindProperty("target").objectReferenceValue;
        Assert.AreSame(button.targetGraphic.rectTransform, animated);
        Assert.IsFalse(button.targetGraphic.raycastTarget);
        Assert.IsTrue(button.GetComponent<UnityEngine.UI.Image>().raycastTarget);
        animated.localScale = Vector3.one * .96f;
        Assert.AreEqual(Vector3.one, button.transform.localScale);
        Assert.AreEqual(width, ((RectTransform)button.transform).rect.width);
    }

    [Test] public void StandaloneCourierCanvasIsNotMistakenForHud()
    {
        var settings = new SerializedObject(coordinator);
        settings.FindProperty("shopPanel").objectReferenceValue = null;
        settings.ApplyModifiedPropertiesWithoutUndo();

        var courier = new GameObject("Kite Courier", typeof(RectTransform), typeof(Canvas));
        var flags = BindingFlags.NonPublic | BindingFlags.Instance;
        try
        {
            foreach (string name in new[] { "Shade", "Market" })
            {
                var child = new GameObject(name, typeof(RectTransform), typeof(UnityEngine.UI.Image), typeof(CanvasGroup));
                child.transform.SetParent(courier.transform, false);
            }
            typeof(UiPanelCoordinator).GetField("currentModal", flags)
                .SetValue(coordinator, courier.transform);
            SetVisible(false);

            foreach (var group in courier.GetComponentsInChildren<CanvasGroup>())
            {
                Assert.That(group.alpha, Is.EqualTo(1f), group.name);
                Assert.That(group.interactable, Is.True, group.name);
                Assert.That(group.blocksRaycasts, Is.True, group.name);
            }
        }
        finally
        {
            typeof(UiPanelCoordinator).GetField("currentModal", flags).SetValue(coordinator, null);
            Object.DestroyImmediate(courier);
        }
    }

    [Test] public void ActiveModalAndInactiveHudAreNotHiddenOrActivated()
    {
        var modal = Make("Custom Panel");
        typeof(UiPanelCoordinator).GetProperty("activeModal", BindingFlags.NonPublic | BindingFlags.Instance)
            .SetValue(coordinator, modal);
        var hidden = Make("Hidden Toast"); hidden.gameObject.SetActive(false);
        SetVisible(false);
        Assert.That(modal.GetComponent<CanvasGroup>().alpha, Is.EqualTo(1));
        SetVisible(true);
        Assert.That(hidden.gameObject.activeSelf, Is.False);
    }
}
#endif
