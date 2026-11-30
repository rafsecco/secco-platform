using System.ComponentModel.DataAnnotations;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;
using Secco.SecureGate.Api.Identity;
using Secco.SecureGate.Application.Credentials;
using Secco.SecureGate.Application.Users;
using Secco.SecureGate.Infrastructure.Identity;

namespace Secco.SecureGate.Api.Pages.Account;

/// <summary>
/// Cadastro do segundo fator (entrega D), pelo cookie do login interativo.
/// </summary>
/// <remarks>
/// O QR é gerado no servidor e embutido na página: um gerador externo receberia o segredo TOTP da
/// pessoa, o que anularia o segundo fator antes mesmo de ele existir (ADR-0020).
/// <para>
/// Os códigos de recuperação são renderizados <b>apenas na resposta que os gerou</b> — não passam
/// por <c>TempData</c> nem por sessão, e um F5 não os traz de volta. Quem não anotou, gera outros.
/// </para>
/// <para>
/// Conta que entra só pelo diretório responde 404, como a tela de trocar senha: ali não há senha a
/// proteger com segundo fator, porque o MFA é do diretório (ADR-0026).
/// </para>
/// </remarks>
/// <param name="setup">Porta de cadastro do segundo fator.</param>
/// <param name="enableHandler">Caso de uso de ligar.</param>
/// <param name="disableHandler">Caso de uso de desligar.</param>
/// <param name="tokens">Porta de credencial, para saber se a conta usa senha local.</param>
/// <param name="userManager">Gerenciador de usuários do Identity.</param>
/// <param name="users">Diretório de usuários, para os perfis do tenant dono (ADR-0040).</param>
/// <param name="signInManager">Gerenciador de login, para renovar o cookie após a mudança.</param>
// O esquema é o cookie do login interativo, não o JwtBearer padrão da API (ADR-0007).
[Authorize(AuthenticationSchemes = "Identity.Application")]
public sealed class TwoFactorModel(
	ITwoFactorSetup setup,
	EnableTwoFactorHandler enableHandler,
	DisableTwoFactorHandler disableHandler,
	ICredentialTokens tokens,
	UserManager<User> userManager,
	IUserDirectory users,
	SignInManager<User> signInManager) : PageModel
{
	/// <summary>Campos do formulário de confirmação.</summary>
	[BindProperty]
	public InputModel Input { get; set; } = new();

	/// <summary>Segundo fator já ativado nesta conta.</summary>
	public bool Enabled { get; private set; }

	/// <summary>Conta pode desligar o próprio segundo fator (operador não pode, ADR-0030).</summary>
	public bool CanDisable { get; private set; } = true;

	/// <summary>Códigos de recuperação restantes, quando o 2FA está ligado.</summary>
	public int RecoveryCodesLeft { get; private set; }

	/// <summary>Chave em blocos, para quem prefere digitar em vez de ler o QR.</summary>
	public string? FormattedKey { get; private set; }

	/// <summary>QR embutido (<c>data:</c> URI), quando há cadastro em andamento.</summary>
	public string? QrCodeDataUri { get; private set; }

	/// <summary>
	/// Códigos recém-gerados. Vivem só nesta resposta: recarregar a página não os traz de volta.
	/// </summary>
	public IReadOnlyList<string> RecoveryCodes { get; private set; } = [];

	/// <summary>Mensagem de erro do formulário.</summary>
	public string? ErrorMessage { get; private set; }

	/// <summary>
	/// Destino depois do cadastro. O <c>/connect/authorize</c> desvia o operador sem segundo fator para cá com o
	/// próprio endereço aqui; sem devolvê-lo, o login terminava em <c>/conta</c> e a autorização se perdia.
	/// </summary>
	[BindProperty(SupportsGet = true)]
	public string? ReturnUrl { get; set; }

	/// <summary>
	/// <see cref="ReturnUrl"/> quando é local, senão nulo. É a única forma usada pela página: URL absoluta ou
	/// relativa ao protocolo (<c>//host</c>) viraria redirecionamento aberto (ADR-0020).
	/// </summary>
	public string? LocalReturnUrl =>
		!string.IsNullOrEmpty(ReturnUrl) && Url.IsLocalUrl(ReturnUrl) ? ReturnUrl : null;

	/// <summary>Código digitado na confirmação.</summary>
	public sealed class InputModel
	{
		/// <summary>Código de seis dígitos exibido pelo aplicativo autenticador.</summary>
		[Required(ErrorMessage = "Informe o código do aplicativo.")]
		[StringLength(16, ErrorMessage = "Código muito longo.")]
		public string Code { get; set; } = string.Empty;
	}

	/// <summary>Mostra o estado atual e, quando não há 2FA, inicia um cadastro.</summary>
	/// <param name="cancellationToken">Token de cancelamento.</param>
	public async Task<IActionResult> OnGetAsync(CancellationToken cancellationToken)
	{
		if (await LoadAsync(cancellationToken).ConfigureAwait(false) is not { } userId)
		{
			return NotFound();
		}

		if (!Enabled)
		{
			await StartEnrollmentAsync(userId, cancellationToken).ConfigureAwait(false);
		}

		return Page();
	}

	/// <summary>Confirma o código e liga o segundo fator.</summary>
	/// <param name="cancellationToken">Token de cancelamento.</param>
	public async Task<IActionResult> OnPostConfirmAsync(CancellationToken cancellationToken)
	{
		if (await LoadAsync(cancellationToken).ConfigureAwait(false) is not { } userId)
		{
			return NotFound();
		}

		if (!ModelState.IsValid)
		{
			await StartEnrollmentAsync(userId, cancellationToken).ConfigureAwait(false);

			return Page();
		}

		var codes = await enableHandler.HandleAsync(userId, Input.Code, cancellationToken).ConfigureAwait(false);

		if (codes.Count == 0)
		{
			ErrorMessage = "Código inválido. Confira o horário do dispositivo e tente o código atual.";
			await StartEnrollmentAsync(userId, cancellationToken).ConfigureAwait(false);

			return Page();
		}

		// A revogação derrubou as sessões; renovar o cookie mantém a desta janela, como na troca
		// de senha — ninguém é deslogado pelo próprio ato.
		if (await userManager.FindByIdAsync(userId.ToString()).ConfigureAwait(false) is { } user)
		{
			await signInManager.RefreshSignInAsync(user).ConfigureAwait(false);
		}

		Enabled = true;
		RecoveryCodes = codes;
		RecoveryCodesLeft = codes.Count;

		return Page();
	}

	/// <summary>Desliga o segundo fator e zera o cadastro.</summary>
	/// <param name="cancellationToken">Token de cancelamento.</param>
	public async Task<IActionResult> OnPostDisableAsync(CancellationToken cancellationToken)
	{
		if (await LoadAsync(cancellationToken).ConfigureAwait(false) is not { } userId)
		{
			return NotFound();
		}

		var owner = await userManager.FindByIdAsync(userId.ToString()).ConfigureAwait(false);
		// ADR-0040: a página é a pessoa decidindo sobre o próprio segundo fator; o que importa é ser operador, e
		// operador é do tenant DONO. GetRolesAsync devolveria perfis de todos os tenants, então a consulta é por tenant.
		var roles = owner is null
			? []
			: await users.GetRolesInTenantAsync(owner.Id, owner.TenantId, cancellationToken).ConfigureAwait(false);

		// O botão some para operador, mas a guarda é esta: esconder controle não é proteger.
		if (owner is not null && !OperatorTwoFactorPolicy.CanDisable(owner, roles))
		{
			ErrorMessage = "O segundo fator é obrigatório para operadores da instalação e não pode ser desativado.";

			return Page();
		}

		await disableHandler.HandleAsync(userId, cancellationToken).ConfigureAwait(false);

		if (await userManager.FindByIdAsync(userId.ToString()).ConfigureAwait(false) is { } user)
		{
			await signInManager.RefreshSignInAsync(user).ConfigureAwait(false);
		}

		return RedirectToPage("/Account/TwoFactor");
	}

	/// <summary>Carrega o estado; devolve <c>null</c> quando a conta não usa senha local.</summary>
	private async Task<Guid?> LoadAsync(CancellationToken cancellationToken)
	{
		if (userManager.GetUserId(User) is not { } id
			|| !Guid.TryParse(id, out var userId)
			|| await tokens.FindAsync(userId, cancellationToken).ConfigureAwait(false) is not { } account
			|| !account.LocalLoginEnabled
			|| !account.HasPassword)
		{
			return null;
		}

		if (await setup.GetStateAsync(userId, cancellationToken).ConfigureAwait(false) is { } state)
		{
			Enabled = state.Enabled;
			RecoveryCodesLeft = state.RecoveryCodesLeft;
		}

		if (await userManager.FindByIdAsync(userId.ToString()).ConfigureAwait(false) is { } owner)
		{
			CanDisable = OperatorTwoFactorPolicy.CanDisable(
				owner,
				await users.GetRolesInTenantAsync(owner.Id, owner.TenantId, cancellationToken).ConfigureAwait(false));
		}

		return userId;
	}

	private async Task StartEnrollmentAsync(Guid userId, CancellationToken cancellationToken)
	{
		if (await setup.StartEnrollmentAsync(userId, cancellationToken).ConfigureAwait(false) is { } enrollment)
		{
			FormattedKey = enrollment.FormattedKey;
			QrCodeDataUri = enrollment.QrCodeDataUri;
		}
	}
}
