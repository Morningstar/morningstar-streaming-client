using System.Threading.Channels;
using Microsoft.Extensions.Logging;
using Morningstar.Streaming.Client.Clients;
using Morningstar.Streaming.Client.Services.Telemetry;
using Morningstar.Streaming.Domain;
using Newtonsoft.Json;

namespace Morningstar.Streaming.Client.Services.WebSockets
{
    public class WebSocketConsumer : IWebSocketConsumer
    {
        private const string RetriesExhaustedDisconnectType = "RetriesExhausted";
        // Task.Delay's documented safe upper bound (int.MaxValue milliseconds); NoticeMinutes is
        // server-controlled input and must never be allowed to exceed it.
        private static readonly TimeSpan MaxRetirementTimeout = TimeSpan.FromMilliseconds(int.MaxValue);
        private static readonly TimeSpan ArbitrationRecoveryTimeout = TimeSpan.FromMinutes(2);
        private readonly ILogger<WebSocketConsumer> logger;
        private readonly IStreamingApiClient client;
        private readonly string wsUrl;
        private readonly bool logToFile;
        private readonly string? purpose;

        private readonly ICounterLogger? counterLogger;
        private readonly ILatencyLogger? latencyLogger;
        private readonly ISequenceLogger? sequenceLogger;
        private readonly ILogger eventsLogger;
        private readonly Channel<string> channel;
        private readonly Guid topicGuid;
        private readonly string serializationFormat;
        private readonly TimeSpan defaultArbitrationRetirementTimeout;
        // Shared across every physical connection for this consumer's lifetime so a replacement
        // connection isn't cold-started with no memory of what the retiring one already saw.
        private readonly SequenceGapDetector? sequenceDetector;

        /// <inheritdoc />
        public IWebSocketConsumerObserver? Observer { get; set; }

        public WebSocketConsumer
        (
            ICounterLogger? counterLogger,
            ILatencyLogger? latencyLogger,
            IWebSocketLoggerFactory wsLoggerFactory,
            ILogger<WebSocketConsumer> logger,
            IStreamingApiClient client,
            string wsUrl,
            bool logToFile,
            string? purpose,
            ISequenceLogger? sequenceLogger = null,
            int defaultArbitrationRetirementMinutes = 5
        )
        {
            this.logger = logger;
            this.client = client;
            this.wsUrl = wsUrl;
            this.logToFile = logToFile;
            this.purpose = purpose;
            this.counterLogger = counterLogger;
            this.latencyLogger = latencyLogger;
            this.sequenceLogger = sequenceLogger;
            defaultArbitrationRetirementTimeout = TimeSpan.FromMinutes(defaultArbitrationRetirementMinutes);

            channel = Channel.CreateUnbounded<string>();

            var pathSegments = wsUrl
                .Split('/', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);

            var lastSegment = pathSegments.Length >= 1 ? pathSegments[^1] : string.Empty;
            var topicGuidSegment = Guid.TryParse(lastSegment, out _)
                ? lastSegment
                : pathSegments.Length >= 2 ? pathSegments[^2] : string.Empty;
            Guid.TryParse(topicGuidSegment, out var topicGuidResult);
            serializationFormat = Guid.TryParse(lastSegment, out _) ? string.Empty : lastSegment;

            topicGuid = topicGuidResult;
            eventsLogger = wsLoggerFactory.GetLogger(topicGuid);
            sequenceDetector = sequenceLogger != null ? new SequenceGapDetector(topicGuid, sequenceLogger) : null;
        }

