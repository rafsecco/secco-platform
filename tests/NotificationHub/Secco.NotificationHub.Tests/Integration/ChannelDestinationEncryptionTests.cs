using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Security.Cryptography;
using FluentAssertions;
using Microsoft.Data.SqlClient;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using NSubstitute;
using Secco.NotificationHub.Application.Channels;
using Secco.NotificationHub.Infrastructure;
using Secco.NotificationHub.Infrastructure.Cryptography;
using Secco.SDK.AspNetCore.Tenancy;
using Secco.SDK.EntityFrameworkCore.Cryptography;
using Xunit;

namespace Secco.NotificationHub.Tests.Integration;

/// <summary>
/// Destino de canal externo cifrado em repouso (ADR-0029, item 7). A conferência é por SQL cru: o
/// value converter decifraria o valor e esconderia exatamente o que se quer conferir.
/// </summary>
[Collection(NotificationHubApiCollectionDefinition.Name)]
public class ChannelDestinationEncryptionTests(NotificationHubApiFactory factory)
{
	[Fact]
	public async Task Put_DestinoDoCanal_GravaCifradoELeEmClaro()
	{
		const string destination = "https://hooks.example.test/services/segredo-do-canal";
		var client = factory.CreateClient();
		client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", factory.CreateToken(factory.TenantAlfa));

		var response = await client.PutAsJsonAsync(
			new Uri("/api/v1/channel-configurations/slack", UriKind.Relative), new { destination, enabled = true });

		response.StatusCode.Should().Be(HttpStatusCode.NoContent);
		var stored = (await ReadStoredAsync(factory.GetConnectionStringFor("secco_notificationhub_alfa")))["slack"];
		stored.Should().StartWith("secco-enc:v1:").And.NotContain("hooks.example.test");

		// O mesmo caminho do job de envio: escopo com o tenant e o repositório
		await using var scope = factory.Services.CreateAsyncScope();
		scope.ServiceProvider.SetTenant(factory.TenantAlfa);
		var configuration = await scope.ServiceProvider.GetRequiredService<IChannelConfigurationRepository>().GetAsync("slack");
		configuration!.Destination.Should().Be(destination);
	}

	[Fact]
	public async Task Migrate_DestinoEmClaroOuDeChaveAposentada_ConvergeParaAChaveAtiva()
	{
		const string legacy = "https://hooks.example.test/em-claro";
		const string rotated = "https://hooks.example.test/chave-antiga";
		var retiredKey = Convert.ToBase64String(RandomNumberGenerator.GetBytes(32));
		// A chave ativa é a mesma da factory: o modelo do EF fica em cache com o primeiro cifrador do processo
		var cipher = AesGcmSecretCipher.FromBase64Keys(ChannelEncryptionOptions.DevelopmentEncryptionKey, [retiredKey]);
		var connectionString = await NewTenantDatabaseAsync();
		var migrator = CreateMigrator(connectionString, cipher);
		(await migrator.MigrateAsync()).Should().BeEmpty();
		await InsertRawAsync(connectionString, "slack", legacy);
		await InsertRawAsync(connectionString, "teams", AesGcmSecretCipher.FromBase64Keys(retiredKey).Encrypt(rotated));

		(await migrator.MigrateAsync()).Should().BeEmpty();

		var converged = await ReadStoredAsync(connectionString);
		converged.Values.Should().OnlyContain(stored => cipher.IsEncryptedWithActiveKey(stored));
		cipher.Decrypt(converged["slack"]).Should().Be(legacy);
		cipher.Decrypt(converged["teams"]).Should().Be(rotated);

		// Idempotente: o que já está na chave ativa não é regravado
		(await migrator.MigrateAsync()).Should().BeEmpty();
		(await ReadStoredAsync(connectionString)).Should().Equal(converged);
	}

	[Fact]
	public async Task Migrate_DestinoDeChaveDesconhecida_FalhaNoTenantEPreservaALinha()
	{
		var cipher = AesGcmSecretCipher.FromBase64Keys(ChannelEncryptionOptions.DevelopmentEncryptionKey);
		var connectionString = await NewTenantDatabaseAsync();
		var tenantId = Guid.NewGuid();
		var migrator = CreateMigrator(connectionString, cipher, tenantId);
		(await migrator.MigrateAsync()).Should().BeEmpty();
		var unreadable = new AesGcmSecretCipher(RandomNumberGenerator.GetBytes(32)).Encrypt("https://hooks.example.test/x");
		await InsertRawAsync(connectionString, "slack", unreadable);

		(await migrator.MigrateAsync()).Should().Equal(tenantId.ToString());

		(await ReadStoredAsync(connectionString))["slack"].Should().Be(unreadable);
	}

	private async Task<string> NewTenantDatabaseAsync()
	{
		var name = $"secco_nh_enc_{Guid.NewGuid():N}";
		await factory.CreateDatabaseAsync(name);
		return factory.GetConnectionStringFor(name);
	}

	private static NotificationHubTenantMigrator CreateMigrator(
		string connectionString, ISeccoSecretCipher cipher, Guid? tenantId = null)
	{
		var catalog = Substitute.For<ITenantCatalog>();
		catalog.ListAsync(Arg.Any<CancellationToken>()).ReturnsForAnyArgs([new TenantInfo(tenantId ?? Guid.NewGuid(), connectionString)]);
		return new NotificationHubTenantMigrator(
			catalog, Options.Create(new NotificationHubDatabaseOptions()), cipher, NullLogger<NotificationHubTenantMigrator>.Instance);
	}

	private static async Task InsertRawAsync(string connectionString, string channel, string destination)
	{
		await using var connection = new SqlConnection(connectionString);
		await connection.OpenAsync();
		await using var command = new SqlCommand(
			"""
			INSERT INTO tb_channel_configurations
				(id_pk_channel_configuration, ds_channel, ds_destination, fl_enabled, dt_created_at, dt_updated_at)
			VALUES (NEWID(), @channel, @destination, 1, SYSDATETIMEOFFSET(), SYSDATETIMEOFFSET())
			""", connection);
		command.Parameters.AddWithValue("@channel", channel);
		command.Parameters.AddWithValue("@destination", destination);
		await command.ExecuteNonQueryAsync();
	}

	private static async Task<Dictionary<string, string>> ReadStoredAsync(string connectionString)
	{
		await using var connection = new SqlConnection(connectionString);
		await connection.OpenAsync();
		await using var command = new SqlCommand("SELECT ds_channel, ds_destination FROM tb_channel_configurations", connection);
		await using var reader = await command.ExecuteReaderAsync();
		var stored = new Dictionary<string, string>(StringComparer.Ordinal);

		while (await reader.ReadAsync())
		{
			stored[reader.GetString(0)] = reader.GetString(1);
		}

		return stored;
	}
}
