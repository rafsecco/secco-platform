using Microsoft.EntityFrameworkCore;
using Secco.NotificationHub.Infrastructure.Contexts;
using Secco.SDK.EntityFrameworkCore.Cryptography;

namespace Secco.NotificationHub.Infrastructure.Cryptography;

/// <summary>
/// Converge os destinos de canal do banco de UM tenant para a chave ativa (ADR-0029): linha gravada
/// em claro por versão anterior, ou cifrada por chave aposentada. Idempotente; roda no
/// <c>migrate</c>, depois das migrations de cada tenant.
/// </summary>
/// <remarks>
/// SQL cru nas duas pontas, como no catálogo do SecureGate (ADR-0025): o value converter decifraria
/// na leitura e esconderia o formato armazenado, e o change tracking não veria mudança, porque o
/// texto em claro é o mesmo. <c>dt_updated_at</c> não muda: recifrar não é trocar o destino.
/// </remarks>
internal static class ChannelDestinationReEncryption
{
	/// <summary>Converge as linhas do banco do contexto e devolve quantas foram regravadas.</summary>
	/// <param name="context">Contexto do banco do tenant, já migrado.</param>
	/// <param name="cipher">Cifrador com a chave ativa e as aposentadas.</param>
	/// <param name="cancellationToken">Token de cancelamento.</param>
	public static async Task<int> ConvergeAsync(
		NotificationHubDbContext context, ISeccoSecretCipher cipher, CancellationToken cancellationToken)
	{
		var rows = await context.Database
			.SqlQueryRaw<StoredDestination>(
				"SELECT id_pk_channel_configuration AS \"Id\", ds_destination AS \"Destination\" FROM tb_channel_configurations")
			.ToListAsync(cancellationToken)
			.ConfigureAwait(false);

		var converged = 0;

		foreach (var row in rows.Where(row => !cipher.IsEncryptedWithActiveKey(row.Destination)))
		{
			// Decrypt cobre os dois casos: devolve o legado em claro como está e decifra o de chave aposentada
			var encrypted = cipher.Encrypt(cipher.Decrypt(row.Destination));

			// A condição sobre o valor lido protege o destino trocado pela API entre a leitura e a escrita
			converged += await context.Database
				.ExecuteSqlRawAsync(
					"UPDATE tb_channel_configurations SET ds_destination = {0} WHERE id_pk_channel_configuration = {1} AND ds_destination = {2}",
					[encrypted, row.Id, row.Destination],
					cancellationToken)
				.ConfigureAwait(false);
		}

		return converged;
	}

	/// <summary>Projeção crua da coluna — nunca logada nem exposta (ADR-0020).</summary>
	private sealed record StoredDestination(Guid Id, string Destination);
}