        public async Task StartConsumingAsync(TaskCompletionSource<bool> connectedTcs, CancellationToken cancellationToken = default)
        {
            counterLogger?.RegisterSubscription(topicGuid, Guid.Empty, serializationFormat, purpose);
            latencyLogger?.RegisterSubscription(topicGuid, serializationFormat, purpose);
            sequenceLogger?.RegisterSubscription(topicGuid, serializationFormat, purpose);
            var logTask = LogFromChannelAsync(cancellationToken);

            var coordinator = new ArbitrationCoordinator();
            var active = StartPhysicalSession(connectedTcs, coordinator, isIncomingSession: false, cancellationToken);

            try
            {
                while (!cancellationToken.IsCancellationRequested)
                {
                    var completed = await Task.WhenAny(active.NoticeReceived.Task, active.RunTask);

                    if (completed != active.NoticeReceived.Task)
                    {
                        // Physical connection ended on its own (cancelled, or exhausted retries) without
                        // ever seeing an Admin/Disconnect notice - nothing to arbitrate.
                        await active.RunTask;

                        if (!cancellationToken.IsCancellationRequested)
                        {
                            logger.LogWarning("WebSocket subscription task completed unexpectedly without cancellation.");
                            NotifyDisconnected(wsUrl, RetriesExhaustedDisconnectType);
                        }

                        return;
                    }

                    var noticeMinutes = active.NoticeReceived.Task.Result;
                    var retirementTimeout = ClampRetirementTimeout(noticeMinutes.HasValue ? TimeSpan.FromMinutes(noticeMinutes.Value) : defaultArbitrationRetirementTimeout);
                    var replacement = await TryHandoverAsync(active, coordinator, retirementTimeout, cancellationToken);
                    if (replacement != null)
                    {
                        active.GracefulCloseSource.Dispose();
                        active = replacement;
                        continue;
                    }

                    // This notice is one-shot. Keep the original session (and its reconnect loop)
                    // until it ends, rather than processing the same notice again.
                    await IgnoreExceptionsAsync(active.RunTask);
                    cancellationToken.ThrowIfCancellationRequested();
                    var recovered = await TryRecoverAsync(coordinator, cancellationToken);
                    if (recovered == null)
                    {
                        NotifyDisconnected(wsUrl, RetriesExhaustedDisconnectType);
                        return;
                    }

                    active.GracefulCloseSource.Dispose();
                    active = recovered;
                }

                await IgnoreExceptionsAsync(active.RunTask);
            }
            catch (OperationCanceledException ex) when (cancellationToken.IsCancellationRequested)
            {
                logger.LogInformation(ex, "Cancellation requested. Stopping consumer.");
                await IgnoreExceptionsAsync(active.RunTask);
            }
            catch (Exception ex)
            {
                logger.LogError(ex, "WebSocket consumer failed unexpectedly.");
                NotifyDisconnected(wsUrl, RetriesExhaustedDisconnectType);
            }
            finally
            {
                active.GracefulCloseSource.Dispose();
                channel.Writer.Complete();
                await logTask;
                counterLogger?.UnregisterSubscription(topicGuid);
                latencyLogger?.UnregisterSubscription(topicGuid);
                sequenceLogger?.UnregisterSubscription(topicGuid);
            }
        }

        private async Task<PhysicalSession?> TryHandoverAsync(PhysicalSession retiring, ArbitrationCoordinator coordinator, TimeSpan timeout, CancellationToken cancellationToken)
        {
            using var waitSource = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
            var incoming = StartPhysicalSession(NewConnectionSignal(), coordinator, isIncomingSession: true, cancellationToken);
            var promoted = false;
            try
            {
                var timeoutTask = Task.Delay(timeout, waitSource.Token);
                var confirmation = coordinator.DuplicateSeenOnIncoming;
                var trigger = await Task.WhenAny(retiring.RunTask, incoming.RunTask, confirmation, timeoutTask).WaitAsync(waitSource.Token);
                var timedOut = trigger == timeoutTask;
                var readinessDeadline = Task.Delay(ArbitrationRecoveryTimeout, waitSource.Token);

                // The deadline waives duplicate confirmation, not connection readiness.
                while (!retiring.RunTask.IsCompleted && !incoming.RunTask.IsCompleted)
                {
                    cancellationToken.ThrowIfCancellationRequested();
                    var readiness = incoming.Readiness;
                    if (readiness.IsCompleted)
                    {
                        if (!ReferenceEquals(readiness, incoming.Readiness))
                        {
                            continue;
                        }

                        if (readiness.IsCompletedSuccessfully && readiness.Result && !incoming.RunTask.IsCompleted)
                        {
                            await retiring.GracefulCloseSource.CancelAsync();
                            await IgnoreExceptionsAsync(retiring.RunTask);
                        }
                        break;
                    }

                    var completed = await Task.WhenAny(retiring.RunTask, incoming.RunTask, readiness, readinessDeadline).WaitAsync(waitSource.Token);
                    if (completed == readinessDeadline)
                    {
                        break;
                    }
                }

                // Recheck after the original drains: the new socket can drop during that wait.
                var ready = retiring.RunTask.IsCompleted && await WaitForReadyAsync(incoming, cancellationToken);
                cancellationToken.ThrowIfCancellationRequested();
                promoted = ready;
                NotifyArbitrationCompleted(new ArbitrationOutcome(topicGuid, purpose, promoted && confirmation.IsCompletedSuccessfully, !promoted, timedOut));
                if (!promoted)
                {
                    logger.LogWarning("Replacement WebSocket unavailable after arbitration for topic {TopicGuid}; keeping the original session if it is still running.", topicGuid);
                }

                return promoted ? incoming : null;
            }
            finally
            {
                await waitSource.CancelAsync();
                coordinator.EndOverlap();
                if (!promoted)
                {
                    await StopSessionAsync(incoming);
                }
            }
        }

