using System;
using System.Collections.Generic;
using System.Linq;
using KlilaxPlayer.Models;

namespace KlilaxPlayer.Services;

public enum RepeatMode { Off, All, One }

public sealed class QueueService
{
    private readonly List<Track> _order = new();
    private readonly List<Track> _original = new(); // pre-shuffle order, restored when shuffle turns off
    private int _index = -1;
    private readonly Random _rng = new();

    public event Action? Changed;

    public bool Shuffle { get; set; }
    public RepeatMode Repeat { get; set; } = RepeatMode.Off;

    public QueueService()
    {
        Shuffle = ServiceHost.Settings.Shuffle;
        if (Enum.TryParse<RepeatMode>(ServiceHost.Settings.RepeatMode, out var r)) Repeat = r;
    }

    private void PersistModes()
    {
        ServiceHost.Settings.Shuffle = Shuffle;
        ServiceHost.Settings.RepeatMode = Repeat.ToString();
        ServiceHost.Settings.Save();
    }

    public IReadOnlyList<Track> Items => _order;
    public int CurrentIndex => _index;
    public Track? Current => (_index >= 0 && _index < _order.Count) ? _order[_index] : null;

    public void SetQueue(IEnumerable<Track> tracks, Track? startWith = null)
    {
        _order.Clear();
        _order.AddRange(tracks);
        _original.Clear();
        _original.AddRange(_order);
        if (Shuffle) ShuffleOrder(startWith);
        else _index = startWith == null ? 0 : Math.Max(0, _order.FindIndex(t => t.Id == startWith.Id));
        Changed?.Invoke();
    }

    public void ShuffleOrder(Track? keepFirst = null)
    {
        for (int i = _order.Count - 1; i > 0; i--)
        {
            int j = _rng.Next(i + 1);
            (_order[i], _order[j]) = (_order[j], _order[i]);
        }
        if (keepFirst != null)
        {
            int idx = _order.FindIndex(t => t.Id == keepFirst.Id);
            if (idx > 0) (_order[0], _order[idx]) = (_order[idx], _order[0]);
        }
        _index = 0;
        Changed?.Invoke();
    }

    /// <summary>Advance the queue. Repeat-One only holds for auto-advance —
    /// an explicit Next press (userInitiated) always moves on.</summary>
    public Track? Next(bool userInitiated = false)
    {
        if (_order.Count == 0) return null;
        if (!userInitiated && Repeat == RepeatMode.One && _index >= 0 && _index < _order.Count) return _order[_index];
        _index++;
        if (_index >= _order.Count)
        {
            if (Repeat == RepeatMode.All) _index = 0;
            else { _index = _order.Count - 1; return null; }
        }
        Changed?.Invoke();
        return _order[_index];
    }

    public Track? Previous()
    {
        if (_order.Count == 0) return null;
        _index--;
        if (_index < 0)
        {
            _index = 0;
            if (Repeat == RepeatMode.All) _index = _order.Count - 1;
        }
        Changed?.Invoke();
        return _order[_index];
    }

    public void MoveTo(int newIndex)
    {
        if (newIndex < 0 || newIndex >= _order.Count) return;
        _index = newIndex;
        Changed?.Invoke();
    }

    public void RemoveAt(int idx)
    {
        if (idx < 0 || idx >= _order.Count) return;
        _order.RemoveAt(idx);
        if (idx < _index) _index--;
        if (_index >= _order.Count) _index = _order.Count - 1;
        Changed?.Invoke();
    }

    public void ToggleShuffle()
    {
        Shuffle = !Shuffle;
        var keep = Current;
        if (Shuffle) ShuffleOrder(keep);
        else
        {
            // Restore the original order, keeping the playing track current.
            _order.Clear();
            _order.AddRange(_original);
            _index = keep == null ? 0 : Math.Max(0, _order.FindIndex(t => t.Id == keep.Id));
            Changed?.Invoke();
        }
        PersistModes();
    }

    public void CycleRepeat()
    {
        Repeat = Repeat switch
        {
            RepeatMode.Off => RepeatMode.All,
            RepeatMode.All => RepeatMode.One,
            _ => RepeatMode.Off
        };
        Changed?.Invoke();
        PersistModes();
    }
}
