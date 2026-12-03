using FluentAssertions;
using Xunit;

namespace Secco.SDK.Testing.Tests;

/// <summary>
/// O servidor compartilhado do processo (ADR-0063): sobe uma única vez, preguiçosamente, para todas as
/// chamadas, concorrentes ou não, e uma falha de subida vale para o processo inteiro. Tudo com uma
/// subida de mentira, sem Docker.
/// </summary>
public class SeccoSharedSqlServerTests
{
	private const string ConnectionString = "Server=127.0.0.1,1;User Id=sa;Password=irrelevante";

	[Fact]
	public void Constructor_SemChamadas_NaoSobeOServidor()
	{
		var starts = 0;

		_ = new SeccoSharedSqlServer(() =>
		{
			Interlocked.Increment(ref starts);
			return Task.FromResult(ConnectionString);
		});

		starts.Should().Be(0);
	}

	[Fact]
	public async Task GetServerConnectionStringAsync_ChamadasConcorrentes_SobeUmaVez()
	{
		var starts = 0;
		var release = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
		var server = new SeccoSharedSqlServer(async () =>
		{
			Interlocked.Increment(ref starts);
			await release.Task;
			return ConnectionString;
		});

		var calls = Enumerable.Range(0, 20)
			.Select(_ => Task.Run(server.GetServerConnectionStringAsync))
			.ToArray();

		// Todas as chamadas já pediram o servidor enquanto a subida ainda está pendente
		await Task.Delay(100);
		release.SetResult();

		var results = await Task.WhenAll(calls);

		starts.Should().Be(1);
		results.Should().OnlyContain(result => result == ConnectionString);
	}

	[Fact]
	public async Task GetServerConnectionStringAsync_SegundaChamadaAposSucesso_NaoSobeDeNovo()
	{
		var starts = 0;
		var server = new SeccoSharedSqlServer(() =>
		{
			Interlocked.Increment(ref starts);
			return Task.FromResult(ConnectionString);
		});

		var first = await server.GetServerConnectionStringAsync();
		var second = await server.GetServerConnectionStringAsync();

		first.Should().Be(ConnectionString);
		second.Should().Be(first);
		starts.Should().Be(1);
	}

	[Fact]
	public async Task GetServerConnectionStringAsync_FalhaNaSubida_FalhaNoProcessoTodoSemRepetir()
	{
		var starts = 0;
		var server = new SeccoSharedSqlServer(() =>
		{
			Interlocked.Increment(ref starts);
			throw new InvalidOperationException("docker indisponível");
		});

		var first = () => server.GetServerConnectionStringAsync();
		var second = () => server.GetServerConnectionStringAsync();

		await first.Should().ThrowAsync<InvalidOperationException>().WithMessage("*docker*");
		await second.Should().ThrowAsync<InvalidOperationException>().WithMessage("*docker*");
		starts.Should().Be(1);
	}
}