        private async Task<PhysicalSession?> TryRecoverAsync(ArbitrationCoordinator coordinator, CancellationToken cancellationToken)
        {
            logger.LogWarning("No WebSocket remains after arbitration for topic {TopicGuid}; recovering the existing subscription.", topicGuid);
            await Task.Delay(Random.Shared.Next(500, 1501), cancellationToken);
            var recovery = StartPhysicalSession(NewConnectionSignal(), coordinator, isIncomingSession: false, cancellationToken);
            var ready = false;
            try
            {
                var connected = await WaitForReadyAsync(recovery, cancellationToken);
                cancellationToken.ThrowIfCancellationRequested();
                ready = connected;
                if (ready)
                {
                            NotifyReconnected(wsUrl, "ArbitrationRecovery");
                    return recovery;
                }

                logger.LogError("WebSocket recovery exhausted after arbitration for topic {TopicGuid}.", topicGuid);
                return null;
            }
            finally
            {
                if (!ready)
                {
                    await StopSessionAsync(recovery);
                }
            }
        }

        private static async Task<bool> WaitForReadyAsync(PhysicalSession session, CancellationToken cancellationToken)
        {
            using var waitSource = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
            waitSource.CancelAfter(ArbitrationRecoveryTimeout);
            try
            {
                while (!session.RunTask.IsCompleted)
                {
                    var readiness = session.Readiness;
                    await Task.WhenAny(session.RunTask, readiness).WaitAsync(waitSource.Token);
                    if (readiness.IsCompletedSuccessfully && readiness.Result)
                    {
                        if (ReferenceEquals(readiness, session.Readiness))
                        {
                            return !session.RunTask.IsCompleted;
                        }
                    }
                    else if (readiness.IsCompleted && ReferenceEquals(readiness, session.Readiness))
                    {
                        return false;
                    }
                }

                return false;
            }
            catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
            {
                return false;
            }
        }

        private async Task StopSessionAsync(PhysicalSession session)
        {
            try
            {
                if (!session.RunTask.IsCompleted)
                {
                    await session.GracefulCloseSource.CancelAsync();
                }
                await IgnoreExceptionsAsync(session.RunTask);
            }
            finally
            {
                session.GracefulCloseSource.Dispose();
            }
        }

        private static TaskCompletionSource<bool> NewConnectionSignal() => new(TaskCreationOptions.RunContinuationsAsynchronously);

