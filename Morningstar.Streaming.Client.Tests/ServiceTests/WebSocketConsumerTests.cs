using FluentAssertions;
using Microsoft.Extensions.Logging;
using Moq;
using Morningstar.Streaming.Client.Clients;
using Morningstar.Streaming.Client.Services.Telemetry;
using Morningstar.Streaming.Client.Services.WebSockets;
using ICounterLogger = Morningstar.Streaming.Client.Services.Telemetry.ICounterLogger;

namespace Morningstar.Streaming.Client.Tests.ServiceTests
{
    public class WebSocketConsumerTests
    {
        private readonly Mock<ICounterLogger> mockCounterLogger;
        private readonly Mock<ILatencyLogger> mockLatencyLogger;
        private readonly Mock<ISequenceLogger> mockSequenceLogger;
        private readonly Mock<IWebSocketLoggerFactory> mockWsLoggerFactory;
        private readonly Mock<ILogger<WebSocketConsumer>> mockLogger;
        private readonly Mock<IStreamingApiClient> mockClient;
        private readonly Mock<ILogger> mockEventsLogger;

        public WebSocketConsumerTests()
        {
            // Arrange - Initialize mocks
            mockCounterLogger = new Mock<ICounterLogger>();
            mockLatencyLogger = new Mock<ILatencyLogger>();
            mockSequenceLogger = new Mock<ISequenceLogger>();
            mockWsLoggerFactory = new Mock<IWebSocketLoggerFactory>();
            mockLogger = new Mock<ILogger<WebSocketConsumer>>();
            mockClient = new Mock<IStreamingApiClient>();
            mockEventsLogger = new Mock<ILogger>();

            // Setup default WebSocketLoggerFactory behavior
            mockWsLoggerFactory
                .Setup(x => x.GetLogger(It.IsAny<Guid>()))
                .Returns(mockEventsLogger.Object);
        }

        [Fact]
        public void Constructor_WithValidParameters_CreatesInstance()
        {
            // Arrange
            var wsUrl = "wss://test.com/stream/12345678-1234-1234-1234-123456789012";
            var logToFile = true;

            // Act
            var consumer = new WebSocketConsumer(
                mockCounterLogger.Object,
                mockLatencyLogger.Object,
                mockWsLoggerFactory.Object,
                mockLogger.Object,
                mockClient.Object,
                wsUrl,
                logToFile,
                null
            );

            // Assert
            consumer.Should().NotBeNull();
            consumer.Should().BeAssignableTo<IWebSocketConsumer>();
        }

        [Fact]
        public void Constructor_ExtractsGuidFromUrl_CallsWebSocketLoggerFactory()
        {
            // Arrange
            var guid = Guid.NewGuid();
            var wsUrl = $"wss://test.com/stream/{guid}";
            var logToFile = false;

            // Act
            var consumer = new WebSocketConsumer(
                mockCounterLogger.Object,
                mockLatencyLogger.Object,
                mockWsLoggerFactory.Object,
                mockLogger.Object,
                mockClient.Object,
                wsUrl,
                logToFile,
                null
            );

            // Assert
            consumer.Should().NotBeNull();
            mockWsLoggerFactory.Verify(x => x.GetLogger(guid), Times.Once);
        }

        [Fact]
        public void Constructor_WithUrlWithoutValidGuid_CallsWebSocketLoggerFactoryWithEmptyGuid()
        {
            // Arrange
            var wsUrl = "wss://test.com/stream/not-a-valid-guid";
            var logToFile = true;

            // Act
            var consumer = new WebSocketConsumer(
                mockCounterLogger.Object,
                mockLatencyLogger.Object,
                mockWsLoggerFactory.Object,
                mockLogger.Object,
                mockClient.Object,
                wsUrl,
                logToFile,
                null
            );

            // Assert
            consumer.Should().NotBeNull();
            mockWsLoggerFactory.Verify(x => x.GetLogger(Guid.Empty), Times.Once);
        }

        [Fact]
        public async Task StartConsumingAsync_RegistersSubscription_WithCounterLogger()
        {
            // Arrange
            var guid = Guid.NewGuid();
            var wsUrl = $"wss://test.com/stream/{guid}";
            var logToFile = false;

            mockClient
                .Setup(x => x.SubscribeAsync(
                    It.IsAny<Guid>(),
                    It.IsAny<string>(),
                    It.IsAny<string?>(),
                    It.IsAny<Func<string, Task>>(),
                    It.IsAny<TaskCompletionSource<bool>>(),
                    It.IsAny<CancellationToken>(),
                    It.IsAny<ICounterLogger?>(),
                    It.IsAny<ILatencyLogger?>(),
                    It.IsAny<ISequenceLogger?>()))
                .Returns(Task.CompletedTask);

            var consumer = new WebSocketConsumer(
                mockCounterLogger.Object,
                mockLatencyLogger.Object,
                mockWsLoggerFactory.Object,
                mockLogger.Object,
                mockClient.Object,
                wsUrl,
                logToFile,
                null
            );

            using var cts = new CancellationTokenSource();
            await cts.CancelAsync(); // Pre-cancel to exit quickly

            var connectedTcs = new TaskCompletionSource<bool>();

            // Act
            await consumer.StartConsumingAsync(connectedTcs, cts.Token);

            // Assert
            mockCounterLogger.Verify(x => x.RegisterSubscription(guid, Guid.Empty, It.IsAny<string>(), It.IsAny<string?>()), Times.Once);
        }

