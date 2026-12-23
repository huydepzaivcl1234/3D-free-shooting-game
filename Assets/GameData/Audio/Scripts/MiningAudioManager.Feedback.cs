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

        private AudioClip skinPurchaseSfx, potBreakSfx, bossShrineSfx;
        private double nextPotBreakSfxTime;

        internal void PlaySkinPurchaseSfx()
        {
            if (!audioData || SfxGain <= 0f) return;
            if (!skinPurchaseSfx) skinPurchaseSfx = Resources.Load<AudioClip>("SurvivorSkinCashPayout");
            PlaySfxWithPitch(skinPurchaseSfx, .64f, 1f);
        }

        internal void PlayPotBreakSfx(Vector3 position)
        {
            double now = Time.unscaledTimeAsDouble;
            if (!audioData || SfxGain <= 0f || now < nextPotBreakSfxTime) return;
            if (!potBreakSfx) potBreakSfx = Resources.Load<AudioClip>("SurvivorTerracottaPotBreak");
            if (!potBreakSfx) return;
            nextPotBreakSfxTime = now + .075;
            PlayWorldSfx(potBreakSfx, position, .62f, 1f);
        }

        internal void PlayBossShrineSfx(Vector3 position)
        {
            if (!audioData || SfxGain <= 0f) return;
            if (!bossShrineSfx) bossShrineSfx = Resources.Load<AudioClip>("SurvivorBossShrineLaugh");
            PlayWorldSfx(bossShrineSfx, position, .55f, 1f);
        }

        private AudioClip challengeShrineSfx, bossCurseShrineSfx;

        internal void PlayChallengeShrineSfx(Vector3 position)
        {
            if (!audioData || SfxGain <= 0f) return;
            if (!challengeShrineSfx) challengeShrineSfx = Resources.Load<AudioClip>("SurvivorChallengeShrine");
            PlayWorldSfx(challengeShrineSfx, position, .58f, .93f);
        }

        internal void PlayBossCurseShrineSfx(Vector3 position)
        {
            if (!audioData || SfxGain <= 0f) return;
            if (!bossCurseShrineSfx) bossCurseShrineSfx = Resources.Load<AudioClip>("SurvivorBossCurseShrine");
            PlayWorldSfx(bossCurseShrineSfx, position, .58f, .8f);
        }

        // Delivery feedback stays audible even when Kite retrieves a distant chest.
        private double nextKiteGreeting;

        internal void PlayKiteGreeting()
        {
            double now = Time.unscaledTimeAsDouble;
            if (!audioData || !audioData.KiteGreetingSfx || SfxGain <= 0f || now < nextKiteGreeting) return;
            nextKiteGreeting = now + audioData.KiteGreetingSfx.length;
            PlaySfxWithPitch(audioData.KiteGreetingSfx, .50f, 1f);
        }

        internal void PlayKiteLift()
        {
            if (audioData && SfxGain > 0f) PlaySfxWithPitch(audioData.KiteLiftSfx, .57f, 1f);
        }

        internal void PlayKiteLanding()
        {
            if (audioData && SfxGain > 0f) PlaySfxWithPitch(audioData.KiteLandingSfx, .63f, 1f);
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
            if (period == MiningTimePeriod.Day)
            {
                if (audioData) PlaySfx(audioData.SunriseRoosterSfx);
            }
        }
    }
}
