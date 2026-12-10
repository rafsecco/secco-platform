using FluentAssertions;
using NSubstitute;
using Secco.AdminPortal.Services;
using Secco.SecureGate.Client;
using Xunit;

namespace Secco.AdminPortal.Tests;

/// <summary>
/// Clients de produto no portal (ADR-0037): o serviço chama a API do SecureGate on-behalf-of o operador e
/// projeta os DTOs; o secret só existe no retorno de criar e de rotacionar, e nunca no <c>ToString()</c>.
/// </summary>
public class ProductClientAdminServiceTests
{
	private static readonly Guid Tenant = Guid.NewGuid();
	private static readonly string[] GestaoScopes = ["securegate:tenant-manage", "directory:read"];
	private static readonly string[] GestaoRoles = ["gestao"];
	private static readonly string[] LoginScopes = ["logstream"];
	private static readonly string[] LoginRedirects = ["https://app.exemplo.com.br/signin-oidc"];

	private static (SecureGateProductClientAdminService Service, ISecureGateClient Client) Build()
	{
		var client = Substitute.For<ISecureGateClient>();
		var factory = Substitute.For<ISecureGateClientFactory>();
		factory.CreateAsync(Arg.Any<CancellationToken>()).Returns(client);

		return (new SecureGateProductClientAdminService(factory), client);
	}

	[Fact]
	public async Task Listar_ProjetaOsDtosSemSecret()
	{
		var (service, client) = Build();
		var createdAt = new DateTimeOffset(2026, 12, 10, 12, 0, 0, TimeSpan.Zero);
		client.ListProductClientsAsync(Tenant, Arg.Any<CancellationToken>()).Returns(new List<ProductClientDto>
		{
			new()
			{
				ClientId = "cli_maquina", Name = "meu-produto-integracao", Scopes = ["logstream", "notificationhub"],
				Roles = ["integracao"], CreatedAt = createdAt, Type = null,
			},
			new()
			{
				ClientId = "cli_login", Name = "meu-produto-login", Scopes = ["logstream"], Roles = [],
				Type = "authorization_code", RedirectUris = ["https://app.exemplo.com.br/signin-oidc"],
				PostLogoutRedirectUris = ["https://app.exemplo.com.br/"],
			},
		});

		var clients = await service.ListAsync(Tenant);

		clients.Should().HaveCount(2);
		clients[0].ClientId.Should().Be("cli_maquina");
		clients[0].Type.Should().Be(ProductClientScopes.ClientCredentials, "tipo nulo é client_credentials na API");
		clients[0].IsInteractive.Should().BeFalse();
		clients[0].Scopes.Should().Equal("logstream", "notificationhub");
		clients[0].Roles.Should().Equal("integracao");
		clients[0].CreatedAt.Should().Be(createdAt);
		clients[0].RedirectUris.Should().BeEmpty();
		clients[1].IsInteractive.Should().BeTrue();
		clients[1].RedirectUris.Should().Equal("https://app.exemplo.com.br/signin-oidc");
		clients[1].PostLogoutRedirectUris.Should().Equal("https://app.exemplo.com.br/");
	}

	[Fact]
	public void ResumoDoClient_NaoTemOndeGuardarSecret() =>
		typeof(ProductClientSummary).GetProperties()
			.Should().NotContain(property => property.Name.Contains("Secret", StringComparison.OrdinalIgnoreCase));

	[Fact]
	public async Task Criar_EnviaOPedidoCompletoEDevolveOSecret()
	{
		var (service, client) = Build();
		client.CreateProductClientAsync(Tenant, Arg.Any<ProductClientRequest>(), Arg.Any<CancellationToken>())
			.Returns(new CreatedProductClientDto { ClientId = "cli_novo", Name = "meu-produto-gestao", ClientSecret = "s3cr3t-valor" });

		var issued = await service.CreateAsync(Tenant, new ProductClientInput(
			"meu-produto-gestao", ProductClientScopes.ClientCredentials,
			["securegate:tenant-manage", "directory:read"], ["gestao"], [], []));

		issued.ClientId.Should().Be("cli_novo");
		issued.Secret.Should().Be("s3cr3t-valor");
		await client.Received(1).CreateProductClientAsync(
			Tenant,
			Arg.Is<ProductClientRequest>(request =>
				request.Name == "meu-produto-gestao"
				&& request.Type == "client_credentials"
				&& request.Scopes.SequenceEqual(GestaoScopes)
				&& request.Roles.SequenceEqual(GestaoRoles)
				&& request.RedirectUris.Count == 0
				&& request.PostLogoutRedirectUris.Count == 0),
			Arg.Any<CancellationToken>());
	}