        [Fact]
        public async Task StartConsumingAsync_UnregistersSubscription_AfterCompletion()
        {
            // Arrange
            var guid = Guid.NewGuid();
            var wsUrl = $"wss://test.com/stream/{guid}";
            var logToFile = false;

            mockClient
                .Setup(x => x.SubscribeAsync(
                    It.IsAny<Guid>(),
                    It.IsAny<string>(),
                    It.IsAny<string?>(),
                    It.IsAny<Func<string, Task>>(),
                    It.IsAny<TaskCompletionSource<bool>>(),
                    It.IsAny<CancellationToken>(),
                    It.IsAny<ICounterLogger?>(),
                    It.IsAny<ILatencyLogger?>(),
                    It.IsAny<ISequenceLogger?>()))
                .Returns(Task.CompletedTask);

            var consumer = new WebSocketConsumer(
                mockCounterLogger.Object,
                mockLatencyLogger.Object,
                mockWsLoggerFactory.Object,
                mockLogger.Object,
                mockClient.Object,
                wsUrl,
                logToFile,
                null
            );

            using var cts = new CancellationTokenSource();
            await cts.CancelAsync(); // Pre-cancel to exit quickly

            var connectedTcs = new TaskCompletionSource<bool>();

            // Act
            await consumer.StartConsumingAsync(connectedTcs, cts.Token);

            // Assert
            mockCounterLogger.Verify(x => x.UnregisterSubscription(guid), Times.Once);
        }

        [Fact]
        public async Task StartConsumingAsync_CallsClientSubscribeAsync_WithCorrectUrl()
        {
            // Arrange
            var guid = Guid.NewGuid();
            var wsUrl = $"wss://test.com/stream/{guid}";
            var logToFile = true;

            mockClient
                .Setup(x => x.SubscribeAsync(
                    It.IsAny<Guid>(),
                    wsUrl,
                    It.IsAny<string?>(),
                    It.IsAny<Func<string, Task<bool>>>(),
                    It.IsAny<TaskCompletionSource<bool>>(),
                    It.IsAny<CancellationToken>(),
                    It.IsAny<ICounterLogger?>(),
                    It.IsAny<ILatencyLogger?>(),
                    It.IsAny<ISequenceLogger?>(),
                    It.IsAny<SequenceGapDetector?>(),
                    It.IsAny<Action<int?>>(),
                    It.IsAny<CancellationToken>(),
                    It.IsAny<Action<string>>(),
                    It.IsAny<Action<string>>()))
                .Returns(Task.CompletedTask);

            var consumer = new WebSocketConsumer(
                mockCounterLogger.Object,
                mockLatencyLogger.Object,
                mockWsLoggerFactory.Object,
                mockLogger.Object,
                mockClient.Object,
                wsUrl,
                logToFile,
                null
            );

            using var cts = new CancellationTokenSource();
            await cts.CancelAsync(); // Pre-cancel to exit quickly

            var connectedTcs = new TaskCompletionSource<bool>();

            // Act
            await consumer.StartConsumingAsync(connectedTcs, cts.Token);

            // Assert
            mockClient.Verify(
                x => x.SubscribeAsync(
                    It.IsAny<Guid>(),
                    $"{wsUrl}",
                    It.IsAny<string?>(),
                    It.IsAny<Func<string, Task<bool>>>(),
                    It.IsAny<TaskCompletionSource<bool>>(),
                    It.IsAny<CancellationToken>(),
                    mockCounterLogger.Object,
                    mockLatencyLogger.Object,
                    It.IsAny<ISequenceLogger?>(),
                    It.IsAny<SequenceGapDetector?>(),
                    It.IsAny<Action<int?>>(),
                    It.IsAny<CancellationToken>(),
                    It.IsAny<Action<string>>(),
                    It.IsAny<Action<string>>()),
                Times.Once);
        }

        [Fact]
        public async Task StartConsumingAsync_CallsClientSubscribeAsync_WithCancellationToken()
        {
            // Arrange
            var guid = Guid.NewGuid();
            var wsUrl = $"wss://test.com/stream/{guid}";
            var logToFile = false;

            CancellationToken capturedToken = default;
            mockClient
                .Setup(x => x.SubscribeAsync(
                    It.IsAny<Guid>(),
                    It.IsAny<string>(),
                    It.IsAny<string?>(),
                    It.IsAny<Func<string, Task<bool>>>(),
                    It.IsAny<TaskCompletionSource<bool>>(),
                    It.IsAny<CancellationToken>(),
                    It.IsAny<ICounterLogger?>(),
                    It.IsAny<ILatencyLogger?>(),
                    It.IsAny<ISequenceLogger?>(),
                    It.IsAny<SequenceGapDetector?>(),
                    It.IsAny<Action<int?>>(),
                    It.IsAny<CancellationToken>(),
                    It.IsAny<Action<string>>(),
                    It.IsAny<Action<string>>()))
                .Callback((Guid subscriptionId, string url, string? purpose, Func<string, Task<bool>> callback, TaskCompletionSource<bool> tcs, CancellationToken token, ICounterLogger? _, ILatencyLogger? __, ISequenceLogger? ___, SequenceGapDetector? sequenceDetector, Action<int?> onNotice, CancellationToken gracefulCloseToken, Action<string> onDisconnected, Action<string> onReconnected) =>
                    {
                        capturedToken = token;
                        tcs.SetResult(true);
                    })
                .Returns(Task.CompletedTask);

            var consumer = new WebSocketConsumer(
                mockCounterLogger.Object,
                mockLatencyLogger.Object,
                mockWsLoggerFactory.Object,
                mockLogger.Object,
                mockClient.Object,
                wsUrl,
                logToFile,
                null
            );

            using var cts = new CancellationTokenSource();
            await cts.CancelAsync(); // Pre-cancel to exit quickly

            var connectedTcs = new TaskCompletionSource<bool>();

            // Act
            await consumer.StartConsumingAsync(connectedTcs, cts.Token);

            // Assert
            capturedToken.Should().Be(cts.Token);
        }

