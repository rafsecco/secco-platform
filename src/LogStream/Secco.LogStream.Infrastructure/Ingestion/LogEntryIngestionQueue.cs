using Secco.LogStream.Application.Ingestion;
using Secco.LogStream.Domain.ApiCalls;
using Secco.LogStream.Domain.LogEntries;
using Secco.LogStream.Domain.LogProcesses;
using Secco.SDK.AspNetCore.Tenancy;

namespace Secco.LogStream.Infrastructure.Ingestion;

/// <summary>
/// Adaptador (escopo de request) da porta de ingestão: captura o tenant atual no
/// enfileiramento — o worker roda fora do request e precisa saber em qual banco gravar.
/// </summary>
internal sealed class LogEntryIngestionQueue(LogEntryIngestionChannel channel, ITenantContext tenantContext)
	: ILogIngestionQueue
{
	public EnqueueOutcome TryEnqueue(LogEntry logEntry)
	{
		ArgumentNullException.ThrowIfNull(logEntry);

		return Enqueue(tenantId => [new LogEntryWorkItem(tenantId, logEntry)]);
	}

	public EnqueueOutcome TryEnqueueBatch(IReadOnlyList<LogEntry> logEntries)
	{
		ArgumentNullException.ThrowIfNull(logEntries);

		return Enqueue(tenantId => [.. logEntries.Select(logEntry => new LogEntryWorkItem(tenantId, logEntry))]);
	}

	public EnqueueOutcome TryEnqueue(LogProcess logProcess)
	{
		ArgumentNullException.ThrowIfNull(logProcess);

		return Enqueue(tenantId => [new LogProcessWorkItem(tenantId, logProcess)]);
	}

	public EnqueueOutcome TryEnqueue(LogProcessDetail detail)
	{
		ArgumentNullException.ThrowIfNull(detail);

		return Enqueue(tenantId => [new LogProcessDetailWorkItem(tenantId, detail)]);
	}

	public EnqueueOutcome TryEnqueueBatch(IReadOnlyList<LogProcessDetail> details)
	{
		ArgumentNullException.ThrowIfNull(details);

		return Enqueue(tenantId => [.. details.Select(detail => new LogProcessDetailWorkItem(tenantId, detail))]);
	}

	public EnqueueOutcome TryEnqueue(ApiCallLog apiCallLog)
	{
		ArgumentNullException.ThrowIfNull(apiCallLog);

		return Enqueue(tenantId => [new ApiCallLogWorkItem(tenantId, apiCallLog)]);
	}

	private EnqueueOutcome Enqueue(Func<Guid, IReadOnlyList<IngestionWorkItem>> workItemsFactory)
	{
		if (tenantContext.TenantId is not { } tenantId)
		{
			return EnqueueOutcome.TenantNotResolved;
		}

		return channel.TryWrite(workItemsFactory(tenantId))
			? EnqueueOutcome.Enqueued
			: EnqueueOutcome.QueueFull;
	}
}
