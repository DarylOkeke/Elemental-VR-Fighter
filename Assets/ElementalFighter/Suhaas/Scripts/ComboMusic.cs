using System;
using UnityEngine;
using UnityEngine.InputSystem;

/// <summary>
/// Procedural, layered music for ComboTest (no audio assets). 100 BPM, A minor pentatonic. Layers fade in as mastery
/// thresholds clear; the live combo lifts a tempo-synced filter and volume. Lives on the Progression object.
/// The audio is generated on the audio thread by a streaming AudioClip (see Synth); this component only sets targets.
/// </summary>
[DisallowMultipleComponent]
public class ComboMusic : MonoBehaviour
{
    [Range(0f, 1f)]
    [SerializeField] private float musicVolume = 0.5f;
    [Tooltip("Combo count that gives full intensity.")]
    [SerializeField, Min(1f)] private float fullIntensityCombo = 12f;
    [SerializeField, Min(0.1f)] private float intensityRiseSeconds = 0.7f;
    [SerializeField, Min(0.1f)] private float intensityFallSeconds = 2.5f;

    /// <summary>Master volume 0..1 (a slider can set this).</summary>
    public float MusicVolume
    {
        get { return musicVolume; }
        set { musicVolume = Mathf.Clamp01(value); }
    }
    public bool IsMuted { get; private set; }
    /// <summary>Extra volume multiplier (the pause menu sets 0.3 while paused). Faded in the synth, so no pops.</summary>
    public float DuckFactor { get; set; } = 1f;
    public float Intensity { get { return intensity; } }

    private ComboProgression progression;
    private ComboTracker tracker;
    private ComboLureSpawner lures;
    private AudioSource source;
    private AudioClip clip;
    private Synth synth;
    private InputAction muteKey;
    private float intensity;

    private void Awake()
    {
        progression = FindAnyObjectByType<ComboProgression>();
        tracker = FindAnyObjectByType<ComboTracker>();
        lures = FindAnyObjectByType<ComboLureSpawner>();
    }

    private void OnEnable()
    {
        ComboAudio.RegisterMusic(this);
        int rate = AudioSettings.outputSampleRate;
        synth = new Synth(rate);
        RefreshLayers(true);
        synth.MasterTarget = TargetGain();
        synth.SfxGain = ComboAudio.SfxVolume;

        // streaming clip: Unity pulls samples from Synth.Read on the audio thread, forever (loop)
        clip = AudioClip.Create("ComboMusic", rate * 60, 1, rate, true, synth.Read);
        source = gameObject.AddComponent<AudioSource>();
        source.clip = clip;
        source.loop = true;
        source.spatialBlend = 0f;          // 2D
        source.playOnAwake = false;
        source.volume = 1f;                // volume is applied (with fades) inside the synth
        source.ignoreListenerPause = true;
        source.Play();

        if (progression != null)
        {
            progression.OnThresholdCleared += HandleThresholdCleared;
            progression.OnPhaseChanged += HandlePhaseChanged;
        }
        if (lures != null) lures.OnLureTaken += HandleLureTaken;

        muteKey = new InputAction(type: InputActionType.Button, binding: "<Keyboard>/m");
        muteKey.performed += OnMuteKey;
        muteKey.Enable();
    }

    private void OnDisable()
    {
        if (progression != null)
        {
            progression.OnThresholdCleared -= HandleThresholdCleared;
            progression.OnPhaseChanged -= HandlePhaseChanged;
        }
        ComboAudio.UnregisterMusic(this);
        if (lures != null) lures.OnLureTaken -= HandleLureTaken;
        if (muteKey != null) { muteKey.Disable(); muteKey.Dispose(); muteKey = null; }
        if (source != null) { source.Stop(); Destroy(source); source = null; }
        if (clip != null) { Destroy(clip); clip = null; }
        synth = null;
    }

    private void OnMuteKey(InputAction.CallbackContext c) { if (!ComboPause.IsPaused) ToggleMute(); }

    public void ToggleMute() { IsMuted = !IsMuted; }

    private float TargetGain() { return IsMuted ? 0f : musicVolume * DuckFactor; }

    private void HandleThresholdCleared(int index)
    {
        RefreshLayers(false);
        if (synth != null) synth.TriggerStinger();
    }

    private void HandlePhaseChanged(int phase) { RefreshLayers(false); }

    private void HandleLureTaken(LureType t) { if (synth != null) synth.TriggerPulse(); }

