using Secco.SecureGate.Application.Authorization;
using Secco.SharedKernel.Results;

namespace Secco.SecureGate.Application.Users;

/// <summary>
/// Detalha um usuário com o acesso efetivo. As permissões saem da mesma resolução que os produtos
/// consultam, perfil a perfil — a tela mostra o que vale, não uma segunda interpretação.
/// </summary>
/// <remarks>
/// Os perfis efetivos saem de <see cref="IUserDirectory.GetRolesInTenantAsync"/>, o MESMO ponto que monta os
/// papéis do token de pessoa — e não das atribuições. Antes, o detalhe usava só as atribuições e deixava de fora o
/// perfil implícito do tenant (ADR-0056): a tela mostrava menos do que a pessoa tinha, e a pré-visualização da
/// ADR-0060 herdaria o erro.
/// </remarks>
public sealed class GetUserHandler(IUserDirectory userDirectory, GetRolePermissionsHandler permissions)
{
	/// <summary>Executa o caso de uso.</summary>
	/// <param name="tenantId">Tenant da rota.</param>
	/// <param name="userId">Usuário.</param>
	/// <param name="cancellationToken">Token de cancelamento.</param>
	public async Task<Result<UserDetailDto>> HandleAsync(Guid tenantId, Guid userId, CancellationToken cancellationToken = default)
	{
		var account = await userDirectory.GetAsync(tenantId, userId, cancellationToken).ConfigureAwait(false);

		if (account is null)
		{
			return SecureGateErrors.Users.NotFound;
		}

		var effectiveRoles = await userDirectory.GetRolesInTenantAsync(userId, tenantId, cancellationToken).ConfigureAwait(false);
		var effective = new SortedSet<string>(StringComparer.Ordinal);

		foreach (var role in effectiveRoles)
		{
			var granted = await permissions.HandleAsync(tenantId, role, cancellationToken).ConfigureAwait(false);

			if (granted.IsSuccess)
			{
				effective.UnionWith(granted.Value);
			}
		}

		var status = UserStatuses.From(account.LockoutEnabled, account.LockoutEnd, DateTimeOffset.UtcNow);

		return new UserDetailDto(
			account.Id,
			account.Email,
			account.TenantId,
			status,
			status == UserStatuses.LockedOut ? account.LockoutEnd : null,
			account.Roles,
			[.. effective],
			account.ExternalLogins,
			account.HasPassword,
			account.LocalLoginEnabled,
			account.TwoFactorEnabled,
			account.DisplayName,
			account.RoleAssignments?
				.Select(assignment => new RoleAssignmentDto(assignment.Name, assignment.Origin, assignment.SourceGroupId))
				.ToList(),
			account.Membership,
			account.OwnerTenantId,
			account.DirectoryManaged,
			DeactivationOrigins.From(account.DeactivationOrigin),
			effectiveRoles);
	}
}
