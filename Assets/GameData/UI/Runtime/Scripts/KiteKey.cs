using UnityEngine;
using UnityEngine.UI;

namespace MiningSimulator.Ores
{
    // The hit target remains stationary while the key cap sinks into its socket.
    internal sealed class KiteKey : Button
    {
        protected override void DoStateTransition(SelectionState state,bool instant)
        {
            base.DoStateTransition(state,instant);
            if(!targetGraphic || targetGraphic.transform==transform) return;
            var cap=targetGraphic.rectTransform;
            bool down=state==SelectionState.Pressed;
            bool focus=state==SelectionState.Highlighted || state==SelectionState.Selected;
            cap.anchoredPosition=Vector2.up*(down?-4:focus?3:0);
            cap.localScale=Vector3.one*(down?.976f:focus?1.025f:1);
        }
    }
}
