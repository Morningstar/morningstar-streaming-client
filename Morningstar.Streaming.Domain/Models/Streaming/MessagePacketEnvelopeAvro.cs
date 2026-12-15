using Newtonsoft.Json.Linq;

namespace Morningstar.Streaming.Domain.Models.Streaming;

/// <summary>
/// An Avro frame decoded with the ClientMessage schema from the streaming/schema endpoint.
/// </summary>
public class MessagePacketEnvelopeAvro
{
    public string? PerformanceId { get; set; }
    public long? SequenceNumber { get; set; }
    public string? EventType { get; set; }

    /// <summary>When the frame was published, in UTC epoch nanoseconds.</summary>
    public long? PublishTime { get; set; }
    public JObject? AggregateSummary { get; set; }
    public JObject? Auction { get; set; }
    public JObject? Close { get; set; }
    public JObject? Financials { get; set; }
    public JObject? IndexTick { get; set; }
    public JObject? LastPrice { get; set; }
    public JObject? MidPrice { get; set; }
    public IList<JObject>? MarketByPrice { get; set; }
    public JObject? NAVPrice { get; set; }
    public JObject? OHLPrice { get; set; }
    public JObject? InstrumentPerformanceStatistics { get; set; }
    public JObject? SettlementPrice { get; set; }
    public JObject? SpreadStatistics { get; set; }
    public JObject? Status { get; set; }
    public JObject? TopOfBook { get; set; }
    public JObject? TradeCancellation { get; set; }
    public JObject? TradeCorrection { get; set; }
    public JObject? Trade { get; set; }
    public JObject? Admin { get; set; }

    /// <summary>The events of a Snapshot frame (<see cref="EventType"/> = Snapshot).</summary>
    public IList<JObject>? Events { get; set; }
}
