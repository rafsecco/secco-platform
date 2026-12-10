using FluentAssertions;
using Secco.SDK.Testing;
using Xunit;

namespace Secco.SDK.Testing.Tests;

/// <summary>
/// O tipo público de databases de teste sem <c>WebApplicationFactory</c> (ADR-0064). Tudo sem Docker:
/// o servidor compartilhado é um dublê, e o modo externo nunca abre conexão antes do dispose.
/// </summary>
public class SeccoTestSqlServerTests
{
	private const string ExternalConnectionString =
		"Server=localhost,1433;User Id=sa;Password=irrelevante;TrustServerCertificate=true";

	private const string UnreachableConnectionString =
		"Server=127.0.0.1,1;User Id=sa;Password=irrelevante;TrustServerCertificate=true;Connect Timeout=1;ConnectRetryCount=0";

	[Fact]
	public void Constructor_Publico_NaoSobeOServidor()
	{
		// Construir não pode tocar o Docker: quem usa o tipo decide quando subir, no StartAsync
		var act = () => new SeccoTestSqlServer();

		act.Should().NotThrow();
	}

	[Fact]
	public void GetConnectionStringFor_AntesDoStartAsyncNoModoContainer_Lanca()
	{
		var server = Create(externalConnectionString: null, StubServer(out _));

		var act = () => server.GetConnectionStringFor("secco_alfa");

		act.Should().Throw<InvalidOperationException>().WithMessage("*StartAsync*");
	}

	[Fact]
	public async Task StartAsync_DuasInstanciasNoMesmoServidor_DividemOServidorEIsolamPorSufixo()
	{
		var shared = StubServer(out var starts);
		var first = Create(externalConnectionString: null, shared);
		var second = Create(externalConnectionString: null, shared);

		await first.StartAsync();
		await second.StartAsync();

		starts().Should().Be(1);
		second.GetConnectionStringFor("secco_alfa").Should().NotBe(first.GetConnectionStringFor("secco_alfa"));
	}

	[Fact]
	public async Task StartAsync_ComConnectionStringExterna_NaoTocaOServidorCompartilhado()
	{
		var server = Create(ExternalConnectionString, StubServer(out var starts));

		await server.StartAsync();

		starts().Should().Be(0);
		server.GetConnectionStringFor("secco_alfa").Should().Contain("Initial Catalog=secco_alfa_");
	}

	[Fact]
	public void GetConnectionStringFor_NomeForaDaAllowlist_Lanca()
	{
		// CREATE/DROP DATABASE não aceitam parâmetro: a allowlist é a barreira (ADR-0020)
		var server = Create(ExternalConnectionString, StubServer(out _));

		var act = () => server.GetConnectionStringFor("x]; DROP DATABASE master; --");

		act.Should().Throw<ArgumentException>();
	}

	[Fact]
	public async Task DisposeAsync_AntesDoStartAsync_NaoLancaENaoSobeOServidor()
	{
		var server = Create(externalConnectionString: null, StubServer(out var starts));

		var act = async () => await server.DisposeAsync();

		await act.Should().NotThrowAsync();
		starts().Should().Be(0);
	}

	[Fact]
	public async Task DisposeAsync_ComServidorInalcancavel_ENoMaximoBestEffort()
	{
		var server = Create(externalConnectionString: null, new SeccoSharedSqlServer(
			() => Task.FromResult(UnreachableConnectionString)));
		await server.StartAsync();
		server.GetConnectionStringFor("secco_alfa");

		var act = async () => await server.DisposeAsync();

		await act.Should().NotThrowAsync();
	}

	private static SeccoTestSqlServer Create(string? externalConnectionString, SeccoSharedSqlServer shared) =>
		new(new SeccoSqlServerInstance(externalConnectionString, shared));

	private static SeccoSharedSqlServer StubServer(out Func<int> starts)
	{
		var count = 0;
		starts = () => Volatile.Read(ref count);

		return new SeccoSharedSqlServer(() =>
		{
			Interlocked.Increment(ref count);
			return Task.FromResult(UnreachableConnectionString);
		});
	}
}
