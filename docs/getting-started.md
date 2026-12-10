# Começando — adotando a Secco Platform

Guia para **consumir** a plataforma: instalar os pacotes, subir um produto sobre o SDK, gerar um serviço novo pelo template e falar com os outros produtos pelos clients gerados. Para a visão de arquitetura, veja [architecture-overview.md](architecture-overview.md); para as decisões, as [ADRs](adr/secco-platform-adrs.md).

## 1. Configurar o feed (GitHub Packages)

Os pacotes `Secco.*` são publicados no **GitHub Packages** (ADR-0011). Adicione o feed ao `nuget.config` do seu repositório, restringindo `Secco.*` a ele (supply chain — o resto vem do nuget.org):

```xml
<?xml version="1.0" encoding="utf-8"?>
<configuration>
  <packageSources>
    <clear />
    <add key="nuget.org" value="https://api.nuget.org/v3/index.json" />
    <add key="secco" value="https://nuget.pkg.github.com/rafsecco/index.json" />
  </packageSources>
  <packageSourceMapping>
    <packageSource key="nuget.org"><package pattern="*" /></packageSource>
    <packageSource key="secco"><package pattern="Secco.*" /></packageSource>
  </packageSourceMapping>
</configuration>
```

O GitHub Packages exige autenticação mesmo para leitura. Use um **Personal Access Token (classic)** com o escopo `read:packages`:

```bash
dotnet nuget add source "https://nuget.pkg.github.com/rafsecco/index.json" \
  --name secco --username <seu-usuario> --password <PAT> --store-password-in-clear-text
```

> Em CI, prefira injetar o token por variável de ambiente / secret em vez de commitá-lo.

## 2. Instalar os pacotes

Versões publicadas atuais:

| Pacote | Versão | Para quê |
|---|---|---|
| `Secco.SharedKernel` | 0.7.18 | `Result<T>`, paginação, entidades base, claims/permissions |
| `Secco.SDK.AspNetCore` | 0.11.2 | Cross-cutting de runtime (auth, tenancy, correlation, health, resiliência, autorização, OpenAPI, background jobs, cabeçalhos de segurança) |
| `Secco.SDK.EntityFrameworkCore` | 0.7.0 | `SeccoDbContext`, nomenclatura de banco por convention (ADR-0017), cifragem de segredo em repouso (ADR-0025) e de arquivo em streaming (ADR-0061) |
| `Secco.SDK.Testing` | 0.3.0 | Base das factories de teste de integração (ADR-0027); marcado `DevelopmentDependency` |
| `Secco.SecureGate.Client` | 0.27.1 | Client do SecureGate + `ITenantCatalog`/`IPermissionResolver` prontos |
| `Secco.LogStream.Client` | 0.5.1 | Client do LogStream |
| `Secco.SDK.RelyingParty` | 0.2.2 | Custódia do token da pessoa para relying party on-behalf-of (cofre no servidor, renovação, handler de Bearer) |
| `Secco.SDK.ClientCredentials` | 0.1.25 | Client credentials OAuth 2 entre produtos; os clients de produto o usam sozinhos |
| `Secco.SDK.Logging` | 0.2.1 | Sink `ILogger` → LogStream (`AddLogStream()`, ADR-0008) |
| `Secco.SDK.Email` | 0.1.0 | Envio de e-mail (`ISeccoEmailSender`, SMTP/SendGrid por configuração, ADR-0033) |
| `Secco.SDK.Imaging` | 0.2.0 | Tratamento seguro de imagem enviada (`ISeccoImageProcessor`, variantes sem metadados, SkiaSharp atrás de porta interna, ADR-0042) |
| `Secco.SDK.Documents` | 0.1.0 | Exportação de listagens em Excel e PDF tabular gerada no servidor (`ISeccoDocumentExporter`, gravadores próprios, memória constante, ADR-0058) |
| `Secco.NotificationHub.Client` | 0.6.0 | Client do NotificationHub |
| `Secco.Templates` | 0.5.0 | `dotnet new secco-service` |

> **`Secco.SDK.Logging` 0.1.0 não serve mais.** Ela foi empacotada quando o `Secco.LogStream.Client` ainda era 0.2.0 e chama um método que a 0.3.0 renomeou. Com os dois pacotes na versão mais recente, o despacho do lote falha e o dispatcher engole a exceção por design (ADR-0008) — o sintoma é log que não chega, sem nada cair. Use a 0.1.1 ou posterior (a atual é a 0.2.1).