    // layer 0 always; 1 after threshold 1; 2 after 2; 3 after 3; 4 after threshold 5 (the audio thread fades over 1 s)
    private void RefreshLayers(bool immediate)
    {
        if (synth == null) return;
        int cleared = progression != null ? progression.ClearedCount : 0;
        synth.SetLayerTarget(0, 1f, immediate);
        synth.SetLayerTarget(1, cleared >= 1 ? 1f : 0f, immediate);
        synth.SetLayerTarget(2, cleared >= 2 ? 1f : 0f, immediate);
        synth.SetLayerTarget(3, cleared >= 3 ? 1f : 0f, immediate);
        synth.SetLayerTarget(4, cleared >= 5 ? 1f : 0f, immediate);
    }

    private void Update()
    {
        if (synth == null) return;
        float combo = tracker != null ? tracker.CurrentCombo : 0f;
        float target = Mathf.Clamp01(combo / fullIntensityCombo);
        float dt = Time.unscaledDeltaTime;
        float speed = target > intensity ? 1f / intensityRiseSeconds : 1f / intensityFallSeconds;
        intensity = Mathf.MoveTowards(intensity, target, speed * dt);
        synth.Intensity = intensity;
        synth.MasterTarget = TargetGain();
        synth.SfxGain = ComboAudio.SfxVolume;
    }

    // ================================================================= synth (audio thread)

    /// <summary>All DSP. Read() runs on the audio thread: no Unity API calls there, only math and plain fields.</summary>
    private sealed class Synth
    {
        // ---- written by the main thread, read by the audio thread
        public volatile float MasterTarget;
        public volatile float Intensity;
        public volatile float SfxGain = 0.8f;     // stinger / pulse level (ComboAudio.SfxVolume)
        private readonly float[] layerTarget = new float[5];
        private volatile int stingerRequest, pulseRequest;

        // ---- audio-thread state
        private readonly int rate;
        private readonly int beat, sixteenth, loopSamples;
        private long sample;
        private float master;                       // smoothed master gain (fade in / mute / volume changes)
        private float sfxCur;
        private readonly float[] layerGain = new float[5];
        private float lpState;
        private int lpCounter;
        private float lpCoef = 0.5f;
        private uint rng = 22222u;
        private float vibPhase;

        private static readonly float[][] Chords =
        {
            new[] { 220f, 261.63f, 329.63f },       // A3 C4 E4
            new[] { 196f, 293.66f, 392f },          // G3 D4 G4
            new[] { 261.63f, 329.63f, 392f },       // C4 E4 G4
            new[] { 293.66f, 329.63f, 440f }        // D4 E4 A4
        };
        private static readonly float[] BassRoots = { 110f, 98f, 130.81f, 146.83f };      // A2 G2 C3 D3
        private static readonly float[] LeadScale = { 440f, 523.25f, 587.33f, 659.25f, 783.99f, 880f }; // A4 C5 D5 E5 G5 A5
        private static readonly int[][] Phrase =
        {
            new[] { 3, -1, -1, -1, 2, -1, 1, -1, 0, -1, -1, -1, 1, -1, 2, -1 },
            new[] { 2, -1, -1, -1, 3, -1, -1, -1, 2, -1, 1, -1, 0, -1, -1, -1 },
            new[] { 1, -1, 2, -1, 3, -1, -1, -1, 4, -1, -1, -1, 3, -1, 2, -1 },
            new[] { 3, -1, -1, -1, 2, -1, -1, -1, 1, -1, 0, -1, 2, -1, -1, -1 }
        };
        private static readonly int[] ArpPattern = { 0, 1, 2, 1, 0, 1, 2, 1, 0, 2, 1, 2, 0, 1, 2, 1 };
        private static readonly float[] StingerNotes = { 440f, 523.25f, 587.33f, 659.25f, 783.99f, 880f };

        private readonly double[] padPhase = new double[4 * 3 * 2];
        private readonly Voice bass, kick, pulse;
        private readonly Voice[] arp = new Voice[2];
        private readonly Voice[] lead = new Voice[2];
        private readonly Voice[] sting = new Voice[6];
        private readonly Noise snare, hat;
        private int arpToggle, leadToggle;
        private int stingerSeen, pulseSeen;
        private int stingerPos = -1;
        private int stingerSpacing;

