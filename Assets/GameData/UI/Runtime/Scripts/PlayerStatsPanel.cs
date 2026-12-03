using UnityEngine;
using UnityEngine.UI;

namespace MiningSimulator.Ores
{
    [UnityEngine.Scripting.APIUpdating.MovedFrom(true, "MiningSimulator.Ores", "Assembly-CSharp", "MiningPlayerStatsPanel")]
    public sealed class PlayerStatsPanel : MonoBehaviour
    {
        [SerializeField] private RectTransform panel;
        [SerializeField] private Button openButton;
        public RectTransform OpenButtonRect => openButton ? (RectTransform)openButton.transform : null;

        private void Awake()
        {
            if (openButton) openButton.gameObject.SetActive(false);
            if (panel) panel.gameObject.SetActive(false);
        }
    }
}
