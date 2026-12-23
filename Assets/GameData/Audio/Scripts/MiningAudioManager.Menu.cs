using UnityEngine;

namespace MiningSimulator.Ores
{
    internal enum MenuCue
    {
        Tap, Back, Tab, Start, Shop, Skins, Quest, Settings, Rotate, Preview,
        Shelf, Page, Ask, Short, Equip, Sale, Prize, Jackpot, Spin, Hover0, Hover1, Hover2
    }

    public sealed partial class MiningAudioManager
    {
        private AudioClip[] menuClips;
        private double nextMenuHover;
        private int hoverIndex, clickIndex;

        internal void WarmMenuAudio()
        {
            if (menuClips != null) return;
            menuClips = new AudioClip[(int)MenuCue.Hover2 + 1];
            foreach (var clip in Resources.LoadAll<AudioClip>("KiteMenu"))
                if (System.Enum.TryParse<MenuCue>(clip.name, out var cue))
                    menuClips[(int)cue] = clip;
        }

        internal void PlayMenuCue(MenuCue cue)
        {
            if (!audioData || SfxGain <= 0f) return;
            WarmMenuAudio();
            double now = Time.unscaledTimeAsDouble;
            float pitch = 1f;
            if (cue == MenuCue.Hover0)
            {
                if (now < nextMenuHover) return;
                nextMenuHover = now + .095;
                cue = (MenuCue)((int)MenuCue.Hover0 + hoverIndex);
                hoverIndex = (hoverIndex + 1) % 3;
            }
            else
            {
                nextMenuHover = now + .12;
                // Slight detune on repeated browsing without consuming gameplay RNG.
                if (cue is MenuCue.Shelf or MenuCue.Preview or MenuCue.Rotate or MenuCue.Tap or MenuCue.Tab)
                {
                    pitch += (clickIndex - 1) * .015f;
                    clickIndex = (clickIndex + 1) % 3;
                }
            }
            PlaySfxWithPitch(menuClips[(int)cue], 1f, pitch);
        }
    }
}