        private PhysicalSession StartPhysicalSession(TaskCompletionSource<bool> connectedTcs, ArbitrationCoordinator coordinator, bool isIncomingSession, CancellationToken cancellationToken)
        {
            var session = new PhysicalSession(connectedTcs);
            if (isIncomingSession)
            {
                coordinator.BeginOverlap(session);
            }

            session.RunTask = RunSessionAsync();
            return session;

            async Task RunSessionAsync() => await client.SubscribeAsync(
                topicGuid,
                wsUrl,
                purpose,
                BuildMessageHandler(coordinator, session),
                connectedTcs,
                cancellationToken,
                counterLogger,
                latencyLogger,
                sequenceLogger,
                sequenceDetector,
                onDisconnectNoticeReceived: noticeMinutes => session.NoticeReceived.TrySetResult(noticeMinutes),
                gracefulCloseToken: session.GracefulCloseSource.Token,
                onDisconnected: disconnectType =>
                {
                    session.MarkDisconnected();
                    NotifyDisconnected(wsUrl, disconnectType);
                },
                onReconnected: previousDisconnectType =>
                {
                    session.MarkReconnected();
                    NotifyReconnected(wsUrl, previousDisconnectType);
                });
        }

        private Func<string, Task<bool>> BuildMessageHandler(ArbitrationCoordinator coordinator, PhysicalSession session) => message =>
        {
            if (coordinator.IsOverlapping)
            {
                var (performanceId, eventType, sequenceNumber) = TryParseSequenceKey(message);

                if (!coordinator.TryClaim(performanceId, eventType, sequenceNumber, session))
                {
                    // Already forwarded by the other, overlapping connection - suppress from both
                    // the file log and sequence telemetry; this is an expected handover artifact,
                    // not new data or a genuine duplicate.
                    return Task.FromResult(false);
                }
            }

            if (!channel.Writer.TryWrite(message))
            {
                logger.LogError("Failed to enqueue message into channel. Message: {Message}", message);
            }

            return Task.FromResult(true);
        };

        private static (string? PerformanceId, string? EventType, long? SequenceNumber) TryParseSequenceKey(string jsonMessage)
        {
            try
            {
                var packet = JsonConvert.DeserializeObject<MessagePacketEnvelope>(jsonMessage);
                return (packet?.PerformanceId, packet?.EventType, packet?.SequenceNumber);
            }
            catch (JsonException)
            {
                return (null, null, null);
            }
        }

        private async Task IgnoreExceptionsAsync(Task task)
        {
            try
            {
                await task;
            }
            catch (Exception ex)
            {
                logger.LogDebug(ex, "Retired WebSocket session for subscription {SubscriptionId} ended.", topicGuid);
            }
        }

        // Observer implementations are caller-supplied; a throwing observer must never be able to
        // skip our own cleanup (CancellationTokenSource disposal, coordinator bookkeeping) or corrupt
        // the connect/reconnect loop's failure accounting.
        private void NotifyDisconnected(string webSocketUrl, string disconnectType)
        {
            try
            {
                Observer?.OnDisconnected(topicGuid, purpose, webSocketUrl, disconnectType);
            }
            catch (Exception ex)
            {
                logger.LogWarning(ex, "Observer.OnDisconnected threw for subscription {SubscriptionId}.", topicGuid);
            }
        }

        private void NotifyReconnected(string webSocketUrl, string previousDisconnectType)
        {
            try
            {
                Observer?.OnReconnected(topicGuid, purpose, webSocketUrl, previousDisconnectType);
            }
            catch (Exception ex)
            {
                logger.LogWarning(ex, "Observer.OnReconnected threw for subscription {SubscriptionId}.", topicGuid);
            }
        }

        private void NotifyArbitrationCompleted(ArbitrationOutcome outcome)
        {
            try
            {
                Observer?.OnArbitrationCompleted(outcome);
            }
            catch (Exception ex)
            {
                logger.LogWarning(ex, "Observer.OnArbitrationCompleted threw for subscription {SubscriptionId}.", topicGuid);
            }
        }

        private TimeSpan ClampRetirementTimeout(TimeSpan timeout)
        {
            if (timeout < TimeSpan.Zero)
            {
                logger.LogWarning("Received a negative arbitration retirement timeout ({Timeout}) for subscription {SubscriptionId}; treating as immediate.", timeout, topicGuid);
                return TimeSpan.Zero;
            }

            if (timeout > MaxRetirementTimeout)
            {
                logger.LogWarning("Arbitration retirement timeout ({Timeout}) for subscription {SubscriptionId} exceeds the maximum supported delay; clamping to {MaxTimeout}.", timeout, topicGuid, MaxRetirementTimeout);
                return MaxRetirementTimeout;
            }

            return timeout;
        }