        [Fact]
        public async Task StartConsumingAsync_PassesTelemetryLoggers_ToClientSubscribeAsync()
        {
            // Arrange
            var guid = Guid.NewGuid();
            var wsUrl = $"wss://test.com/stream/{guid}";
            var logToFile = false;

            Func<string, Task>? messageCallback = null;
            mockClient
                .Setup(x => x.SubscribeAsync(
                    It.IsAny<Guid>(),
                    It.IsAny<string>(),
                    It.IsAny<string?>(),
                    It.IsAny<Func<string, Task<bool>>>(),
                    It.IsAny<TaskCompletionSource<bool>>(),
                    It.IsAny<CancellationToken>(),
                    It.IsAny<ICounterLogger?>(),
                    It.IsAny<ILatencyLogger?>(),
                    It.IsAny<ISequenceLogger?>(),
                    It.IsAny<SequenceGapDetector?>(),
                    It.IsAny<Action<int?>>(),
                    It.IsAny<CancellationToken>(),
                    It.IsAny<Action<string>>(),
                    It.IsAny<Action<string>>()))
                .Callback((Guid subscriptionId, string url, string? purpose, Func<string, Task<bool>> callback, TaskCompletionSource<bool> tcs, CancellationToken token, ICounterLogger? forwardedCounterLogger, ILatencyLogger? forwardedLatencyLogger, ISequenceLogger? forwardedSequenceLogger, SequenceGapDetector? sequenceDetector, Action<int?> onNotice, CancellationToken gracefulCloseToken, Action<string> onDisconnected, Action<string> onReconnected) =>
                    {
                        messageCallback = callback;
                        forwardedCounterLogger.Should().BeSameAs(mockCounterLogger.Object);
                        forwardedLatencyLogger.Should().BeSameAs(mockLatencyLogger.Object);
                        tcs.SetResult(true);
                    })
                .Returns(Task.CompletedTask);

            var consumer = new WebSocketConsumer(
                mockCounterLogger.Object,
                mockLatencyLogger.Object,
                mockWsLoggerFactory.Object,
                mockLogger.Object,
                mockClient.Object,
                wsUrl,
                logToFile,
                null
            );

            using var cts = new CancellationTokenSource();
            await cts.CancelAsync(); // Pre-cancel to exit quickly

            var connectedTcs = new TaskCompletionSource<bool>();

            await consumer.StartConsumingAsync(connectedTcs, cts.Token);

            // Assert
            messageCallback.Should().NotBeNull();
        }

        [Fact]
        public async Task StartConsumingAsync_ForwardsAndRegistersSequenceLogger()
        {
            // Arrange
            var guid = Guid.NewGuid();
            var wsUrl = $"wss://test.com/stream/{guid}";

            ISequenceLogger? forwarded = null;
            mockClient
                .Setup(x => x.SubscribeAsync(
                    It.IsAny<Guid>(),
                    It.IsAny<string>(),
                    It.IsAny<string?>(),
                    It.IsAny<Func<string, Task<bool>>>(),
                    It.IsAny<TaskCompletionSource<bool>>(),
                    It.IsAny<CancellationToken>(),
                    It.IsAny<ICounterLogger?>(),
                    It.IsAny<ILatencyLogger?>(),
                    It.IsAny<ISequenceLogger?>(),
                    It.IsAny<SequenceGapDetector?>(),
                    It.IsAny<Action<int?>>(),
                    It.IsAny<CancellationToken>(),
                    It.IsAny<Action<string>>(),
                    It.IsAny<Action<string>>()))
                .Callback((Guid subscriptionId, string url, string? purpose, Func<string, Task<bool>> callback, TaskCompletionSource<bool> tcs, CancellationToken token, ICounterLogger? _, ILatencyLogger? __, ISequenceLogger? forwardedSequenceLogger, SequenceGapDetector? sequenceDetector, Action<int?> onNotice, CancellationToken gracefulCloseToken, Action<string> onDisconnected, Action<string> onReconnected) =>
                    {
                        forwarded = forwardedSequenceLogger;
                        tcs.SetResult(true);
                    })
                .Returns(Task.CompletedTask);

            var consumer = new WebSocketConsumer(
                mockCounterLogger.Object,
                mockLatencyLogger.Object,
                mockWsLoggerFactory.Object,
                mockLogger.Object,
                mockClient.Object,
                wsUrl,
                false,
                null,
                mockSequenceLogger.Object
            );

            using var cts = new CancellationTokenSource();
            await cts.CancelAsync(); // Pre-cancel to exit quickly

            var connectedTcs = new TaskCompletionSource<bool>();

            // Act
            await consumer.StartConsumingAsync(connectedTcs, cts.Token);

            // Assert
            forwarded.Should().BeSameAs(mockSequenceLogger.Object);
            mockSequenceLogger.Verify(
                x => x.RegisterSubscription(guid, It.IsAny<string>(), It.IsAny<string?>()),
                Times.Once);
            mockSequenceLogger.Verify(x => x.UnregisterSubscription(guid), Times.Once);
        }

