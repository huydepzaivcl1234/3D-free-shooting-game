using System.Collections;
using UnityEngine;

namespace MiningSimulator.Ores
{
    // Only the MenuForestStage backdrop uses this pulse. It does not invoke the stage portal.
    [DisallowMultipleComponent]
    public sealed class MenuMeridianPulse : MonoBehaviour
    {
        [SerializeField] private Transform veil;
        private Vector3 fullScale;
        private Coroutine cycle;

        private void Awake()
        {
            if (veil) fullScale = veil.localScale;
        }

        private void OnEnable()
        {
            if (veil) cycle = StartCoroutine(Pulse());
        }

        private void OnDisable()
        {
            if (cycle != null) StopCoroutine(cycle);
            cycle = null;
            if (!veil) return;
            veil.gameObject.SetActive(false);
            veil.localScale = fullScale;
        }

        private IEnumerator Pulse()
        {
            // Use a separate random generator so decoration never changes gameplay RNG.
            var random = new System.Random(System.Environment.TickCount);
            yield return new WaitForSecondsRealtime(6f + 3f * (float)random.NextDouble());
            while (true)
            {
                veil.localScale = Vector3.Scale(fullScale, new Vector3(.06f, .06f, 1f));
                veil.gameObject.SetActive(true);
                for (float elapsed = 0f; elapsed < .38f; elapsed += Time.unscaledDeltaTime)
                {
                    Scale(Mathf.SmoothStep(.06f, 1f, elapsed / .38f));
                    yield return null;
                }
                Scale(1f);
                yield return new WaitForSecondsRealtime(.82f);
                // One quick pinch to black, rather than repeated flashes.
                for (float elapsed = 0f; elapsed < .15f; elapsed += Time.unscaledDeltaTime)
                {
                    Scale(Mathf.Lerp(1f, .025f, elapsed / .15f));
                    yield return null;
                }
                veil.gameObject.SetActive(false);
                veil.localScale = fullScale;
                yield return new WaitForSecondsRealtime(14f + 9f * (float)random.NextDouble());
            }
        }

        private void Scale(float factor)
        {
            veil.localScale = new Vector3(fullScale.x * factor, fullScale.y * factor, fullScale.z);
        }
    }
}