        public Synth(int sampleRate)
        {
            rate = sampleRate;
            beat = rate * 60 / 100;                 // 100 BPM
            sixteenth = beat / 4;
            loopSamples = beat * 16;                // 4 bars of 4 beats
            stingerSpacing = rate * 70 / 1000;
            bass = new Voice(rate, 0.004f, 0.20f, 0.30f);
            kick = new Voice(rate, 0.002f, 0.13f, 0f) { SweepHz = 95f, SweepSeconds = 0.03f };
            pulse = new Voice(rate, 0.01f, 0.30f, 0f) { SweepHz = 25f, SweepSeconds = 0.12f };
            for (int i = 0; i < 2; i++)
            {
                arp[i] = new Voice(rate, 0.003f, 0.09f, 0.25f);
                lead[i] = new Voice(rate, 0.02f, 0.45f, 0.15f) { Vibrato = 0.004f };
            }
            for (int i = 0; i < sting.Length; i++) sting[i] = new Voice(rate, 0.004f, 0.22f, 0.3f);
            snare = new Noise(rate, 0.002f, 0.11f);
            hat = new Noise(rate, 0.001f, 0.03f);
        }

        public void SetLayerTarget(int i, float v, bool immediate)
        {
            layerTarget[i] = v;
            if (immediate) layerGain[i] = v;
        }

        public void TriggerStinger() { stingerRequest++; }
        public void TriggerPulse() { pulseRequest++; }

        private float Noise01()
        {
            rng ^= rng << 13; rng ^= rng >> 17; rng ^= rng << 5;   // xorshift
            return (rng & 0xFFFFFF) / 8388608f - 1f;
        }

        public void Read(float[] data)
        {
            float invRate = 1f / rate;
            float layerStep = invRate;                              // 1 s fade
            float masterCoef = 1f - Mathf.Exp(-invRate / 0.08f);    // ~80 ms smoothing: no pops on volume / mute
            float intensityNow = Intensity;
            if (stingerRequest != stingerSeen) { stingerSeen = stingerRequest; stingerPos = 0; }
            if (pulseRequest != pulseSeen) { pulseSeen = pulseRequest; pulse.Trigger(55f, 0.55f); }

            for (int n = 0; n < data.Length; n++)
            {
                int pos = (int)(sample % loopSamples);
                int beatIdx = pos / beat;
                int inBeat = pos - beatIdx * beat;
                int bar = beatIdx >> 2;
                int beatInBar = beatIdx & 3;
                int step = pos / sixteenth;                         // 0..63 (the last few samples may give 64)
                if (step > 63) step = 63;
                int inStep = pos - step * sixteenth;
                int stepInBar = step & 15;
                bool onStep = inStep == 0;

                for (int i = 0; i < 5; i++)
                {
                    float d = layerTarget[i] - layerGain[i];
                    layerGain[i] += d > layerStep ? layerStep : d < -layerStep ? -layerStep : d;
                }

                // ---- triggers
                if (onStep)
                {
                    if ((step & 3) == 0)
                    {
                        bass.Trigger(BassRoots[bar], beatInBar == 0 ? 1f : 0.7f);
                        if (beatInBar == 0 || beatInBar == 2) kick.Trigger(45f, 1f);
                        if (beatInBar == 1 || beatInBar == 3) snare.Trigger(0.6f);
                    }
                    if ((step & 1) == 0) hat.Trigger((step & 3) == 0 ? 0.25f : 0.5f);
                    float[] chord = Chords[bar];
                    int ai = ArpPattern[stepInBar];
                    arpToggle ^= 1;
                    arp[arpToggle].Trigger(chord[ai] * 2f, 0.8f);
                    int note = Phrase[bar][stepInBar];
                    if (note >= 0) { leadToggle ^= 1; lead[leadToggle].Trigger(LeadScale[note], 1f); }
                }

                // ---- layer 0: pad (four chords, Hann cross-fade, wraps around the loop)
                float padSum = 0f;
                float posBars = pos / (float)(beat * 4);
                for (int k = 0; k < 4; k++)
                {
                    float dist = posBars - (k + 0.5f);
                    if (dist < -2f) dist += 4f; else if (dist >= 2f) dist -= 4f;
                    bool active = dist > -1f && dist < 1f;
                    float w = active ? 0.5f + 0.5f * Mathf.Cos(Mathf.PI * dist) : 0f;
                    for (int j = 0; j < 3; j++)
                    {
                        for (int dt = 0; dt < 2; dt++)
                        {
                            int pi = (k * 3 + j) * 2 + dt;
                            double f = Chords[k][j] * (dt == 0 ? 0.998 : 1.002);
                            double ph = padPhase[pi] + f / rate;
                            ph -= Math.Floor(ph);
                            padPhase[pi] = ph;
                            if (active) padSum += w * Mathf.Sin((float)(ph * 2.0 * Math.PI)) * 0.045f;
                        }
                    }
                }

                vibPhase += 5.5f * invRate; if (vibPhase > 1f) vibPhase -= 1f;
                float vib = Mathf.Sin(vibPhase * 2f * Mathf.PI);

                float bassOut = bass.Next(1f) * 0.34f;
                float arpOut = (arp[0].Next(1f) + arp[1].Next(1f)) * 0.07f;
                float percOut = kick.Next(1f) * 0.42f + snare.Next(Noise01()) * 0.10f + hat.Next(Noise01()) * 0.045f;
                float leadOut = (lead[0].Next(vib) + lead[1].Next(vib)) * 0.10f;

                float mix = padSum * layerGain[0] + bassOut * layerGain[1] + arpOut * layerGain[2]
                          + percOut * layerGain[3] + leadOut * layerGain[4];

                // ---- tempo-synced lift: the filter opens and the level swells with the combo, pumping on every beat
                float beatPulse = Mathf.Exp(-inBeat * invRate / 0.18f);
                if ((lpCounter++ & 15) == 0)
                {
                    float fc = 1200f * Mathf.Pow(8f, intensityNow) * (1f + 0.5f * intensityNow * beatPulse);
                    lpCoef = 1f - Mathf.Exp(-2f * Mathf.PI * fc * invRate);
                }
                lpState += (mix - lpState) * lpCoef;
                float lifted = lpState * (0.72f + 0.28f * intensityNow) * (1f + 0.15f * intensityNow * beatPulse);

                // ---- one-shots (post filter): stinger and the lure-taken pulse
                float oneShots = 0f;
                if (stingerPos >= 0)
                {
                    if (stingerPos % stingerSpacing == 0)
                    {
                        int ni = stingerPos / stingerSpacing;
                        if (ni < sting.Length) sting[ni].Trigger(StingerNotes[ni], 0.9f);
                        else if (ni > sting.Length + 8) stingerPos = -2;
                    }
                    if (stingerPos >= 0) stingerPos++;
                }
                for (int i = 0; i < sting.Length; i++) oneShots += sting[i].Next(1f) * 0.12f;
                oneShots += pulse.Next(1f) * 0.30f;

                master += (MasterTarget - master) * masterCoef;
                sfxCur += (SfxGain - sfxCur) * masterCoef;
                float o = (lifted * master + oneShots * sfxCur) * 0.9f;   // stingers and pulses are SFX, not music
                data[n] = (float)Math.Tanh(o);
                sample++;
            }
        }
    }

