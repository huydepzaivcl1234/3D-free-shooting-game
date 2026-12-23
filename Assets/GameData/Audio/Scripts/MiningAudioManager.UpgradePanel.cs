using UnityEngine;

namespace MiningSimulator.Ores
{
    /// <summary>
    /// Audio for the "Choose an upgrade / ability" panel. That panel pauses the game with
    /// <c>AudioListener.pause</c>, which silences every AudioSource that doesn't opt out, so
    /// the music and SFX sources temporarily ignore the listener pause while the panel is open.
    /// </summary>
    public sealed partial class MiningAudioManager
    {
        private bool upgradeAudioBypass;
        public void BeginUpgradePanelAudio() => SetUpgradeAudioBypass(true);
        public void EndUpgradePanelAudio() => SetUpgradeAudioBypass(false);

        private void SetUpgradeAudioBypass(bool enabled)
        {
            upgradeAudioBypass = enabled;
            ApplyUpgradeAudioBypass(Application.isFocused);
        }

        // Called on focus changes too: "mute when focus is lost" must still win over the bypass.
        private void ApplyUpgradeAudioBypass(bool hasFocus)
        {
            bool bypass = upgradeAudioBypass && (hasFocus || audioData != null && !audioData.MuteAudioOnLostFocus);
            if (musicSource != null) musicSource.ignoreListenerPause = bypass;
            if (sfxSource != null) sfxSource.ignoreListenerPause = bypass;
        }


        /// <summary>Soft tick used when the pointer or keyboard moves onto an upgrade card.</summary>
        float nextCardHoverTime;
        public void PlayCardHoverSfx()
        {
            if (audioData == null) return;
            if(Time.unscaledTime<nextCardHoverTime)return;
            nextCardHoverTime=Time.unscaledTime+.06f;
            PlaySfxWithPitch(audioData.CardHoverSfx, audioData.CardHoverVolume, 1f + Random.Range(-0.03f, 0.03f));
        }

        /// <summary>Pick confirmation; higher rarity (0 common … 4 epic) plays a little higher and louder.</summary>
        public void PlayCardPickSfx(int rarity)
        {
            if (audioData == null) return;
            rarity = Mathf.Clamp(rarity, 0, 4);
            PlaySfxWithPitch(audioData.CardPickSfx, audioData.CardPickVolume * (1f + rarity * .08f), 1f + rarity * 0.045f);
        }

        internal void PlayDialogueBlip(AudioClip clip)
        {
            if (audioData == null) return;
            PlaySfxWithPitch(clip, .25f, 1f + Random.Range(-.055f, .055f));
        }

        private void PlaySfxWithPitch(AudioClip clip, float volumeMultiplier, float pitch)
        {
            if (!isActiveAndEnabled || sfxSource == null || sfxMuted || !EnsureClipLoaded(clip)) return;
            sfxSource.pitch = pitch;
            sfxSource.PlayOneShot(clip, audioData.SfxVolume * Mathf.Max(0f, volumeMultiplier));
        }
    }
}
