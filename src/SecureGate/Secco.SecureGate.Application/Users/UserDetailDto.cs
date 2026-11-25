namespace Secco.SecureGate.Application.Users;

/// <summary>Usuário detalhado para a gestão — responde "por que fulano tem acesso".</summary>
/// <param name="Id">Identificador.</param>
/// <param name="Email">E-mail.</param>
/// <param name="TenantId">Tenant.</param>
/// <param name="Status">Situação (<see cref="UserStatuses"/>).</param>
/// <param name="LockoutEnd">Fim do bloqueio, só quando <see cref="UserStatuses.LockedOut"/>.</param>
/// <param name="Roles">Perfis atribuídos — o que a gestão atribui e remove.</param>
/// <param name="EffectivePermissions">
/// União das permissões dos perfis de <paramref name="EffectiveRoles"/>, pela resolução dos produtos — inclui as do
/// perfil implícito do tenant (ADR-0056).
/// </param>
/// <param name="ExternalLogins">Provedores externos vinculados — só o nome, nunca o identificador.</param>
/// <param name="TwoFactorEnabled">Segundo fator ativado (entrega D).</param>
/// <param name="HasPassword">Se a conta já tem senha definida (ADR-0033: nasce sem, até o convite ser aceito).</param>
/// <param name="LocalLoginEnabled">Se a conta aceita login local (usuário/senha, ADR-0033).</param>
/// <param name="DisplayName">Nome de exibição, opcional (#30).</param>
/// <param name="RoleAssignments">
/// Os mesmos nomes de <paramref name="Roles"/>, com a origem de cada atribuição (issue #28) — a
/// tela de gestão usa isto para não deixar o admin tentar remover à mão o que a sincronização de
/// grupo devolveria.
/// </param>
/// <param name="Membership">
/// Relação com o tenant da rota (<see cref="MembershipStates"/>, ADR-0040). Para quem não é dono, os
/// campos de credencial saem vazios: são da pessoa, não do vínculo.
/// </param>
/// <param name="OwnerTenantId">
/// Tenant dono da conta (<c>User.TenantId</c>); <paramref name="TenantId"/> é o da rota. Entra NO FIM,
/// como o vínculo — a tela mostra de onde vem quem é membro.
/// </param>
/// <param name="DirectoryManaged">
/// A conta é gerida pelo diretório federado (ADR-0055): só a conta gerida é desativada e reativada pela sincronização.
/// Vazio para quem é só membro do tenant — é estado do tenant dono.
/// </param>
/// <param name="DeactivationOrigin">Quem desativou a conta (<see cref="DeactivationOrigins"/>); <c>None</c> enquanto ativa.</param>
/// <param name="EffectiveRoles">
/// Perfis que o token de pessoa leva no tenant da rota: os atribuídos mais o implícito do tenant, para conta dona e
/// membro ativo (ADR-0056). É o dado da pré-visualização por perfis (ADR-0060). Não diz se a conta PODE receber token:
/// conta desativada ou vínculo suspenso não recebem nenhum, e isso está em <paramref name="Status"/> e
/// <paramref name="Membership"/>.
/// </param>
/// <remarks>
/// <paramref name="HasPassword"/>, <paramref name="LocalLoginEnabled"/>, <paramref name="DisplayName"/>
/// e <paramref name="RoleAssignments"/> entram NO FIM: o record é posicional e consumido pelo
/// client NSwag — inserir no meio renumeraria os campos existentes.
/// </remarks>
public sealed record UserDetailDto(
	Guid Id,
	string Email,
	Guid TenantId,
	string Status,
	DateTimeOffset? LockoutEnd,
	IReadOnlyList<string> Roles,
	IReadOnlyList<string> EffectivePermissions,
	IReadOnlyList<string> ExternalLogins,
	bool HasPassword,
	bool LocalLoginEnabled,
	bool TwoFactorEnabled,
	string? DisplayName = null,
	IReadOnlyList<RoleAssignmentDto>? RoleAssignments = null,
	string? Membership = null,
	Guid? OwnerTenantId = null,
	bool DirectoryManaged = false,
	string? DeactivationOrigin = null,
	IReadOnlyList<string>? EffectiveRoles = null);

/// <summary>Um perfil do usuário com a origem da atribuição, para exibição (issue #28, ADR-0036).</summary>
/// <param name="Name">Nome do perfil.</param>
/// <param name="Origin">Origem da atribuição (<c>Manual</c> ou <c>Directory</c>).</param>
/// <param name="SourceGroupId">Id do grupo do Entra ID que originou, quando <see cref="Origin"/> é <c>Directory</c>.</param>
public sealed record RoleAssignmentDto(string Name, RoleAssignmentOrigin Origin, Guid? SourceGroupId);