```bash
dotnet add package Secco.SDK.AspNetCore
dotnet add package Secco.SDK.EntityFrameworkCore
```

## 3. Subir uma API sobre o SDK

O SDK compõe todo o cross-cutting da plataforma numa chamada (ADR-0004):

```csharp
var builder = WebApplication.CreateBuilder(args);

builder.Services.AddSeccoPlatform();   // correlation + auth + tenancy + health + resilience + authorization
builder.Services.AddSeccoOpenApi();    // OpenAPI com as convenções da plataforma (ADR-0006)

var app = builder.Build();

app.UseSeccoPlatform();                // ordem fixa: correlation → auth → tenancy → authorization
app.MapSeccoPlatform();                // health checks + defaults
app.MapOpenApi().AllowAnonymous();

await app.RunAsync();
```

Configuração mínima (`appsettings.json`) — autenticação valida os JWT emitidos pelo SecureGate via Authority/JWKS (ADR-0007); em DEV, uma chave HS256 é permitida:

```jsonc
{
  "Secco": {
    "Authentication": {
      "Audience": "secco-meuproduto",
      "Authority": "https://securegate.interno"    // ou, em DEV: "DevelopmentSigningKey": "<32+ chars>" + "Issuer"
    }
  }
}
```

Persistência com a nomenclatura de banco automática (ADR-0017):

```csharp
public sealed class MeuDbContext(DbContextOptions<MeuDbContext> options) : SeccoDbContext(options)
{
    public DbSet<MinhaEntidade> MinhasEntidades { get; set; }   // → tb_minhas_entidades, colunas ds_/dt_/fl_/...
}
```

## 4. Gerar um produto novo pelo template

A forma canônica de criar um produto (nunca copiar outro à mão):

```bash
dotnet new install Secco.Templates
dotnet new secco-service -n Secco.MeuProduto
```

O template gera as 4 camadas (ADR-0002), SDK plugado, OpenAPI + Scalar, client NSwag, migrations por engine (SQL Server + PostgreSQL), testes (unit + Testcontainers + contrato) e Docker — com um recurso **Sample** completo e apagável como referência executável.

## 5. Falar com os outros produtos (clients NSwag)

Comunicação entre produtos é **exclusivamente** pelos clients gerados (ADR-0006) — `HttpClient` manual é proibido. O `Secco.SecureGate.Client` ainda entrega implementações prontas para os produtos:

```csharp
builder.Services.AddSeccoPlatform();

// Catálogo central de tenants (ADR-0005) e resolução de permissões (ADR-0021),
// on-behalf-of via client credentials — least privilege por scope
builder.Services.AddSecureGateTenantCatalog();
builder.Services.AddSecureGatePermissionResolver();
```

```jsonc
{
  "Secco": {
    "SecureGate": {
      "BaseUrl": "https://securegate.interno",
      "ClientId": "meuproduto-service",
      "ClientSecret": "<segredo>",
      "Product": "meuproduto"
    }
  }
}
```

Sem a seção `Secco:SecureGate`, o produto segue no catálogo por configuração do SDK (DEV) — o comportamento local não muda. Autorização por permissão nos endpoints:

```csharp
group.MapGet("/recursos", Handler)
    .RequireAuthorization(MeuProdutoPermissions.Recursos.Read);   // "recursos:read" — resolvido em runtime, fail-closed
```

## 6. Registrar os clients OAuth no SecureGate

O `ClientId`/`ClientSecret` acima precisa existir no SecureGate. Há dois tipos de client, e cada um nasce por um caminho só (ADR-0037).

**Client de plataforma: sem tenant, declarado na configuração do SecureGate.** São os serviços da instalação: um produto que lê o catálogo ou resolve permissões (como o `meuproduto-service` acima), o AdminPortal, a identidade de auditoria. O token sai **sem** `tenant_id`, e o tenant alvo viaja no `X-Tenant-Id`. Declare cada um em `SecureGate:PlatformClients`, no SecureGate:

