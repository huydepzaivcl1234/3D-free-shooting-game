using System.Collections.Generic;
using UnityEngine;

namespace MiningSimulator.Ores
{
    /// <summary>Manages music and sound effects for the scene.</summary>
    [DisallowMultipleComponent]
    public sealed partial class MiningAudioManager : MonoBehaviour
    {
        private const string MasterVolumeKey = "MiningSimulator.Audio.Master.v1";
        private const string MusicVolumeKey = "MiningSimulator.Audio.Music.v1";
        private const string SfxVolumeKey = "MiningSimulator.Audio.Sfx.v1";

        [Header("References")]
        [SerializeField] private MiningAudioData audioData;
        [SerializeField] private EconomyUpgradeSystem upgradeSystem;

        [SerializeField] private MiningRebirthSystem rebirthSystem;
        [SerializeField] private MiningRebirthPanel rebirthPanel;
        [SerializeField] private MiningAudioSettingsPanel audioSettingsPanel;
        [SerializeField] private MiningGiftBoxWheelPanel giftBoxWheelPanel;
        // Runtime lookup avoids storing a scene object reference in audio data.
        // This keeps the audio feature independent of authored UI and scene layout.
        private DayNightSystem dayNightSystem;
        [SerializeField] private AudioSource musicSource;
        [SerializeField] private AudioSource sfxSource;

        private bool musicMuted;
        private bool sfxMuted;
        private float masterVolume = 1f;
        private float musicVolume = 1f;
        private float sfxVolume = 1f;
        // Local/spatial channels retain their authored level; settings apply once.
        private readonly Dictionary<AudioSource, float> externalSfxSources = new();
        private readonly List<AudioSource> deadSfxSources = new();
        public float SfxGain => (sfxMuted ? 0f : masterVolume * sfxVolume) * (audioData != null ? audioData.SfxVolume : 1f);

        public void RegisterSfxSource(AudioSource source, float baseVolume = -1f)
        {
            if (!source || source == sfxSource || source == musicSource) return;
            if (audioData != null && audioData.MusicMixerGroup != null &&
                audioData.MusicMixerGroup != audioData.SfxMixerGroup &&
                source.outputAudioMixerGroup == audioData.MusicMixerGroup) return;
            if (baseVolume >= 0f || !externalSfxSources.ContainsKey(source))
                externalSfxSources[source] = baseVolume >= 0f ? Mathf.Clamp01(baseVolume) : source.volume;
            if (audioData != null && audioData.SfxMixerGroup != null)
                source.outputAudioMixerGroup = audioData.SfxMixerGroup;
            source.volume = externalSfxSources[source] * SfxGain;
        }

        public void RegisterSfxSources(GameObject owner)
        {
            if (owner == null) return;
            foreach (var source in owner.GetComponentsInChildren<AudioSource>(true)) RegisterSfxSource(source);
        }

        private void RefreshExternalSfx()
        {
            deadSfxSources.Clear();
            foreach (var pair in externalSfxSources)
                if (pair.Key == null) deadSfxSources.Add(pair.Key);
                else pair.Key.volume = pair.Value * SfxGain;
            foreach (var source in deadSfxSources) externalSfxSources.Remove(source);
        }

        public MiningAudioData AudioData => audioData;
        public bool MusicMuted => musicMuted;
        public bool SfxMuted => sfxMuted;
        public float MasterVolume => masterVolume;
        public float MusicVolume => musicVolume;
        public float SfxVolume => sfxVolume;

        private void Awake()
        {
            LoadVolumeSettings();
            ResolveSources();
            PreloadConfiguredClips();
            FindReferencesIfMissing();
        }

        private void FindReferencesIfMissing()
        {

            if (upgradeSystem == null)
            {
                upgradeSystem = FindAnyObjectByType<EconomyUpgradeSystem>(FindObjectsInactive.Include);
            }

            if (rebirthSystem == null)
            {
                rebirthSystem = FindAnyObjectByType<MiningRebirthSystem>(FindObjectsInactive.Include);
            }
            if (rebirthPanel == null)
            {
                rebirthPanel = FindAnyObjectByType<MiningRebirthPanel>(FindObjectsInactive.Include);
            }
            if (audioSettingsPanel == null)
            {
                audioSettingsPanel = FindAnyObjectByType<MiningAudioSettingsPanel>(FindObjectsInactive.Include);
            }
            if (giftBoxWheelPanel == null)
            {
                giftBoxWheelPanel = FindAnyObjectByType<MiningGiftBoxWheelPanel>(FindObjectsInactive.Include);
            }
            if (dayNightSystem == null)
            {
                dayNightSystem = FindAnyObjectByType<DayNightSystem>(FindObjectsInactive.Include);
            }
        }

