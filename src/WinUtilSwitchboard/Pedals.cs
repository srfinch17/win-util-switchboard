using NAudio.Wave;
using NAudio.Wave.SampleProviders;

namespace WinUtilSwitchboard;

sealed class VolumePedal : Node
{
    public VolumePedal() { Id = "pedal:volume"; Title = "Volume"; }
    public override string KnobText => $"{Value * 200:0}%";
    float last = -1;
    public override void Process(float[] input, float[] output)
    {
        // A turn of the knob is spread over the block (10 ms): a jump in loudness between two samples is a click.
        float g = Value * 2, from = last < 0 ? g : last, step = (g - from) / Engine.BlockFrames;
        last = g;
        for (int i = 0; i < input.Length; i++) output[i] = input[i] * (from + step * (i / 2 + 1));
    }
}

/// <summary>The voice changer: shifts pitch up to an octave down (monster) or up (chipmunk).</summary>
sealed class PitchPedal : Node
{
    sealed class Feed : ISampleProvider
    {
        public float[] Block = [];
        public WaveFormat WaveFormat => Audio.Format;
        public int Read(float[] buffer, int offset, int count) { Array.Copy(Block, 0, buffer, offset, count); return count; }
    }

    readonly Feed feed = new();
    readonly SmbPitchShiftingSampleProvider shifter;

    public PitchPedal()
    {
        Id = "pedal:pitch"; Title = "Voice changer"; Value = 0.8f;
        shifter = new SmbPitchShiftingSampleProvider(feed, 2048, 4, 1f);
    }

    float Semitones => MathF.Round(24 * (Value - 0.5f));
    public override string KnobText => $"{Semitones:+0;-0;0} semitones";

    public override void Process(float[] input, float[] output)
    {
        feed.Block = input;
        shifter.PitchFactor = MathF.Pow(2, Semitones / 12);
        shifter.Read(output, 0, output.Length);
    }
}

/// <summary>Multiplies the sound by a low hum, the classic "robot voice".</summary>
sealed class RobotPedal : Node
{
    double phase;
    public RobotPedal() { Id = "pedal:robot"; Title = "Robot"; Value = 0.2f; }
    float Hz => 30 + Value * 300;
    public override string KnobText => $"{Hz:0} Hz";
    public override void Process(float[] input, float[] output)
    {
        double step = 2 * Math.PI * Hz / Engine.Rate;
        for (int i = 0; i < input.Length; i += 2)
        {
            float m = (float)Math.Sin(phase);
            phase += step;
            output[i] = input[i] * m;
            output[i + 1] = input[i + 1] * m;
        }
        phase %= 2 * Math.PI;
    }
}

sealed class EchoPedal : Node
{
    readonly float[] line = new float[Engine.Rate * 2];   // one second, stereo
    int w;
    public EchoPedal() { Id = "pedal:echo"; Title = "Echo"; Value = 0.4f; }
    float Seconds => 0.05f + Value * 0.6f;
    public override string KnobText => $"{Seconds * 1000:0} ms";
    public override void Process(float[] input, float[] output)
    {
        int delay = (int)(Seconds * Engine.Rate) * 2;
        for (int i = 0; i < input.Length; i++)
        {
            float d = line[(w - delay + line.Length) % line.Length];
            output[i] = input[i] + d;
            line[w] = input[i] + d * 0.45f;
            w = (w + 1) % line.Length;
        }
    }
}

/// <summary>Turns the sound up until it flattens against the ceiling: the buzzing, broken-speaker sound of a fuzz box.</summary>
sealed class FuzzPedal : Node
{
    public FuzzPedal() { Id = "pedal:fuzz"; Title = "Fuzz"; Value = 0.4f; }
    public override string KnobText => $"drive {Value * 10:0.0}";
    public override void Process(float[] input, float[] output)
    {
        float drive = 1 + Value * 40;
        for (int i = 0; i < input.Length; i++) output[i] = MathF.Tanh(input[i] * drive) * 0.5f;   // 0.5: flattened sound is loud for its size
    }
}

/// <summary>Bends the pitch up and down a few times a second, like a warped record. The knob is how far it bends.</summary>
sealed class WobblePedal : Node
{
    readonly float[] line = new float[Engine.Rate / 10 * 2];   // a tenth of a second, stereo
    int w; double phase;
    public WobblePedal() { Id = "pedal:wobble"; Title = "Wobble"; Value = 0.5f; }
    public override string KnobText => $"depth {Value * 100:0}%";
    public override void Process(float[] input, float[] output)
    {
        int frames = line.Length / 2;
        double step = 2 * Math.PI * 5.5 / Engine.Rate;
        float depth = Value * 0.006f * Engine.Rate;   // up to 6 ms each way
        for (int i = 0; i < input.Length; i += 2)
        {
            line[w * 2] = input[i]; line[w * 2 + 1] = input[i + 1];
            double back = 0.008 * Engine.Rate + depth * (1 + Math.Sin(phase));   // always at least 8 ms behind
            phase += step;
            double at = w - back;
            int a = (int)Math.Floor(at); float f = (float)(at - a);
            int i0 = ((a % frames) + frames) % frames, i1 = (i0 + 1) % frames;
            output[i] = line[i0 * 2] * (1 - f) + line[i1 * 2] * f;
            output[i + 1] = line[i0 * 2 + 1] * (1 - f) + line[i1 * 2 + 1] * f;
            w = (w + 1) % frames;
        }
        phase %= 2 * Math.PI;
    }
}

/// <summary>Keeps only the middle of the sound and roughens it: a voice on an old telephone or a cheap radio.</summary>
sealed class PhonePedal : Node
{
    readonly float[] low = new float[2], high = new float[2];
    public PhonePedal() { Id = "pedal:phone"; Title = "Telephone"; Value = 0.4f; }
    public override string KnobText => $"crackle {Value * 10:0.0}";
    public override void Process(float[] input, float[] output)
    {
        // two one-pole filters: nothing below about 400 Hz, nothing above about 2800 Hz
        float kLow = 1 - MathF.Exp(-2 * MathF.PI * 400 / Engine.Rate), kHigh = 1 - MathF.Exp(-2 * MathF.PI * 2800 / Engine.Rate);
        float drive = 1 + Value * 12;
        for (int i = 0; i < input.Length; i++)
        {
            int ch = i & 1;
            low[ch] += kLow * (input[i] - low[ch]);
            high[ch] += kHigh * (input[i] - low[ch] - high[ch]);
            output[i] = MathF.Tanh(high[ch] * drive) * 0.7f;
        }
    }
}