        [Fact]
        public async Task StartConsumingAsync_WithLogToFileTrue_PassesMessagesToChannel()
        {
            // Arrange
            var guid = Guid.NewGuid();
            var wsUrl = $"wss://test.com/stream/{guid}";
            var logToFile = true;

            Func<string, Task>? messageCallback = null;
            mockClient
                .Setup(x => x.SubscribeAsync(
                    It.IsAny<Guid>(),
                    It.IsAny<string>(),
                    It.IsAny<string?>(),
                    It.IsAny<Func<string, Task<bool>>>(),
                    It.IsAny<TaskCompletionSource<bool>>(),
                    It.IsAny<CancellationToken>(),
                    It.IsAny<ICounterLogger?>(),
                    It.IsAny<ILatencyLogger?>(),
                    It.IsAny<ISequenceLogger?>(),
                    It.IsAny<SequenceGapDetector?>(),
                    It.IsAny<Action<int?>>(),
                    It.IsAny<CancellationToken>(),
                    It.IsAny<Action<string>>(),
                    It.IsAny<Action<string>>()))
                .Callback((Guid subscriptionId, string url, string? purpose, Func<string, Task<bool>> callback, TaskCompletionSource<bool> tcs, CancellationToken token, ICounterLogger? _, ILatencyLogger? __, ISequenceLogger? ___, SequenceGapDetector? sequenceDetector, Action<int?> onNotice, CancellationToken gracefulCloseToken, Action<string> onDisconnected, Action<string> onReconnected) =>
                    {
                        messageCallback = callback;
                        tcs.SetResult(true);
                    })
                .Returns(Task.CompletedTask);

            var consumer = new WebSocketConsumer(
                mockCounterLogger.Object,
                mockLatencyLogger.Object,
                mockWsLoggerFactory.Object,
                mockLogger.Object,
                mockClient.Object,
                wsUrl,
                logToFile,
                null
            );

            using var cts = new CancellationTokenSource();
            await cts.CancelAsync(); // Pre-cancel to exit quickly

            var connectedTcs = new TaskCompletionSource<bool>();

            await consumer.StartConsumingAsync(connectedTcs, cts.Token);

            // Act
            messageCallback.Should().NotBeNull();
            await messageCallback!("test websocket message");

            await Task.Delay(50); // Give channel time to process

            // Assert
            mockCounterLogger.Verify(x => x.Increment(guid), Times.Never);
        }

        [Fact]
        public async Task StartConsumingAsync_WithLogToFileFalse_DoesNotLogMessages()
        {
            // Arrange
            var guid = Guid.NewGuid();
            var wsUrl = $"wss://test.com/stream/{guid}";
            var logToFile = false;

            Func<string, Task>? messageCallback = null;
            mockClient
                .Setup(x => x.SubscribeAsync(
                    It.IsAny<Guid>(),
                    It.IsAny<string>(),
                    It.IsAny<string?>(),
                    It.IsAny<Func<string, Task>>(),
                    It.IsAny<TaskCompletionSource<bool>>(),
                    It.IsAny<CancellationToken>(),
                    It.IsAny<ICounterLogger?>(),
                    It.IsAny<ILatencyLogger?>(),
                    It.IsAny<ISequenceLogger?>()))
                .Callback((Guid subscriptionId, string url, string? purpose, Func<string, Task> callback, TaskCompletionSource<bool> tcs, CancellationToken token, ICounterLogger? _, ILatencyLogger? __, ISequenceLogger? ___) =>
                    {
                        messageCallback = callback;
                        tcs.SetResult(true);
                    })
                .Returns(Task.CompletedTask);

            var consumer = new WebSocketConsumer(
                mockCounterLogger.Object,
                mockLatencyLogger.Object,
                mockWsLoggerFactory.Object,
                mockLogger.Object,
                mockClient.Object,
                wsUrl,
                logToFile,
                null
            );

            using var cts = new CancellationTokenSource();
            await cts.CancelAsync(); // Pre-cancel to exit quickly

            var connectedTcs = new TaskCompletionSource<bool>();

            await consumer.StartConsumingAsync(connectedTcs, cts.Token);

            // Act
            if (messageCallback != null)
            {
                await messageCallback("test message that should not be logged");
            }

            await Task.Delay(50); // Give time for potential logging

            // Assert
            mockEventsLogger.Verify(
                x => x.Log(
                    It.IsAny<LogLevel>(),
                    It.IsAny<EventId>(),
                    It.IsAny<It.IsAnyType>(),
                    It.IsAny<Exception>(),
                    It.IsAny<Func<It.IsAnyType, Exception?, string>>()),
                Times.Never);
        }

        [Fact]
        public async Task StartConsumingAsync_WithCancellation_LogsInfo()
        {
            // Arrange
            var guid = Guid.NewGuid();
            var wsUrl = $"wss://test.com/stream/{guid}";
            var logToFile = true;

            var tcs = new TaskCompletionSource<bool>();
            mockClient
                .Setup(x => x.SubscribeAsync(
                    It.IsAny<Guid>(),
                    It.IsAny<string>(),
                    It.IsAny<string?>(),
                    It.IsAny<Func<string, Task<bool>>>(),
                    It.IsAny<TaskCompletionSource<bool>>(),
                    It.IsAny<CancellationToken>(),
                    It.IsAny<ICounterLogger?>(),
                    It.IsAny<ILatencyLogger?>(),
                    It.IsAny<ISequenceLogger?>(),
                    It.IsAny<SequenceGapDetector?>(),
                    It.IsAny<Action<int?>>(),
                    It.IsAny<CancellationToken>(),
                    It.IsAny<Action<string>>(),
                    It.IsAny<Action<string>>()))
                .Returns(async () =>
                {
                    await tcs.Task;
                });

            var consumer = new WebSocketConsumer(
                mockCounterLogger.Object,
                mockLatencyLogger.Object,
                mockWsLoggerFactory.Object,
                mockLogger.Object,
                mockClient.Object,
                wsUrl,
                logToFile,
                null
            );

            using var cts = new CancellationTokenSource();

            var connectedTcs = new TaskCompletionSource<bool>();

            // Act
            var consumeTask = consumer.StartConsumingAsync(connectedTcs, cts.Token);
            await Task.Delay(50); // Let it start
            await cts.CancelAsync(); // Cancel after starting
            tcs.SetResult(true); // Complete the subscription task

            await consumeTask;

            // Assert
            mockLogger.Verify(
                x => x.Log(
                    LogLevel.Information,
                    It.IsAny<EventId>(),
                    It.Is<It.IsAnyType>((v, t) => v.ToString()!.Contains("LogFromChannelAsync cancelled")),
                    It.IsAny<Exception>(),
                    It.IsAny<Func<It.IsAnyType, Exception?, string>>()),
                Times.Once);
        }

