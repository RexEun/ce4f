using UnityEngine;

namespace GahyeonCon.Audio
{
    /// <summary>
    /// Generates procedural AudioClips at runtime so all game SFX work without external audio files.
    /// </summary>
    public static class ProceduralAudioLibrary
    {
        private const int SampleRate = 44100;

        public static AudioClip ElevatorDing { get; private set; }
        public static AudioClip DoorKnock { get; private set; }
        public static AudioClip DoorOpen { get; private set; }
        public static AudioClip ProfessorAlert { get; private set; }
        public static AudioClip EscapeWind { get; private set; }
        public static AudioClip VictoryChime { get; private set; }
        public static AudioClip GameOverBuzz { get; private set; }
        public static AudioClip BlasterShoot { get; private set; }
        public static AudioClip TargetHit { get; private set; }
        public static AudioClip CrateBreak { get; private set; }
        public static AudioClip ChaseBgmLoop { get; private set; }
        public static AudioClip HeartbeatThump { get; private set; }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
        private static void Init()
        {
            ElevatorDing = CreateDingClip();
            DoorKnock = CreateKnockClip();
            DoorOpen = CreateDoorOpenClip();
            ProfessorAlert = CreateAlertClip();
            EscapeWind = CreateWindClip();
            VictoryChime = CreateVictoryClip();
            GameOverBuzz = CreateGameOverClip();
            BlasterShoot = CreateBlasterClip();
            TargetHit = CreateTargetHitClip();
            CrateBreak = CreateCrateBreakClip();
            ChaseBgmLoop = CreateChaseBgmClip();
            HeartbeatThump = CreateHeartbeatClip();
        }

        private static AudioClip CreateDingClip()
        {
            float duration = 1.4f;
            int samples = Mathf.CeilToInt(SampleRate * duration);
            float[] data = new float[samples];
            for (int i = 0; i < samples; i++)
            {
                float t = (float)i / SampleRate;
                float env = Mathf.Exp(-t * 3.2f);
                float tone = Mathf.Sin(2f * Mathf.PI * 880f * t) * 0.55f
                           + Mathf.Sin(2f * Mathf.PI * 1318.5f * t) * 0.35f
                           + Mathf.Sin(2f * Mathf.PI * 1760f * t) * 0.15f;
                data[i] = tone * env * 0.6f;
            }
            return BuildClip("ElevatorDing", data);
        }

        private static AudioClip CreateKnockClip()
        {
            float duration = 0.14f;
            int samples = Mathf.CeilToInt(SampleRate * duration);
            float[] data = new float[samples];
            for (int i = 0; i < samples; i++)
            {
                float t = (float)i / SampleRate;
                float env = Mathf.Exp(-t * 32f);
                float freq = Mathf.Lerp(160f, 65f, t / duration);
                float thud = Mathf.Sin(2f * Mathf.PI * freq * t);
                float click = (i < 400) ? Mathf.Sin(2f * Mathf.PI * 620f * t) * 0.35f : 0f;
                data[i] = Mathf.Clamp((thud + click) * env * 0.85f, -1f, 1f);
            }
            return BuildClip("DoorKnock", data);
        }

        private static AudioClip CreateDoorOpenClip()
        {
            float duration = 0.45f;
            int samples = Mathf.CeilToInt(SampleRate * duration);
            float[] data = new float[samples];
            for (int i = 0; i < samples; i++)
            {
                float t = (float)i / SampleRate;
                float env = Mathf.Sin(Mathf.PI * (t / duration));
                float freq = Mathf.Lerp(210f, 340f, t / duration);
                data[i] = Mathf.Sin(2f * Mathf.PI * freq * t) * env * 0.35f;
            }
            return BuildClip("DoorOpen", data);
        }

        private static AudioClip CreateAlertClip()
        {
            float duration = 0.55f;
            int samples = Mathf.CeilToInt(SampleRate * duration);
            float[] data = new float[samples];
            for (int i = 0; i < samples; i++)
            {
                float t = (float)i / SampleRate;
                float env = Mathf.Exp(-t * 3.5f);
                float freq = (t < 0.18f) ? 520f : 780f;
                data[i] = Mathf.Sign(Mathf.Sin(2f * Mathf.PI * freq * t)) * env * 0.25f;
            }
            return BuildClip("ProfessorAlert", data);
        }

        private static AudioClip CreateWindClip()
        {
            float duration = 2.5f;
            int samples = Mathf.CeilToInt(SampleRate * duration);
            float[] data = new float[samples];
            System.Random rng = new System.Random(42);
            float prev = 0f;
            for (int i = 0; i < samples; i++)
            {
                float t = (float)i / SampleRate;
                float env = Mathf.Sin(Mathf.PI * (t / duration));
                float white = (float)(rng.NextDouble() * 2.0 - 1.0);
                prev = prev * 0.92f + white * 0.08f;
                data[i] = prev * env * 0.65f;
            }
            return BuildClip("EscapeWind", data);
        }

        private static AudioClip CreateVictoryClip()
        {
            float duration = 1.2f;
            int samples = Mathf.CeilToInt(SampleRate * duration);
            float[] data = new float[samples];
            float[] notes = { 523.25f, 659.25f, 783.99f, 1046.5f };
            for (int i = 0; i < samples; i++)
            {
                float t = (float)i / SampleRate;
                int noteIdx = Mathf.Min(notes.Length - 1, Mathf.FloorToInt(t / 0.25f));
                float localT = t - noteIdx * 0.25f;
                float env = Mathf.Exp(-localT * 4.5f);
                data[i] = Mathf.Sin(2f * Mathf.PI * notes[noteIdx] * t) * env * 0.45f;
            }
            return BuildClip("VictoryChime", data);
        }

