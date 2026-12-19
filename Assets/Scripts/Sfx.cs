using UnityEngine;

// Placeholder sounds generated in code (no audio files, so the WebGL build stays small).
public static class Sfx
{
    const int SR = 44100;
    // Semitones above C for the 8 slots: 1, b2, 3, 4, 5, b6, b7, high 1
    static readonly int[] Semitones = { 0, 1, 4, 5, 7, 8, 10, 12 };

    static AudioClip Make(string name, float seconds, System.Func<float, float> f)
    {
        int n = Mathf.CeilToInt(SR * seconds);
        var d = new float[n];
        for (int i = 0; i < n; i++) d[i] = Mathf.Clamp(f(i / (float)SR), -1f, 1f);
        var c = AudioClip.Create(name, n, 1, SR, false);
        c.SetData(d, 0);
        return c;
    }

    // Punchy plucked note: fast attack, a click, a few harmonics, quick decay.
    public static AudioClip Note(int slot)
    {
        float f = 261.63f * Mathf.Pow(2f, Semitones[slot] / 12f);
        var rng = new System.Random(slot + 1);
        return Make("note" + slot, 0.32f, t =>
        {
            float env = Mathf.Exp(-t * 8f) * Mathf.Min(1f, t * 600f);
            float v = Mathf.Sin(2f * Mathf.PI * f * t)
                    + 0.45f * Mathf.Sin(2f * Mathf.PI * f * 2f * t) * Mathf.Exp(-t * 14f)
                    + 0.2f * Mathf.Sin(2f * Mathf.PI * f * 3f * t) * Mathf.Exp(-t * 20f);
            float click = ((float)rng.NextDouble() * 2f - 1f) * Mathf.Exp(-t * 150f) * 0.5f;
            return (v * env + click) * 0.45f;
        });
    }

    public static AudioClip Kaching()
    {
        return Make("kaching", 0.7f, t =>
        {
            float a = Mathf.Sin(2f * Mathf.PI * 1318f * t) * Mathf.Exp(-t * 7f);
            float t2 = t - 0.09f;
            float b = t2 > 0 ? Mathf.Sin(2f * Mathf.PI * 1760f * t2) * Mathf.Exp(-t2 * 6f) : 0f;
            float c = t2 > 0 ? Mathf.Sin(2f * Mathf.PI * 2637f * t2) * Mathf.Exp(-t2 * 10f) * 0.4f : 0f;
            return (a * 0.6f + b * 0.6f + c) * 0.5f;
        });
    }

    public static AudioClip Crumple()
    {
        var rng = new System.Random(7);
        float amp = 0f; int last = -1;
        return Make("crumple", 0.4f, t =>
        {
            int chunk = (int)(t / 0.012f);
            if (chunk != last) { last = chunk; amp = (float)rng.NextDouble(); amp = amp * amp; }
            float n = (float)rng.NextDouble() * 2f - 1f;
            return n * amp * Mathf.Exp(-t * 5f) * 0.6f;
        });
    }

    public static AudioClip Buzz()
    {
        return Make("buzz", 0.22f, t =>
        {
            float sq = Mathf.Sign(Mathf.Sin(2f * Mathf.PI * 110f * t));
            return sq * Mathf.Exp(-t * 9f) * 0.25f;
        });
    }

    // Clock tick: a short, dry wooden click. Two pitches, so alternating them gives tick / tock.
    public static AudioClip Tick(bool tock)
    {
        float f = tock ? 780f : 1040f;
        var rng = new System.Random(tock ? 21 : 22);
        return Make(tock ? "tock" : "tick", 0.09f, t =>
        {
            float env = Mathf.Exp(-t * 70f) * Mathf.Min(1f, t * 2000f);
            float body = Mathf.Sin(2f * Mathf.PI * f * t) + 0.5f * Mathf.Sin(2f * Mathf.PI * f * 2.7f * t);
            float click = ((float)rng.NextDouble() * 2f - 1f) * Mathf.Exp(-t * 400f);
            return (body * 0.5f + click * 0.6f) * env * 0.8f;
        });
    }

    public static AudioClip Blip()
    {
        return Make("blip", 0.08f, t => Mathf.Sin(2f * Mathf.PI * 880f * t) * Mathf.Exp(-t * 40f) * 0.3f);
    }

    public static AudioClip Fanfare()
    {
        float[] notes = { 523.25f, 659.25f, 783.99f, 1046.5f };
        return Make("fanfare", 0.8f, t =>
        {
            int idx = Mathf.Min(3, (int)(t / 0.13f));
            float lt = t - idx * 0.13f;
            return Mathf.Sin(2f * Mathf.PI * notes[idx] * t) * Mathf.Exp(-lt * 6f) * 0.35f;
        });
    }
}