        [Fact]
        public async Task StartConsumingAsync_RespectsPreCancelledToken()
        {
            // Arrange
            var guid = Guid.NewGuid();
            var wsUrl = $"wss://test.com/stream/{guid}";
            var logToFile = false;

            mockClient
                .Setup(x => x.SubscribeAsync(
                    It.IsAny<Guid>(),
                    It.IsAny<string>(),
                    It.IsAny<string?>(),
                    It.IsAny<Func<string, Task>>(),
                    It.IsAny<TaskCompletionSource<bool>>(),
                    It.IsAny<CancellationToken>(),
                    It.IsAny<ICounterLogger?>(),
                    It.IsAny<ILatencyLogger?>(),
                    It.IsAny<ISequenceLogger?>()))
                .Returns(Task.CompletedTask);

            var consumer = new WebSocketConsumer(
                mockCounterLogger.Object,
                mockLatencyLogger.Object,
                mockWsLoggerFactory.Object,
                mockLogger.Object,
                mockClient.Object,
                wsUrl,
                logToFile,
                null
            );

            using var cts = new CancellationTokenSource();
            await cts.CancelAsync(); // Pre-cancel

            var connectedTcs = new TaskCompletionSource<bool>();

            // Act
            Func<Task> act = async () => await consumer.StartConsumingAsync(connectedTcs, cts.Token);

            // Assert
            await act.Should().NotThrowAsync();
        }

        [Fact]
        public async Task StartConsumingAsync_WithMultipleMessages_DoesNotIncrementCounterInConsumer()
        {
            // Arrange
            var guid = Guid.NewGuid();
            var wsUrl = $"wss://test.com/stream/{guid}";
            var logToFile = false;

            Func<string, Task>? messageCallback = null;
            mockClient
                .Setup(x => x.SubscribeAsync(
                    It.IsAny<Guid>(),
                    It.IsAny<string>(),
                    It.IsAny<string?>(),
                    It.IsAny<Func<string, Task<bool>>>(),
                    It.IsAny<TaskCompletionSource<bool>>(),
                    It.IsAny<CancellationToken>(),
                    It.IsAny<ICounterLogger?>(),
                    It.IsAny<ILatencyLogger?>(),
                    It.IsAny<ISequenceLogger?>(),
                    It.IsAny<SequenceGapDetector?>(),
                    It.IsAny<Action<int?>>(),
                    It.IsAny<CancellationToken>(),
                    It.IsAny<Action<string>>(),
                    It.IsAny<Action<string>>()))
                .Callback((Guid subscriptionId, string url, string? purpose, Func<string, Task<bool>> callback, TaskCompletionSource<bool> tcs, CancellationToken token, ICounterLogger? _, ILatencyLogger? __, ISequenceLogger? ___, SequenceGapDetector? sequenceDetector, Action<int?> onNotice, CancellationToken gracefulCloseToken, Action<string> onDisconnected, Action<string> onReconnected) =>
                    {
                        messageCallback = callback;
                        tcs.SetResult(true);
                    })
                .Returns(Task.CompletedTask);

            var consumer = new WebSocketConsumer(
                mockCounterLogger.Object,
                mockLatencyLogger.Object,
                mockWsLoggerFactory.Object,
                mockLogger.Object,
                mockClient.Object,
                wsUrl,
                logToFile,
                null
            );

            using var cts = new CancellationTokenSource();
            await cts.CancelAsync();
            var connectedTcs = new TaskCompletionSource<bool>();

            await consumer.StartConsumingAsync(connectedTcs, cts.Token);

            // Act
            messageCallback.Should().NotBeNull();
            await messageCallback!("message 1");
            await messageCallback("message 2");
            await messageCallback("message 3");

            await Task.Delay(50); // Give channel time to process

            // Assert
            mockCounterLogger.Verify(x => x.Increment(guid), Times.Never);
        }

        [Fact]
        public async Task StartConsumingAsync_ExecutionOrder_RegistersBeforeSubscribing()
        {
            // Arrange
            var guid = Guid.NewGuid();
            var wsUrl = $"wss://test.com/stream/{guid}";
            var logToFile = false;
            var callOrder = new List<string>();

            mockCounterLogger
                .Setup(x => x.RegisterSubscription(guid, Guid.Empty, It.IsAny<string>(), It.IsAny<string?>()))
                .Callback(() => callOrder.Add("Register"));

            mockClient
                .Setup(x => x.SubscribeAsync(
                    It.IsAny<Guid>(),
                    It.IsAny<string>(),
                    It.IsAny<string?>(),
                    It.IsAny<Func<string, Task<bool>>>(),
                    It.IsAny<TaskCompletionSource<bool>>(),
                    It.IsAny<CancellationToken>(),
                    It.IsAny<ICounterLogger?>(),
                    It.IsAny<ILatencyLogger?>(),
                    It.IsAny<ISequenceLogger?>(),
                    It.IsAny<SequenceGapDetector?>(),
                    It.IsAny<Action<int?>>(),
                    It.IsAny<CancellationToken>(),
                    It.IsAny<Action<string>>(),
                    It.IsAny<Action<string>>()))
                .Callback(() => callOrder.Add("Subscribe"))
                .Returns(Task.CompletedTask);

            var consumer = new WebSocketConsumer(
                mockCounterLogger.Object,
                mockLatencyLogger.Object,
                mockWsLoggerFactory.Object,
                mockLogger.Object,
                mockClient.Object,
                wsUrl,
                logToFile,
                null
            );

            using var cts = new CancellationTokenSource();
            await cts.CancelAsync();

            var connectedTcs = new TaskCompletionSource<bool>();
            // Act
            await consumer.StartConsumingAsync(connectedTcs, cts.Token);

            // Assert
            callOrder.Should().HaveCountGreaterOrEqualTo(2);
            callOrder[0].Should().Be("Register", "should register subscription before subscribing");
        }