        private void OnEnable()
        {
            CharacterHealth.AnyDamaged += HandlePlayerDamaged;

            if (upgradeSystem != null)
            {
                upgradeSystem.UpgradePurchased += HandleUpgradePurchased;
            }

            if (rebirthSystem != null)
            {
                rebirthSystem.RebirthCompleted += HandleRebirthCompleted;
            }

            if (rebirthPanel != null)
            {
                rebirthPanel.PanelOpened += HandlePanelOpened;
                rebirthPanel.PanelClosed += HandlePanelClosed;
            }

            if (audioSettingsPanel != null)
            {
                audioSettingsPanel.PanelOpened += HandlePanelOpened;
                audioSettingsPanel.PanelClosed += HandlePanelClosed;
            }

            if (giftBoxWheelPanel != null)
            {
                giftBoxWheelPanel.WheelSpinStarted += HandleWheelSpinStarted;
                giftBoxWheelPanel.RewardGranted += HandleWheelRewardGranted;
            }

            if (dayNightSystem != null)
            {
                dayNightSystem.PeriodChanged += HandlePeriodChanged;
            }

            ConfigureSources();
            musicDirector = gameObject.scene.path == MenuDiorama.ScenePath ? null :
                FindAnyObjectByType<MonsterSpawnZone>(FindObjectsInactive.Include);
            if (MenuSceneHandoff.MusicGain > 0f) PlayBackgroundMusic();
            // One enable-time scan covers authored UI/player/monster channels. Runtime
            // channels register when created; never scan the scene each frame.
            foreach (var source in FindObjectsByType<AudioSource>(FindObjectsInactive.Include))
                RegisterSfxSource(source);
        }

        private void Start()
        {
            PrewarmWorldSfx();
        }

        private void OnDisable()
        {
            EndUpgradePanelAudio();
            if (musicSource) musicSource.Stop();
            CharacterHealth.AnyDamaged -= HandlePlayerDamaged;
            if (worldSfxVoices != null)
                foreach (var voice in worldSfxVoices)
                    if (voice != null) voice.Stop();
            foreach (var pair in externalSfxSources)
                if (pair.Key != null) pair.Key.volume = pair.Value;
            externalSfxSources.Clear();

            if (upgradeSystem != null)
            {
                upgradeSystem.UpgradePurchased -= HandleUpgradePurchased;
            }

            if (rebirthSystem != null)
            {
                rebirthSystem.RebirthCompleted -= HandleRebirthCompleted;
            }

            if (rebirthPanel != null)
            {
                rebirthPanel.PanelOpened -= HandlePanelOpened;
                rebirthPanel.PanelClosed -= HandlePanelClosed;
            }

            if (audioSettingsPanel != null)
            {
                audioSettingsPanel.PanelOpened -= HandlePanelOpened;
                audioSettingsPanel.PanelClosed -= HandlePanelClosed;
            }

            if (giftBoxWheelPanel != null)
            {
                giftBoxWheelPanel.WheelSpinStarted -= HandleWheelSpinStarted;
                giftBoxWheelPanel.RewardGranted -= HandleWheelRewardGranted;
            }

            if (dayNightSystem != null)
            {
                dayNightSystem.PeriodChanged -= HandlePeriodChanged;
            }
        }

        public void SetMusicMuted(bool muted)
        {
            musicMuted = muted;
            if (musicSource) musicSource.mute = muted;
        }

        public void SetSfxMuted(bool muted)
        {
            sfxMuted = muted;
            RefreshExternalSfx();
            if (sfxSource != null)
            {
                sfxSource.mute = muted;
            }
        }

        public void SetMasterVolume(float volume)
        {
            masterVolume = Mathf.Clamp01(volume);
            PlayerPrefs.SetFloat(MasterVolumeKey, masterVolume);
            ConfigureSources();
        }

        public void SetMusicVolume(float volume)
        {
            musicVolume = Mathf.Clamp01(volume);
            PlayerPrefs.SetFloat(MusicVolumeKey, musicVolume);
            ConfigureSources();
        }

        public void SetSfxVolume(float volume)
        {
            sfxVolume = Mathf.Clamp01(volume);
            PlayerPrefs.SetFloat(SfxVolumeKey, sfxVolume);
            ConfigureSources();
        }

        public void SaveVolumeSettings()
        {
            PlayerPrefs.Save();
        }

        public void PlaySfx(AudioClip clip)
        {
            PlaySfx(clip, 1f);
        }

        public void PlaySfx(AudioClip clip, float volumeMultiplier)
        {
            if (audioData == null) return;
            PlaySfxWithPitch(clip, volumeMultiplier, Random.Range(audioData.MinimumPitch, audioData.MaximumPitch));
        }

        public void PlayButtonSfx()
        {
            if (audioData != null)
            {
                PlaySfx(audioData.ButtonClickSfx);
            }
        }

        public void PlayWheelSpinSfx()
        {
            if (audioData != null)
            {
                PlaySfx(audioData.WheelSpinSfx);
            }
        }

        public void PlayWheelRewardSfx()
        {
            if (audioData != null)
            {
                PlaySfx(audioData.WheelRewardSfx);
            }
        }
    }
}
