using System.Security.Cryptography;
using System.Text.RegularExpressions;
using Microsoft.Data.SqlClient;

namespace Secco.SDK.Testing;

/// <summary>
/// A parte de uma factory de teste no SQL Server: o servidor é o container do processo, compartilhado
/// por todas as factories (padrão, ADR-0063), ou a instância externa apontada por
/// <c>SECCO_TEST_SQLSERVER</c>. Nos dois casos a factory é dona só dos databases que pediu: eles levam
/// o sufixo dela e são derrubados quando ela encerra.
/// <para>
/// É <c>internal</c> de propósito (ADR-0027): a superfície pública de um pacote sujeito a
/// semver (ADR-0009) fica mínima, e esta lógica permanece testável sem Docker.
/// </para>
/// </summary>
internal sealed partial class SeccoSqlServerInstance : IAsyncDisposable
{
	/// <summary>Variável que aponta para uma instância externa; vazia ou ausente = container do processo.</summary>
	internal const string ExternalInstanceVariable = "SECCO_TEST_SQLSERVER";

	private readonly string? _externalConnectionString;
	private readonly SeccoSharedSqlServer _sharedServer;
	private readonly HashSet<string> _resolvedDatabases = new(StringComparer.Ordinal);
	private readonly Lock _sync = new();
	private readonly string _suffix;
	private string? _serverConnectionString;

	public SeccoSqlServerInstance()
		: this(Environment.GetEnvironmentVariable(ExternalInstanceVariable), SeccoSharedSqlServer.Process)
	{
	}

	/// <summary>Construtor para teste: recebe o valor da variável em vez de lê-la do ambiente.</summary>
	internal SeccoSqlServerInstance(string? externalConnectionString)
		: this(externalConnectionString, SeccoSharedSqlServer.Process)
	{
	}

	/// <summary>Construtor para teste: recebe também o servidor compartilhado, que pode ser um dublê.</summary>
	internal SeccoSqlServerInstance(string? externalConnectionString, SeccoSharedSqlServer sharedServer)
	{
		ArgumentNullException.ThrowIfNull(sharedServer);

		// Nada sobe aqui, só no StartAsync: assim CONSTRUIR uma factory não toca o Docker, e os
		// testes desta base rodam sem daemon nenhum (ADR-0027).
		_externalConnectionString = string.IsNullOrWhiteSpace(externalConnectionString)
			? null
			: externalConnectionString;
		_serverConnectionString = _externalConnectionString;
		_sharedServer = sharedServer;

		// Sufixo por instância de factory: é ele que isola as factories que dividem um servidor,
		// seja o container do processo, seja a instância externa (ADR-0063).
		_suffix = Convert.ToHexString(RandomNumberGenerator.GetBytes(4)).ToLowerInvariant();
	}

	/// <summary>Verdadeiro quando a instância aponta para um servidor externo (nenhum container sobe).</summary>
	public bool UsesExternalInstance => _externalConnectionString is not null;

	/// <summary>Sufixo de execução aplicado a todo nome de database desta instância.</summary>
	public string Suffix => _suffix;

	/// <summary>
	/// Resolve o nome final do database (<c>&lt;base&gt;_&lt;sufixo&gt;</c>), validando o nome-base
	/// contra uma allowlist — <c>CREATE</c>/<c>DROP DATABASE</c> não aceitam parametrização,
	/// então a interpolação é inevitável e a validação é a mitigação correta (ADR-0020).
	/// </summary>
	/// <param name="databaseName">Nome-base do database, sem sufixo.</param>
	/// <exception cref="ArgumentException">Nome fora da allowlist.</exception>
	public string ResolveDatabaseName(string databaseName)
	{
		ArgumentException.ThrowIfNullOrWhiteSpace(databaseName);

		if (!DatabaseNamePattern().IsMatch(databaseName))
		{
			throw new ArgumentException(
				$"Nome de database inválido: '{databaseName}'. Aceito: minúsculas, dígitos e '_', "
				+ "começando por letra, no máximo 91 caracteres.",
				nameof(databaseName));
		}

		var resolved = $"{databaseName}_{_suffix}";

		lock (_sync)
		{
			_resolvedDatabases.Add(resolved);
		}

		return resolved;
	}

	/// <summary>Connection string apontando para um database desta instância.</summary>
	/// <param name="databaseName">Nome-base do database, sem sufixo.</param>
	public string GetConnectionStringFor(string databaseName) =>
		new SqlConnectionStringBuilder(GetServerConnectionString())
		{
			InitialCatalog = ResolveDatabaseName(databaseName),
		}.ConnectionString;

