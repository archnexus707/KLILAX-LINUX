using System;
using System.Collections.Generic;
using System.Linq;
using KlilaxPlayer.Audio;
using KlilaxPlayer.Models;

namespace KlilaxPlayer.Services;

/// <summary>
/// A KLILAX mood: a preset of effects + keyword/BPM matching to build a
/// shuffled queue from the local library. Data ported directly from the spec.
/// </summary>
public sealed record MoodDef(
    string Id,
    string Title,
    string Subtitle,
    string[] Keywords,
    int? BpmLow,
    int? BpmHigh,
    Action<EffectChain> Apply);

public static class MoodsService
{
    public static readonly MoodDef[] All =
    {
        new("chill", "CHILL", "Slowed + Plate Reverb",
            new [] {"chill","lofi","lo-fi","slowed","slow down","slowed down","calm","acoustic","mellow","rainy","sunset","cozy"},
            null, 92,
            c => { c.CurrentSpeed = EffectChain.Speed.Slowed; c.Reverb.SetRoom(FreeverbSampleProvider.Room.Plate); c.Reverb.Enabled = true; c.Panner.Enabled = false; }),

        new("sad", "SAD", "Slowed + Hall Reverb",
            new [] {"sad","cry","heartbreak","heartbroken","broken","lonely","alone","goodbye","without you","tears","numb","hurts","sorry","empty"},
            null, null,
            c => { c.CurrentSpeed = EffectChain.Speed.Slowed; c.Reverb.SetRoom(FreeverbSampleProvider.Room.Hall); c.Reverb.Enabled = true; c.Panner.Enabled = false; }),

        new("hype", "HYPE", "Nightcore Energy",
            new [] {"nightcore","sped up","sped-up","remix","party","banger","anthem","turn up","club mix","hype","wild"},
            124, null,
            c => { c.CurrentSpeed = EffectChain.Speed.Nightcore; c.Reverb.Enabled = false; c.Panner.Enabled = false; }),

        new("dreamy", "DREAMY", "8D + Hall Reverb",
            new [] {"8d","dream","ethereal","cosmic","ambient","floating","celestial","aurora","reverb","slowed reverb"},
            null, null,
            c => { c.CurrentSpeed = EffectChain.Speed.Normal; c.Panner.Enabled = true; c.Panner.Speed = PannerSampleProvider.PanSpeed.Med; c.Reverb.SetRoom(FreeverbSampleProvider.Room.Hall); c.Reverb.Enabled = true; }),

        new("love", "LOVE", "Warm Room Reverb",
            new [] {"love","in love","heartfelt","romance","valentine","crush","sweetheart","darling","adore","falling for"},
            null, null,
            c => { c.CurrentSpeed = EffectChain.Speed.Slowed; c.Reverb.SetRoom(FreeverbSampleProvider.Room.Room); c.Reverb.Enabled = true; c.Panner.Enabled = false; }),

        new("nightdrive", "NIGHT DRIVE", "8D fast + Slowed + Plate",
            new [] {"phonk","drift","midnight","night drive","neon","tokyo","cruise","highway","memory"},
            null, null,
            c => { c.CurrentSpeed = EffectChain.Speed.Slowed; c.Panner.Enabled = true; c.Panner.Speed = PannerSampleProvider.PanSpeed.NightDrive; c.Reverb.SetRoom(FreeverbSampleProvider.Room.Plate); c.Reverb.Enabled = true; }),

        new("workout", "WORKOUT", "Fast Nightcore",
            new [] {"workout","gym","beast mode","hardstyle","aggressive","rage","adrenaline","phonk","hard"},
            128, null,
            c => { c.CurrentSpeed = EffectChain.Speed.Nightcore; c.Panner.Enabled = false; c.Reverb.Enabled = false; }),

        new("focus", "FOCUS", "Clean Room Reverb",
            new [] {"lofi","lo-fi","study","instrumental","piano","ambient","focus","beats to","concentration","deep work"},
            null, null,
            c => { c.CurrentSpeed = EffectChain.Speed.Normal; c.Panner.Enabled = false; c.Reverb.SetRoom(FreeverbSampleProvider.Room.Room); c.Reverb.Enabled = true; }),
    };

    /// <summary>
    /// Pick tracks that match a mood's keywords or BPM window. Falls back to the
    /// whole library if fewer than 3 matches (per spec).
    /// </summary>
    public static IReadOnlyList<Track> BuildQueue(MoodDef mood, IReadOnlyList<Track> library)
    {
        var matches = new List<Track>();
        foreach (var t in library)
        {
            bool kw = mood.Keywords.Any(k =>
                (!string.IsNullOrEmpty(t.Title) && t.Title.Contains(k, StringComparison.OrdinalIgnoreCase)) ||
                (!string.IsNullOrEmpty(t.Artist) && t.Artist.Contains(k, StringComparison.OrdinalIgnoreCase)));
            bool bpmOk = t.Bpm.HasValue &&
                (!mood.BpmLow.HasValue  || t.Bpm.Value >= mood.BpmLow.Value) &&
                (!mood.BpmHigh.HasValue || t.Bpm.Value <= mood.BpmHigh.Value) &&
                (mood.BpmLow.HasValue || mood.BpmHigh.HasValue);
            if (kw || bpmOk) matches.Add(t);
        }
        if (matches.Count < 3) matches = library.ToList();
        var rng = new Random();
        return matches.OrderBy(_ => rng.Next()).ToArray();
    }

    /// <summary>Reset every effect to a clean state (used by DEFAULT card).</summary>
    public static void Clear(EffectChain c)
    {
        c.CurrentSpeed = EffectChain.Speed.Normal;
        c.Panner.Enabled = false;
        c.Reverb.Enabled = false;
    }
}
