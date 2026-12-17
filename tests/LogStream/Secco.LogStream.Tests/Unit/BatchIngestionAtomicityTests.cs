using FluentAssertions;
using Secco.LogStream.Application;
using Secco.LogStream.Application.Ingestion;
using Secco.LogStream.Application.LogEntries;
using Secco.LogStream.Application.LogProcesses;
using Secco.LogStream.Domain.LogEntries;
using Secco.LogStream.Infrastructure.Ingestion;
using Secco.SDK.AspNetCore.Tenancy;
using Xunit;

namespace Secco.LogStream.Tests.Unit;

/// <summary>
/// O lote entra inteiro na fila ou não entra (ADR-0034): um <c>503</c> com parte do lote aceita
/// faria o chamador que o repete duplicar o que já tinha entrado.
/// </summary>
public class BatchIngestionAtomicityTests
{
	private static readonly Guid Tenant = Guid.NewGuid();

	[Fact]
	public void Lote_QueNaoCabeNaFila_NaoDeixaNenhumItemERepetirNaoDuplica()
	{
		var options = new LogStreamIngestionOptions { QueueCapacity = 5, MaxBatchSize = 5 };
		var channel = new LogEntryIngestionChannel(options);
		var queue = new LogEntryIngestionQueue(channel, new FakeTenantContext());
		var handler = new CreateLogEntryBatchHandler(queue, options);
		var batch = Enumerable.Range(1, 4).Select(i => new CreateLogEntryCommand(LogEntryLevel.Information, $"lote {i}")).ToList();
		handler.Handle([.. batch.Take(2)]).IsSuccess.Should().BeTrue();

		// Cabem 3 dos 4
		handler.Handle(batch).Error.Should().Be(LogStreamErrors.Ingestion.QueueFull);

		channel.Reader.Count.Should().Be(2, "o lote recusado não pode deixar itens na fila");

		Drain(channel);
		handler.Handle(batch).IsSuccess.Should().BeTrue();
		channel.Reader.Count.Should().Be(4);
	}

	[Fact]
	public void LoteDeDetails_QueNaoCabeNaFila_NaoDeixaNenhumItem()
	{
		var options = new LogStreamIngestionOptions { QueueCapacity = 3, MaxBatchSize = 3 };
		var channel = new LogEntryIngestionChannel(options);
		var handler = new CreateLogProcessDetailHandler(new LogEntryIngestionQueue(channel, new FakeTenantContext()), options);
		var processId = Guid.NewGuid();
		var batch = Enumerable.Range(1, 3).Select(i => new CreateLogProcessDetailCommand(LogEntryLevel.Information, $"passo {i}")).ToList();
		handler.Handle(processId, batch[0]).IsSuccess.Should().BeTrue();

		handler.HandleBatch(processId, batch).Error.Should().Be(LogStreamErrors.Ingestion.QueueFull);

		channel.Reader.Count.Should().Be(1, "o lote recusado não pode deixar itens na fila");
	}

	[Fact]
	public void Lote_MaiorQueAFila_Responde400ENao503Eterno()
	{
		var options = new LogStreamIngestionOptions { QueueCapacity = 3, MaxBatchSize = 500 };
		var queue = new LogEntryIngestionQueue(new LogEntryIngestionChannel(options), new FakeTenantContext());
		var entries = Enumerable.Range(1, 4).Select(i => new CreateLogEntryCommand(LogEntryLevel.Information, $"{i}")).ToList();
		var details = Enumerable.Range(1, 4).Select(i => new CreateLogProcessDetailCommand(LogEntryLevel.Information, $"{i}")).ToList();

		new CreateLogEntryBatchHandler(queue, options).Handle(entries).Error
			.Should().Be(LogStreamErrors.LogEntries.BatchTooLarge(3));
		new CreateLogProcessDetailHandler(queue, options).HandleBatch(Guid.NewGuid(), details).Error
			.Should().Be(LogStreamErrors.LogEntries.BatchTooLarge(3));
	}

	[Fact]
	public async Task Lotes_ComEscritoresConcorrentes_EntramInteirosEContiguos()
	{
		const int batchSize = 7;
		var options = new LogStreamIngestionOptions { QueueCapacity = 20 };
		var channel = new LogEntryIngestionChannel(options);
		var queue = new LogEntryIngestionQueue(channel, new FakeTenantContext());
		var read = new List<IngestionWorkItem>();
		using var stop = new CancellationTokenSource();

		// Lê devagar: a fila fica perto de cheia, que é onde a corrida aconteceria
		var reader = Task.Run(async () =>
		{
			while (!stop.IsCancellationRequested || channel.Reader.Count > 0)
			{
				if (channel.Reader.TryRead(out var item))
				{
					read.Add(item);
				}
				else
				{
					await Task.Yield();
				}
			}
		});

		var accepted = await Task.WhenAll(Enumerable.Range(0, 8).Select(writer => Task.Run(() =>
		{
			var count = 0;

			for (var round = 0; round < 20_000; round++)
			{
				var isBatch = (writer + round) % 2 == 0;
				var outcome = isBatch
					? queue.TryEnqueueBatch(NewBatch($"{writer}/{round}", batchSize))
					: queue.TryEnqueue(new LogEntry(LogEntryLevel.Information, "avulso"));
				count += outcome == EnqueueOutcome.Enqueued ? (isBatch ? batchSize : 1) : 0;
			}

			return count;
		})));
		await stop.CancelAsync();
		await reader;

		read.Should().HaveCount(accepted.Sum());
		var messages = read.Cast<LogEntryWorkItem>().Select(item => item.LogEntry.Message).ToList();

		for (var index = 0; index < messages.Count; index++)
		{
			if (messages[index] == "avulso")
			{
				continue;
			}

			messages.Skip(index).Take(batchSize).Distinct().Should().ContainSingle();
			index += batchSize - 1;
		}
	}

	private static List<LogEntry> NewBatch(string message, int size) =>
		[.. Enumerable.Range(0, size).Select(_ => new LogEntry(LogEntryLevel.Information, message))];

	private static void Drain(LogEntryIngestionChannel channel)
	{
		while (channel.Reader.TryRead(out _))
		{
		}
	}

	private sealed class FakeTenantContext : ITenantContext
	{
		public Guid? TenantId => Tenant;

		public bool IsResolved => true;
	}
}
