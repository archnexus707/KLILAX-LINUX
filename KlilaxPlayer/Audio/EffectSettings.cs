using System;

namespace KlilaxPlayer.Audio;

/// <summary>
/// A chain-independent snapshot of every user-facing effect. PlayerService keeps
/// one instance alive across track changes: captured from the outgoing chain and
/// re-applied to each new one, so 8D/speed/reverb/EQ survive queue auto-advance.
/// Also the write target for effect UI when nothing is playing yet.
/// </summary>
public sealed class EffectSettings
{
    public EffectChain.Speed Speed { get; set; } = EffectChain.Speed.Normal;
    public bool EightD { get; set; }
    public PannerSampleProvider.PanSpeed PanSpeed { get; set; } = PannerSampleProvider.PanSpeed.Med;
    public bool ReverbOn { get; set; }
    public FreeverbSampleProvider.Room ReverbRoom { get; set; } = FreeverbSampleProvider.Room.Plate;
    public float[] EqBands { get; } = new float[10];
    public float BassBoostDb { get; set; }

    public void CaptureFrom(EffectChain c)
    {
        Speed = c.CurrentSpeed;
        EightD = c.Panner.Enabled;
        PanSpeed = c.Panner.Speed;
        ReverbOn = c.Reverb.Enabled;
        ReverbRoom = c.Reverb.CurrentRoom;
        var gains = c.Eq.BandGains;
        Array.Copy(gains, EqBands, Math.Min(gains.Length, EqBands.Length));
        BassBoostDb = c.Eq.BassBoostDb;
    }

    public void ApplyTo(EffectChain c)
    {
        c.CurrentSpeed = Speed;
        c.Panner.Enabled = EightD;
        c.Panner.Speed = PanSpeed;
        c.Reverb.SetRoom(ReverbRoom);
        c.Reverb.Enabled = ReverbOn;
        for (int b = 0; b < EqBands.Length; b++) c.Eq.SetBand(b, EqBands[b]);
        c.Eq.SetBassBoost(BassBoostDb);
    }
}