        private async Task LogFromChannelAsync(CancellationToken cancellationToken)
        {
            try
            {
                await foreach (var message in channel.Reader.ReadAllAsync(cancellationToken))
                {
                    if (logToFile) eventsLogger.LogInformation("{WebSocketMessage}", message);
                }
            }
            catch (OperationCanceledException ex)
            {
                logger.LogInformation(ex, "LogFromChannelAsync cancelled.");
            }
            catch (Exception ex)
            {
                logger.LogError(ex, "Exception in LogFromChannelAsync.");
            }
        }

        /// <summary>A single physical WebSocket connection under management by this logical subscription.</summary>
        private sealed class PhysicalSession(TaskCompletionSource<bool> connected)
        {
            private TaskCompletionSource<bool> readiness = connected;
            public Task RunTask { get; set; } = Task.CompletedTask;
            public TaskCompletionSource<int?> NoticeReceived { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
            public CancellationTokenSource GracefulCloseSource { get; } = new();
            public Task<bool> Readiness => Volatile.Read(ref readiness).Task;

            public void MarkDisconnected() => Volatile.Write(ref readiness, NewConnectionSignal());

            public void MarkReconnected() => Volatile.Read(ref readiness).TrySetResult(true);
        }

        /// <summary>
        /// Tracks message-forwarding dedup while two physical connections are running concurrently
        /// during an Admin/Disconnect-triggered handover, and signals once the incoming connection
        /// has proven it is caught up on every PerformanceId the retiring one delivered during the
        /// overlap - not just the first one, since a subscription can multiplex many instruments on
        /// one socket and an early duplicate for a busy instrument proves nothing about a quieter
        /// one. Not used at all outside an overlap window, so there is zero overhead in the common
        /// case.
        /// </summary>
        private sealed class ArbitrationCoordinator
        {
            private readonly object gate = new();
            private readonly Dictionary<(string PerformanceId, string EventType, long Sequence), bool> claimed = new();
            private readonly HashSet<string> expectedKeys = new();
            private readonly HashSet<string> confirmedKeys = new();
            private TaskCompletionSource<bool> allKeysConfirmed = NewConnectionSignal();
            private volatile PhysicalSession? incoming;

            public bool IsOverlapping => incoming != null;

            /// <summary>Completes once the incoming connection has delivered a message for every PerformanceId the retiring connection delivered during the overlap.</summary>
            public Task DuplicateSeenOnIncoming => allKeysConfirmed.Task;

            public void BeginOverlap(PhysicalSession replacement)
            {
                lock (gate)
                {
                    allKeysConfirmed = NewConnectionSignal();
                    incoming = replacement;
                }
            }

            public void EndOverlap()
            {
                lock (gate)
                {
                    incoming = null;
                    claimed.Clear();
                    expectedKeys.Clear();
                    confirmedKeys.Clear();
                }
            }

            public bool TryClaim(string? performanceId, string? eventType, long? sequenceNumber, PhysicalSession session)
            {
                if (performanceId is null || eventType is null || sequenceNumber is null)
                {
                    // No dedupe key available (e.g. heartbeat/admin messages) - always forward.
                    return true;
                }

                lock (gate)
                {
                    if (incoming == null)
                    {
                        return true;
                    }

                    var isIncoming = ReferenceEquals(incoming, session);
                    if (!isIncoming)
                    {
                        expectedKeys.Add(performanceId);
                    }

                    var key = (performanceId, eventType, sequenceNumber.Value);
                    if (claimed.TryAdd(key, isIncoming))
                    {
                        return true;
                    }

                    // A replay on the same socket isn't proof that the other socket caught up.
                    if (claimed[key] == isIncoming)
                    {
                        return true;
                    }

                    if (confirmedKeys.Add(performanceId) && confirmedKeys.Count == expectedKeys.Count)
                    {
                        allKeysConfirmed.TrySetResult(true);
                    }

                    return false;
                }
            }
        }
    }
}