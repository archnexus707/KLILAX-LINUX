using System;
using NAudio.Wave;

namespace KlilaxPlayer.Audio;

/// <summary>
/// A Freeverb-style reverb implemented as parallel comb filters plus series
/// allpass, applied to a stereo float stream. Four room presets: Plate, Hall,
/// Room, Cave — parameters chosen to match the spec.
/// </summary>
public sealed class FreeverbSampleProvider : ISampleProvider
{
    public enum Room { Plate, Hall, Room, Cave }

    // Freeverb classic tuning (44.1kHz reference)
    private static readonly int[] CombTunings   = { 1116, 1188, 1277, 1356, 1422, 1491, 1557, 1617 };
    private static readonly int[] AllpassTunings = { 556, 441, 341, 225 };
    private const int StereoSpread = 23;

    private readonly ISampleProvider _source;
    private readonly int _sampleRate;

    // Single reference swapped atomically so the audio thread never sees a
    // half-built filter set when SetRoom is called mid-playback from the UI.
    private volatile RoomState _state = null!;

    public bool Enabled { get; set; }
    public Room CurrentRoom { get; private set; } = Room.Plate;

    public FreeverbSampleProvider(ISampleProvider source)
    {
        if (source.WaveFormat.Channels != 2)
            throw new ArgumentException("FreeverbSampleProvider requires a stereo input.");
        _source = source;
        _sampleRate = source.WaveFormat.SampleRate;
        SetRoom(Room.Plate);
    }

    public WaveFormat WaveFormat => _source.WaveFormat;

    public void SetRoom(Room room)
    {
        CurrentRoom = room;
        (float roomSize, float damping, float wet, float width) = room switch
        {
            Room.Plate => (0.55f, 0.35f, 0.28f, 1.0f),
            Room.Hall  => (0.88f, 0.25f, 0.35f, 1.0f),
            Room.Room  => (0.45f, 0.50f, 0.22f, 0.9f),
            Room.Cave  => (0.92f, 0.65f, 0.40f, 1.0f),
            _ => (0.55f, 0.35f, 0.28f, 1.0f)
        };
        float feedback = 0.28f + roomSize * 0.7f; // 0.28..0.98

        double srScale = _sampleRate / 44100.0;

        var combsL = new CombFilter[CombTunings.Length];
        var combsR = new CombFilter[CombTunings.Length];
        for (int i = 0; i < CombTunings.Length; i++)
        {
            int lSize = (int)(CombTunings[i] * srScale);
            int rSize = (int)((CombTunings[i] + StereoSpread) * srScale);
            combsL[i] = new CombFilter(lSize) { Feedback = feedback, Damp = damping };
            combsR[i] = new CombFilter(rSize) { Feedback = feedback, Damp = damping };
        }

        var apL = new AllpassFilter[AllpassTunings.Length];
        var apR = new AllpassFilter[AllpassTunings.Length];
        for (int i = 0; i < AllpassTunings.Length; i++)
        {
            int lSize = (int)(AllpassTunings[i] * srScale);
            int rSize = (int)((AllpassTunings[i] + StereoSpread) * srScale);
            apL[i] = new AllpassFilter(lSize);
            apR[i] = new AllpassFilter(rSize);
        }

        _state = new RoomState(combsL, combsR, apL, apR, wet, width);
    }

    public int Read(float[] buffer, int offset, int count)
    {
        int samplesRead = _source.Read(buffer, offset, count);
        if (!Enabled) return samplesRead;

        var st = _state; // one snapshot for the whole buffer
        float wet1 = st.Wet * (st.Width / 2f + 0.5f);
        float wet2 = st.Wet * ((1f - st.Width) / 2f);
        float dry = 1f - st.Wet;

        int usable = samplesRead - (samplesRead % 2);
        for (int i = 0; i < usable; i += 2)
        {
            float dryL = buffer[offset + i];
            float dryR = buffer[offset + i + 1];
            float input = (dryL + dryR) * 0.5f;

            float outL = 0f, outR = 0f;
            for (int c = 0; c < st.CombsL.Length; c++)
            {
                outL += st.CombsL[c].Process(input);
                outR += st.CombsR[c].Process(input);
            }
            for (int c = 0; c < st.ApL.Length; c++)
            {
                outL = st.ApL[c].Process(outL);
                outR = st.ApR[c].Process(outR);
            }

            buffer[offset + i]     = outL * wet1 + outR * wet2 + dryL * dry;
            buffer[offset + i + 1] = outR * wet1 + outL * wet2 + dryR * dry;
        }
        return samplesRead;
    }

    // ----- inner types -----
    private sealed class RoomState
    {
        public readonly CombFilter[] CombsL;
        public readonly CombFilter[] CombsR;
        public readonly AllpassFilter[] ApL;
        public readonly AllpassFilter[] ApR;
        public readonly float Wet;
        public readonly float Width;
        public RoomState(CombFilter[] combsL, CombFilter[] combsR, AllpassFilter[] apL, AllpassFilter[] apR, float wet, float width)
        {
            CombsL = combsL; CombsR = combsR; ApL = apL; ApR = apR; Wet = wet; Width = width;
        }
    }

    private sealed class CombFilter
    {
        private readonly float[] _buf;
        private int _idx;
        private float _filterStore;

        public float Feedback { get; set; }
        public float Damp { get; set; }
        public CombFilter(int size) { _buf = new float[size]; }

        public float Process(float input)
        {
            float output = _buf[_idx];
            _filterStore = output * (1 - Damp) + _filterStore * Damp;
            _buf[_idx] = input + _filterStore * Feedback;
            _idx = (_idx + 1) % _buf.Length;
            return output;
        }
    }

    private sealed class AllpassFilter
    {
        private readonly float[] _buf;
        private int _idx;
        private const float G = 0.5f;

        public AllpassFilter(int size) { _buf = new float[size]; }

        public float Process(float input)
        {
            float bufOut = _buf[_idx];
            float output = -input + bufOut;
            _buf[_idx] = input + bufOut * G;
            _idx = (_idx + 1) % _buf.Length;
            return output;
        }
    }
}
