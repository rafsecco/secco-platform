using Secco.SecureGate.Client;

namespace Secco.AdminPortal.Services;

/// <summary>
/// Gestão dos clients de produto de um tenant (ADR-0037), on-behalf-of o operador (ADR-0023). O secret só
/// sai de <see cref="CreateAsync"/> e <see cref="RotateSecretAsync"/>, para a caixa de exibição única.
/// </summary>
public interface IProductClientAdminService
{
	/// <summary>Lista os clients de produto do tenant (sem secret).</summary>
	/// <param name="tenantId">Identificador do tenant.</param>
	/// <param name="cancellationToken">Token de cancelamento.</param>
	Task<IReadOnlyList<ProductClientSummary>> ListAsync(Guid tenantId, CancellationToken cancellationToken = default);

	/// <summary>Registra um client de produto; devolve o secret, que não aparece de novo.</summary>
	/// <param name="tenantId">Identificador do tenant.</param>
	/// <param name="input">Nome, tipo, escopos, perfis e URIs.</param>
	/// <param name="cancellationToken">Token de cancelamento.</param>
	Task<IssuedClientSecret> CreateAsync(Guid tenantId, ProductClientInput input, CancellationToken cancellationToken = default);

	/// <summary>Substitui nome, escopos, perfis e URIs (PUT idempotente, conjunto completo). Não troca o secret.</summary>
	/// <param name="tenantId">Identificador do tenant.</param>
	/// <param name="clientId">Client alvo.</param>
	/// <param name="input">Estado final desejado.</param>
	/// <param name="cancellationToken">Token de cancelamento.</param>
	Task UpdateAsync(Guid tenantId, string clientId, ProductClientInput input, CancellationToken cancellationToken = default);

	/// <summary>Gera secret novo e invalida o anterior na hora; devolve o novo, que não aparece de novo.</summary>
	/// <param name="tenantId">Identificador do tenant.</param>
	/// <param name="clientId">Client alvo.</param>
	/// <param name="cancellationToken">Token de cancelamento.</param>
	Task<IssuedClientSecret> RotateSecretAsync(Guid tenantId, string clientId, CancellationToken cancellationToken = default);

	/// <summary>Exclui o client. Tokens já emitidos valem até expirar.</summary>
	/// <param name="tenantId">Identificador do tenant.</param>
	/// <param name="clientId">Client alvo.</param>
	/// <param name="cancellationToken">Token de cancelamento.</param>
	Task DeleteAsync(Guid tenantId, string clientId, CancellationToken cancellationToken = default);
}

/// <inheritdoc />
internal sealed class SecureGateProductClientAdminService(ISecureGateClientFactory clientFactory) : IProductClientAdminService
{
	public async Task<IReadOnlyList<ProductClientSummary>> ListAsync(Guid tenantId, CancellationToken cancellationToken = default)
	{
		var client = await clientFactory.CreateAsync(cancellationToken).ConfigureAwait(false);
		var clients = await client.ListProductClientsAsync(tenantId, cancellationToken).ConfigureAwait(false);

		return [.. clients.Select(dto => new ProductClientSummary(
			dto.ClientId,
			dto.Name,
			string.IsNullOrEmpty(dto.Type) ? ProductClientScopes.ClientCredentials : dto.Type,
			[.. dto.Scopes ?? []],
			[.. dto.Roles ?? []],
			dto.CreatedAt,
			[.. dto.RedirectUris ?? []],
			[.. dto.PostLogoutRedirectUris ?? []]))];
	}

	public async Task<IssuedClientSecret> CreateAsync(
		Guid tenantId, ProductClientInput input, CancellationToken cancellationToken = default)
	{
		var client = await clientFactory.CreateAsync(cancellationToken).ConfigureAwait(false);
		var created = await client.CreateProductClientAsync(tenantId, ToRequest(input), cancellationToken).ConfigureAwait(false);

		return new IssuedClientSecret(created.ClientId, created.ClientSecret);
	}

	public async Task UpdateAsync(
		Guid tenantId, string clientId, ProductClientInput input, CancellationToken cancellationToken = default)
	{
		var client = await clientFactory.CreateAsync(cancellationToken).ConfigureAwait(false);

		await client.UpdateProductClientAsync(tenantId, clientId, ToRequest(input), cancellationToken).ConfigureAwait(false);
	}

	public async Task<IssuedClientSecret> RotateSecretAsync(
		Guid tenantId, string clientId, CancellationToken cancellationToken = default)
	{
		var client = await clientFactory.CreateAsync(cancellationToken).ConfigureAwait(false);
		var rotated = await client.RotateProductClientSecretAsync(tenantId, clientId, cancellationToken).ConfigureAwait(false);

		return new IssuedClientSecret(rotated.ClientId, rotated.ClientSecret);
	}

	public async Task DeleteAsync(Guid tenantId, string clientId, CancellationToken cancellationToken = default)
	{
		var client = await clientFactory.CreateAsync(cancellationToken).ConfigureAwait(false);

		await client.DeleteProductClientAsync(tenantId, clientId, cancellationToken).ConfigureAwait(false);
	}

	// Conjunto completo, listas vazias em vez de nulas: o PUT grava exatamente o corpo (ADR-0034)
	private static ProductClientRequest ToRequest(ProductClientInput input) => new()
	{
		Name = input.Name,
		Type = input.Type,
		Scopes = [.. input.Scopes],
		Roles = [.. input.Roles],
		RedirectUris = [.. input.RedirectUris],
		PostLogoutRedirectUris = [.. input.PostLogoutRedirectUris],
	};
}
