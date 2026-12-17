using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Options;

namespace Secco.NotificationHub.Infrastructure.Cryptography;

/// <summary>
/// Fail-fast da chave de cifragem dos destinos (ADR-0020/0029): fora de Development e Testing —
/// Staging incluído — o NotificationHub não sobe sem chave própria. As mensagens citam a chave de
/// configuração, nunca o valor.
/// </summary>
internal sealed class ChannelEncryptionOptionsValidator(IHostEnvironment environment)
	: IValidateOptions<ChannelEncryptionOptions>
{
	private const string EncryptionKeyPath = $"{ChannelEncryptionOptions.SectionKey}:{nameof(ChannelEncryptionOptions.EncryptionKey)}";

	public ValidateOptionsResult Validate(string? name, ChannelEncryptionOptions options)
	{
		ArgumentNullException.ThrowIfNull(options);

		var failures = new List<string>();
		var allowsDevelopmentKey = environment.IsDevelopment() || environment.IsEnvironment("Testing");

		if (string.IsNullOrWhiteSpace(options.EncryptionKey))
		{
			if (!allowsDevelopmentKey)
			{
				failures.Add(
					$"'{EncryptionKeyPath}' é obrigatória fora de Development — o destino dos canais externos é segredo e só é gravado cifrado (ADR-0029). Gere com 'openssl rand -base64 32'.");
			}
		}
		else if (!DecodesToKeySize(options.EncryptionKey))
		{
			failures.Add(
				$"'{EncryptionKeyPath}' deve ser base64 de exatamente {ChannelEncryptionOptions.KeySizeInBytes} bytes (AES-256).");
		}
		else if (!allowsDevelopmentKey && IsDevelopmentKey(options.EncryptionKey))
		{
			failures.Add($"'{EncryptionKeyPath}': a chave de desenvolvimento embutida é pública e proibida fora de Development (ADR-0029).");
		}

		for (var index = 0; index < options.RetiredEncryptionKeys.Count; index++)
		{
			if (!DecodesToKeySize(options.RetiredEncryptionKeys[index]))
			{
				failures.Add(
					$"'{ChannelEncryptionOptions.SectionKey}:{nameof(ChannelEncryptionOptions.RetiredEncryptionKeys)}:{index}' deve ser base64 de exatamente {ChannelEncryptionOptions.KeySizeInBytes} bytes (AES-256).");
			}
		}

		return failures.Count > 0 ? ValidateOptionsResult.Fail(failures) : ValidateOptionsResult.Success;
	}

	// Pelos bytes, e não pelo texto: a mesma chave com espaço em volta decodifica igual
	private static bool IsDevelopmentKey(string base64Key) =>
		Convert.FromBase64String(base64Key).AsSpan()
			.SequenceEqual(Convert.FromBase64String(ChannelEncryptionOptions.DevelopmentEncryptionKey));

	private static bool DecodesToKeySize(string? base64Key)
	{
		if (string.IsNullOrWhiteSpace(base64Key))
		{
			return false;
		}

		Span<byte> buffer = stackalloc byte[ChannelEncryptionOptions.KeySizeInBytes + 1];
		return Convert.TryFromBase64String(base64Key, buffer, out var written)
			&& written == ChannelEncryptionOptions.KeySizeInBytes;
	}
}