        [Fact]
        public async Task StartConsumingAsync_ExecutionOrder_UnregistersAfterCompletion()
        {
            // Arrange
            var guid = Guid.NewGuid();
            var wsUrl = $"wss://test.com/stream/{guid}";
            var logToFile = false;
            var callOrder = new List<string>();

            mockClient
                .Setup(x => x.SubscribeAsync(
                    It.IsAny<Guid>(),
                    It.IsAny<string>(),
                    It.IsAny<string?>(),
                    It.IsAny<Func<string, Task>>(),
                    It.IsAny<TaskCompletionSource<bool>>(),
                    It.IsAny<CancellationToken>(),
                    It.IsAny<ICounterLogger?>(),
                    It.IsAny<ILatencyLogger?>(),
                    It.IsAny<ISequenceLogger?>()))
                .Callback(() => callOrder.Add("Subscribe"))
                .Returns(Task.CompletedTask);

            mockCounterLogger
                .Setup(x => x.UnregisterSubscription(guid))
                .Callback(() => callOrder.Add("Unregister"));

            var consumer = new WebSocketConsumer(
                mockCounterLogger.Object,
                mockLatencyLogger.Object,
                mockWsLoggerFactory.Object,
                mockLogger.Object,
                mockClient.Object,
                wsUrl,
                logToFile,
                null
            );

            using var cts = new CancellationTokenSource();
            await cts.CancelAsync();

            var connectedTcs = new TaskCompletionSource<bool>();

            // Act
            await consumer.StartConsumingAsync(connectedTcs, cts.Token);

            // Assert
            callOrder.Should().Contain("Unregister");
            var unregisterIndex = callOrder.IndexOf("Unregister");
            var subscribeIndex = callOrder.IndexOf("Subscribe");
            unregisterIndex.Should().BeGreaterThan(subscribeIndex, "should unregister after subscribing");
        }

        [Fact]
        public async Task StartConsumingAsync_DuringArbitrationHandover_SharesSameSequenceGapDetectorAcrossConnections()
        {
            // Arrange
            var guid = Guid.NewGuid();
            var wsUrl = $"wss://test.com/stream/{guid}";

            var capturedDetectors = new List<SequenceGapDetector?>();
            var callIndex = 0;
            var retiringRunTcs = new TaskCompletionSource();
            var incomingConnectedSignal = new TaskCompletionSource();
            Action<int?>? capturedOnNotice = null;

            mockClient
                .Setup(x => x.SubscribeAsync(
                    It.IsAny<Guid>(),
                    It.IsAny<string>(),
                    It.IsAny<string?>(),
                    It.IsAny<Func<string, Task<bool>>>(),
                    It.IsAny<TaskCompletionSource<bool>>(),
                    It.IsAny<CancellationToken>(),
                    It.IsAny<ICounterLogger?>(),
                    It.IsAny<ILatencyLogger?>(),
                    It.IsAny<ISequenceLogger?>(),
                    It.IsAny<SequenceGapDetector?>(),
                    It.IsAny<Action<int?>>(),
                    It.IsAny<CancellationToken>(),
                    It.IsAny<Action<string>>(),
                    It.IsAny<Action<string>>()))
                .Returns((Guid _, string _, string? _, Func<string, Task<bool>> _, TaskCompletionSource<bool> tcs, CancellationToken token, ICounterLogger? _, ILatencyLogger? _, ISequenceLogger? _, SequenceGapDetector? detector, Action<int?> onNotice, CancellationToken _, Action<string> _, Action<string> _) =>
                {
                    capturedDetectors.Add(detector);
                    tcs.TrySetResult(true);

                    if (Interlocked.Increment(ref callIndex) == 1)
                    {
                        capturedOnNotice = onNotice;
                        return retiringRunTcs.Task;
                    }

                    incomingConnectedSignal.TrySetResult();
                    return Task.Delay(Timeout.Infinite, token);
                });

            var consumer = new WebSocketConsumer(
                mockCounterLogger.Object,
                mockLatencyLogger.Object,
                mockWsLoggerFactory.Object,
                mockLogger.Object,
                mockClient.Object,
                wsUrl,
                false,
                null,
                mockSequenceLogger.Object
            );

            using var cts = new CancellationTokenSource();
            var connectedTcs = new TaskCompletionSource<bool>();

            // Act
            var consumeTask = consumer.StartConsumingAsync(connectedTcs, cts.Token);
            await connectedTcs.Task;

            capturedOnNotice.Should().NotBeNull("the retiring connection must report its onDisconnectNoticeReceived callback before arbitration can begin");
            capturedOnNotice!(null);

            await Task.WhenAny(incomingConnectedSignal.Task, Task.Delay(TimeSpan.FromSeconds(5)));
            retiringRunTcs.TrySetResult();

            await cts.CancelAsync();
            await Task.WhenAny(consumeTask, Task.Delay(TimeSpan.FromSeconds(5)));

            // Assert
            capturedDetectors.Should().HaveCountGreaterOrEqualTo(2, "both the retiring and incoming physical connections should have been started");
            capturedDetectors[0].Should().NotBeNull();
            capturedDetectors.Should().OnlyContain(d => ReferenceEquals(d, capturedDetectors[0]), "the same detector instance must be shared across an arbitration handover so the incoming connection isn't cold-started");
        }

