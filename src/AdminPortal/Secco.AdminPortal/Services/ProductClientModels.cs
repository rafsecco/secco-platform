namespace Secco.AdminPortal.Services;

/// <summary>
/// Client de produto como a tela o mostra (ADR-0037). Não tem onde guardar secret: a listagem da API não o
/// devolve, e o portal não o retém entre telas.
/// </summary>
public sealed record ProductClientSummary(
	string ClientId,
	string Name,
	string Type,
	IReadOnlyList<string> Scopes,
	IReadOnlyList<string> Roles,
	DateTimeOffset? CreatedAt,
	IReadOnlyList<string> RedirectUris,
	IReadOnlyList<string> PostLogoutRedirectUris)
{
	/// <summary>Client de login de pessoa (<c>authorization_code</c>, ADR-0040).</summary>
	public bool IsInteractive => Type == ProductClientScopes.AuthorizationCode;
}

/// <summary>Entrada de criação e de alteração: o conjunto completo que o PUT grava (ADR-0034).</summary>
public sealed record ProductClientInput(
	string Name,
	string Type,
	IReadOnlyList<string> Scopes,
	IReadOnlyList<string> Roles,
	IReadOnlyList<string> RedirectUris,
	IReadOnlyList<string> PostLogoutRedirectUris);

/// <summary>
/// Secret recém-emitido (criação ou rotação), exibido uma única vez. O <see cref="ToString"/> não inclui o
/// valor: record imprime todas as propriedades, e um log acidental do objeto vazaria o secret (ADR-0020).
/// </summary>
/// <param name="ClientId">Client a que o secret pertence.</param>
/// <param name="Secret">O secret em claro — só para a caixa de exibição única.</param>
public sealed record IssuedClientSecret(string ClientId, string Secret)
{
	/// <inheritdoc />
	public override string ToString() => $"IssuedClientSecret {{ ClientId = {ClientId}, Secret = *** }}";
}

/// <summary>
/// Escopos que a tela oferece a client de produto. Espelha <c>SecureGateScopes.ProductScopes</c> e
/// <c>ClientCredentialsOnlyProductScopes</c> do SecureGate: a lista é fechada no código de lá e não há rota de
/// descoberta, então produto novo entra nos dois lugares. A API continua sendo a barreira; aqui só não se
/// oferece o que ela vai recusar.
/// </summary>
public static class ProductClientScopes
{
	/// <summary>Client de máquina.</summary>
	public const string ClientCredentials = "client_credentials";

	/// <summary>Client de login de pessoa (ADR-0040).</summary>
	public const string AuthorizationCode = "authorization_code";

	/// <summary>Escopo de gestão do próprio tenant por máquina (ADR-0052).</summary>
	public const string TenantManage = "securegate:tenant-manage";

	/// <summary>Escopo de leitura do diretório do próprio tenant (ADR-0045).</summary>
	public const string DirectoryRead = "directory:read";

	private static readonly string[] ProductScopes = ["logstream", "notificationhub"];

	private static readonly string[] MachineOnlyScopes = [DirectoryRead, TenantManage];

	/// <summary>Escopos válidos para o tipo: os só de máquina ficam fora do client interativo.</summary>
	/// <param name="type">Tipo do client.</param>
	public static IReadOnlyList<string> Offered(string type) =>
		type == AuthorizationCode ? ProductScopes : [.. ProductScopes, .. MachineOnlyScopes];

	/// <summary>Indica se o escopo só vale em client de máquina.</summary>
	/// <param name="scope">Escopo.</param>
	public static bool IsMachineOnly(string scope) => MachineOnlyScopes.Contains(scope, StringComparer.Ordinal);

	/// <summary>
	/// Tira do conjunto os escopos que o tipo não admite (trocar o tipo depois de marcar um escopo de máquina)
	/// e preserva o que a tela não conhece: ela não apaga o que não entende.
	/// </summary>
	/// <param name="type">Tipo do client.</param>
	/// <param name="scopes">Escopos marcados.</param>
	public static IReadOnlyList<string> Sanitize(string type, IEnumerable<string> scopes) =>
		[.. scopes.Where(scope => type != AuthorizationCode || !IsMachineOnly(scope)).Distinct(StringComparer.Ordinal)];

	/// <summary>Lê URIs digitadas uma por linha, aparando e descartando linhas vazias.</summary>
	/// <param name="text">Texto do campo.</param>
	public static IReadOnlyList<string> ParseUris(string? text) =>
		string.IsNullOrWhiteSpace(text)
			? []
			: [.. text.Split('\n').Select(line => line.Trim()).Where(line => line.Length > 0)];
}

/// <summary>
/// Tenant de plataforma: Guid fixo do seed de referência do SecureGate (<c>SecureGatePlatform.TenantId</c>,
/// público no guia de implantação). Nele não se cria client de produto pela tela.
/// </summary>
public static class PlatformTenant
{
	/// <summary>Identificador do tenant de plataforma.</summary>
	public static readonly Guid Id = Guid.Parse("018f0000-0000-7000-8000-0000000000ff");
}
