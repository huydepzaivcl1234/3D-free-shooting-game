using UnityEngine;

namespace MiningSimulator.Ores
{
    public sealed partial class MiningAudioManager
    {
        private void ConfigureSources()
        {
            RefreshExternalSfx();
            if (audioData == null)
            {
                return;
            }

            if (musicSource != null)
            {
                musicSource.playOnAwake = false;
                musicSource.loop = audioData.LoopMusic;
                RefreshMusicVolume();
                musicSource.spatialBlend = 0f;
                musicSource.mute = musicMuted;
                musicSource.outputAudioMixerGroup = audioData.MusicMixerGroup;
            }

            if (sfxSource != null)
            {
                sfxSource.playOnAwake = false;
                sfxSource.loop = false;
                sfxSource.volume = masterVolume * sfxVolume;
                sfxSource.spatialBlend = 0f;
                sfxSource.mute = sfxMuted;
                sfxSource.outputAudioMixerGroup = audioData.SfxMixerGroup;
            }
        }

        private void LoadVolumeSettings()
        {
            masterVolume = Mathf.Clamp01(PlayerPrefs.GetFloat(MasterVolumeKey, 1f));
            musicVolume = Mathf.Clamp01(PlayerPrefs.GetFloat(MusicVolumeKey, 1f));
            sfxVolume = Mathf.Clamp01(PlayerPrefs.GetFloat(SfxVolumeKey, 1f));
        }

        private void OnApplicationPause(bool paused)
        {
            if (paused)
            {
                SaveVolumeSettings();
            }
        }

        private void OnApplicationFocus(bool hasFocus)
        {
            ApplyUpgradeAudioBypass(hasFocus);
            if (audioData != null && audioData.MuteAudioOnLostFocus)
            {
                AudioListener.pause = upgradeAudioBypass || !hasFocus;
            }
        }

        private void OnApplicationQuit()
        {
            AudioListener.pause = false;
            SaveVolumeSettings();
        }

        private void ResolveSources()
        {
            Transform audioRoot = transform.Find("Audio");
            if (audioRoot == null)
            {
                var audioObject = new GameObject("Audio");
                audioObject.transform.SetParent(transform, false);
                audioRoot = audioObject.transform;
            }

            musicSource = ResolveSource(musicSource, audioRoot, "Music Source");
            sfxSource = ResolveSource(sfxSource, audioRoot, "SFX Source");
            if (sfxSource == musicSource)
            {
                sfxSource = ResolveSource(null, audioRoot, "SFX Source");
            }
        }

        private static AudioSource ResolveSource(AudioSource current, Transform parent, string objectName)
        {
            if (current != null)
            {
                return current;
            }

            Transform sourceTransform = parent.Find(objectName);
            if (sourceTransform == null)
            {
                var sourceObject = new GameObject(objectName);
                sourceObject.transform.SetParent(parent, false);
                sourceTransform = sourceObject.transform;
            }

            AudioSource source = sourceTransform.GetComponent<AudioSource>();
            if (source == null)
            {
                source = sourceTransform.gameObject.AddComponent<AudioSource>();
            }

            return source;
        }

        private void PreloadConfiguredClips()
        {
            if (audioData == null)
            {
                return;
            }

            EnsureClipLoaded(audioData.CardHoverSfx);
            EnsureClipLoaded(audioData.CardPickSfx);
            EnsureClipLoaded(audioData.SunriseRoosterSfx);
            EnsureClipLoaded(audioData.ButtonClickSfx);
            EnsureClipLoaded(audioData.MainMenuHoverSfx);
            EnsureClipLoaded(audioData.MainMenuClickSfx);
            EnsureClipLoaded(audioData.UpgradePurchasedSfx);
            EnsureClipLoaded(audioData.LevelUpSfx);
            EnsureClipLoaded(audioData.RebirthSfx);
            EnsureClipLoaded(audioData.MonsterDropSfx);
            EnsureClipLoaded(audioData.MonsterLootSfx);
            EnsureClipLoaded(audioData.KiteGreetingSfx);
            EnsureClipLoaded(audioData.KiteLiftSfx);
            EnsureClipLoaded(audioData.KiteLandingSfx);
            EnsureClipLoaded(audioData.PanelOpenSfx);
            EnsureClipLoaded(audioData.PanelCloseSfx);
            EnsureClipLoaded(audioData.WheelSpinSfx);
            EnsureClipLoaded(audioData.WheelRewardSfx);
        }

        private static bool EnsureClipLoaded(AudioClip clip)
        {
            if (clip == null || clip.loadState == AudioDataLoadState.Failed)
            {
                return false;
            }

            return clip.loadState != AudioDataLoadState.Unloaded || clip.LoadAudioData();
        }

    }
}
