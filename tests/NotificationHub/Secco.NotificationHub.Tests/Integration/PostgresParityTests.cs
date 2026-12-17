using System.Security.Cryptography;
using FluentAssertions;
using Microsoft.EntityFrameworkCore;
using Secco.NotificationHub.Domain.Channels;
using Secco.NotificationHub.Domain.InAppNotifications;
using Secco.NotificationHub.Domain.Notifications;
using Secco.NotificationHub.Infrastructure.Contexts;
using Secco.NotificationHub.Infrastructure.Cryptography;
using Secco.NotificationHub.Infrastructure.Repositories;
using Secco.SDK.EntityFrameworkCore.Cryptography;
using Testcontainers.PostgreSql;
using Xunit;

namespace Secco.NotificationHub.Tests.Integration;

/// <summary>
/// Paridade do segundo provider (ADR-0018): as migrations do assembly próprio aplicam do
/// zero num PostgreSQL real, o schema é idêntico (minúsculo, sem aspas — ADR-0017) e o
/// repositório grava/lê corretamente. Não sobe a API/Hangfire: o Hangfire é SQL-Server-only
/// no v1 (armazenamento de fila é infraestrutura de plataforma, não dado de tenant) — esta
/// suíte prova só o que muda com o provider, o banco de tenant. A suíte completa (envio
/// real via Hangfire) segue no provider padrão (SQL Server, <see cref="NotificationEndpointsTests"/>).
/// </summary>
public sealed class PostgresParityTests : IAsyncLifetime
{
	/// <summary>
	/// Imagem fixada: o construtor sem parametros do PostgreSqlBuilder esta obsoleto e some
	/// numa versao futura do Testcontainers. E a mesma imagem que ele usava por padrao.
	/// </summary>
	private const string PostgresImage = "postgres:15.1";

	// Um só por processo: o modelo do EF fica em cache com o primeiro cifrador
	private static readonly AesGcmSecretCipher Cipher =
		new(RandomNumberGenerator.GetBytes(AesGcmSecretCipher.KeySizeInBytes));

	private readonly PostgreSqlContainer _container = new PostgreSqlBuilder(PostgresImage).Build();

	public Task InitializeAsync() => _container.StartAsync();

	public Task DisposeAsync() => _container.DisposeAsync().AsTask();

	private NotificationHubDbContext CreateContext() =>
		new(new DbContextOptionsBuilder<NotificationHubDbContext>()
			.UseNpgsql(_container.GetConnectionString(),
				npgsql => npgsql.MigrationsAssembly("Secco.NotificationHub.Migrations.Postgres"))
			.Options, Cipher);

	[Fact]
	public async Task Migrations_OnPostgres_ApplyFromScratchWithUnquotedLowercaseSchema()
	{
		await using var context = CreateContext();
		await context.Database.MigrateAsync();

		(await context.Database.GetPendingMigrationsAsync()).Should().BeEmpty();

		// Identificadores sem aspas resolvem — a promessa da nomenclatura minúscula (ADR-0017)
		var act = () => context.Database.ExecuteSqlRawAsync(
			"SELECT id_pk_notification, ds_recipient, ie_status FROM tb_notifications WHERE 1 = 0");
		await act.Should().NotThrowAsync();
	}

	[Fact]
	public async Task Repository_OnPostgres_RoundTripsNotificationCorrectly()
	{
		await using (var migrationContext = CreateContext())
		{
			await migrationContext.Database.MigrateAsync();
		}

		var notificationId = Guid.NewGuid();

		await using (var writeContext = CreateContext())
		{
			var repository = new NotificationRepository(writeContext);
			var notification = new Notification("destinatario@teste.com", "Assunto", "Corpo");
			await repository.AddAsync(notification);
			notificationId = notification.Id;

			notification.MarkAsSent();
			await repository.UpdateAsync(notification);
		}

		await using var readContext = CreateContext();
		var fetched = await new NotificationRepository(readContext).GetByIdAsync(notificationId);

		fetched.Should().NotBeNull();
		fetched!.Status.Should().Be(NotificationStatus.Sent);
		fetched.SentAt.Should().NotBeNull();
	}

	[Fact]
	public async Task DestinoDeCanal_OnPostgres_MaiorUrlAceitaCabeCifradaELegadoConverge()
	{
		await using (var migrationContext = CreateContext())
		{
			await migrationContext.Database.MigrateAsync();
		}

		const string prefix = "https://hooks.example.test/";
		var longest = prefix + new string('a', ChannelConfiguration.DestinationMaxLength - prefix.Length);

		await using (var writeContext = CreateContext())
		{
			writeContext.ChannelConfigurations.Add(new ChannelConfiguration("teams", longest, enabled: true));
			await writeContext.SaveChangesAsync();
		}

		// Aqui a coluna tem teto de verdade (varchar(4096)); no SQL Server ela é nvarchar(max)
		await using var context = CreateContext();
		(await ReadStoredAsync(context)).Should().StartWith("secco-enc:v1:");
		(await context.ChannelConfigurations.SingleAsync()).Destination.Should().Be(longest);

		await context.Database.ExecuteSqlAsync($"UPDATE tb_channel_configurations SET ds_destination = {longest}");

		(await ChannelDestinationReEncryption.ConvergeAsync(context, Cipher, CancellationToken.None)).Should().Be(1);

		Cipher.IsEncryptedWithActiveKey(await ReadStoredAsync(context)).Should().BeTrue();
	}

	private static Task<string> ReadStoredAsync(NotificationHubDbContext context) =>
		context.Database.SqlQueryRaw<string>("SELECT ds_destination AS \"Value\" FROM tb_channel_configurations").SingleAsync();

	[Fact]
	public async Task Repository_OnPostgres_RoundTripsInAppNotificationCorrectly()
	{
		await using (var migrationContext = CreateContext())
		{
			await migrationContext.Database.MigrateAsync();
		}

		var userId = Guid.NewGuid();
		Guid notificationId;

		await using (var writeContext = CreateContext())
		{
			var repository = new InAppNotificationRepository(writeContext);
			var notification = new InAppNotification(userId, "secco-intranet", "aviso", "Título", "Mensagem", "/pagina");
			await repository.AddAsync(notification);
			notificationId = notification.Id;
		}

		await using var readContext = CreateContext();
		var fetched = await new InAppNotificationRepository(readContext).GetByIdAsync(notificationId);

		fetched.Should().NotBeNull();
		fetched!.UserId.Should().Be(userId);
		fetched.IsRead.Should().BeFalse();
	}
}
