namespace MiningSimulator.Ores
{
    public sealed partial class MiningAudioManager
    {
        private MonsterSpawnZone musicDirector;
        private bool finalSwarmActive;

        // Restored runs and co-op clients can enter overtime without a local clock crossing.
        private void LateUpdate()
        {
            if (musicDirector && musicDirector.IsOvertime != finalSwarmActive)
                PlayBackgroundMusic();
        }

        internal void PlayBackgroundMusic()
        {
            if (!audioData || !audioData.PlayMusicOnStart) return;
            bool menu = gameObject.scene.path == MenuDiorama.ScenePath;
            finalSwarmActive = !menu && musicDirector && musicDirector.IsOvertime;
            var theme = menu ? audioData.MenuMusic :
                finalSwarmActive && audioData.FinalSwarmMusic ? audioData.FinalSwarmMusic : audioData.BackgroundMusic;
            if (!musicSource || !theme) return;
            if (musicSource.clip == theme && musicSource.isPlaying) return;
            musicSource.clip = theme;
            musicSource.Play();
        }

        internal void RefreshMusicVolume()
        {
            if (musicSource && audioData)
                musicSource.volume = audioData.MusicVolume * masterVolume * musicVolume * MenuSceneHandoff.MusicGain;
        }
    }
}
