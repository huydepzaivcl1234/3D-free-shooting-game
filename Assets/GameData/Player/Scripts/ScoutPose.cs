using UnityEngine;

namespace MiningSimulator.Ores
{
    // Clips are bound to ScoutAppearance/mixamorig:Hips on the player Animator.
    // The same controller parameters and state hashes drive the LAN replica.
    public sealed class ScoutPose : MonoBehaviour
    {
        public AnimatorOverrideController motions;
        public AnimationClip breathingIdle, backstep;

        internal static void Attach(Transform owner)
        {
            if (!owner) return;
            foreach (var anim in owner.GetComponentsInChildren<Animator>(true))
            {
                var root = anim.transform;
                var rig = root.Find("CapsuleBoyRig");
                if (!rig || root.GetComponentInChildren<ScoutPose>(true)) continue;
                var prefab = Resources.Load<ScoutPose>("ScoutAppearance");
                if (!prefab || !prefab.motions) return;
                foreach (var part in root.GetComponentsInChildren<SkinnedMeshRenderer>(true))
                    if (part.rootBone && part.rootBone.IsChildOf(rig)) part.enabled = false;
                var scout = Instantiate(prefab, root, false);
                scout.name = "ScoutAppearance";
                foreach (var r in scout.GetComponentsInChildren<Renderer>(true))
                    r.gameObject.layer = root.gameObject.layer;
                anim.avatar = null;
                if (anim.runtimeAnimatorController)
                {
                    scout.transform.localScale *= 1.5f;
                    anim.runtimeAnimatorController = scout.motions;
                    if (anim.TryGetComponent<GameData.Player.Script.AnimationRunMana>(out var stamina))
                        stamina.BindRunClips(scout.motions);
                    if (anim.TryGetComponent<GameData.Player.Script.PlayerFootsteps>(out var steps))
                        steps.BindScout(anim, scout.transform);
                }
                anim.cullingMode = AnimatorCullingMode.AlwaysAnimate;
                if (anim.isActiveAndEnabled) anim.Rebind();
            }
        }
    }
}
