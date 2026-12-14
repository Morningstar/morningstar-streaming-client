using System.Net;
using Avro;
using Avro.Generic;
using Avro.IO;
using FluentAssertions;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using Moq;
using Morningstar.Streaming.Client.Helpers;
using Morningstar.Streaming.Client.Services.TokenProvider;
using Morningstar.Streaming.Domain;
using Morningstar.Streaming.Domain.Config;
using Newtonsoft.Json.Linq;
using AvroBinaryDeserializerService = Morningstar.Streaming.Client.Services.AvroBinaryDeserializer.AvroBinaryDeserializer;

namespace Morningstar.Streaming.Client.Tests.ServiceTests
{
    public class AvroBinaryDeserializerTests
    {
        // A cut-down ClientMessage schema, as served by the streaming/schema endpoint (camelCase fields).
        private const string ClientSchemaJson = """
            {
              "type": "record", "name": "ClientMessage", "namespace": "com.morningstar.rtd.data.polarisclient",
              "fields": [
                { "name": "performanceId", "type": ["null", "string"], "default": null },
                { "name": "sequenceNumber", "type": ["null", "long"], "default": null },
                { "name": "eventType", "type": ["null", "string"], "default": null },
                { "name": "publishTime", "type": ["null", "long"], "default": null }
              ]
            }
            """;

        private readonly AvroBinaryDeserializerService deserializer;

        public AvroBinaryDeserializerTests()
        {
            var apiHelper = new Mock<IApiHelper>();
            apiHelper
                .Setup(x => x.ProcessRequestAsync<StreamResponse>(It.IsAny<string>(), HttpMethod.Get, It.IsAny<List<KeyValuePair<string, string>>?>(), null))
                .ReturnsAsync(new StreamResponse { StatusCode = HttpStatusCode.OK, Schema = ClientSchemaJson });

            var tokenProvider = new Mock<ITokenProvider>();
            tokenProvider.Setup(x => x.CreateBearerTokenAsync()).ReturnsAsync("Bearer token");

            deserializer = new AvroBinaryDeserializerService(
                apiHelper.Object,
                Options.Create(new AppConfig()),
                Mock.Of<ILogger<AvroBinaryDeserializerService>>(),
                tokenProvider.Object);
        }

        [Fact]
        public async Task DeserializeAsync_DecodesHeaderlessFrameFromFirstByte()
        {
            var frame = Encode(record =>
            {
                record.Add("performanceId", "0P0000038R");
                record.Add("sequenceNumber", 42L);
                record.Add("eventType", "Trade");
                record.Add("publishTime", 1_700_000_000_000_000_000L);
            });

            var json = JObject.Parse((await deserializer.DeserializeAsync<string>(frame))!);

            json["performanceId"]!.Value<string>().Should().Be("0P0000038R");
            json["sequenceNumber"]!.Value<long>().Should().Be(42);
            json["eventType"]!.Value<string>().Should().Be("Trade");
            json["publishTime"]!.Value<long>().Should().Be(1_700_000_000_000_000_000L);
        }

        [Fact]
        public async Task DeserializeAsync_DecodesFrameWhoseFirstByteIsZero()
        {
            // A heartbeat has no performanceId, so its first byte is 0x00 (the null branch);
            // it must not be mistaken for a header and skipped.
            var frame = Encode(record => record.Add("eventType", "HeartBeat"));
            frame[0].Should().Be(0x00);

            var json = JObject.Parse((await deserializer.DeserializeAsync<string>(frame))!);

            json["eventType"]!.Value<string>().Should().Be("HeartBeat");
            json["performanceId"]!.Type.Should().Be(JTokenType.Null);
        }

        [Fact]
        public async Task DeserializeAsync_WithEmptyFrame_Throws()
        {
            var act = () => deserializer.DeserializeAsync<string>([]);

            await act.Should().ThrowAsync<InvalidOperationException>();
        }

        private static byte[] Encode(Action<GenericRecord> fill)
        {
            var schema = (RecordSchema)Schema.Parse(ClientSchemaJson);
            var record = new GenericRecord(schema);
            fill(record);

            using var stream = new MemoryStream();
            var encoder = new BinaryEncoder(stream);
            new GenericDatumWriter<GenericRecord>(schema).Write(record, encoder);
            encoder.Flush();
            return stream.ToArray();
        }
    }
}
