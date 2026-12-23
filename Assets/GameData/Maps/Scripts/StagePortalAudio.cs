using UnityEngine;

namespace MiningSimulator.Ores
{
    [DisallowMultipleComponent]
    public sealed class StagePortalAudio : MonoBehaviour
    {
        [SerializeField] private AudioClip openingClip;
        [SerializeField] private AudioClip resonanceClip;
        private const float ListenRadius = 3f;
        private const float OneShotRadius = 9f;
        private const float ResonanceVolume = .33f;
        private const float OpeningVolume = .62f;
        // Spatial pan follows the camera naturally, but only the player's distance controls gain.
        private static readonly AnimationCurve FlatRolloff = AnimationCurve.Linear(0f, 1f, 1f, 1f);
        private AudioSource opening, resonance;
        private MiningAudioManager settings;
        private bool wasOpen, silentSync;
        private float audible;

        private void Awake() => silentSync = RunCheckpoint.IsRestoring;

        internal void Sample(bool open, bool restoring, CharacterHealth player, MiningAudioManager audio)
        {
            if (restoring)
            {
                silentSync = true;
                Silence();
                return;
            }

            bool justOpened = open && !wasOpen && !silentSync;
            silentSync = false;
            wasOpen = open;
            if (!open || !player || player.Health <= 0f || !audio ||
                Time.timeScale <= 0f || AudioListener.pause ||
                MenuSceneHandoff.InTransition)
            {
                Silence();
                return;
            }

            float gain = audio.SfxGain;
            float distance = (player.transform.position - transform.position).magnitude;
            if (settings != audio)
            {
                settings = audio;
                if (opening) opening.outputAudioMixerGroup = settings.AudioData?.SfxMixerGroup;
                if (resonance) resonance.outputAudioMixerGroup = settings.AudioData?.SfxMixerGroup;
            }

            if (justOpened && openingClip && distance < OneShotRadius && gain > 0f)
            {
                opening ??= Voice("Meridian opening", openingClip, false);
                opening.volume = OpeningVolume * gain * NearbyGain(distance, OneShotRadius);
                opening.Play();
            }
            if (opening && opening.isPlaying)
            {
                opening.volume = OpeningVolume * gain * NearbyGain(distance, OneShotRadius);
                if (opening.volume <= 0f) opening.Stop();
            }

            float target = NearbyGain(distance, ListenRadius);
            if (target <= 0f || gain <= 0f || !resonanceClip)
            {
                // The linear falloff already reaches zero at exactly 3m.
                if (resonance && resonance.isPlaying) resonance.Stop();
                audible = 0f;
                return;
            }

            resonance ??= Voice("Meridian resonance", resonanceClip, true);
            audible = Mathf.MoveTowards(audible, target, 10f * Time.unscaledDeltaTime);
            resonance.volume = ResonanceVolume * gain * audible;
            if (!resonance.isPlaying) resonance.Play();
        }

        private static float NearbyGain(float distance, float radius) => Mathf.Clamp01(1f - distance / radius);

        private AudioSource Voice(string label, AudioClip clip, bool loop)
        {
            var emitter = new GameObject(label);
            emitter.transform.SetParent(transform, false);
            emitter.transform.localPosition = Vector3.up * 1.15f;
            var source = emitter.AddComponent<AudioSource>();
            source.playOnAwake = false;
            source.clip = clip;
            source.loop = loop;
            source.priority = loop ? 135 : 102;
            source.spatialBlend = .65f;
            source.spread = 22f;
            source.rolloffMode = AudioRolloffMode.Custom;
            source.minDistance = .1f;
            source.maxDistance = 48f;
            source.SetCustomCurve(AudioSourceCurveType.CustomRolloff, FlatRolloff);
            source.dopplerLevel = 0f;
            source.reverbZoneMix = 0f;
            source.outputAudioMixerGroup = settings.AudioData?.SfxMixerGroup;
            return source;
        }

        private void Silence()
        {
            if (opening && opening.isPlaying) opening.Stop();
            if (resonance && resonance.isPlaying) resonance.Stop();
            audible = 0f;
        }

        private void OnDisable() => Silence();
    }
}