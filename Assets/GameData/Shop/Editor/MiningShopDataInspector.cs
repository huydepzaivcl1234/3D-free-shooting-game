using UnityEditor;
using UnityEngine.UIElements;
namespace MiningSimulator.Ores.Editor
{
    [CustomEditor(typeof(MiningShopData))]
    public sealed class MiningShopDataInspector : UnityEditor.Editor
    {
        [MenuItem("Game Data/02 - Kite Shop")]
        private static void SelectShop() => Selection.activeObject =
            AssetDatabase.LoadAssetAtPath<MiningShopData>("Assets/GameData/Shop/MiningShopData.asset");

        public override VisualElement CreateInspectorGUI()=>GroupedGachaInspector.Create(this,serializedObject,target);
    }
}
