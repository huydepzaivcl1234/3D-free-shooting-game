using MiningSimulator.Ores;
using UnityEditor;
using UnityEditor.UIElements;
using UnityEngine.UIElements;

[CustomEditor(typeof(SkullBossData))]
public sealed class SkullBossDataEditor : Editor
{
    public override VisualElement CreateInspectorGUI()
    {
        var root = new VisualElement();
        var health = serializedObject.FindProperty(nameof(SkullBossData.health));
        var preview = new HelpBox("Max HP: " + GameplayNumberFormatter.FormatHealth(health.floatValue), HelpBoxMessageType.Info);
        root.Add(preview);
        root.TrackPropertyValue(health,
            hp => preview.text = "Max HP: " + GameplayNumberFormatter.FormatHealth(hp.floatValue));
        InspectorElement.FillDefaultInspector(root, serializedObject, this);
        return root;
    }
}
