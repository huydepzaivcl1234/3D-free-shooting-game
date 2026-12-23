using UnityEngine;
using UnityEngine.Audio;

namespace MiningSimulator.Ores
{
    /// <summary>Designer-owned music and sound-effect configuration.</summary>
    [CreateAssetMenu(fileName = "MiningAudioData", menuName = "Survivor/Game Data/Audio")]
    public sealed class MiningAudioData : ScriptableObject
    {
        [Header("Background Music")]
        [SerializeField] private AudioClip menuMusic;
        [Tooltip("Gameplay theme")]
        [SerializeField] private AudioClip backgroundMusic;
        [SerializeField] private AudioClip finalSwarmMusic;
        [SerializeField] private bool playMusicOnStart = true;
        [SerializeField] private bool loopMusic = true;
        [Range(0f, 1f), SerializeField] private float musicVolume = 0.55f;
        [SerializeField] private AudioMixerGroup musicMixerGroup;

        [Header("Upgrade Card SFX")]
        [Tooltip("Played when the pointer enters an available upgrade card.")]
        [SerializeField] AudioClip cardHoverSfx;
        [Range(0f, 1f), SerializeField] float cardHoverVolume = .5f;
        [Tooltip("Played when an upgrade is confirmed. Leave empty to use Upgrade Purchased SFX.")]
        [SerializeField] AudioClip cardPickSfx;
        [Range(0f, 1f), SerializeField] float cardPickVolume = .75f;
        public AudioClip CardHoverSfx=>cardHoverSfx;
        public AudioClip CardPickSfx=>cardPickSfx?cardPickSfx:upgradePurchasedSfx;
        public float CardHoverVolume=>Mathf.Clamp01(cardHoverVolume);
        public float CardPickVolume => Mathf.Clamp01(cardPickVolume);

        [Tooltip("One-shot cue played as the world changes from night to morning.")]
        [SerializeField] private AudioClip sunriseRoosterSfx;

        [Header("Gameplay SFX")]
        [SerializeField] private AudioClip oreHitSfx;
        [SerializeField] private AudioClip oreBreakSfx;
        [SerializeField] private AudioClip upgradePurchasedSfx;
        [SerializeField] private AudioClip levelUpSfx;
        [SerializeField] private AudioClip rebirthSfx;
        [Header("Player death")]
        [SerializeField] private AudioClip playerDeathSfx;
        [Range(0,1),SerializeField] private float playerDeathVolume=1;
        public AudioClip PlayerDeathSfx=>playerDeathSfx;
        public float PlayerDeathVolume=>playerDeathVolume;
        [Header("Monster loot")]
        [SerializeField] private AudioClip monsterDropSfx;
        [SerializeField] private AudioClip monsterLootSfx;

        [Header("Kite Courier SFX")]
        [SerializeField] private AudioClip kiteGreetingSfx;
        [SerializeField] private AudioClip kiteLiftSfx;
        [SerializeField] private AudioClip kiteLandingSfx;
        internal AudioClip KiteGreetingSfx => kiteGreetingSfx;
        internal AudioClip KiteLiftSfx => kiteLiftSfx;
        internal AudioClip KiteLandingSfx => kiteLandingSfx;

        [Header("UI SFX")]
        [SerializeField] private AudioClip buttonClickSfx;
        [SerializeField] private AudioClip panelOpenSfx;
        [SerializeField] private AudioClip panelCloseSfx;
        [Tooltip("Optional. Falls back to Ore Hit SFX when empty.")]
        [SerializeField] private AudioClip wheelSpinSfx;
        [Tooltip("Optional. Falls back to Level Up SFX when empty.")]
        [SerializeField] private AudioClip wheelRewardSfx;

        [Header("Main Menu SFX")]
        [SerializeField] private AudioClip mainMenuHoverSfx;
        [SerializeField] private AudioClip mainMenuClickSfx;
        internal AudioClip MainMenuHoverSfx => mainMenuHoverSfx;
        internal AudioClip MainMenuClickSfx => mainMenuClickSfx;

        [Header("SFX Playback")]
        [Header("World SFX distance")]
        [Min(0.01f), SerializeField] private float worldSfxMinimumDistance = 2f;
        [Min(0.02f), SerializeField] private float worldSfxMaximumDistance = 30f;
        [Range(1, 64), SerializeField] private int worldSfxVoiceCount = 16;
        public float WorldSfxMinimumDistance => Mathf.Max(0.01f, worldSfxMinimumDistance);
        public float WorldSfxMaximumDistance => Mathf.Max(WorldSfxMinimumDistance + 0.01f, worldSfxMaximumDistance);
        public int WorldSfxVoiceCount => Mathf.Clamp(worldSfxVoiceCount, 1, 64);
        [Range(0f, 1f), SerializeField] private float sfxVolume = 0.8f;
        [SerializeField] private AudioMixerGroup sfxMixerGroup;
        [Range(0.1f, 3f), SerializeField] private float minimumPitch = 0.96f;
        [Range(0.1f, 3f), SerializeField] private float maximumPitch = 1.04f;
        [Tooltip("Minimum duration between consecutive ore hit SFX to prevent voice congestion / lag.")]
        [Range(0.01f, 0.5f), SerializeField] private float miningSfxCooldown = 0.05f;
        [Tooltip("Mute audio output when the application loses focus to prevent OS audio desync.")]
        [SerializeField] private bool muteAudioOnLostFocus = true;

        public AudioClip MenuMusic => menuMusic;
        public AudioClip BackgroundMusic => backgroundMusic;
        public AudioClip FinalSwarmMusic => finalSwarmMusic;
        public bool PlayMusicOnStart => playMusicOnStart;
        public bool LoopMusic => loopMusic;
        public float MusicVolume => musicVolume;
        public AudioMixerGroup MusicMixerGroup => musicMixerGroup;
        public AudioClip SunriseRoosterSfx => sunriseRoosterSfx;
        public AudioClip OreHitSfx => oreHitSfx;
        public AudioClip OreBreakSfx => oreBreakSfx;
        public AudioClip UpgradePurchasedSfx => upgradePurchasedSfx;
        public AudioClip LevelUpSfx => levelUpSfx;
        public AudioClip RebirthSfx => rebirthSfx;
        public AudioClip MonsterDropSfx => monsterDropSfx;
        public AudioClip MonsterLootSfx => monsterLootSfx;
        public AudioClip PanelOpenSfx => panelOpenSfx;
        public AudioClip ButtonClickSfx => buttonClickSfx;
        public AudioClip PanelCloseSfx => panelCloseSfx;
        public AudioClip WheelSpinSfx => wheelSpinSfx != null ? wheelSpinSfx : oreHitSfx;
        public AudioClip WheelRewardSfx => wheelRewardSfx != null ? wheelRewardSfx : levelUpSfx;
        public float SfxVolume => sfxVolume;
        public AudioMixerGroup SfxMixerGroup => sfxMixerGroup;
        public float MinimumPitch => minimumPitch;
        public float MaximumPitch => maximumPitch;
        public float MiningSfxCooldown => miningSfxCooldown;
        public bool MuteAudioOnLostFocus => muteAudioOnLostFocus;

        private void OnValidate()
        {
            musicVolume = Mathf.Clamp01(musicVolume);
            sfxVolume = Mathf.Clamp01(sfxVolume);
            minimumPitch = Mathf.Clamp(minimumPitch, 0.1f, 3f);
            maximumPitch = Mathf.Clamp(maximumPitch, minimumPitch, 3f);
            miningSfxCooldown = Mathf.Clamp(miningSfxCooldown, 0.01f, 0.5f);
        }
    }
}
