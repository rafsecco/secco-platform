# Changelog

Mudanças relevantes dos pacotes publicáveis da Secco Platform.

A ADR-0011 exige **entrada de changelog por pacote** em toda breaking change. Como o repositório é um monorepo, as entradas ficam neste arquivo único, com **uma seção por pacote** — a exigência é que a mudança do pacote esteja registrada, não que exista um arquivo por pacote.

Formato baseado em [Keep a Changelog](https://keepachangelog.com/pt-BR/1.1.0/). Versionamento SemVer estrito por pacote (ADR-0011): a versão sai da tag git via MinVer, nunca de bump manual em csproj.

> **Histórico anterior a 2026-08-30.** Este arquivo nasceu depois das primeiras releases. As versões já publicadas estão listadas com data, que é verificável pela tag git, mas **sem descrição retroativa** — reconstruí-las a posteriori produziria texto plausível e não confiável. O contexto real de cada fase está em [`docs/roadmap.md`](docs/roadmap.md). Entradas descritivas valem a partir daqui.

---

## Não publicado

### Imagens 0.5.1 — LogStream (serviço): lote entra inteiro na fila ou não entra

Mesmos contratos da 0.5.0, sem migration nem configuração nova: basta trocar a tag das quatro imagens. Quem vem da 0.4.1 ou anterior segue antes as ações da 0.5.0, abaixo.

| Plataforma (imagens) | `Secco.SecureGate.Client` | `Secco.LogStream.Client` | `Secco.NotificationHub.Client` |
|---|---|---|---|
| 0.5.1 | 0.27.1 | 0.5.1 | 0.6.0 |

- **Corrigido:** `POST /api/v1/log-entries/batch` e `POST /api/v1/log-processes/{id}/details/batch` enfileiravam item a item. Se a fila enchesse no meio, a resposta era `503`, mas os itens que já tinham entrado eram gravados, e quem repetisse o lote os duplicava. Agora, com `503`, nenhum item entrou.
- **Alterado:** lote maior que `LogStream:Ingestion:QueueCapacity` responde `400`, porque nunca caberia. Com os valores padrão (lote de 500, fila de 10.000), nada muda.
- **Continua valendo:** o `202` confirma a entrada na fila, não a gravação. Quem perde a resposta por falha de rede e repete o lote ainda duplica (ADR-0034).

### Imagens 0.5.0 — NotificationHub (serviço): webhook de Teams e Slack cifrado no banco — ação necessária para quem implanta

Mesmos contratos da 0.4.1, sem migration, mas com **uma variável nova obrigatória** no NotificationHub. Os outros três serviços não mudaram.

| Plataforma (imagens) | `Secco.SecureGate.Client` | `Secco.LogStream.Client` | `Secco.NotificationHub.Client` |
|---|---|---|---|
| 0.5.0 | 0.27.1 | 0.5.1 | 0.6.0 |

- **Corrigido (segurança):** o endereço do webhook de Teams e Slack era gravado **em claro** no banco do tenant (`tb_channel_configurations.ds_destination`), embora a ADR-0029 exigisse cifragem e a documentação a afirmasse. O serviço de cifragem nunca foi registrado no NotificationHub, e o contexto aceitava a falta dele sem erro. Afeta todas as imagens até a 0.4.1.
  - **Impacto:** quem lê o banco do tenant, ou um backup dele, consegue publicar mensagens no canal. A API nunca devolveu esse endereço.
- **Ação, antes de atualizar:** defina `NotificationHub__Channels__EncryptionKey` (`openssl rand -base64 32`) no serviço **e** no `migrate`. No compose do guia é a variável `NOTIFICATIONHUB_CHANNELS_KEY`. Fora de Development e Testing, o NotificationHub **não sobe sem ela**, mesmo sem canal cadastrado. A chave entra no backup com o mesmo peso do banco.
- **Ação, depois de atualizar:** rode o `migrate`, que cifra os endereços já gravados. Em seguida, **troque os webhooks** no Teams e no Slack e cadastre os novos, porque os backups antigos continuam com os endereços em claro.
- **Rollback:** as versões até a 0.4.1 não leem o endereço cifrado. Ao voltar, Teams e Slack param de receber até os canais serem cadastrados de novo. E-mail e inbox não são afetados.
- **Adicionado:** troca de chave por `NotificationHub:Channels:RetiredEncryptionKeys`.
- **Alterado:** o limite de 2.048 do endereço conta bytes em UTF-8, e não caracteres. Só muda para URL com caractere fora do ASCII.

### Imagens 0.4.1 — correção no AdminPortal

Mesmos contratos da 0.4.0, sem migration nem mudança de configuração: basta trocar a tag das quatro imagens. Só o AdminPortal mudou (seção abaixo).

| Plataforma (imagens) | `Secco.SecureGate.Client` | `Secco.LogStream.Client` | `Secco.NotificationHub.Client` |
|---|---|---|---|
| 0.4.1 | 0.27.1 | 0.5.1 | 0.6.0 |

### AdminPortal — seleção do "Acesso" do novo usuário

Sai nas imagens 0.4.1.

- **Corrigido:** na página do tenant, o campo **Acesso** de "Novo usuário" não mostrava a opção escolhida. O `<select>` estava ligado a um `bool`, que o Blazor formata como `bool`, nunca como o texto das opções. Agora ele usa uma string. O usuário era criado com a opção certa: o defeito era só de exibição.

### Imagens 0.4.0 — AdminPortal com clients de produto; runtime e dependências do .NET 10.0.16 (CVE-2026-128145 e CVE-2026-136581)

Imagens do contrato do `Secco.SecureGate.Client` 0.27.0, `Secco.LogStream.Client` 0.5.0 e `Secco.NotificationHub.Client` 0.6.0, os mesmos da 0.3.0. Não há migration nem mudança de configuração: basta trocar a tag das quatro imagens.

- **Segurança:** as quatro imagens saem sobre a `aspnet:10.0` com o runtime 10.0.16 e com as dependências corrigidas (seção abaixo). As imagens 0.1.0 a 0.3.0 rodam sobre runtime vulnerável a CVE-2026-136581: atualize.
- **AdminPortal:** seção **Clients** na página do tenant (seção abaixo).

| Plataforma (imagens) | `Secco.SecureGate.Client` | `Secco.LogStream.Client` | `Secco.NotificationHub.Client` |
|---|---|---|---|
| 0.4.0 | 0.27.1 (mesmo contrato da 0.27.0, com a dependência corrigida) | 0.5.1 (mesmo contrato da 0.5.0) | 0.6.0 |

### AdminPortal — clients de produto pela tela (ADR-0037)

Sai nas imagens 0.4.0. O contrato do SecureGate não mudou: a tela usa a API que já existia.

- **Adicionado:** seção **Clients** na página do tenant. Lista, cria, altera o acesso (PUT de conjunto completo, sem trocar o secret), rotaciona o secret e exclui, com confirmação nas duas últimas. Só oferece o que a API aceita: escopos e perfis por tipo, URIs só em client interativo e nada de criação no tenant de plataforma.
- **O secret aparece uma única vez**, depois de criar ou rotacionar, numa caixa com botão de copiar. Fechar a caixa ou sair da página o descarta, e ele não vai para URL, log, armazenamento do navegador nem mensagem.
- **Alterado:** a recusa `403` do SecureGate passa a mostrar o motivo (`detail` do ProblemDetails). Sem corpo, segue "Você não tem permissão para esta operação."
- **Para quem implanta um produto-portal:** os clients de gestão (`securegate:tenant-manage` + `directory:read`) e de integração (`logstream` + `notificationhub`) se criam pela tela. O client de bootstrap com `securegate:admin` volta só para o primeiro operador.

### Todos os serviços — dependências do .NET 10.0.16 (CVE-2026-128145 e CVE-2026-136581)

Os alertas de 2026-12-10 derrubaram o restore (NU1902/NU1903), porque o build trata vulnerabilidade como erro. Os dois são de negação de serviço: GHSA-jhxf-6qff-p2jg em `Microsoft.Bcl.Cryptography` e GHSA-47j5-f64q-w7xc em `Microsoft.AspNetCore.Identity.EntityFrameworkCore`/`Microsoft.Extensions.Identity.Core`.

- A família 10.0.12 (EF Core, ASP.NET Core, `Microsoft.Extensions.*`) subiu para a 10.0.16.
- Subiram junto os pins de `System.Security.Cryptography.Xml`/`Pkcs` (10.0.16), exigidos pelo DataProtection 10.0.16, e o `Microsoft.OpenApi` (2.13.0), exigido pelo `Microsoft.AspNetCore.OpenApi` 10.0.16.
- O `Microsoft.Bcl.Cryptography` entrou no pin (10.0.16).
- Os `openapi.json` não mudaram.
- **O alerta do Identity também cobre o runtime do ASP.NET Core**: as imagens 0.4.0 saem sobre a `aspnet:10.0` corrigida.
- **Pacotes NuGet:** `Secco.SDK.AspNetCore` 0.11.1, `Secco.SDK.RelyingParty` 0.2.1 e `Secco.SecureGate.Client` 0.27.0 traziam o `Microsoft.Bcl.Cryptography` 10.0.2 vulnerável. Saíram corrigidos na 0.11.2, na 0.2.2 e na 0.27.1 (seções abaixo, em "Publicado"). Pelo mesmo caminho, `Secco.SDK.Logging` 0.2.0 e `Secco.SDK.Testing` 0.2.0 também traziam essa dependência e saíram corrigidos na 0.2.1.

### Imagens 0.3.0 — SecureGate (serviço) com perfis efetivos e volta do segundo fator ao login; AdminPortal

Imagens do contrato do `Secco.SecureGate.Client` 0.27.0. Não há migration nem mudança de configuração: basta trocar a tag das quatro imagens.

- **SecureGate:** o detalhe do usuário traz os perfis efetivos (`effectiveRoles`, e `effectivePermissions` com o perfil implícito do tenant), e o cadastro do segundo fator volta à autorização que desviou para ele. Os detalhes estão nas duas seções abaixo.
- **AdminPortal:** na lista de permissões, o checkbox fica na mesma linha do texto que ele marca.
- **Para um sistema consumidor:** quem usa o `Secco.SecureGate.Client` 0.27.0 (a Intranet, no "Acessar como") precisa destas imagens. Com as 0.2.0, `effectiveRoles` volta nulo, e as permissões efetivas ficam sem as do perfil implícito.

### SecureGate (serviço) — cadastro do segundo fator volta ao login

- **Corrigido:** o operador sem segundo fator é desviado pelo `/connect/authorize` para `/conta/dois-fatores?returnUrl=…`, mas a página ignorava o `returnUrl`. Depois do cadastro, o login terminava em `/conta` e a autorização se perdia. A página agora carrega o destino no formulário e, depois de mostrar os códigos de recuperação, oferece "continuar" de volta à autorização. Só URL local é aceita (`Url.IsLocalUrl`); destino externo é ignorado.

### SecureGate (serviço) e `Secco.SecureGate.Client` — perfis efetivos no detalhe do usuário (ADR-0060)

O serviço corrige um cálculo e o contrato só ganha um campo. O client saiu na 0.27.0 (seção do pacote, abaixo).

- **Corrigido:** `effectivePermissions` do detalhe do usuário (`GET /api/v1/tenants/{id}/users/{userId}`) ignorava o perfil implícito do tenant (ADR-0056) e mostrava menos permissões do que a pessoa tinha. Agora sai dos mesmos perfis que o token leva. Quem lê o campo (AdminPortal, `secco-intranet`) passa a ver as permissões do `tenant-member`.
- **Adicionado:** `effectiveRoles`, os perfis que o token de pessoa leva no tenant da rota: os atribuídos mais o implícito, para conta dona e membro ativo. É o dado da pré-visualização por perfis da ADR-0060. `roles` continua sendo só o que se atribui e remove.
- **Sem migration e sem mudança de configuração.**

### Imagens 0.2.0 — NotificationHub (serviço) e SecureGate (serviço): NotificationHub lê tenants e permissões do SecureGate — ação necessária para quem configurava o NotificationHub à mão

O NotificationHub passa a resolver o catálogo de tenants e as permissões pelo SecureGate, como o LogStream (ADR-0005/0021). Antes ele só lia da própria configuração, e por isso um sistema consumidor (a Intranet) não conseguia notificar: o perfil do client dele no SecureGate não valia ali.

- **Com a seção `Secco:SecureGate`** (o normal fora de DEV):
  - os bancos de tenant vêm do catálogo do SecureGate (escopo `catalog:notificationhub`);
  - as permissões vêm do perfil do chamador no tenant (`authorization:read`);
  - a versão de sessão das pessoas é conferida (ADR-0032).
  - `Secco:SecureGate:Product=notificationhub` passa a ser obrigatório.
- **Sem a seção** (DEV e testes), nada muda: `Secco:Tenancy:Tenants` e `Secco:Authorization:Roles`.
- **SecureGate:** o seed de referência registra o escopo `catalog:notificationhub`. Rode o `migrate` do SecureGate antes do NotificationHub novo.
- **Ação:** o client de plataforma do NotificationHub ganha `catalog:notificationhub` e `authorization:read`, como no `deploy/docker-compose.yml`. Tenants e perfis antes configurados no NotificationHub passam a ser os do SecureGate: banco de tenant pelo catálogo ou pelo provisionamento (ADR-0028), permissões no perfil do tenant.
- **Para um sistema consumidor** (ex.: a Intranet): chame LogStream e NotificationHub com um client **de produto** do tenant (ADR-0037). Ver "Produto adotante no mesmo host" no guia de implantação. O smoke prova o caminho: com a permissão, `201` na trilha e `202` na notificação; sem ela, `403`.

### Imagens Docker da plataforma 0.1.0 — distribuição pelo GHCR (ADR-0062) — ação necessária para quem implanta

Os quatro serviços passam a ser distribuídos como imagem pública no GHCR, versionados juntos por tag da plataforma (`vX.Y.Z` → `X.Y.Z` e `X.Y`, nunca `latest`). O guia está em [`docs/guia-de-implantacao.md`](docs/guia-de-implantacao.md) e o exemplo em [`deploy/`](deploy).

| Plataforma (imagens) | `Secco.SecureGate.Client` | `Secco.LogStream.Client` | `Secco.NotificationHub.Client` |
|---|---|---|---|
| 0.1.0 | 0.26.0 | 0.5.0 | 0.6.0 |
| 0.2.0 | 0.26.0 | 0.5.0 | 0.6.0 |
| 0.3.0 | 0.27.0 | 0.5.0 | 0.6.0 |

- **Imagens:** `ghcr.io/rafsecco/secco-securegate`, `secco-logstream`, `secco-notificationhub` e `secco-adminportal`.
  - Base `aspnet:10.0` (glibc) para amd64 e arm64.
  - Rodam como uid 1654, servem HTTP na 8080 e têm `HEALTHCHECK` pelo verbo `healthcheck`.
  - Saem com SBOM e provenance.
  - Não trazem `appsettings.Development.json`.
- **Publicação:** só depois da varredura (Trivy, reprova em CRITICAL com correção) e do smoke do compose do guia, e só se o contrato de cada serviço for igual ao do último client publicado.
- **SecureGate:** o certificado de assinatura passa a ser obrigatório em todo ambiente que não seja Development nem Testing, Staging incluído. Ele entra por arquivo (`SecureGate:Signing:CertificatePath`) ou base64 (`SecureGate:Signing:CertificateBase64`), nunca as duas formas. **Quem roda Staging sem certificado deixa de subir.**
- **NotificationHub:** o `migrate` instala o schema do Hangfire, com a credencial dona opcional `NotificationHub:BackgroundJobs:MigrationConnectionString`. Fora de Development o servidor não prepara mais o schema e recusa subir sem ele (`NotificationHub:BackgroundJobs:VerifySchemaOnStartup`, padrão `true`).
- **AdminPortal:** as chaves do DataProtection vão para `AdminPortal:DataProtection:KeysPath`, que a imagem aponta para o volume `/var/lib/secco-adminportal/keys` (uid 1654, modo 700). A sessão do console continua em memória: recriar o container leva o operador ao re-login.
- **Os quatro serviços** aceitam proxy reverso (`Secco:ReverseProxy`, abaixo) e o verbo `healthcheck`.
- **Desenvolvimento:** o `docker-compose.yml` da raiz passa o build arg `SECCO_INCLUDE_DEV_SETTINGS=true`, sem o qual a imagem sai sem as configurações de DEV. O template `secco-service` gera o mesmo molde.

### SecureGate (serviço), AdminPortal e `Secco.SecureGate.Client` — login federado direto — opt-in por tenant

O serviço muda e o contrato só ganha um campo. O client está na seção abaixo (0.26.0).

- **Opção:** `directSignIn` na federação do tenant (`PUT /api/v1/tenants/{id}/federation`, só `securegate:admin`). Omitido, mantém o valor atual. Desligado por padrão.
- **Ligada:** o `/connect/authorize` sem sessão, para client vinculado ao tenant, vai direto ao Entra pelo endpoint do diretório, com `domain_hint` e `login_hint` validado. Sem a opção, nada muda.
- **Contra laço:** marca `secco_direct_attempt=1` na volta; cookie inválido e conta recusada vão sempre à tela local; erro do Entra volta a `/login?federatedError=1`, agora preservando o `returnUrl` local.
- **Logout:** grava uma marca de até 12 h, e o próximo authorize sem sessão leva à página nova `/saiu` ("Você saiu").
- **Outros fluxos:** `prompt=none` sem sessão no modo direto responde `login_required`; a reautenticação vai ao Entra com `prompt=login`.
- **Banco:** migration `AddFederationDirectSignIn` nos dois engines (`fl_direct_sign_in` em `tb_tenant_federations`, com o RLS refeito na revisão vigente). Entra pelo `migrate`.
- **AdminPortal:** caixa "Ir direto ao Entra" na seção Federação.
- **`Secco.SecureGate.Client` (0.26.0, só acréscimo):** `TenantFederationDto.DirectSignIn` e `UpsertTenantFederationRequest.DirectSignIn`.
- **Lado do cliente:** os requisitos (PRT ou Seamless SSO, Edge, Chrome com `CloudAPAuthEnabled`, Firefox com `WindowsSSO`) estão no README do SecureGate.

### SecureGate (serviço) e `Secco.SecureGate.Client` — cargo, departamento, telefone e gestor vindos do diretório (ADR-0059) — ação necessária para ligar

O serviço muda e o contrato só ganha campos. O client está na seção abaixo (0.25.0).

- **Sincronização:** em tenant com grupo de provisionamento (ADR-0055), o ciclo copia do Entra o cargo, o departamento, o telefone comercial (primeiro item de `businessPhones`) e o gestor das contas geridas pelo diretório, e reflete as mudanças no ciclo seguinte. O nome não é tocado.
- **Gestor:** referência à conta do gestor no mesmo tenant. Fica nulo, com aviso no log e sem parar a sincronização, quando o gestor não tem conta no tenant, está desativado, é a própria pessoa ou fecha um ciclo.
- **Validação:** texto com caractere de controle, ou acima de 128 caracteres (cargo e departamento) ou 64 (telefone), é descartado (nulo).
- **Freio:** uma rodada que apagaria valores de muitas contas ao mesmo tempo é abortada no tenant, com os limites de `SecureGate:DirectorySync`.
- **Contrato (`directory:read`):** `DirectoryPersonDto` ganha `jobTitle`, `department`, `businessPhone`, `managerId` e `attributesSource` (`"directory"` ou nulo). Os atributos só aparecem para a conta dona do tenant consultado. O `managerId` só aparece quando o gestor também está no diretório do tenant.
- **Banco:** migration `AddDirectoryAttributes` nos dois engines (cinco colunas em `tb_users`, com o RLS refeito na revisão vigente). Ela entra pelo `migrate`.
- **Log:** EventIds 3512 a 3517, só com ids e contagens.
- **Para ligar:** conceda a permissão de aplicação `User.Read.All` na app registration, com consentimento de admin no diretório do cliente. Leia antes o alcance dela no README do SecureGate. Sem a permissão nada quebra: os campos ficam vazios e o log avisa a cada ciclo.
- **Adotante:** o produto que lê o diretório não deve editar os campos quando `attributesSource == "directory"`.

### LogStream (serviço), SecureGate (serviço) e AdminPortal — exportação da trilha (ADR-0058) — ação necessária para usar

Não são pacotes: mudam os serviços.

- **LogStream:** `GET /api/v1/audit-entries/export?format=xlsx|pdf` com os filtros da busca e `timeZone` IANA opcional.
  - **Permissão:** nova, `audit-entries:export`, publicada no catálogo pelo `migrate`.
  - **Limite por pessoa:** `LogStream:Exports:PermitsPerMinute`, padrão 10, por instância.
  - **Linhas:** `LogStream:Documents`, padrão 100 mil no Excel e 10 mil no PDF.
  - **Trilha:** a exportação vira um `AuditEntry` (`audit-entries.export`, com formato, linhas e filtros, nunca o conteúdo) **antes** do envio. Se o registro falhar, o arquivo não sai.
- **SecureGate (emenda à ADR-0024):** o conjunto fixo de leitura do `installation-operator` ganha `audit-entries:export`. O leitor elevado da ADR-0031 não ganha.
- **AdminPortal:**
  - seção "Exportar trilha de auditoria" na página de logs do tenant, por `POST` com antiforgery, baixando on-behalf-of o operador;
  - o client de exportação não tem retry nem timeout por tentativa, porque o retry repetiria uma operação que grava trilha;
  - fuso em `Secco:AdminPortal:TimeZone`, padrão `America/Sao_Paulo`.
- **Para usar:** rode o `migrate` do LogStream, para publicar a permissão no catálogo, e conceda `audit-entries:export` aos perfis que podem extrair a trilha.

### SecureGate (serviço) e AdminPortal — cabeçalhos de segurança adotados (ADR-0057)

Não são pacotes: mudam os serviços.

- **SecureGate:**
  - toda resposta sai com a política do SDK e `frame-ancestors 'none'`: as telas de login, segundo fator e conta nunca são emolduradas;
  - os atributos `style=` das telas viraram classe, e o `<style>` do layout leva o nonce;
  - a UI do Scalar, só em Development, fica fora da política.
- **SecureGate, `response_mode=form_post`:** a página do OpenIddict se enviava por um `<script>` inline sem nonce, que a CSP bloquearia. `form_post` é o padrão do handler OIDC da Microsoft, então o login do AdminPortal e da Intranet travaria ali. O SecureGate passou a gerar essa página com o nonce da requisição e com todos os valores codificados em HTML (o `state` vem do client).
- **AdminPortal:**
  - `frame-ancestors 'none'`, e `form-action 'self'` mais a origem do SecureGate, para o logout terminar no `end_session`;
  - o diálogo de reconexão do Blazor passou a ser marcação da própria aplicação, porque o padrão injeta `<style>` sem nonce.

### SecureGate (serviço) e AdminPortal — textos de sessão alinhados à ADR-0032

Nenhum comportamento muda. Os `summary` de `DeactivateUser` e `RemoveUserRole` no `openapi.json`, e as mensagens correspondentes na página da pessoa no AdminPortal, diziam que a sessão terminava "na próxima renovação de token". Desde a ADR-0032 as duas operações revogam as sessões na hora. O `Secco.SecureGate.Client` muda só no comentário gerado e sai na próxima versão.

### SecureGate (serviço) — perfil implícito do tenant (issue #51, ADR-0056) — ação necessária no `migrate`

Não é pacote: muda o serviço SecureGate. O contrato novo é só acréscimo, e o client está na seção abaixo (0.24.0).

- **`tenant-member`:** todo tenant, menos o de plataforma, passa a ter esse perfil, marcado como implícito. Toda pessoa ativa do tenant o tem sem atribuição. O SecureGate o acrescenta aos papéis do token da conta dona e do membro ativo do tenant do login, também na renovação. Client de máquina e tokens sem tenant (operador, elevação, operador designado) não o recebem.
- **Edição:** o admin edita as permissões dele pelo mesmo `PUT .../roles/{role}/permissions`, com a validação de catálogo e a trilha de sempre. Os papéis de instalação continuam recusados nessa rota.
- **Reserva:** o nome é reservado. Criar perfil, mapear grupo do Entra ou dar a client de máquina um perfil com esse nome é recusado. Atribuir é recusado e excluir responde `409`.
- **Criação:** o perfil nasce com o tenant, na mesma transação, e o seed de referência cria nos tenants que já existem. **Colisão:** se um tenant já tiver um perfil comum chamado `tenant-member`, o `migrate` falha e lista os tenants, sem converter nada; converter daria as permissões dele a todos. Nesse caso, crie outro perfil com as mesmas permissões e atribuições, exclua o antigo e rode o `migrate` de novo.
- **Produtos:** nada muda. O perfil resolve permissões pelo nome, como qualquer outro.
- **Contrato:** `isImplicit` na lista e no detalhe de perfil. A lista de membros do perfil implícito volta vazia.
- **AdminPortal:** mostra o perfil como "todos os membros ativos", com permissões editáveis, sem membros, sem excluir e fora dos seletores de perfil atribuível.
- **Para a Intranet:** as bibliotecas "de todos" passam a dar `biblioteca-{id}:read` ao `tenant-member`, em vez de atribuir um perfil comum a cada pessoa. A tela acha o perfil pela marca `isImplicit`.

### SecureGate (serviço) — provisionamento de contas pelo diretório (issue #50, ADR-0055 entrega B) — ação necessária para ligar

Não é pacote: muda o serviço SecureGate. O contrato novo é só acréscimo, e o client está na seção abaixo (0.23.0).

- **O diretório decide quem tem conta, mas só depois de dois atos do operador.** O primeiro é a lista de **domínios de e-mail permitidos** da federação (`allowedEmailDomains` no `PUT .../federation`, até 10, sem curinga). Omitir a lista mantém a atual, e `[]` a esvazia. O segundo é marcar um grupo já mapeado como **grupo de provisionamento** (`PUT`/`DELETE .../entra/group-role-mappings/{mappingId}/provisioning`). Só um grupo por tenant: marcar um segundo responde `409`, garantido também por índice único nos dois engines.
- **Criação:** no ciclo e no primeiro login, quem está no grupo e não tem conta ganha uma conta **dona** do tenant, sem senha e sem convite, com login local desligado. A conta já nasce vinculada por `{tid}:{oid}` e recebe os perfis dos grupos mapeados. Nome e e-mail vêm do Graph, nunca do token, e são validados. O e-mail precisa estar num domínio permitido. E-mail que já pertence a qualquer conta da instalação não é provisionado: vai à trilha com o `oid`, nunca com o e-mail.
- **Adoção:** a conta que já existia, vinculada por `oid` ao diretório, e que aparece no grupo passa a ser **gerida pelo diretório**. Conta administrativa (operador, admin com concessão, operador designado) nunca é adotada.
- **Desativação e reativação:** a conta gerida que sai do grupo é desativada (lockout com revogação de sessões e refresh tokens) e grava a origem `Directory`. Volta só se foi o diretório que a desativou e só pelo ciclo; o login não reativa. Desativar à mão grava a origem `Manual`, que a sincronização nunca desfaz. Conta só local e conta administrativa nunca são desativadas, e nenhum perfil fica sem membro ativo.
- **Freio de massa:** passa a contar também as desativações sobre as contas geridas, com as mesmas options da entrega A. Qualquer freio que dispare aborta o tenant inteiro, e nada é criado, desativado, reativado ou mexido em perfil.
- **Primeiro login:** a recusa definitiva (fora de qualquer grupo, ou e-mail recusado) fica 5 minutos em cache por `{tid}:{oid}`. Falha transitória do Graph não entra no cache. Para quem está fora, a recusa continua genérica.
- **Contrato:** leitura de usuário, lista de usuários e membros de perfil ganham `directoryManaged` e `deactivationOrigin` (`None`/`Manual`/`Directory`), e a federação ganha `allowedEmailDomains`. As rotas novas são só do operador. Nenhuma rota entra nas listas de admin de tenant nem de `securegate:tenant-manage`.
- **AdminPortal:** campo de domínios na federação, seção "Grupos do diretório" na página do tenant (marcar e desmarcar, com confirmação) e indicação de conta gerida e da origem da desativação.
- **Migration** `AddDirectoryProvisioning` nos dois engines, em tabelas protegidas por RLS: a política sai antes e volta depois, na revisão 3 do helper.
- **Consentimento — ação necessária:** ler nome e e-mail exige `User.ReadBasic.All` na app registration, além do `GroupMember.Read.All` da entrega A. Sem ele, o provisionamento recusa e registra, e a reconciliação de perfis segue. Ainda precisa ser confirmado contra um tenant Entra real.
- **Riscos assumidos (ADR-0055):** quem administra o grupo no Entra passa a decidir quem tem conta no tenant. Uma conta desabilitada no Entra, mas ainda no grupo, continua ativa até sair dele, por isso o desligamento deve tirar a pessoa do grupo.

### SecureGate (serviço) — reconciliação grupo do Entra → perfil (issue #28, ADR-0055 entrega A)

Não é pacote: muda o serviço SecureGate. Nenhum contrato HTTP nem client muda.

- **O mapeamento grupo → perfil passa a valer.** No login federado, o SecureGate pergunta ao Graph a quais grupos mapeados a pessoa pertence (pertinência transitiva). Depois acrescenta os perfis que faltam, com origem `Directory`, e retira os de origem `Directory` que nenhum grupo justifica mais. Atribuição `Manual` nunca é tocada. O mesmo vale num **ciclo periódico** (`SecureGate:DirectorySync:IntervalHours`, padrão 24, faixa 1 a 168) para todas as contas do tenant vinculadas ao diretório.
- **Retirar perfil revoga as sessões** da pessoa (ADR-0032) e nunca deixa um perfil sem membro ativo. Remover um mapeamento agora retira o perfil de quem o tinha por ele, no próximo ciclo.
- **Fail-closed:** leitura do Graph com erro ou incompleta não muda nada naquele tenant. No login, a pessoa entra com os perfis que já tinha; o Graph tem 15 s para responder.
- **Freio de massa:** um ciclo que retiraria mais que `SecureGate:DirectorySync:MaxRemovalRatio` (padrão 0.10) das atribuições `Directory` do tenant, e mais que `MinRemovalsBeforeBrake` (padrão 5), é abortado e vai à trilha.
- **Trilha:** cada mudança, retirada barrada, ciclo abortado e falha de leitura do ciclo vai à trilha de autoridade do SecureGate (ADR-0054), com ator `directory`. A falha de leitura no login fica só no log, para uma queda do Graph não escrever uma linha por login.
- **Uma instância por vez:** o ciclo usa um lease no banco de plataforma (`tb_background_leases`), em SQL Server e em Postgres. Só roda com `SecureGate:EntraId` configurado.
- **Consentimento:** usa o `GroupMember.Read.All` já pedido pela ADR-0036. Ainda precisa ser confirmado contra um tenant Entra real.

### SecureGate (serviço) — catálogo de permissões de produto adotante (issue #49, ADR-0039)

Não é pacote: muda o serviço SecureGate. Nenhum contrato HTTP nem client muda.

- **`SecureGate:PermissionCatalog:Products`** declara os produtos adotantes que publicam catálogo de permissões. O seed de referência registra `permissions:<produto>` para cada um, ao lado de `permissions:logstream` e `permissions:notificationhub`. Antes, essa lista era fixa em código, e um client de plataforma pedindo `permissions:intranet` derrubava a subida.
- O nome segue a regra da rota de publicação (kebab-case minúsculo, até 50 caracteres). Nome inválido derruba a subida. Produto da plataforma na lista é ignorado. Tirar um produto da lista não apaga o escopo.
- **Para a Intranet:** declarar `"SecureGate": { "PermissionCatalog": { "Products": ["intranet"] } }` e rodar o `migrate` do SecureGate antes de dar `permissions:intranet` ao client de plataforma dela.

### SecureGate (serviço) — trilha da gestão do próprio tenant no SecureGate (issue #48, ADR-0054)

Não é pacote: muda o serviço SecureGate. Contrato novo (só acréscimo), com client na seção abaixo.

- **O LogStream deixa de ser dependência da gestão do próprio tenant.** As escritas com `securegate:tenant-manage` gravam a trilha no banco do próprio SecureGate (`tb_authority_audit_entries`), síncrona e fail-closed, antes da operação: gravação falhou, `503` e nada é escrito. Não exigem mais `SecureGate:Audit` nem banco do LogStream para o tenant. Sem cópia no LogStream.
- **Formato do `AuditEntry`:** ator `client`, ação `gestao-do-tenant.<operationId>`, recurso e `Metadata` montada pelo servidor (`authority`, `act`, `tenantId`) e instante do servidor. Dado de tenant, com filtro e Row-Level Security nos dois engines (revisão 3 do helper de RLS, 11 tabelas).
- **Leitura só pelo operador:** `GET /api/v1/tenants/{tenantId}/audit-entries` (paginado, do mais recente, `securegate:admin`). O client com `tenant-manage` e o admin de tenant recebem `403`. O AdminPortal mostra a trilha na página do tenant.
- **Retenção opcional:** `SecureGate:Audit:RetentionDays` (1 a 3650). Sem valor, não expira. Fora da faixa, é ignorada com aviso e nada é apagado. A limpeza corta pelo instante do servidor, de hora em hora e em lotes.
- **Fica no LogStream:** as trilhas da elevação (ADR-0031), do admin de tenant (ADR-0044/0047) e do operador designado (ADR-0049).
- **Para a Intranet:** nada a configurar. Uma instalação só com SecureGate passa a criar setores e gerir perfis. A trilha dessa gestão sai do LogStream do tenant e passa a ser lida pelo operador no AdminPortal.

### SecureGate (serviço) — membros de perfil na gestão do próprio tenant (issue #47, ADR-0052)

Não é pacote: muda o serviço SecureGate. Nenhum contrato HTTP nem client muda.

- **`ListRoleMembers`** (`GET /api/v1/tenants/{tenantId}/roles/{role}/members`) passa a aceitar `securegate:tenant-manage`, com as mesmas regras das outras leituras do escopo: só no tenant do token, sem trilha. Ficou de fora da lista da ADR-0052 por esquecimento: sem ela, a tela de perfil da Intranet e a regra do último `intranet-admin` recebiam `403`.

### SecureGate (serviço) — gestão do próprio tenant por máquina (ADR-0052) — ação necessária para a Intranet

Não é pacote: muda o serviço SecureGate. Nenhum contrato HTTP muda; o client ganha só um registro de DI (0.21.0).

- **Escopo `securegate:tenant-manage`**, só para client de produto `client_credentials` vinculado a tenant, nunca no tenant de plataforma. Client de plataforma com ele na configuração não sobe; client interativo recebe `400`.
- **Só o operador concede:** criar, alterar, rotacionar ou excluir client com o escopo pela autoridade de admin de tenant responde `403`.
- **Rotas alcançadas, só no tenant do `tenant_id` do token:** `GetTenant`, `ListUsers`, `GetUser`, `AddUserRole`, `RemoveUserRole`, `SetUserDisplayName`, `DeactivateUser`, `ActivateUser`, `RevokeUserSessions`, `CreateRole`, `ListRoles`, `GetRole`, `SetRolePermissions`, `DeleteRole`. Conta administrativa nunca é alvo. Federação, clients, vínculos, convite, senha e segundo fator ficam com o operador.
- **Toda escrita vai à trilha do LogStream do próprio tenant antes de acontecer** (`gestao-do-tenant.<operação>`, ator = client). Sem a auditoria do SecureGate configurada (`SecureGate:Audit`), a escrita com o escopo responde `403`.
- **Para a Intranet:** o operador cria no tenant dela um client de produto com `securegate:tenant-manage` (e `directory:read`); a Intranet passa a usar `AddSecureGateTenantManagementClient()` com a subseção `Secco:SecureGate:TenantManagement`, e o client de plataforma dela perde `securegate:admin`.
- **AdminPortal:** o operador cria tenant e configura a federação Entra do tenant pela página dele (ADR-0051/0052).

### SecureGate (serviço) — operador da instalação por designação (issue #43, ADR-0049)

Não é pacote: muda o serviço SecureGate. Nenhum contrato HTTP nem client muda — a troca usa o endpoint de token do OIDC.

- **Designação declarativa** em `SecureGate:InstallationOperators:Accounts` (ids de conta). Sem designação, nada muda; tirar a conta da lista revoga na requisição seguinte.
- **Troca por token de operador** (RFC 8693, escopo `securegate:admin`): sem `tenant_id`, só esse escopo, sem refresh, TTL padrão 10 minutos com teto de 15 (`TokenLifetimeMinutes`). Exige conta designada e em dia, versão de sessão atual, segundo fator cadastrado e a sessão autenticada com segundo fator há no máximo `RecentAuthenticationMinutes` (padrão 10, teto 15).
- **Reautenticação recente:** os tokens de pessoa passam a carregar `auth_time` e `amr`, a renovação os preserva, e o `/connect/authorize` respeita `prompt=login` e `max_age`.
- **Cada requisição com o token de operador designado** reconfere designação e conta, e cada escrita vai à trilha antes de acontecer (`operador-designado.<operação>`, síncrona e fail-closed).
- **A conta designada é conta administrativa:** o admin de tenant não toca a credencial dela nem desativa o tenant dono.
- **Para a Intranet:** designar o `intranet-admin` na configuração do SecureGate, permitir ao client de plataforma da Intranet a troca de token e o escopo `securegate:admin`, pedir `prompt=login` (ou `max_age`) antes da área de operação e trocar o token da pessoa a cada operação. O client de máquina com `securegate:admin` pode ser aposentado.

### SecureGate (serviço) — admin de tenant lê o catálogo e gere clients de máquina (issues #41 e #42, ADR-0048)

Não é pacote: muda o serviço SecureGate. Nenhum contrato HTTP nem client muda — as rotas já existiam e passam a aceitar a autoridade de admin de tenant.

- **Catálogo de permissões:** `GET /api/v1/permission-catalog` e `GET /api/v1/permission-catalog/{product}` aceitam `securegate:tenant-admin` de quem tem alguma concessão (de admin ou de criação), o catálogo inteiro. Leitura não vai à trilha; publicar continua com cada produto.
- **Clients de máquina do tenant:** nos tenants que administra, a pessoa lista e detalha todos os clients e cria, altera, rotaciona e revoga os `client_credentials`, com trilha como na ADR-0044.
- **Clients de login continuam com o operador:** criar `authorization_code`, ou alterar, rotacionar e revogar um interativo, responde `403` à autoridade de admin de tenant — quem controla a redirect URI receberia o code de qualquer membro do tenant.
- **Para a Intranet:** a tela de perfis e as credenciais de máquina dos sistemas administrados podem sair do client com `securegate:admin`; as credenciais de login (SSO) seguem pedidas ao operador.

### SecureGate (serviço) — isolamento de tenant no banco (issue #32, ADR-0041) — ação necessária

Não é pacote: muda o serviço SecureGate (imagem/binário). Nenhum contrato HTTP nem client muda.

- **Quebra de implantação: duas credenciais de banco.** Fora de Development o SecureGate **não sobe** se a credencial de runtime (`SecureGate:Database:ConnectionString`) for dona do banco (SQL Server: `db_owner`, `sysadmin`, `ALTER ANY SECURITY POLICY` ou `CONTROL`; Postgres: superusuário, `BYPASSRLS` ou dona de tabela protegida). Crie uma credencial de migração (dona) e configure-a em `SecureGate:Database:MigrationConnectionString` no `migrate`; rebaixe a de runtime. SQL Server, por exemplo:
  ```sql
  CREATE LOGIN secco_securegate_migrator WITH PASSWORD = N'<senha>';
  USE secco_securegate;
  CREATE USER secco_securegate_migrator FOR LOGIN secco_securegate_migrator;
  ALTER ROLE db_owner ADD MEMBER secco_securegate_migrator;
  ALTER ROLE db_owner DROP MEMBER secco_securegate_app;      -- a credencial de runtime atual
  ALTER ROLE db_datareader ADD MEMBER secco_securegate_app;
  ALTER ROLE db_datawriter ADD MEMBER secco_securegate_app;
  ```
  Postgres: um papel dono das tabelas para o `migrate`, e o de runtime com `SELECT, INSERT, UPDATE, DELETE` nas tabelas e `USAGE` nas sequences, sem `BYPASSRLS`.
- **Rode o `migrate` da versão nova** (migration `AddTenantRowLevelSecurity`: funções de predicado e política `pol_tenant_isolation` nas 9 tabelas de tenant; Postgres com `FORCE ROW LEVEL SECURITY`).
- **Ferramentas SQL:** sem contexto de sessão o RLS não mostra nada, nem para o dono ou `sa`. Antes de consultar: `EXEC sp_set_session_context N'secco_mode', N'platform'` (SQL Server) ou `SELECT set_config('secco.mode', 'platform', false)` (Postgres).
- **Limite no Postgres:** o contexto de sessão não é somente leitura lá; o RLS segura consulta que esqueceu o filtro, mas não contém injeção com comandos empilhados. No SQL Server (provider padrão) o contexto é gravado com `@read_only = 1` e contém as duas.
- O `docker-compose.yml` de desenvolvimento já cria os dois logins (`secco_securegate_migrator` e `secco_securegate_app`) e converge o volume existente no próximo `up`.

---

## Publicado

### Todos os pacotes publicáveis — 2026-09-10

- **Corrigido** `Microsoft.SourceLink.GitHub` deixou de ser referenciado explicitamente: desde o .NET 8 o SourceLink é parte do SDK, e a referência só arrastava `Microsoft.Build.Tasks.Git` 8.0.0, alvo do **CVE-2026-62900** (GHSA-23fw-v26w-5fgq, publicado em 2026-09-08) — divulgação de informação, CWE-212, CVSS 5.9. Com `TreatWarningsAsErrors`, o `NU1902` virava **erro** e travava o build de todo projeto empacotável — o do SharedKernel inclusive.
- **Remover foi o único caminho, não uma preferência:** para a 8.0.0 o advisory declara *"No patched NuGet version; update to a fixed .NET 8 SDK"*. Não havia versão para subir.
- **Nenhum pacote publicado carregava a dependência vulnerável**, antes ou depois: a referência sempre foi `PrivateAssets="all"`, ou seja, de build, e não entra na lista de dependências do `.nupkg` (o `.nuspec` gerado tem grupo de dependências vazio). A exposição era de quem **compila** o repositório, não de quem consome os pacotes.
- Verificado que o SourceLink continua valendo sem a referência: o nuspec mantém `repository` com o SHA do commit e o `.snupkg` segue sendo gerado. E o componente que passa a fazer o trabalho é o do SDK, cuja versão é que governa daqui em diante — as instaladas (10.0.401 e 9.0.318) estão fora de todas as faixas afetadas pelo advisory.

### Secco.SharedKernel

#### 0.7.18 — 2026-12-10

Patch **sem mudança funcional**: o diff desde a 0.7.17 é vazio. Existe pela cadeia do MinVer (ADR-0011): o `Secco.SDK.Testing` 0.3.0 sai deste commit e o referencia por `ProjectReference`.

#### 0.7.17 — 2026-12-10

Patch **sem mudança funcional**: o diff desde a 0.7.16 é vazio. Existe pela cadeia do MinVer (ADR-0011): o `Secco.SDK.AspNetCore` 0.11.2 sai deste commit e o referencia por `ProjectReference`.

#### 0.7.16 — 2026-12-03

Patch **sem mudança funcional**: o diff desde a 0.7.15 é vazio. Existe pela cadeia do MinVer (ADR-0011): o `Secco.SDK.Testing` 0.2.0 sai deste commit e o referencia por `ProjectReference`.

#### 0.7.15 — 2026-11-26

Patch **sem mudança funcional**: o diff desde a 0.7.14 é vazio. Existe pela cadeia do MinVer (ADR-0011): o `Secco.SDK.AspNetCore` 0.11.0 sai deste commit e o referencia por `ProjectReference`.

#### 0.7.14 — 2026-11-25

Patch **sem mudança funcional**: o diff desde a 0.7.13 é vazio. Existe pela cadeia do MinVer (ADR-0011): o `Secco.SDK.EntityFrameworkCore` 0.7.0 sai deste commit e o referencia por `ProjectReference`.

#### 0.7.13 — 2026-11-18

Patch **sem mudança funcional**: o diff desde a 0.7.12 é vazio. Existe pela cadeia do MinVer (ADR-0011): o `Secco.SecureGate.Client` 0.26.0 sai deste commit e o referencia por `ProjectReference`.

#### 0.7.12 — 2026-11-17

Patch **sem mudança funcional**: o diff desde a 0.7.11 é vazio. Existe pela cadeia do MinVer (ADR-0011): o `Secco.SecureGate.Client` 0.25.0 sai deste commit e o referencia por `ProjectReference`.

#### 0.7.11 — 2026-11-02

Patch **sem mudança funcional**: o diff desde a 0.7.9 é vazio. **A 0.7.10 tem tag, mas nunca virou pacote**: o publish parou num teste do `Secco.SDK.Documents` que só falhava no Linux, porque o teste criava o diretório temporário com permissão 0755 e a SDK o recusava, como deve. Existe pela cadeia do MinVer (ADR-0011): o `Secco.SDK.Documents` 0.1.0 e o `Secco.LogStream.Client` 0.5.0 saem deste commit e o referenciam por `ProjectReference`.

#### 0.7.9 — 2026-11-01

Patch **sem mudança funcional**: o diff desde a 0.7.8 é vazio. Existe pela cadeia do MinVer (ADR-0011): o `Secco.SDK.AspNetCore` 0.10.1 sai deste commit e o referencia por `ProjectReference`.

#### 0.7.8 — 2026-11-01

Patch **sem mudança funcional**: o diff desde a 0.7.7 é vazio. Existe pela cadeia do MinVer (ADR-0011): o `Secco.SDK.AspNetCore` 0.10.0 sairia deste commit, mas o publish dele falhou (ver 0.10.1) e o referencia por `ProjectReference`.

#### 0.7.7 — 2026-11-01

Patch **sem mudança funcional**: o diff desde a 0.7.6 é vazio. Existe pela cadeia do MinVer (ADR-0011): o `Secco.SDK.Imaging` 0.2.0 sai deste commit e o referencia por `ProjectReference`.

#### 0.7.6 — 2026-10-31

Patch **sem mudança funcional**: o diff desde a 0.7.5 é vazio. Existe pela cadeia do MinVer (ADR-0011): o `Secco.SecureGate.Client` 0.24.0 sai deste commit e o referencia por `ProjectReference`.

#### 0.7.5 — 2026-10-31

Patch **sem mudança funcional**: o diff desde a 0.7.4 é vazio. Existe pela cadeia do MinVer (ADR-0011): o `Secco.SecureGate.Client` 0.23.0 sai deste commit e o referencia por `ProjectReference`.

#### 0.7.4 — 2026-10-22

Patch **sem mudança funcional**: o diff desde a 0.7.3 é vazio. Existe pela cadeia do MinVer (ADR-0011): o `Secco.SecureGate.Client` 0.22.0 sai deste commit e o referencia por `ProjectReference`.

#### 0.7.3 — 2026-10-22

Patch **sem mudança funcional**: o diff desde a 0.7.2 é vazio. Existe pela cadeia do MinVer (ADR-0011): o `Secco.SecureGate.Client` 0.21.0 sai deste commit e o referencia por `ProjectReference`.

#### 0.7.2 — 2026-10-19

Patch **sem mudança funcional**: o diff desde a 0.7.1 é vazio. Existe pela cadeia do MinVer (ADR-0011): o `Secco.SecureGate.Client` 0.20.0 sai deste commit e o referencia por `ProjectReference`.

#### 0.7.1 — 2026-10-19

Patch **sem mudança funcional**: o diff desde a 0.7.0 é vazio. Existe pela cadeia do MinVer (ADR-0011): o `Secco.SecureGate.Client` 0.19.0 sai deste commit e o referencia por `ProjectReference`.

#### 0.7.0 — 2026-10-18

Famílias de permissão (issue #36, ADR-0043), só acréscimos: `SeccoPermissions.IsValidFamily`, `MatchesFamily` (ordinal, sem regex) e `FromFamily`. O produto declara `setor-{id}:read` no catálogo (ADR-0039) e compõe `setor-rh:read` a partir da mesma declaração. `IsValid` não mudou, porque uma família não é nome de permissão. `SeccoPermissionDefinition.Name` passa a poder ser uma família.

#### 0.6.2 — 2026-10-17

Patch **sem mudança funcional**: o diff desde a 0.6.1 é vazio. Existe pela cadeia do MinVer (ADR-0011) — o `Secco.SDK.Imaging` 0.1.0 sai deste commit e o referencia por `ProjectReference`.

#### 0.6.1 — 2026-10-15

Patch **sem mudança funcional**: o diff desde a 0.6.0 é vazio. Existe pela cadeia do MinVer (ADR-0011) — o `Secco.SecureGate.Client` 0.17.0 sai deste commit e o referencia por `ProjectReference`.

#### 0.6.0 — 2026-10-11

- **Adicionado** `SeccoPermissionDefinition(Name, Description)`, a declaração de uma permissão de produto (issue #33, ADR-0039).

#### 0.5.0 — 2026-10-10

- **Adicionado** `SeccoTransientException`, base abstrata para falha transitória de infraestrutura em que o chamador pode tentar de novo (issue #34, ADR-0038). Os dois pacotes do SDK, que não se referenciam, a usam para responder `503` da mesma forma.

#### 0.4.7 — 2026-10-08

Patch **sem mudança funcional**: o diff desde a 0.4.6 é vazio. Existe pela cadeia do MinVer (ADR-0011) — o `Secco.SecureGate.Client` 0.15.0 sai deste commit e o referencia por `ProjectReference`.

#### 0.4.6 — 2026-09-29

Patch **sem mudança funcional**: o diff desde a 0.4.5 é vazio. Existe pela cadeia do MinVer (ADR-0011) — o `Secco.SecureGate.Client` 0.14.0 sai deste commit e o referencia por `ProjectReference`.

#### 0.4.5 — 2026-09-27

Patch **sem mudança funcional**: o diff desde a 0.4.4 é vazio. Existe pela cadeia do MinVer (ADR-0011) — o `Secco.SecureGate.Client` 0.13.0 sai deste commit e o referencia por `ProjectReference`.

#### 0.4.4 — 2026-09-27

Patch **sem mudança funcional**: o diff desde a 0.4.3 é vazio. Existe pela cadeia do MinVer (ADR-0011) — o `Secco.SecureGate.Client` 0.12.0 sai deste commit e o referencia por `ProjectReference`.

#### 0.4.3 — 2026-09-23

Patch **sem mudança funcional**: o diff desde a 0.4.2 é vazio. Existe pela cadeia do MinVer (ADR-0011) — o `Secco.SecureGate.Client` 0.11.0 sai deste commit e o referencia por `ProjectReference`.

#### 0.4.2 — 2026-09-23

Patch **sem mudança funcional**: o diff desde a 0.4.1 é vazio. Existe pela cadeia do MinVer (ADR-0011) — o `Secco.SecureGate.Client` 0.10.0 sai deste commit e o referencia por `ProjectReference`.

#### 0.4.1 — 2026-09-20

Patch **sem mudança funcional**: o diff de `src/SharedKernel` desde a 0.4.0 é vazio. Existe pela cadeia do MinVer (ADR-0011) — o `Secco.SecureGate.Client` 0.9.0 sai deste commit e o referencia por `ProjectReference`.

#### 0.4.0 — 2026-09-17

- **Adicionado** `SeccoClaims.SessionVersion` (`sver`) — versão de sessão do token (ADR-0032).

#### 0.3.10 — 2026-09-17

Patch **sem mudança funcional**: o diff de `src/SharedKernel` desde a 0.3.9 é vazio. Existe pela cadeia do MinVer (ADR-0011) — o `Secco.SDK.AspNetCore` 0.7.3 sai deste commit e o referencia por `ProjectReference`.

#### 0.3.9 — 2026-09-14

Patch **sem mudança funcional**: o diff de `src/SharedKernel` desde a 0.3.8 é vazio. Existe pela cadeia do MinVer (ADR-0011) — o `Secco.SDK.AspNetCore` 0.7.2 sai deste commit e o referencia por `ProjectReference`.

#### 0.3.8 — 2026-09-13

Patch **sem mudança funcional**: o diff de `src/SharedKernel` desde a 0.3.7 é vazio. Existe pela cadeia do MinVer (ADR-0011) — o `Secco.SDK.AspNetCore` 0.7.1 sai deste commit e o referencia por `ProjectReference`.

#### 0.3.6 — 2026-09-07

Patch **sem mudança funcional**: o diff de `src/SharedKernel` desde a 0.3.5 é vazio. Existe pela cadeia do MinVer (ADR-0011) — o `Secco.SDK.AspNetCore` 0.6.0 sai deste commit e o referencia por `ProjectReference`.

#### 0.3.5 — 2026-09-06

Patch **sem mudança funcional**: o diff de `src/SharedKernel` entre a 0.3.4 e esta tag é vazio. Mesmo motivo da 0.3.4 e da 0.3.3 — seis pacotes saem do commit `56e4a3f` e dependem do SharedKernel por `ProjectReference`; sem tag estável da dependência **no mesmo commit**, o MinVer a resolveria como pré-release e o Pack falharia com NU5104 (ADR-0011).

#### 0.3.4 — 2026-09-05

Patch **sem mudança funcional**: nenhum commit tocou `src/SharedKernel` desde a 0.3.3. A tag existe pelo mesmo motivo da 0.3.3 — o `Secco.SDK.AspNetCore` 0.5.0 e, por transitividade, o `Secco.SDK.Logging` 0.1.0 saem deste commit e dependem do SharedKernel por `ProjectReference`; sem tag estável da dependência no commit empacotado, o MinVer a resolveria como pré-release e o Pack falharia com NU5104 (ADR-0011).

#### 0.3.3 — 2026-08-30

Patch **sem mudança funcional**: o conteúdo é idêntico à 0.3.2 (o diff entre as tags é só a migração de indentação para tab). A tag existe porque o `Secco.SDK.Testing` 0.1.0 sai do mesmo commit e referencia o SharedKernel por `ProjectReference` — sem tag estável da dependência no commit empacotado, o MinVer a resolveria como pré-release e o Pack do dependente falharia com NU5104 (ADR-0011).

| Versão | Data |
|---|---|
| 0.3.2 | 2026-07-19 |
| 0.3.1 | 2026-07-19 |
| 0.3.0 | 2026-07-14 |
| 0.2.0 | 2026-07-12 |
| 0.1.1 | 2026-07-11 |
| 0.1.0 | 2026-07-08 |

### Secco.SDK.AspNetCore

#### 0.11.2 — 2026-12-10

**Segurança, sem mudança de código.** As dependências vão para o .NET 10.0.16, por CVE-2026-128145 (GHSA-jhxf-6qff-p2jg) e CVE-2026-136581 (GHSA-47j5-f64q-w7xc), ambos de negação de serviço. A 0.11.1 trazia, pelo `Microsoft.IdentityModel` do JwtBearer, o `Microsoft.Bcl.Cryptography` 10.0.2, e o restore de quem trata vulnerabilidade como erro falhava com NU1903. O pacote agora declara `Microsoft.Bcl.Cryptography` 10.0.16, e a família `Microsoft.AspNetCore.*`/`Microsoft.Extensions.*` vai a 10.0.16. Quem fixou a versão à mão pode tirar o pin depois de atualizar.

#### 0.11.1 — 2026-12-03

Patch **sem mudança funcional**: o diff desde a 0.11.0 é vazio. Existe pela cadeia do MinVer (ADR-0011): o `Secco.SecureGate.Client` 0.27.0 sai deste commit e o referencia por `ProjectReference`.

#### 0.11.0 — 2026-11-26

Verbo `healthcheck`, proxy reverso e Hangfire sem preparar o schema (ADR-0062). Só acréscimo: quem não chama as extensões novas não vê diferença, e `AddSeccoPlatform()` só registra o proxy, que vem desligado.

- **Adicionado** `SeccoHealthCheckCommand`.
  - `IsHealthCheck(args)` e `RunAsync()`: antes de montar o host, faz um GET em `http://127.0.0.1:{porta}/health/ready` com `Host: localhost`, sem seguir redirecionamento e sem proxy do ambiente, e devolve 0 ou 1.
  - A porta sai do primeiro `http://` de `ASPNETCORE_URLS` ou de `ASPNETCORE_HTTP_PORTS`. O padrão é 8080.
  - Uso: primeira instrução do `Program.cs` e `HEALTHCHECK CMD ["dotnet", "<App>.dll", "healthcheck"]`.
- **Adicionado** `AddSeccoForwardedHeaders()` (também dentro de `AddSeccoPlatform()`) e `UseSeccoForwardedHeaders()`, com a seção `Secco:ReverseProxy`.
  - `Enabled` tem padrão `false`. `KnownNetworks` é uma lista de CIDR, **obrigatória** com `Enabled=true`: sem ela, ou com CIDR inválido, a aplicação não sobe.
  - Só valem `X-Forwarded-For` e `X-Forwarded-Proto`, com `ForwardLimit = 1`. O `Host` não é reescrito.
  - `UseSeccoForwardedHeaders()` deve ser o primeiro middleware e não faz nada com a opção desligada.
- **Adicionado** a sobrecarga `AddSeccoBackgroundJobs(services, factory, prepareSchema)`. Com `false`, o Hangfire não cria nem atualiza o próprio schema na subida. A sobrecarga antiga continua igual (`true`).

#### 0.10.3 — 2026-11-18

Patch **sem mudança funcional**: o diff desde a 0.10.2 é vazio. Existe pela cadeia do MinVer (ADR-0011): o `Secco.SecureGate.Client` 0.26.0 sai deste commit e o referencia por `ProjectReference`.

#### 0.10.2 — 2026-11-17

Patch **sem mudança funcional**: o diff desde a 0.10.1 é vazio. Existe pela cadeia do MinVer (ADR-0011): o `Secco.SecureGate.Client` 0.25.0 sai deste commit e o referencia por `ProjectReference`.

#### 0.10.1 — 2026-11-01

Cabeçalhos de segurança de resposta (issue #53, ADR-0057). **A 0.10.0 tem tag, mas nunca virou pacote**: o publish parou num teste que falhava ao acaso. O nonce saía em base64 padrão, e o `+` dele vira `&#x2B;` no HTML. O navegador decodifica e o nonce funcionava, mas o valor escrito na página já não era idêntico ao do cabeçalho. A 0.10.1 gera o nonce em base64url (`A-Z a-z 0-9 - _`), que nenhum codificador altera.

Só acréscimo, e opt-in: nada muda em quem não chama as extensões novas, e `UseSeccoPlatform()` não as inclui.

- **Adicionado** `AddSeccoSecurityHeaders(configure)` / `UseSeccoSecurityHeaders()`. Toda resposta passa a levar `X-Content-Type-Options: nosniff`, `Referrer-Policy: strict-origin-when-cross-origin`, `Permissions-Policy` restritiva, `X-Frame-Options` coerente com `frame-ancestors` e uma CSP com **nonce por requisição**: `script-src` e `style-src` só `'self'` mais nonce, `style-src-attr 'none'`, `object-src 'none'`, `base-uri 'self'` e `frame-ancestors 'self'`.
- **HSTS:** `Strict-Transport-Security: max-age=31536000` sai fora de Development e de `localhost`, **também por HTTP**. O navegador ignora o cabeçalho sem TLS, e assim ele chega atrás de proxy que termina o TLS.
- **Nonce:** tag helper `secco-nonce` para `<script>` e `<style>` (registrar com `@addTagHelper *, Secco.SDK.AspNetCore`), `ISeccoCspNonce` para componente Razor e `HttpContext.GetSeccoCspNonce()`. A página de erro reexecutada mantém o mesmo nonce do cabeçalho.
- **Cache:** resposta que usa o nonce sai com `Cache-Control: no-store` e fica fora do output cache do ASP.NET.
- **Ajustes, validados na subida (fail-fast):**
  - origens extras por diretiva (só `'self'`, `https://` ou `wss://`);
  - `AllowStyleAttribute(valor)`, que libera o valor **exato** pelo hash (`'unsafe-hashes'`);
  - `DenyFraming()`, `FrameAncestors`, `FormActions` e `AllowedPermissions`;
  - modo `ReportOnly` com `ReportUri` externa;
  - opções de HSTS.
- **Recusado na subida:** qualquer palavra-chave além de `'self'` (logo, `'unsafe-inline'` e `'unsafe-eval'`), `*`, `http:`, `data:` em script ou estilo, e origem com `;`, vírgula, aspas ou espaço.

#### 0.9.9 — 2026-10-31

Patch **sem mudança funcional**: o diff desde a 0.9.8 é vazio. Existe pela cadeia do MinVer (ADR-0011): o `Secco.SecureGate.Client` 0.24.0 sai deste commit e o referencia por `ProjectReference`.

#### 0.9.8 — 2026-10-31

Patch **sem mudança funcional**: o diff desde a 0.9.7 é vazio. Existe pela cadeia do MinVer (ADR-0011): o `Secco.SecureGate.Client` 0.23.0 sai deste commit e o referencia por `ProjectReference`.

#### 0.9.7 — 2026-10-22

Patch **sem mudança funcional**: o diff desde a 0.9.6 é vazio. Existe pela cadeia do MinVer (ADR-0011): o `Secco.SecureGate.Client` 0.22.0 sai deste commit e o referencia por `ProjectReference`.

#### 0.9.6 — 2026-10-22

Patch **sem mudança funcional**: o diff de `src/SDK/Secco.SDK.AspNetCore` desde a 0.9.5 é vazio. Existe pela cadeia do MinVer (ADR-0011): o `Secco.SecureGate.Client` 0.21.0 sai deste commit e o referencia por `ProjectReference`.

#### 0.9.5 — 2026-10-19

Patch **sem mudança funcional**: o diff desde a 0.9.4 é vazio. Existe pela cadeia do MinVer (ADR-0011): o `Secco.SecureGate.Client` 0.20.0 sai deste commit e o referencia por `ProjectReference`.

#### 0.9.4 — 2026-10-19

Patch **sem mudança funcional**: o diff desde a 0.9.3 é vazio. Existe pela cadeia do MinVer (ADR-0011): o `Secco.SecureGate.Client` 0.19.0 sai deste commit e o referencia por `ProjectReference`.

#### 0.9.3 — 2026-10-18

Patch **sem mudança funcional**: o diff desde a 0.9.2 é vazio. Existe pela cadeia do MinVer (ADR-0011): o `Secco.SecureGate.Client` 0.18.0 sai deste commit e o referencia por `ProjectReference`.

#### 0.9.2 — 2026-10-15

Patch **sem mudança funcional**: o diff desde a 0.9.1 é vazio. Existe pela cadeia do MinVer (ADR-0011) — o `Secco.SecureGate.Client` 0.17.0 sai deste commit e o referencia por `ProjectReference`.

#### 0.9.1 — 2026-10-11

Patch **sem mudança funcional**: o diff desde a 0.9.0 é vazio. Existe pela cadeia do MinVer (ADR-0011) — o `Secco.SecureGate.Client` 0.16.0 sai deste commit e o referencia por `ProjectReference`.

#### 0.9.0 — 2026-10-10

- **Alterado** `SeccoTenancyExceptionMiddleware` traduz **qualquer** `SeccoTransientException` em `503` com `Retry-After: 15` (issue #34, ADR-0038). O título do ProblemDetails do catálogo indisponível passou de "Catálogo de tenants indisponível" para "Serviço temporariamente indisponível", e o detalhe passou a ser a mensagem da exceção. Status e header não mudaram.
- **Alterado** `TenantCatalogUnavailableException` passou a derivar de `SeccoTransientException`. A mudança é compatível em binário: nome e construtores são os mesmos, e a nova base deriva da antiga.

#### 0.8.7 — 2026-10-08

Patch **sem mudança de código**: o diff desde a 0.8.6 só sobe o piso das dependências de terceiros feito no `Directory.Packages.props` em 2026-10-07 (`Microsoft.*` 10.0.9 → 10.0.12). Existe pela cadeia do MinVer (ADR-0011) — o `Secco.SecureGate.Client` 0.15.0 sai deste commit e o referencia por `ProjectReference`.

#### 0.8.6 — 2026-09-29

Patch **sem mudança funcional**: o diff desde a 0.8.5 é vazio. Existe pela cadeia do MinVer (ADR-0011) — o `Secco.SecureGate.Client` 0.14.0 sai deste commit e o referencia por `ProjectReference`.

#### 0.8.5 — 2026-09-27

Patch **sem mudança funcional**: o diff desde a 0.8.4 é vazio. Existe pela cadeia do MinVer (ADR-0011) — o `Secco.SecureGate.Client` 0.13.0 sai deste commit e o referencia por `ProjectReference`.

#### 0.8.4 — 2026-09-27

Patch **sem mudança funcional**: o diff desde a 0.8.3 é vazio. Existe pela cadeia do MinVer (ADR-0011) — o `Secco.SecureGate.Client` 0.12.0 sai deste commit e o referencia por `ProjectReference`.

#### 0.8.3 — 2026-09-23

Patch **sem mudança funcional**: o diff desde a 0.8.2 é vazio. Existe pela cadeia do MinVer (ADR-0011) — o `Secco.SecureGate.Client` 0.11.0 sai deste commit e o referencia por `ProjectReference`.

#### 0.8.2 — 2026-09-23

Patch **sem mudança funcional**: o diff desde a 0.8.1 é vazio. Existe pela cadeia do MinVer (ADR-0011) — o `Secco.SecureGate.Client` 0.10.0 sai deste commit e o referencia por `ProjectReference`.

#### 0.8.1 — 2026-09-20

Patch **sem mudança funcional**: o diff desde a 0.8.0 é só documentação — o comentário de `IdempotentHttpMethods` deixou de prometer idempotency keys "de uma ADR futura" e passou a apontar a **ADR-0034**, e o README trocou `IEmailSender` por `ISeccoEmailSender` no exemplo de job. Existe pela cadeia do MinVer (ADR-0011).

#### 0.8.0 — 2026-09-17

- **Adicionado** verificação de versão de sessão em `AddSeccoAuthentication()`: token com `sver` divergente ou revogada responde **401**, com cache por usuário (`Secco:Authentication:SessionVersionCacheTtlSeconds`, padrão 60) e **fail-closed**. Token sem `sver` passa; sem `ISessionVersionResolver` habilitado (DEV standalone), não verifica.
- **Adicionado** `AddSeccoCookieSessionValidation(cookieScheme)` para aplicações de cookie: revogar na plataforma derruba a sessão local. Exige `ISessionVersionResolver` registrado — sem ele, o startup falha.

#### 0.7.3 — 2026-09-17

Patch **sem mudança funcional**: o diff de `src/SDK/Secco.SDK.AspNetCore` desde a 0.7.2 é vazio. Existe pela cadeia do MinVer — o `Secco.SecureGate.Client` 0.7.0 o referencia.

#### 0.7.2 — 2026-09-14

Patch **sem mudança funcional**: o diff de `src/SDK/Secco.SDK.AspNetCore` desde a 0.7.1 é vazio. Existe pela cadeia do MinVer — o `Secco.SecureGate.Client` 0.6.0 o referencia.

#### 0.7.1 — 2026-09-13

Patch **sem mudança funcional**: o diff de `src/SDK/Secco.SDK.AspNetCore` desde a 0.7.0 é vazio. Existe pela cadeia do MinVer — o `Secco.SecureGate.Client` 0.5.0 o referencia.

#### 0.7.0 — 2026-09-10

- **Removido (quebra)** `SeccoClientCredentialsHandler` e `SeccoAccessTokenStore` — foram para o `Secco.SDK.ClientCredentials`. Quem os usava troca o `using` de `Secco.SDK.AspNetCore.Authentication` para `Secco.SDK.ClientCredentials` e acrescenta o pacote. O `Secco.SDK.AspNetCore` **não** os usava internamente, então nada mais muda nele.

#### 0.6.0 — 2026-09-07

- **Adicionado** `IBackgroundJobScheduler.Schedule<TJob, TPayload>(Guid tenantId, TPayload payload, DateTimeOffset enqueueAt)` — agenda um job para um instante futuro (issue #24). O `Enqueue` não mudou, o `TenantJobRunner` restaura o tenant do mesmo jeito, e instante no passado o Hangfire enfileira imediatamente.
- **Atenção a quem implementa a interface**: membro novo em interface pública quebra implementações próprias. Nenhuma conhecida — a única no repositório é a `HangfireBackgroundJobScheduler`, interna ao SDK.
- Para quem apenas **consome**, a mudança é aditiva: `Secco.SDK.Logging` 0.1.1 e `Secco.SecureGate.Client` 0.3.0 seguem compatíveis, porque nada foi renomeado nem removido.

#### 0.5.1 — 2026-09-06

Patch **sem mudança funcional**: o diff de `src/SDK/Secco.SDK.AspNetCore` entre a 0.5.0 e esta tag é vazio. Sai do commit `56e4a3f` pela mesma cadeia de dependência do MinVer (ADR-0011) — o `Secco.SDK.Logging` 0.1.1 o referencia por `ProjectReference`.

#### 0.5.0 — 2026-09-05

- **Adicionado** `SeccoAmbientContext`: espelho ambiente (`AsyncLocal`) do tenant e da correlação, escrito pelos middlewares de correlação e tenancy e por `TenantScopeExtensions.SetTenant`. Existe porque `ITenantContext`/`ICorrelationContext` são `Scoped` e há consumidores singleton por natureza — o caso concreto é um `ILoggerProvider`. Dentro de um job do Hangfire há escopo de DI mas não há `HttpContext`, então `IHttpContextAccessor` não resolveria o caso geral.
- **Adicionado** `SeccoClientCredentialsHandler` e `SeccoAccessTokenStore` em `Secco.SDK.AspNetCore.Authentication`, promovidos do `Secco.SecureGate.Client`. O mecanismo é OAuth 2 puro contra `/connect/token` — protocolo, não contrato de produto —, então qualquer pacote do SDK que precise de um token de máquina passa a reusá-lo sem depender do pacote de identidade.
- Mudança **aditiva**: nenhuma API existente foi alterada ou removida.

| Versão | Data |
|---|---|
| 0.4.1 | 2026-07-19 |
| 0.4.0 | 2026-07-19 |
| 0.3.0 | 2026-07-14 |
| 0.2.0 | 2026-07-12 |
| 0.1.0 | 2026-07-11 |

### Secco.SDK.Documents

#### 0.1.0 — 2026-11-02

Pacote novo (ADR-0058). Exportação de listagens em Excel (`.xlsx`) e PDF tabular, gerada no servidor de cada produto. Os gravadores são da própria SDK, sem dependência de terceiros em runtime. O PDFsharp/MigraDoc passou a AGPL ou licença comercial na 6.5.0, e o Open XML SDK segura a planilha inteira em memória (395 MB para 200 mil linhas).

- **Adicionado** `AddSeccoDocuments(sectionKey)`, `ISeccoDocumentExporter.ExportAsync` e `ExportedDocument.ToHttpResult()`.
  - **Colunas tipadas:** texto, inteiro, número, moeda, data e instante, pelo construtor fluente `ExportColumns<T>`.
  - **Linhas:** `IAsyncEnumerable<T>`, consumidas uma a uma.
  - **Fuso e cultura** vêm do pedido.
- **Excel:** aba `Dados` com cabeçalho congelado e autofiltro, e aba `Sobre` com título, tenant, filtros e emissão. Memória constante, medida em 55 MB com 1 milhão de linhas.
- **PDF:** A4 paisagem com o layout da plataforma e as fontes padrão do PDF (Helvetica, WinAnsi). Caractere fora do WinAnsi sai como `?`.
- **Defesas:**
  - nenhuma célula vira fórmula;
  - o texto entra no PDF como literal escapado, e o gravador não tem ação, link nem JavaScript;
  - caractere que quebraria o arquivo é removido;
  - limite de linhas por formato (`TooManyRows`), concorrência limitada e cancelamento;
  - arquivo temporário em diretório `0700` e arquivo `0600` no Linux, com restos apagados na subida;
  - nome de arquivo gerado no servidor, e resposta com `Content-Disposition` RFC 6266, `no-store` e `nosniff`.
- **Repasse:** `SeccoDocumentResults.Attachment` repassa um arquivo gerado por outro produto, refazendo o nome.

### Secco.SDK.Imaging

#### 0.2.0 — 2026-11-01

**Breaking** (issue #52): imagem inteira, sem recorte.

- **Adicionado** `ImageCrop.Whole`: a imagem inteira, mantendo a proporção, só reduzida até o `MaxSide` de cada variante. A SDK resolve o quadro pelas dimensões já orientadas do cabeçalho, então o chamador não precisa conhecê-las. As defesas não mudam: o `MaxPixels` continua conferido no cabeçalho antes da decodificação, e a saída continua limitada a 4096 no maior lado.
- **Quebra:** `ImageProcessingRequest.Crop` passa de `CropRectangle?` para `ImageCrop?`, um conjunto fechado com `ImageCrop.CenterSquare`, `ImageCrop.Whole` e `ImageCrop.Rectangle(x, y, width, height)`. `CropRectangle` deixa de ser público. Omitir o recorte, ou passar `null`, continua dando o quadrado central.
- **Upgrade:** troque `new CropRectangle(x, y, w, h)` por `ImageCrop.Rectangle(x, y, w, h)`. Na Intranet é uma linha, em `ProcessadorDeImagemDaSdk.cs`.

#### 0.1.0 — 2026-10-17

Pacote novo (issue #29, ADR-0042): tratamento seguro de imagem enviada por usuário, para qualquer produto com avatar, logotipo ou anexo de imagem.

- **Adicionado** `ISeccoImageProcessor.ProcessAsync`: valida pelo conteúdo (JPEG, PNG e WebP), aplica a orientação do EXIF, recorta (retângulo em coordenadas da imagem orientada, ou quadrado central), gera **várias variantes nomeadas** (lado máximo de 1 a 4096, sem ampliar) a partir de **uma única** decodificação e recodifica em WebP (padrão) ou JPEG, sem nenhum metadado do original.
- **Adicionado** `AddSeccoImaging(sectionKey)` e `SeccoImagingOptions`: `MaxInputBytes` (10 MB), `MaxPixels` (50 milhões, conferido no cabeçalho antes de alocar) e `MaxConcurrentOperations` (número de processadores).
- **Adicionado** `SeccoImagingErrors` com cinco erros de validação de descrição fixa (`InputTooLarge`, `UnsupportedFormat`, `InvalidImage`, `TooManyPixels`, `InvalidCrop`); HEIC e AVIF são reconhecidos e respondem `UnsupportedFormat`. Pedido inválido lança `ArgumentException`.
- **Dependência nativa nova:** SkiaSharp e `SkiaSharp.NativeAssets.Linux.NoDependencies`, a primeira da plataforma fora do runtime. Alpine (musl) fica fora do v1.
- **Proibido pela ADR-0042:** usar em upload anônimo sem ADR nova.

### Secco.SDK.Email

#### 0.1.0 — 2026-09-20

**Pacote novo** (0.1.0): porta `ISeccoEmailSender` com adaptadores **SMTP (MailKit)** e **SendGrid**, selecionáveis por configuração, e `AddSeccoEmail("<Produto>:Email")`. É a promoção dos adaptadores que viviam dentro do `Secco.NotificationHub` — agora que o SecureGate também envia e-mail (ADR-0033), duas cópias divergiriam na primeira correção. Cada produto mantém **sua** seção de configuração: o pacote entrega tipos e adaptadores, não a chave.

### Secco.SDK.EntityFrameworkCore

#### 0.7.0 — 2026-11-25

Cifragem de arquivo em repouso (issue #54, ADR-0061). Só acréscimo ao pacote.

- **Adicionado** `ISeccoFileCipher` e `AesGcmFileCipher`: cifragem em envelope de arquivo, em streaming. Cada arquivo recebe uma chave sorteada, o conteúdo vai em blocos AES-256-GCM de 64 KiB e a chave sai embrulhada pelo `ISeccoSecretCipher` (`secco-enc:v1:`). `EncryptAsync` devolve `SeccoEncryptedFile` (chave embrulhada e tamanho em claro). `DecryptAsync` só escreve um bloco depois de autenticado.
- **Formato `SECCOENC` v1**, documentado no README do pacote: cabeçalho de 9 bytes, nonce derivado do índice do bloco e da marca de último, cabeçalho como dado associado. Bloco alterado, fora de ordem, repetido ou cortado lança `SeccoSecretCipherException`.
- **Rotação** sem regravar arquivo: `IsKeyWrappedWithActiveKey` e `RewrapKey`.
- **Adicionado** `SeccoFileTooLargeException`, lançada quando o conteúdo passa do `maxPlaintextLength` opcional.
- Chave embrulhada **sem** o prefixo `secco-enc:` é recusada. O passthrough de legado em claro do `ISeccoSecretCipher` não vale para chave de arquivo.

**`secco-intranet` — ação necessária ao migrar:** o formato `SCCOFILE` do `EnvelopeCipher` próprio não é lido pelo `AesGcmFileCipher`, e a chave embrulhada também muda (o embrulho agora é sobre o base64 da chave). Arquivos já gravados precisam ser recifrados uma vez (decifrar com o `EnvelopeCipher` e cifrar com o `AesGcmFileCipher`) ou descartados.

#### 0.6.0 — 2026-10-11

- **Adicionado** `AddSeccoReferenceSeeder(...)`, um seeder de referência por delegate, para ligar ao seed pacotes que não referenciam este SDK (issue #33, ADR-0039).

#### 0.5.0 — 2026-10-10

- **Adicionado** `ISeccoDatabaseMigrator`, `RunSeccoMigrationsAsync()` e `SeccoCommands.IsMigrate(args)`: o verbo `migrate` do binário aplica as migrations e, só se todas passarem, o seed de referência (issue #34, ADR-0038).
- **Adicionado** migração do banco de tenant no primeiro uso: `AddSeccoTenantMigrations<TContext>(...)` mais `SeccoTenantMigrationInterceptor<TContext>` no `AddDbContext`. Cobre HTTP, workers e jobs. A memória dos bancos já conferidos guarda o hash da connection string, nunca o texto.
- **Adicionado** `TenantDatabaseUnavailableException`, que vira `503`. Depois de uma falha, o mesmo banco espera 15 segundos antes de nova tentativa.

**Serviços — ação necessária no deploy:**

- Rode `dotnet Secco.<Produto>.Api.dll migrate` antes de subir as réplicas.
- **O SecureGate não sobe fora de Development se o banco de plataforma tiver migration pendente.** O primeiro deploy desta versão exige o `migrate` antes.
- O `docker-compose.yml` ganhou um serviço `*-migrate` por produto.

#### 0.4.0 — 2026-09-06

- **Adicionado** `ISeccoSecretCipher` e `AesGcmSecretCipher`: cifragem AES-256-GCM de segredo em repouso, no formato versionado `secco-enc:v1:` da ADR-0025.
- Promovidos do `Secco.SecureGate.Infrastructure`, onde eram internos ao produto. O `secco-intranet` já havia reimplementado o mesmo formato por conta própria; o `Secco.NotificationHub` seria a terceira implementação independente do mesmo formato criptográfico. O tipo recebe as chaves já decodificadas e **não** conhece configuração de produto: a política de origem da chave continua em cada produto.
- **Sem mudança de formato nem de dado.** Os testes de comportamento vieram junto e passam com as mesmas asserções, incluindo a do prefixo literal — que é contrato de dado já gravado.

#### 0.3.0 — 2026-09-05

- **Adicionado** `SeccoDatabaseProviders`: seleção de provider de banco por receita. O produto declara o que aplicar (incluindo o assembly de migrations), o SDK apenas seleciona — **sem nenhuma dependência de engine adicionada ao pacote**, preservando a cláusula de extensibilidade da ADR-0018.
- Mudança **aditiva**. O código estava entregue desde 2026-08-29 e ficou sem publicar: a última tag era de 12/07, então o adotante não tinha como usá-lo.

| Versão | Data |
|---|---|
| 0.2.0 | 2026-07-12 |
| 0.1.0 | 2026-07-11 |

### Secco.LogStream.Client

#### 0.5.1 — 2026-12-10

Patch **sem mudança funcional**: o `openapi.json` é o mesmo da 0.5.0. Existe pela cadeia do MinVer (ADR-0011): o `Secco.SDK.Logging` 0.2.1 sai deste commit e o referencia por `ProjectReference`.

#### 0.5.0 — 2026-11-02

Exportação da trilha de auditoria (ADR-0058).

- **Adicionado** `ExportAuditEntriesAsync(format, from, to, actorId, action, resourceType, resourceId, correlationId, timeZone)`, que devolve `FileResponse`. Só acréscimo.

#### 0.4.0 — 2026-09-10

- **Adicionado** `AddLogStreamClient()` aceita client credentials (issue #25): `AuthorityUrl`, `ClientId`, `ClientSecret` e `Scope` nas options, com o handler anexado automaticamente. Antes o client compilava, injetava e tomava 401 na primeira chamada, porque todos os endpoints do produto exigem permissão.
- `Scope` tem default do próprio produto (`logstream`): o adotante não precisa conhecer o valor nem pode errá-lo por omissão.
- Credenciais **opcionais** (ausentes = nenhum handler, serve DEV com token emitido fora da plataforma), **parciais falham rápido**. `BaseUrl` vazia continua lançando.
- Passa a depender de `Secco.SDK.ClientCredentials`.

#### 0.3.1 — 2026-09-06

Patch **sem mudança funcional**: o diff de `src/LogStream/Secco.LogStream.Client` entre a 0.3.0 e esta tag é vazio. Sai do commit `56e4a3f` pela cadeia de dependência do MinVer (ADR-0011).

#### 0.3.0 — 2026-09-05

- **Alterado (quebra)** — todos os métodos passam a ser nomeados pelo `operationId` do endpoint, e não mais derivados do path: `LogEntriesPOSTAsync` → `CreateLogEntryAsync`, `BatchAsync` → `CreateLogEntryBatchAsync`, `LogEntriesGETAsync` → `SearchLogEntriesAsync`, `LogEntriesGET2Async` → `GetLogEntryAsync`, e equivalentes para processos, chamadas de API e auditoria.
- Motivo (issue #9): nome derivado do path **não é estável** — depende de quantos e quais endpoints existem no documento, então adicionar um endpoint renomeia métodos de outros. Foi o que quebrou o `Secco.AdminPortal` na 0.2.0. Esta é a última renomeação: com `operationId` fixo, endpoint novo não mexe mais em método existente.

#### 0.2.0 — 2026-09-05

- **Alterado (quebra fonte)** — `LogEntriesGETAsync` ganhou os parâmetros `serviceName` e `category` **antes** de `page`/`size`. Quem chamava posicionalmente quebra e precisa passar a usar argumentos nomeados. Em `0.x`, minor é o sinal de breaking (ADR-0011). O `Secco.AdminPortal` foi corrigido no mesmo PR e serve de exemplo do ajuste.
- **Adicionado** `CorrelationId`, `ServiceName` e `Category` opcionais em `CreateLogEntryRequest`. A correlação do payload vence o header `X-Correlation-Id` — é o que torna o `/batch` utilizável por um sink que acumula logs de requisições diferentes, que antes recebiam todas a correlação do lote.
- **Adicionado** a superfície de `audit-entries`: `POST` (síncrono, `201`), `GET` por id e busca paginada — a trilha de auditoria da issue #2.
- **Adicionado** `serviceName` e `category` como filtro na busca de `log-entries`.

| Versão | Data |
|---|---|
| 0.1.1 | 2026-07-14 |
| 0.1.0 | 2026-07-12 |

### Secco.SecureGate.Client

#### 0.27.1 — 2026-12-10

**Segurança, sem mudança de contrato.** O mesmo caso do `Secco.SDK.AspNetCore` 0.11.2 (CVE-2026-128145 (GHSA-jhxf-6qff-p2jg) e CVE-2026-136581 (GHSA-47j5-f64q-w7xc)). A 0.27.0 trazia o `Microsoft.Bcl.Cryptography` 10.0.2 pelo `Secco.SDK.AspNetCore` 0.11.1, e agora referencia a 0.11.2. O `openapi.json` é o mesmo da 0.27.0, e as imagens 0.4.0 servem os dois.

#### 0.27.0 — 2026-12-03

Perfis efetivos no detalhe do usuário (ADR-0060). Só acréscimo: `UserDetailDto.EffectiveRoles`, os perfis que o token da pessoa leva no tenant consultado, base da pré-visualização por perfis do produto-portal. `EffectivePermissions` passa a incluir as permissões do perfil implícito do tenant, que antes faltavam.

#### 0.26.0 — 2026-11-18

Login federado direto. Só acréscimo: `TenantFederationDto.DirectSignIn` e `UpsertTenantFederationRequest.DirectSignIn` (`null` mantém o valor atual). Exige `securegate:admin`, como o resto da federação.

#### 0.25.0 — 2026-11-17

Cargo, departamento, telefone e gestor vindos do diretório (ADR-0059). Só acréscimo: `DirectoryPersonDto` ganha `JobTitle`, `Department`, `BusinessPhone`, `ManagerId` e `AttributesSource` (`"directory"` ou nulo). Os atributos só vêm para a conta dona do tenant consultado. Quando `AttributesSource` é `"directory"`, o produto não deve editar esses campos.

#### 0.24.0 — 2026-10-31

Perfil implícito do tenant (issue #51, ADR-0056). Só acréscimo: `RoleDto.IsImplicit` e `RoleDetailDto.IsImplicit`.

#### 0.23.0 — 2026-10-31

Provisionamento pelo diretório (issue #50, ADR-0055). Só acréscimo:

- `MarkProvisioningGroupAsync` e `UnmarkProvisioningGroupAsync` marcam e desmarcam o grupo de provisionamento do tenant. Exigem `securegate:admin`. O mapeamento lido ganha `IsProvisioningGroup`.
- `UpsertTenantFederationRequest.AllowedEmailDomains` é opcional: `null` mantém a lista atual. A federação lida ganha `AllowedEmailDomains`.
- As DTOs de usuário e de membro de perfil ganham `DirectoryManaged` e `DeactivationOrigin`.

#### 0.22.0 — 2026-10-22

Leitura da trilha de autoridade (issue #48, ADR-0054). Só acréscimo: `ListTenantAuditEntriesAsync(tenantId, page, size)` devolve as entradas da trilha guardada no SecureGate. Exige `securegate:admin`.

#### 0.21.0 — 2026-10-22

Só acréscimo: `AddSecureGateTenantManagementClient()` (ADR-0052) registra o `ISecureGateClient` com o scope `securegate:tenant-manage` e a credencial da subseção `Secco:SecureGate:TenantManagement`. Configuração parcial — inclusive a seção pai completa sem a subseção — falha no primeiro uso, nunca vira client sem autenticação.

#### 0.20.0 — 2026-10-19

Diretório do tenant para client de produto (issue #40, ADR-0045) e admin de tenant cria tenant (issue #39, ADR-0047), só acréscimos.

**Diretório (ADR-0045):**

Só acréscimos no client. O escopo novo entra pelo seed de referência (`migrate`).

- **Escopo `directory:read`**, concedível só a client de produto `client_credentials` vinculado a tenant (ADR-0037). Client interativo recebe `400` ao pedi-lo; client de plataforma com ele na configuração não sobe.
- **`GET /api/v1/directory/people`** (paginado, até 100) e **`GET /api/v1/directory/people/{userId}`**: o tenant vem só do `tenant_id` do token. Campos: `id`, `email`, `displayName`, `isActive`, `isOwner`. Aparecem os donos e os membros com vínculo ativo; pessoa de outro tenant ou com vínculo suspenso responde `404`.
- **Para a Intranet:** o Diretório e os destinatários de notificação podem trocar o client de máquina com `securegate:admin` por um client de produto do próprio tenant com `directory:read`.

**Criação e ciclo de vida do tenant (ADR-0047):**

Só acréscimos no client. O serviço ganha uma migration: rodar o `migrate` antes das réplicas (ADR-0038).

- **Concessão de criação de tenant**, gerida só pelo operador: `PUT`/`DELETE /api/v1/tenant-creators/{userId}` (idempotentes) e `GET /api/v1/tenant-creators`, com quantos tenants cada pessoa criou.
- **`POST /api/v1/tenants` aceita a autoridade de admin de tenant** para quem tem a concessão de criação: o tenant nasce administrado por quem o criou, na mesma transação, até `SecureGate:TenantAdmin:MaxCreatedTenantsPerPerson` (padrão 20; acima disso, `409`).
- **Desativar** o tenant administrado; desativar um tenant dono de conta administrativa responde `409`. Reativar continua só com o operador.
- **Provisionamento automático e status** do banco do tenant administrado. Pela autoridade de admin de tenant o provisionamento é restrito: só com a automação ligada, só para os produtos da plataforma, sem alvo, servidor, database ou login vindos do pedido (`403` fora disso), e com criação estrita — database ou login já existentes abortam antes de criar qualquer coisa.
- **Continuam só com o operador:** provisionamento em modo script, connection string manual, federação e grupos do Entra, clients de tenant.
- **Destino da trilha** (emenda à ADR-0044): o tenant administrado quando ele tem banco do LogStream no catálogo; senão, o tenant dono de quem agiu, com o administrado na `Metadata`. A criação vai para o tenant dono de quem criou.

#### 0.19.0 — 2026-10-19

Admin de tenant on-behalf-of a pessoa (issue #37, ADR-0044). Só acréscimos no client (minor). O serviço ganha uma migration e um escopo no seed de referência: rodar o `migrate` antes das réplicas, como sempre (ADR-0038).

- **Concessão de admin de tenant**, gerida só pelo operador (`securegate:admin`): `PUT`/`DELETE /api/v1/tenants/{tenantId}/admins/{userId}` (idempotentes) e `GET /api/v1/tenants/{tenantId}/admins`. O tenant de plataforma responde `409`.
- **Escopo `securegate:tenant-admin`**, só para client de plataforma (`SecureGate:PlatformClients`). Sai no login apenas para quem tem concessão, segundo fator e auditoria configurada (`SecureGate:Audit`); a renovação refaz a conferência.
- **Rotas abertas a admin de tenant**, conferidas no cadastro a cada requisição: leitura do tenant, pessoas, vínculos, perfis e atribuição de perfil. Operação de pessoa, e o que revoga sessões (suspender/remover vínculo, remover perfil), sobre conta administrativa — admin de tenant ou operador — responde `403`. `GET /api/v1/tenant-admin/tenants` lista os tenants que o chamador administra.
- **Trilha síncrona e fail-closed**: toda escrita com essa autoridade vira `AuditEntry` no LogStream do tenant administrado, com a pessoa como ator e a aplicação em `Metadata.act`; trilha indisponível responde `503` e a escrita não acontece.
- **Para quem usa client de máquina com `securegate:admin` na área administrativa** (a Intranet): nada muda até migrar. Para migrar, peça `securegate:tenant-admin` no client de plataforma da área administrativa e chame on-behalf-of a pessoa logada; o operador concede os tenants de cada pessoa.

#### 0.18.0 — 2026-10-18

Famílias de permissão (issue #36, ADR-0043), só acréscimos: `PermissionDefinitionDto.IsFamily` na leitura do catálogo. O SecureGate passa a aceitar no `SetRolePermissions` a permissão que casa com uma família publicada, e ela nunca é órfã (`unknownPermissions`, limpeza por tenant). Ao excluir a instância, o produto dono remove a permissão dos perfis.

#### 0.17.0 — 2026-10-15 (issue #35, ADR-0040)

- **Adicionado** `AddTenantMemberAsync` (por e-mail), `SetTenantMemberAsync` (inclui ou reativa), `SuspendTenantMemberAsync` e `RemoveTenantMemberAsync`, sob `/api/v1/tenants/{tenantId}/members`, escopo `securegate:admin`, e o `TenantMemberDto`.
- **Adicionado (aditivo)** `UserDto.Membership` (`Owner` | `Member` | `Suspended`) e `UserDto.OwnerTenantId`; `UserDetailDto.Membership` e `UserDetailDto.OwnerTenantId`.
- **Adicionado (aditivo)** client interativo pela API do tenant: `Type` (`client_credentials`, padrão, | `authorization_code`), `RedirectUris` e `PostLogoutRedirectUris` em `ProductClientRequest`, `ProductClientDto` e `CreatedProductClientDto`.

**SecureGate (serviço) — ação necessária:**

- **Migration nova** (`AddTenantMemberships`): rodar o `migrate` do SecureGate (ADR-0038). Ela cria o vínculo do tenant dono para cada usuário existente; quem usa um tenant só não percebe diferença.
- **O tenant do login passa a vir da aplicação.** Client interativo vinculado a tenant emite sempre para aquele tenant, e só com os perfis da pessoa nele. Client sem vínculo (os de `SecureGate:PlatformClients`, como o AdminPortal) emite para o tenant dono da conta, como antes. O formato do token não muda.
- **Quebra:** `POST`/`DELETE .../users/{userId}/roles/{role}` para pessoa sem vínculo com o tenant responde `409 Members.NotMember` (antes, `404`).
- **Mudança de significado:** em `UserDto` e `UserDetailDto`, `TenantId` é o tenant da rota; o tenant dono está em `OwnerTenantId`. Para o dono os dois coincidem.
- **Corrigido:** `ListUsers` juntava os perfis da pessoa sem filtrar pelo tenant da rota.
- **Mais estrita:** a validação das redirect URIs de `SecureGate:PlatformClients` passou a ser a mesma do client interativo da API — além de absoluta e HTTPS fora de Development, recusa fragmento, credencial embutida, esquema que não seja http(s) e URI acima de 2000 caracteres.
- As operações sobre a credencial da pessoa (convite, senha, segundo fator, login externo, nome de exibição pelo admin, ativar/desativar, encerrar sessões, elevação) continuam **só pelo tenant dono**; pelos outros tenants respondem `404`.
- Suspender ou remover um vínculo encerra as sessões da pessoa em todos os sistemas (`SecurityStamp`, ADR-0032); as aplicações em que ela continua membro renovam pelo SSO. Remover apaga os perfis dela naquele tenant.
- Client interativo no tenant de plataforma responde `409`: o token de operador só nasce de client da configuração.

#### 0.16.0 — 2026-10-11

- **Adicionado** `PublishPermissionCatalogAsync`, `ListPermissionCatalogAsync`, `GetPermissionCatalogAsync` e `RemoveUnknownRolePermissionsAsync` (issue #33, ADR-0039).
- **Adicionado** `ISecureGatePermissionCatalogPublisher` com `AddSecureGatePermissionCatalogPublisher()`, que pede o escopo `permissions:<produto>`.
- **Adicionado (aditivo)** `RoleDetailDto.UnknownPermissions` e `PermissionDefinitionDto.AlsoDeclaredBy`.

**SecureGate (serviço) — ação necessária:**

- **Quebra:** `PUT .../roles/{role}/permissions` recusa com `400` toda permissão **acrescentada** que não esteja no catálogo de nenhum produto. As permissões que os perfis já têm continuam passando.
- Cada produto precisa publicar o catálogo (seção 8 do `getting-started`) antes de alguém atribuir as permissões dele.
- O client de plataforma de cada produto precisa do escopo `permissions:<produto>` em `SecureGate:PlatformClients`. Sem ele, o `migrate` do produto falha.
- Publicações simultâneas do mesmo produto podem responder `500` pelo índice único. Na prática só o `migrate` publica, uma vez por deploy.

#### 0.15.0 — 2026-10-08

- **Novo:** clients de produto vinculados a tenant (issue #31, ADR-0037). Os métodos são `CreateProductClientAsync`, `ListProductClientsAsync`, `GetProductClientAsync`, `UpdateProductClientAsync`, `RotateProductClientSecretAsync` e `DeleteProductClientAsync`, todos sob `/api/v1/tenants/{tenantId}/clients` com escopo `securegate:admin`. O secret volta só na criação e na rotação. O token do client sai com `tenant_id`.

**Mudanças no SecureGate (serviço) que acompanham esta versão — ação necessária antes de atualizar a instalação:**

- **Quebra:** clients sem tenant passam a nascer só de `SecureGate:PlatformClients`, na configuração do SecureGate. O **seed de referência** reconcilia essa lista e **remove** todo client de plataforma que não estiver declarado nela, inclusive os inseridos à mão no banco. Antes de rodar o seed da versão nova, declare cada client que você usa (`ClientId`, `Type`, `Scopes`, `Roles` e, para `AuthorizationCode`, as redirect URIs). Passe o `ClientSecret` por variável de ambiente, por exemplo `SecureGate__PlatformClients__0__ClientSecret`. Os clients de DEV (`secco-dev-console`, `secco-adminportal`, `secco-adminportal-sessions`) já vêm declarados no `appsettings.Development.json`. O `secco-dev-webapp`, que era público, deixou de existir.
- **Quebra:** excluir um perfil usado por client de máquina do tenant responde `409 SecureGate.Role.UsedByClients`.
- Fora de Development, o seed de referência ainda não roda sozinho — ver issue #34.

#### 0.14.0 — 2026-09-29

- **Adicionado** `CreateGroupRoleMapping`, `ListGroupRoleMappings` e `DeleteGroupRoleMapping` — `/api/v1/tenants/{tenantId}/entra/group-role-mappings`, escopo `securegate:admin`. Mapeia um grupo do diretório federado para um perfil do tenant (issue #28, ADR-0036); um grupo mapeia para exatamente um perfil. Exige federação habilitada; grupo já mapeado é `409`; perfil reservado (exceto o de operador) não é mapeável.
- **Primeira rodada da #28** — só o CRUD do mapeamento e o rastreio de origem (abaixo). A reconciliação automática (login federado + job periódico) fica para uma entrega seguinte.
- **Adicionado (aditivo)** `roleAssignments` em `UserDetailDto` e `origin`/`sourceGroupId` em `RoleMemberDto` — a origem de cada atribuição de perfil (`Manual` ou `Directory`). Hoje toda atribuição é `Manual`; o campo existe para quando a sincronização de grupo passar a criar atribuições `Directory`.
- **`RemoveUserRole` passa a poder responder `409`** quando a atribuição tiver origem `Directory` — recusa em vez de remover e deixar a sincronização desfazer em silêncio. Não afeta nenhuma atribuição hoje (nada cria `Directory` ainda), mas o contrato já reflete o comportamento futuro.

#### 0.13.0 — 2026-09-27

- **Adicionado** `ListEntraGroups` — `GET /api/v1/tenants/{tenantId}/entra/groups`, escopo `securegate:admin`. Lista os grupos do diretório federado (Microsoft Entra ID) de um tenant, para o admin escolher quais viram perfil (issue #27, ADR-0036). Só leitura — o mapeamento grupo→perfil é a #28, ainda não implementada.
- Paginação por **cursor** (`pageToken`), não por número de página: o Graph pagina por `@odata.nextLink`, e forçar isso em `PageRequest`/`PagedResult<T>` (offset-based) inventaria uma paginação que o Graph não tem. `pageToken` é opaco — só se devolve o valor recebido, nunca se interpreta.
- **Sem dependência nova**: nada de `Microsoft.Graph` nem `Microsoft.Identity.Client` — cliente HTTP próprio (token de aplicação via `client_credentials` + chamada REST), reaproveitando o `ClientId`/`ClientSecret` da app registration já configurada para o login federado (ADR-0026, seção `SecureGate:EntraId`).
- **Erros distintos e acionáveis**: tenant sem federação ou federação desabilitada → `409` ("nunca lista vazia"); Graph sem consentimento de aplicação (`Authorization_RequestDenied`) → `403`, com a orientação de pedir o consentimento ao admin do diretório do cliente; Graph indisponível → `503`. Termo de busca com caractere de controle ou `pageToken` fora do domínio do Graph (defesa contra SSRF) → `400`.

> **A app registration multi-tenant do adotante precisa de um pedido de permissão novo** (`GroupMember.Read.All`, de aplicação — distinto do consentimento delegado do login) para esta issue funcionar. Sem o consentimento, o endpoint responde `403` de forma clara, nunca lista vazia nem erro genérico.

#### 0.12.0 — 2026-09-27

- **Adicionado (aditivo)** `displayName` em `UserDto`, `UserDetailDto` e `RoleMemberDto`, e `displayName` opcional em `CreateUserRequest`. Nome de exibição da pessoa — identidade, não dado de produto (issue #30). Sem valor, vem nulo: nada muda para quem não usa.
- **Adicionado** `SetUserDisplayName` — `PUT /api/v1/tenants/{tenantId}/users/{userId}/display-name`, escopo `securegate:admin`. Define ou limpa (corpo vazio/nulo) o nome de exibição de um usuário do tenant.
- **Adicionado** tela `/conta/nome` no SecureGate: o dono edita o próprio nome, sem senha atual e sem encerrar sessões — ao contrário de e-mail e senha, nome de exibição não abre nem fecha acesso, é rótulo. Entra na auditoria mesmo assim (best-effort), porque é a operação que um admin usaria para trocar o nome de outra pessoa sem deixar rastro.
- **A claim `name` do token e do `/connect/userinfo` passa a usar o nome de exibição, com o e-mail como fallback quando a pessoa não definiu um.** É o mesmo valor de sempre para quem não usa o recurso — mudança de VALOR, não de forma: nenhum relying party que já lê `name` hoje perde o claim (o rótulo de ator na auditoria do secco-intranet, por exemplo, continua recebendo algo).
- Validação do nome: aparado, até 160 caracteres, sem caractere de controle (o valor viaja para o token e para a trilha — CR/LF forjaria uma segunda linha de log ou um segundo header).

#### 0.11.0 — 2026-09-23

- **Adicionado** `ResetUserTwoFactor` — `POST /api/v1/tenants/{tenantId}/users/{userId}/two-factor/reset`, escopo `securegate:admin`. Zera o cadastro do segundo fator de um usuário: apaga a chave do autenticador e os códigos de recuperação. **Não isenta ninguém** — a conta volta a "sem 2FA cadastrado" e, sendo de operador de instalação, o próximo login cai direto no cadastro. Idempotente (ADR-0034): conta sem 2FA responde `204` igual. Audita e avisa o dono por e-mail, porque é exatamente a operação que um administrador comprometido usaria para contornar o segundo fator de outra pessoa.
- **Adicionado** `twoFactorEnabled` no `UserDetailDto`, para a tela mostrar o estado e decidir se oferece o reset.

> **Exigência nova para o operador de instalação.** Contas com o papel `installation-operator` passam a precisar de segundo fator: sem cadastro, o `/connect/authorize` **não emite código de autorização** e leva a pessoa ao cadastro. Como o bloqueio acontece antes de o código sair, nenhum relying party muda — o AdminPortal inclusive. Para todo o resto, o 2FA é voluntário.

#### 0.10.0 — 2026-09-23

- **Adicionado** `RemoveUserExternalLogin` — `DELETE /api/v1/tenants/{tenantId}/users/{userId}/external-logins/{provider}`, escopo `securegate:admin`. Remove o vínculo da conta com um provedor externo (hoje, o Entra ID da ADR-0026). Idempotente de fato (ADR-0034): sem vínculo, responde `204` do mesmo jeito.
- **`409` quando a conta tem o login local desligado:** ali o vínculo é o único caminho de entrada, e removê-lo criaria uma conta órfã — existe, tem perfis, e ninguém entra nela. O caminho é ligar a senha local antes, o que dispara convite.
- **A operação não bloqueia acesso**, e a mensagem do endpoint diz isso: enquanto a pessoa seguir no diretório e a federação do tenant estiver ligada, o próximo login casa por e-mail e vincula de novo. Para barrar acesso, o que existe é desativar a conta ou desligar a federação do tenant.

> **Sem quebra nesta rodada.** A troca do próprio e-mail, que entrou junto (entrega C), vive apenas nas telas do SecureGate — `/conta/trocar-email` e `/conta/confirmar-email` — e não tem endpoint de API, pela mesma razão da ADR-0033: um endpoint público que aceita token e senha é convite a automação.

#### 0.9.0 — 2026-09-20

- **Quebrado** `CreateUser` perdeu o campo `password` e ganhou `localLogin` (ADR-0033). **O admin não define mais senha de ninguém**: a conta nasce sem hash e a pessoa escolhe a credencial por um link de convite. Com `localLogin: false`, a conta entra só pelo diretório corporativo (ADR-0026) — sem senha, sem convite e sem recuperação. Quem chamava com `password` para de compilar; a correção é remover o campo.
- **Adicionado** `UserDetailDto` ganhou `hasPassword` e `localLoginEnabled` — é por eles que uma tela decide entre "reenviar convite", "redefinir senha" ou nenhum dos dois.
- **Adicionado** três operações de credencial, todas sob `securegate:admin`: `ResendUserInvite`, `ResetUserPassword` (manda o link **e revoga as sessões na hora**) e `SetUserLocalLogin` (desligar **apaga a senha** e encerra as sessões).

> **Exigência nova de configuração:** o `Secco.SecureGate.Api` **não sobe fora de Development** sem `SecureGate:Email` e `SecureGate:PublicBaseUrl`. É consequência direta de o admin não poder mais definir senha — sem e-mail não há convite nem recuperação. A base pública nunca é derivada do header `Host` (ADR-0020).

#### 0.8.0 — 2026-09-17

- **Adicionado** `SecureGateSessionVersionResolver` e `AddSecureGateSessionVersionResolver()` (também com credenciais próprias); `AddSecureGatePermissionResolver()` passa a registrá-lo — produtos que já resolvem permissões ganham a verificação só atualizando o pacote.
- **Adicionado (aditivo)** `GetSessionVersionAsync` e `RevokeUserSessionsAsync`.
- **Mudança de comportamento do servidor que o adotante percebe:**
  - access token padrão de **5 minutos** (era 60). Cliente que não renova token perde acesso a cada 5 minutos; `SecureGate:Tokens:AccessTokenLifetimeMinutes` volta ao valor antigo;
  - desativar usuário e remover perfil **revogam** as sessões na hora (antes, só a próxima renovação era recusada);
  - `/connect/authorize` passa a exigir cookie com security stamp atual: após qualquer revogação, o navegador volta ao login.
- **Adoção no secco-intranet:** atualizar os pacotes e chamar `AddSecureGateSessionVersionResolver()` + `AddSeccoCookieSessionValidation(<esquema do cookie>)` — sem isso, um usuário revogado segue logado na Intranet até o cookie dela expirar. A Intranet não guarda token de usuário, então o access token de 5 minutos não a afeta.

#### 0.7.0 — 2026-09-17

- **Adicionado (aditivo)** gestão de perfis sobre o Identity (issue #26): `GetRoleAsync`, `DeleteRoleAsync`, `ListRoleMembersAsync` (paginado), `GetUserAsync` (situação, perfis, permissões efetivas e provedores de login externo — nunca o identificador do diretório), `AddUserRoleAsync` e `RemoveUserRoleAsync`, ambos idempotentes.
- **Adicionado (aditivo)** `UserDto.Status` (`Active`, `Deactivated`, `LockedOut`).
- **Novas recusas em operações existentes:** `CreateUserAsync` responde **400** (`SecureGate.User.RoleNotAssignable`) para perfis reservados que são identidades só de token; `DeactivateUserAsync` responde **409** quando deixaria a instalação sem operador ativo.
- **Mudança de comportamento do servidor:** a renovação de token passou a reaplicar o filtro de operador aos scopes. Um operador retirado do perfil `installation-operator` perde `securegate:admin` e volta a ter `tenant_id` na renovação seguinte — antes, seguia renovando `securegate:admin` indefinidamente.
- Nenhum método existente foi renomeado; o contrato não perdeu nenhuma operação.

#### 0.6.0 — 2026-09-14

- **Adicionado (aditivo)** `DeactivateUserAsync` e `ActivateUserAsync` — desativar um usuário impede novo login e **encerra a sessão já aberta** na próxima renovação de token; reativar devolve o acesso. Gated por `securegate:admin`; usuário de outro tenant na rota responde 404, como inexistente.
- **Mudança de comportamento do servidor que o adotante percebe:** renovação de token e troca do authorization code passam a recusar (`invalid_grant`) conta bloqueada, conta desativada e tenant desativado. Antes só o próximo login era barrado, e com a expiração deslizante do refresh token uma sessão em uso não terminava nunca. Quem trata falha de renovação mandando o usuário ao login não precisa mudar nada.
- `DeactivateTenantAsync` pode responder **409** para o tenant de plataforma, e `DeactivateUserAsync` **409** para a própria conta de quem chama: as duas operações trancariam o operador para fora sem caminho de volta pela API.
- Nenhum método existente foi renomeado; o contrato não perdeu nenhuma operação.

#### 0.5.0 — 2026-09-13

- **Adicionado (aditivo)** `GrantElevationAsync`, `GetElevationAsync` e `RevokeElevationAsync` — gestão da concessão de elevação por usuário (ADR-0031), gated por `securegate:admin`. A concessão é a autoridade que permite a um usuário de tenant de cliente trocar o próprio token por um token estreito de leitura de log cross-tenant.
- Usuário de outro tenant na rota responde **exatamente como usuário inexistente** (404), para a diferença de resposta não revelar quais usuários existem.
- Nenhum método existente foi renomeado; o contrato cresceu 211 linhas e não perdeu nenhuma.

#### 0.4.0 — 2026-09-10

- **Alterado** passa a depender de `Secco.SDK.ClientCredentials` em vez dos tipos que viviam no `Secco.SDK.AspNetCore`. Sem mudança de comportamento nem de API própria — e quem usa este pacote deixa de carregar Hangfire por tabela.

#### 0.3.0 — 2026-09-05

- **Adicionado** `ProvisionTenantDatabaseAsync` e `GetTenantDatabaseStatusAsync` — o provisionamento de banco de tenant da ADR-0028 e o painel de estado dos bancos.
- Mudança **aditiva**, sem renomear método existente. Os endpoints do SecureGate usam `.WithName(...)`, então o NSwag gera o nome do método a partir do `operationId` e não do path — nomes ficam estáveis quando um endpoint novo entra. É a diferença que faltou no LogStream, onde a ausência de `.WithName(...)` fez o `LogEntriesGETAsync` renumerar parâmetros na 0.2.0.

| Versão | Data |
|---|---|
| 0.2.1 | 2026-07-19 |
| 0.2.0 | 2026-07-19 |
| 0.1.0 | 2026-07-14 |

### Secco.SDK.RelyingParty

#### 0.2.2 — 2026-12-10

**Segurança, sem mudança de código.** O mesmo caso do `Secco.SDK.AspNetCore` 0.11.2 (CVE-2026-128145 (GHSA-jhxf-6qff-p2jg) e CVE-2026-136581 (GHSA-47j5-f64q-w7xc)). A 0.2.1 trazia o `Microsoft.Bcl.Cryptography` 10.0.2 pelo `Microsoft.IdentityModel` do OpenIdConnect. Agora o pacote declara a 10.0.16, e o `Microsoft.AspNetCore.Authentication.OpenIdConnect` vai a 10.0.16.

#### 0.2.1 — 2026-10-21

**Corrigido** — redirecionamento aberto na volta do desafio de reautenticação: a 0.2.0 conferia o caminho cru, e o navegador descarta tabulação e quebra de linha, então `/<TAB>/host` passava na conferência e virava `//host`. Agora a URL de volta é montada na forma escapada — a mesma que vai ao navegador — e recusa qualquer caractere de controle ou espaço, como o `IsLocalUrl` do ASP.NET Core. **Atualize a partir da 0.2.0.**

#### 0.2.0 — 2026-10-21

Autenticação recente e token trocado (issue #44, ADR-0050). Só acréscimos. Nada muda para quem só usa a custódia do token (0.1.0).

- **`policy.RequireSeccoRecentAuthentication(maxAge, requireMfa: true)`:** confere `auth_time` e `amr` do access token custodiado. Autenticação antiga ou desconhecida → desafio OIDC com `prompt=login` e `max_age`, voltando à mesma URL (só caminho local; `//host` volta à raiz). Recente sem `mfa` → `403`, sem novo desafio. Vale para MVC, Razor Pages e APIs mínimas.
- **`ISeccoExchangedTokenProvider.GetAsync(scope)`:** troca RFC 8693 do token da pessoa por um token curto do escopo pedido (`securegate:admin` para o operador designado, ADR-0049; `logstream` para a elevação, ADR-0031), guardado no cofre da sessão até vencer e preservado na renovação. Devolve emitido, recusado (genérico, de propósito) ou sem sessão.
- **`IHttpClientBuilder.AddSeccoExchangedToken(scope)`:** anexa o token trocado; sem ele, lança `SeccoReauthenticationRequiredException` — nunca segue com o token comum da pessoa.
- **`ISeccoUserAuthentication`:** instante e métodos da autenticação da sessão.
- Registre um `IAuthorizationMiddlewareResultHandler` próprio **antes** de `AddSeccoRelyingPartyTokens()`: o pacote o decora.

#### 0.1.0 — 2026-10-19

Primeira publicação (issue #38, ADR-0046). Custódia do token da pessoa para relying party (cookie + OIDC code/PKCE), extraída do AdminPortal.

- `AddSeccoRelyingPartyTokens()`: no login, access e refresh token vão para um **cofre no servidor** (`ISeccoUserSessionStore`, sobre `IDistributedCache`); o cookie leva só o id da sessão (`secco_session`). Cookie sem entrada no cofre é rejeitado. Os eventos que a aplicação já registrou são encadeados, não substituídos.
- `ISeccoUserTokenProvider`: access token válido da pessoa, **renovado sob demanda** perto do vencimento, com o refresh rotacionado substituindo o anterior; renovação recusada (sessão revogada, ADR-0032) apaga a sessão e leva a novo login. Expõe os **escopos concedidos**, lidos do próprio access token — um escopo retirado na renovação some, nunca é herdado do token anterior.
- `IHttpClientBuilder.AddSeccoUserToken()`: `DelegatingHandler` que anexa o Bearer da pessoa a qualquer `HttpClient` de produto (em aplicação com `HttpContext`; num circuito Blazor, use o provedor por chamada, como o AdminPortal).
- `ISeccoUserContext`: porta para a aplicação dizer quem é a pessoa e como mandá-la ao login (o AdminPortal usa a do Blazor).
- **AdminPortal migrado:** o cofre e a renovação próprios saíram. Sessões abertas antes da troca caem uma vez (a claim e a chave do cofre mudaram).

### Secco.SDK.ClientCredentials

#### 0.1.25 — 2026-12-10

Patch **sem mudança funcional**. Existe pela cadeia do MinVer (ADR-0011): o `Secco.SecureGate.Client` 0.27.1 sai deste commit e o referencia por `ProjectReference`. As dependências do .NET vão a 10.0.16, como no resto da plataforma.

#### 0.1.24 — 2026-12-03

Patch **sem mudança funcional**: o diff desde a 0.1.23 é vazio. Existe pela cadeia do MinVer (ADR-0011): o `Secco.SecureGate.Client` 0.27.0 sai deste commit e o referencia por `ProjectReference`.

#### 0.1.23 — 2026-11-18

Patch **sem mudança funcional**: o diff desde a 0.1.22 é vazio. Existe pela cadeia do MinVer (ADR-0011): o `Secco.SecureGate.Client` 0.26.0 sai deste commit e o referencia por `ProjectReference`.

#### 0.1.22 — 2026-11-17

Patch **sem mudança funcional**: o diff desde a 0.1.21 é vazio. Existe pela cadeia do MinVer (ADR-0011): o `Secco.SecureGate.Client` 0.25.0 sai deste commit e o referencia por `ProjectReference`.

#### 0.1.21 — 2026-11-02

Patch **sem mudança funcional**: o diff desde a 0.1.20 é vazio. Existe pela cadeia do MinVer (ADR-0011): o `Secco.LogStream.Client` 0.5.0 sai deste commit e o referencia por `ProjectReference`.

#### 0.1.20 — 2026-10-31

Patch **sem mudança funcional**: o diff desde a 0.1.19 é vazio. Existe pela cadeia do MinVer (ADR-0011): o `Secco.SecureGate.Client` 0.24.0 sai deste commit e o referencia por `ProjectReference`.

#### 0.1.19 — 2026-10-31

Patch **sem mudança funcional**: o diff desde a 0.1.18 é vazio. Existe pela cadeia do MinVer (ADR-0011): o `Secco.SecureGate.Client` 0.23.0 sai deste commit e o referencia por `ProjectReference`.

#### 0.1.18 — 2026-10-22

Patch **sem mudança funcional**: o diff desde a 0.1.17 é vazio. Existe pela cadeia do MinVer (ADR-0011): o `Secco.SecureGate.Client` 0.22.0 sai deste commit e o referencia por `ProjectReference`.

#### 0.1.17 — 2026-10-22

Patch **sem mudança funcional**: o diff desde a 0.1.16 é vazio. Existe pela cadeia do MinVer (ADR-0011): o `Secco.SecureGate.Client` 0.21.0 sai deste commit e o referencia por `ProjectReference`.

#### 0.1.16 — 2026-10-19

Patch **sem mudança funcional**: o diff desde a 0.1.15 é vazio. Existe pela cadeia do MinVer (ADR-0011): o `Secco.SecureGate.Client` 0.20.0 sai deste commit e o referencia por `ProjectReference`.

#### 0.1.15 — 2026-10-19

Patch **sem mudança funcional**: o diff desde a 0.1.14 é vazio. Existe pela cadeia do MinVer (ADR-0011): o `Secco.SecureGate.Client` 0.19.0 sai deste commit e o referencia por `ProjectReference`.

#### 0.1.14 — 2026-10-18

Patch **sem mudança funcional**: o diff desde a 0.1.13 é vazio. Existe pela cadeia do MinVer (ADR-0011): o `Secco.SecureGate.Client` 0.18.0 sai deste commit e o referencia por `ProjectReference`.

#### 0.1.13 — 2026-10-15

Patch **sem mudança funcional**: o diff desde a 0.1.12 é vazio. Existe pela cadeia do MinVer (ADR-0011) — o `Secco.SecureGate.Client` 0.17.0 sai deste commit e o referencia por `ProjectReference`.

#### 0.1.12 — 2026-10-11

Patch **sem mudança funcional**: o diff desde a 0.1.11 é vazio. Existe pela cadeia do MinVer (ADR-0011) — o `Secco.SecureGate.Client` 0.16.0 sai deste commit e o referencia por `ProjectReference`.

#### 0.1.11 — 2026-10-08

Patch **sem mudança de código**: o diff desde a 0.1.10 só sobe o piso das dependências de terceiros feito no `Directory.Packages.props` em 2026-10-07 (`Microsoft.*` 10.0.9 → 10.0.12). Existe pela cadeia do MinVer (ADR-0011) — o `Secco.SecureGate.Client` 0.15.0 sai deste commit e o referencia por `ProjectReference`.

#### 0.1.10 — 2026-09-29

Patch **sem mudança funcional**: o diff desde a 0.1.9 é vazio. Existe pela cadeia do MinVer (ADR-0011) — o `Secco.SecureGate.Client` 0.14.0 sai deste commit e o referencia por `ProjectReference`.

#### 0.1.9 — 2026-09-27

Patch **sem mudança funcional**: o diff desde a 0.1.8 é vazio. Existe pela cadeia do MinVer (ADR-0011) — o `Secco.SecureGate.Client` 0.13.0 sai deste commit e o referencia por `ProjectReference`.

#### 0.1.8 — 2026-09-27

Patch **sem mudança funcional**: o diff desde a 0.1.7 é vazio. Existe pela cadeia do MinVer (ADR-0011) — o `Secco.SecureGate.Client` 0.12.0 sai deste commit e o referencia por `ProjectReference`.

#### 0.1.7 — 2026-09-23

Patch **sem mudança funcional**: o diff desde a 0.1.6 é vazio. Existe pela cadeia do MinVer (ADR-0011) — o `Secco.SecureGate.Client` 0.11.0 sai deste commit e o referencia por `ProjectReference`.

#### 0.1.6 — 2026-09-23

Patch **sem mudança funcional**: o diff desde a 0.1.5 é vazio. Existe pela cadeia do MinVer (ADR-0011) — o `Secco.SecureGate.Client` 0.10.0 sai deste commit e o referencia por `ProjectReference`.

#### 0.1.5 — 2026-09-20

Patch **sem mudança funcional**: o diff desde a 0.1.4 é vazio. Existe pela cadeia do MinVer (ADR-0011) — o `Secco.SecureGate.Client` 0.9.0 sai deste commit e o referencia por `ProjectReference`.

#### 0.1.4 — 2026-09-17

Patch **sem mudança funcional**: o diff desde a 0.1.3 é vazio. Existe pela cadeia do MinVer (ADR-0011) — o `Secco.SecureGate.Client` 0.8.0 o referencia por `ProjectReference`.

#### 0.1.3 — 2026-09-17

Patch **sem mudança funcional**: o diff desde a 0.1.2 é vazio. Existe pela cadeia do MinVer — o `Secco.SecureGate.Client` 0.7.0 o referencia.

#### 0.1.2 — 2026-09-14

Patch **sem mudança funcional**: o diff desde a 0.1.1 é vazio. Existe pela cadeia do MinVer — o `Secco.SecureGate.Client` 0.6.0 o referencia.

#### 0.1.1 — 2026-09-13

Patch **sem mudança funcional**: o diff desde a 0.1.0 é vazio. Existe pela cadeia do MinVer — o `Secco.SecureGate.Client` 0.5.0 o referencia.

#### 0.1.0 — 2026-09-10

Primeira versão (issue #25). Client credentials do OAuth 2 para chamadas de máquina a máquina entre produtos: `SeccoClientCredentialsHandler`, `SeccoAccessTokenStore`, `SeccoClientCredentialsOptions` e a composição de DI.

- Os dois primeiros **saíram** do `Secco.SDK.AspNetCore`, que arrasta Hangfire.Core, Hangfire.SqlServer, Hangfire.AspNetCore e JwtBearer — peso que um client de produto, inclusive um worker de console que só quer disparar uma notificação, não deveria carregar. Este depende só de `Microsoft.Extensions.Http` e das abstrações de DI/Configuration.
- É a **segunda** promoção destas peças: o handler já havia subido do `Secco.SecureGate.Client` para o SDK pelo mesmo raciocínio, e as options ficaram para trás. Agora vieram junto.
- Options ligadas por seção com **fallback** para `Secco:SecureGate`, registradas como serviço **keyed** pela seção: dois clients no mesmo host usam seções diferentes, e um singleton comum faria o segundo herdar em silêncio as credenciais do primeiro.

### Secco.SDK.Logging

#### 0.2.1 — 2026-12-10

**Segurança, sem mudança de código.** O mesmo caso do `Secco.SDK.AspNetCore` 0.11.2 (CVE-2026-128145 (GHSA-jhxf-6qff-p2jg) e CVE-2026-136581 (GHSA-47j5-f64q-w7xc)). A 0.2.0 referenciava uma versão antiga do `Secco.SDK.AspNetCore`, que trazia o `Microsoft.Bcl.Cryptography` 10.0.2, e quem instalava só este pacote recebia a dependência vulnerável. Agora o pacote referencia o SDK 0.11.2 e declara `Microsoft.Bcl.Cryptography` 10.0.16.

#### 0.2.0 — 2026-09-10

- **Alterado** passa a depender de `Secco.SDK.ClientCredentials`. Sem mudança de comportamento nem de API própria.

#### 0.1.1 — 2026-09-06

- **Corrigido** a chamada de ingestão em lote acompanha a renomeação do `Secco.LogStream.Client` 0.3.0: `BatchAsync` → `CreateLogEntryBatchAsync` (issue #9).
- **Fecha a combinação quebrada do feed.** A 0.1.0 foi empacotada em `8cd8d55`, commit em que o client ainda era 0.2.0, então o IL publicado chamava um método que a 0.3.0 não tem mais. Instalar os dois pacotes na versão mais recente produzia `MissingMethodException` no despacho do lote — e o dispatcher captura tudo por design (ADR-0008: LogStream indisponível não derruba o produto), então o sintoma não era processo caído: era log que simplesmente não chegava, com a falha registrada só no logger local.

#### 0.1.0 — 2026-09-05

Primeira publicação. Entrega o `AddLogStream()` que a ADR-0008 prometia em 2026-07-04 e que nunca existira — o que havia era o `Secco.LogStream.Client` com `AddLogStreamClient()`, o client HTTP gerado, não o sink de `ILogger`.

- `ILoggerProvider` com fila local limitada (descarte contado, nunca bloqueia o request, nunca lança), lote por tenant e flush no encerramento.
- Enriquecimento automático de tenant, correlação, nome do serviço e categoria.
- Guarda anti-recursão por categoria: sem ela, o envio do lote pelo `HttpClient` geraria logs que provocariam outro envio, num laço que não converge.
- Log sem tenant vai para `Secco:LogStream:PlatformTenantId` quando configurado; sem ele, é descartado com contador — o LogStream é database-per-tenant e sem tenant não há destino (ADR-0005).

### Secco.SDK.Testing

#### 0.3.0 — 2026-12-10

Databases de teste sem `WebApplicationFactory` (ADR-0064). Versão menor: a mudança é aditiva, sem quebra.

- **Adicionado:** `SeccoTestSqlServer`, para teste que precisa de banco real sem subir a API, como migration aplicada do zero e concorrência ([issue #56](https://github.com/rafsecco/secco-platform/issues/56)). Tem `StartAsync()`, `GetConnectionStringFor(nome)`, `CreateDatabaseAsync(nome)` e `DisposeAsync()`. Usa o mesmo SQL Server da `SeccoApiFactory`: o container do processo ou o `SECCO_TEST_SQLSERVER`. Os databases levam sufixo próprio e são derrubados no dispose.
- **Mudado por dentro, sem efeito visível:** a `SeccoApiFactory` passa a usar o `SeccoTestSqlServer`, para os dois caminhos não divergirem.
- **Para quem contornava com uma subclasse de `SeccoApiFactory<Program>` cujo host nunca era construído:** troque-a pelo `SeccoTestSqlServer`. O tipo não implementa `IAsyncLifetime`: a fixture chama `StartAsync` na inicialização e `DisposeAsync` no fim.

#### 0.2.1 — 2026-12-10

**Segurança, sem mudança de código.** O mesmo caso do `Secco.SDK.AspNetCore` 0.11.2 (CVE-2026-128145 (GHSA-jhxf-6qff-p2jg) e CVE-2026-136581 (GHSA-47j5-f64q-w7xc)). A 0.2.0 trazia o `Microsoft.Bcl.Cryptography` 10.0.2 pelo JwtBearer. Agora o pacote declara a 10.0.16, e as dependências do .NET vão a 10.0.16.

#### 0.2.0 — 2026-12-03

Um SQL Server por processo de teste (ADR-0063).

- **Mudado:** a base sobe **um container de SQL Server por processo de teste**, em vez de um por factory. Com `IClassFixture`, isso era um por classe, e o número de servidores vivos crescia com os núcleos da máquina. Num Docker de ~10 GB, a suíte do `secco-intranet` (82 classes) entrava em colapso ([issue #55](https://github.com/rafsecco/secco-platform/issues/55)). A primeira factory sobe o container e as seguintes do mesmo processo o reusam. As tentativas de subida continuam três; se elas falharem, a falha vale para todas as factories do processo.
- **Mudado:** cada factory derruba os próprios databases ao encerrar, também sem `SECCO_TEST_SQLSERVER`. Antes isso só acontecia no modo externo, porque o container ia embora junto com a factory.
- **Sem mudança de API pública.** `SECCO_TEST_SQLSERVER` continua com precedência.
- **Ação para quem escreve teste:** objeto de servidor (login, credential) precisa de sufixo aleatório no nome, porque o servidor agora é dividido entre as classes. Configuração do servidor inteiro (`sp_configure`) não se altera em teste.
- **Para quem limitou o paralelismo** por causa do número de containers (ADR-0017 do `secco-intranet`): o limite pode sair.

#### 0.1.1 — 2026-10-11

- **Corrigido:** o container de SQL Server dos testes sobe com até 3 tentativas, cada uma com um container novo. O Resource Reaper (Ryuk) do Testcontainers às vezes some na largada quando vários projetos de teste sobem containers ao mesmo tempo, e a primeira suíte do processo caía inteira com "Could not find resource 'DockerContainer'".

#### 0.1.0 — 2026-08-30

Primeira versão. Base compartilhada das factories de teste de integração (ADR-0027), substituindo cinco cópias divergentes de `*ApiFactory`.

- `SeccoApiFactory<TProgram>` com `ConfigureWebHost` **selado** e extensão por hooks (`ConfigureTestConfiguration`, `ConfigureTestServices`, `OnInitializedAsync`) — selar é o que impede o drift de voltar por herança.
- `Audience` e `MigrateAsync` abstratos: esquecer vira erro de compilação, não teste vermelho no CI.
- Instância de SQL Server isolada por suíte, com override por `SECCO_TEST_SQLSERVER` para máquinas onde N containers saturam o Docker.
- Chave de assinatura **aleatória por instância** — nunca constante embutida (ADR-0020): num pacote publicado, uma chave fixa seria de conhecimento público.
- Nome de database validado por allowlist antes de `CREATE`/`DROP DATABASE`, que não aceitam parametrização.
- Marcado `DevelopmentDependency`: não flui transitivamente para quem referencia o produto.
- Depende de `Secco.SharedKernel` 0.3.3.

### Secco.NotificationHub.Client

#### 0.6.0 — 2026-09-10

- **Adicionado** `AddNotificationHubClient()` aceita client credentials, nos mesmos termos do `Secco.LogStream.Client` 0.4.0 (issue #25). `Scope` default: `notificationhub`.
- **Pré-requisito que saiu junto, do lado do SecureGate:** não existia scope mapeado para o resource `secco-notificationhub` que a API do produto valida, então nenhum token emitido seria aceito. O seed de referência passou a declará-lo.
- Passa a depender de `Secco.SDK.ClientCredentials`.

#### 0.5.0 — 2026-09-07

- **Adicionado (aditivo)** `ScheduledFor` em `DispatchNotificationRequest` e `DispatchNotificationBatchRequest` (issue #24). Ausente ou no passado: entrega imediata, o comportamento anterior.
- **Adicionado (aditivo)** `ScheduledFor` em `NotificationDto` e `InAppNotificationDto`, e os filtros `scheduledFrom`/`scheduledTo` em `SearchNotificationsAsync`.
- Nenhum método existente foi renomeado.

#### 0.4.0 — 2026-09-06

- **Adicionado** `SearchNotificationsAsync` — busca paginada de notificações com filtro por período, status, canal, origem e tipo (issue #23). Responde "como foi a entrega deste conjunto" numa chamada só; antes só existia `GetNotification` por id, e um lote de 500 destinos exigia 500 consultas.
- **Alterado (aditivo)** `NotificationDto` ganhou `Source` e `Type`, que passaram a ser persistidos na notificação — antes eram aceitos e validados na requisição e descartados na entidade de entrega.
- Nenhum método existente foi renomeado — segunda confirmação prática da correção da issue #9: com `operationId` fixo, endpoint novo entra sem tocar no nome de método de nenhum outro.
- Pacote **independente**: sem `ProjectReference` publicável, saiu com uma tag só, sem a cadeia do MinVer que a ADR-0011 impõe aos demais.

#### 0.3.0 — 2026-09-05

- **Adicionado** `DispatchNotificationBatchAsync` — despacho de um conteúdo para muitos destinos numa chamada só (issue #15).
- **Adicionado** `UpsertChannelConfigurationAsync`, `ListChannelConfigurationsAsync` e `DeleteChannelConfigurationAsync` — gestão do destino dos canais externos por tenant (issue #13, ADR-0029). O destino nunca vem no payload da notificação: é configuração de tenant, e é isso que impede o chamador de escolher para onde a plataforma faz POST.
- **Alterado (aditivo)** `NotificationDto` ganhou `Channel`, e `Recipient` passou a ser anulável — a entrega deixou de ser sempre de e-mail. O resultado de despacho ganhou `ExternalNotificationIds`.
- Nenhum método existente foi renomeado nas duas entregas. É a validação prática da correção da issue #9: com `operationId` fixo, endpoint novo entra sem mexer no nome de método de nenhum outro.

#### 0.2.0 — 2026-09-05

- **Alterado (quebra)** — mesma correção: `NotificationsPOSTAsync` → `CreateNotificationAsync`, `NotificationsGETAsync` → `GetNotificationAsync`, e os três de inbox in-app para `GetUnreadInAppNotificationsAsync`, `CountUnreadInAppNotificationsAsync` e `MarkInAppNotificationAsReadAsync`.
- Nenhum consumidor conhecido — o pacote 0.1.0 não é referenciado por nenhum produto nem pelo adotante.

#### 0.1.0 — 2026-08-30

Primeira versão. Client NSwag gerado do `openapi.json` versionado do NotificationHub (ADR-0006) — a única forma legítima de outro produto da plataforma falar com ele. Cobre o despacho multi-canal, a consulta de status e os endpoints de inbox in-app.

### Secco.Templates

#### 0.5.0 — 2026-11-26

- **Alterado** o produto gerado sai no molde de imagem da ADR-0062: verbo `healthcheck` como primeira instrução do `Program.cs`, `UseSeccoForwardedHeaders()` como primeiro middleware e Dockerfile com build no `BUILDPLATFORM`, usuário não-root, `HEALTHCHECK` e sem `appsettings.Development.json` (o compose do template passa `SECCO_INCLUDE_DEV_SETTINGS=true`).

#### 0.4.0 — 2026-10-11

- **Alterado** o produto gerado declara e publica o catálogo de permissões, com teste de completude (issue #33, ADR-0039).
- **Corrigido** o nome do produto em minúsculas (audience, bancos, serviço do compose, identificador do catálogo) não era renomeado no produto gerado.

#### 0.3.0 — 2026-10-10

- **Alterado** o produto gerado nasce com o verbo `migrate` e a migração do tenant no primeiro uso (issue #34, ADR-0038).

#### 0.2.0 — 2026-09-06

Alinha o pacote publicado ao template que o CI valida. O job `validate-template` instancia o template **a partir do fonte**, então a divergência do pacote não aparecia em lugar nenhum — e a ADR-0013 trata divergência entre template e padrão como defeito de prioridade alta. O que a 0.1.0 não tinha:

- `.WithName(...)` nos três endpoints do recurso Sample (issue #9) — sem ele, todo produto gerado nascia com o defeito de `operationId` que custou uma renomeação de client.
- Permissões (ADR-0021) nos endpoints do recurso Sample.
- `Secco.SDK.Testing` na suíte de testes gerada (ADR-0027) e a seleção de provider por receita (`SeccoDatabaseProviders`).
- `AddOptions<T>().BindConfiguration()` no lugar do `BindSection` apagado.
- Indentação com tab e as correções de build de imagem e compose.

| Versão | Data |
|---|---|
| 0.1.0 | 2026-07-14 |
