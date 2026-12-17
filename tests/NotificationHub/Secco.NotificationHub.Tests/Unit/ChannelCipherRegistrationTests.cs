using System.Security.Cryptography;
using FluentAssertions;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Options;
using NSubstitute;
using Secco.NotificationHub.Infrastructure;
using Secco.SDK.EntityFrameworkCore.Cryptography;
using Xunit;

namespace Secco.NotificationHub.Tests.Unit;

/// <summary>Composição do cifrador dos destinos de canal a partir da configuração (ADR-0029).</summary>
public class ChannelCipherRegistrationTests
{
	[Fact]
	public void Cipher_ComChaveAtivaEAposentada_UsaAsDuas()
	{
		var activeKey = NewKey();
		var retiredKey = NewKey();
		using var provider = CreateProvider("Production", new()
		{
			["NotificationHub:Channels:EncryptionKey"] = activeKey,
			["NotificationHub:Channels:RetiredEncryptionKeys:0"] = retiredKey,
		});

		var cipher = provider.GetRequiredService<ISeccoSecretCipher>();

		AesGcmSecretCipher.FromBase64Keys(activeKey).Decrypt(cipher.Encrypt("ativa")).Should().Be("ativa");
		cipher.Decrypt(AesGcmSecretCipher.FromBase64Keys(retiredKey).Encrypt("aposentada")).Should().Be("aposentada");
	}

	[Fact]
	public void Cipher_ProductionSemChave_LancaAoResolver()
	{
		// É o caminho do `migrate`, que nunca inicia o host e por isso não passa pelo ValidateOnStart
		using var provider = CreateProvider("Production", []);

		var act = () => provider.GetRequiredService<ISeccoSecretCipher>();

		act.Should().Throw<OptionsValidationException>().WithMessage("*NotificationHub:Channels:EncryptionKey*");
	}

	private static string NewKey() => Convert.ToBase64String(RandomNumberGenerator.GetBytes(32));

	private static ServiceProvider CreateProvider(string environmentName, Dictionary<string, string?> settings)
	{
		var environment = Substitute.For<IHostEnvironment>();
		environment.EnvironmentName.Returns(environmentName);
		return new ServiceCollection()
			.AddSingleton<IConfiguration>(new ConfigurationBuilder().AddInMemoryCollection(settings).Build())
			.AddSingleton(environment)
			.AddNotificationHubInfrastructure()
			.BuildServiceProvider();
	}
}
