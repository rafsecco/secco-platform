using System.Security.Cryptography;
using FluentAssertions;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Options;
using NSubstitute;
using Secco.NotificationHub.Infrastructure.Cryptography;
using Secco.SDK.EntityFrameworkCore.Cryptography;
using Xunit;

namespace Secco.NotificationHub.Tests.Unit;

/// <summary>Fail-fast da chave de cifragem dos destinos de canal (ADR-0020/0029).</summary>
public class ChannelEncryptionOptionsValidatorTests
{
	[Theory]
	[InlineData("Production")]
	[InlineData("Staging")]
	public void Validate_ForaDeDevelopmentSemChave_Falha(string environment)
	{
		var result = Validate(environment, new ChannelEncryptionOptions());

		result.Failed.Should().BeTrue();
		result.FailureMessage.Should().Contain("NotificationHub:Channels:EncryptionKey").And.Contain("obrigatória");
	}

	[Theory]
	[InlineData("Production")]
	[InlineData("Staging")]
	public void Validate_ForaDeDevelopmentComChaveEmbutida_Falha(string environment)
	{
		// O espaço à frente não disfarça: a comparação é pelos bytes
		var result = Validate(environment, new ChannelEncryptionOptions
		{
			EncryptionKey = " " + ChannelEncryptionOptions.DevelopmentEncryptionKey,
		});

		result.Failed.Should().BeTrue();
		result.FailureMessage.Should().Contain("proibida");
	}

	[Theory]
	[InlineData("Development")]
	[InlineData("Testing")]
	public void Validate_DevelopmentOuTestingSemChave_Passa(string environment) =>
		Validate(environment, new ChannelEncryptionOptions()).Succeeded.Should().BeTrue();

	[Fact]
	public void Validate_ProductionComChavePropria_Passa() =>
		Validate("Production", new ChannelEncryptionOptions { EncryptionKey = NewKey(32), RetiredEncryptionKeys = [NewKey(32)] })
			.Succeeded.Should().BeTrue();

	[Theory]
	[InlineData(16)]
	[InlineData(31)]
	[InlineData(48)]
	public void Validate_ChaveDeTamanhoErrado_FalhaSemEcoarOValor(int size)
	{
		var key = NewKey(size);

		var result = Validate("Development", new ChannelEncryptionOptions { EncryptionKey = key });

		result.Failed.Should().BeTrue();
		result.FailureMessage.Should().Contain("32 bytes").And.NotContain(key);
	}

	[Fact]
	public void Validate_ChaveAposentadaInvalida_Falha()
	{
		var result = Validate("Development", new ChannelEncryptionOptions { RetiredEncryptionKeys = ["não é base64"] });

		result.Failed.Should().BeTrue();
		result.FailureMessage.Should().Contain("RetiredEncryptionKeys:0");
	}

	[Fact]
	public void ChaveEmbutida_EAceitaPeloCifrador()
	{
		var cipher = AesGcmSecretCipher.FromBase64Keys(ChannelEncryptionOptions.DevelopmentEncryptionKey);

		cipher.Decrypt(cipher.Encrypt("valor")).Should().Be("valor");
	}

	private static string NewKey(int size) => Convert.ToBase64String(RandomNumberGenerator.GetBytes(size));

	private static ValidateOptionsResult Validate(string environmentName, ChannelEncryptionOptions options)
	{
		var environment = Substitute.For<IHostEnvironment>();
		environment.EnvironmentName.Returns(environmentName);
		return new ChannelEncryptionOptionsValidator(environment).Validate(name: null, options);
	}
}
