# Secco.NotificationHub

Canal único de notificações da Secco Platform (Fase 8): os demais produtos pedem "notifique este contato/usuário sobre Y" sem saber como o envio é feito, e decidem os canais por chamada. Nasceu do template `dotnet new secco-service` (ADR-0013) — 4 camadas (ADR-0002), `AddSeccoPlatform()` (ADR-0004), multi-tenancy database-per-tenant (ADR-0005), contrato OpenAPI versionado com client NSwag (ADR-0006), nomenclatura de banco por convention (ADR-0017), dois providers (ADR-0018) e testes (ADR-0012).

## O que está entregue

### v1 — Despacho multi-canal: e-mail + in-app (Fase 8 completa)

Escopo decidido: e-mail (assíncrono, com retry) e inbox in-app (gravação imediata) num único ponto de despacho — quem chama decide os `channels` por requisição; sem motor de templates (o chamador manda título/mensagem prontos); sem acoplamento ao SecureGate (o chamador resolve/informa `userId`/`recipient` diretamente — o Hub nunca busca contato de ninguém); `Source`/`Type` são texto livre, nunca um enum fechado — um produto novo que precise notificar algo não exige alterar o Hub; broker de mensageria continua adiado (ADR-0015 Camada 3, reservada para este produto, só abre com um caso real de multi-produtor/consumidor).

| Endpoint | Efeito |
|---|---|
| `POST /api/v1/notifications` | Despacha para 1+ canais (`email`, `in_app`) numa chamada só. Valida limites (ADR-0020) e formato do e-mail quando solicitado; devolve os IDs criados por canal. Scope `notifications:write` |
| `GET /api/v1/notifications/{id}` | Consulta o status de uma notificação por e-mail (`Pending`/`Sent`/`Failed` + motivo). Scope `notifications:read` |
| `GET /api/v1/in-app-notifications?userId=` | Lista o inbox **não lido** de um usuário, mais recentes primeiro. Scope `in-app-notifications:read` |
| `GET /api/v1/in-app-notifications/count?userId=` | Conta o inbox não lido — para o sino do header, sem a lista completa. Scope `in-app-notifications:read` |
| `POST /api/v1/in-app-notifications/{id}/read` | Marca um item como lido (idempotente). Scope `in-app-notifications:write` |