	[Fact]
	public async Task Alterar_EnviaOConjuntoCompleto_ComListasVaziasNuncaNulas()
	{
		var (service, client) = Build();

		await service.UpdateAsync(Tenant, "cli_login", new ProductClientInput(
			"meu-produto-login", ProductClientScopes.AuthorizationCode, ["logstream"], [],
			["https://app.exemplo.com.br/signin-oidc"], []));

		// PUT de conjunto completo (ADR-0034): lista nula seria "não sei", e a API trata o corpo como o estado final
		await client.Received(1).UpdateProductClientAsync(
			Tenant,
			"cli_login",
			Arg.Is<ProductClientRequest>(request =>
				request.Name == "meu-produto-login"
				&& request.Type == "authorization_code"
				&& request.Scopes.SequenceEqual(LoginScopes)
				&& request.Roles != null && request.Roles.Count == 0
				&& request.RedirectUris.SequenceEqual(LoginRedirects)
				&& request.PostLogoutRedirectUris != null && request.PostLogoutRedirectUris.Count == 0),
			Arg.Any<CancellationToken>());
	}

	[Fact]
	public async Task Rotacionar_DevolveONovoSecret()
	{
		var (service, client) = Build();
		client.RotateProductClientSecretAsync(Tenant, "cli_maquina", Arg.Any<CancellationToken>())
			.Returns(new ProductClientSecretDto { ClientId = "cli_maquina", ClientSecret = "novo-valor" });

		var issued = await service.RotateSecretAsync(Tenant, "cli_maquina");

		issued.Should().BeEquivalentTo(new { ClientId = "cli_maquina", Secret = "novo-valor" });
	}

	[Fact]
	public async Task Excluir_ChamaAApi()
	{
		var (service, client) = Build();

		await service.DeleteAsync(Tenant, "cli_maquina");

		await client.Received(1).DeleteProductClientAsync(Tenant, "cli_maquina", Arg.Any<CancellationToken>());
	}

	[Fact]
	public void SecretEmitido_ToString_NaoMostraOValor()
	{
		// Record imprime todas as propriedades: um log acidental do objeto vazaria o secret
		var issued = new IssuedClientSecret("cli_novo", "s3cr3t-valor");

		issued.ToString().Should().Contain("cli_novo").And.NotContain("s3cr3t-valor");
		$"{issued}".Should().NotContain("s3cr3t-valor");
	}

	[Fact]
	public void EscoposOferecidos_ClientCredentials_IncluemOsDeMaquina() =>
		ProductClientScopes.Offered(ProductClientScopes.ClientCredentials)
			.Should().Equal("logstream", "notificationhub", "directory:read", "securegate:tenant-manage");

	[Fact]
	public void EscoposOferecidos_Interativo_SoOsDeProduto() =>
		ProductClientScopes.Offered(ProductClientScopes.AuthorizationCode)
			.Should().Equal("logstream", "notificationhub");

	[Fact]
	public void Sanear_Interativo_TiraOsDeMaquinaEPreservaODesconhecido() =>
		ProductClientScopes.Sanitize(
				ProductClientScopes.AuthorizationCode, ["logstream", "directory:read", "securegate:tenant-manage", "futuro"])
			.Should().Equal("logstream", "futuro");

	[Fact]
	public void Sanear_ClientCredentials_NaoTiraNada() =>
		ProductClientScopes.Sanitize(ProductClientScopes.ClientCredentials, ["directory:read", "futuro"])
			.Should().Equal("directory:read", "futuro");

	[Fact]
	public void LerUris_AparaEDescartaLinhasVazias() =>
		ProductClientScopes.ParseUris("  https://a.exemplo/signin-oidc \r\n\r\n   \nhttps://b.exemplo/cb\n")
			.Should().Equal("https://a.exemplo/signin-oidc", "https://b.exemplo/cb");

	[Fact]
	public void LerUris_Nulo_ListaVazia() =>
		ProductClientScopes.ParseUris(null).Should().BeEmpty();

	[Fact]
	public void TenantDePlataforma_EOGuidFixoDoSeed() =>
		PlatformTenant.Id.Should().Be(Guid.Parse("018f0000-0000-7000-8000-0000000000ff"));

	[Fact]
	public void Erro403ComDetalhe_MostraODetalhe() =>
		ApiErrorFormatter.Describe(403, """{"title":"Forbidden","detail":"Só o operador concede securegate:tenant-manage."}""")
			.Should().Be("Só o operador concede securegate:tenant-manage.");

	[Fact]
	public void Erro403SemCorpo_MensagemGenerica() =>
		ApiErrorFormatter.Describe(403, null).Should().Be("Você não tem permissão para esta operação.");

	[Fact]
	public void Erro409_MostraODetalheNuncaOStatus() =>
		ApiErrorFormatter.Describe(409, """{"title":"Conflict","detail":"Já existe um client com este nome no tenant."}""")
			.Should().Be("Já existe um client com este nome no tenant.").And.NotContain("409");
}
