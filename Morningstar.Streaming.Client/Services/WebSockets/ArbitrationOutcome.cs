namespace Morningstar.Streaming.Client.Services.WebSockets;

/// <summary>
/// Outcome of an Admin/Disconnect-triggered arbitration handover for a single WebSocket connection.
/// The library only reports the raw outcome - callers decide what (if anything) to do with it,
/// e.g. record metrics.
/// </summary>
/// <param name="TopicGuid">The per-connection subscription id, so callers can tell which physical connection arbitrated.</param>
/// <param name="Purpose">The subscription's purpose, as provided by the caller of the subscription API.</param>
/// <param name="Confirmed">Both connections delivered a matching message for each instrument seen on the retiring connection at confirmation time.</param>
/// <param name="ReplacementFailed">The replacement could not be promoted. The original session or subsequent recovery may keep the subscription active.</param>
/// <param name="TimedOut">The duplicate-confirmation deadline elapsed first. Retirement still requires a connected replacement.</param>
public readonly record struct ArbitrationOutcome(Guid TopicGuid, string? Purpose, bool Confirmed, bool ReplacementFailed, bool TimedOut);
