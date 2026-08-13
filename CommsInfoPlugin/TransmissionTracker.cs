using System;
using System.Collections.Generic;
using System.Linq;
using vatsys;

namespace CommsInfoPlugin;

/// <summary>
/// Tracks who is currently transmitting - possibly several people across different monitored
/// frequencies at once - plus a rolling history of recent transmissions. Owned by the plugin
/// itself (not the window) and started as soon as the plugin loads, so this is already
/// populated the first time a controller opens CommsInfoWindow, rather than only starting to
/// record from whenever the window happens to first be shown.
/// </summary>
public sealed class TransmissionTracker
{
    // Slot 0 is the most recent transmission (mirrors MostRecent); 1..5 are the "recent" ones.
    const int HistoryCapacity = 6;

    readonly Dictionary<VSCSFrequency, string[]> _lastKnownPerFrequency = new();
    readonly HashSet<VSCSFrequency> _liveFrequencies = [];
    readonly List<(string Callsign, uint Frequency)> _history = [];

    (string Callsigns, uint Frequency)? _mostRecent;

    public event EventHandler? Updated;

    public TransmissionTracker()
    {
        Audio.VSCSFrequenciesChanged += (_, _) => SubscribeToFrequencies();
        SubscribeToFrequencies();
    }

    /// <summary>Everyone actively transmitting right now, grouped by frequency.</summary>
    /// <remarks>
    /// Filtered to currently-primed (Receive) frequencies as a safety net: VSCSFrequency.Receive's
    /// setter clears its internal "receiving" flag directly when unprimed instead of going through
    /// the Receiving property, so ReceivingChanged never fires for that transition and a frequency
    /// closed mid-transmission would otherwise be stuck showing as still transmitting forever.
    /// </remarks>
    public IReadOnlyList<(uint Frequency, string[] Callsigns)> LiveTransmissions =>
        _liveFrequencies
            .Where(freq => freq.Receive)
            .Select(freq => (freq.Frequency, _lastKnownPerFrequency[freq]))
            .ToArray();

    /// <summary>
    /// Whoever was transmitting most recently: still-live if someone is, otherwise whoever
    /// was the last to stop (the most recent stop-transmitting event always overwrites this,
    /// so it naturally lands on the last one to release their PTT). Null only if nobody has
    /// transmitted since the plugin loaded.
    /// </summary>
    public (string Callsigns, uint Frequency)? MostRecent => _mostRecent;

    /// <summary>Up to <paramref name="count"/> transmissions preceding <see cref="MostRecent"/>.</summary>
    public IReadOnlyList<(string Callsign, uint Frequency)> GetRecentHistory(int count) =>
        _history.Skip(1).Take(count).ToArray();

    void SubscribeToFrequencies()
    {
        // VSCSFrequenciesChanged fires whenever frequencies are added/removed, so
        // re-subscribing from scratch each time avoids missing new ones and duplicate
        // handlers on ones we already know about.
        foreach (var freq in Audio.VSCSFrequencies.ToList())
        {
            freq.ReceivingChanged -= Freq_ReceivingChanged;
            freq.ReceivingChanged += Freq_ReceivingChanged;
            freq.ReceiveChanged -= Freq_ReceiveChanged;
            freq.ReceiveChanged += Freq_ReceiveChanged;
        }
    }

    void Freq_ReceiveChanged(object? sender, EventArgs e)
    {
        // Unpriming a frequency doesn't raise ReceivingChanged (see LiveTransmissions remarks),
        // so a frequency closed mid-transmission needs to be dropped here instead.
        if (sender is VSCSFrequency { Receive: false } freq && _liveFrequencies.Remove(freq))
            Updated?.Invoke(this, EventArgs.Empty);
    }

    void Freq_ReceivingChanged(object? sender, EventArgs e)
    {
        if (sender is not VSCSFrequency freq || !freq.Receive)
            return;

        var callsigns = freq.ReceivingCallsigns.Where(c => !string.IsNullOrWhiteSpace(c)).ToArray();

        // Only callsigns not already live on this frequency are newly-starting transmissions;
        // a callsign that was already live is just this event re-firing mid-transmission. This
        // distinction is what lets the same pilot calling back-to-back (release, then press PTT
        // again) show up as separate history entries, while a single ongoing transmission that
        // re-fires this event doesn't get recorded twice.
        var previouslyLive = _liveFrequencies.Contains(freq)
            ? _lastKnownPerFrequency[freq]
            : [];

        if (callsigns.Length > 0)
        {
            _lastKnownPerFrequency[freq] = callsigns;
            _liveFrequencies.Add(freq);

            foreach (var callsign in callsigns.Except(previouslyLive))
                RecordHistory(callsign, freq.Frequency);
        }
        else
        {
            _liveFrequencies.Remove(freq);
        }

        // This frequency's last known callsigns become the most recent transmission whether
        // this event was a start or a stop - so once every frequency goes quiet, whichever
        // one's stop event fired last is what's remembered.
        if (_lastKnownPerFrequency.TryGetValue(freq, out var lastKnown) && lastKnown.Length > 0)
            _mostRecent = (string.Join(" ", lastKnown), freq.Frequency);

        Updated?.Invoke(this, EventArgs.Empty);
    }

    void RecordHistory(string callsign, uint frequency)
    {
        _history.Insert(0, (callsign, frequency));
        if (_history.Count > HistoryCapacity)
            _history.RemoveAt(_history.Count - 1);
    }
}