```jsonc
{
  "SecureGate": {
    "PlatformClients": [
      {
        "ClientId": "meuproduto-service",
        "Type": "ClientCredentials",                 // ou "AuthorizationCode" (+ RedirectUris, PKCE obrigatório)
        "Scopes": [ "catalog:meuproduto", "authorization:read", "logstream" ],
        "Roles": [ "meuproduto-service" ]
      }
    ]
  }
}
```

O `ClientSecret` vem de variável de ambiente (`SecureGate__PlatformClients__0__ClientSecret`) ou de cofre, nunca de arquivo versionado, e precisa de ao menos 32 caracteres fora de Development. A lista é a fonte da verdade: ela é reconciliada pelo **seed de referência**, que cria, atualiza e **remove** client de plataforma que saiu dela. Configuração inválida derruba o startup. Fora de Development, a lista é aplicada pelo comando `migrate` do deploy (seção 7).

**Client de produto: vinculado a um tenant, registrado pelo operador.** É a credencial de um sistema da empresa que **consome** os produtos da plataforma, por exemplo um "Sistema de compras" que grava log. O caminho normal é o AdminPortal, na seção **Clients** da página do tenant: ela mostra o secret uma única vez, com botão de copiar, e só oferece o que a API aceita. A API é equivalente, com escopo `securegate:admin`, pelo `Secco.SecureGate.Client`:

```csharp
var created = await secureGate.CreateProductClientAsync(tenantId, new ProductClientRequest
{
    Name = "Sistema de compras",
    Scopes = ["logstream"],          // logstream, notificationhub; e, só em client de máquina, directory:read e securegate:tenant-manage
    Roles = ["compras-writer"],      // perfis que já existem no tenant
});
// created.ClientId (cli_…) e created.ClientSecret — o secret aparece só aqui e na rotação
```

O token desse client sai **com** `tenant_id`. Um `X-Tenant-Id` de outro tenant é recusado com `400` pelo SDK, então o secret pode ser entregue a outro time sem que ele alcance outro tenant. Os escopos de infraestrutura (`securegate:admin`, `authorization:read`, `catalog:*`) não são concedíveis por esta via. Um sistema que precise deles é serviço de plataforma e entra pela configuração. Para trocar o secret use `RotateProductClientSecretAsync`, que invalida o anterior na hora; para revogar, `DeleteProductClientAsync`.

## 7. Implantar: `migrate` antes das réplicas

> **Implantando os serviços da plataforma** (SecureGate, LogStream, NotificationHub, AdminPortal)? Eles são distribuídos como imagem no GHCR. Siga o [guia de implantação](guia-de-implantacao.md), que traz o compose de host único, as variáveis de cada serviço e a ordem dos `migrate`. Esta seção descreve o mecanismo, que vale também para o produto que você gerar pelo template.

Fora de Development, nenhuma API migra banco nem roda seed sozinha no startup (ADR-0005/0038). Quem faz isso é o **verbo `migrate` do próprio binário**. Ele aplica as migrations e, só se todas passarem, o seed de referência, e depois sai sem subir o servidor:

```bash
dotnet Secco.SecureGate.Api.dll migrate   # mesma imagem e mesma configuração da API
echo $?                                    # 0 = tudo aplicado; 1 = alguma falha (o log diz qual alvo)
```

Rode-o **antes** de subir as réplicas da versão nova, como passo do pipeline, job ou *init container*:

```yaml
# Kubernetes: a API só inicia depois que o migrate termina com 0
initContainers:
  - name: migrate
    image: <a mesma imagem da API>
    args: ["migrate"]                      # vira argumento do ENTRYPOINT ["dotnet", "Secco.X.Api.dll"]
    envFrom: [{ secretRef: { name: <a mesma configuração da API> } }]
```

O que cada produto faz:

- **SecureGate:** migra o banco de plataforma e roda o seed de referência (escopos, tenant e papel de operador, clients de `SecureGate:PlatformClients`). Se a API subir com migration pendente, ela **se recusa a iniciar** e manda rodar `migrate`. `SecureGate:Database:VerifyMigrationsOnStartup` existe para os testes de integração; não desligue em produção.
- **LogStream, NotificationHub e produtos gerados pelo template:** o `migrate` migra os bancos de todos os tenants do catálogo. Um tenant que falha não impede os outros, e o comando sai com `1` listando os que falharam. Um **tenant criado depois do deploy**, com o banco provisionado pelo SecureGate (ADR-0028), é migrado no **primeiro uso**, sem reiniciar nada. Se o banco dele estiver fora, só esse tenant recebe `503` com `Retry-After`, e a próxima tentativa acontece depois de 15 segundos.

