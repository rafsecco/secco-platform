using System.Text.Json;
using System.Net.Http.Json;
using FluentAssertions;
using Microsoft.Extensions.DependencyInjection;
using Secco.SecureGate.Application;
using Secco.SecureGate.Domain.Tenants;
using Secco.SecureGate.Infrastructure.Contexts;
using Xunit;

namespace Secco.SecureGate.Tests.Integration;

/// <summary>
/// O acesso efetivo do detalhe do usuário é o mesmo que o token leva (ADR-0060): os perfis atribuídos mais o
/// implícito do tenant (ADR-0056), para conta dona e membro ativo. Antes, o detalhe usava só as atribuições e
/// mostrava menos do que a pessoa tinha.
/// </summary>
[Collection(SharedApiCollectionDefinition.Name)]
public class UserDetailEffectiveAccessTests(SecureGateApiFactory factory) : IAsyncLifetime
{
	private const string Implicit = SecureGatePlatform.TenantMemberRole;
	private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);

	public async Task InitializeAsync() => await factory.EnsureDatabaseMigratedAsync();

	public Task DisposeAsync() => Task.CompletedTask;

	private static string Email(string prefix) => $"{prefix}-{Guid.NewGuid():N}@secco.test";

	private static IReadOnlyList<string?> Strings(JsonElement element, string property) =>
		[.. element.GetProperty(property).EnumerateArray().Select(item => item.GetString())];

	private async Task<JsonElement> GetUserAsync(Guid tenantId, Guid userId)
	{
		using var admin = IdentitySeed.AdminClient(factory);

		return await admin.GetFromJsonAsync<JsonElement>($"/api/v1/tenants/{tenantId}/users/{userId}", Json);
	}

	private async Task<Guid> TenantWithImplicitAsync(params string[] implicitPermissions)
	{
		var tenantId = await IdentitySeed.TenantAsync(factory);
		await IdentitySeed.ImplicitRoleAsync(factory, tenantId, implicitPermissions);

		return tenantId;
	}

	private async Task MembershipAsync(Guid userId, Guid tenantId, bool suspended)
	{
		using var scope = factory.Services.CreatePlatformScope();
		var context = scope.ServiceProvider.GetRequiredService<SecureGateDbContext>();
		var membership = new TenantMembership(userId, tenantId, DateTimeOffset.UtcNow);

		if (suspended)
		{
			membership.Suspend();
		}

		context.TenantMemberships.Add(membership);
		await context.SaveChangesAsync();
	}

	[Fact]
	public async Task GetUser_ContaDona_IncluiOImplicitoNosPerfisEPermissoesEfetivos()
	{
		var tenantId = await TenantWithImplicitAsync("manuais:read");
		await IdentitySeed.RoleAsync(factory, tenantId, "leitor", "documentos:read");
		var userId = await IdentitySeed.UserAsync(factory, tenantId, Email("dono"), "leitor");

		var user = await GetUserAsync(tenantId, userId);

		Strings(user, "effectiveRoles").Should().BeEquivalentTo(Implicit, "leitor");
		Strings(user, "effectivePermissions").Should().Equal("documentos:read", "manuais:read");
	}

	[Fact]
	public async Task GetUser_PerfisAtribuidos_NaoGanhamOImplicito()
	{
		// A gestão atribui e remove o que está em roles; o implícito não se atribui nem se remove (ADR-0056)
		var tenantId = await TenantWithImplicitAsync("manuais:read");
		await IdentitySeed.RoleAsync(factory, tenantId, "leitor", "documentos:read");
		var userId = await IdentitySeed.UserAsync(factory, tenantId, Email("dono"), "leitor");

		var user = await GetUserAsync(tenantId, userId);

		Strings(user, "roles").Should().Equal("leitor");
		user.GetProperty("roleAssignments").EnumerateArray()
			.Select(assignment => assignment.GetProperty("name").GetString())
			.Should().Equal("leitor");
	}

	[Fact]
	public async Task GetUser_ContaSemPerfilAtribuido_TemAsPermissoesDoImplicito()
	{
		var tenantId = await TenantWithImplicitAsync("manuais:read");
		var userId = await IdentitySeed.UserAsync(factory, tenantId, Email("dono"));

		var user = await GetUserAsync(tenantId, userId);

		Strings(user, "roles").Should().BeEmpty();
		Strings(user, "effectiveRoles").Should().Equal(Implicit);
		Strings(user, "effectivePermissions").Should().Equal("manuais:read");
	}

	[Fact]
	public async Task GetUser_MembroAtivo_IncluiOImplicitoDoTenantDaRota()
	{
		var ownerTenant = await TenantWithImplicitAsync("documentos:read");
		var memberTenant = await TenantWithImplicitAsync("manuais:read");
		var userId = await IdentitySeed.UserAsync(factory, ownerTenant, Email("membro"));
		await MembershipAsync(userId, memberTenant, suspended: false);

		var user = await GetUserAsync(memberTenant, userId);

		Strings(user, "effectiveRoles").Should().Equal(Implicit);
		Strings(user, "effectivePermissions").Should().Equal(new[] { "manuais:read" }, "o implícito de outro tenant não entra");
	}

	[Fact]
	public async Task GetUser_VinculoSuspenso_NaoIncluiOImplicito()
	{
		var ownerTenant = await TenantWithImplicitAsync();
		var memberTenant = await TenantWithImplicitAsync("manuais:read");
		var userId = await IdentitySeed.UserAsync(factory, ownerTenant, Email("suspenso"));
		await MembershipAsync(userId, memberTenant, suspended: true);

		var user = await GetUserAsync(memberTenant, userId);

		user.GetProperty("membership").GetString().Should().Be("Suspended");
		Strings(user, "effectiveRoles").Should().BeEmpty();
		Strings(user, "effectivePermissions").Should().BeEmpty();
	}

	[Fact]
	public async Task GetUser_PerfisEfetivos_IguaisAosDoToken()
	{
		// O detalhe e o token saem do mesmo ponto: a pré-visualização da ADR-0060 só é fiel se os dois coincidirem
		var tenantId = await TenantWithImplicitAsync("manuais:read");
		await IdentitySeed.RoleAsync(factory, tenantId, "leitor", "documentos:read");
		var userId = await IdentitySeed.UserAsync(factory, tenantId, Email("dono"), "leitor");

		IReadOnlyList<string> tokenRoles;

		using (var scope = factory.Services.CreatePlatformScope())
		{
			tokenRoles = await scope.ServiceProvider
				.GetRequiredService<Secco.SecureGate.Application.Users.IUserDirectory>()
				.GetRolesInTenantAsync(userId, tenantId);
		}

		Strings(await GetUserAsync(tenantId, userId), "effectiveRoles").Should().Equal(tokenRoles);
	}
}
