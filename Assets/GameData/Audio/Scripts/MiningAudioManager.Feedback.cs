using UnityEngine;

namespace MiningSimulator.Ores
{
    public sealed partial class MiningAudioManager
    {






        private AudioClip playerHurtSfx;
        private double nextPlayerHurtSfxTime;

        private void HandlePlayerDamaged(CharacterHealth target, float dealt, GameObject source, bool basicAttack, CombatDamageType type)
        {
            if (dealt <= 0f || target.IsMonster || target.IsPeriodicDamage || !target.CompareTag("Player")) return;
            double now = Time.unscaledTimeAsDouble;
            if (!audioData || SfxGain <= 0f || now < nextPlayerHurtSfxTime) return;
            if (!playerHurtSfx)
                playerHurtSfx = Resources.Load<AudioClip>("SurvivorPlayerHurt");
            if (!playerHurtSfx) return;
            nextPlayerHurtSfxTime = now + .14;
            PlaySfxWithPitch(playerHurtSfx, .62f, 1f);
        }

        private AudioClip supportChestRevealSfx, supportChestBanishSfx;

        internal void PlaySupportChestRevealSfx()
        {
            if (!audioData) return;
            if (!supportChestRevealSfx)
                supportChestRevealSfx = Resources.Load<AudioClip>("SurvivorSupportChestReveal");
            PlaySfxWithPitch(supportChestRevealSfx, .56f, 1f);
        }

        internal void PlaySupportChestBanishSfx()
        {
            if (!audioData) return;
            if (!supportChestBanishSfx)
                supportChestBanishSfx = Resources.Load<AudioClip>("SurvivorSupportChestBanish");
            PlaySfxWithPitch(supportChestBanishSfx, .44f, 1f);
        }

        internal void PlaySettingsVolumePreview()
        {
            if (audioData) PlaySfxWithPitch(audioData.MainMenuHoverSfx, .30f, 1f);
        }

        private void HandleUpgradePurchased(EconomyUpgradeType type)
        {
            if (audioData != null)
            {
                PlaySfx(audioData.UpgradePurchasedSfx);
            }
        }

        private void HandlePanelOpened()
        {
            if (audioData != null)
            {
                PlaySfx(audioData.PanelOpenSfx);
            }
        }

        private void HandlePanelClosed()
        {
            if (audioData != null)
            {
                PlaySfx(audioData.PanelCloseSfx);
            }
        }

        private void HandleRebirthCompleted(int count)
        {
            if (audioData != null)
            {
                PlaySfx(audioData.RebirthSfx);
            }
        }

        private void HandleWheelSpinStarted()
        {
            PlayWheelSpinSfx();
        }

        private void HandleWheelRewardGranted(MiningGiftReward reward)
        {
            PlayWheelRewardSfx();
        }

        private void HandlePeriodChanged(MiningTimePeriod period)
        {
            ambienceFadedForPeriodChange = false;

            if (period == MiningTimePeriod.Day)
            {
                PlaySunriseRooster();
            }

            if (!shopThemeActive && !mainMenuMusicActive)
            {
                PlayWorldAmbience(true);
            }
        }

        /// <summary>Crossfades from menu or shop music to the active world ambience.</summary>
    }
}
