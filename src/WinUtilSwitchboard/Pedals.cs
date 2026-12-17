using NAudio.Wave;
using NAudio.Wave.SampleProviders;

namespace WinUtilSwitchboard;

sealed class VolumePedal : Node
{
    public VolumePedal() { Id = "pedal:volume"; Title = "Volume"; }
    public override string KnobText => $"{Value * 200:0}%";
    public override void Process(float[] input, float[] output)
    {
        float g = Value * 2;
        for (int i = 0; i < input.Length; i++) output[i] = input[i] * g;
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
