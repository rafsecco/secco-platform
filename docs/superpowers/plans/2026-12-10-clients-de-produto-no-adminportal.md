# Clients de produto no AdminPortal — plano de implementação

> **For agentic workers:** REQUIRED SUB-SKILL: Use superpowers:subagent-driven-development (recommended) or superpowers:executing-plans to implement this plan task-by-task. Steps use checkbox (`- [ ]`) syntax for tracking.

**Goal:** seção *Clients* na página do tenant do AdminPortal sobre a API de clients de produto (ADR-0037).

**Architecture:** serviço `IProductClientAdminService` sobre o `ISecureGateClientFactory` (on-behalf-of, ADR-0023) e
componente `ProductClientsSection` incluído em `TenantManagement.razor`, com o secret só no estado do componente.

**Tech Stack:** .NET 10, Blazor Server, `Secco.SecureGate.Client` (NSwag), xUnit + FluentAssertions 7 + NSubstitute.

**Spec:** `docs/superpowers/specs/2026-12-10-clients-de-produto-no-adminportal-design.md`

## Global Constraints

- Contrato do SecureGate inalterado; nenhum `openapi.json` nem client regenerado.
- Secret nunca em URL, log, `ProtectedSessionStorage`, mensagem de sucesso ou de erro; `ToString()` do portador redigido.
- Escopos oferecidos: `logstream`, `notificationhub` (os dois tipos); `directory:read`, `securegate:tenant-manage` (só `client_credentials`).
- Perfis só em `client_credentials`; nunca o perfil implícito.
- Tenant de plataforma `018f0000-0000-7000-8000-0000000000ff`: sem formulário de criação.
- Sem script inline (CSP, ADR-0057): copiar por `wwwroot/admin.js`.
- Build Release com 0 warnings.

## Review Focus

- Escopo que o client já tem e a tela não conhece → aparece marcado e volta no PUT (teste em Task 1).
- Client com `Type` nulo vindo da API → tratado como `client_credentials` (teste em Task 1).
- `403` com ProblemDetails → mostra o `detail`; sem corpo → mensagem genérica (teste em Task 1).
- Redirect URIs com linhas em branco/espaços → aparadas e descartadas antes de enviar (teste em Task 1).
- Trocar o tipo no formulário de criação depois de marcar escopo só de máquina → o escopo sai do envio (teste em Task 1).

---

### Task 1: serviço, modelos e regras de escopo

**Files:**
- Create: `src/AdminPortal/Secco.AdminPortal/Services/IProductClientAdminService.cs`
- Create: `src/AdminPortal/Secco.AdminPortal/Services/ProductClientModels.cs`
- Modify: `src/AdminPortal/Secco.AdminPortal/Services/ApiErrorFormatter.cs` (403 com detail)
- Modify: `src/AdminPortal/Secco.AdminPortal/Program.cs` (registro scoped)
- Test: `tests/AdminPortal/Secco.AdminPortal.Tests/ProductClientAdminServiceTests.cs`

**Interfaces — Produces:**
- `ProductClientSummary(string ClientId, string Name, string Type, IReadOnlyList<string> Scopes, IReadOnlyList<string> Roles, DateTimeOffset? CreatedAt, IReadOnlyList<string> RedirectUris, IReadOnlyList<string> PostLogoutRedirectUris)` + `bool IsInteractive`.
- `ProductClientInput(string Name, string Type, IReadOnlyList<string> Scopes, IReadOnlyList<string> Roles, IReadOnlyList<string> RedirectUris, IReadOnlyList<string> PostLogoutRedirectUris)`.
- `IssuedClientSecret(string ClientId, string Secret)` — `ToString()` => `IssuedClientSecret { ClientId = …, Secret = *** }`.
- `ProductClientScopes`: `ClientCredentials`/`AuthorizationCode` (strings), `Offered(string type)`, `Sanitize(string type, IEnumerable<string> scopes)` (remove só os só-de-máquina quando interativo; preserva desconhecidos), `ParseUris(string? text)`.
- `PlatformTenant.Id`.
- `IProductClientAdminService`: `ListAsync(Guid)`, `CreateAsync(Guid, ProductClientInput)` → `IssuedClientSecret`, `UpdateAsync(Guid, string clientId, ProductClientInput)`, `RotateSecretAsync(Guid, string)` → `IssuedClientSecret`, `DeleteAsync(Guid, string)`; todos com `CancellationToken`.

