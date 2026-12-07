using UnityEngine;

// effects belong to the practice room, not the shared combat system
public sealed class PracticeFeedback
{
    readonly ParticleSystem burst;
    readonly AudioClip confirm;
    readonly AudioClip bell;
    readonly AudioClip warning;
    readonly AudioClip countdown;
    readonly AudioSource countdownAudio;
    readonly AudioClip hit;
    readonly AudioClip heal;
    readonly Material particleMaterial;
    readonly Transform cueGem;
    readonly Transform room;
    readonly Renderer gemRenderer;
    float cueStart;
    Vector3 cuePosition;
    const float CueDuration = .32f;

    public PracticeFeedback(Transform parent)
    {
        room = parent;
        var effects = new GameObject("Practice feedback");
        effects.transform.SetParent(parent, false);
        effects.SetActive(false);
        burst = effects.AddComponent<ParticleSystem>();
        var main = burst.main;
        main.playOnAwake = false;
        main.loop = false;
        main.startLifetime = new ParticleSystem.MinMaxCurve(.18f, .35f);
        main.startSpeed = new ParticleSystem.MinMaxCurve(.6f, 1.6f);
        main.startSize = new ParticleSystem.MinMaxCurve(.025f, .055f);
        main.simulationSpace = ParticleSystemSimulationSpace.World;
        main.maxParticles = 48;
        var emission = burst.emission;
        emission.enabled = false;
        var shape = burst.shape;
        shape.shapeType = ParticleSystemShapeType.Sphere;
        shape.radius = .12f;
        var shader = Shader.Find("Universal Render Pipeline/Particles/Unlit");
        if (shader != null)
        {
            particleMaterial = new Material(shader);
            burst.GetComponent<ParticleSystemRenderer>().sharedMaterial = particleMaterial;
        }
        effects.SetActive(true);
        burst.Play();
        cueGem = GameObject.CreatePrimitive(PrimitiveType.Cube).transform;
        cueGem.name = "Practice cue";
        cueGem.SetParent(parent, false);
        cueGem.GetComponent<Collider>().enabled = false;
        gemRenderer = cueGem.GetComponent<Renderer>();
        gemRenderer.enabled = false;
        confirm = Tone("Practice confirm", 580, 820, .12f);
        bell = Resources.Load<AudioClip>("PracticeStations/TargetBayBell");
        warning = Tone("Practice warning", 310, 430, .23f);
        countdown = Tone("Survival countdown tick", 740, 760, .16f);
        countdownAudio = effects.AddComponent<AudioSource>();
        countdownAudio.playOnAwake = false;
        countdownAudio.spatialBlend = 0f;
        countdownAudio.volume = .75f;
        countdownAudio.clip = countdown;
        hit = Tone("Practice hit", 190, 90, .18f);
        heal = Tone("Practice heal", 450, 940, .32f);
    }

    public void Confirm(Vector3 point) => Play(confirm, point, new Color(.25f, .92f, .77f));
    public void RingBell(Vector3 point) => Play(bell != null ? bell : confirm, point, new Color(.25f, .92f, .77f));
    public void Warn(Vector3 point) => Play(warning, point, new Color(1f, .63f, .22f));
    public void Hit(Vector3 point) => Play(hit, point, new Color(1f, .34f, .3f));

    public void Heal(Vector3 point) => Play(heal, point, new Color(.35f, 1f, .62f));

    public void Countdown(int second)
    {
        countdownAudio.pitch = 1f + (PracticeTrialStats.CountdownStart - second) * .17f;
        countdownAudio.Play();
    }

    public void StopCountdown()
    {
        if (countdownAudio.isPlaying) countdownAudio.Stop();
    }


    void Play(AudioClip clip, Vector3 point, Color color)
    {
        burst.transform.position = point;
        burst.Emit(new ParticleSystem.EmitParams { startColor = color }, 16);
        var sound = new GameObject("Practice spatial cue");
        sound.transform.SetParent(room, false);
        sound.transform.position = point;
        var source = sound.AddComponent<AudioSource>();
        source.spatialBlend = 1f;
        source.rolloffMode = AudioRolloffMode.Linear;
        source.minDistance = 1.5f;
        source.maxDistance = 12f;
        source.dopplerLevel = 0f;
        source.volume = .42f;
        source.PlayOneShot(clip);
        Object.Destroy(sound, clip.length + .15f);
        cuePosition = point;
        cueStart = Time.time;
        var tint = new MaterialPropertyBlock();
        tint.SetColor("_BaseColor", color);
        gemRenderer.SetPropertyBlock(tint);
        gemRenderer.enabled = true;
    }

    public void Tick()
    {
        if (!gemRenderer.enabled) return;
        float t = (Time.time - cueStart) / CueDuration;
        if (t >= 1f)
        {
            gemRenderer.enabled = false;
            return;
        }
        float arc = Mathf.SmoothStep(0f, 1f, Mathf.Sin(t * Mathf.PI));
        cueGem.position = cuePosition + Vector3.up * (.18f + .30f * arc);
        cueGem.localScale = Vector3.one * (.02f + .11f * arc);
        cueGem.rotation = Quaternion.Euler(30f, t * 90f, 45f);
    }

    static AudioClip Tone(string name, float startHz, float endHz, float duration)
    {
        const int rate = 24000;
        var samples = new float[Mathf.CeilToInt(rate * duration)];
        float phase = 0;
        for (int i = 0; i < samples.Length; i++)
        {
            float t = i / (float)samples.Length;
            phase += 2f * Mathf.PI * Mathf.Lerp(startHz, endHz, t) / rate;
            float envelope = Mathf.Min(t * 14f, 1f) * (1f - t);
            samples[i] = Mathf.Sin(phase) * envelope * .45f;
        }
        var clip = AudioClip.Create(name, samples.Length, 1, rate, false);
        clip.SetData(samples, 0);
        return clip;
    }

    public void Dispose()
    {
        StopCountdown();
        Object.Destroy(confirm);
        Object.Destroy(warning);
        Object.Destroy(countdown);
        Object.Destroy(hit);
        Object.Destroy(heal);
        if (particleMaterial != null) Object.Destroy(particleMaterial);
        Object.Destroy(burst.gameObject);
        Object.Destroy(cueGem.gameObject);
    }
}