- **Canais externos de comunicação corporativa** (issue #13, **ADR-0029**): `teams` e `slack` entram como canais **nativos**, cada um com provider e tradução própria — Adaptive Card no Teams, Block Kit no Slack. O conjunto de canais **continua fechado**: canal novo exige provider no produto e ADR. Não existe canal `webhook` genérico e **a URL nunca vem no payload** — o consumidor pede um canal, o Hub resolve o destino a partir da configuração do tenant. O contrário seria um proxy HTTP dirigido pelo consumidor, SSRF por construção (ADR-0020).
  - **Teams via Workflows (Power Automate).** Não é escolha: os Office 365 Connectors foram desativados entre 18 e 22 de maio de 2026 e webhooks de connector deixaram de funcionar. **Requisito operacional:** a URL do Workflow pertence a uma pessoa e fica órfã se ela sair da organização — configure coproprietário. Mensagens aparecem com a identidade do Flow bot.
  - **Slack via incoming webhook de um Slack app.** A documentação oficial não marca como descontinuado; `chat.postMessage` só é recomendado para apagar, editar ou rotear dinamicamente — se isso virar necessidade, o caminho passa a ser bot token.
  - **Em lote, canal externo entrega uma vez, não N.** Uma publicação que alcança 500 pessoas por e-mail posta **uma** mensagem no canal da empresa.
- **Dois providers de e-mail** (issue #14, promovido ao `Secco.SDK.Email` na ADR-0033): `Smtp` (MailKit) é o default e atende instalação on-premise; `SendGrid` atende quem sobe em nuvem sem servidor SMTP. O que troca é **apenas** a implementação de `ISeccoEmailSender` — a porta já existia desde a Fase 8; job, retry e status são idênticos entre um e outro. Configuração pela metade falha no startup, não no primeiro envio.
- **Despacho em lote** (issue #15): `POST /api/v1/notifications/batch` leva **um conteúdo para muitos destinos** numa chamada só — o caso de uma publicação que precisa alcançar um público inteiro. Repetir título e mensagem por destinatário mandaria o mesmo texto centenas de vezes pela rede; conteúdo diferente por pessoa continua sendo o endpoint unitário. Validação é **tudo-ou-nada** e aponta a posição do destino inválido: gravar os válidos e reportar o resto deixaria o chamador sem saber o que repetir. As notificações vão ao banco numa ida só, mas o enfileiramento segue sendo um job por destino — é o que preserva o retry por notificação, e é a razão do teto `NotificationHub:Limits:MaxBatchDestinations` (default 500).
- **E-mail — assíncrono com retry** (ADR-0015 Camada 2): o SDK ganhou `IBackgroundJobScheduler`/`AddSeccoBackgroundJobs()` — Hangfire com storage SQL Server no **banco de plataforma** (nunca por tenant, seção `NotificationHub:BackgroundJobs`), `TenantJobRunner` restaura o tenant no escopo automaticamente antes do job rodar. `SendEmailJob` usa MailKit (SMTP) — `System.Net.Mail.SmtpClient` está obsoleto.
- **Falha e retry**: uma tentativa que falha marca `Failed` com o motivo (truncado) e relança a exceção — quem decide o retry é o Hangfire (`[AutomaticRetry(Attempts = 5)]`, fixado no runner do SDK). Uma tentativa seguinte bem-sucedida sobrescreve o status para `Sent`. **Simplificação consciente do v1**: enquanto há retry pendente, o status pode aparecer `Failed` transitoriamente em vez de "ainda tentando" — aceitável para o escopo atual, candidato a revisão se virar um problema real de UX.
- **In-app — síncrono**: a "entrega" é a própria escrita no banco do tenant, sem fila — não há Hangfire nem status de falha de entrega, só lido/não lido. Ciclo de vida deliberadamente separado do e-mail (entidade `InAppNotification` própria) — os dois nunca tiveram o mesmo formato de "sucesso/falha".
- **Conteúdo persistido**: e-mail grava destinatário/assunto/corpo; in-app grava título/mensagem/link (decisão consciente — o chamador já decidiu enviar esse conteúdo; sem isso, uma falha de e-mail não teria contexto para diagnóstico). O `GET` de e-mail não devolve assunto/corpo — só status.
- **Endereçamento**: `userId` (dono do item in-app) e `recipient` (e-mail) são campos independentes no mesmo request — o Hub nunca resolve um a partir do outro. Enviar para os dois canais numa chamada exige os dois.

## Configuração

| Seção | Uso |
|---|---|
| `NotificationHub:BackgroundJobs:ConnectionString` | Banco de PLATAFORMA do Hangfire — nunca o banco de um tenant. Credencial de runtime: leitura, escrita e `EXECUTE` |
| `NotificationHub:BackgroundJobs:MigrationConnectionString` | Opcional. Credencial dona do banco do Hangfire, usada só pelo `migrate` para instalar o schema da fila (ADR-0062). Sem ela, o `migrate` usa a `ConnectionString` |
| `NotificationHub:BackgroundJobs:VerifySchemaOnStartup` | Padrão `true`. Fora de Development, recusa subir sem o schema do Hangfire. A checagem é só de existência, porque o `Hangfire.SqlServer` 1.8.25 não expõe versão mínima. Existe para testes; não desligue |
| `NotificationHub:Email` | `Provider` (`Smtp` padrão / `SendGrid`), `FromAddress`/`FromName` sempre; `Host`/`Port`/`UseStartTls`/`Username`/`Password` para SMTP; `ApiKey` para SendGrid. **Validado no startup**: só o provider selecionado tem chaves exigidas |
| `NotificationHub:Channels` | `EncryptionKey` (base64 de 32 bytes), que cifra o destino de `teams` e `slack`: **obrigatória fora de Development e Testing**, e o serviço não sobe sem ela. `RetiredEncryptionKeys` só decifra, durante a troca da chave; o `migrate` recifra todos os tenants com a ativa, inclusive o que versões anteriores gravaram em claro. O destino em si não fica aqui: é **por tenant**, guardado cifrado (`secco-enc:v1:`) no banco do próprio tenant e gerido por `/api/v1/channel-configurations` (ADR-0029). Configuração por instalação foi descartada — numa instalação multi-tenant, destino compartilhado faria notificação de um tenant chegar ao canal de outro |
| `NotificationHub:Limits` | `MaxRecipientLength`/`MaxTitleLength`/`MaxMessageLength`/`MaxSourceLength`/`MaxTypeLength`/`MaxLinkLength` (ADR-0020) |
| `NotificationHub:Database` | Engine dos bancos de tenant (`SqlServer` padrão / `Postgres`, ADR-0018) |
| `Secco:SecureGate` | `BaseUrl`, `ClientId`, `ClientSecret` e `Product` (`notificationhub`). Com a seção, o NotificationHub lê do SecureGate o **catálogo de tenants** (escopo `catalog:notificationhub`) e as **permissões por perfil** (`authorization:read`), como o LogStream, e confere a versão de sessão (ADR-0005/0021/0032). Também publica o catálogo de permissões no `migrate` (`permissions:notificationhub`). Sem a seção (DEV e testes), valem `Secco:Tenancy:Tenants` e `Secco:Authorization:Roles` |

### Paridade de banco (8.3, ADR-0018)

PostgreSQL como segundo provider **do banco de tenant** — migrations do assembly próprio (`Secco.NotificationHub.Migrations.Postgres`), schema idêntico (minúsculo, sem aspas), cobrindo `tb_notifications` e `tb_in_app_notifications`. O Hangfire (banco de **plataforma**) é **SQL-Server-only no v1**: é infraestrutura de fila, não dado de tenant, e não é alvo da paridade de provider da ADR-0018 — mudar isso exigiria o pacote `Hangfire.PostgreSql`, fora do escopo atual.

### Ambiente de desenvolvimento

O `docker-compose.yml` da **raiz** do monorepo: SQL Server (bancos de tenant + plataforma do
Hangfire, criado por um serviço `sqlserver-init` — diferente do EF, o Hangfire não cria o banco
sozinho) + MailHog (SMTP fake local, `localhost:8025` para ver os e-mails "enviados"). Ambos
sobem com `docker compose up -d`, sem nenhuma API junto — é o que o F5 do VS Code precisa.

Para subir a API também em container: `docker compose --profile notificationhub up -d --build`
(`http://localhost:4103`). Rodando pelo `dotnet run`/F5, a API atende em `https://localhost:4003`.

## Testes

`tests/NotificationHub/Secco.NotificationHub.Tests` (ADR-0012): Testcontainers reais (SQL Server) para os bancos de tenant **e** para o banco de plataforma do Hangfire — o job de envio é processado de verdade pelo Hangfire; só o SMTP é substituído por um fake (sem servidor de e-mail real em teste). Cobre: despacho para 1, 2 e nenhum canal, envio de e-mail bem-sucedido (`Pending` → `Sent`), falha marcada com motivo, listagem/contagem/leitura do inbox in-app, isolamento entre tenants (e-mail e in-app), validação de entrada, autorização por permissão, paridade PostgreSQL (migrations + repositório das duas entidades, sem WebApplicationFactory — o Hangfire não entra nessa suíte). `TenantJobRunner` também tem teste isolado no SDK (`Secco.SDK.AspNetCore.Tests`).

**Achado de teste**: múltiplas instâncias de `WebApplicationFactory` com Hangfire no mesmo processo de teste quebram — `Hangfire.Logging.LogProvider` é um bridge de log **estático por processo**; quando a primeira factory é descartada, qualquer uso posterior do Hangfire (por outra factory) lança `ObjectDisposedException` no `LoggerFactory` capturado. Resolvido com uma `ICollectionFixture` compartilhada entre as classes de teste do produto (uma única factory para todo o assembly).

## Backlog do produto

- 3º canal (push/SMS/webhook) — só quando houver demanda real de mais um canal.
- Motor de templates — só se 2+ produtos repetirem a mesma necessidade (critério do SharedKernel aplicado ao produto).