        [Fact]
        public async Task StartConsumingAsync_ArbitrationConfirmation_RequiresDuplicateForEveryPerformanceId()
        {
            // Arrange
            var guid = Guid.NewGuid();
            var wsUrl = $"wss://test.com/stream/{guid}";

            var callIndex = 0;
            var retiringMessageHandler = default(Func<string, Task<bool>>);
            var incomingMessageHandler = default(Func<string, Task<bool>>);
            var retiringRunTcs = new TaskCompletionSource();
            var incomingConnectedSignal = new TaskCompletionSource();
            Action<int?>? capturedOnNotice = null;

            mockClient
                .Setup(x => x.SubscribeAsync(
                    It.IsAny<Guid>(),
                    It.IsAny<string>(),
                    It.IsAny<string?>(),
                    It.IsAny<Func<string, Task<bool>>>(),
                    It.IsAny<TaskCompletionSource<bool>>(),
                    It.IsAny<CancellationToken>(),
                    It.IsAny<ICounterLogger?>(),
                    It.IsAny<ILatencyLogger?>(),
                    It.IsAny<ISequenceLogger?>(),
                    It.IsAny<SequenceGapDetector?>(),
                    It.IsAny<Action<int?>>(),
                    It.IsAny<CancellationToken>(),
                    It.IsAny<Action<string>>(),
                    It.IsAny<Action<string>>()))
                .Returns((Guid _, string _, string? _, Func<string, Task<bool>> onMessage, TaskCompletionSource<bool> tcs, CancellationToken token, ICounterLogger? _, ILatencyLogger? _, ISequenceLogger? _, SequenceGapDetector? _, Action<int?> onNotice, CancellationToken _, Action<string> _, Action<string> _) =>
                {
                    tcs.TrySetResult(true);

                    if (Interlocked.Increment(ref callIndex) == 1)
                    {
                        retiringMessageHandler = onMessage;
                        capturedOnNotice = onNotice;
                        return retiringRunTcs.Task;
                    }

                    incomingMessageHandler = onMessage;
                    incomingConnectedSignal.TrySetResult();
                    return Task.Delay(Timeout.Infinite, token);
                });

            var mockObserver = new Mock<IWebSocketConsumerObserver>();
            var outcomeReceived = new TaskCompletionSource<ArbitrationOutcome>(TaskCreationOptions.RunContinuationsAsynchronously);
            mockObserver
                .Setup(o => o.OnArbitrationCompleted(It.IsAny<ArbitrationOutcome>()))
                .Callback<ArbitrationOutcome>(outcome => outcomeReceived.TrySetResult(outcome));

            var consumer = new WebSocketConsumer(
                mockCounterLogger.Object,
                mockLatencyLogger.Object,
                mockWsLoggerFactory.Object,
                mockLogger.Object,
                mockClient.Object,
                wsUrl,
                false,
                null,
                mockSequenceLogger.Object
            );
            consumer.Observer = mockObserver.Object;

            using var cts = new CancellationTokenSource();
            var connectedTcs = new TaskCompletionSource<bool>();

            // Act
            var consumeTask = consumer.StartConsumingAsync(connectedTcs, cts.Token);
            await connectedTcs.Task;

            capturedOnNotice.Should().NotBeNull();
            capturedOnNotice!(null);

            await Task.WhenAny(incomingConnectedSignal.Task, Task.Delay(TimeSpan.FromSeconds(5)));

            // Retiring connection delivers messages for two distinct PerformanceIds.
            const string messageA = "{\"PerformanceId\":\"PERF-A\",\"EventType\":\"Trade\",\"SequenceNumber\":1}";
            const string messageB = "{\"PerformanceId\":\"PERF-B\",\"EventType\":\"Trade\",\"SequenceNumber\":1}";
            await retiringMessageHandler!(messageA);
            await retiringMessageHandler!(messageB);

            // Incoming connection only echoes PERF-A - PERF-B was never proven caught-up.
            await incomingMessageHandler!(messageA);
            retiringRunTcs.TrySetResult();

            var capturedOutcome = await outcomeReceived.Task.WaitAsync(TimeSpan.FromSeconds(5));
            await cts.CancelAsync();
            await consumeTask.WaitAsync(TimeSpan.FromSeconds(5));

            // Assert
            capturedOutcome.Confirmed.Should().BeFalse(
                "PERF-B was delivered by the retiring connection but never echoed by the incoming one, so not every instrument has proven catch-up");
        }

