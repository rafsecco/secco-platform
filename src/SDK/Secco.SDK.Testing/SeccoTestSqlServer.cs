namespace Secco.SDK.Testing;

/// <summary>
/// Databases de teste no SQL Server do processo, sem <c>WebApplicationFactory</c> (ADR-0064): para
/// teste de migration, de concorrência ou de engine, que precisa de banco real sem subir a API.
/// <para>
/// O servidor é o mesmo da <see cref="SeccoApiFactory{TProgram}"/>: o container do processo
/// (ADR-0063) ou a instância apontada por <c>SECCO_TEST_SQLSERVER</c>, que tem precedência. Cada
/// instância põe um sufixo próprio em todo nome de database e, no <see cref="DisposeAsync"/>, derruba
/// os databases que entregou. O servidor nunca é parado aqui.
/// </para>
/// <para>
/// Não implementa o <c>IAsyncLifetime</c> do xUnit de propósito: o ciclo de vida fica com a fixture
/// de quem usa, que chama <see cref="StartAsync"/> na inicialização e <see cref="DisposeAsync"/> no fim.
/// </para>
/// </summary>
public sealed class SeccoTestSqlServer : IAsyncDisposable
{
	private readonly SeccoSqlServerInstance _instance;

	/// <summary>
	/// Cria a instância sem tocar o Docker: o servidor só é garantido no <see cref="StartAsync"/>.
	/// </summary>
	public SeccoTestSqlServer()
		: this(new SeccoSqlServerInstance())
	{
	}

	/// <summary>Construtor para teste: recebe a instância, que pode apontar para um servidor dublê.</summary>
	internal SeccoTestSqlServer(SeccoSqlServerInstance instance)
	{
		ArgumentNullException.ThrowIfNull(instance);

		_instance = instance;
	}

	/// <summary>
	/// Garante o servidor: no modo externo não faz nada; no padrão, aguarda o container do processo,
	/// que a primeira chamada do processo sobe e as seguintes reusam. Pode ser chamado mais de uma vez.
	/// </summary>
	public Task StartAsync() => _instance.StartAsync();

	/// <summary>
	/// Connection string de um database desta instância. O nome recebe o sufixo da instância, e o
	/// database é derrubado no <see cref="DisposeAsync"/>. Não cria o database: as migrations do EF
	/// Core o criam; para quem não cria, há <see cref="CreateDatabaseAsync"/>.
	/// </summary>
	/// <param name="databaseName">
	/// Nome-base, sem sufixo: minúsculas, dígitos e <c>_</c>, começando por letra, até 91 caracteres.
	/// </param>
	/// <exception cref="ArgumentException">Nome fora da regra.</exception>
	/// <exception cref="InvalidOperationException"><see cref="StartAsync"/> ainda não foi chamado.</exception>
	public string GetConnectionStringFor(string databaseName) => _instance.GetConnectionStringFor(databaseName);

	/// <summary>Cria um database vazio desta instância, se ainda não existir.</summary>
	/// <param name="databaseName">Nome-base, sem sufixo, na mesma regra de <see cref="GetConnectionStringFor"/>.</param>
	/// <param name="cancellationToken">Token de cancelamento.</param>
	/// <exception cref="ArgumentException">Nome fora da regra.</exception>
	/// <exception cref="InvalidOperationException"><see cref="StartAsync"/> ainda não foi chamado.</exception>
	public Task CreateDatabaseAsync(string databaseName, CancellationToken cancellationToken = default) =>
		_instance.CreateDatabaseAsync(databaseName, cancellationToken);

	/// <summary>
	/// Derruba, best-effort, os databases entregues por esta instância. Falha de limpeza nunca lança.
	/// </summary>
	public ValueTask DisposeAsync() => _instance.DisposeAsync();
}
