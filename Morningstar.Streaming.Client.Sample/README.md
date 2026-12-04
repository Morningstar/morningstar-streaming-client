# Morningstar Streaming Client - Sample Application

This is a complete working example demonstrating how to use the **Morningstar.Streaming.Client** and **Morningstar.Streaming.Domain** libraries in a standalone console application.

## What This Example Demonstrates

- ✅ Setting up dependency injection in a console app
- ✅ Configuring services using `appsettings.json`
- ✅ Registering Morningstar Streaming Client services
- ✅ Working with the `ICanaryService` interface
- ✅ Creating and managing Level 1 subscriptions
- ✅ Creating and managing Level 2 subscriptions
- ✅ Optional telemetry: throughput, latency, and **message sequence integrity** logging
- ✅ Proper logging with Serilog
- ✅ Error handling best practices

## Prerequisites

- .NET 8.0 SDK or later
- Valid Morningstar Streaming API credentials and access token
- Configured `appsettings.json` with your API endpoints

## Getting Started

### 1. Configure appsettings.json

Update the `appsettings.json` file with your actual Morningstar Streaming API configuration:

```json
{
  "AppConfig": {
    "StreamingApiBaseAddress": "https://streaming.morningstar.com",
    "OAuthAddress": "https://www.us-api.morningstar.com/token/oauth/",
    "LogMessages": false,
    "LogMessagesPath": "logs"
  },
  "EndpointConfig": {
    "Level1UrlAddress": "direct-web-services/v1/streaming/level-1",
    "Level2UrlAddress": "direct-web-services/v1/streaming/level-2"
  }
}
```

### 2. Build the Project

```bash
dotnet build
```

### 3. Run the Application

The sample runs **Level 1** by default. To switch to Level 2, change the `ExampleType` argument in `Main` inside `Program.cs`:

```csharp
// Run Level 1 (default)
await RunExampleAsync(host.Services, ExampleType.Level1);

// Run Level 2 instead — change to:
await RunExampleAsync(host.Services, ExampleType.Level2);
```

Then run:

```bash
dotnet run
```

### 4. How these services interact with our Streaming Api

The Morningstar Streaming Client library provides a layered architecture that simplifies working with real-time market data streams.

#### Architecture Overview

```
┌─────────────┐      ┌──────────────────┐      ┌─────────────────┐      ┌──────────────┐
│   Your App  │ ───> │  CanaryService   │ ───> │ StreamingApi    │ ───> │  WebSocket   │
│             │      │                  │      │     Client      │      │  Connection  │
└─────────────┘      └──────────────────┘      └─────────────────┘      └──────────────┘
```

#### Workflow

**1. Request a Subscription**
- You define what data you want (securities, event types, duration)
- Submit the request through the Canary service

**2. Stream Creation**
- The service authenticates your request using OAuth credentials
- Registers your subscription with the Streaming API
- Receives connection details for real-time data delivery

**3. Real-Time Data Delivery**
- WebSocket connection is automatically established and maintained
- Market data events flow continuously to your application
- Connection health is monitored with automatic heartbeat handling

**4. Automatic Reliability**
- Failed connections are retried automatically with exponential backoff
- Successful reconnections reset retry counters for long-running streams
- Graceful shutdown when you stop a subscription or on cancellation

**5. Subscription Lifecycle**
- Track all active subscriptions
- Stop individual or all subscriptions as needed
- Automatic cleanup of resources and connections

#### Key Components

| Component | Responsibility |
|---------|---------|
| **Canary Service** | High-level API for managing subscription lifecycle |
| **Streaming API Client** | Communicates with Morningstar API endpoints |
| **WebSocket Connection** | Maintains persistent connection for real-time data |
| **Token Provider** | Handles OAuth authentication and token management |
| **OAuth Provider** | Supplies your API credentials securely |

#### What the Library Handles for You

