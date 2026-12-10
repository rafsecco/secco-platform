# Secco.SecureGate

Identity & Access Management da Secco Platform (ADR-0022): servidor OIDC (OpenIddict + ASP.NET Identity) com identidade como **dado de plataforma** — banco próprio `secco_securegate` (ADR-0017 completa) com usuários/roles por tenant, clients OIDC e o **catálogo de tenants** da plataforma (ADR-0005). Nasceu do template `secco-service` (Fase 6.1) e nenhum outro produto acessa este banco: a integração é somente via tokens (JWKS) e via `Secco.SecureGate.Client`.

## O que está entregue

### Servidor OIDC — client credentials + JWKS (Fase 6.2)

- `POST /connect/token` (client credentials), discovery em `/.well-known/openid-configuration`.
- Access tokens são **JWT puros assinados** (sem criptografia de conteúdo): os produtos validam com o `JwtBearer` padrão do SDK via Authority/JWKS — nenhum produto conhece o OpenIddict e não há chave simétrica compartilhada.
- Claims curtas (ADR-0007): `sub` = client id, `scope`, audience derivada do scope (`logstream` → `secco-logstream`).
- Certificados por ambiente: chaves efêmeras em Testing e certificado de desenvolvimento em Development. **Em qualquer outro ambiente (Production, Staging...) o certificado é obrigatório** e a API não sobe sem ele (fail-fast, ADR-0020/0062). Ele vem por `SecureGate:Signing:CertificatePath` (arquivo PKCS#12) **ou** `SecureGate:Signing:CertificateBase64` (o mesmo PKCS#12 em base64), nunca as duas formas. É o que mantém os tokens válidos quando o container é recriado.
- Scopes semeados como **seed de referência** (ADR-0019); tenant demo + client `secco-dev-console` em seed de DEV (guarda dupla).

### Catálogo de tenants (Fase 6.3)

O catálogo central que substitui o catálogo por configuração dos produtos fora de DEV. Modelo: `Tenant` + `TenantDatabase` — **uma connection string por (tenant, produto)**, refletindo o database-per-tenant por produto da ADR-0005.

**Gestão** (`/api/v1/tenants`, scope `securegate:admin` — AdminPortal/operadores):

| Endpoint | Efeito |
|---|---|
| `POST /api/v1/tenants` | Cria tenant (nasce ativo) |
| `GET /api/v1/tenants` · `GET /{id}` | Lista/consulta (NUNCA devolve connection strings) |
| `PUT /api/v1/tenants/{id}/databases/{product}` | Cadastra/rotaciona o banco do tenant no produto (write-only) |
| `POST /api/v1/tenants/{id}/activate` · `/deactivate` | Liga/desliga o tenant no catálogo |

**Catálogo** (`/api/v1/catalog/{product}/tenants[/{tenantId}]`, scope `catalog:<produto>`): a única superfície que entrega connection strings — e só as do produto do próprio scope (least privilege, ADR-0020): o client do LogStream carrega `catalog:logstream` e não lê o catálogo de nenhum outro produto. Tenants desativados somem do catálogo; desconhecido, desativado e sem banco respondem o mesmo 404.

**Cifragem em repouso (ADR-0025):** as connection strings são cifradas na coluna com AES-256-GCM (`secco-enc:v1:…`) — dump ou acesso SQL ao banco de plataforma não expõe credenciais de tenant. A chave `SecureGate:Catalog:EncryptionKey` entra no **runbook de backup com o mesmo peso do backup do banco**: perda da chave = catálogo inoperante (sem acesso aos bancos de tenant). Em Production a chave é obrigatória (fail-fast); em DEV, uma chave embutida cobre o zero-config. Valores legados em claro convergem no primeiro startup após o upgrade (re-cifra idempotente).

### `Secco.SecureGate.Client` — catálogo remoto para os produtos

Pacote NSwag (ADR-0006) que além do `ISecureGateClient` traz o `SecureGateTenantCatalog : ITenantCatalog` pronto:

```csharp
builder.Services.AddSeccoPlatform();
builder.Services.AddSecureGateTenantCatalog();   // decisão por configuração, lazy
```

```json
"Secco": { "SecureGate": {
    "BaseUrl": "https://securegate.interno",
    "ClientId": "logstream-service",
    "ClientSecret": "<segredo>",
    "Product": "logstream",
    "CacheTtlSeconds": 300
} }
```

- **Sem a seção**: o produto segue no catálogo por configuração do SDK — DEV não muda. Seção **parcial** falha rápido no primeiro uso (nunca degrada em silêncio).
- Token via client credentials com o scope `catalog:<produto>` apenas, renovado automaticamente.
- Cache in-memory por tenant com TTL curto e **stale em falha**: SecureGate indisponível não derruba produto que já resolveu o tenant (warning no log); tenant nunca visto com SecureGate fora = `TenantCatalogUnavailableException` → **503 + Retry-After** pelo pipeline de tenancy do SDK. Desativação de tenant propaga em até um TTL.
- Connection strings jamais aparecem em logs ou erros (ADR-0020).

### Roles + permissões (Fase 6.4, ADR-0021)

O token carrega apenas `role`; o mapeamento role→permissions é **por tenant** e vive aqui (padrão Identity: `tb_roles` + claims de ação em `tb_role_claims`). **Clients OIDC também têm roles** (`ds_roles`, emitidos na claim curta `role` do client credentials) — máquinas e usuários no MESMO modelo de autorização, sem caso especial.

**Gestão** (`/api/v1/tenants/{tenantId}/roles`, scope `securegate:admin`): criar role, listar com permissões e `PUT /{role}/permissions` **idempotente** (revogar = enviar o conjunto sem a permissão — propaga aos produtos em ≤ 1 TTL de cache, com o token ainda válido).

**Resolução** (`/api/v1/authorization/tenants/{tenantId}/roles/{role}/permissions`, scope único `authorization:read`): a fonte do `IPermissionResolver` remoto do SDK. Role desconhecido responde lista vazia — equivalente para autorização, e não revela o modelo de roles do tenant (ADR-0020).

No produto consumidor:

```csharp
builder.Services.AddSecureGatePermissionResolver();   // mesma seção Secco:SecureGate; Product não é exigido
```

Sem a seção, o resolver por configuração do SDK segue valendo (DEV). O token de autorização é separado do token do catálogo — cada recurso pede só o próprio scope (least privilege).

### Login de usuário (Fase 6.5, ADR-0022)

Fluxo **authorization code + PKCE** (obrigatório, inclusive para clients públicos) + refresh token. ASP.NET Identity via `AddIdentityCore` com cookie **não-default** — o esquema padrão da API segue sendo o JwtBearer da ADR-0007; o cookie serve só às telas e ao `/connect/authorize`.

| Endpoint | Papel |
|---|---|
| `/connect/authorize` | Sem sessão → desafia o cookie → tela de login; autenticado → emite o authorization code |
| `/connect/token` (`authorization_code`/`refresh_token`) | Troca o code/refresh por tokens, **re-derivando as claims do banco** a cada emissão |
| `/connect/userinfo` | Claims do usuário conforme os scopes concedidos |
| `/connect/logout` | Encerra a sessão (cookie) + end-session OIDC |
| `/login` (Razor Page) | Tela server-rendered, self-contained, antiforgery |

- **Tenant no login** (ADR-0040): email/username é único **global** e a pessoa pode ser membro de vários tenants (`tb_tenant_memberships`). O tenant do token vem da **aplicação**: client interativo vinculado a tenant (criado por `/api/v1/tenants/{id}/clients` com `type: authorization_code`) emite para ele; client sem vínculo (`SecureGate:PlatformClients`, como o AdminPortal) emite para o tenant **dono** da conta (`User.TenantId`). O token leva só os perfis da pessoa no tenant do login; sem vínculo ativo, a aplicação recebe `access_denied` e a sessão segue valendo nas outras (SSO). Vínculos em `/api/v1/tenants/{id}/members`; senha, segundo fator, login externo e ativação da conta só pelo tenant dono. Sem seletor de tenant.
- **Provisionamento** (`POST /api/v1/tenants/{tenantId}/users`, scope `securegate:admin`): usuários são criados por administradores, com roles atribuídos no tenant, **sem auto-registro público** (ADR-0020). Desde a ADR-0033 a conta nasce **sem senha** — a pessoa a define pelo convite (ver "Ciclo de credencial") —, e o diretório federado também pode criar contas (ADR-0055).
- **Segurança**: PKCE obrigatório, bloqueio contra força bruta (lockout do Identity), `LocalRedirect` (sem open redirect), mensagens de login genéricas (sem enumeração de e-mail), re-derivação de claims a cada emissão. Bloqueio, desativação e tenant desativado são checados por uma guarda única (`AccountStateGuard`) na renovação, na troca do code e na elevação.
- **Consent**: implícito para clients first-party confiáveis (AdminPortal) — a tela de consent entra quando houver um client de terceiros real.

### Provisionamento de banco de tenant (ADR-0028, issue #3)

A plataforma decidiu database-per-tenant na ADR-0005 e, até aqui, não tinha como criar esses bancos — o que fazia o isolamento ser **convenção, não garantia**: uma connection string com `sa` alcança o banco do tenant vizinho.

| Verbo | Rota | Scope |
|---|---|---|
| POST | `/api/v1/tenants/{id}/databases/{product}/provisioning` | `securegate:admin` |
| GET | `/api/v1/tenants/{id}/databases/status` | `securegate:admin` |

**Dois modos, os mesmos artefatos.** Sem credencial privilegiada configurada, o endpoint devolve o **script SQL** para um DBA aplicar; com ela, o próprio SecureGate executa **o mesmo texto**. O modo script existe porque muitos DBAs corporativos jamais concedem `dbcreator` a uma aplicação — e ele já entrega o privilégio mínimo por construção.

O usuário criado recebe **`db_owner` no próprio banco e nada no servidor** (DDL é necessário porque cada produto roda as próprias migrations). A senha é gerada no servidor, aparece **uma única vez** dentro do script e é persistida apenas cifrada (ADR-0025); a connection string nunca volta em resposta. Reprovisionar um par (tenant, produto) já cadastrado responde **409** — apagar o acesso vigente em silêncio seria pior que recusar.

O painel de status **não usa credencial privilegiada**: sonda cada banco com a conexão de runtime do próprio tenant e responde alcançável/inalcançável com classificação de falha, nunca com a exceção crua.

### Isolamento de tenant no banco (ADR-0041, issue #32)

Toda leitura do `SecureGateDbContext` passa por um **escopo de acesso** da requisição (`ITenantAccessScope`): **nenhum**, **tenant X** ou **plataforma**. Filtros nomeados do EF restringem as entidades de tenant (perfis, permissões, atribuições, vínculos, bancos, federação, mapeamento de grupo, elevação e a pessoa, que aparece se for dona ou membro) ao estado do escopo. **Sem escopo, nada aparece.**

Para quem mexe no código:

- Rotas sob `/api/v1/tenants/{tenantId}` (e `/{id}`) já entram no escopo do tenant da rota (`RequireTenantScope`). Rota nova com tenant usa o mesmo filtro.
- Quando o tenant é conhecido, use `EnterTenant(tenantId)`. `EnterPlatform("motivo")` só onde não existe tenant — e cada chamada precisa de uma linha em `tests/SecureGate/Secco.SecureGate.Tests/Architecture/platform-scope-allowlist.txt`, senão o build reprova.
- `IgnoreQueryFilters()` é proibido (teste de arquitetura).
- O `SaveChanges` recusa gravar entidade de outro tenant, ou de qualquer tenant sem escopo.
- Testes que montam dado pelo DI usam `Services.CreatePlatformScope()`.
- **Row-Level Security (rodada 2):** o mesmo escopo vira contexto de sessão do banco, e a política `pol_tenant_isolation` aplica os mesmos filtros no banco — inclusive para SQL cru. A credencial de runtime (`SecureGate:Database:ConnectionString`) **não pode ser dona do banco** (o SecureGate recusa subir fora de Development); o `migrate` usa `SecureGate:Database:MigrationConnectionString`. Ver dado numa ferramenta SQL exige antes `EXEC sp_set_session_context N'secco_mode', N'platform'`. Migration que altere coluna de tabela protegida chama `TenantRowLevelSecurity.Drop` no começo e `Create` no fim — na revisão do helper que vale para aquela migration (a revisão 3 cobre as 11 tabelas de hoje).

### Sessões e revogação (ADR-0032)

Todo token de pessoa leva `sver`, um hash do `SecurityStamp` da conta. Os produtos (JwtBearer do SDK) e as aplicações de cookie conferem essa versão em `GET /api/v1/authorization/users/{sub}/session-version`, com cache curto e **fail-closed**. Encerrar sessões (`POST .../users/{userId}/sessions/revoke`), desativar a conta, retirar perfil e as operações de credencial movem o stamp e revogam os tokens do OpenIddict: os tokens em uso deixam de valer em até um TTL de cache. O access token padrão vive 5 minutos.

### Clients OAuth (ADR-0037)

- **De produto**, vinculados a um tenant: `POST/GET/PUT/DELETE /api/v1/tenants/{tenantId}/clients[/{clientId}]` e `.../rotate-secret` (`securegate:admin`), também pela seção **Clients** do AdminPortal. O token de `client_credentials` leva `tenant_id`, e o SDK recusa com `400` um `X-Tenant-Id` de outro tenant. Só escopos de API de produto (`logstream`, `notificationhub`) e, em `client_credentials`, `directory:read` e `securegate:tenant-manage` (ADR-0045/0052). O tipo `authorization_code` cria client de login vinculado ao tenant (ADR-0040), recusado no tenant de plataforma.
- **De plataforma**, sem tenant: só por `SecureGate:PlatformClients`, reconciliados pelo seed de referência (nunca no startup).

### Catálogo de permissões (ADR-0039, ADR-0043)

Cada produto publica o próprio catálogo no `migrate` (`PUT /api/v1/permission-catalog/{product}`, escopo `permissions:<produto>`). `SetRolePermissions` recusa permissão **acrescentada** que não esteja em catálogo nenhum; o catálogo aceita famílias (`setor-{param}:read`, um placeholder só, no fim do recurso), casadas por comparação ordinal sem regex. Publicar nunca toca perfil: o que saiu do catálogo aparece em `unknownPermissions` e sai pela limpeza por tenant. Produto adotante entra em `SecureGate:PermissionCatalog:Products`.

### Perfil implícito do tenant (ADR-0056, issue #51)

Todo tenant, menos o de plataforma, tem o perfil **`tenant-member`**, marcado `isImplicit`. O SecureGate o acrescenta aos papéis do token de quem é dono ou membro ativo do tenant do login, também na renovação; client de máquina e token sem tenant não o recebem. As permissões se editam como as de qualquer perfil (`PUT .../roles/tenant-member/permissions`). O nome é reservado: criar, atribuir, mapear grupo ou dar a client um perfil com esse nome é recusado, e excluir responde `409`. Nasce com o tenant; o seed de referência o cria nos tenants existentes e **falha** se encontrar um perfil comum com o mesmo nome (converter daria as permissões dele a todos).

### Elevação por token exchange (ADR-0031)

Para ler log cross-tenant a partir de um produto tenant-scoped, a pessoa troca o próprio token (RFC 8693, no `/connect/token`) por um token **sem `tenant_id`**, com só o papel `installation-log-reader`, escopo só `logstream`, sem refresh, TTL padrão de 15 min (teto 60) e não re-trocável. Exige concessão explícita (`PUT/GET/DELETE /api/v1/tenants/{tenantId}/users/{userId}/elevation`, `securegate:admin`) e auditoria síncrona e fail-closed no LogStream do tenant de quem elevou, pela identidade `installation-auditor` — sem `SecureGate:Audit` configurado, a elevação fica desligada.

### Gestão do próprio tenant por máquina (ADR-0052, ADR-0054)

Escopo `securegate:tenant-manage`, só para client de produto `client_credentials` vinculado a tenant e concedido só pelo operador. Abre 15 rotas de pessoas e perfis, listadas em `tests/SecureGate/Secco.SecureGate.Tests/Architecture/tenant-manage-routes.txt`, sempre no tenant do `tenant_id` do token, nunca no de plataforma e nunca contra conta administrativa. Toda escrita grava antes, síncrona e fail-closed, em `tb_authority_audit_entries` no banco do SecureGate (ator = client); o operador lê em `GET /api/v1/tenants/{tenantId}/audit-entries`. Federação, clients, vínculos, convite, senha e segundo fator ficam com o operador. No consumidor: `AddSecureGateTenantManagementClient()`.

### Diretório do tenant para produto (ADR-0045)

`GET /api/v1/directory/people[/{userId}]`, escopo `directory:read`, só para client de produto `client_credentials` vinculado a tenant: devolve nome, e-mail e status das pessoas (donas e membros ativos) do tenant do token, sem nenhum dado de segurança.

### Autoridades por concessão — congeladas (ADR-0044, 0047, 0048, 0049, 0050)

Valem como estão, mas a ADR-0051 as congelou: nenhuma capacidade nova entra nelas.

- **Admin de tenant on-behalf-of a pessoa** (ADR-0044/0047/0048): concessão por (pessoa, tenant administrado) em `PUT .../tenants/{tenantId}/admins/{userId}` e concessão de criação em `/api/v1/tenant-creators`, ambas só do operador; escopo `securegate:tenant-admin` só de client de plataforma, emitido com concessão + segundo fator + auditoria configurada; rotas abertas uma a uma (`tenant-admin-routes.txt`).
- **Operador designado** (ADR-0049): contas de outro tenant em `SecureGate:InstallationOperators:Accounts` trocam o token por um de operador, sem tenant e sem refresh, até 15 min, exigindo 2FA e autenticação recente com `amr=mfa`. Toda escrita vai à trilha.

### Reconciliação grupo do Entra → perfil (ADR-0036, ADR-0055 entrega A, issue #28)

O operador lê os grupos do diretório do tenant (`GET .../entra/groups`, client HTTP próprio contra o Graph, sem `Microsoft.Graph`) e mapeia grupo → perfil (`POST/GET/DELETE .../entra/group-role-mappings`). No **login federado** e num **ciclo periódico** (`SecureGate:DirectorySync:IntervalHours`, lease em `tb_background_leases`, uma instância por vez), o SecureGate acrescenta os perfis que faltam com origem `Directory` e retira os de origem `Directory` que nenhum grupo justifica mais — atribuição `Manual` nunca é tocada. Retirar revoga as sessões e nunca esvazia um perfil. Leitura do Graph com erro ou incompleta não muda nada (fail-closed), e um ciclo que retiraria acima do freio de massa é abortado. Tudo vai à trilha de autoridade com ator `directory`.

## Configuração

| Seção | Uso |
|---|---|
| `SecureGate:Database` | `Provider` (`SqlServer` padrão / `Postgres`, ADR-0018), `ConnectionString` (runtime — não pode ser dona do banco fora de Development) e `MigrationConnectionString` (dona, usada pelo `migrate`) (ADR-0038/0041) |
| `SecureGate:Tokens:AccessTokenLifetimeMinutes` | Vida do access token (padrão 5, ADR-0032) |
| `SecureGate:PlatformClients` | Clients sem tenant (serviços da instalação, AdminPortal), reconciliados pelo seed de referência — criados, atualizados e removidos (ADR-0037) |
| `SecureGate:PermissionCatalog:Products` | Produtos adotantes que publicam catálogo de permissões; o seed registra `permissions:<produto>` para cada um (ADR-0039) |
| `SecureGate:EntraId` | App registration multi-tenant da plataforma (`ClientId`/`ClientSecret`). Ausente = federação desligada (ADR-0026) |
| `SecureGate:DirectorySync` | Ciclo de reconciliação e provisionamento pelo diretório: `IntervalHours` (24, faixa 1–168), `MaxRemovalRatio` (0.10), `MinRemovalsBeforeBrake` (5) (ADR-0055) |
| `SecureGate:Elevation:TokenLifetimeMinutes` | TTL do token de elevação (padrão 15, teto 60) (ADR-0031) |
| `SecureGate:InstallationOperators` | `Accounts` (ids de conta designadas operador), `TokenLifetimeMinutes` e `RecentAuthenticationMinutes` (padrão 10, teto 15) (ADR-0049) |
| `SecureGate:TenantAdmin:MaxCreatedTenantsPerPerson` | Teto de tenants criados por pessoa com concessão de criação (padrão 20) (ADR-0047) |
| `SecureGate:Audit:RetentionDays` | Retenção da trilha de autoridade guardada no SecureGate (1–3650; sem valor, não expira) (ADR-0054) |
| `SecureGate:Signing:CertificatePath` ou `CertificateBase64`, e `CertificatePassword` | Certificado PKCS#12 por arquivo ou em base64 (uma das duas formas). Obrigatório fora de Development e Testing (ADR-0062) |
| `SecureGate:Catalog:EncryptionKey` | Chave AES-256 (base64, 32 bytes) da cifragem das connection strings — obrigatória em Production (ADR-0025) |
| `SecureGate:Catalog:RetiredEncryptionKeys` | Chaves aposentadas (base64, 32 bytes) só para decifrar durante a rotação (ADR-0025) |
| `SecureGate:Provisioning:Targets:<nome>` | Alvo de provisionamento: `Provider`, `Server` e — **opcional** — `AdminConnectionString`. Sem a credencial, a automação não existe e só o modo script funciona (ADR-0028). Alvo declarado pela metade falha no startup |
| `SecureGate:Email` | **Obrigatória fora de Development** (ADR-0033): `Provider` (`Smtp` padrão / `SendGrid`), `Host`/`Port`/`UseStartTls`/`Username`/`Password` ou `ApiKey`, mais `FromAddress` e `FromName` |
| `SecureGate:PublicBaseUrl` | **Obrigatória fora de Development**: base dos links de convite e redefinição. Nunca derivada do header `Host` (ADR-0020) |
| `SecureGate:Credentials:*` | `InviteLifetimeHours` (72), `ResetLifetimeMinutes` (30), `ForgotPerAccountPerHour` (3), `ForgotPerIpPerHour` (10), `ResponseFloorMilliseconds` (300) — todos com teto no código |
| `SecureGate:Audit` | Identidade de auditoria da instalação (elevação + eventos de credencial). Aceita o nome antigo `SecureGate:ElevationAudit`, com aviso no startup |

> **Sem e-mail o serviço não sobe** fora de Development, e isso é consequência direta da ADR-0033:
> o admin não define mais senha de ninguém, então convite e recuperação são o único caminho até
> uma credencial. Em Development o `appsettings.Development.json` já aponta para o MailHog do
> compose da raiz (`http://localhost:8025` mostra o que "saiu").

### Ciclo de credencial (ADR-0033)

A conta nasce **sem senha**. Quem a define é a própria pessoa, por um link:

| Tela | Rota | O que faz |
|---|---|---|
| Definir senha | `/conta/definir-senha` | Consome o convite (72 h) e grava a primeira senha |
| Esqueci minha senha | `/conta/esqueci` | Pública. Resposta **idêntica** em todos os casos, com piso de tempo — o formulário não diz quem tem conta |
| Redefinir senha | `/conta/redefinir-senha` | Consome o link (30 min), troca a senha e **encerra as sessões** |
| Trocar minha senha | `/conta/trocar-senha` | Autenticada, exige a senha atual; derruba as outras sessões e mantém a desta janela |
| Trocar meu e-mail | `/conta/trocar-email` | Autenticada, exige a senha atual de quem tem senha local. Resposta **idêntica** para endereço livre e em uso |
| Confirmar e-mail | `/conta/confirmar-email` | Anônima (o link é aberto na caixa nova): troca `Email` e `UserName` juntos e **encerra as sessões** |
| Segundo fator | `/conta/dois-fatores` | Cadastro TOTP: QR gerado **no servidor**, confirmação por código e 10 códigos de recuperação exibidos **uma única vez** |
| Segundo passo do login | `/login/dois-fatores` | Dígito do autenticador ou código de recuperação; tentativa errada alimenta o lockout |

Pela API (`securegate:admin`): `POST .../users/{id}/invite` reenvia o convite, `POST .../users/{id}/password-reset` manda o link **e revoga as sessões na hora**, e `POST .../users/{id}/local-login` liga ou desliga a senha local — desligar **apaga a senha** e encerra as sessões, deixando a conta só com o diretório corporativo (ADR-0026).

**Uso único sem tabela de tokens:** o token do Identity embute o `SecurityStamp`, então definir ou trocar a senha mata todos os links pendentes daquela conta de uma vez. O link de troca de e-mail carrega o endereço novo **no próprio propósito**, e por isso não serve para apontar a conta a outro destino.

### Segundo fator (entrega D)

**TOTP, voluntário para qualquer conta com senha local** — e **obrigatório para quem tem o papel `installation-operator`**: sem cadastro, o `/connect/authorize` não emite código de autorização e leva a pessoa ao cadastro. Como o bloqueio acontece antes de o código sair, nenhum relying party precisa saber (o AdminPortal inclusive). O operador **não desliga o próprio** segundo fator.

`POST /api/v1/tenants/{id}/users/{userId}/two-factor/reset` (escopo `securegate:admin`) **zera o cadastro** — chave e códigos apagados — e avisa o dono por e-mail. Zerar **não isenta**: sendo conta de operador, o próximo login cai no cadastro.

> **Login federado não pede dígito.** O MFA é do diretório (ADR-0026), e exigir um segundo fator nosso em cima seria pedir duas vezes a mesma garantia — uma delas fora do controle de quem administra o diretório.

> **Não existe "lembrar deste dispositivo".** O cookie de dispositivo confiável é o que um invasor com acesso à máquina rouba para pular o segundo fator, e contornaria a revogação de sessão da ADR-0032.

### Vínculo com diretório externo (ADR-0026)

`DELETE /api/v1/tenants/{id}/users/{userId}/external-logins/{provider}` (escopo `securegate:admin`) remove o vínculo — idempotente, `204` mesmo sem vínculo. Responde **409** quando a conta tem o login local desligado: ali o vínculo é o único caminho de entrada, e o caminho certo é ligar a senha local antes, o que dispara convite.

> **Desvincular não bloqueia ninguém.** Enquanto a pessoa seguir no diretório e a federação do tenant estiver ligada, o próximo login casa por e-mail e vincula de novo. A operação existe para vínculo morto — conta recriada no diretório com outro `oid`, ou pessoa que saiu de lá. Para barrar acesso, **desative a conta** ou desligue a federação do tenant.

### Login federado direto

Em tenant cujas contas entram só pelo Entra, a tela de login do SecureGate é um clique a mais: "Entrar com Microsoft", e o Entra autentica sem perguntar nada. Com o **login federado direto**, o `/connect/authorize` sem sessão leva a pessoa direto ao Entra e ela volta logada, sem ver a tela do SecureGate.

**Como ligar.** É opt-in por tenant e só o operador liga:

- no AdminPortal, seção Federação da página do tenant, marque "Ir direto ao Entra";
- ou pela API, com `PUT /api/v1/tenants/{id}/federation` e `directSignIn: true`. Omitido, o valor atual é mantido.

O efeito só aparece com a federação habilitada e o Entra configurado nesta instalação. Vale apenas para aplicação cujo client é **vinculado ao tenant** (ADR-0040). Client sem tenant, como o AdminPortal, continua na tela local, onde o operador entra com senha e segundo fator.

**O que muda no fluxo:**

- **Ida ao Entra:** a pessoa vai ao endpoint de autorização **do diretório do tenant**, não ao `organizations`. Junto vão o `domain_hint` (o primeiro domínio permitido da federação) e o `login_hint` que a aplicação mandou, se for um e-mail válido.
- **Callback:** é o mesmo de sempre. Pin do `tid`, casamento por `oid` ou e-mail e provisionamento não mudam.
- **Reautenticação** (`prompt=login`, `max_age`): também vai ao Entra, com `prompt=login`.
- **`prompt=none` sem sessão:** responde `login_required` à aplicação, sem desafio nenhum.
- **Erro do Entra, consentimento retirado ou conta recusada:** a pessoa volta à tela `/login` com a mensagem genérica de sempre. A tela de login nunca redireciona sozinha.
- **Contra laço:** a volta do Entra traz a marca `secco_direct_attempt=1`. Se o navegador não guardou a sessão (cookie recusado, proxy sem HTTPS), a próxima passagem sem sessão para na tela de login em vez de ir ao Entra de novo. Cookie de sessão inválido e conta bloqueada também vão à tela local, nunca ao Entra.

**Logout.** O `/connect/logout` grava uma marca, que é um cookie de sessão do navegador e vale até 12 h. Com ela, o próximo authorize sem sessão leva a **`/saiu`** ("Você saiu"), em vez de devolver a pessoa ao Entra, que ainda tem sessão e a reconectaria na hora. Na página há duas saídas:

- o botão **Entrar** apaga a marca e retoma o login direto;
- o link **Entrar com e-mail e senha** leva à tela local.

Qualquer login bem-sucedido também apaga a marca. A sessão do Entra não é encerrada: sair dela derrubaria Office, Teams e o Windows da pessoa (a federação é só autenticação, ADR-0026).

**Saída de emergência.** **`/login`** do SecureGate sempre mostra a tela local, com a opção ligada ou não. O operador, ou quem tem senha local, entra por ali. Depois, ao abrir o produto, o authorize encontra a sessão e não vai ao Entra.

**O que precisa existir do lado do cliente** para o Entra autenticar sem perguntar:

- **Dispositivo:** ingressado no Entra ID, ou em ingresso híbrido, com PRT. A alternativa é o **Seamless SSO** (Entra Connect), com `https://autologon.microsoftazuread-sso.com` na zona Intranet por GPO.
- **Edge:** funciona de fábrica com o PRT.
- **Chrome:** política `CloudAPAuthEnabled` habilitada. Em versões antigas, a extensão Windows Accounts.
- **Firefox:** política `WindowsSSO`, ou a opção "Permitir login único do Windows para contas Microsoft, corporativas e de estudante".
- **Acesso Condicional:** pode exigir MFA ou dispositivo compatível. Nesse caso o Entra pergunta, e isso é esperado.
- Fora dessas condições, o Entra mostra a tela de conta dele. O modo direto continua funcionando, só não fica silencioso.

> **Antes de ligar em produção**, confirme contra um tenant Entra real que o code emitido pelo endpoint do diretório é aceito na troca, que continua no endpoint `organizations`. Os testes usam uma configuração OIDC fixa em memória e não falam com a Microsoft.

### Provisionamento de contas pelo diretório (ADR-0055, entrega B, issue #50)

O diretório do cliente (Entra ID) pode ser a fonte de **quem entra, de quem sai e de qual setor cada pessoa é**. Nada acontece sem o ato explícito do operador, que tem duas partes, ambas só do `securegate:admin`:

- **Domínios de e-mail permitidos** da federação: `PUT /api/v1/tenants/{id}/federation` aceita `allowedEmailDomains` (nomes de domínio, sem curinga, até 10). Omitir mantém a lista atual; `[]` a esvazia. Lista vazia = o provisionamento recusa todo e-mail.
- **Grupo de provisionamento**: `PUT` / `DELETE /api/v1/tenants/{id}/entra/group-role-mappings/{mappingId}/provisioning` marca e desmarca (idempotentes) um grupo **já mapeado a um perfil**. No máximo um por tenant (`409` ao marcar um segundo; também garantido por índice único filtrado nos dois engines). Desmarcar desliga criar, adotar, desativar e reativar; as contas existentes não mudam.

Marcado o grupo, o ciclo (padrão a cada 24 h) e o **primeiro login** passam a:

- **criar** a conta de quem está no grupo e não tem conta: dona do tenant, **sem senha e sem convite**, e-mail confirmado, login local desligado, vinculada por `{tid}:{oid}`, gerida pelo diretório, com os perfis dos grupos mapeados. Nome e e-mail vêm do **Graph** (nunca do token), são validados, e o e-mail precisa estar num domínio permitido; e-mail que já pertence a **qualquer** conta da instalação não é provisionado (vai à trilha);
- **adotar** a conta existente já vinculada por `oid` àquele diretório que apareceu no grupo (passa a ser *gerida pelo diretório*);
- **desativar** a conta gerida que saiu do grupo (lockout + revogação de sessões e refresh tokens, `deactivationOrigin = Directory`); **reativar** a que voltou, **somente** se foi o diretório que a desativou. Desativação manual nunca é desfeita pela sincronização. Conta só local e conta administrativa (operador, admin com concessão, operador designado) nunca são tocadas, e nenhum perfil fica sem membro ativo.

O freio de massa (`SecureGate:DirectorySync`) conta também as desativações: acima do piso e da fração das contas geridas do tenant, o ciclo **aborta o tenant inteiro** (nem cria, nem desativa, nem reativa, nem mexe em perfil). Leitura do Graph que falha ou vem incompleta não muda nada. Tudo vai à trilha de autoridade com ator `directory` (a recusa de e-mail registra o `oid`, nunca o e-mail).

> **Risco assumido, com todas as letras:** quem administra o grupo no Entra (o TI do cliente, ou um dono de grupo delegado) **passa a decidir quem tem conta neste tenant**. É a delegação que a #50 pede, condicionada ao ato do operador e desfeita ao desmarcar o grupo.

> **Consentimento:** ler nome e e-mail exige `User.ReadBasic.All` na app registration (a entrega A usa só `GroupMember.Read.All`). Sem ele o Graph responde 403: o provisionamento **recusa e registra**, e a reconciliação de perfis segue funcionando. O Graph falso dos testes valida o formato da chamada, não o comportamento do serviço — confirme as duas permissões contra um tenant Entra de teste antes de ligar em produção.

> **Conta desabilitada no Entra mas ainda no grupo** continua ativa aqui até sair do grupo (ler `accountEnabled` exigiria `User.Read.All`). Recomende tirar a pessoa do grupo no desligamento. Conta desativada pelo diretório que voltou ao grupo **não** é reativada pelo login — só pelo próximo ciclo.

### Cargo, departamento, telefone e gestor vindos do diretório (ADR-0059)

Com o grupo de provisionamento marcado, o ciclo também copia do Entra o **cargo** (`jobTitle`), o **departamento** (`department`), o **telefone comercial** (primeiro item de `businessPhones`, que é o `telephoneNumber` do AD sincronizado) e o **gestor** de cada conta gerida pelo diretório. Mudanças no Entra aparecem no ciclo seguinte. O nome continua sendo do SecureGate e editável.

A API de diretório (`GET /api/v1/directory/people`, escopo `directory:read`) devolve `jobTitle`, `department`, `businessPhone`, `managerId` e `attributesSource`.

- `attributesSource` vale `"directory"` quando os campos vêm do Entra. **O produto não deve oferecer edição desses campos**: a próxima rodada sobrescreveria a mudança. Quando vale nulo (conta local, instalação sem Entra), os campos ficam vazios e o produto mantém o próprio cadastro.
- Os atributos só aparecem no diretório do **tenant dono** da conta. A pessoa que entra em outro tenant por vínculo aparece lá com os campos nulos.
- `managerId` é o id SecureGate do gestor. Ele fica nulo, com aviso no log, quando:
  - o gestor não tem conta no tenant (por exemplo, está fora do grupo de provisionamento);
  - a conta do gestor está desativada;
  - o Entra aponta a pessoa como gestora de si mesma;
  - os gestores formam um ciclo.

  A sincronização não para por causa disso. Fica nulo também quando o gestor não é visível no diretório do tenant consultado.
- Texto com caractere de controle, ou acima do limite (cargo e departamento 128, telefone 64), é descartado: o campo fica nulo.
- Se uma rodada fosse apagar valores de muitas contas ao mesmo tempo, acima do mesmo freio de `SecureGate:DirectorySync`, a etapa é abortada naquele tenant e nada é gravado.

> **Consentimento novo: `User.Read.All` (permissão de aplicação, com consentimento de admin no diretório do cliente).** O `User.ReadBasic.All` não cobre cargo, departamento nem gestor. Antes de pedir, saiba e diga ao cliente: **essa permissão permite ler o perfil inteiro de todas as pessoas do diretório**, bem mais do que o SecureGate usa. O SecureGate pede só a lista fixa de campos acima, mas é a permissão concedida que define o alcance. Ela inclui o `User.ReadBasic.All`, e manter as duas não faz mal.

> **O que muda para quem já usa o provisionamento:** nada quebra. Sem o `User.Read.All`, criar, adotar, desativar e reativar contas e reconciliar perfis seguem iguais. Os quatro campos ficam vazios, e cada ciclo registra no log o aviso `3512` ("sem consentimento User.Read.All"). Para ligar, o admin do cliente concede a permissão, e o próximo ciclo preenche os campos.

> **Antes de ligar em produção, confirme contra um tenant Entra de teste:** que a leitura de cargo, departamento e gestor funciona com o `User.Read.All` concedido, e o que o Graph devolve com só o `User.ReadBasic.All` (403 ou campos nulos; o freio cobre o segundo caso). O Graph falso dos testes valida o formato da chamada, não o comportamento do serviço.

> **Custo:** o gestor é lido com uma chamada ao Graph por pessoa do grupo, a cada ciclo (24 h por padrão).

## Rodando em desenvolvimento

Infraestrutura (SQL Server) pelo `docker-compose.yml` da **raiz** do monorepo:

```bash
docker compose up -d                                       # só a infra
dotnet run --project src/SecureGate/Secco.SecureGate.Api   # https://localhost:4001
```

Ou em container: `docker compose --profile securegate up -d --build` (`http://localhost:4101`).

> **Armadilha:** na configuração padrão de DEV o SecureGate **não aceita os próprios tokens** —
> ele emite RS256 (issuer = a própria URL) e valida HS256 com issuer `secco-dev`
> (`Secco:Authentication:DevelopmentSigningKey`). Para exercitar a API de gestão com um token
> emitido por ele mesmo, suba em modo *self-issued*: é a configuração
> **"SecureGate API (self-issued, RS256)"** do [`.vscode/launch.json`](../../.vscode/launch.json),
> que aponta a `Authority` para `https://localhost:4001` e anula a chave de dev (as duas são
> mutuamente exclusivas — com ambas preenchidas o startup falha).

## Testes

`tests/SecureGate/Secco.SecureGate.Tests` — Testcontainers (ADR-0012): schema ADR-0017 provado por INFORMATION_SCHEMA, fluxo client credentials/JWKS, gestão e catálogo com autorização por scope, cache TTL/stale do client, gestão de roles/usuários, os E2E cross-produto (o LogStream valida token do SecureGate **e resolve tenant pelo catálogo remoto sem nenhum tenant em configuração**, inclusive migrations via `ListAsync`) e o **E2E de login**: authorization code + PKCE ponta a ponta pelo fluxo real do navegador (desafio → login antiforgery → code → troca com `code_verifier` → userinfo → refresh).

Além disso: testes de arquitetura (escopo de plataforma, `IgnoreQueryFilters` proibido, listas versionadas de rotas de `tenant-admin` e `tenant-manage`), RLS nos dois engines, e as baterias negativas das ADRs de autoridade, provadas por mutação.

## Operador da instalação (ADR-0023/0024/0030/0051)

O [`Secco.AdminPortal`](../AdminPortal/README.md) — *o* console de operação da instalação (ADR-0051) — consome o SecureGate on-behalf-of um **operador de instalação** (usuário com o role `installation-operator` num tenant de plataforma; renomeado de `platform-operator` na ADR-0030). Duas mecânicas sustentam isso: o `/connect/authorize` **filtra o scope `securegate:admin`** — só operadores o recebem (login comum não escala, ADR-0023); e o token do operador é **tenant-less** (escolhe o tenant por requisição via `X-Tenant-Id`) e recebe um **read-set cross-tenant** somente leitura, resolvido no SecureGate para o papel `installation-operator` (ADR-0024).
