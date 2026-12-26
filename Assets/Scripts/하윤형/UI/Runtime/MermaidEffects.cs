using UnityEngine;

namespace DarkMaze.Mermaids
{
    [RequireComponent(typeof(AudioSource))]
    public sealed class MermaidEffects : MonoBehaviour
    {
        public enum Sound { Crawl, Listen, Warning, Grip, Hit }
        [Tooltip("Optional replacements in order: crawl, listen, warning, grip, hit.")]
        public AudioClip[] sounds = new AudioClip[5];
        readonly AudioClip[] generated = new AudioClip[5];
        AudioSource voice;
        float distance;

        void Awake() => voice = GetComponent<AudioSource>();

        public void Crawl(float metres)
        {
            distance += metres;
            if (distance < .68f) return;
            distance -= .68f;
            Cue(Sound.Crawl);
        }

        public void Cue(Sound sound)
        {
            int i = (int)sound;
            var clip = i < sounds.Length ? sounds[i] : null;
            if (!clip)
            {
                if (!generated[i]) generated[i] = Synthesize(sound);
                clip = generated[i];
            }
            voice.PlayOneShot(clip, sound == Sound.Crawl ? .56f : .9f);
        }

        // Local, deterministic Foley for scenes without the sound team's recordings.
        static AudioClip Synthesize(Sound sound)
        {
            const int rate = 24000;
            var (length, pitch, bend, air) = sound switch
            {
                Sound.Crawl => (.39f, 135f, -65f, .21f),
                Sound.Listen => (.65f, 270f, 280f, .12f),
                Sound.Warning => (.47f, 180f, 410f, .35f),
                Sound.Grip => (.84f, 240f, -155f, .22f),
                _ => (.26f, 170f, -125f, .65f)
            };
            var samples = new float[(int)(length * rate)];
            var rng = new System.Random(123 + (int)sound);
            float phase = 0, noise = 0;
            for (int n = 0; n < samples.Length; n++)
            {
                float u = (float)n / samples.Length;
                phase += 2 * Mathf.PI * (pitch + bend * u + 9 * Mathf.Sin(37 * u)) / rate;
                noise += air * ((float)rng.NextDouble() * 2 - 1 - noise);
                float envelope = Mathf.Min(1, u * 35) * (1 - u);
                float voice = .23f * Mathf.Sin(phase) + .10f * Mathf.Sin(phase * 1.51f);
                if (sound == Sound.Crawl)
                    voice = .11f * Mathf.Sin(phase) + .13f * Mathf.Sin(phase * 5) * Mathf.Pow(Mathf.Sin(u * 12), 8);
                samples[n] = Mathf.Clamp((voice + noise * .77f) * envelope, -1, 1);
            }
            var clip = AudioClip.Create("Mermaid " + sound, samples.Length, 1, rate, false);
            clip.SetData(samples, 0);
            return clip;
        }

        void OnDestroy()
        {
            foreach (var clip in generated) if (clip) Destroy(clip);
        }
    }
}