**SecureGate: duas credenciais de banco (ADR-0041).** O banco do SecureGate tem Row-Level Security, e a credencial que a API usa **não pode ser dona do banco** — o dono consegue desligar a política. `SecureGate:Database:MigrationConnectionString` é a credencial do `migrate` (dona, faz o DDL); `SecureGate:Database:ConnectionString` é a do runtime (SQL Server: `db_datareader` + `db_datawriter`; Postgres: sem `BYPASSRLS`, não superusuário, não dona das tabelas). O `migrate` precisa das duas (o seed de referência roda com a de runtime). Fora de Development, a API **recusa subir** com credencial de runtime dona; `SecureGate:Database:VerifyRuntimeIsNotOwner` existe para cenários de teste, não desligue em produção. Ver dado direto no banco (ferramenta SQL), mesmo como dono ou `sa`, exige antes `EXEC sp_set_session_context N'secco_mode', N'platform'` (SQL Server) ou `SELECT set_config('secco.mode', 'platform', false)` (Postgres): sem contexto, o RLS não mostra nada.

Criar o banco (`CREATE DATABASE`) não é papel do `migrate`. Os bancos de tenant vêm do provisionamento do SecureGate, e os de plataforma (SecureGate e Hangfire do NotificationHub) são criados pelo DBA.

## 8. Publicar o catálogo de permissões

O SecureGate só aceita atribuir a um perfil uma permissão nova que esteja no **catálogo** de algum produto (ADR-0039). Cada produto declara o seu catálogo no código e o publica no `migrate`.

```csharp
// Application: ao lado das constantes, com a descrição que o admin vê
public static IReadOnlyList<SeccoPermissionDefinition> Catalog { get; } =
[
    new(Pedidos.Read,    "Consultar pedidos"),
    new(Pedidos.Aprovar, "Aprovar pedidos"),
];

// Infrastructure (composição): publica no seed de referência, rodado pelo `migrate`
services.AddSecureGatePermissionCatalogPublisher();
services.AddSeccoReferenceSeeder((serviceProvider, cancellationToken) =>
    serviceProvider.GetRequiredService<ISecureGatePermissionCatalogPublisher>()
        .PublishAsync("meuproduto", MeuProdutoPermissions.Catalog, cancellationToken),
    order: int.MaxValue);
```

- O client do produto, declarado em `SecureGate:PlatformClients` (seção 6), precisa do escopo **`permissions:meuproduto`**. Sem ele, o `migrate` falha com `403`. Esse escopo só vale para o catálogo daquele produto.
- O SecureGate só registra esse escopo para os produtos da plataforma e para os que a instalação declara em **`SecureGate:PermissionCatalog:Products`** (`["meuproduto"]`). O nome é kebab-case minúsculo, com até 50 caracteres, e precisa ser o mesmo da rota de publicação. Sem a declaração, o SecureGate não sobe com o client pedindo `permissions:meuproduto`. Tirar o produto da lista não apaga o escopo.
- Sem a seção `Secco:SecureGate` (produto isolado em DEV), a publicação é pulada.
- Com o SecureGate fora do ar, o `migrate` falha e o deploy do produto para. É de propósito: sem catálogo, as permissões novas daquela versão não poderiam ser atribuídas.
- Publicar substitui o catálogo daquele produto e **nunca mexe em perfil**. Uma permissão que saiu do catálogo continua nos perfis, mas aparece como `unknownPermissions` no detalhe do perfil. O admin a remove pelo próprio perfil ou com `POST /api/v1/tenants/{id}/roles/remove-unknown-permissions`, que limpa só aquele tenant.
- Um teste por reflexão, como os de LogStream e NotificationHub, impede esquecer uma constante fora do `Catalog`. O template já gera esse teste.

## Próximos passos

- **Arquitetura**: [architecture-overview.md](architecture-overview.md) — os pilares e como os produtos se encaixam.
- **Decisões**: [ADRs](adr/secco-platform-adrs.md) — a fonte da verdade (nenhum código as contradiz).
- **Roadmap**: [roadmap.md](roadmap.md).
- **Por produto**: os READMEs em [`src/`](../src) e [`templates/`](../templates).
