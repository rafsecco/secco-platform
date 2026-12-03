using Testcontainers.MsSql;

namespace Secco.SDK.Testing;

/// <summary>
/// O SQL Server do processo de teste (ADR-0063): sobe uma vez, na primeira factory que pedir, e
/// serve a todas as factories do processo. Cada factory isola os próprios bancos pelo sufixo do
/// <see cref="SeccoSqlServerInstance"/>, como no modo externo.
/// <para>
/// O container vive enquanto o processo vive. Quem o remove é o Ryuk do Testcontainers; um handler
/// de <see cref="AppDomain.ProcessExit"/> tenta pará-lo antes, para o caso de o Ryuk estar desligado.
/// </para>
/// </summary>
internal sealed class SeccoSharedSqlServer
{
	/// <summary>
	/// Imagem fixada explicitamente: o construtor sem parâmetros do <c>MsSqlBuilder</c> está
	/// obsoleto e some numa versão futura do Testcontainers. É a mesma imagem que ele usava.
	/// </summary>
	internal const string DefaultImage = "mcr.microsoft.com/mssql/server:2022-CU14-ubuntu-22.04";

	/// <summary>Quanto o encerramento do processo espera o container parar antes de desistir.</summary>
	private static readonly TimeSpan StopOnExitTimeout = TimeSpan.FromSeconds(15);

	private readonly Func<Task<string>> _start;
	private readonly Lock _sync = new();
	private Task<string>? _serverConnectionString;

	/// <summary>Construtor para teste: recebe a subida em vez de criar um container.</summary>
	/// <param name="start">Sobe o servidor e devolve a connection string dele (database default).</param>
	internal SeccoSharedSqlServer(Func<Task<string>> start)
	{
		ArgumentNullException.ThrowIfNull(start);

		_start = start;
	}

	/// <summary>A instância única do processo, apoiada num container do Testcontainers.</summary>
	public static SeccoSharedSqlServer Process { get; } = new(StartContainerAsync);

	/// <summary>
	/// Connection string do servidor, subindo-o na primeira chamada. As chamadas seguintes, inclusive
	/// as concorrentes, recebem a mesma subida. Se ela falhar, a falha vale para todas as factories
	/// do processo: as tentativas já aconteceram dentro dela, e repeti-las a cada classe só multiplicaria
	/// a espera.
	/// </summary>
	public Task<string> GetServerConnectionStringAsync()
	{
		lock (_sync)
		{
			// Task.Run: a subida não herda o contexto de sincronização do xUnit da primeira factory.
			return _serverConnectionString ??= Task.Run(_start);
		}
	}

	private static async Task<string> StartContainerAsync()
	{
		MsSqlContainer? container = null;

		try
		{
			await SeccoSqlServerInstance.StartWithRetryAsync(
				async () =>
				{
					if (container is not null)
					{
						// Container da tentativa anterior que falhou: descartado, nunca reaproveitado
						await container.DisposeAsync();
					}

					container = new MsSqlBuilder(DefaultImage).Build();
					await container.StartAsync();
				},
				SeccoSqlServerInstance.MaxStartAttempts);
		}
		catch (AggregateException)
		{
			if (container is not null)
			{
				await container.DisposeAsync();
			}

			throw;
		}

		var started = container!;
		AppDomain.CurrentDomain.ProcessExit += (_, _) => StopOnExit(started);

		return started.GetConnectionString();
	}

	/// <summary>
	/// Para o container no encerramento do processo, sem garantia: o host de teste pode ser morto
	/// antes. É o que evita o container sobrar quando o Ryuk está desligado.
	/// </summary>
	/// <param name="container">Container do processo.</param>
	private static void StopOnExit(MsSqlContainer container)
	{
#pragma warning disable CA1031 // Encerramento best-effort: nenhuma falha aqui pode mudar o resultado da suíte.
		try
		{
			container.DisposeAsync().AsTask().Wait(StopOnExitTimeout);
		}
		catch (Exception)
		{
			// O Ryuk, quando ligado, remove o container de qualquer forma.
		}
#pragma warning restore CA1031
	}
}
