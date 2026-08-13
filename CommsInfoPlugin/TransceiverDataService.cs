using System;
using System.Collections.Generic;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Threading.Tasks;
using Newtonsoft.Json;

namespace CommsInfoPlugin;

/// <summary>
/// Polls and caches VATSIM's public transceivers-data.json feed, which lists every connected
/// client's active AFV transceivers (i.e. the frequencies they have tuned/monitoring), keyed by
/// callsign. Refreshed on a fixed interval rather than per-request since it's a ~250KB+ feed
/// covering the whole network.
/// </summary>
public sealed class TransceiverDataService : IDisposable
{
    const string DataUrl = "https://data.vatsim.net/v3/transceivers-data.json";
    static readonly TimeSpan PollInterval = TimeSpan.FromSeconds(15);

    readonly HttpClient _httpClient = new();
    readonly System.Timers.Timer _timer;

    IReadOnlyDictionary<string, IReadOnlyList<uint>> _frequenciesByCallsign =
        new Dictionary<string, IReadOnlyList<uint>>();

    public event EventHandler? DataUpdated;

    public TransceiverDataService()
    {
        ServicePointManager.SecurityProtocol |= SecurityProtocolType.Tls12;

        _timer = new System.Timers.Timer(PollInterval.TotalMilliseconds) { AutoReset = true };
        _timer.Elapsed += (_, _) => _ = RefreshAsync();
        _timer.Start();

        _ = RefreshAsync();
    }

    public IReadOnlyList<uint> GetFrequencies(string callsign) =>
        _frequenciesByCallsign.TryGetValue(callsign, out var frequencies) ? frequencies : Array.Empty<uint>();

    async Task RefreshAsync()
    {
        try
        {
            var json = await _httpClient.GetStringAsync(DataUrl).ConfigureAwait(false);
            var entries = JsonConvert.DeserializeObject<List<TransceiverEntry>>(json);

            if (entries is null)
                return;

            _frequenciesByCallsign = entries
                .Where(e => !string.IsNullOrEmpty(e.Callsign) && e.Transceivers is { Count: > 0 })
                .ToDictionary(
                    e => e.Callsign!,
                    e => (IReadOnlyList<uint>)e.Transceivers!.Select(t => t.Frequency).Distinct().ToArray());

            DataUpdated?.Invoke(this, EventArgs.Empty);
        }
        catch
        {
            // Transient network/parse failures just leave the last known-good cache in place
            // until the next poll, rather than blanking the display or surfacing an error.
        }
    }

    public void Dispose()
    {
        _timer.Dispose();
        _httpClient.Dispose();
    }

    sealed class TransceiverEntry
    {
        [JsonProperty("callsign")]
        public string? Callsign { get; set; }

        [JsonProperty("transceivers")]
        public List<TransceiverInfo>? Transceivers { get; set; }
    }

    sealed class TransceiverInfo
    {
        [JsonProperty("frequency")]
        public uint Frequency { get; set; }
    }
}
