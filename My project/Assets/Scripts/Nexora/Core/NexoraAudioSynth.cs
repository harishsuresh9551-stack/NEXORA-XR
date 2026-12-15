using UnityEngine;

namespace Nexora.Core
{
    /// <summary>
    /// Synthesizes lightweight clean tactile spatial UI audio chimes with zero external audio allocations.
    /// </summary>
    public sealed class NexoraAudioSynth : MonoBehaviour
    {
        private AudioSource _source;
        private AudioClip _tapClip;
        private AudioClip _openClip;
        private AudioClip _alarmClip;
        private bool _soundEnabled = true;

        public bool SoundEnabled
        {
            get => _soundEnabled;
            set => _soundEnabled = value;
        }

        private void Awake()
        {
            _source = gameObject.AddComponent<AudioSource>();
            _source.playOnAwake = false;
            _source.spatialBlend = 0f;
            _source.volume = 0.25f;

            _soundEnabled = NexoraTheme.DefaultSoundFx;
            _tapClip = BuildTone("NexoraTap", 780f, 960f, 0.045f);
            _openClip = BuildTone("NexoraOpen", 520f, 780f, 0.11f);
            _alarmClip = BuildDualChime("NexoraTimerChime");
        }

        public void PlayTap()
        {
            if (_soundEnabled && _source != null && _tapClip != null)
            {
                _source.PlayOneShot(_tapClip, 0.22f);
            }
        }

        public void PlayWindowToggle()
        {
            if (_soundEnabled && _source != null && _openClip != null)
            {
                _source.PlayOneShot(_openClip, 0.26f);
            }
        }

        public void PlayTimerAlarm()
        {
            if (_soundEnabled && _source != null && _alarmClip != null)
            {
                _source.PlayOneShot(_alarmClip, 0.45f);
            }
        }

        private void OnDestroy()
        {
            if (_tapClip != null) Destroy(_tapClip);
            if (_openClip != null) Destroy(_openClip);
            if (_alarmClip != null) Destroy(_alarmClip);
        }

        private static AudioClip BuildTone(string name, float f0, float f1, float duration)
        {
            const int sampleRate = 22050;
            int samples = Mathf.Max(64, Mathf.RoundToInt(sampleRate * duration));
            float[] data = new float[samples];
            double phase = 0.0;

            for (int i = 0; i < samples; i++)
            {
                float t = i / (float)samples;
                float env = Mathf.Sin(t * Mathf.PI);
                float freq = Mathf.Lerp(f0, f1, t);
                phase += (2.0 * Mathf.PI * freq) / sampleRate;
                data[i] = Mathf.Sin((float)phase) * env * 0.35f;
            }

            var clip = AudioClip.Create(name, samples, 1, sampleRate, false);
            clip.SetData(data, 0);
            return clip;
        }

        private static AudioClip BuildDualChime(string name)
        {
            const int sampleRate = 22050;
            const float duration = 0.42f;
            int samples = Mathf.RoundToInt(sampleRate * duration);
            float[] data = new float[samples];

            for (int i = 0; i < samples; i++)
            {
                float t = i / duration / sampleRate;
                float env = Mathf.Exp(-t * 6.5f) * Mathf.Clamp01(t * 45f);
                float freq = t < 0.48f ? 880f : 1174.66f;
                data[i] = Mathf.Sin(2f * Mathf.PI * freq * (i / (float)sampleRate)) * env * 0.4f;
            }

            var clip = AudioClip.Create(name, samples, 1, sampleRate, false);
            clip.SetData(data, 0);
            return clip;
        }
    }
}