        private static AudioClip CreateGameOverClip()
        {
            float duration = 0.8f;
            int samples = Mathf.CeilToInt(SampleRate * duration);
            float[] data = new float[samples];
            for (int i = 0; i < samples; i++)
            {
                float t = (float)i / SampleRate;
                float env = Mathf.Exp(-t * 2.5f);
                float freq = Mathf.Lerp(260f, 110f, t / duration);
                data[i] = Mathf.Sin(2f * Mathf.PI * freq * t) * env * 0.5f;
            }
            return BuildClip("GameOverBuzz", data);
        }

        private static AudioClip CreateBlasterClip()
        {
            float duration = 0.16f;
            int samples = Mathf.CeilToInt(SampleRate * duration);
            float[] data = new float[samples];
            for (int i = 0; i < samples; i++)
            {
                float t = (float)i / SampleRate;
                float env = Mathf.Exp(-t * 24f);
                float freq = Mathf.Lerp(920f, 220f, t / duration);
                data[i] = Mathf.Sin(2f * Mathf.PI * freq * t) * env * 0.55f;
            }
            return BuildClip("BlasterShoot", data);
        }

        private static AudioClip CreateTargetHitClip()
        {
            float duration = 0.28f;
            int samples = Mathf.CeilToInt(SampleRate * duration);
            float[] data = new float[samples];
            for (int i = 0; i < samples; i++)
            {
                float t = (float)i / SampleRate;
                float env = Mathf.Exp(-t * 14f);
                float tone = Mathf.Sin(2f * Mathf.PI * 1046.5f * t) * 0.5f + Mathf.Sin(2f * Mathf.PI * 1567.98f * t) * 0.4f;
                data[i] = tone * env * 0.6f;
            }
            return BuildClip("TargetHit", data);
        }

        private static AudioClip CreateCrateBreakClip()
        {
            float duration = 0.25f;
            int samples = Mathf.CeilToInt(SampleRate * duration);
            float[] data = new float[samples];
            System.Random rng = new System.Random(77);
            for (int i = 0; i < samples; i++)
            {
                float t = (float)i / SampleRate;
                float env = Mathf.Exp(-t * 18f);
                float noise = (float)(rng.NextDouble() * 2.0 - 1.0);
                float thud = Mathf.Sin(2f * Mathf.PI * 110f * t) * 0.6f;
                data[i] = Mathf.Clamp((noise * 0.5f + thud) * env * 0.8f, -1f, 1f);
            }
            return BuildClip("CrateBreak", data);
        }

        private static AudioClip CreateChaseBgmClip()
        {
            // 16-beat tense synth bass loop (~133 BPM -> 0.225s per 8th note, 3.6s seamless loop)
            float step = 0.225f;
            float duration = step * 16f;
            int samples = Mathf.CeilToInt(SampleRate * duration);
            float[] data = new float[samples];
            float[] bassNotes = { 110f, 110f, 130.81f, 110f, 146.83f, 110f, 130.81f, 98f, 110f, 110f, 164.81f, 146.83f, 130.81f, 110f, 123.47f, 98f };

            for (int i = 0; i < samples; i++)
            {
                float t = (float)i / SampleRate;
                int stepIdx = Mathf.Min(15, Mathf.FloorToInt(t / step));
                float localT = t - stepIdx * step;
                float freq = bassNotes[stepIdx];

                float env = Mathf.Exp(-localT * 9f);
                float bass = Mathf.Sin(2f * Mathf.PI * freq * t) * 0.55f + Mathf.Sin(2f * Mathf.PI * freq * 2f * t) * 0.20f;
                float kick = (stepIdx % 2 == 0) ? Mathf.Sin(2f * Mathf.PI * Mathf.Lerp(120f, 45f, Mathf.Min(1f, localT / 0.1f)) * localT) * Mathf.Exp(-localT * 20f) * 0.45f : 0f;
                data[i] = Mathf.Clamp((bass * env + kick) * 0.38f, -1f, 1f);
            }
            return BuildClip("ChaseBgmLoop", data);
        }

        private static AudioClip CreateHeartbeatClip()
        {
            float duration = 0.42f;
            int samples = Mathf.CeilToInt(SampleRate * duration);
            float[] data = new float[samples];
            for (int i = 0; i < samples; i++)
            {
                float t = (float)i / SampleRate;
                float beat1 = Mathf.Exp(-t * 28f) * Mathf.Sin(2f * Mathf.PI * 58f * t);
                float t2 = t - 0.15f;
                float beat2 = (t2 > 0f) ? Mathf.Exp(-t2 * 30f) * Mathf.Sin(2f * Mathf.PI * 52f * t2) * 0.8f : 0f;
                data[i] = Mathf.Clamp((beat1 + beat2) * 0.9f, -1f, 1f);
            }
            return BuildClip("HeartbeatThump", data);
        }

        private static AudioClip BuildClip(string name, float[] samples)
        {
            AudioClip clip = AudioClip.Create(name, samples.Length, 1, SampleRate, false);
            clip.SetData(samples, 0);
            return clip;
        }
    }
}
