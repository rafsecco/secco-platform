namespace Secco.NotificationHub.Infrastructure.Cryptography;

/// <summary>
/// Cifragem em repouso do destino dos canais externos (ADR-0029, item 7), seção
/// <c>NotificationHub:Channels</c>. A <see cref="EncryptionKey"/> cifra e decifra; as
/// <see cref="RetiredEncryptionKeys"/> só decifram, durante a rotação — o <c>migrate</c> converge
/// todas as linhas para a ativa.
/// </summary>
public sealed class ChannelEncryptionOptions
{
	/// <summary>Seção de configuração de onde estas opções são lidas.</summary>
	public const string SectionKey = "NotificationHub:Channels";

	/// <summary>Tamanho exigido da chave, em bytes (AES-256).</summary>
	public const int KeySizeInBytes = 32;

	/// <summary>
	/// Chave embutida (pública, base64 de 32 bytes), usada só em Development e Testing quando
	/// <see cref="EncryptionKey"/> está ausente. <b>Proibida em qualquer outro ambiente.</b>
	/// </summary>
	public const string DevelopmentEncryptionKey = "c2VjY28tbm90aWZpY2F0aW9uaHViLWRldi1jYW5haXM=";

	/// <summary>Chave ativa (base64, 32 bytes). Obrigatória fora de Development e Testing.</summary>
	public string? EncryptionKey { get; set; }

	/// <summary>Chaves aposentadas (base64, 32 bytes cada), mantidas só para decifrar durante a rotação.</summary>
	public IList<string> RetiredEncryptionKeys { get; set; } = [];
}