- [ ] Testes: `List_ProjectsDtoWithoutSecret` (tipo nulo → `client_credentials`), `Create_SendsFullRequestAndReturnsSecret`, `Update_SendsCompleteSetIncludingEmptyLists`, `Rotate_ReturnsNewSecret`, `Delete_CallsApi`, `IssuedClientSecret_ToString_DoesNotContainSecret`, `ProductClientSummary_HasNoSecretProperty`, `Offered_Interactive_ExcludesMachineOnlyScopes`, `Sanitize_Interactive_DropsMachineOnlyKeepsUnknown`, `ParseUris_TrimsAndDropsBlank`, `Describe_403WithDetail_ShowsDetail`, `Describe_409WithDetail_ShowsDetail`.
- [ ] Rodar: falham por não compilar.
- [ ] Implementar; o `UpdateAsync` envia `Type` e listas vazias (nunca nulo) para roles/URIs.
- [ ] Rodar `dotnet test tests/AdminPortal/Secco.AdminPortal.Tests -c Release`: verde.
- [ ] Commit `feat(adminportal): servico de clients de produto`.

### Task 2: seção *Clients* na página do tenant

**Files:**
- Create: `src/AdminPortal/Secco.AdminPortal/Components/Pages/ProductClientsSection.razor`
- Create: `src/AdminPortal/Secco.AdminPortal/wwwroot/admin.js`
- Modify: `src/AdminPortal/Secco.AdminPortal/Components/App.razor` (script `admin.js`)
- Modify: `src/AdminPortal/Secco.AdminPortal/Components/Pages/TenantManagement.razor` (inclui a seção, passa `TenantId` e os perfis atribuíveis)
- Modify: `src/AdminPortal/Secco.AdminPortal/wwwroot/app.css` (caixa do secret)

**Interfaces — Consumes:** Task 1.

- Parâmetros: `[Parameter] Guid TenantId`, `[Parameter] IReadOnlyList<RoleSummary>? Roles`.
- Estado do secret: `IssuedClientSecret? _issued`, zerado em `CloseSecret()` e `Dispose()`; nenhum `Logger` recebe o objeto.
- Copiar: `JS.InvokeVoidAsync("seccoAdmin.copyText", _secretElement)` (ElementReference); `admin.js` usa `navigator.clipboard.writeText(element.textContent)`.
- Confirmações com os textos: rotação — "O secret anterior deixa de valer na hora: toda aplicação que usa este client para de obter token até receber o novo."; exclusão — "Tokens já emitidos continuam valendo até expirar; nenhum token novo sai para este client."
- Aviso da caixa: "Guarde agora; ele não aparece de novo."
- Formulário de alteração: "Alterar acesso não troca o secret."
- [ ] Build Release 0 warnings; suíte do AdminPortal verde.
- [ ] Verificação no navegador contra o DEV (critérios de aceite da spec).
- [ ] Commit `feat(adminportal): secao de clients de produto na pagina do tenant`.

### Task 3: documentação

- [ ] README do AdminPortal (seção nova; tirar de "Ainda não tem tela"), guia de implantação (tela + API equivalente), roadmap (linha do backlog), CHANGELOG (Não publicado → AdminPortal).
- [ ] Suíte da solution (`dotnet test Secco.Platform.slnx -c Release`) verde.
- [ ] Commit `docs(adminportal): clients de produto pela tela`.