- ✅ **Authentication**: Automatic OAuth token fetching, caching, and refresh
- ✅ **Connection Management**: Establishes and maintains WebSocket connections
- ✅ **Reliability**: Automatic reconnection with configurable retry logic
- ✅ **Health Monitoring**: Server heartbeat detection and timeout handling
- ✅ **Resource Cleanup**: Proper disposal of connections and background tasks

You focus on defining what data you need and how to process it—the library handles the complexity of maintaining reliable, authenticated, real-time connections.

#### OpenAPI Specification
**Full API documentation** available at [https://streaming.morningstar.com/direct-web-services/swagger/index.html](https://streaming.morningstar.com/direct-web-services/swagger/index.html)

## Extending This Example

### Adding Your Own Logic

To create a subscription with real data, run the subscription code in `Program.cs` and provide:

1. **OAuth Credentials**: Update the `ExampleOAuthProvider` with your Morningstar API credentials or Implement your own OAuthProvider implementation
2. **Investment Identifiers**: Specify the securities you want to track
3. **Duration**: How long the subscription should run

#### Configuring OAuth Authentication

The sample includes an `ExampleOAuthProvider` that you can update with your Morningstar API credentials as a quick start test. 
It is recommended to implement your own OAuthProvider implementation to retrieve your Morningstar API credentials from a secure key vault or secrets manager.
The `ITokenProvider` service will use these credentials to automatically fetch and manage OAuth bearer tokens.

**Update ExampleOAuthProvider.cs:**

```csharp
public class ExampleOAuthProvider : IOAuthProvider
{
    public Task<OAuthSecret> GetOAuthSecretAsync()
    {
        // TODO: Implement your custom logic to retrieve credentials from a secure store
        // Examples: Azure Key Vault, AWS Secrets Manager, environment variables, etc.
        
        var secret = new OAuthSecret
        {
            UserName = "{YOUR_USERNAME}",  // Replace with your Morningstar API username
            Password = "{YOUR_PASSWORD}"   // Replace with your Morningstar API password
        };
        return Task.FromResult(secret);
    }
}
```

**Best Practices:**
- ✅ **Avoid hardcoding credentials** in source code

**How it works:**
1. Your `IOAuthProvider` returns credentials via `GetOAuthSecretAsync()`
2. `ITokenProvider` uses these credentials to call the Morningstar OAuth endpoint
3. The resulting bearer token is cached and automatically refreshed as needed
4. All API and WebSocket requests include the valid token in Authorization headers

#### Creating Subscriptions

The sample uses a single `RunExampleAsync` method with an `ExampleType` parameter to handle both Level 1 and Level 2. Example for Level 1:

```csharp
var subscriptionRequest = new StartSubscriptionRequest
{
    Stream = new StreamRequest
    {
        Investments = new List<Investments>
        {
            new Investments
            {
                IdType = "PerformanceId",
                Ids = new List<string> { "0P0000038R" }
            }
        },
        EventTypes = new[]
        {
            EventTypes.AggregateSummary,
            EventTypes.Auction,
            EventTypes.Close,
            EventTypes.IndexTick,
            EventTypes.InstrumentPerformanceStatistics,
            EventTypes.LastPrice,
            EventTypes.MidPrice,
            EventTypes.NAVPrice,
            EventTypes.OHLPrice,
            EventTypes.SettlementPrice,
            EventTypes.SpreadStatistics,
            EventTypes.Status,
            EventTypes.TopOfBook,
            EventTypes.Trade,
            EventTypes.TradeCancellation,
            EventTypes.TradeCorrection
        },
        // Request a one-time snapshot of current data for all requested investments and event
        // types, delivered before any live streaming data begins. Defaults to false if omitted.
        IncludeSnapshot = true
    },
    DurationSeconds = 300, // Run for 5 minutes
    StreamingFormat = "avro",
    Purpose = "Streaming Client Sample"
};

var response = await canaryService.StartLevel1SubscriptionAsync(subscriptionRequest);
```

### Creating Level 2 Subscriptions

Level 2 subscriptions provide market-by-price/order-book data via the Level 2 endpoint. To run Level 2 in the sample, change the `ExampleType` argument in `Main` to `ExampleType.Level2`. The same `RunExampleAsync` method handles both levels.

Example:

```csharp
var subscriptionRequest = new StartSubscriptionRequest
{
    Stream = new StreamRequest
    {
        Investments = new List<Investments>
        {
            new Investments
            {
                IdType = "PerformanceId",
                Ids = new List<string> { "0P000090RG", "0P0000T29L" }
            }
        },
        EventTypes = new[] { EventTypes.MarketByPrice }
    },
    DurationSeconds = 300, // Run for 5 minutes
    StreamingFormat = "avro",
    Purpose = "Streaming Client Sample Level 2"
};

var response = await canaryService.StartLevel2SubscriptionAsync(subscriptionRequest);
```

Note: Level 2 responses only include a `realtime` array. The `delayed` field is not present in the response:

```json
{
  "subscriptions": {
    "realtime": [
      "wss://.../streaming/subscriptions/<guid>"
    ]
  }
}
```

### Processing WebSocket Messages

The library automatically handles WebSocket connections. To process messages:

1. Subscribe to the appropriate events
2. Implement custom message handlers

### Adding Background Processing

To run subscriptions in the background:

```csharp
services.Configure<AppConfig>(context.Configuration.GetSection("AppConfig"));
services.Configure<EndpointConfig>(context.Configuration.GetSection("EndpointConfig"));

// Register example OAuth provider for your authentication
services.AddSingleton<IOAuthProvider, ExampleOAuthProvider>();

// Optional: If you want to log out counters and latency, uncomment the following services. Otherwise, you can omit these or replace them with your own implementations.
//services.AddTransient<ICounterLogger, CounterLogger>();
//services.AddTransient<ILatencyLogger, LatencyLogger>();

// Optional: If you want to track message sequence integrity (out-of-order, duplicate, missing, recovered, expired), uncomment the following line or replace it with your own implementation:
//services.AddTransient<ISequenceLogger, SequenceLogger>();

// Optional: If you want to observe disconnect and reconnect lifecycle events (e.g. to record your own metrics), uncomment the following line:
//services.AddHostedService<WebSocketLifecycleMetricLogger>();

// Register all Morningstar Streaming Client services using the extension method
services.AddStreamingServices();
```

This adds the `CounterLogger` as a background service that logs metrics.

### Tracking Message Sequence Integrity

The client classifies every message against the last-seen sequence numbers for its
`(PerformanceId, event type)` key and reports the result to an optional `ISequenceLogger`.
The included `SequenceLogger` sample aggregates these classifications per subscription and, on
each flush (driven by the client's telemetry loop), emits counter metrics and a summary log line.

Register it via dependency injection to enable it:

```csharp
//services.AddTransient<ISequenceLogger, SequenceLogger>();
```

It emits the following counter metrics (meter name `SequenceLogger`), each tagged with
`subscription_id`, `purpose`, and `format`:

| Metric | Meaning |
|---|---|
| `messages_out_of_order_total` | Messages that arrived below the current high-water mark (late arrivals). |
| `messages_duplicate_total` | Messages whose sequence number was already seen. |
| `messages_missing_total` | Newly-detected skipped sequences (counted by gap size). |
| `messages_recovered_total` | Late arrivals that filled a previously-missing sequence. |
| `messages_missing_expired_total` | Gaps pruned unfilled, or arrivals older than the tracked window (by gap size). |
| `messages_unclassified_total` | Messages lacking the sequence number, PerformanceId, or event type needed to classify. |
| `messages_sequence_reset_total` | The sequence number has been reset to 1. |

Provide your own `ISequenceLogger` implementation to forward these to your own metrics backend.

Note that sequence numbers will be reset to 1 from time to time. This is expected behaviour and does not indicate an error.

## Common Use Cases

### 1. Request Multiple Performance Ids

```csharp
streamRequest = new StreamRequest
{
    Investments = new List<Investments>
    {
        new Investments
        { 
            IdType = "PerformanceId",
            Ids = new List<string> { "0P000003PE" }
        }
    },
},
```

### 2. Request Multiple Event Types
```csharp
EventTypes = new[]
{
    EventTypes.AggregateSummary,
    EventTypes.Auction,
    EventTypes.Close,
    EventTypes.IndexTick,
    EventTypes.InstrumentPerformanceStatistics,
    EventTypes.LastPrice,
    EventTypes.MidPrice,
    EventTypes.NAVPrice,
    EventTypes.OHLPrice,
    EventTypes.SettlementPrice,
    EventTypes.SpreadStatistics,
    EventTypes.Status,
    EventTypes.TopOfBook,
    EventTypes.Trade,
    EventTypes.TradeCancellation,
    EventTypes.TradeCorrection
}
```

### 3. Requesting an Initial Snapshot

Set `IncludeSnapshot` to `true` to receive a one-time snapshot of current data for all requested
investments and event types before live streaming data begins. This is useful when you need the
current state of the data immediately rather than waiting for the next live update. It defaults to
`false` (no snapshot) when omitted.

```csharp
streamRequest = new StreamRequest
{
    Investments = new List<Investments>
    {
        new Investments
        {
            IdType = "PerformanceId",
            Ids = new List<string> { "0P000003PE" }
        }
    },
    EventTypes = new[] { EventTypes.LastPrice },
    IncludeSnapshot = true
};
```

### 4. Long-Running Subscriptions

```csharp
var request = new StartSubscriptionRequest
{
    Stream = streamRequest,
    DurationSeconds = 3600 // 1 hour
};
```

### 5. Managing Multiple Subscriptions

```csharp
var sub1 = await canaryService.StartLevel1SubscriptionAsync(request1);
var sub2 = await canaryService.StartLevel1SubscriptionAsync(request2);

// Check all active subscriptions
var active = canaryService.GetActiveSubscriptions();
Console.WriteLine($"Active: {active.Count}");

// Stop specific subscription
await canaryService.StopSubscriptionAsync(sub1.SubscriptionGuid.Value);
```

## Logging

The example uses Serilog with:
- **Console output**: Real-time logging to the console
- **File output**: Logs saved to `{LogMessagesPath}/ws-subscription-{guid}.txt`

Configure logging in `appsettings.json`:

```json
{
  "Serilog": {
    "MinimumLevel": {
      "Default": "Information",
      "Override": {
        "Microsoft": "Warning"
      }
    }
  }
}

"AppConfig": {
    "LogMessages": false,
    "LogMessagesPath": "logs"
  }
```

## Troubleshooting

### "Configuration section not found"
- Ensure `appsettings.json` is being copied to the output directory
- Check that section names match exactly (case-sensitive)

### "Unable to resolve service"
- Verify `services.AddSingleton<IOAuthProvider, {YourOAuthProviderImplementation}>();` is registered
- Verify `services.AddStreamingServices()` is called
- Check that all required configuration sections are registered

### "Authentication failed"
- Validate your access token is current and not expired
- Check that the token has the correct permissions/scopes

## Next Steps

After understanding this example, you can:

1. **Integrate into your own application** - Copy the service registration pattern
2. **Customize the data processing** - Add your own WebSocket message handlers
3. **Add business logic** - Build features on top of the subscription data

## Additional Resources

- See `..\README.md` for detailed API documentation
- Check the `Morningstar.Streaming.Domain` project for all available models and contracts
- **OpenAPI Specification**: Full API documentation available at [https://streaming.morningstar.com/direct-web-services/swagger/index.html](https://streaming.morningstar.com/direct-web-services/swagger/index.html)

## Support

For questions about this example or the Morningstar Streaming Client libraries, please contact your Morningstar support team.