	/// <summary>Connection string do servidor (database default), para comandos de DDL.</summary>
	/// <exception cref="InvalidOperationException">Instância ainda não iniciada.</exception>
	public string GetServerConnectionString() =>
		_serverConnectionString
		?? throw new InvalidOperationException(
			"A instância de SQL Server ainda não foi iniciada — chame StartAsync() antes.");

	/// <summary>Tentativas de subir o container antes de desistir.</summary>
	internal const int MaxStartAttempts = 3;

	/// <summary>
	/// Garante o servidor: no modo externo é no-op; no padrão, aguarda o container do processo, que a
	/// primeira factory sobe e as seguintes reusam (ADR-0063). A subida tenta até
	/// <see cref="MaxStartAttempts"/> vezes, cada uma com um container NOVO: o Resource Reaper (Ryuk)
	/// do Testcontainers às vezes some na largada quando vários processos de teste sobem containers
	/// juntos, e a falha "Could not find resource 'DockerContainer'" passa numa nova tentativa.
	/// </summary>
	public async Task StartAsync()
	{
		if (UsesExternalInstance)
		{
			return;
		}

		_serverConnectionString = await _sharedServer.GetServerConnectionStringAsync();
	}

	/// <summary>
	/// Executa <paramref name="attempt"/> até dar certo ou esgotar as tentativas. Cancelamento
	/// nunca é repetido. Esgotadas as tentativas, lança uma exceção com todas as causas.
	/// </summary>
	/// <param name="attempt">Uma tentativa de subida.</param>
	/// <param name="maxAttempts">Número máximo de tentativas (≥ 1).</param>
	internal static async Task StartWithRetryAsync(Func<Task> attempt, int maxAttempts)
	{
		ArgumentNullException.ThrowIfNull(attempt);
		ArgumentOutOfRangeException.ThrowIfLessThan(maxAttempts, 1);

		var failures = new List<Exception>();

		for (var current = 1; current <= maxAttempts; current++)
		{
			try
			{
				await attempt();
				return;
			}
			catch (Exception exception) when (exception is not OperationCanceledException)
			{
				failures.Add(exception);
			}
		}

		throw new AggregateException(
			$"O container de SQL Server dos testes não subiu em {maxAttempts} tentativa(s).", failures);
	}

	/// <summary>
	/// Cria um database vazio, se ainda não existir. Necessário para infraestrutura que não
	/// cria o próprio banco — o Hangfire, por exemplo, só cria o schema dentro de um banco
	/// que já exista (diferente das migrations do EF Core).
	/// </summary>
	/// <param name="databaseName">Nome-base do database, sem sufixo.</param>
	/// <param name="cancellationToken">Token de cancelamento.</param>
	public async Task CreateDatabaseAsync(string databaseName, CancellationToken cancellationToken = default)
	{
		var resolved = ResolveDatabaseName(databaseName);

		await using var connection = new SqlConnection(GetServerConnectionString());
		await connection.OpenAsync(cancellationToken);
		await using var command = connection.CreateCommand();
		command.CommandText = $"IF DB_ID('{resolved}') IS NULL CREATE DATABASE [{resolved}]";
		await command.ExecuteNonQueryAsync(cancellationToken);
	}

	/// <summary>
	/// Derruba, best-effort, cada database entregue a esta factory, nos dois modos: o servidor é
	/// dividido, então quem o derruba no fim não é a factory (ADR-0063). Sem isso, o container do
	/// processo acumularia os bancos de todas as classes até o fim da rodada, e a instância externa,
	/// dezenas por dia. Falha de limpeza nunca derruba a suíte. O servidor nunca é parado aqui.
	/// </summary>
	public async ValueTask DisposeAsync()
	{
		if (_serverConnectionString is null)
		{
			// O servidor nunca chegou a existir para esta factory: não há o que derrubar
			return;
		}

		string[] databases;

		lock (_sync)
		{
			databases = [.. _resolvedDatabases];
		}

		foreach (var database in databases)
		{
			try
			{
				await using var connection = new SqlConnection(GetServerConnectionString());
				await connection.OpenAsync();
				await using var command = connection.CreateCommand();
				command.CommandText =
					$"IF DB_ID('{database}') IS NOT NULL BEGIN "
					+ $"ALTER DATABASE [{database}] SET SINGLE_USER WITH ROLLBACK IMMEDIATE; "
					+ $"DROP DATABASE [{database}]; END";
				await command.ExecuteNonQueryAsync();
			}
			catch (SqlException)
			{
				// Limpeza é best-effort: o database pode já ter sumido, ou o servidor
				// externo pode estar indisponível no encerramento. Nunca falha a suíte.
			}
			catch (InvalidOperationException)
			{
				// Idem — connection string do servidor externo inutilizável no encerramento.
			}
		}
	}

	[GeneratedRegex("^[a-z][a-z0-9_]{0,90}$")]
	private static partial Regex DatabaseNamePattern();
}
