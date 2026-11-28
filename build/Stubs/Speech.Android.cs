using System;
using System.Collections.Generic;

namespace DuckGame
{
    // Android has no System.Speech (SAPI). TTS is an optional desktop feature,
    // so every entry point is a no-op here.
    public class Speech
    {
        public object _speech;

        public object speech => null;

        public void Initialize() { }
        public void Say(string pString) { }
        public void StopSaying() { }
        public void SetSayVoice(string pName) { }
        public List<string> GetSayVoices() => new List<string>();
        public void ApplyTTSSettings() { }
        public void SetOutputToDefaultAudioDevice() { }
    }
}