        [Theory]
        [InlineData(false)]
        [InlineData(true)]
        public async Task StartConsumingAsync_SecondSequentialHandover_UsesItsOwnConfirmation(bool echoSecondMessage)
        {
            // Arrange - regression test: ArbitrationCoordinator is reused across every handover for a
            // consumer's lifetime, so a stale already-completed confirmation task from the FIRST
            // handover must not make the SECOND one resolve as confirmed without any real proof.
            var guid = Guid.NewGuid();
            var wsUrl = $"wss://test.com/stream/{guid}";

            var callIndex = 0;
            var initialMessageHandler = default(Func<string, Task<bool>>);
            var secondMessageHandler = default(Func<string, Task<bool>>);
            var thirdMessageHandler = default(Func<string, Task<bool>>);
            var initialRunTcs = new TaskCompletionSource();
            var secondRunTcs = new TaskCompletionSource();
            var secondConnectedSignal = new TaskCompletionSource();
            var thirdConnectedSignal = new TaskCompletionSource();
            Action<int?>? capturedFirstNotice = null;
            Action<int?>? capturedSecondNotice = null;

            mockClient
                .Setup(x => x.SubscribeAsync(
                    It.IsAny<Guid>(),
                    It.IsAny<string>(),
                    It.IsAny<string?>(),
                    It.IsAny<Func<string, Task<bool>>>(),
                    It.IsAny<TaskCompletionSource<bool>>(),
                    It.IsAny<CancellationToken>(),
                    It.IsAny<ICounterLogger?>(),
                    It.IsAny<ILatencyLogger?>(),
                    It.IsAny<ISequenceLogger?>(),
                    It.IsAny<SequenceGapDetector?>(),
                    It.IsAny<Action<int?>>(),
                    It.IsAny<CancellationToken>(),
                    It.IsAny<Action<string>>(),
                    It.IsAny<Action<string>>()))
                .Returns((Guid _, string _, string? _, Func<string, Task<bool>> onMessage, TaskCompletionSource<bool> tcs, CancellationToken token, ICounterLogger? _, ILatencyLogger? _, ISequenceLogger? _, SequenceGapDetector? _, Action<int?> onNotice, CancellationToken gracefulClose, Action<string> _, Action<string> _) =>
                {
                    tcs.TrySetResult(true);

                    switch (Interlocked.Increment(ref callIndex))
                    {
                        case 1:
                            initialMessageHandler = onMessage;
                            capturedFirstNotice = onNotice;
                            return initialRunTcs.Task;
                        case 2:
                            secondMessageHandler = onMessage;
                            capturedSecondNotice = onNotice;
                            gracefulClose.Register(() => secondRunTcs.TrySetResult());
                            secondConnectedSignal.TrySetResult();
                            return secondRunTcs.Task;
                        default:
                            thirdMessageHandler = onMessage;
                            thirdConnectedSignal.TrySetResult();
                            return Task.Delay(Timeout.Infinite, token);
                    }
                });

            var mockObserver = new Mock<IWebSocketConsumerObserver>();
            var capturedOutcomes = new List<ArbitrationOutcome>();
            var secondOutcome = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
            mockObserver
                .Setup(o => o.OnArbitrationCompleted(It.IsAny<ArbitrationOutcome>()))
                .Callback<ArbitrationOutcome>(outcome =>
                {
                    capturedOutcomes.Add(outcome);
                    if (capturedOutcomes.Count == 2)
                    {
                        secondOutcome.TrySetResult();
                    }
                });

            var consumer = new WebSocketConsumer(
                mockCounterLogger.Object,
                mockLatencyLogger.Object,
                mockWsLoggerFactory.Object,
                mockLogger.Object,
                mockClient.Object,
                wsUrl,
                false,
                null,
                mockSequenceLogger.Object
            );
            consumer.Observer = mockObserver.Object;

            using var cts = new CancellationTokenSource();
            var connectedTcs = new TaskCompletionSource<bool>();

            // Act - first handover: retiring delivers PERF-A, incoming echoes it back - genuinely confirmed.
            var consumeTask = consumer.StartConsumingAsync(connectedTcs, cts.Token);
            await connectedTcs.Task;

            capturedFirstNotice.Should().NotBeNull();
            capturedFirstNotice!(null);

            await secondConnectedSignal.Task.WaitAsync(TimeSpan.FromSeconds(5));

            const string messageA = "{\"PerformanceId\":\"PERF-A\",\"EventType\":\"Trade\",\"SequenceNumber\":1}";
            await initialMessageHandler!(messageA);
            await secondMessageHandler!(messageA);
            initialRunTcs.TrySetResult();

            capturedSecondNotice.Should().NotBeNull();
            capturedSecondNotice!(null);

            await thirdConnectedSignal.Task.WaitAsync(TimeSpan.FromSeconds(5));

            const string messageC = "{\"PerformanceId\":\"PERF-C\",\"EventType\":\"Trade\",\"SequenceNumber\":1}";
            await secondMessageHandler!(messageC);
            if (echoSecondMessage)
            {
                await thirdMessageHandler!(messageC);
            }
            else
            {
                secondRunTcs.TrySetResult();
            }

            await secondOutcome.Task.WaitAsync(TimeSpan.FromSeconds(5));
            await cts.CancelAsync();
            await consumeTask.WaitAsync(TimeSpan.FromSeconds(5));

            // Assert
            capturedOutcomes.Should().HaveCount(2);
            capturedOutcomes[0].Confirmed.Should().BeTrue("the first handover genuinely echoed PERF-A");
            capturedOutcomes[1].Confirmed.Should().Be(echoSecondMessage);
        }

        [Fact]
        public async Task StartConsumingAsync_WithUnexpectedDisconnection_NotifiesObserverAsRetriesExhausted()
        {
            // Arrange
            var guid = Guid.NewGuid();
            var wsUrl = $"wss://test.com/stream/{guid}";
            var logToFile = true;

            mockClient
                .Setup(x => x.SubscribeAsync(
                    It.IsAny<Guid>(),
                    It.IsAny<string>(),
                    It.IsAny<string?>(),
                    It.IsAny<Func<string, Task<bool>>>(),
                    It.IsAny<TaskCompletionSource<bool>>(),
                    It.IsAny<CancellationToken>(),
                    It.IsAny<ICounterLogger?>(),
                    It.IsAny<ILatencyLogger?>(),
                    It.IsAny<ISequenceLogger?>(),
                    It.IsAny<SequenceGapDetector?>(),
                    It.IsAny<Action<int?>>(),
                    It.IsAny<CancellationToken>(),
                    It.IsAny<Action<string>>(),
                    It.IsAny<Action<string>>()))
                .Returns(async () =>
                {
                    await Task.Delay(100);
                    throw new Exception("WebSocket connection lost unexpectedly");
                });

            var consumer = new WebSocketConsumer(
                mockCounterLogger.Object,
                mockLatencyLogger.Object,
                mockWsLoggerFactory.Object,
                mockLogger.Object,
                mockClient.Object,
                wsUrl,
                logToFile,
                null
            );

            var mockObserver = new Mock<IWebSocketConsumerObserver>();
            consumer.Observer = mockObserver.Object;

            using var cts = new CancellationTokenSource();

            var connectedTcs = new TaskCompletionSource<bool>();

            // Act
            var consumeTask = consumer.StartConsumingAsync(connectedTcs, cts.Token);
            await consumeTask;

            // Assert
            mockObserver.Verify(x => x.OnDisconnected(guid, null, wsUrl, "RetriesExhausted"), Times.Once);
        }
    }
}