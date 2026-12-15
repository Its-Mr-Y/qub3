using UnityEngine;

namespace Qub3.UnityClient
{
    // Browser applyAudio(): muted = bgMute && (hidden || !hasFocus). Callers outside the audio files sometimes pass
    // busMuted=false (salvage, hangar, remote skill FX); voices OR this in so they still honour background mute.
    public static class NativeAudioBus
    {
        public static bool BackgroundMuted =>
            PlayerPrefs.GetInt("qub3.native.soundtrack.bgMute", 1) != 0 && !Application.isFocused;
    }
}
