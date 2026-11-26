using System.Text.Json;
using Confluent.Kafka;
using Microsoft.Extensions.Logging;

namespace PokerPlatform.Infrastructure.Kafka;

public sealed class KafkaProducer<TValue>(string bootstrapServers, ILogger logger) : IDisposable
{
    private readonly IProducer<string, string> _producer = new ProducerBuilder<string, string>(
        new ProducerConfig { BootstrapServers = bootstrapServers, Acks = Acks.All })
        .Build();

    public async Task PublishAsync(string topic, string key, TValue value, CancellationToken ct = default)
    {
        var message = new Message<string, string>
        {
            Key   = key,
            Value = JsonSerializer.Serialize(value)
        };
        var result = await _producer.ProduceAsync(topic, message, ct);
        logger.LogDebug("Published to {Topic}/{Partition}@{Offset}", topic, result.Partition, result.Offset);
    }

    public void Dispose() => _producer.Dispose();
}

public abstract class KafkaConsumerWorker<TValue>(
    string bootstrapServers,
    string groupId,
    string topic,
    ILogger logger) : Microsoft.Extensions.Hosting.BackgroundService
{
    protected abstract Task HandleAsync(string key, TValue value, CancellationToken ct);

    protected override async Task ExecuteAsync(CancellationToken ct)
    {
        using var consumer = new ConsumerBuilder<string, string>(new ConsumerConfig
        {
            BootstrapServers = bootstrapServers,
            GroupId          = groupId,
            AutoOffsetReset  = AutoOffsetReset.Earliest,
            EnableAutoCommit = false
        }).Build();

        consumer.Subscribe(topic);
        logger.LogInformation("Kafka consumer started: {Topic} (group: {Group})", topic, groupId);

        while (!ct.IsCancellationRequested)
        {
            try
            {
                var result = consumer.Consume(ct);
                var value  = JsonSerializer.Deserialize<TValue>(result.Message.Value);
                if (value is not null)
                    await HandleAsync(result.Message.Key, value, ct);
                consumer.Commit(result);
            }
            catch (OperationCanceledException) { break; }
            catch (Exception ex) { logger.LogError(ex, "Kafka consume error on {Topic}", topic); }
        }

        consumer.Close();
    }
}
