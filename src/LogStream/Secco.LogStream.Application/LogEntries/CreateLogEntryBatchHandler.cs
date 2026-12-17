using Secco.LogStream.Application.Ingestion;
using Secco.LogStream.Domain.LogEntries;
using Secco.SharedKernel.Results;

namespace Secco.LogStream.Application.LogEntries;

/// <summary>
/// Ingestão em lote, tudo-ou-nada na validação e no enfileiramento: sem espaço para o lote
/// inteiro, nenhum item entra, e o chamador que o repete não duplica registro (ADR-0034).
/// </summary>
public sealed class CreateLogEntryBatchHandler(ILogIngestionQueue queue, LogStreamIngestionOptions options)
{
	/// <summary>Executa o caso de uso.</summary>
	/// <param name="commands">Itens do lote.</param>
	public Result<IReadOnlyList<Guid>> Handle(IReadOnlyList<CreateLogEntryCommand> commands)
	{
		ArgumentNullException.ThrowIfNull(commands);

		if (commands.Count == 0)
		{
			return Result.Failure<IReadOnlyList<Guid>>(LogStreamErrors.LogEntries.BatchEmpty);
		}

		if (commands.Count > options.EffectiveMaxBatchSize)
		{
			return Result.Failure<IReadOnlyList<Guid>>(LogStreamErrors.LogEntries.BatchTooLarge(options.EffectiveMaxBatchSize));
		}

		foreach (var command in commands)
		{
			var validation = CreateLogEntryHandler.Validate(command, options);

			if (validation.IsFailure)
			{
				return Result.Failure<IReadOnlyList<Guid>>(validation.Error);
			}
		}

		var logEntries = commands
			.Select(command => new LogEntry(
				command.Level, command.Message!, command.StackTrace, command.CorrelationId,
				command.ServiceName, command.Category))
			.ToList();

		return queue.TryEnqueueBatch(logEntries) switch
		{
			EnqueueOutcome.Enqueued => logEntries.ConvertAll(logEntry => logEntry.Id),
			EnqueueOutcome.QueueFull => Result.Failure<IReadOnlyList<Guid>>(LogStreamErrors.Ingestion.QueueFull),
			_ => Result.Failure<IReadOnlyList<Guid>>(LogStreamErrors.Ingestion.TenantNotResolved),
		};
	}
}