    /// <summary>Plucked / sustained voice with a click-free envelope (attacks ramp from the current level).</summary>
    private sealed class Voice
    {
        public float SweepHz, SweepSeconds, Vibrato;
        private readonly float invRate, attackSamples, decay, harmonic;
        private float freq, peak, env;
        private double phase;
        private int age = int.MaxValue / 2;

        public Voice(int rate, float attackSeconds, float decaySeconds, float harmonic2)
        {
            invRate = 1f / rate;
            attackSamples = Mathf.Max(1f, attackSeconds * rate);
            decay = Mathf.Exp(-1f / (decaySeconds * rate));
            harmonic = harmonic2;
        }

        public void Trigger(float hz, float level) { freq = hz; peak = level; age = 0; }

        public float Next(float lfo)
        {
            if (age < attackSamples) env += (peak - env) / (attackSamples - age);
            else env *= decay;
            if (age < int.MaxValue / 2) age++;
            if (env < 0.0001f) return 0f;
            float f = freq;
            if (SweepHz > 0f) f += SweepHz * Mathf.Exp(-age * invRate / SweepSeconds);
            if (Vibrato > 0f) f *= 1f + Vibrato * lfo;
            phase += f * invRate;
            phase -= Math.Floor(phase);
            float p = (float)(phase * 2.0 * Math.PI);
            float s = Mathf.Sin(p);
            if (harmonic > 0f) s += harmonic * Mathf.Sin(2f * p);
            return s * env;
        }
    }

    /// <summary>Noise burst (snare / hat) with a high-passed colour and a click-free envelope.</summary>
    private sealed class Noise
    {
        private readonly float attackSamples, decay;
        private float peak, env, lp;
        private int age = int.MaxValue / 2;

        public Noise(int rate, float attackSeconds, float decaySeconds)
        {
            attackSamples = Mathf.Max(1f, attackSeconds * rate);
            decay = Mathf.Exp(-1f / (decaySeconds * rate));
        }

        public void Trigger(float level) { peak = level; age = 0; }

        public float Next(float noise)
        {
            if (age < attackSamples) env += (peak - env) / (attackSamples - age);
            else env *= decay;
            if (age < int.MaxValue / 2) age++;
            lp += (noise - lp) * 0.25f;
            return (noise - lp) * env;
        }
    }
}
