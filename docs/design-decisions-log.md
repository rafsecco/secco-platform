# Secco Platform — Perguntas de design e respostas

> **Este arquivo é histórico de processo, não fonte da verdade.** As
> decisões vinculantes estão nas ADRs (`docs/adr/secco-platform-adrs.md`).
> Uma opção não escolhida aqui não está "reprovada" — pode ter sido só
> menor prioridade no momento; reavaliar é legítimo, mas via ADR nova
> se a mudança for adotada.

> Arquivo **versionado no repositório, porém não normativo** — serve para consultar
> contexto e alternativas descartadas, nunca para contradizer uma ADR.
> Cada bloco é uma pergunta feita via AskUserQuestion, com TODAS as opções
> apresentadas (label + descrição) e a resposta escolhida marcada com **✓**.

Total de rodadas de perguntas: 36

---

## Rodada 1

### 1. [Tipo base] Result e Result<T> devem ser classes ou readonly structs?

**Resposta:** Classes (Recomendado)

Opções apresentadas:

- **Classes (Recomendado)** ✓ **ESCOLHIDA**
  - Result<T> : Result permite APIs que tratam ambos uniformemente. Sem o perigo de default(Result<T>) — um struct zerado seria um 'sucesso com valor null', estado inválido silencioso. Custo de alocação é irrelevante no fluxo de request.
- **Readonly structs**
  - Zero alocação, mas sem herança (Result<T> não é Result), e default(Result<T>) cria estado inválido que precisa de guardas extras. FluentResults/CSharpFunctionalExtensions usam classes pelo mesmo motivo.

### 2. [Multi-erro] Como representar múltiplos erros (ex.: validação de comando com 3 campos inválidos)?

**Resposta:** ValidationError agregado (Recomendado)

Opções apresentadas:

- **ValidationError agregado (Recomendado)** ✓ **ESCOLHIDA**
  - Result carrega sempre UM Error; validação usa um subtipo ValidationError que agrega Error[]. API principal fica simples, SDK detecta o subtipo e expande no ProblemDetails (campo errors). Extensível sem breaking change.
- **Result carrega Error[]**
  - Todo Result tem lista de erros (estilo FluentResults). Mais uniforme, porém 99% dos failures têm 1 erro — toda a API paga a complexidade da coleção (qual é 'o' erro para mapear status HTTP?).
- **Só erro único por ora**
  - Adiar multi-erro até a validação existir de fato (FluentValidation entra na Application, Fase 4). Risco: adicionar depois pode forçar breaking change se o shape escolhido divergir.

### 3. [API funcional] Qual superfície funcional o Result deve ter já na v0.1?

**Resposta:** Match + Map + Bind (Recomendado)

Opções apresentadas:

- **Match + Map + Bind (Recomendado)** ✓ **ESCOLHIDA**
  - O trio essencial: Match (consumir na borda — é o que ToHttpResult() do SDK usará), Map (transformar valor), Bind (encadear operações que retornam Result). Adicionar métodos depois é barato; remover é breaking. Inclui variantes async (BindAsync/MapAsync) já que handlers são async.
- **Apenas Match**
  - Superfície mínima: só o consumo na borda. Encadeamento fica em if (result.IsFailure) return ... imperativo, como no exemplo da skill. Menos a aprender; Map/Bind entram quando houver demanda real.
- **Railway completo**
  - Match/Map/Bind/Tap/TapError/Ensure/Combine + async de tudo. Máxima expressividade, mas superfície grande para estabilizar na v0.1 (ADR-0003 exige interface estável) e curva de aprendizado maior para quem entrar no time.

### 4. [Implícitas] Ter conversões implícitas T → Result<T> e Error → Result<T>?

**Resposta:** Ambas (Recomendado)

Opções apresentadas:

- **Ambas (Recomendado)** ✓ **ESCOLHIDA**
  - Handlers ficam limpos: 'return dto;' e 'return PlatformErrors.Tenant.NotResolved;' compilam direto. Padrão consolidado (CSharpFunctionalExtensions, ErrorOr). Caso T seja Error, a ambiguidade é teórica — nunca retornamos Error como valor de sucesso.
- **Só T → Result<T>**
  - Sucesso implícito, falha sempre explícita via Result.Failure<T>(err). Argumento: falha explícita chama atenção no code review; sucesso é o caminho comum e merece a conveniência.
- **Nenhuma**
  - Tudo explícito via factories. Máxima clareza, mais verboso. É o estilo do exemplo atual da skill (Result.Success(dto)).

---

## Rodada 2

### 5. [ApiResponse] O que fazer com o ApiResponse<T> nesta fase?

**Resposta:** Adiar para a Fase 3 (Recomendado)

Opções apresentadas:

- **Adiar para a Fase 3 (Recomendado)** ✓ **ESCOLHIDA**
  - Há uma tensão: a skill manda erros saírem como ProblemDetails (RFC 9457), e os clients NSwag já tipam sucesso/falha — um envelope { success, data, error } duplicaria isso. Pela ADR-0003, tipo sem 2+ consumidores reais e sem shape estável não entra no kernel. O shape correto vai emergir quando o ToHttpResult() do SDK e o primeiro client existirem. Roadmap ganha nota explicando o adiamento.
- **Envelope completo agora**
  - Toda resposta embrulhada em { isSuccess, data, error, correlationId }. Uniformiza consumo, mas conflita com ProblemDetails (erro 4xx viajaria em dois formatos) e fixa um shape de wire antes de existir consumidor — arriscado para um tipo que a ADR-0003 exige estável.
- **Envelope leve só de sucesso**
  - ApiResponse<T> = { data, correlationId } apenas em respostas 2xx; erros seguem ProblemDetails puro. Sem duplicação de formato de erro, mas ainda fixa wire shape sem consumidor e quebra a simetria com PagedResult<T> (que já é seu próprio envelope).

### 6. [PageRequest] O PageRequest deve carregar ordenação/busca ou só paginação?

**Resposta:** Só Page + Size (Recomendado)

Opções apresentadas:

- **Só Page + Size (Recomendado)** ✓ **ESCOLHIDA**
  - Kernel mínimo e estável: paginação é universal; ordenação e busca variam por recurso (campos permitidos, direção, full-text) e são política do produto. Cada API declara seus próprios parâmetros de sort/search por endpoint. Adicionar depois é aditivo (não-breaking); remover seria breaking.
- **Incluir SortBy + SortDirection**
  - PageRequest ganha SortBy (string) e SortDirection (enum Asc/Desc). Conveniente, mas o kernel passa a carregar um contrato de ordenação que cada produto valida de um jeito (whitelist de campos), e string livre de sort no tipo compartilhado convida a inconsistência.
- **Incluir também Search**
  - Page, Size, SortBy, Direction e Search (termo livre). Máxima conveniência para CRUDs, porém semântica de busca é a mais variável de todas (quais campos? like? full-text?) — quase certamente instável demais para a ADR-0003.

---

## Rodada 3

### 7. [ID] Qual a estratégia de ID do BaseEntity?

**Resposta:** Guid v7 no construtor (Recomendado)

Opções apresentadas:

- **Guid v7 no construtor (Recomendado)** ✓ **ESCOLHIDA**
  - BaseEntity fixa Id como Guid gerado com Guid.CreateVersion7() (BCL pura): sequencial no tempo, não fragmenta índice clusterizado no SQL Server (ADR-0018), não exige coordenação entre bancos de tenant (ADR-0005) e permite gerar o ID antes do INSERT. Simples e uniforme em toda a plataforma.
- **BaseEntity<TId> genérico**
  - Cada produto escolhe o tipo do ID (Guid, int, long, strongly-typed ID). Máxima flexibilidade, porém mais cerimônia em todo uso (BaseEntity<Guid> por toda parte), e a plataforma perde a uniformidade 'todo ID é Guid v7' que simplifica SDK, clients e migrations.
- **Identity do banco (int/long)**
  - ID gerado pelo banco no INSERT. Familiar, mas o ID só existe após persistir (complica eventos de domínio e criação em lote), vaza contagem de registros e exige cuidado extra em cenários multi-banco (ADR-0005).

### 8. [Eventos] Eventos de domínio entram no BaseEntity agora?

**Resposta:** Sim, agora (Recomendado)

Opções apresentadas:

- **Sim, agora (Recomendado)** ✓ **ESCOLHIDA**
  - IDomainEvent (marcador) + coleção na BaseEntity com Raise/ClearDomainEvents. É BCL pura, a ADR-0002 já prevê 'eventos de domínio' na camada Domain, e adicionar depois na classe base de TODAS as entidades seria mudança invasiva. O despacho (quem publica os eventos) fica fora do kernel — é papel da Infrastructure/SDK.
- **Adiar para quando houver consumidor**
  - Aplica o critério estrito da ADR-0003 (2+ produtos usando): LogStream pode não precisar de eventos na migração. Risco: quando precisar, mexer no BaseEntity já adotado é mudança sensível; e a lista privada não é breaking para quem não usa.

### 9. [Auditoria] Qual o shape do AuditableEntity?

**Resposta:** 4 campos + ISoftDeletable à parte (Recomendado)

Opções apresentadas:

- **4 campos + ISoftDeletable à parte (Recomendado)** ✓ **ESCOLHIDA**
  - AuditableEntity = CreatedAt/CreatedBy/UpdatedAt/UpdatedBy (DateTimeOffset + string? do claim sub). Soft delete vira interface ISoftDeletable separada — nem toda entidade auditável é soft-deletable; quem precisar implementa e o SDK aplica query filter global. Preenchimento via interceptor do EF no SDK (Fase 3), nunca à mão.
- **Tudo no AuditableEntity**
  - Os 4 campos de auditoria + IsDeleted/DeletedAt/DeletedBy direto na classe. Menos tipos, porém toda entidade auditável carrega colunas de soft delete mesmo quando exclusão é física — colunas mortas no schema.
- **Interfaces segregadas**
  - ICreatedAuditable, IUpdatedAuditable, ISoftDeletable — cada entidade compõe o que precisa; AuditableEntity vira só a combinação das duas primeiras. Máxima granularidade, mas mais tipos no kernel e o interceptor do SDK precisa checar N interfaces.

### 10. [Exceções] Quais exceções base entram no kernel?

**Resposta:** Raiz + DomainInvariantException (Recomendado)

Opções apresentadas:

- **Raiz + DomainInvariantException (Recomendado)** ✓ **ESCOLHIDA**
  - SeccoException (abstrata, raiz de tudo que a plataforma lança) + DomainInvariantException para violação de invariante de domínio — que é bug do chamador, não erro de negócio (esses usam Result<T>, ADR-0004). Guardas de entidade lançam a segunda com mensagem clara. Superfície mínima e coerente com o Result pattern.
- **Só a raiz SeccoException**
  - Apenas a exceção abstrata raiz; invariantes de domínio lançam InvalidOperationException/ArgumentException da BCL. Menos um tipo, mas perde-se a distinção 'invariante de domínio violada' em logs e handlers globais.
- **Hierarquia rica**
  - Raiz + NotFoundException, ConflictException, ValidationException etc. Anti-padrão aqui: essas categorias são erros de NEGÓCIO e já viajam via Result<T>/ErrorType (ADR-0004) — a hierarquia convidaria a usar exceção para fluxo.

---

## Rodada 4

### 11. [Mecanismo] Como o correlation id deve ser carregado durante a requisição e exposto ao código do produto?

**Resposta:** ICorrelationContext próprio (Recomendado)

Opções apresentadas:

- **ICorrelationContext próprio (Recomendado)** ✓ **ESCOLHIDA**
  - Interface simples do SDK (AsyncLocal por baixo) só com CorrelationId. Independente do OpenTelemetry: o X-Correlation-Id é um identificador de negocio/suporte ao cliente (aparece em log, em ticket, no header de resposta), enquanto o TraceId do OTel é formato W3C de 32 hex para tracing distribuido - misturar os dois amarra a API publica do SDK a decisões de tracing. AddLogStream() (ADR-0008) le os dois e enriquece o log com ambos.
- **Usar Activity.Current (OTel) direto**
  - Sem tipo novo: correlation id = TraceId da Activity atual (System.Diagnostics.DiagnosticSource). Evita duplicar conceito de 'requisição atual', mas expõe formato W3C (32 hex, ex. 4bf92f3577b34da6a3ce929d0e0e4736) num header pensado para ser lido por humanos/suporte, e acopla o contrato do SDK ao provider de tracing.
- **Ambos: contexto próprio + tag na Activity**
  - ICorrelationContext para o valor de negocio, e o middleware tambem grava Activity.Current?.SetTag("correlation_id", ...) para o id aparecer correlacionado no trace do OTel. Mais completo, porem mais superficie para estabilizar na v0.1 do SDK.

### 12. [Confiança] Um X-Correlation-Id vindo de fora (cliente externo, outro serviço) deve ser aceito?

**Resposta:** Aceitar só se formato válido, senão gerar (Recomendado)

Opções apresentadas:

- **Aceitar só se formato válido, senão gerar (Recomendado)** ✓ **ESCOLHIDA**
  - ADR-0020: nunca propagar input externo sem validar formato/tamanho. Se o header existir e for um Guid valido (ou o formato escolhido na proxima pergunta), reaproveita - preserva correlacao ponta-a-ponta vinda de um API Gateway ou de outro produto Secco. Se ausente ou invalido (forjado, string gigante, cheio de caracteres de controle para log forging), gera um novo silenciosamente. Nunca lança - so decide gerar ou nao.
- **Sempre gerar no servidor**
  - Ignora qualquer X-Correlation-Id de entrada; o SDK sempre gera um novo por requisição. Elimina de vez o vetor de log forging/spoofing (ADR-0020), mas quebra correlação ponta-a-ponta atraves de um API Gateway ou de chamadas entre produtos Secco que já geram o header.
- **Aceitar qualquer valor não vazio (sanitizado)**
  - Aceita a string recebida desde que nao vazia e dentro de um tamanho maximo, removendo caracteres de controle (defesa contra log forging). Maxima flexibilidade com gateways que usam formatos proprios (nao-Guid), porem abre opçao de qualquer client injetar valores arbitrarios nos logs (ainda que sanitizados).

### 13. [Formato] Qual o tipo/formato do correlation id?

**Resposta:** Guid v7 (Recomendado)

Opções apresentadas:

- **Guid v7 (Recomendado)** ✓ **ESCOLHIDA**
  - Mesmo padrão do Guid.CreateVersion7() já usado em BaseEntity - consistencia na plataforma, ordenavel no tempo (util para debugging cronologico em logs), parse trivial e validação de formato de entrada vira so Guid.TryParse. ICorrelationContext.CorrelationId fica string (representação em texto no header/log), mas a geração interna usa Guid.
- **String opaca livre**
  - Qualquer string e aceita/gerada (ex.: prefixo + timestamp + random, ou apenas Guid v4). Maxima flexibilidade para interoperar com gateways que usam formatos proprios, mas perde a validação de formato simples do Guid.TryParse e a consistencia com o padrao de ID ja adotado no kernel.

### 14. [Escopo] Qual o escopo deste incremento de AddSeccoCorrelation()?

**Resposta:** Middleware + contexto + header de resposta (Recomendado)

Opções apresentadas:

- **Middleware + contexto + header de resposta (Recomendado)** ✓ **ESCOLHIDA**
  - Fecha o ciclo dentro de uma unica API: le/gera o id, populate o ICorrelationContext, devolve o mesmo id no header de resposta. Propagação para chamadas SAINTES (DelegatingHandler nos clients NSwag) fica para quando o primeiro Secco.<Produto>.Client existir (Fase 4) - hoje nao ha client para injetar o handler, e enriquecimento de log fica para AddLogStream() (ADR-0008), tarefa separada.
- **Incluir também DelegatingHandler outbound**
  - Alem do middleware, ja entrega um DelegatingHandler generico que qualquer HttpClient registrado via DI (incluindo os futuros clients NSwag) pode usar para propagar o X-Correlation-Id automaticamente. Mais completo agora, mas adianta uma peça que so tem consumidor real na Fase 4 (ADR-0006) - risco de deixar codigo nao exercitado por testes de integração reais.

---

## Rodada 5

### 15. [Precedência] Quando a requisição traz claim tenant_id E header X-Tenant-Id, qual a regra de precedência e conflito?

**Resposta:** Claim vence; conflito rejeita (Recomendado)

Opções apresentadas:

- **Claim vence; conflito rejeita (Recomendado)** ✓ **ESCOLHIDA**
  - Claim é a fonte primária (ADR-0005): vem assinada pelo SecureGate, é inviolável. Header só é considerado quando NÃO há claim (ex.: chamada serviço-a-serviço com client credentials sem tenant fixo). Se ambos existem e divergem, a requisição é rejeitada (400) — divergência é ou bug ou tentativa de cross-tenant (ADR-0020); nunca escolher silenciosamente.
- **Claim vence; header ignorado**
  - Com claim presente, o header é simplesmente descartado, sem conflito possível. Mais tolerante (um gateway que ecoa headers errados não quebra nada), porém mascara bugs de propagação e silencia um sinal de segurança útil — a divergência nunca é detectada nem logada.
- **Header só em modo interno explícito**
  - Header X-Tenant-Id só é considerado se o produto ativar TenancyOptions.AllowHeaderResolution = true (default false). APIs públicas ficam imunes a spoofing por configuração default; serviços internos ativam conscientemente. Mais seguro por default, porém mais um knob de configuração para acertar.

### 16. [Não resolvido] O que acontece quando nenhuma fonte resolve o tenant?

**Resposta:** Middleware não bloqueia; factory falha (Recomendado)

Opções apresentadas:

- **Middleware não bloqueia; factory falha (Recomendado)** ✓ **ESCOLHIDA**
  - O middleware apenas popula (ou não) o ITenantContext e segue — endpoints públicos, health checks (/health/live não tem tenant!) e o próprio SecureGate funcionam sem tenant. O isolamento é garantido onde importa: ITenantConnectionFactory lança exceção se invocada sem tenant resolvido — acesso a dados sem tenant é impossível por construção, e casos de uso podem retornar Result.Failure(PlatformErrors.Tenant.NotResolved) antes disso.
- **Middleware exige tenant, com rotas opt-out**
  - Requisição sem tenant é rejeitada (401/400) já no middleware, exceto em rotas explicitamente excluídas (/health, /openapi...). Falha mais cedo e mais visível, porém exige manter lista de exceções correta em cada produto — e um esquecimento derruba health check em produção (probe do orquestrador reinicia o serviço em loop).
- **Configurável (strict opcional)**
  - Default não-bloqueante (opção 1) + TenancyOptions.RequireTenant = true para produtos 100% multi-tenant que preferem falhar cedo. Flexível, mas duas semânticas para testar e documentar já na v0.1.

### 17. [Catálogo] De onde vêm as connection strings dos tenants nesta fase (o catálogo do AdminPortal só existe na Fase 7)?

**Resposta:** ITenantCatalog + IConfiguration default (Recomendado)

Opções apresentadas:

- **ITenantCatalog + IConfiguration default (Recomendado)** ✓ **ESCOLHIDA**
  - O SDK define a abstração ITenantCatalog e entrega UMA implementação inicial que lê de IConfiguration (seção Secco:Tenancy:Tenants). Suficiente para LogStream na Fase 4 e para testes; funciona com appsettings, env vars, Azure Key Vault etc. O catálogo SQL gerenciado pelo AdminPortal chega como outra implementação da MESMA interface, sem breaking change. Contrato assíncrono (ValueTask) já preparado para I/O.
- **Já nascer com catálogo em SQL Server**
  - Implementar agora a tabela de catálogo no banco de plataforma (tb_tenants) + cache. Anteciparía a forma final (ADR-0005 fala em catálogo central), porém cria schema de plataforma antes do AdminPortal que o gerencia, sem consumidor real — e adiciona dependência de banco ao SDK na primeira feature de tenancy.
- **Só a interface, sem implementação**
  - SDK define ITenantCatalog e cada produto implementa como quiser. Kernel de contrato mínimo, porém viola o espírito da ADR-0004 (cross-cutting pronto para uso) — todo produto reimplementaria a leitura de configuração, divergindo no formato.

### 18. [Factory] Qual o contrato do ITenantConnectionFactory?

**Resposta:** Connection string (Recomendado)

Opções apresentadas:

- **Connection string (Recomendado)** ✓ **ESCOLHIDA**
  - É literalmente o que a ADR-0005 especifica ('resolve a connection string do tenant'). Agnóstico de provider (ADR-0018: SQL Server E PostgreSQL) — quem cria a conexão/DbContext é a Infrastructure do produto ou o futuro Secco.SDK.EntityFrameworkCore, cada um com seu provider. Superfície mínima para a v0.1.
- **DbConnection aberta**
  - Factory devolve a conexão pronta (DbConnection). Produto nunca vê a connection string (menor risco de vazamento em log), porém o SDK precisa conhecer o provider para instanciar SqlConnection vs NpgsqlConnection — puxa dependência de driver para o SDK base e complica a matriz da ADR-0018.
- **Ambos os métodos**
  - GetConnectionStringAsync + OpenConnectionAsync na mesma interface. Conveniente, mas herda a dependência de drivers do SDK e dobra a superfície a estabilizar; o método de conexão pode entrar depois de forma aditiva quando o Secco.SDK.EntityFrameworkCore existir.

---

## Rodada 6

### 19. [Formato] Qual o formato da resposta dos endpoints de health?

**Resposta:** Live mínimo; ready JSON sem detalhes sensíveis (Recomendado)

Opções apresentadas:

- **Live mínimo; ready JSON sem detalhes sensíveis (Recomendado)** ✓ **ESCOLHIDA**
  - /health/live responde texto puro (Healthy/Unhealthy) — probe de orquestrador só olha status code. /health/ready responde JSON com nome, status e duração de cada check, mas SEM descrições de erro nem exceções (ADR-0020: connection string em mensagem de SqlException vazaria para quem alcançar o endpoint). Diagnóstico detalhado fica nos logs, correlacionado.
- **Ambos mínimos (só status code)**
  - Os dois endpoints respondem texto puro do writer default. Zero superfície de vazamento e zero código de writer, porém operadores perdem o 'qual check falhou?' sem ir aos logs — e o AdminPortal (Fase 7) não teria dado estruturado para exibir.
- **JSON completo com descrições**
  - JSON inclui description e mensagem de exceção de cada check. Máximo diagnóstico direto no endpoint, mas mensagens de exceção frequentemente carregam hostnames, connection strings e paths internos — exatamente o vazamento que a ADR-0020 proíbe em endpoint sem autenticação.

### 20. [Live vs ready] Qual a semântica de live vs ready — quais checks rodam em cada endpoint?

**Resposta:** Live sem checks; ready roda todos (Recomendado)

Opções apresentadas:

- **Live sem checks; ready roda todos (Recomendado)** ✓ **ESCOLHIDA**
  - /health/live com Predicate false: não executa nenhum check — se o processo responde HTTP, está vivo; é o contrato de liveness do Kubernetes (falhou = restart, e reiniciar não conserta um SQL fora do ar). /health/ready executa todos os checks registrados pelo produto — dependencia caída = sai do load balancer, sem restart. Convenção simples, sem tags para errar.
- **Seleção por tags**
  - Checks com tag 'live' rodam no liveness; todos rodam no readiness. Permite liveness custom (ex.: detectar deadlock interno), porém introduz convenção de tag que cada produto precisa conhecer — e um check de dependência externa taggeado errado vira restart-loop em produção.

---

## Rodada 7

### 21. [Pipeline] Usamos o pipeline padrão da Microsoft (AddStandardResilienceHandler) ou definimos um pipeline Secco próprio?

**Resposta:** Standard handler da Microsoft (Recomendado)

Opções apresentadas:

- **Standard handler da Microsoft (Recomendado)** ✓ **ESCOLHIDA**
  - O AddStandardResilienceHandler encadeia rate limiter → timeout total (30s) → retry exponencial com jitter (3 tentativas) → circuit breaker → timeout por tentativa (10s) — valores mantidos e evoluídos pela Microsoft com telemetria integrada. O SDK expõe um delegate para o produto ajustar opções; só sobrescrevemos o que a próxima pergunta decidir (idempotência). Menos código nosso para manter.
- **Pipeline Secco customizado**
  - Montar o pipeline peça a peça (ResiliencePipelineBuilder) com valores escolhidos por nós. Controle total e valores 'da casa', porém viramos mantenedores de decisões que a Microsoft já toma bem (jitter, ordem das estratégias, telemetria) — custo permanente sem ganho claro na v0.1.

### 22. [Escopo] A resiliência é aplicada globalmente a todo HttpClient ou por client (opt-in)?

**Resposta:** Global via defaults (Recomendado)

Opções apresentadas:

- **Global via defaults (Recomendado)** ✓ **ESCOLHIDA**
  - AddSeccoResilience() usa ConfigureHttpClientDefaults: TODO HttpClient registrado via AddHttpClient ganha o pipeline automaticamente — inclusive os futuros clients NSwag da Fase 4, sem código extra. É o espírito da ADR-0004 (comportamento idêntico sem opt-in por produto). Quem precisar de exceção (ex.: client de streaming sem timeout de 30s) ajusta individualmente por cima.
- **Por client, opt-in**
  - Extensão sobre IHttpClientBuilder (AddSeccoResilience() encadeado no AddHttpClient). Controle explícito de onde há retry, porém cada registro esquecido fica sem resiliência — exatamente a variabilidade entre produtos que a ADR-0004 quer eliminar.

### 23. [Idempotência] Retry automático vale para quais métodos HTTP?

**Resposta:** Só métodos idempotentes (Recomendado)

Opções apresentadas:

- **Só métodos idempotentes (Recomendado)** ✓ **ESCOLHIDA**
  - Retry apenas para GET/HEAD/PUT/DELETE/OPTIONS/TRACE. POST/PATCH não têm retry automático: um timeout após o servidor processar duplicaria o efeito (dois lançamentos, duas notificações…). Eles continuam protegidos por timeout e circuit breaker — só não repetem sozinhos. Quando a ADR de idempotência do backlog existir (idempotency keys), POST pode ganhar retry via nova decisão.
- **Retry para todos os métodos**
  - Comportamento default do standard handler: retry em qualquer método quando o erro é transiente. Máxima disponibilidade e zero customização, porém aceita duplicação de efeitos em POST até a plataforma ter idempotency keys — risco real em Notification/Audit.
- **Idempotentes + 429/rede para POST**
  - Meio-termo: POST ganha retry apenas nos casos comprovadamente seguros — 429 (servidor rejeitou sem processar) e falha de conexão antes do request ser enviado. Mais disponível que a opção 1, porém a distinção 'falhou antes de enviar' é sutil de implementar corretamente e difícil de testar — complexidade alta para a v0.1.

---

## Rodada 8

### 24. [Timing] O AddSeccoPlatform() nasce agora com os 4 componentes prontos, ou espera a autenticação (SecureGate, Fase 6)?

**Resposta:** Nasce agora; auth entra aditiva (Recomendado)

Opções apresentadas:

- **Nasce agora; auth entra aditiva (Recomendado)** ✓ **ESCOLHIDA**
  - Agrega correlation + tenancy + health + resilience já — o LogStream (Fase 4) e o template (Fase 5) precisam da composição pronta. AddSeccoAuthentication() entra no agregado quando o SecureGate existir: mudança aditiva, não-breaking (quem chama AddSeccoPlatform() ganha auth de graça na atualização do pacote, que é exatamente a promessa da ADR-0004).
- **Esperar a autenticação**
  - Só criar o agregado quando ele puder ser completo (ADR-0004 lista auth no AddSeccoPlatform). Evita 'composição parcial', porém LogStream e template fariam 4 chamadas individuais que depois precisariam ser trocadas pela composta — churn desnecessário em 2 fases.

### 25. [Pipeline] Criamos também a composição de pipeline (UseSeccoPlatform/MapSeccoPlatform) fixando a ordem dos middlewares?

**Resposta:** Use + Map compostos (Recomendado)

Opções apresentadas:

- **Use + Map compostos (Recomendado)** ✓ **ESCOLHIDA**
  - UseSeccoPlatform() fixa a ordem correta (correlation → [auth futura] → tenancy) — ordem de middleware é exatamente o erro sutil que cada produto cometeria sozinho (tenancy antes de auth = claim invisível). MapSeccoPlatform() mapeia os health checks. Dois pontos porque middlewares e endpoints são estágios diferentes do ASP.NET Core; funciona em qualquer hosting model e continua testável via TestServer.
- **Só o Add; Use* individuais documentados**
  - Produtos chamam UseSeccoCorrelation()/UseSeccoTenancy()/MapSeccoHealthChecks() na ordem que o README manda. Máxima transparência do pipeline, porém a ordem vira disciplina manual em N produtos — e errar a posição do tenancy em relação à auth é silêncio, não erro de build.

### 26. [Opções] O AddSeccoPlatform() terá opções/toggles por componente na v0.1?

**Resposta:** Sem toggles; guarda de chamada dupla (Recomendado)

Opções apresentadas:

- **Sem toggles; guarda de chamada dupla (Recomendado)** ✓ **ESCOLHIDA**
  - AddSeccoPlatform() sem parâmetros: os 4 componentes sempre entram — é a identidade única da ADR-0004 ('nenhum produto implementa cross-cutting localmente'). Ajuste fino continua disponível pelas extensões individuais (ex.: AddSeccoResilience(o => ...) antes do AddSeccoPlatform, que usa TryAdd/guarda para não duplicar). Um marker interno torna chamadas repetidas no-op — chamar duas vezes não duplica pipeline de resiliência.
- **Options com toggles**
  - AddSeccoPlatform(o => { o.Tenancy = false; ... }) permite desligar componentes. Flexibilidade para produtos single-tenant hipotéticos, porém cada toggle é uma combinação a testar e uma brecha para produtos divergirem do padrão — contra o espírito da ADR-0004 na v0.1.

---

## Rodada 9

### 27. [Pluralização] De onde vem o plural do nome da tabela (tb_log_entries)?

**Resposta:** Do nome do DbSet (Recomendado)

Opções apresentadas:

- **Do nome do DbSet (Recomendado)** ✓ **ESCOLHIDA**
  - O EF já usa o nome da propriedade DbSet como nome default da tabela — e o dev JÁ escreve esse plural (DbSet<LogEntry> LogEntries). A convention só faz tb_ + snake_case do nome default: zero regras de inglês para errar (Category→Categories, Status→Statuses...), zero dependência nova, e plural irregular é corrigido renomeando a propriedade. Singular (para id_pk_/id_fk_) vem do nome da classe, que já é singular.
- **Pluralizador próprio no SharedKernel**
  - Implementar regras de plural inglês (BCL pura) no kernel, como o comentário da skill sugere. Funciona sem DbSet, porém regras de inglês têm cauda longa de exceções (person→people, criteria...) — e um plural errado gerado silenciosamente vira nome de tabela em produção.
- **Humanizer como dependência**
  - Pluralização madura e testada pela comunidade. Porém adiciona dependência externa ao SDK.EntityFrameworkCore só para plural de nome de tabela — e Humanizer é um pacote grande para essa função única.

### 28. [Constraints] A convention também nomeia constraints e índices (pk_, fk_, uk_, idx_) automaticamente?

**Resposta:** Sim, tudo automático (Recomendado)

Opções apresentadas:

- **Sim, tudo automático (Recomendado)** ✓ **ESCOLHIDA**
  - A regra de ouro da skill é 'ninguém digita nomes' — vale dobrado para constraints, onde o default do EF (PK_tb_log_entries, FK_tb_..._tb_..._id) viola a notação. A convention renomeia PK (pk_<tabela sem tb_>), FKs (fk_<tabela>_<referenciada>), uniques (uk_<tabela>_<colunas>) e índices (idx_<tabela>_<colunas>) no model finalizing; migrations já saem corretas. O checklist manual da skill vira só conferência.
- **Só tabelas/colunas; constraints manuais**
  - Convention cobre tabelas e colunas; nomes de constraint/índice são ajustados à mão em cada migration, como o checklist da skill descreve hoje. Menos código na convention, porém re-introduz digitação manual repetitiva e sujeita a esquecimento em cada migration de cada produto.

### 29. [Adoção] Como os produtos adotam a convention?

**Resposta:** SeccoDbContext base + convention pública (Recomendado)

Opções apresentadas:

- **SeccoDbContext base + convention pública (Recomendado)** ✓ **ESCOLHIDA**
  - Classe abstrata SeccoDbContext que registra a convention no ConfigureConventions — caminho único e sem esquecimento para os produtos (é o registro que a skill mostra). A SeccoNamingConvention fica pública para o caso raro de um adotante externo que não possa herdar (DbContext de outra base). O futuro interceptor de auditoria (AuditableEntity) e a orquestração de seeding (ADR-0019) têm onde morar.
- **Só a convention + registro documentado**
  - Sem classe base: cada produto sobrescreve ConfigureConventions e adiciona a convention (2 linhas documentadas no README). Menos acoplamento a herança, porém o registro vira disciplina manual — e esquecer não dá erro: o schema simplesmente sai fora do padrão, silenciosamente.

---

## Rodada 10

### 30. [Pacote] Onde moram os contratos e a orquestração de seeding?

**Resposta:** Secco.SDK.EntityFrameworkCore (Recomendado)

Opções apresentadas:

- **Secco.SDK.EntityFrameworkCore (Recomendado)** ✓ **ESCOLHIDA**
  - Seeding é preocupação de dados: os seeders dos produtos vivem em Infrastructure/Seeding (ADR-0019), que já referencia este pacote pelo SeccoDbContext. E o seed de referência também roda FORA de uma API web — no pipeline de provisionamento de tenant e em jobs de migration (ADR-0005: processo controlado) — onde o pacote AspNetCore nem faz sentido. Custo: referência leve a Hosting.Abstractions (IHostEnvironment para a guarda dupla).
- **Secco.SDK.AspNetCore**
  - Tudo do SDK num pacote só. Supõe host web — mas o provisionamento de tenant e jobs de migration são console/worker, que passariam a carregar o framework ASP.NET Core inteiro só pelos contratos de seed.
- **Contratos no SharedKernel**
  - IReferenceDataSeeder/IDevelopmentDataSeeder são interfaces puras — caberiam no kernel. Porém a orquestração (guarda dupla, DI, logging) não cabe (ADR-0003: sem I/O), então o tipo ficaria órfão da sua mecânica; e só Infrastructure implementa seeders — kernel não ganha nada.

### 31. [Disparo] Como a orquestração é disparada?

**Resposta:** Chamada explícita (Recomendado)

Opções apresentadas:

- **Chamada explícita (Recomendado)** ✓ **ESCOLHIDA**
  - await app.Services.SeedSeccoDataAsync() — o chamador decide QUANDO: Program.cs em DEV, pipeline de provisionamento por tenant, job pós-migration. É o 'processo controlado' da ADR-0005 (nada de efeito automático no startup de produção) e é trivial de testar. A guarda dupla continua DENTRO do método: mesmo chamado em produção, o seed de desenvolvimento não executa.
- **IHostedService automático**
  - AddSeccoSeeding() registra um hosted service que roda no startup. Zero código no Program.cs, porém seed vira efeito colateral de subir o processo — em produção com N réplicas, N execuções concorrentes do seed de referência no boot (idempotente, mas corrida no provisionamento), e contraria o espírito de processo controlado da ADR-0005.
- **Ambos**
  - Método explícito + opt-in de hosted service para conveniência em DEV. Duas semânticas para documentar e testar já na v0.1; o hosted service pode entrar depois de forma aditiva se a conveniência fizer falta real no template.

### 32. [Bogus] O Bogus (dados fake pt_BR, ADR-0019) vira dependência do SDK?

**Resposta:** Não — fica no produto (Recomendado)

Opções apresentadas:

- **Não — fica no produto (Recomendado)** ✓ **ESCOLHIDA**
  - O SDK entrega contratos + orquestração; o Bogus é detalhe de implementação do DevelopmentDataSeeder de cada produto (que o referencia na Infrastructure — versão já fixada no Directory.Packages.props). Seeders de REFERÊNCIA nunca usam dados fake, então o SDK carregaria a dependência para todos por causa de metade dos casos. A convenção pt_BR + seed fixo vai documentada no README e materializada no template (Fase 5).
- **Sim, com helper no SDK**
  - SDK referencia Bogus e oferece base SeccoFakerFactory (locale pt_BR + seed fixo prontos). Garante a convenção por construção, porém todo adotante carrega Bogus em produção (pacote de runtime), mesmo quem só tem seed de referência — dependência nova avaliada pela ADR-0020 sem necessidade real.

---

## Rodada 11

### 33. [Client] Quando nasce o projeto Secco.LogStream.Client (NSwag)?

**Resposta:** Na 4.3, com o 1º endpoint real (Recomendado)

Opções apresentadas:

- **Na 4.3, com o 1º endpoint real (Recomendado)** ✓ **ESCOLHIDA**
  - A 4.1 deixa o pipeline pronto — openapi.json gerado no build (nativo .NET 10) e versionado, com validação de drift no CI — mas o projeto Client só nasce quando houver contrato de verdade (POST /logs, 4.3). Um client gerado de um contrato vazio seria pacote sem conteúdo; e o snapshot já versionado garante que a chegada do 1º endpoint apareça como diff revisável.
- **Já na 4.1**
  - Projeto Client existe desde a fundação, gerado do contrato mínimo. Estrutura completa desde o início, porém publica um pacote NuGet sem nenhuma operação útil e adiciona manutenção de pipeline antes de existir consumidor.

### 34. [Migrations] Como as migrations são aplicadas em desenvolvimento?

**Resposta:** Startup em DEV; manual fora (Recomendado)

Opções apresentadas:

- **Startup em DEV; manual fora (Recomendado)** ✓ **ESCOLHIDA**
  - Em Development, o startup itera os tenants do catálogo e aplica migrations em cada banco automaticamente (guarda IsDevelopment) — dev sobe naveg ável com um F5, como o RS.Logging fazia via compose. Fora de DEV, nada automático: migrations via processo controlado (ADR-0005) — o comando/job de provisionamento chega com a 4.6/Fase 7.
- **Sempre manual (script/comando)**
  - Nenhuma migration automática, nem em DEV: script dotnet ef documentado por tenant. Máxima previsibilidade, porém onboarding de dev vira ritual manual por banco — atrito que o seed da ADR-0019 tenta justamente eliminar.

### 35. [Testes 4.1] Os testes de integração da fundação já usam SQL Server real (Testcontainers)?

**Resposta:** Sim, Testcontainers desde já (Recomendado)

Opções apresentadas:

- **Sim, Testcontainers desde já (Recomendado)** ✓ **ESCOLHIDA**
  - ADR-0012: integração com Testcontainers.MsSql é o padrão. A fundação é exatamente onde vale provar o wiring difícil: catálogo → connection string do tenant → DbContext conectando e migrando um SQL Server real. O RS.Logging registrou esse débito (InMemory não exercitava o provider) — não vamos repeti-lo. Requer Docker local e no CI (ubuntu-latest já tem).
- **Só smoke sem banco na 4.1**
  - WebApplicationFactory com health checks e OpenAPI apenas; Testcontainers entra na 4.3 com a primeira entidade. Fundação mais rápida, porém o wiring tenant→banco (a parte mais nova e arriscada) fica sem prova real por duas fases.

---

## Rodada 12

### 36. [Modo DEV] Como a autenticação funciona em DEV/Staging enquanto o SecureGate (Fase 6) não existe?

**Resposta:** HS256 local com trava de produção (Recomendado)

Opções apresentadas:

- **HS256 local com trava de produção (Recomendado)** ✓ **ESCOLHIDA**
  - Espelha o modelo já validado no RS.Logging: fora de Production, uma chave simétrica (Secco:Authentication:DevelopmentSigningKey, mín. 32 chars) permite gerar tokens de teste localmente (jwt.io/script). Fail-fast triplo (ADR-0020): chave definida em Production → API não sobe; nem Authority nem chave → não sobe; ambos definidos → não sobe (ambiguidade é erro). Quando o SecureGate existir, troca-se a chave pela Authority sem mudar código.
- **Sempre OIDC (authority local em DEV)**
  - Um único modo em todos os ambientes: DEV roda um OIDC provider em container (Keycloak/similar) até o SecureGate existir. Máxima fidelidade prod/dev, porém adiciona um container e configuração de realm ao onboarding de TODO dev agora, para ser descartado na Fase 6.
- **dotnet user-jwts**
  - Ferramenta nativa do ASP.NET para tokens de desenvolvimento (dotnet user-jwts create). Zero código de chave simétrica próprio, porém acopla à convenção de configuração Authentication:Schemes:Bearer do ASP.NET (paralela à nossa seção Secco:*), usa user-secrets por dev e não cobre Staging.

### 37. [Agregado] AddSeccoAuthentication() entra no agregado AddSeccoPlatform()/UseSeccoPlatform() já nesta fase?

**Resposta:** Sim, entra já (Recomendado)

Opções apresentadas:

- **Sim, entra já (Recomendado)** ✓ **ESCOLHIDA**
  - ADR-0007: 'todas as APIs validam JWT via AddSeccoAuthentication()' — auth não é opcional na plataforma (ADR-0020). AddSeccoPlatform() passa a exigir a seção Secco:Authentication (fail-fast com mensagem clara se ausente) e UseSeccoPlatform() ganha UseAuthentication/UseAuthorization exatamente entre correlation e tenancy — a ordem que a claim tenant_id exige. É a mudança aditiva prevista quando criamos o agregado.
- **Extensão separada até a Fase 6**
  - AddSeccoAuthentication()/UseSeccoAuthentication() existem mas cada produto chama explicitamente; o agregado só incorpora quando o SecureGate existir. Adia o breaking do agregado, porém deixa dois jeitos de compor a plataforma e a ordem auth→tenancy volta a ser responsabilidade de cada produto.

### 38. [Fallback] Qual a postura de autorização default dos endpoints?

**Resposta:** FallbackPolicy global fail-closed (Recomendado)

Opções apresentadas:

- **FallbackPolicy global fail-closed (Recomendado)** ✓ **ESCOLHIDA**
  - AddSeccoAuthentication() define FallbackPolicy = usuário autenticado: TODO endpoint sem metadata explícita exige token — endpoint novo esquecido nasce protegido (ADR-0020 fail-closed). Exceções são explícitas e auditáveis: MapSeccoHealthChecks() marca AllowAnonymous (probes não autenticam) e o produto decide o OpenAPI. Policies nomeadas/permissões granulares chegam com AddSeccoAuthorization() (ADR-0021, Fase 6).
- **RequireAuthorization por grupo**
  - Cada grupo de endpoints opta por proteção explicitamente (como o RS.Logging fazia). Mais visível no código de cada rota, porém um MapGroup esquecido nasce ABERTO — exatamente o modo de falha que a ADR-0020 manda eliminar.

---

## Rodada 13

### 39. [Fila cheia] O que acontece quando a fila de ingestão (bounded) está cheia?

**Resposta:** Rejeitar com 503 + Retry-After (Recomendado)

Opções apresentadas:

- **Rejeitar com 503 + Retry-After (Recomendado)** ✓ **ESCOLHIDA**
  - Fila cheia → POST responde 503 com Retry-After: o chamador SABE que o log não foi aceito e decide (retry, buffer local, descarte consciente). O futuro AddLogStream() do SDK (ADR-0008) já terá fila local + retry no lado do cliente, então o backpressure é absorvido naturalmente. Perda silenciosa de log é o pior modo de falha de um produto de observabilidade — e fila unbounded (como no RS.Logging) é vetor de OOM/DoS (ADR-0020). Capacidade configurável (default 10.000).
- **Descartar o mais antigo (DropOldest)**
  - A fila nunca rejeita: quando cheia, o log mais antigo ainda não gravado é descartado (com contador logado). API sempre responde 202, porém o 202 vira mentira — o chamador acredita que gravou e o registro pode sumir silenciosamente.
- **Descartar o novo (DropWrite)**
  - Quando cheia, o item novo é descartado silenciosamente e a API responde 202. Mais simples, mesmo problema de honestidade do 202 — e descarta exatamente os logs do momento de pico, que costumam ser os mais valiosos (é quando algo está errado).

### 40. [ID] Qual a estratégia de ID da LogEntry (tabela de altov olume)?

**Resposta:** BaseEntity Guid v7 (Recomendado)

Opções apresentadas:

- **BaseEntity Guid v7 (Recomendado)** ✓ **ESCOLHIDA**
  - Consistência total com a plataforma: id_pk_log_entry Guid v7 (ordenado no tempo, não fragmenta índice), igualdade/eventos herdados, e o ID nasce no servidor ANTES do INSERT — peça-chave da ingestão 100% assíncrona (o 202 pode devolver o id futuro). Custo: 16 bytes/PK vs 8 do bigint — em milhões de linhas são dezenas de MB a mais de índice, irrelevante perto do peso de ds_message/ds_stack_trace na mesma linha.
- **long identity (otimização)**
  - PK bigint 8 bytes como o RS.Logging: índice menor e joins mais baratos. Porém quebra o padrão BaseEntity da plataforma logo no produto de referência (que vira template na Fase 5), reintroduz dependência do banco para conhecer o ID e complica a ingestão assíncrona — o 202 não teria id para devolver.

### 41. [Limites] Quais os limites default de ingestão (ADR-0020 — tudo configurável via options)?

**Resposta:** Perfil balanceado (Recomendado)

Opções apresentadas:

- **Perfil balanceado (Recomendado)** ✓ **ESCOLHIDA**
  - Message até 16 KB (mensagens de log reais raramente passam de 2 KB; 16 KB acomoda payloads serializados), StackTrace até 128 KB (stacks profundas com inner exceptions), batch até 500 itens, body total limitado pelo RequestSizeLimit correspondente. Acima do limite → 400 ProblemDetails com o campo excedido. Valores em SeccoLogStreamOptions, ajustáveis por adotante.
- **Perfil conservador**
  - Message 4 KB, StackTrace 32 KB, batch 100. Minimiza memória/armazenamento e a superfície de DoS, porém stacks .NET reais com inner exceptions estouram 32 KB com frequência — truncamento viraria rotina e perderia informação de diagnóstico.
- **Perfil generoso**
  - Message 64 KB, StackTrace 512 KB, batch 2000. Nunca trunca nada, porém um único batch pode chegar a ~1 GB de payload teórico — exige mais memória na fila bounded e amplia o vetor de DoS que o limite existe para conter.

---

## Rodada 14

### 42. [Rotas] Como os details são expostos nas rotas?

**Resposta:** Aninhados no processo (Recomendado)

Opções apresentadas:

- **Aninhados no processo (Recomendado)** ✓ **ESCOLHIDA**
  - REST canônico: o detail só existe no contexto do pai — POST /api/v1/log-processes/{id}/details (+ /batch). A URL já carrega o processId (sem repetir no body), a relação fica evidente no contrato e o GET do processo pode incluir/paginar os details. É a mudança que a ADR-0010 (kebab, plural, recurso) pede.
- **Planos com processId no body**
  - Como o RS.Logging: POST /log-process/detail com logProcessId no payload. Menos URLs, porém a relação fica implícita no body, o contrato é menos autodescritivo e mistura estilos com o restante da API v1.

### 43. [Campos] Quais campos identificam um LogProcess (além do Id)?

**Resposta:** Name + ExternalReference opcional (Recomendado)

Opções apresentadas:

- **Name + ExternalReference opcional (Recomendado)** ✓ **ESCOLHIDA**
  - Name obrigatório (ds_name: 'ImportacaoPedidos', 'FechamentoDiario') — é o que aparece na auditoria. ExternalReference opcional (ds_external_reference) substitui o confuso 'ProcessId uint' do RS: o chamador guarda ali SEU identificador (número do job, id do lote) para correlação reversa, sem semântica imposta. CorrelationId continua vindo do header, como nas log-entries.
- **Só Name**
  - Mínimo: nome obrigatório e nada mais — correlação fica toda no CorrelationId. Mais enxuto, porém quem migra do RS.Logging perde onde guardar o 'ProcessId' de negócio que já usava, sem alternativa clara.
- **Manter ProcessId numérico do RS**
  - Reproduz o uint ProcessId + Name opcional do RS.Logging. Compatível com o legado, porém perpetua um campo de semântica ambígua (uint de quê?) que a reescrita existe para corrigir.

### 44. [Auditoria] A auditoria (status agregado) é endpoint separado ou embutida na listagem de processos?

**Resposta:** Embutida na listagem (Recomendado)

Opções apresentadas:

- **Embutida na listagem (Recomendado)** ✓ **ESCOLHIDA**
  - O status agregado é SEMPRE computado (subquery MAX(ie_level) — barato) e vem em toda listagem/consulta de processos, com filtro ?status=Error opcional. Um conceito, um endpoint: GET /api/v1/log-processes já É a auditoria — sem a dupla /log-process vs /log-process/audit do RS, que era o mesmo dado com e sem status.
- **Endpoint /audit separado**
  - Como o RS.Logging: listagem crua em /log-processes e visão com status em /log-processes/audit. Mantém a listagem simples mais leve (sem subquery), porém duplica o recurso no contrato e a 'listagem crua' raramente é útil sem o status.

---

## Rodada 15

### 45. [Sanitização] Como o servidor trata dados sensíveis em headers/bodies de ApiCallLog (ADR-0020)?

**Resposta:** Blocklist server-side + limites (Recomendado)

Opções apresentadas:

- **Blocklist server-side + limites (Recomendado)** ✓ **ESCOLHIDA**
  - O servidor sanitiza DEFENSIVAMENTE, sem confiar no chamador: headers cujo nome bate na blocklist (Authorization, Proxy-Authorization, Cookie, Set-Cookie, X-Api-Key + configuráveis) têm o valor substituído por [REDACTED] antes de persistir — um chamador descuidado que logue o header de auth de terceiros não grava o segredo no banco. Bodies são truncados no limite (64 KB) com sufixo indicativo. PII em bodies permanece responsabilidade do chamador (documentado) — o servidor não tem como reconhecê-la.
- **Cru, responsabilidade do chamador**
  - Como o RS.Logging: persiste o que chegar, documentando que o chamador não deve enviar segredos. Zero processamento, porém um único chamador descuidado grava tokens de terceiros num banco de logs com retenção longa — exatamente o vazamento que a ADR-0020 manda prevenir por construção.
- **Não aceitar headers**
  - Elimina o vetor removendo o campo: ApiCallLog só grava url/método/status/duração/bodies. Máxima segurança, porém perde diagnóstico legítimo (Content-Type, X-Request-Id, headers de rate limit) útil para depurar integrações — o caso de uso central do recurso.

---

## Rodada 16

### 46. [Postura] A retenção vem ativa por default ou é opt-in explícito?

**Resposta:** Opt-in explícito (Recomendado)

Opções apresentadas:

- **Opt-in explícito (Recomendado)** ✓ **ESCOLHIDA**
  - Sem DefaultDays configurado, o worker não expurga NADA (e loga que está inativo). Apagar dados silenciosamente por default é o tipo de surpresa que não se perdoa num produto de logs — e conformidade/LGPD por produto é ADR futura do backlog: até lá, quem apaga decide conscientemente. O template (Fase 5) nasce com o valor comentado e documentado.
- **Ativa com 30 dias por default**
  - Higiene por construção: quem não configura nada tem 30 dias de retenção (como o RS rodava). Evita bancos crescendo sem limite, porém um adotante desavisado perde logs de 31 dias atrás sem ter decidido isso — deleção de dados como efeito colateral de default.

### 47. [Janelas] A janela de retenção é única ou por tipo de log?

**Resposta:** Única + override por tenant (Recomendado)

Opções apresentadas:

- **Única + override por tenant (Recomendado)** ✓ **ESCOLHIDA**
  - Um DefaultDays para as três tabelas (log-entries, log-processes+details via cascade, api-call-logs) + DaysByTenant para contratos com retenção diferente (como o RS tinha). Um conceito só para operar e documentar; janela por TIPO entra depois de forma aditiva se algum adotante precisar (ex.: api-call-logs com bodies pesados por menos tempo).
- **Por tipo de log**
  - DefaultDays separado para entries/processes/api-calls (api-call-logs com bodies de 64 KB pesam mais). Controle fino desde já, porém 3 knobs × override por tenant = matriz de configuração grande para a v1 sem demanda real.

### 48. [Política] Onde vive a política de retenção por tenant nesta fase?

**Resposta:** Configuração do produto (Recomendado)

Opções apresentadas:

- **Configuração do produto (Recomendado)** ✓ **ESCOLHIDA**
  - Seção LogStream:Retention no appsettings/env vars — como o RS fazia e coerente com o catálogo de tenants por configuração desta fase. Quando o AdminPortal (Fase 7) trouxer o catálogo SQL gerenciado, a política por tenant migra para lá junto (mesma interface ITenantCatalog evolui) — sem breaking no worker.
- **Metadados no catálogo (TenantInfo)**
  - TenantInfo do SDK ganharia um dicionário de metadados onde o LogStream guarda RetentionDays. Anteciparía a forma final, porém polui o contrato do SDK com política de UM produto e força breaking no TenantInfo recém-publicado — sem o AdminPortal que gerenciaria isso.

---

## Rodada 17

### 49. [Full-text] Full-text search: o que fazemos na v1 (o full-text nativo do MariaDB ficou no legado)?

**Resposta:** LIKE na v1; full-text vai ao backlog (Recomendado)

Opções apresentadas:

- **LIKE na v1; full-text vai ao backlog (Recomendado)** ✓ **ESCOLHIDA**
  - A busca por substring (LIKE, já implementada) cobre o caso de uso de depuração típico. Full-text no SQL Server exige FULLTEXT CATALOG/INDEX provisionado POR BANCO DE TENANT (SQL cru por provider, ADR-0018), não funciona em todas as edições e adiciona complexidade operacional real — custo alto sem demanda comprovada. Entra no backlog e só volta com caso real (e talvez junto de uma decisão maior de busca, ex.: Elastic do backlog do RS).
- **CONTAINS no SQL Server agora**
  - Provisionar catálogo/índice full-text via migration com SQL cru e usar CONTAINS quando o parâmetro q= vier. Busca linguística melhor, porém: setup por banco de tenant no provisionamento, indisponível em algumas edições/containers, e o equivalente Postgres (tsvector) teria que nascer junto na mesma fase (ADR-0018: paridade) — dobra o escopo da 4.7.

### 50. [Migrations] Como estruturar as migrations PostgreSQL (ADR-0018: assemblies separados por engine)?

**Resposta:** Dois projetos de migrations (Recomendado)

Opções apresentadas:

- **Dois projetos de migrations (Recomendado)** ✓ **ESCOLHIDA**
  - Conforme a ADR-0018 literal: Secco.LogStream.Migrations.SqlServer e Secco.LogStream.Migrations.Postgres, cada um só com as migrations do seu engine; a Infrastructure seleciona via MigrationsAssembly conforme LogStream:Database:Provider. As migrations SqlServer existentes MOVEM para o projeto novo (histórico de migration preservado — mesmos ids). É o layout que o template (Fase 5) vai destilar.
- **Pastas no mesmo assembly (como o RS)**
  - Migrations/SqlServer e Migrations/Postgres no proprio Infrastructure, com seleção por namespace via IMigrationsAssembly customizado (o hack NamespacedMigrationsAssembly do RS.Logging). Menos projetos, porém contraria a ADR-0018 ('assemblies separados') e depende de serviço interno do EF que quebra entre versões.

### 51. [Matriz PG] Qual o escopo da matriz de testes PostgreSQL?

**Resposta:** Migrations + smoke E2E no PG (Recomendado)

Opções apresentadas:

- **Migrations + smoke E2E no PG (Recomendado)** ✓ **ESCOLHIDA**
  - PostgreSQL ganha: aplicação das migrations num container Testcontainers.PostgreSql + um smoke E2E (ingestão→consulta) provando o produto vivo no segundo provider — incluindo a promessa da ADR-0017 de nomenclatura idêntica (minúsculas sem aspas). A suite completa continua no provider padrão (SQL Server); a matriz plena entra se/quando um adotante PG real aparecer — dobra o tempo de CI hoje sem déficit de cobertura lógica (a lógica é a mesma, só o dialeto muda).
- **Suite completa nos dois providers**
  - Toda a suite de integração parametrizada por provider. Máxima confiança de paridade, porém dobra o tempo de CI (hoje ~1 min de testes LogStream vira ~2+) em toda mudança, para exercitar diferenças que são quase todas de dialeto já cobertas pelo EF.

---

## Rodada 18

### 52. [Exemplo] O template inclui um recurso de negócio de exemplo completo?

**Resposta:** Sim, exemplo completo sempre (Recomendado)

Opções apresentadas:

- **Sim, exemplo completo sempre (Recomendado)** ✓ **ESCOLHIDA**
  - Um recurso 'Sample' de ponta a ponta — entidade BaseEntity, handler Result<T>, endpoint 202/busca paginada, migration pela convention, teste unitário + integração Testcontainers — é a demonstração EXECUTÁVEL de todos os padrões (é o que a ADR-0013 chama de 'testes de exemplo'). O dev novo copia o padrão em vez de inventar; apagar a pasta Sample depois é trivial. Template sem condicionais = manutenção simples.
- **Esqueleto mínimo**
  - Só a fundação: camadas vazias, AddSeccoPlatform, health, OpenAPI, testes de fundação. Nada para apagar, porém o dev fica sem referência executavel do padrão (handler, convention, 202) no proprio produto — e volta a copiar do LogStream à mão, o que o template existe para evitar.
- **Parâmetro --include-sample**
  - Exemplo condicional via template.json (default true). Flexível, porém cada arquivo condicionado é complexidade permanente de manutenção do template — e a ADR-0013 exige o template sincronizado com as ADRs: quanto mais simples, melhor ele cumpre esse papel.

### 53. [Referências] O produto gerado referencia a plataforma como projetos (monorepo) ou pacotes NuGet?

**Resposta:** ProjectReference — monorepo-first (Recomendado)

Opções apresentadas:

- **ProjectReference — monorepo-first (Recomendado)** ✓ **ESCOLHIDA**
  - O consumidor real do template é a Fase 6: o SecureGate nasce DENTRO do monorepo, onde ProjectReference é o padrão (ADR-0001: refatorações no kernel são commits atômicos). O template gera caminhos relativos assumindo src/<Produto>/ no monorepo. A variante para adotante EXTERNO (PackageReference no feed) entra quando houver adotante externo real — parâmetro aditivo futuro.
- **PackageReference (NuGet)**
  - Produto gerado consome Secco.* do GitHub Packages — o modelo do adotante externo independente. Porém o primeiro consumidor (SecureGate, no monorepo) teria que trocar as referências na mão, e o ciclo de evolução kernel/SDK durante as Fases 6-7 ficaria acoplado a publicações de pacote a cada ajuste.

---

## Rodada 19

### 54. [Base OIDC] Qual a base do OIDC provider do SecureGate? (vira ADR nova)

**Resposta:** OpenIddict (Recomendado)

Opções apresentadas:

- **OpenIddict (Recomendado)** ✓ **ESCOLHIDA**
  - O padrão OSS de facto para OIDC server em ASP.NET Core: Apache 2.0 (sem a armadilha de licença do Duende, mesmo padrão FluentAssertions/MassTransit já registrado nas ADRs), manutenção ativa, integração nativa com EF Core e ASP.NET Identity (que a ADR-0021 já adota). Implementar protocolo criptográfico à mão é exatamente o risco que a ADR-0020 manda evitar. Proponho a ADR-0022 formalizando.
- **Duende IdentityServer**
  - Maduro e muito difundido, PORÉM licença comercial paga para uso em produção — a mesma armadilha que as ADRs já rejeitaram duas vezes (FluentAssertions v8, MassTransit v9). Incompatível com a promessa de adotante self-hosted sem custo de licença de terceiros.
- **Implementação própria (JWT manual)**
  - Endpoints de token/JWKS escritos à mão, como o esboço HS256 atual do SDK. Controle total, porém implementar OIDC/OAuth2 corretamente (rotação de chaves, validações de flow, PKCE, replay) é terreno clássico de vulnerabilidade — violação direta do espírito da ADR-0020 para o componente MAIS sensível da plataforma.

### 55. [User store] Onde vivem os usuários e credenciais?

**Resposta:** Banco de plataforma do SecureGate (Recomendado)

Opções apresentadas:

- **Banco de plataforma do SecureGate (Recomendado)** ✓ **ESCOLHIDA**
  - Identidade é DADO DE PLATAFORMA, não dado de negócio do tenant — mesma natureza do catálogo de tenants (ADR-0005 já prevê o catálogo central). Um banco do SecureGate com ASP.NET Identity (usuários com tenant_id, roles POR TENANT conforme ADR-0021, clients OIDC, catálogo). Login resolve o tenant do usuário sem descoberta ambígua; só o SecureGate acessa esse banco (nenhuma query de produto cruza nada). Backup/LGPD de identidade tratados como plataforma.
- **Usuários no banco de cada tenant**
  - Aplica database-per-tenant também à identidade: isolamento físico máximo das credenciais. Porém o fluxo de login precisa descobrir o tenant ANTES de autenticar (email ambíguo entre tenants, seletor de tenant na tela de login), o OIDC provider passa a abrir N conexões, e roles/permissões por tenant (ADR-0021) exigem consultas distribuídas — complexidade alta para a v1.

### 56. [Sequência] Qual fluxo entra primeiro na Fase 6?

**Resposta:** Client credentials primeiro (Recomendado)

Opções apresentadas:

- **Client credentials primeiro (Recomendado)** ✓ **ESCOLHIDA**
  - Máquina-a-máquina destrava o valor imediato: produtos validando JWT contra Authority REAL (JWKS/discovery — aposentando a chave HS256 de dev), tokens serviço-a-serviço com scope (ADR-0007) e o AddSeccoAuthorization (ADR-0021) sobre roles resolvidos. Login de USUÁRIO (authorization code + PKCE, telas) entra na sequência, a tempo do AdminPortal (Fase 7) — que é seu primeiro consumidor real.
- **Tudo junto (users + m2m)**
  - Fase 6 só fecha com login de usuário completo (telas, code flow, PKCE, refresh). Entrega o produto inteiro de uma vez, porém adia por semanas o benefício que já está maduro (Authority real para os produtos) e o primeiro consumidor de login é o AdminPortal, que ainda não existe.

---

## Rodada 20

### 57. [Schema IAM] O schema do Identity/OpenIddict no banco do SecureGate segue a ADR-0017 ou fica como exceção de framework?

**Resposta:** ADR-0017 completa (Recomendado)

Opções apresentadas:

- **ADR-0017 completa (Recomendado)** ✓ **ESCOLHIDA**
  - Tabelas re-nomeadas com ~11 chamadas ToTable após o base.OnModelCreating (tb_users, tb_roles, tb_openiddict_applications...) e colunas DE GRAÇA pela SeccoNamingConvention (Identity/OpenIddict não fixam nomes de coluna). Custo real baixo, schema 100% consistente — qualquer query no banco mais sensível da plataforma revela tipo e papel das colunas (o argumento da ADR-0017 vale dobrado aqui). Risco: numa major do Identity/OpenIddict que adicione tabela nova, ela nasce fora do padrão até o ToTable ser adicionado — detectável por teste de schema.
- **Exceção registrada para tabelas de framework**
  - AspNetUsers/OpenIddictApplications ficam com os nomes de fábrica (como já aceitamos o __EFMigrationsHistory); só as entidades PRÓPRIAS do SecureGate (tb_tenants, tb_permissions) seguem a convention. Zero manutenção em upgrades, porém o banco mais sensível da plataforma fica com dois padrões de nomenclatura misturados — e a exceção precisaria ser registrada em ADR (a 0017 diz 'todo objeto de banco').

---

## Rodada 21

### 58. [Certificados] Como os certificados de assinatura/criptografia do SecureGate são geridos por ambiente?

**Resposta:** Dev automático + prod explícito fail-fast (Recomendado)

Opções apresentadas:

- **Dev automático + prod explícito fail-fast (Recomendado)** ✓ **ESCOLHIDA**
  - Fora de Production: certificados de desenvolvimento do próprio OpenIddict (gerados e persistidos automaticamente — zero atrito; em Testing, chaves efêmeras em memória). Em Production: certificado obrigatório via configuração (path+senha ou thumbprint no store) — sem certificado, a API NÃO SOBE (mesmo padrão fail-fast da autenticação do SDK, ADR-0020). Rotação em produção é operação consciente do adotante, documentada.
- **Chaves persistidas no banco**
  - Chaves geradas e armazenadas em tb_signing_keys com rotação automática. Rotação sem intervenção, porém coloca material criptográfico privado no banco (amplia o impacto de um vazamento de backup) e reimplementa gestão de chaves — exatamente o tipo de código que a ADR-0020/0022 manda não escrever à mão.

### 59. [Scopes] Qual a granularidade dos scopes OAuth por produto?

**Resposta:** Um scope por produto (Recomendado)

Opções apresentadas:

- **Um scope por produto (Recomendado)** ✓ **ESCOLHIDA**
  - Scope = acesso ao produto (logstream → audience secco-logstream, o valor que o AddSeccoAuthentication de cada produto já valida). Autorização FINA não duplica no token: é papel do role→permissions da ADR-0021 (resolvido em runtime, revogável). Scope novo = seed de referência novo quando nasce produto. Simples de operar e raciocinar.
- **Scopes granulares por operação**
  - logstream:read, logstream:write etc. Controle no próprio token, porém duplica o modelo recurso:ação da ADR-0021 com semântica diferente (scope = estático no token, permission = revogável em runtime) — duas fontes de verdade para a mesma pergunta.

---

## Rodada 22

### 60. [Base OIDC] Qual a base do OIDC provider do SecureGate? (vira ADR nova)

**Resposta:** OpenIddict (Recomendado)

Opções apresentadas:

- **OpenIddict (Recomendado)** ✓ **ESCOLHIDA**
  - O padrão OSS de facto para OIDC server em ASP.NET Core: Apache 2.0 (sem a armadilha de licença do Duende, mesmo padrão FluentAssertions/MassTransit já registrado nas ADRs), manutenção ativa, integração nativa com EF Core e ASP.NET Identity (que a ADR-0021 já adota). Implementar protocolo criptográfico à mão é exatamente o risco que a ADR-0020 manda evitar. Proponho a ADR-0022 formalizando.
- **Duende IdentityServer**
  - Maduro e muito difundido, PORÉM licença comercial paga para uso em produção — a mesma armadilha que as ADRs já rejeitaram duas vezes (FluentAssertions v8, MassTransit v9). Incompatível com a promessa de adotante self-hosted sem custo de licença de terceiros.
- **Implementação própria (JWT manual)**
  - Endpoints de token/JWKS escritos à mão, como o esboço HS256 atual do SDK. Controle total, porém implementar OIDC/OAuth2 corretamente (rotação de chaves, validações de flow, PKCE, replay) é terreno clássico de vulnerabilidade — violação direta do espírito da ADR-0020 para o componente MAIS sensível da plataforma.

### 61. [User store] Onde vivem os usuários e credenciais?

**Resposta:** Banco de plataforma do SecureGate (Recomendado)

Opções apresentadas:

- **Banco de plataforma do SecureGate (Recomendado)** ✓ **ESCOLHIDA**
  - Identidade é DADO DE PLATAFORMA, não dado de negócio do tenant — mesma natureza do catálogo de tenants (ADR-0005 já prevê o catálogo central). Um banco do SecureGate com ASP.NET Identity (usuários com tenant_id, roles POR TENANT conforme ADR-0021, clients OIDC, catálogo). Login resolve o tenant do usuário sem descoberta ambígua; só o SecureGate acessa esse banco (nenhuma query de produto cruza nada). Backup/LGPD de identidade tratados como plataforma.
- **Usuários no banco de cada tenant**
  - Aplica database-per-tenant também à identidade: isolamento físico máximo das credenciais. Porém o fluxo de login precisa descobrir o tenant ANTES de autenticar (email ambíguo entre tenants, seletor de tenant na tela de login), o OIDC provider passa a abrir N conexões, e roles/permissões por tenant (ADR-0021) exigem consultas distribuídas — complexidade alta para a v1.

### 62. [Sequência] Qual fluxo entra primeiro na Fase 6?

**Resposta:** Client credentials primeiro (Recomendado)

Opções apresentadas:

- **Client credentials primeiro (Recomendado)** ✓ **ESCOLHIDA**
  - Máquina-a-máquina destrava o valor imediato: produtos validando JWT contra Authority REAL (JWKS/discovery — aposentando a chave HS256 de dev), tokens serviço-a-serviço com scope (ADR-0007) e o AddSeccoAuthorization (ADR-0021) sobre roles resolvidos. Login de USUÁRIO (authorization code + PKCE, telas) entra na sequência, a tempo do AdminPortal (Fase 7) — que é seu primeiro consumidor real.
- **Tudo junto (users + m2m)**
  - Fase 6 só fecha com login de usuário completo (telas, code flow, PKCE, refresh). Entrega o produto inteiro de uma vez, porém adia por semanas o benefício que já está maduro (Authority real para os produtos) e o primeiro consumidor de login é o AdminPortal, que ainda não existe.

---

## Rodada 23

### 63. [Schema IAM] O schema do Identity/OpenIddict no banco do SecureGate segue a ADR-0017 ou fica como exceção de framework?

**Resposta:** ADR-0017 completa (Recomendado)

Opções apresentadas:

- **ADR-0017 completa (Recomendado)** ✓ **ESCOLHIDA**
  - Tabelas re-nomeadas com ~11 chamadas ToTable após o base.OnModelCreating (tb_users, tb_roles, tb_openiddict_applications...) e colunas DE GRAÇA pela SeccoNamingConvention (Identity/OpenIddict não fixam nomes de coluna). Custo real baixo, schema 100% consistente — qualquer query no banco mais sensível da plataforma revela tipo e papel das colunas (o argumento da ADR-0017 vale dobrado aqui). Risco: numa major do Identity/OpenIddict que adicione tabela nova, ela nasce fora do padrão até o ToTable ser adicionado — detectável por teste de schema.
- **Exceção registrada para tabelas de framework**
  - AspNetUsers/OpenIddictApplications ficam com os nomes de fábrica (como já aceitamos o __EFMigrationsHistory); só as entidades PRÓPRIAS do SecureGate (tb_tenants, tb_permissions) seguem a convention. Zero manutenção em upgrades, porém o banco mais sensível da plataforma fica com dois padrões de nomenclatura misturados — e a exceção precisaria ser registrada em ADR (a 0017 diz 'todo objeto de banco').

---

## Rodada 24

### 64. [Modelo] Como modelar as connection strings no catálogo? (database-per-tenant, ADR-0005: cada produto tem seu próprio banco por tenant — ex.: secco_logstream_acme e secco_securegate compartilham o servidor, mas são bancos distintos)

**Resposta:** TenantDatabase por produto (Recomendado)

Opções apresentadas:

- **TenantDatabase por produto (Recomendado)** ✓ **ESCOLHIDA**
  - Entidade TenantDatabase: (tenant, produto) → connection string, única por par. Reflete a realidade do database-per-tenant (o banco do LogStream do tenant X não é o banco de outro produto), permite provisionar produtos gradualmente por tenant e cada produto só consulta as próprias entradas. É a forma que o retention worker do LogStream já espera via ListAsync.
- **Uma connection string por tenant**
  - Campo único no Tenant. Simples, mas força todos os produtos a compartilharem o mesmo banco físico por tenant — contradiz o isolamento por produto já praticado (secco_logstream_* separado) e impede mover produtos de servidor independentemente.
- **Convenção servidor + nome derivado**
  - Catálogo guarda só servidor/credenciais por tenant; o nome do banco é derivado por convenção (secco_<produto>_<slug>). Menos linhas no catálogo, porém rígido: renomear/migrar um banco específico exige quebrar a convenção, e credenciais únicas por servidor ampliam o raio de dano (ADR-0020).

### 65. [Autorização] Como proteger os endpoints do catálogo? Connection strings são segredos — quem pode ler o quê é a decisão de segurança central da fase (ADR-0020).

**Resposta:** Scope catálogo por produto (Recomendado)

Opções apresentadas:

- **Scope catálogo por produto (Recomendado)** ✓ **ESCOLHIDA**
  - Seed de referência ganha scopes catalog:<produto> (ex.: catalog:logstream). O client credentials do serviço LogStream recebe só catalog:logstream e o endpoint GET /catalog/{produto}/... exige o scope correspondente — least privilege: comprometer o client de um produto não vaza connection strings dos demais. Endpoints de gestão (criar tenant/banco) exigem scope securegate:admin (só AdminPortal/operador).
- **Scope único 'securegate'**
  - Qualquer portador do scope securegate lê o catálogo inteiro de qualquer produto. Mais simples de operar, mas um client de produto comprometido expõe as connection strings de toda a plataforma; refinamento ficaria para as permissions da ADR-0021 (6.4).
- **API só com metadados**
  - A API expõe apenas tenants (id, slug, ativo); connection strings continuam em configuração/Key Vault de cada produto. Elimina segredo em trânsito, mas NÃO cumpre o objetivo da fase (substituir o catálogo por configuração fora de DEV) — cadastrar tenant continuaria exigindo redeploy de config.

### 66. [Pacote] Onde vive a implementação remota de ITenantCatalog que os produtos consomem?

**Resposta:** No Secco.SecureGate.Client (Recomendado)

Opções apresentadas:

- **No Secco.SecureGate.Client (Recomendado)** ✓ **ESCOLHIDA**
  - O pacote do client NSwag (ADR-0006) traz junto SecureGateTenantCatalog : ITenantCatalog + AddSecureGateTenantCatalog() que substitui o registro padrão. O SDK permanece agnóstico de produto (referenciar um client de produto no SDK inverteria a direção de dependência); produto que quer o catálogo central adiciona 1 pacote + 1 linha.
- **No SDK (Secco.SDK.AspNetCore)**
  - O SDK referenciaria Secco.SecureGate.Client e ofereceria a implementação embutida. Uma dependência a menos para os produtos, mas acopla o SDK a um produto específico — todo consumidor do SDK carregaria o client do SecureGate mesmo sem usá-lo, e o versionamento dos dois passa a andar amarrado.

### 67. [Resiliência] Cache e comportamento quando o SecureGate está indisponível? (o catálogo entra no caminho de TODA requisição multi-tenant dos produtos)

**Resposta:** TTL curto + stale em falha (Recomendado)

Opções apresentadas:

- **TTL curto + stale em falha (Recomendado)** ✓ **ESCOLHIDA**
  - Cache in-memory por (tenant, produto) com TTL ~5 min; se o SecureGate estiver indisponível na renovação, serve a entrada expirada (stale) e loga warning — SecureGate fora do ar não derruba produtos que já resolveram o tenant. Tenant nunca visto + SecureGate fora = 503 com Retry-After. Nota: diferente da autorização (ADR-0021, fail-closed) — connection string é dado de conectividade, não decisão de acesso; servir stale não concede nada que o tenant já não tinha.
- **Fail-closed estrito**
  - Entrada expirada + SecureGate indisponível = tenant não resolve (503). Postura mais conservadora (revogação de tenant propaga em no máximo 1 TTL mesmo em falha), ao custo de transformar qualquer indisponibilidade do SecureGate em indisponibilidade de TODOS os produtos após o TTL — o SecureGate vira ponto único de falha da plataforma inteira.
- **Sem cache**
  - Toda requisição consulta o catálogo. Consistência imediata, mas adiciona uma chamada HTTP na latência de cada request de todos os produtos e multiplica a carga no SecureGate — não recomendado.

---

## Rodada 25

### 68. [Máquinas] Como tokens de MÁQUINA (client credentials, sem usuário) passam por endpoints protegidos por permissão? O token de serviço do LogStream de hoje só carrega sub+scope — sem role, o fail-closed da ADR-0021 negaria tudo.

**Resposta:** Clients recebem roles (Recomendado)

Opções apresentadas:

- **Clients recebem roles (Recomendado)** ✓ **ESCOLHIDA**
  - O client OIDC ganha roles configuráveis (coluna na entidade OidcApplication própria); o /connect/token emite a claim curta 'role' também para máquinas. Modelo Único de autorização (tudo tem role → permissions por tenant, ADR-0021 intacta), least privilege igual para humanos e serviços, e a resolução (tenant do X-Tenant-Id, role do token) já funciona sem caso especial.
- **Bypass por scope de produto**
  - Portador do scope do produto (ex.: logstream) passa nas checagens de permissão daquele produto — máquina confiável por definição. Simples, mas cria dois modelos de autorização paralelos e um client comprometido tem TODAS as ações do produto (contra o espírito least-privilege da ADR-0020/0021).
- **Permissões só para usuários**
  - Endpoints com RequirePermission ficam inacessíveis a client credentials; máquinas usam apenas endpoints sem permissão granular. Adia o problema — mas a ingesão do LogStream é justamente chamada por máquinas, então os endpoints principais não poderiam ganhar permissões.

### 69. [Scope authz] Quem pode consultar o endpoint role→permissions do SecureGate? (permissões não são segredos como connection strings — são configuração de acesso)

**Resposta:** Scope único authorization:read (Recomendado)

Opções apresentadas:

- **Scope único authorization:read (Recomendado)** ✓ **ESCOLHIDA**
  - Um scope de plataforma no seed de referência; todo serviço que usa AddSeccoAuthorization() o recebe. Vazamento eventual revela nomes de permissões/roles (baixa sensibilidade), não credenciais. Gestão (criar role, conceder/revogar permissão) continua exclusiva do securegate:admin.
- **Por produto (authz:<produto>)**
  - Espelha o catalog:<produto> da 6.3. Mais granular, porém permissões não são particionadas por produto no armazenamento (um role reúne permissões de vários produtos) — filtrar por prefixo de recurso adicionaria complexidade sem proteção real.
- **Qualquer token autenticado**
  - Sem scope dedicado — só a FallbackPolicy. Menos setup, mas qualquer portador de token da plataforma enumera o modelo de acesso de todos os tenants (reconhecimento facilitado, ADR-0020).

### 70. [Constantes] Onde vivem as constantes de permissão? A ADR-0021 exemplifica 'SeccoPermissions no SharedKernel', mas a ADR-0003 só admite no kernel tipos usados por 2+ produtos — e permissões do LogStream (log-entries:read) são do produto.

**Resposta:** Cada produto define as suas (Recomendado)

Opções apresentadas:

- **Cada produto define as suas (Recomendado)** ✓ **ESCOLHIDA**
  - LogStreamPermissions vive no próprio produto (Application); o SharedKernel ganha só o tipo utilitário comum (validação/composição do formato recurso:acao) que TODOS usam. Respeita a regra de admissão da ADR-0003; o exemplo da ADR-0021 é lido como ilustração do padrão, não como localização obrigatória — registrado na entrega.
- **Tudo em SeccoPermissions no kernel**
  - Segue a letra da ADR-0021: catálogo central de constantes de todos os produtos no SharedKernel. Um só lugar para o AdminPortal descobrir permissões, porém o kernel passa a mudar a cada permissão nova de qualquer produto — exatamente o acoplamento que a ADR-0003 proíbe.

### 71. [Adoção] O LogStream adota as permissões já nesta fase? (implica resolver por configuração para DEV/testes — mesmo padrão do catálogo 6.3 — e ajustar os tokens dos testes existentes)

**Resposta:** Sim, adoção completa (Recomendado)

Opções apresentadas:

- **Sim, adoção completa (Recomendado)** ✓ **ESCOLHIDA**
  - Endpoints do LogStream ganham RequirePermission (log-entries:read/write etc.); SDK traz resolver por configuração (Secco:Authorization:Roles:<role>:Permissions) para DEV/testes, e o Secco.SecureGate.Client traz o resolver remoto. E2E da fase: client com role → LogStream autoriza via permissões resolvidas no SecureGate; revogar a permissão → 403 em ≤ 1 TTL. Mantém o padrão 'cada fase prova o recurso num produto real'.
- **Só o SDK nesta fase**
  - AddSeccoAuthorization() + APIs do SecureGate + resolver remoto prontos, mas nenhum produto aplica policies ainda — adoção fica para a 6.5 (login de usuário), quando haverá humanos com roles de verdade. Menos mudança agora, porém o recurso fecha a fase sem prova E2E — quebra o padrão das fases anteriores.

---

## Rodada 26

### 72. [Stack de UI] Qual stack para as telas de login/logout (e futura consent)? É a primeira UI HTML da plataforma, até aqui 100% API-first.

**Resposta:** Razor Pages (Recomendado)

Opções apresentadas:

- **Razor Pages (Recomendado)** ✓ **ESCOLHIDA**
  - Host interativo canônico do OpenIddict + Identity: SignInManager pluga direto, sem build de SPA/JS no pipeline, server-rendered com antiforgery nativo. As telas ficam no Secco.SecureGate.Api (poucas páginas: Login, Logout). Menor superfície e menos dependências (ADR-0020).
- **HTML estático + minimal endpoints**
  - Páginas HTML servidas por minimal endpoints, POST do form tratado à mão com SignInManager. Zero framework de view, mas reescreve antiforgery/model binding/validação que o Razor já dá — mais código de borda para o mesmo resultado.
- **Blazor Server**
  - Componentes interativos com circuito SignalR. Poderoso para o AdminPortal (Fase 7), mas exagero para 2–3 telas de login e adiciona um modelo de execução com estado (circuito/websocket) ao servidor de identidade — mais para operar e proteger.

### 73. [Tenant no login] Como o login descobre o tenant do usuário? Hoje o schema tem email/username único GLOBAL (decisão da 6.1).

**Resposta:** Email global → tenant derivado (Recomendado)

Opções apresentadas:

- **Email global → tenant derivado (Recomendado)** ✓ **ESCOLHIDA**
  - Mantém o schema atual: o usuário digita email+senha, o tenant vem do registro (User.TenantId) — sem seletor de tenant, sem descoberta ambígua. Honra a decisão registrada da 6.1. Trade-off consciente: um mesmo email pertence a UM tenant (uma pessoa = uma organização); multi-tenant por pessoa fica como extensão futura se houver demanda real.
- **Email por tenant + tenant no request**
  - Unicidade de email passa a ser por (tenant, email) — mesma correção que fiz nos roles; o tenant chega na requisição de autorização (parâmetro/slug) e a tela de login opera naquele contexto. Permite a mesma pessoa em vários tenants, mas exige mudança de schema+migration e o client precisa informar o tenant antes do login. Contradiz a decisão/comentário da 6.1.
- **Tenant por subdomínio**
  - acme.securegate.… identifica o tenant antes do login; email único por tenant. UX limpa em produção, mas exige wildcard DNS/TLS e resolução de host — infra que a plataforma ainda não tem e que complica DEV/testes; melhor decidir junto do AdminPortal.

### 74. [Provisionamento] Como usuários são criados nesta fase?

**Resposta:** Provisionado por admin (Recomendado)

Opções apresentadas:

- **Provisionado por admin (Recomendado)** ✓ **ESCOLHIDA**
  - Sem auto-registro público: usuários são criados via API sob scope securegate:admin (o AdminPortal e operadores gerenciam), com hash de senha do Identity. Coerente com tenants/roles já sendo admin-managed; menor superfície de ataque (sem cadastro anônimo, ADR-0020). Seed de DEV cria um usuário demo para exercitar o login.
- **Auto-registro (self-service)**
  - Tela pública de cadastro que cria usuário + (qual tenant?). Abre superfície anônima (rate limit, verificação de email, anti-abuso) e esbarra na questão de a que tenant o novo usuário pertence — prematuro antes do AdminPortal definir o onboarding.

### 75. [Consent] Tela de consentimento (consent) para o authorization code agora?

**Resposta:** Pular p/ first-party, adiar tela (Recomendado)

Opções apresentadas:

- **Pular p/ first-party, adiar tela (Recomendado)** ✓ **ESCOLHIDA**
  - O AdminPortal (único client de curto prazo) é first-party confiável → ConsentType Implicit no OpenIddict: sem tela de consent. A tela só é construída quando existir um client de terceiros real — mesmo critério de 'backlog até demanda real' das fases anteriores (YAGNI). Refresh token/offline_access habilitado (o AdminPortal precisa de sessão durável).
- **Construir a tela de consent agora**
  - Fluxo OAuth completo com consent explícito desde já, inclusive para first-party. Mais fiel ao protocolo, mas adiciona uma tela + persistência de consentimento que nenhum client atual exercita — código sem consumidor no momento.

---

## Rodada 27

### 76. [Stack] Qual stack para o AdminPortal? É uma UI interativa (grids, filtros, formulários), não uma API — primeira do gênero na plataforma.

**Resposta:** Blazor Server (Recomendado)

Opções apresentadas:

- **Blazor Server (Recomendado)** ✓ **ESCOLHIDA**
  - C# ponta a ponta: reusa os clients NSwag (Secco.*.Client) direto, sem build JS nem BFF; tokens custodiados no SERVIDOR (nunca no browser, ADR-0020); interatividade rica (grids/filtros/paginacão) nativa. Trade-off: circuito SignalR com estado — um novo modelo de execucão a operar/proteger. Ideal para console interno de baixa escala.
- **Razor Pages / MVC**
  - Server-rendered request/response, o mais simples e sem circuito com estado. Porém grids/filtros interativos exigem JavaScript e plumbing manual que o Blazor dá de graça — mais código de borda para o mesmo resultado num console admin.
- **Blazor WebAssembly + BFF**
  - Sensacão de SPA, mas exige um Backend-for-Frontend para custodiar tokens (não expô-los no browser) + um segundo processo para operar. Mais pecãs e superfície para um console interno; melhor quando há exigência real de app offline/rich client.

### 77. [Chamadas] Como o AdminPortal chama as APIs de produto (LogStream, SecureGate)?

**Resposta:** Token do operador (on-behalf-of) (Recomendado)

Opções apresentadas:

- **Token do operador (on-behalf-of) (Recomendado)** ✓ **ESCOLHIDA**
  - O AdminPortal loga o operador via authorization code + PKCE (Fase 6.5) e chama as APIs COM o token DELE: cada acão carrega a identidade e as permissões reais (ADR-0021), e o produto autoriza no seu próprio boundary; a auditoria é a pessoa. Exige que o token do operador traga os scopes/audiences necessários (securegate:admin, logstream, catalog:*, authorization:read).
- **Token de serviço (client credentials)**
  - O AdminPortal age como máquina com scopes amplos. Mais simples de configurar, mas perde a autorizacão POR USUÁRIO no produto e o rastro de auditoria vira 'o AdminPortal', não a pessoa — contra o least-privilege da ADR-0020/0021.

### 78. [Operador] Quem é o usuário do AdminPortal?

**Resposta:** Console de operador cross-tenant (Recomendado)

Opções apresentadas:

- **Console de operador cross-tenant (Recomendado)** ✓ **ESCOLHIDA**
  - É o console do OPERADOR da plataforma: cria/gerencia tenants, provisiona usuários/roles em qualquer tenant e navega logs de qualquer tenant (um seletor de tenant dirige as views per-tenant). Coerente com 'gestão de tenants' (plural). O operador porta securegate:admin. Nuance a resolver na ADR: criar tenant é acão de plataforma, acima de um tenant — provavelmente um tenant 'plataforma' para operadores.
- **Admin por tenant**
  - Cada admin gerencia só o próprio tenant; autorizacão mais simples, mas NÃO cobre criar/gerenciar tenants (acão de plataforma) — empurraria o provisionamento de tenants para fora do AdminPortal, contradizendo o objetivo da fase.

### 79. [1ª entrega] Escopo da primeira entrega (7.1)?

**Resposta:** Fundacão + login + shell + 1 fatia fina (Recomendado)

Opções apresentadas:

- **Fundacão + login + shell + 1 fatia fina (Recomendado)** ✓ **ESCOLHIDA**
  - 7.1 = scaffold do produto + login OIDC (prova o authorization code/PKCE da 6.5) + shell autenticado (layout, seletor de tenant, health/logout) + UMA fatia real fim-a-fim (lista de tenants via SecureGate.Client) para provar o padrão. Depois: 7.2 identidade (users/roles/permissões), 7.3 logs por tenant, 7.4 gestão de bancos de tenant. Incremental, cada fatia com testes.
- **Slice maior na 1ª entrega**
  - 7.1 já com login + gestão completa de tenants + usuários de uma vez. Menos idas, porém primeira entrega grande, mais difícil de revisar e com mais chance de retrabalho antes do padrão estar provado.

---

## Rodada 28

### 80. [Navegação] Como o operador acessa a identidade de um tenant? (usuários e roles são POR tenant)

**Resposta:** Drill-in: página de detalhe do tenant (Recomendado)

Opções apresentadas:

- **Drill-in: página de detalhe do tenant (Recomendado)** ✓ **ESCOLHIDA**
  - Clicar na lista de tenants (7.1) abre /tenants/{id} com seções Usuários e Roles. O contexto de tenant fica explícito na URL, reusa a lista da 7.1 como ponto de entrada e é o modelo natural para identidade por-tenant. Deep-link/refresh funcionam.
- **Seletor global + páginas no menu**
  - Um tenant 'ativo' escolhido num seletor de topo dirige páginas dedicadas Usuários/Roles no menu. Menos cliques para alternar entre seções do mesmo tenant, mas o contexto vira estado implícito (some da URL, refresh/deep-link perdem o tenant).

### 81. [Usuários] Profundidade da gestão de USUÁRIOS na 7.2?

**Resposta:** Listar + criar (reusa endpoints existentes) (Recomendado)

Opções apresentadas:

- **Listar + criar (reusa endpoints existentes) (Recomendado)** ✓ **ESCOLHIDA**
  - Sem novos endpoints no SecureGate: lista usuários do tenant e cria (e-mail + senha inicial + roles). Cobre o essencial do provisionamento. Editar roles de um usuário e desativar entram numa fatia posterior, quando houver os endpoints — mantém a 7.2 focada no AdminPortal.
- **Também editar roles + desativar**
  - Gestão completa do usuário, mas exige NOVOS endpoints no SecureGate (ex.: PUT users/{id}/roles, desativar/lockout) — amplia a fase para Domain/Application/Api/contrato/testes do SecureGate além das telas. Mais retrabalho de revisão numa entrega só.

### 82. [Permissões] Como editar as PERMISSÕES de um role? (PUT idempotente — conjunto completo)

**Resposta:** Texto livre (uma permissão recurso:acao por linha) (Recomendado)

Opções apresentadas:

- **Texto livre (uma permissão recurso:acao por linha) (Recomendado)** ✓ **ESCOLHIDA**
  - Textarea; o AdminPortal envia o conjunto no PUT idempotente. Sem novo endpoint — a API já valida o formato recurso:acao e rejeita inválidas (400). Simples e suficiente; um seletor com catálogo entra se houver demanda real.
- **Seletor com catálogo de permissões conhecidas**
  - Checkboxes a partir do universo de permissões registradas. Melhor descoberta/validação, MAS exige um endpoint novo no SecureGate que liste as permissões — hoje elas são constantes em CADA produto (ADR-0003), não há catálogo central; expô-lo é uma decisão de arquitetura à parte.

---

## Rodada 29

### 83. [Acesso] Como o operador lê logs de QUALQUER tenant, dado o conflito de tenancy (claim vs header) e o gate por permissão por tenant?

**Resposta:** Token do operador, tenant-less para dados (Recomendado)

Opções apresentadas:

- **Token do operador, tenant-less para dados (Recomendado)** ✓ **ESCOLHIDA**
  - O token do operador de plataforma NÃO carrega claim tenant_id (operador não é 'de' um tenant de dados) — ele escolhe o tenant por requisição via X-Tenant-Id, usando o caminho 'sem claim → header' que a ADR-0005 JÁ permite (sem reformar a regra de conflito). A autorização concede ao papel platform-operator um conjunto READ-ONLY em qualquer tenant. Preserva auditoria por operador (o sub é a pessoa) e é DRY entre produtos. Custo: capacidade 'super-leitor' (só leitura) ampla, registrada em ADR.
- **Token de serviço read-only (client credentials)**
  - A leitura usa uma identidade de MÁQUINA do AdminPortal (caminho serviço-a-serviço, sem claim de tenant). Separa a capacidade de leitura da identidade do operador, mas a auditoria NO PRODUTO vira 'o AdminPortal' (mitigado por log no AdminPortal). Também precisa de um papel distinguido com read-set. Não preserva o on-behalf-of que guiou 7.1/7.2.

### 84. [Read-set] Onde o conjunto READ-ONLY do operador (log-entries:read etc.) é definido?

**Resposta:** Resolução especial no SecureGate (Recomendado)

Opções apresentadas:

- **Resolução especial no SecureGate (Recomendado)** ✓ **ESCOLHIDA**
  - A resolução role→permissions do SecureGate reconhece o papel distinguido (platform-operator) e devolve um read-set fixo (log-entries:read, log-processes:read, api-call-logs:read) para QUALQUER tenant. A autoridade de IAM decide (ADR-0021), produtos e SDK ficam inalterados, e há UM lugar para evoluir o read-set. O produto (LogStream) não sabe que é operador — só recebe permissões.
- **Papel semeado por tenant**
  - Um papel com as permissões de leitura é semeado em CADA tenant no provisionamento; resolução normal por (tenant, papel). Sem caso especial, mas espalha um conceito de plataforma no espaço de papéis de todo tenant e concede leitura a quem for atribuído a ele dentro do tenant — mais superfície e ruído.

### 85. [Fatia] Escopo da tela de logs na 7.3 (quais logs primeiro)?

**Resposta:** Log geral (log-entries) primeiro (Recomendado)

Opções apresentadas:

- **Log geral (log-entries) primeiro (Recomendado)** ✓ **ESCOLHIDA**
  - A fatia fim-a-fim: listar/buscar log-entries de um tenant (a partir do drill-in), paginado, com filtros básicos (nível, período). Prova o padrão de leitura cross-tenant com o menor escopo; processos e ApiCallLogs entram como incrementos depois.
- **Os três de uma vez (entries + processos + api-call-logs)**
  - Cobertura completa dos três tipos de log numa entrega. Mais útil de imediato, porém tela maior e mais superfície para revisar antes de o padrão cross-tenant estar provado.

---

## Rodada 30

### 86. [Produto] Como o operador informa o PRODUTO ao cadastrar/rotacionar o banco de um tenant?

**Resposta:** Texto livre (Recomendado)

Opções apresentadas:

- **Texto livre (Recomendado)** ✓ **ESCOLHIDA**
  - Um input de produto (kebab-case, ex.: logstream); a API já valida o formato (400 se inválido). Sem novo endpoint e consistente com a edição de permissões da 7.2. Ao 'rotacionar' um banco existente, o campo vem pré-preenchido a partir da lista de Products do tenant.
- **Lista fixa de produtos conhecidos**
  - Dropdown com os produtos multi-tenant (hoje: logstream). Menos erro de digitação, mas a lista precisa vir de algum lugar — ou hardcoded no AdminPortal (acopla ao catálogo de produtos) ou de um endpoint novo no SecureGate que liste os produtos com scope catalog:* semeados. Mais superfície para um ganho pequeno agora.

### 87. [Escopo] Escopo da gestão de bancos na 7.4?

**Resposta:** Cadastrar/rotacionar (reusa o endpoint) (Recomendado)

Opções apresentadas:

- **Cadastrar/rotacionar (reusa o endpoint) (Recomendado)** ✓ **ESCOLHIDA**
  - Mostra os produtos que têm banco (lista Products do tenant, sem revelar connection strings — write-only, ADR-0020) e permite cadastrar/rotacionar via o PUT idempotente existente. Cobre o essencial do provisionamento; remover banco entra depois, quando houver o endpoint. Mantém a 7.4 só no AdminPortal.
- **Também remover/descadastrar banco**
  - Gestão completa, mas exige um endpoint NOVO no SecureGate (DELETE do banco de um tenant/produto) — amplia a fase para Domain/Application/Api/contrato/testes do SecureGate. Remover um banco é destrutivo (o produto perde a resolução do tenant) — melhor tratar com cuidado numa fatia própria.

---

## Rodada 31

> **Rodada retroativa consolidada a partir do roadmap** (`docs/roadmap.md`, Fase 8) —
> diferente das rodadas 1–30, não veio de um transcript de sessão com AskUserQuestion.
> As perguntas/respostas abaixo reconstroem as decisões já registradas no roadmap e no
> `CLAUDE.md` para a Fase 8 (Secco.NotificationHub); "opções apresentadas" aqui resume as
> alternativas que o roadmap já contrasta implicitamente, não uma lista literal exibida ao
> usuário no momento da decisão.

### 88. [Escopo v1] O NotificationHub nasce com quantos canais e quanto de motor de templates?

**Resposta:** Só e-mail, sem motor de templates (Recomendado)

Opções apresentadas:

- **Só e-mail, sem motor de templates (Recomendado)** ✓ **ESCOLHIDA**
  - Decisão (2026-07-16, roadmap Fase 8): v1 enxuto e desacoplado — um único canal (e-mail), com uma abstração de canal interna já pronta para um 2º canal futuro, mas sem prever a forma. Sem motor de templates: o chamador manda assunto/corpo prontos. Sem acoplamento ao SecureGate — o chamador resolve/informa o destinatário diretamente.
- **E-mail + templates desde já**
  - Entregar um motor de template (placeholders, layouts) junto do canal de e-mail. Mais completo para adoção imediata, porém é superfície e decisão de design (qual linguagem de template? versionamento?) sem consumidor real que a justifique — YAGNI na v1.
- **Múltiplos canais desde já (e-mail + SMS/push)**
  - Cobrir mais de um canal de entrega externo na fundação. Adiantaria trabalho que nenhum adotante pediu ainda; a abstração de canal interna já deixa a porta aberta para o 2º canal quando houver demanda real.

### 89. [Background] Como o envio assíncrono de e-mail é processado?

**Resposta:** `IBackgroundJobScheduler` novo no SDK, Hangfire/SQL Server no banco de plataforma (Recomendado)

Opções apresentadas:

- **`IBackgroundJobScheduler` novo no SDK, Hangfire/SQL Server no banco de plataforma (Recomendado)** ✓ **ESCOLHIDA**
  - Fase 8.2: primeiro consumidor real da Camada 2 da ADR-0015. `Secco.SDK.AspNetCore` ganha `IBackgroundJobScheduler`/`AddSeccoBackgroundJobs()`; Hangfire usa storage SQL Server no banco de **plataforma** do produto (nunca por tenant — fila é infraestrutura, não dado de tenant); `TenantJobRunner` restaura o tenant no escopo automaticamente antes do job rodar, então o job nunca chama `SetTenant` sozinho. `[AutomaticRetry(Attempts = 5)]` fixado no runner — retry é decisão de plataforma, não por job.
  - Broker de mensageria (ADR-0015 Camada 3) segue adiado: só abre com um caso real de multi-produtor/multi-consumidor.
- **Broker de mensageria (Camada 3) já nesta fase**
  - Abriria a Camada 3 da ADR-0015 antes de qualquer produto ter um cenário real de multi-produtor/multi-consumidor — contradiz a régua de "broker só com ADR nova e demanda comprovada" já registrada.
- **Nativo (`BackgroundService` in-process, sem persistência)**
  - Mais simples, mas envio de e-mail precisa de retry e visibilidade de status (`Pending`/`Sent`/`Failed`) — exatamente o caso que a ADR-0015 reserva para a Camada 2 (Hangfire), não para o nativo (Camada 1, só manutenção in-process sem persistência).

### 90. [Biblioteca SMTP] Qual biblioteca envia o e-mail de fato?

**Resposta:** MailKit (Recomendado)

Opções apresentadas:

- **MailKit (Recomendado)** ✓ **ESCOLHIDA**
  - `System.Net.Mail.SmtpClient` está obsoleto pela própria Microsoft; MailKit é o substituto padrão da comunidade .NET, ativamente mantido. `docker-compose.yml` (8.3) ganhou MailHog como SMTP fake local para dev/testes (portas 1025/8025), sem depender de um provedor externo real.
- **`System.Net.Mail.SmtpClient`**
  - Nativo do BCL, zero dependência nova — porém obsoleto e sem suporte a mecanismos modernos (STARTTLS robusto, autenticação atual); descartado por ser tecnologia desencorajada pelo próprio mantenedor.

### 91. [Reforma do contrato] Como o produto passa a aceitar múltiplos canais numa única chamada?

**Resposta:** `POST /notifications` reformado para `channels: [...]` (Recomendado)

Opções apresentadas:

- **`POST /notifications` reformado para `channels: [...]` (Recomendado)** ✓ **ESCOLHIDA**
  - Fase 8.4: o endpoint aceita `channels: ["email", "in_app"]` numa chamada só — cada canal cria o registro correspondente. Reforma aceita porque o produto nasceu na mesma sessão/fase, sem consumidor real ainda travado no shape anterior (sem breaking change relevante).
- **Endpoint novo por canal (`POST /in-app-notifications` separado para criar)**
  - Manteria o contrato de e-mail intocado e criaria um endpoint de criação próprio para in-app. Evita reformar um contrato existente, porém obriga o chamador a duas chamadas para uma notificação que quer os dois canais, e duplica validação de destinatário/usuário entre dois endpoints.

### 92. [Modelagem] O canal in-app reusa a entidade `Notification` (e-mail) ou ganha entidade própria?

**Resposta:** Entidade `InAppNotification` própria (Recomendado)

Opções apresentadas:

- **Entidade `InAppNotification` própria (Recomendado)** ✓ **ESCOLHIDA**
  - Ciclo de vida diferente do e-mail: lido/não lido, sem status de entrega (`Pending`/`Sent`/`Failed` não fazem sentido para um item de inbox). Entidades deliberadamente separadas — a `Notification` de e-mail fica intocada. Novos endpoints `GET /api/v1/in-app-notifications` (não lidas), `GET .../count` (para o sino do header, sem lista completa) e `POST .../{id}/read`, com permissões próprias (`in-app-notifications:read`/`write`, ADR-0021).
- **Campo de canal na `Notification` existente**
  - Uma tabela só, com `Channel` discriminando e-mail vs in-app. Menos uma entidade, porém mistura dois ciclos de vida (status de entrega vs lido/não lido) na mesma tabela — colunas mortas para um lado ou outro, e a auditoria (ADR-0020) fica mais confusa sobre o que cada coluna significa.

### 93. [Acoplamento] `userId`/`recipient` devem ser derivados um do outro (ex.: via SecureGate) ou informados independentemente?

**Resposta:** Campos independentes, sem acoplar ao SecureGate (Recomendado)

Opções apresentadas:

- **Campos independentes, sem acoplar ao SecureGate (Recomendado)** ✓ **ESCOLHIDA**
  - `userId` (canal in-app) e `recipient` (e-mail) seguem campos independentes no request — o Hub não resolve e-mail a partir de `userId` nem vice-versa. Mantém a decisão da 8.2 (Fase 8, 2026-07-16) de não acoplar ao SecureGate: o chamador já resolve/informa o destinatário/usuário.
- **Resolver `recipient` a partir de `userId` via SecureGate**
  - O Hub consultaria o SecureGate para descobrir o e-mail do usuário a partir do `userId`. Mais conveniente para o chamador, porém reintroduz o acoplamento que a decisão de 2026-07-16 explicitamente rejeitou (o Hub não conhece SecureGate) e faria o produto depender de outro serviço estar disponível só para montar um registro de notificação.


## Rodada 32

> Origem: revisão geral de segurança de 2026-07-18 (achado MÉDIO: connection strings de
> tenant em texto claro no banco de plataforma do SecureGate). Resultou na **ADR-0025**.

### 94. [Segurança] Como proteger as connection strings de tenant em repouso no banco de plataforma?

**Resposta:** Cifragem na aplicação — AES-256-GCM com chave mestra via configuração (Recomendado)

Opções apresentadas:

- **Cifragem na aplicação (AES-256-GCM, chave via configuração) (Recomendado)** ✓ **ESCOLHIDA**
  - Cifra no write, decifra só no caminho do catálogo; formato versionado `secco-enc:v1:...`; legado em claro convergido por migração idempotente no startup; fail-fast de chave em Production espelhando a `DevelopmentSigningKey`. Neutraliza backup/dump nos DOIS providers (Postgres não tem TDE nativo). Custo: gestão da chave vira nossa — perda da chave = catálogo inoperante; comprometimento total do host (chave + banco) não é coberto.
- **Delegar à infra (TDE / disco cifrado / backup cifrado)**
  - Zero código, mas o produto é adotável on-prem via NuGet — a proteção viraria esperança de deployment, não garantia do produto; TDE não cobre PostgreSQL; não protege contra acesso SQL lógico. Mantida como defesa em profundidade RECOMENDADA na documentação de deploy, não como a decisão.
- **Data Protection API do ASP.NET**
  - Sem dependência nova, porém ciphertext atrelado ao key ring (perda do ring = perda de tudo), rotação automática do ring complica backup/portabilidade e o formato é opaco. Menos controle que a opção escolhida pelo mesmo custo.
- **Cofre externo (Key Vault / Vault) — guardar só referência**
  - Proteção mais forte, mas dependência pesada que contradiz a adoção independente/on-prem simples da v1. Registrada como evolução futura via nova ADR.

---

## Rodada 33

> Origem: federação de identidade com o diretório do cliente (2026-07-19). Resultou na **ADR-0026**.
> **Bloco consolidado a posteriori** a partir da seção "Alternativas avaliadas" da ADR-0026 — as
> perguntas desta rodada não foram transcritas na época. As opções abaixo são as que a ADR
> registra, não uma reconstrução de memória.

### 95. [Federação] Como federar a autenticação com o Active Directory / Entra ID do cliente sem abrir mão do SecureGate como emissor único?

**Resposta:** App registration multi-tenant única da plataforma

Opções apresentadas:

- **App registration multi-tenant única da plataforma** ✓ **ESCOLHIDA**
  - Um único app (do adotante da plataforma) no endpoint `organizations`; cada empresa cliente consente o app no próprio diretório (admin consent). Um esquema OIDC estático, nenhum segredo de tenant custodiado. Federação é só autenticação — tokens do Entra nunca chegam aos produtos.
- **App registration por tenant**
  - Cada tenant registra um app próprio no seu Entra e o SecureGate guarda client id/secret por tenant. Exige esquemas OIDC dinâmicos por tenant (complexidade real no ASP.NET Core) e custódia de segredos de terceiros no banco de plataforma. Descartada na v1; evolução possível por nova ADR.
- **LDAP contra AD on-premises**
  - A tela de login validaria usuário/senha por LDAP. Descartada na v1: a senha do diretório do cliente passaria pelo SecureGate (custódia transitória de credencial alheia, ADR-0020), exige conectividade de rede com o DC do cliente e configuração LDAPS correta por tenant. Entraria por nova ADR se um adotante on-prem real exigir.

---

## Rodada 34

> Origem: ambiente de desenvolvimento no VS Code e consolidação do Docker Compose (2026-08-20,
> commit `573bb29`). Não gerou ADR — é configuração de repositório, não decisão arquitetural.
> **Bloco consolidado a posteriori** a partir da entrada correspondente do roadmap.
> Na mesma rodada firmou-se a convenção de portas locais: API a partir de 4001, serviço de tela a
> partir de 5001, HTTP = HTTPS + 100.

### 96. [Compose] Um `docker-compose.yml` por produto ou um único na raiz com profiles?

**Resposta:** Um único na raiz com profiles

Opções apresentadas:

- **Um `docker-compose.yml` na raiz com profiles** ✓ **ESCOLHIDA**
  - `up -d` sobe só a infra (o que o F5 do VS Code precisa), `--profile <produto>` sobe um produto isolado, `--profile all` sobe os três com um SQL Server só. Elimina a disputa por 1433/8080 que tornava impossível subir dois produtos ao mesmo tempo.
- **Manter os três composes por produto, remapeando portas**
  - Mudança menor, mas mantém três arquivos divergindo e obriga o dev a saber de cor qual porta cada um usa; a infra compartilhada continuaria duplicada em três lugares.

---

## Rodada 35

> Origem: design do `Secco.SDK.Testing` e da generalização de seleção de provider (2026-08-26).
> Resultou na **ADR-0027**; design completo em
> `docs/superpowers/specs/2026-08-26-secco-sdk-testing-design.md`.
> **Bloco consolidado a posteriori** a partir da seção "Decisões tomadas nesta rodada" da spec.

### 97. [Infraestrutura de teste] Cada suíte sobe o próprio SQL Server, ou as suítes compartilham uma instância?

**Resposta:** Instância isolada por suíte, com override por variável de ambiente

Opções apresentadas:

- **Instância isolada por suíte + override por `SECCO_TEST_SQLSERVER`** ✓ **ESCOLHIDA**
  - Sem a variável, cada suíte sobe o próprio container exatamente como hoje: o CI não muda e continua hermético. Com a variável preenchida, a base usa a instância apontada e não sobe container — é o caminho para máquinas onde N containers de SQL Server saturam o Docker.
- **Container compartilhado entre suítes**
  - Era a direção definida em 2026-07-18, **revista nesta rodada**: o desktop roda a solução inteira em paralelo sem esforço, então o compartilhamento deixou de ser necessário e custaria acoplamento entre suítes.
- **`WithReuse(true)` do Testcontainers**
  - Descartada explicitamente: o Ryuk não reapeia containers reusados, então o lixo se acumula na máquina do dev até limpeza manual.

### 98. [Helper de configuração] O `BindSection`, copiado em quatro produtos, é extraído para o SDK ou apagado?

**Resposta:** Apagado — contraria o enunciado do backlog, deliberadamente

Opções apresentadas:

- **Apagar** ✓ **ESCOLHIDA**
  - `AddOptions<T>().BindConfiguration()` já faz o bind lazy que motivou o helper, e o SecureGate já usa a forma nativa. Extrair para o SDK preservaria um helper que a plataforma não precisa ter.
- **Extrair para o SDK (o que o item de backlog mandava)**
  - Removeria a duplicação sem remover o conceito — quatro cópias virariam uma, mas ainda seria API própria competindo com a nativa do ASP.NET Core.

### 99. [Seleção de provider] O `DatabaseProviderConfigurator` vai para o `Secco.SDK.EntityFrameworkCore` como está?

**Resposta:** Não — vira um seletor por receita, sem dependência de engine

Opções apresentadas:

- **Seletor por receita** ✓ **ESCOLHIDA**
  - O produto declara o que aplicar (`UseSqlServer`/`UseNpgsql` com o próprio assembly de migrations) e o SDK só seleciona. Zero dependência de provider adicionada ao pacote publicado; cada produto mantém o próprio enum, que o bind de configuração já valida.
- **Mover o configurator como está (o que o item de backlog mandava)**
  - Ele chama `UseSqlServer`/`UseNpgsql`, e o `Secco.SDK.EntityFrameworkCore` é publicado declaradamente agnóstico de provider (comentário no csproj + cláusula da ADR-0018). Mover como está acoplaria o pacote aos dois engines.

---

## Rodada 36

> Origem: reanálise geral do projeto de 2026-08-29 — build, testes e levantamento de pendências
> pós-Fase 8. Bloco transcrito da própria rodada, não consolidado.

### 100. [Template] O recurso Sample do template deve ensinar o padrão de permissões (ADR-0021) ou o template documenta a exceção?

**Resposta:** Ensinar o padrão (Recomendado)

Opções apresentadas:

- **Ensinar o padrão (Recomendado)** ✓ **ESCOLHIDA**
  - Criar `SampleServicePermissions` e aplicar `RequireAuthorization` nos 3 endpoints, como LogStream/SecureGate/NotificationHub fazem. Reforça o "sem exceção" da ADR-0021 e resolve de tabela o token sem `role` na factory de teste. Custo: mexe no contrato OpenAPI e no client do template.
- **Documentar a exceção**
  - O template continuaria só com a `FallbackPolicy`, e a skill/ADR-0021 ganharia ressalva escrita explicando que o template ensina o mínimo e o produto adiciona permissões. Menos código, mas o "sem exceção" viraria "com uma exceção".

### 101. [Escopo] Até onde ir na rodada de correções?

**Resposta:** Bugs + docs + itens pequenos (Recomendado)

Opções apresentadas:

- **Bugs + docs + itens pequenos (Recomendado)** ✓ **ESCOLHIDA**
  - Indentação do template, permissões no template, `Secco.NotificationHub.Client` publicável, toda a documentação, ADR-0026 ratificada e ADR-0027 escrita. O `Secco.SDK.Testing` fica para uma rodada dedicada, com plano próprio — é a entrega maior da branch e merece PR limpo.
- **Tudo, incluindo o SDK.Testing**
  - A mesma lista mais a implementação completa da spec (base de factory, migração dos 5 consumidores, seletor de provider, empacotamento). Rodada longa, com revisão fatia a fatia.
- **Só bugs + docs**
  - Deixaria o client publicável e as permissões do template para depois.

### 102. [Processo] Delegação das tarefas desta rodada a subagentes

**Resposta:** Aprovar o plano (Recomendado)

Opções apresentadas:

- **Aprovar o plano (Recomendado)** ✓ **ESCOLHIDA**
  - `haiku` para o mecânico (indentação do template; client publicável replicando o padrão do LogStream), `sonnet` para implementação (permissões no template). Design, documentação arquitetural e revisão ficam com o modelo principal.
- **Só o mecânico em haiku**
  - O modelo principal implementaria as permissões diretamente. Mais caro, menos ida e volta de revisão.
- **Sem subagentes**
  - Tudo no modelo principal. Mais caro, mas sem risco de drift entre o que a spec diz e o que o subagente entende.

### 103. [Escopo] Ordem de ataque das issues de adotante

**Resposta:** #1 e depois #4

Opções apresentadas:

- **#1 agora (Recomendado)**
  - Implementar o sink da ADR-0008: único `blocker`, único com desenho já ratificado.
- **#4 primeiro**
  - Fechar a decisão do console de operação antes de qualquer código, já que ela destrava a #3.
- **#1 e depois #4** ✓ **ESCOLHIDA**
  - O blocker até o fim, com testes e PR, e na sequência a rodada de decisão da #4.
- **Só triagem**
  - Mapa das issues e nada mais.

### 104. [Arquitetura] Onde vive o `AddLogStream()`

**Resposta:** Pacote novo `Secco.SDK.Logging` (Recomendado)

Opções apresentadas:

- **Pacote novo `Secco.SDK.Logging` (Recomendado)** ✓ **ESCOLHIDA**
  - `Secco.SDK.AspNetCore` fica limpo e quem não usa LogStream não arrasta o client. Custo: mais um pacote publicável (tag `sdk-logging/v`).
- **Dentro do `Secco.SDK.AspNetCore`**
  - Nenhum pacote novo, mas o SDK passaria a depender de um produto: todo consumidor do SDK — inclusive o próprio `Secco.LogStream.Api` — arrastaria o `Secco.LogStream.Client`.
- **Dentro do `Secco.LogStream.Client`**
  - Sem pacote novo, mas o enriquecimento precisa de `ICorrelationContext`/`ITenantContext` e o client passaria a depender do SDK; além disso a ADR-0008 diz "provider do SDK".

### 105. [Arquitetura] Como o sink obtém o token de máquina

**Resposta:** Promover o handler para o SDK (Recomendado)

Opções apresentadas:

- **Promover o handler para o SDK (Recomendado)** ✓ **ESCOLHIDA**
  - `SecureGateClientCredentialsHandler` vira `Secco.SDK.AspNetCore.Authentication.SeccoClientCredentialsHandler` — é OAuth 2 puro contra `/connect/token`, não contrato de produto. O `Secco.SecureGate.Client` passa a consumi-lo.
- **`Secco.SDK.Logging` depende do `Secco.SecureGate.Client`**
  - Reusaria o handler onde estava, mas amarraria o sink de log ao pacote de identidade.
- **O produto configura o `HttpClient`**
  - Devolveria ao produto exatamente o boilerplate de que a issue #1 reclama.

### 106. [Design] Log emitido sem tenant resolvido

**Resposta:** Tenant de plataforma opcional (Recomendado)

Opções apresentadas:

- **Tenant de plataforma opcional (Recomendado)** ✓ **ESCOLHIDA**
  - `Secco:LogStream:PlatformTenantId`: configurado, recebe os logs sem tenant; ausente, essas entradas são descartadas com contador.
- **Descartar sempre**
  - Mais simples, mas erro de startup nunca chegaria ao LogStream.
- **Tenant de plataforma obrigatório**
  - Nada se perderia, mas todo adotante teria de provisionar um tenant só para ligar o log.

### 107. [Contrato] Correlação por item no batch do LogStream

**Resposta:** Sim, `CorrelationId` opcional no payload (Recomendado)

Opções apresentadas:

- **`CorrelationId` opcional no payload (Recomendado)** ✓ **ESCOLHIDA**
  - O endpoint `/batch` derivava a correlação do header e a aplicava a todos os itens; uma fila que acumula logs de requisições diferentes perderia o enriquecimento. Mudança aditiva, sem `/v2` (ADR-0009).
- **Agrupar a fila por `(tenant, correlação)`**
  - Zero mudança de contrato, mas em pico daria quase um POST por requisição da aplicação — o que derrota o propósito do batch.

### 108. [Escopo] Nome do serviço: prefixo na mensagem ou coluna

**Resposta:** Campo agora, e a issue #2 junto

Opções apresentadas:

- **Campo agora, com a #2 junto** ✓ **ESCOLHIDA**
  - Prefixar a mensagem repetiria, para serviço e categoria, a mesma crítica que a #2 faz ao ator: dado dentro do texto não é filtrável. O campo obriga migration nos dois engines e regeneração de contrato — o mesmo custo que a #2 paga, então as duas vão numa passada só.
- **Prefixo `[serviço]` na mensagem, #2 depois**
  - Entrega mais rápida do sink, com dívida explícita e uma segunda migration mais adiante.

### 109. [Arquitetura] Onde vive a trilha de auditoria

**Resposta:** Recurso novo no LogStream (Recomendado)

Opções apresentadas:

- **Recurso novo no LogStream (Recomendado)** ✓ **ESCOLHIDA**
  - `AuditEntry` própria, com endpoints, permissões e retenção próprias. Reusa os dois providers de banco, o client publicado e a leitura cross-tenant do operador (ADR-0024). É para onde o adotante inclinava.
- **Produto `Secco.Audit` separado**
  - Isolamento total, ao custo de um produto de quatro camadas inteiro — banco, migrations nos dois engines, client, CI, Docker — para uma entidade.
- **Campos novos no `LogEntry`**
  - O mais barato, mas misturaria dado com prazo legal e dado de diagnóstico na mesma tabela e na mesma retenção.

### 110. [Design] Retenção depois da auditoria

**Resposta:** Por classe de dado, auditoria não expira por padrão (Recomendado)

Opções apresentadas:

- **Por classe de dado (Recomendado)** ✓ **ESCOLHIDA**
  - `AuditDefaultDays`/`AuditDaysByTenant` ao lado dos existentes; nulo = auditoria nunca expira. Preserva a postura fail-safe que já existia. Descartado um `DaysByResource` genérico: são duas classes de dado com prazos qualitativamente diferentes, não N recursos com prazos arbitrários.
- **Auditoria fora do worker no v1**
  - Menos código, mas a trilha cresceria sem nenhum caminho de expurgo.

### 111. [Design] IP e user agent no `AuditEntry`

**Resposta:** Não no v1 (Recomendado)

Opções apresentadas:

- **Não no v1 (Recomendado)** ✓ **ESCOLHIDA**
  - Dado pessoal com peso de LGPD e sem consumidor declarado; quem precisar põe em `Metadata` conscientemente.
- **Sim, campos próprios**
  - É o que uma trilha corporativa costuma pedir, mas traria obrigação de LGPD para dentro do LogStream desde o v1.

### 112. [Design] O que mais entra no `LogEntry` nesta migration

**Resposta:** `ServiceName` + `Category` (Recomendado)

Opções apresentadas:

- **`ServiceName` + `Category` (Recomendado)** ✓ **ESCOLHIDA**
  - Filtrar por serviço e por categoria é o básico de qualquer consulta de log, e a migration ia acontecer de qualquer jeito.
- **Só `ServiceName`**
  - Resolveria a ADR-0008 e nada mais.
- **`ServiceName` + `Category` + tipo da exceção**
  - Útil em triagem, mas é uma terceira coluna sem consumidor pedindo agora.

### 113. [Design] Ingestão de auditoria: síncrona ou assíncrona

**Resposta:** Síncrona, `201 Created` (decidida na implementação e ratificada)

Os outros três recursos do LogStream respondem `202` e persistem atrás de uma fila com descarte controlado. Para diagnóstico é a decisão certa: perder um log num pico é melhor que derrubar o produto. Para um registro que existe por obrigação legal é a decisão errada — ele sumiria sem ninguém saber. Consequência assumida e registrada: LogStream indisponível **bloqueia quem audita**, ao contrário de quem loga. Alternativa descartada: manter a assincronia e aceitar perda silenciosa, o que esvaziaria metade do sentido da issue #2.

### 114. [Segurança] `audit-entries:read` no read-set do `platform-operator`

**Resposta:** Entra (decidida na implementação e ratificada)

O operador de plataforma já lê o log de qualquer tenant por caso especial da ADR-0024. Um recurso de log fora do read-set simplesmente não apareceria no AdminPortal. Registrado como escolha consciente, e não como herança automática: a trilha de auditoria é mais sensível que o log de diagnóstico. Fica também registrado o que **não** foi feito: a trilha é append-only apenas por ausência de endpoint de escrita — quem tem acesso ao banco altera. Resistência a adulteração (hash chain, assinatura) exige ADR nova.

### 115. [Processo] Delegação desta rodada a subagentes

**Resposta:** Aprovar os dois subagentes `sonnet`

Primeiro subagente: promoção do handler de client credentials e esqueleto do `Secco.SDK.Logging`. Segundo: schema, contrato e testes do LogStream (colunas novas no `LogEntry`, recurso `AuditEntry`, retenção por classe, migrations nos dois engines, regeneração de `openapi.json` e client). `sonnet` e não `haiku` porque as duas fatias tocam código publicado e contrato. O modelo principal ficou com o desenho, o núcleo do sink (contexto ambiente, fila, logger, dispatcher, guarda anti-recursão), a fatia do SecureGate e a revisão.

### 116. [Arquitetura] Onde vive o console de operação — o significado de "todos os tenants"

**Resposta:** Cada instalação é soberana; o AdminPortal permanece com papel redefinido

A issue [#4](https://github.com/rafsecco/secco-platform/issues/4) apresentava três alternativas (manter o AdminPortal, migrar para a intranet, virar CLI) e nenhuma delas era a pergunta certa. O que travava era **o significado de "administrar todos os tenants"**, que tinha três leituras com arquiteturas diferentes: SaaS operado pela Secco, auto-hospedado puro, ou instalação com vários tenants.

A resposta é a terceira: a Intranet é um produto que empresas **baixam e rodam por conta**, e a multi-tenancy existe para que a empresa desenvolva **outros produtos seus** sobre SecureGate e LogStream. Não é o portal da Secco — é o portal da empresa que adotou; e a empresa pode implantar só o SecureGate ou só o LogStream, sem tenancy.

Isso encolheu o problema que a issue chamava de "duas identidades incompatíveis": sob esta leitura não são identidades de mundos diferentes, é hierarquia dentro de uma instalação (admin de instalação × admin de tenant) — o modelo `cluster-admin`/`namespace-admin`.

Opções apresentadas e o que decidiu cada uma:

- **AdminPortal permanece** ✓ **ESCOLHIDA**, mas com papel **redefinido**: deixa de ser "o console da plataforma" e passa a ser o console mínimo para quem adota **sem** a Intranet. Preserva "produtos adotáveis de forma independente" (primeira linha do `CLAUDE.md`).
- **Aposentar e migrar para a Intranet** — descartada. Exigiria ADR nova para a identidade dupla e, na prática, **reescrita**: a Intranet é MVC (`AddControllersWithViews`) e o AdminPortal é Blazor Server. Não é mover código.
- **CLI de operação** — descartada. O AdminPortal tem 1222 linhas, 4 páginas, sem domínio nem banco: reescrever custa mais que manter. Além disso poria a credencial privilegiada da [#3](https://github.com/rafsecco/secco-platform/issues/3) na máquina de quem opera.

Decisões acessórias da mesma rodada:

- **Elevação explícita** resolve o token sem tocar em ADR: para ler log cross-tenant, a aplicação pede ao SecureGate um segundo token — sem `tenant_id`, escopo só `logstream`, só leitura, TTL curto, sem refresh — usado apenas naquela área. Privilégio como **ato**, não estado. Formato inspirado no RFC 8693 para não inventar protocolo (o adotante planeja pentest).
- **Multi-tenancy vale mesmo sem console central**, mas com perda: ela compra SSO real (uma identidade por pessoa em todos os produtos da empresa), um lugar só para procurar log, e uma superfície única de operação. Só a terceira depende de UI central — e é justamente a que falta, o que reposiciona a #3 como a perna que falta do modelo.
- **Dono da #3 definido sem discussão nova**: a ADR-0007 do `secco-intranet` já determina que criar database, criar login e conceder permissão são capacidades **da plataforma**, que custodia o catálogo cifrado (ADR-0025). O provisionamento vive no **SecureGate**; qual UI o chama volta a ser detalhe reversível.
- **ADR adiada de propósito**: a decisão afeta 2+ produtos e é difícil de reverter, então merece ADR — a ser escrita quando a área administrativa da Intranet começar, para nascer ancorada em código e não em intenção. **Cumprido: a ADR-0030 saiu em 2026-09-12**, disparada pelo início daquela área (ADR-0008 do `secco-intranet`).

### 117. [Segurança] "Acessar como" — quem pode representar quem

**Resposta:** Apenas o admin do tenant, estritamente intra-tenant

Levantado na mesma conversa e movido para issue própria ([#6](https://github.com/rafsecco/secco-platform/issues/6)) por ser decisão de segurança independente da fronteira do console. O operador de instalação (`platform-operator`) **não** ganha o recurso: ele já tem leitura cross-tenant de log, e somar representação de usuário a uma identidade sem `tenant_id` abriria caminho para dado de negócio de qualquer tenant — o oposto do que a ADR-0024 fez ao restringi-lo a um read-set fixo de logs.

Sete regras registradas como escopo inicial, sendo as três primeiras as que impedem os ataques clássicos: token carrega o `sub` do alvo **e** um claim de ator (`act`, RFC 8693) — sem isso não há não-repúdio; somente leitura por padrão; hierarquia verificada **no servidor** contra o cadastro, nunca por parâmetro do cliente. Mais: nunca representar privilégio igual ou maior, sempre no mesmo tenant, TTL curto sem refresh com faixa visível, e início/fim/ações na trilha de auditoria.

Registrada também a alternativa mais barata, para reavaliação antes de construir: uma tela de diagnóstico que **mostra** as permissões efetivas e o menu resolvido do usuário resolve boa parte dos casos de suporte com uma fração da superfície de ataque.

### 118. [Arquitetura] Como o provisionamento de banco executa

**Resposta:** Script sempre disponível + automação opt-in (Recomendado)

Opções apresentadas:

- **Script sempre + automação opt-in (Recomendado)** ✓ **ESCOLHIDA**
  - O SecureGate gera o SQL correto e um DBA aplica; com a credencial declarada em configuração, ele mesmo executa. Sem a seção, a automação não existe (fail-closed). Motivo decisivo: muitos DBAs corporativos jamais concedem `dbcreator` a uma aplicação, e um recurso que só funciona com esse privilégio não serviria a esses adotantes — já o script serve, e serve com privilégio mínimo por construção.
- **Só automação, via job em background**
  - Mais simples de explicar, mas exigiria a credencial privilegiada para o recurso existir.
- **Só geração de script**
  - O mais seguro e rápido de entregar, mas não resolveria o "tenant novo entra", que é metade da issue.
- **Deployable separado só para provisionar**
  - Melhor isolamento de todos, ao custo de mais um deployable, mais um pipeline e mais uma peça para o adotante operar.

### 119. [Arquitetura] Execução síncrona ou job em background

**Resposta:** Síncrono — contrariando a descrição da opção escolhida em 118

A opção 118 dizia "job em background (Hangfire, fora do request path)". Ao desenhar, a assincronia não entregava a segurança que a frase prometia: a credencial privilegiada fica no mesmo processo de qualquer forma — o job moveria *quando* ela é usada, não *onde* mora. O que de fato protege é a automação ser opt-in, o endpoint exigir `securegate:admin` e a conexão privilegiada existir só durante a operação. Some-se que criar database leva segundos e que repetir DDL automaticamente é mais perigoso que útil (uma criação parcial repetida é pior que um erro visível ao operador).

Somar Hangfire ao SecureGate — que não o tinha — custaria banco de plataforma novo, dependência nova e mais uma peça para o adotante operar, em troca de uma garantia que não se realiza. A divergência foi levantada explicitamente antes de implementar e ratificada.

### 120. [Escopo] Engines e escopo do provisionamento

**Resposta:** SQL Server primeiro; provisionamento + painel de bancos

Opções apresentadas para engine:

- **SQL Server primeiro, Postgres depois (Recomendado)** ✓ **ESCOLHIDA**
  - O DDL diverge muito entre os dois (`CREATE LOGIN` + usuário no banco vs `CREATE ROLE` + `GRANT`), cada um com armadilhas próprias de identificador e permissão. Esta é a parte mais perigosa do sistema: um engine bem feito e provado vale mais que dois pela metade. A abstração nasce com dois implementadores previstos.
- **Os dois de uma vez**
  - Paridade imediata, dobrando a superfície de teste da parte mais perigosa numa entrega só.

Opções apresentadas para escopo:

- **Provisionamento + painel de bancos (Recomendado)** ✓ **ESCOLHIDA**
  - O painel é barato e não precisa de credencial privilegiada: o catálogo já sabe tenant e banco, e o estado vivo sai de sondagem com a conexão de runtime de cada tenant.
- **Só provisionamento** / **+ rotação de senha do banco**
  - A rotação é uma terceira operação privilegiada e ficou para rodada própria; reprovisionar responde 409, nunca sobrescreve.

### 121. [Segurança] Corte da retenção de auditoria e outros achados de revisão

**Resposta:** Corrigidos na própria entrega

Três defeitos encontrados revisando código que já estava verde, registrados porque o padrão se repete:

1. **Retenção de auditoria cortava pelo `OccurredAt`** — declarado pelo chamador. Retenção é operação destrutiva; input externo governando-a permitiria apagar a trilha antes da hora com um valor forjado no passado. Passou a cortar pelo `CreatedAt` do servidor, com teste de regressão.
2. **`GetConnectionStringFor("master")` devolvia `master_<sufixo>`** — o helper de teste sufixa todo nome de database, e `master` é nome fixo do servidor. O sintoma foi um 500 opaco; a correção derivou a connection string privilegiada trocando o catálogo.
3. **`Guid.CreateVersion7()` fatiado no início gera valores iguais** — v7 começa com timestamp, então slugs derivados dos 8 primeiros hex colidiam entre tenants criados no mesmo milissegundo. Onde se quer aleatoriedade, v4.

Registrado também que a classificação de erro do SQL Server tratava 4060 ("banco inacessível para este login") como "servidor inacessível" — dois diagnósticos bem diferentes para quem opera.

---

## Credenciais por e-mail (ADR-0033, 2026-09-20)

**Como o SecureGate envia e-mail?** Chamar o `Secco.NotificationHub` reusaria tudo, mas tornaria o NotificationHub obrigatório para quem só quer identidade — contra a promessa de produtos adotáveis de forma independente — e, pior, **gravaria o link de redefinição** na tabela de notificações do tenant, legível por quem tem `notifications:read`. Duplicar os adaptadores custaria duas cópias divergindo na primeira correção. Escolhido o pacote fino `Secco.SDK.Email`, mesmo caminho do `SeccoClientCredentialsHandler` quando surgiu o segundo consumidor.

**Tabela própria de tokens?** Descartada: migration nos dois engines, código de expurgo, e mais um lugar onde um segredo fica em repouso — sem resolver as chaves de Data Protection, das quais os cookies já dependiam. O token do Identity embute o `SecurityStamp` e dá uso único de graça.

**Por que a recuperação não usa o middleware de rate limiting?** Porque ele responde `429`, e uma resposta diferente ao exceder o limite conta ao atacante que aquele e-mail tem conta. O limitador nativo entrou dentro de um serviço: ele decide **se o e-mail sai**, nunca o que a página responde.

**Piso de tempo na resposta.** Só o caso "a conta existe" envia e-mail, e envio leva tempo. Sem piso, o cronômetro desfaz a proteção da mensagem idêntica. Ficou configurável (`ResponseFloorMilliseconds`, padrão 300) e zerado em teste.

**Expiração de link em teste.** A ideia original era encolher a janela em tempo de execução por uma segunda factory; cada factory levanta o próprio banco, então ela não enxergaria o usuário do teste. O que é código nosso — a ligação entre `SecureGate:Credentials` e cada provedor de token — virou teste de unidade; a expiração em si é do `DataProtectorTokenProvider` do Identity.

**Convite não avisa "sua senha foi alterada".** Não havia senha antes; o aviso só confundiria. Redefinição e troca pelo dono avisam.

**Achado da bateria de mutação:** o E2E do convite aceitava qualquer host no link — trocar a base pública pelo domínio de um atacante não quebrava teste nenhum. O `LinkFor` passou a exigir que o link comece pela base configurada.

---

## Conta do usuário: e-mail e vínculo externo (entrega C, 2026-09-23)

**Quem troca o e-mail?** Só o dono. O e-mail é o username: um admin trocando o e-mail de alguém apontaria a conta daquela pessoa para uma caixa que ele controla, e a partir daí a recuperação de senha também seria dele. Descartado "dono e admin", que resolveria mais casos de suporte pelo mesmo preço.

**Por que exigir a senha atual no pedido?** Porque sem ela a cadeia é trivial: cookie roubado → troca o e-mail → "esqueci minha senha" na caixa nova → conta perdida. Conta só corporativa não tem senha a exigir, e nela o e-mail já não governa o login — quem governa é o vínculo `oid`.

**Por que a resposta é genérica para endereço em uso?** Porque a diferença contaria a um usuário autenticado quais endereços têm conta na instalação. O custo assumido é que quem digita errado descobre pela ausência do e-mail, não pela tela.

**Por que o aviso ao endereço antigo não leva link?** Um aviso com link é um segundo alvo de phishing, e o antigo é justamente a caixa de quem pode estar sendo atacado. O destino aparece mascarado: quem não tem a caixa nova não precisa saber qual é.

**Por que a guarda do desvínculo olha `LocalLoginEnabled` e não "tem senha"?** Porque conta sem senha, mas com login local ligado, tem caminho até a senha — convite e "esqueci minha senha" (ADR-0033). O que não pode é a conta ficar sem nenhum caminho: essa é a conta órfã.

**Descartado prometer bloqueio no desvínculo.** Enquanto a pessoa seguir no diretório e a federação estiver ligada, o próximo login vincula de novo. Em vez de inventar uma trava que a ADR-0026 não tem, a tela e o endpoint dizem isso, e apontam o que de fato barra acesso: desativar a conta ou desligar a federação.

**Achado da bateria de mutação:** a guarda de tenant existia em duas camadas e nenhuma das duas era exercitada isoladamente. Removendo a do caso de uso, uma conta só corporativa de outro tenant passava a responder `409` em vez de `404` — confirmando a existência daquele usuário. Dois testes novos fecharam as duas camadas.

---

## Segundo fator (entrega D, 2026-09-23)

**Por que só TOTP?** SMS cai para SIM swap e depende de operadora; e-mail como segundo fator é circular, porque o e-mail já recupera a senha. TOTP é offline, sem custo por mensagem e sem terceiro no caminho.

**Por que obrigatório só para o operador?** Porque é a conta que lê log de todos os tenants por elevação (ADR-0031) e gere a identidade da instalação. Obrigar o tenant inteiro puxaria política por tenant, período de adoção, bloqueio progressivo e o risco de trancar uma empresa inteira para fora — decisão adiada, não descartada.

**Por que o operador não desliga o próprio?** Mesma lógica de ninguém desativar a própria conta nem se remover do papel de operador (issue #26): uma exigência que o exigido pode remover não é exigência.

**Por que reset zera em vez de isentar?** Porque isenção seria permanente e invisível. Zerando, a conta volta ao estado inicial e, sendo de operador, o próximo login cai no cadastro. O reset audita e avisa o dono justamente por ser o caminho que um admin comprometido usaria.

**Por que não existe "lembrar deste dispositivo"?** O cookie de dispositivo confiável é o que um invasor com acesso à máquina rouba para pular o segundo fator por semanas, e contornaria a revogação de sessão que a ADR-0032 acabou de construir. Se virar dor real, entra com desenho próprio.

**Por que o QR sai do servidor?** Qualquer gerador externo receberia o segredo TOTP do usuário — o segundo fator estaria comprometido antes de existir. Custou uma dependência (QRCoder, MIT); a alternativa era mostrar só a chave para digitação manual.

**Achado 1: o Identity não gera código TOTP.** `GenerateTwoFactorTokenAsync` devolve string vazia para o provedor "Authenticator" — ele existe para validar, porque o dígito nasce no aplicativo da pessoa. O plano dizia o contrário, e o teste só passou depois de calcular o TOTP do lado do teste (RFC 6238, o mesmo algoritmo que a validação usa).

**Achado 2: a chave era regerada a cada abertura da tela.** Quem lesse o QR e recarregasse a página ficaria com um autenticador inútil, sem aviso. A chave em andamento passou a ser reaproveitada.

**Consequência assumida:** a exigência do operador quebrou 21 testes de login existentes. A correção foi ensinar o driver de teste a fazer o segundo passo, como um navegador real — afrouxar a regra para os testes passarem teria invertido a relação entre teste e verdade.

---

## Nome de exibição (issue #30, 2026-09-27)

**A claim `name` do token: reaproveitar ou criar uma nova?** A issue pedia "a claim `name`", mas ela já existia e carregava `user.UserName` (o e-mail) — o `OidcPrincipalBuilder` monta a `ClaimsIdentity` do login com `nameType = Claims.Name`, e o secco-intranet já usa `Identity.Name` como rótulo legível do ator na trilha de auditoria (`AtorDoHttpContext`), caindo no `sub` (GUID) só quando o claim falta.

Repor um valor fixo aí — sempre o nome de exibição, sem fallback — quebraria todo consumidor que já lê `name` hoje: a maioria das contas não tem nome de exibição definido no dia em que o recurso sai, então o claim sumiria e o rótulo de auditoria do secco-intranet cairia de "mostra o e-mail" para "mostra um GUID", uma regressão silenciosa sem nenhuma mudança no lado deles.

**Decisão:** trocar só o VALOR do claim — `displayName ?? UserName` —, mantendo o tipo de claim, o destino (access token sempre, id_token com o scope `profile`) e o nome-type da `ClaimsIdentity`. Quem não usa o recurso recebe exatamente o que recebia antes; quem define o nome ganha um rótulo melhor sem mexer em nada do próprio lado. Descartada a alternativa de criar um claim novo (ex.: `nickname`) só para não tocar em código existente — o custo seria permanente (dois claims fazendo o mesmo papel) para evitar um risco que o fallback já resolve de graça.

**Por que o admin não redefine sessão nem exige senha ao trocar o nome de alguém?** Nome de exibição não é credencial: não abre nem fecha acesso, ao contrário de e-mail, senha e segundo fator. A única defesa que faz sentido aqui é auditoria — best-effort, como o resto do ciclo de credencial —, porque é a operação que um admin usaria para trocar o nome de outra pessoa sem deixar rastro.

**Por que a validação só proíbe caractere de controle, e não restringe a um alfabeto (como o nome de role)?** Nome de pessoa carrega acento, espaço, hífen e apóstrofo — qualquer allowlist de caracteres rejeitaria nomes reais. O risco concreto não é HTML (Razor já codifica a saída) nem o alfabeto; é o valor viajar cru para o token e para a trilha de auditoria, onde CR/LF forjaria uma segunda linha de log ou um segundo header (ADR-0020).

---

## Mapeamento grupo→perfil e origem da atribuição (issue #28, primeira rodada, 2026-09-29)

**Escopo desta rodada, por decisão do dono do produto.** A ADR-0036 desenha #27 e #28 juntas, incluindo reconciliação automática (login + job periódico). O dono pediu para fatiar: esta rodada entrega só o CRUD do mapeamento e o rastreio de origem da atribuição — **nenhuma sincronização automática existe ainda**. Ninguém cria atribuição `Directory` sozinho hoje; o esquema e a regra de negócio já existem para quando a reconciliação for implementada, sem precisar de outra migration.

**Por que `Origin`/`SourceGroupId` entram direto no `UserRole`, e não numa tabela lateral?** `UserRole : IdentityUserRole<Guid>` já era uma classe nossa, só sem colunas extras — dava para estender sem tocar no modelo de `Role`. Uma tabela lateral (`tb_role_assignment_origins` ou parecido) resolveria o mesmo problema com um JOIN a mais em toda consulta que já lê `tb_user_roles`, para guardar dois campos que vivem exatamente no ciclo de vida da própria atribuição — nascem e morrem junto com a linha. "Perfil = Role nativo do Identity" (issue #26) continua valendo: isto é metadado da ATRIBUIÇÃO, não do perfil.

**Por que um grupo mapeia para um único perfil, não vários?** A issue e a ADR descrevem o caso "grupo Financeiro → perfil financeiro-leitor", sempre 1:1. Permitir N perfis por grupo multiplicaria os caminhos de teste da reconciliação futura (uma leitura do Graph que precisa decidir sobre múltiplas atribuições, cada uma com sua própria guarda de último-membro) sem um caso de uso concreto pedindo isso. Se aparecer, é extensão aditiva — o índice único de hoje é `(tenant, grupo)`, não impede reabrir a decisão depois.

**Por que `RemoveUserRole` RECUSA em vez de remover e deixar a sincronização devolver?** Recusar com erro explícito é o que torna a origem *visível* e *acionável* para o admin — exatamente o pedido do comentário da issue #28. Aceitar a remoção e deixar o próximo ciclo desfazer seria "sucesso" mentiroso: a API diria 204 para uma operação que não teve efeito duradouro nenhum. Sem reconciliação nesta rodada, o teste desta regra cria a atribuição `Directory` direto no banco (é exatamente o estado que a sincronização criaria) — a única forma honesta de testar uma regra cujo gatilho normal ainda não existe.

**Por que o teste do `Origin` desabilitado por padrão não gerou migração de dado?** Toda atribuição existente é `UserRole` sem os campos — a coluna nova entra com `nullable: true` (`SourceGroupId`) ou `defaultValue` (`Origin = 0 = Manual`, o primeiro valor do enum é a escolha deliberada de "seguro por padrão"). Zero linha precisa de UPDATE.

## Clients de produto e de plataforma (issue #31, ADR-0037, 2026-10-08)

**Por que a entrega cobre mais que a #31?** A análise mostrou que nenhum client nascia fora do seed de desenvolvimento, inclusive os da própria plataforma (LogStream lendo o catálogo, AdminPortal, `installation-auditor`). O dono do produto escolheu resolver os dois na mesma ADR, em vez de entregar só o client de produto e deixar a instalação real dependente de insert manual. A alternativa de uma API única, com um campo "sem tenant", foi descartada: daria a quem tem `securegate:admin` o poder de emitir identidade cross-tenant por chamada HTTP, que é exatamente a premissa da ADR-0024 que a #31 ameaçava.

**Por que reconciliação declarativa para o client de plataforma?** A configuração vira fonte da verdade: o que sai dela é removido, e trocar o secret nela é a rotação. Foram descartados o bootstrap único (secret exibido no console vai para o log do container, sem fonte da verdade o estado deriva em silêncio, e a rotação precisaria de outra ferramenta) e o seed que só cria (remover da configuração não desligaria a credencial vazada).

**Por que lista fechada de escopos no código?** `catalog:<produto>` devolve as connection strings de **todos** os tenants, e `authorization:read` recebe o tenant no path. Esses dois escopos atravessam tenant por construção, e o `tenant_id` no token não os contém. Um catálogo filtrado pelo tenant do token daria um segundo modo ao `ITenantCatalog`, e um bug nele vazaria connection string, sem caso de uso que o justifique. Uma lista configurável por instalação deixaria o admin abrir `catalog:*` para outro time por engano. Consequência registrada na ADR: um sistema que seja ele mesmo resource server, ou multi-tenant com catálogo próprio, é serviço de plataforma.

**Por que papéis = perfis existentes do tenant?** Máquina e pessoa no mesmo modelo (Fase 6.4, ADR-0021), sem conceito novo. Um papel dedicado por client poluiria a lista de perfis do tenant, e as telas teriam que escondê-los. Permissão direta no client contradiria "o token só carrega papel" e exigiria um segundo caminho no resolvedor do SDK. O custo do modelo escolhido é que o `ds_roles` é string livre: excluir um perfil usado por client passou a responder `409`, senão um perfil recriado com o mesmo nome devolveria acesso a um client esquecido.

**Por que rotação imediata?** A sobreposição de secrets manteria o secret vazado valendo durante a janela, justamente na rotação de emergência, e exigiria validar fora do fluxo nativo do OpenIddict. O resíduo aceito é de até 5 minutos de token já emitido, como em todo token de máquina (ADR-0032).

**Por que sem camada de compatibilidade?** Decisão do dono do produto: o único adotante é dele, e quebrar com nota de upgrade sai mais barato que manter uma origem `Legacy` para sempre.

**Emenda antes de qualquer código: seed de referência, não startup.** Ao planejar, apareceu o conflito com a ADR-0005 e com a pergunta 431 deste log: seed fora do boot de produção, por causa da corrida entre réplicas. A reconciliação virou um `IReferenceDataSeeder`, como a convergência da ADR-0025. O mesmo exame revelou que **nenhum produto executa migrations nem seed fora de Development**, porque o "processo controlado" nunca foi construído. Isso virou a issue #34.

**Desvio de execução que vale registrar:** os helpers de teste criam clients diretamente no banco com origem `Configuration`. Duas classes que re-executam o seed (`ConnectionStringEncryptionTests` e `OperatorRoleConvergenceTests`) foram para uma collection própria. Na collection compartilhada, a reconciliação apagaria os clients das outras classes, e o defeito dependeria da ordem de execução.

**Mutação: o que as 13 invariantes ensinaram.** Três escaparam na primeira rodada, e as três eram teste fraco, não código errado:

- **Papel homônimo:** o teste criava o homônimo do outro tenant depois do papel certo, e a consulta sem filtro de tenant devolvia o certo por acaso de ordem.
- **Comparação por substring:** o teste só cobria o client com papel curto e o perfil excluído longo, direção em que substring nunca casa.
- **Troca de token:** o teste usava um client sem permissão do grant, então a recusa vinha do OpenIddict e não da política da ADR-0031.

Duas mutações são equivalentes. O filtro de origem no store é coberto pelo check constraint, que impede client de plataforma de ter tenant. A proibição do prefixo `cli_` na configuração já é barrada pela regex do `ClientId`, que não aceita `_`. As duas ficam como defesa em profundidade.

## Migrations e seed de referência fora de Development (issue #34, ADR-0038, 2026-10-08)

**Por que um verbo no binário, e não migrar no startup?** O EF Core 10 já pega lock exclusivo ao migrar, e isso enfraquece o argumento da pergunta 431 (corrida entre réplicas), mas só para as migrations. O seed de referência continua sem lock e, desde a ADR-0037, remove clients de plataforma. Migrar no startup também obrigaria a credencial de runtime a ter DDL sempre, tornaria o boot proporcional ao número de tenants e deixaria um tenant com problema bloquear a subida inteira. O bundle de migrations do EF foi descartado porque o seed precisa do código da aplicação de qualquer forma.

**Por que o tenant novo migra no primeiro uso?** Rodar migrations no deploy não cobre o tenant que o SecureGate provisiona em tempo de execução (ADR-0028). Um job periódico deixaria janela de tenant quebrado. Um passo manual quebraria a criação de tenant pela Intranet. Um aviso do SecureGate faria ele depender de todos os produtos e daria a cada produto um endpoint que executa DDL. O primeiro uso não cria privilégio novo, porque a credencial do tenant já tem `db_owner` no próprio banco.

**Por que interceptor de conexão e não middleware?** Porque o banco do tenant é aberto também fora do HTTP: worker de ingestão, retenção que percorre todos os tenants, jobs do Hangfire. Interceptar a conexão cobre todos.

**Por que `SeccoTransientException` no SharedKernel?** Os dois pacotes do SDK não se referenciam, e o middleware que responde `503` vive em um enquanto a exceção do banco nasce no outro. A ADR-0003 lista "exceções base" e aceita uso pelo SDK; o tipo é abstrato, sem estado e sem dependência.

**Desvio de execução que vale registrar:** a `SeccoApiFactory` sobe o host em `Testing` **antes** de migrar o banco. A recusa de startup do SecureGate quebraria toda a suíte, e por isso a checagem ficou atrás de `SecureGate:Database:VerifyMigrationsOnStartup`. As factories desligam, e um teste dedicado liga.

**Dois defeitos de disponibilidade, ambos no interceptor.** O primeiro foi achado pela suíte do LogStream: depois da primeira abertura, o SQL Server devolve a `ConnectionString` do `DbConnection` sem a senha (`Persist Security Info=False`). A segunda abertura gerava outra chave no gate e uma migração sem credencial, com "Login failed". A primeira correção trocou a fonte para a string do contexto, mas manteve o fallback para a do `DbConnection`. A revisão de segurança pegou esse resto: sem contexto, o defeito voltava. Agora, sem contexto, o interceptor não faz nada. O segundo defeito também veio da revisão: com o banco fora, toda abertura tentava migrar de novo e disputava o lock. Agora a falha abre 15 segundos de espera, igual ao `Retry-After`.

**Mutação: 11 invariantes.** Só a do fallback escapou na primeira rodada, porque não havia teste unitário do interceptor. A prova de tenant novo passava com e sem o fallback, já que o contexto nunca vem nulo pelo EF. O teste novo constrói o evento sem contexto e confirma que o gate não é chamado.

## Catálogo de permissões publicado por produto (issue #33, ADR-0039, 2026-10-10)

**Quando o produto publica?** No `migrate`, porque o catálogo só muda quando o código muda. Publicar na subida de cada réplica foi descartado: seria efeito colateral no boot, contra a ADR-0038. O SecureGate buscar em cada produto também foi descartado, porque o faria depender de todos os produtos (direção já recusada na ADR-0028).

**Recusar ou avisar?** Recusar a permissão acrescentada desconhecida. Aviso mudaria o contrato do `PUT` e não protege ninguém, e a recusa ligada por configuração deixaria o padrão aceitando o erro de digitação. O custo de transição, em que um produto precisa publicar antes que as permissões dele sejam atribuíveis, foi aceito.

**E a órfã?** Fica visível e só sai por ato do admin. Publicar nunca toca perfil, porque uma permissão removida por engano numa versão apagaria atribuições em todos os tenants. A recusa vale só para o acrescentado, para o admin poder editar um perfil sem ser obrigado a limpar o que não tem a ver com a edição.

**Itens que começaram fora e entraram por pedido do dono do produto:** a tela no AdminPortal, a limpeza de órfãs (por tenant, nunca cross-tenant numa chamada) e a colisão visível. O namespace de produto no nome (`produto.recurso:acao`) ficou fora por escolha: hoje não há colisão, e o namespace exigiria reescrever as permissões de todos os perfis de todos os tenants. Recusar colisão na publicação (`409`) também foi descartado, porque impediria um adotante de publicar por causa de um nome que outro produto escolheu antes.

**Ajuste de desenho na escrita:** o `IReferenceDataSeeder` vive no SDK EF Core, que o `Secco.SecureGate.Client` não referencia. Para não arrastar o EF Core a quem só consome a API, o client entrega o publicador, o SDK EF Core entrega um seeder por delegate, e o produto liga os dois.

**Defeito do template achado pelo catálogo:** o `template.json` só renomeava `SampleService` na caixa exata. Audience, nomes de banco, serviço do compose e o identificador do catálogo nasciam como `sampleservice` em todo produto gerado. Um símbolo derivado em minúsculas resolveu tudo de uma vez.

**Mutação: 9 invariantes.** Escapou a de `permissions:*` não ser concedível a client de produto: a regra existe por construção (o `IsProductScope` lista só escopos de API), mas nenhum teste a fixava para esse prefixo. Ganhou duas linhas de teste.

## Pessoa membro de vários tenants (issue #35, ADR-0040, 2026-10-15)

**Uma conta por pessoa ou uma por tenant?** Uma por pessoa, com vínculo N:N. E-mail único por tenant (contas separadas por sistema) foi descartado: sem SSO, e desligar alguém vira desligar N contas. Manter como estava foi descartado porque anula o motivo da tenancy da ADR-0030. O dono do produto escolheu o modelo pedindo para "verificar mais pra frente como isso vai se comportar" — daí o spike antes da ADR.

**Spike (branch `spike/35-varios-tenants`, não mesclada).** Vínculo como claim de usuário, client interativo com tenant gravado direto no banco. Provado em teste de integração e no navegador, com três mini-aplicações locais: login com senha na Intranet, SSO sem tela no Compras, `access_denied` no RH sem derrubar a sessão, renovação parando só no Compras quando o vínculo saiu. A suíte do SecureGate passou inteira com a mudança (772), o que respondeu à pergunta do dono "quem usa o SecureGate para um projeto só continua funcionando?".

**O que o spike achou e virou decisão:** (1) perfis filtrados pelo tenant do login — `GetRolesAsync` lê a conta inteira; (2) operador decidido pelo tenant do login — o homônimo de `installation-operator` num tenant de que o operador é membro escalaria; (3) operação de credencial atinge todos os tenants da pessoa — virou a regra "operação de pessoa só pelo tenant dono"; (4) a constraint da ADR-0037 (só origem `Api` tem tenant) — virou client interativo pela API do tenant.

**Decisões aprovadas pelo dono (2026-10-15):** tenant dono desativado bloqueia a pessoa em todos os sistemas (lado seguro); operações de pessoa só pelo tenant dono; suspender vínculo move o `SecurityStamp` (derruba os tokens em todas as aplicações, que renovam por SSO — `sver` por vínculo fica para quando houver demanda); a Intranet passa a ter dois clients interativos (o do tenant dela e um de plataforma para a área administrativa on-behalf-of do operador).

**Descartado:** seletor de tenant na tela de login — a aplicação já sabe o tenant, e perguntar à pessoa abre espaço para entrar num sistema com o tenant de outro.

**Entrega (2026-10-15).** Implementada por subagentes (Sonnet) em cinco tasks, revisada. Decisões e achados da implementação:

- **Dono pela coluna, não pela linha** (revisão da Task 1): o `UserManager.CreateAsync` grava o usuário num `SaveChanges` próprio; se o seguinte falhasse, a pessoa ficaria sem a linha do vínculo do dono e sem acesso ao próprio tenant. Como o vínculo do dono nunca se suspende nem se remove, a emissão o aceita pela coluna `user.TenantId`, e a linha fica para listagem e uniformidade. De quebra, os testes de login existentes, que criam usuário sem vínculo, continuaram valendo sem ajuste — a prova de que "um sistema só" não muda.
- **`TenantId` dos DTOs de usuário passou a ser o tenant da rota**, com o dono em `OwnerTenantId`. Para o dono os dois coincidem, então nada muda para quem já consumia.
- **`409 NotMember` em vez de `404`** para atribuir perfil a quem existe mas não é membro: o `404` sugeriria que a pessoa não existe, e a distinção ajuda o admin a incluir o vínculo antes. Dois testes existentes trocaram de expectativa.
- **Client interativo no tenant de plataforma recusado** (achado da revisão, antes da Task 4): sem a regra, quem tem `securegate:admin` criaria pela API um client que emite token de operador. O efeito prático era o mesmo do AdminPortal (2FA exigido, sem `securegate:admin`), mas contradizia a ADR-0037: o que é de plataforma vem da configuração.
- **Regra de redirect URI extraída e compartilhada** com `SecureGate:PlatformClients`, que ficou um pouco mais estrita (fragmento, credencial embutida, esquema, tamanho).
- **Mutação:** 10 invariantes, todas detectadas. Uma das minhas mutações não compilou na primeira tentativa (o analisador recusa parâmetro sem uso) e foi refeita de forma que compila.
- **Pin de segurança fora do escopo:** advisories de 2026-10-13 em `System.Security.Cryptography.Pkcs`/`.Xml` derrubavam o restore; fixados na 10.0.13 em commit próprio.

## Isolamento de tenant no banco do SecureGate, rodada 1 (issue #32, ADR-0041, 2026-10-17)

**Três rodadas ou uma?** Duas. O RLS só contém injeção se a credencial do runtime não for dona do banco (no SQL Server, `db_owner` desliga a política com um comando injetado; no Postgres, o dono ignora o RLS sem `FORCE` e o superusuário sempre). Isso exige separar a credencial do `migrate` da do runtime — quebra de implantação que não deveria travar o ganho principal. A rodada 1 (filtro global + teste de arquitetura) já fecha o risco realista, o filtro esquecido; o EF parametriza tudo e o único SQL montado à mão (provisionamento) passa por allowlist.

**`IgnoreQueryFilters` ou escopo explícito?** Escopo explícito. O RLS não enxerga `IgnoreQueryFilters()`; teríamos dois mecanismos de modo de sessão andando juntos para sempre. O mesmo escopo vira o contexto de sessão do banco na rodada 2. Filtro lendo a rota HTTP foi descartado por ser implícito (não cobre seed nem job).

**O que fica fora do filtro:** a tabela de tenants, dado de plataforma sem tenant, dados da pessoa lidos pelo id dela e as tabelas do OpenIddict — o pipeline do protocolo consulta o client pelo `client_id` antes de existir tenant, e filtrar ali seria proteção só aparente.

**A pessoa depois da ADR-0040:** não é mais "do tenant"; o filtro é "dona ou membro". Por isso a ADR-0041 só fazia sentido depois da #35.

**Implementação (subagentes Sonnet, revisada):**
- Ao ligar os filtros, 16 dos 880 testes quebraram, todos por caminho sem escopo. O mais importante: remover o vínculo deixava a pessoa invisível, e a revogação de sessão virava no-op silencioso — regressão de segurança que o teste existente pegou.
- Os helpers de teste passaram a criar o DI scope já em modo plataforma (`CreatePlatformScope`), porque o teste observa de fora do pipeline; as requisições HTTP seguem o caminho de produção. Nenhuma asserção foi alterada.
- Contexto criado fora de DI (design-time, migrations) fica em "nenhum" (fail-closed): `migrate` e a verificação na subida só tocam schema.
- Mutação: 15 invariantes, todas detectadas. A mutação da checagem de escrita precisou ser refeita: a primeira versão não compilava (o analisador recusa código inalcançável).

## Isolamento de tenant no banco do SecureGate, rodada 2 — RLS (issue #32, ADR-0041, 2026-10-17)

**Contexto de sessão regravável.** A pergunta que a ADR não tinha detalhado: o contexto que o RLS lê pode ser regravado por qualquer comando da conexão, inclusive injetado. Escolha: SQL Server com `@read_only = 1` na abertura (nem injeção regrava; troca de escopo com conexão aberta lança) e Postgres com o limite registrado (sem contexto somente leitura, o RLS segura o filtro esquecido mas não a injeção empilhada). Descartadas: regravar a cada comando (injeção regravaria nos dois engines) e uma credencial de runtime por modo (complexidade alta, ganho só no Postgres). Emenda na ADR-0041.

**Como provar.** A suíte inteira do SecureGate passou a rodar com a credencial de runtime real, sem posse — com `sa`, o RLS nunca seria exercitado. Mais testes de SQL cru por tabela, não-regravação do contexto, reaproveitamento do pool e `PostgresParityTests` próprios.

**Achados da implementação (subagentes Sonnet, revisada):**
- O RLS do SQL Server vale também para `sa`/`sysadmin` e `db_owner`: sem contexto, ninguém vê nada. O dono ainda pode desligar a política — por isso o runtime nunca pode ser dono. A ferramenta SQL de DEV passou a usar o login de migração, com a instrução de gravar o modo plataforma.
- `SCHEMABINDING` faz qualquer migration que altere coluna de tabela protegida falhar enquanto a política existir; nasceu `TenantRowLevelSecurity.Drop/Create` em cada projeto de migrations, e a regra foi para a skill `secco-db-naming`.
- Na revisão: o SQL Server só tinha `BLOCK` nas tabelas com tenant direto, atrás do Postgres (que tem `WITH CHECK` em todas) — e a suíte só roda em SQL Server, então um fluxo recusado pelo Postgres passaria despercebido. Entrou `BLOCK` nas 9. A revisão automática de segurança apontou em seguida que a escrita em `tb_users` usava o predicado de leitura (dono ou membro), deixando um tenant onde a pessoa é só membro alterar a linha dela — restrita ao tenant dono, como a ADR-0040 manda.
- Dois alertas da revisão automática vieram de mutações temporárias da bateria (`@read_only = 0`), não do código commitado.
- Mutação: 6 invariantes; uma sobreviveu (o teste de inserção bloqueada não cobria `tb_roles`) e virou teoria sobre as 9 tabelas.
- Registrado: com a credencial de runtime em mãos, uma sessão própria consegue gravar o modo plataforma — a credencial é a fronteira de confiança; o RLS protege contra injeção nas conexões da aplicação, que já nascem com o contexto somente leitura.

## Secco.SDK.Imaging (issue #29, ADR-0042, 2026-10-17)

**Dois tamanhos numa chamada.** A Intranet mostra a foto em dois tamanhos (avatar de lista e perfil). Escolha: o pedido leva várias variantes nomeadas e o arquivo passa pelo decodificador **uma vez só**.

**Sem refazer o recorte depois.** Quem quiser outro recorte envia a foto de novo. Por isso não se guarda cópia mestra e o original é descartado: nada do arquivo enviado é armazenado.

**Decodificar no próprio processo (A) × processo separado e descartável (B).** O upload é de usuário autenticado da própria empresa, então escolheu-se A, com defesas antes e depois da decodificação. B contém uma falha do decodificador, mas obriga a empacotar um executável auxiliar em cada imagem Docker de adotante, e só se paga com upload anônimo, que a ADR-0042 proíbe sem ADR nova.

**HEIC.** Reconhecido pela marca `ftyp` e respondido com `UnsupportedFormat`, não `InvalidImage`. O SkiaSharp não lê HEIC no Linux e o Safari do iPhone costuma converter para JPEG no envio.

**Saída.** WebP por padrão, JPEG como opção.

**Achados da implementação (subagentes Sonnet, revisada):**
- Um bitmap intermediário do tamanho do recorte dobrava o pico de memória. Cada variante passou a ser desenhada direto da fonte decodificada, com uma transformação combinada; o pico ficou em torno da fonte decodificada mais a maior variante.
- Só 3 das 8 orientações EXIF eram testadas; virou uma teoria nas 8, com imagem de 4 cores em quadrantes.
- Mutação: 6 invariantes, todas detectadas (limite de pixels, orientação ignorada, ampliação permitida, limite do recorte, fundo branco do JPEG, vaga de concorrência não liberada).

## Fim da centralização de tenants na Intranet (ADR-0051, 2026-10-21)

**A pergunta.** Continuar transformando a Intranet no console dos outros tenants da empresa, ou recuar? Cada passo dessa trilha pedia uma capacidade nova da plataforma (ADR-0044, 0047, 0048, 0049, 0050), e as issues #45 e #46 já pediam mais duas. O dono do produto avaliou que o custo não se paga.

**O que se separou.** "Centralizar" misturava duas decisões. Compartilhar o SecureGate entre os sistemas da empresa compra SSO e desligamento de pessoa num lugar só, e custa pouco. Fazer da Intranet o console de administração é que gerava a cadeia de ADRs. A primeira ficou, a segunda saiu.

**Alternativas descartadas.**
- *Um SecureGate por sistema:* perde SSO e obriga desativar quem sai em N emissores. A federação Entra só barra login novo; sessões abertas seguem até o refresh expirar, porque o `AccountStateGuard` confere o estado local.
- *Remover as ADR-0044 a 0050:* estão testadas e ficam inertes sem concessão ou configuração. Congeladas, com ADR de remoção se ninguém as configurar até a próxima revisão geral.
- *Copiar o código do LogStream ou do SecureGate para dentro de cada sistema:* cada correção de segurança seria feita N vezes. "Duplicar" passa a significar só subir outra instância da mesma imagem.

**#45 e #46.** O trabalho em andamento das duas (ADR-0051/0052 em rascunho e código) foi guardado num `git stash`, não commitado; a numeração 0051 foi reaproveitada por esta decisão.

## Gestão do próprio tenant por máquina (ADR-0052, 2026-10-21)

**A pergunta.** Com a centralização abandonada (ADR-0051), como a Intranet administra o próprio tenant sem `securegate:admin`, que alcança a instalação inteira?

**Escolha:** escopo novo de client de produto, preso ao tenant do token, com lista fechada de rotas. Descartados: on-behalf-of da pessoa (ADR-0044) — exigiria segundo fator de todo `intranet-admin`, o que a #45 queria evitar e foi descartado; e reusar todas as rotas já abertas a admin de tenant — incluiria criar tenant, provisionar, clients e vínculos, que ficaram com o operador.

**Decisões do dono:** federação só com o operador (AdminPortal), por ser a operação de maior risco; trilha síncrona fail-closed, porque só ela vê o uso direto de um secret roubado.

**Achados da implementação:**
- Sem guarda própria, um admin de tenant (ADR-0044) poderia **rotacionar** o secret do client da Intranet e receber a credencial. Criar, alterar, rotacionar e excluir client com o escopo ficaram só com o operador.
- A recusa do tenant de plataforma só é alcançável com client gravado direto no banco (a API não o cria); a mutação sobreviveu até entrar um teste que simula essa gravação.
- Client só com `logstream` recebe `401` no SecureGate (audiência errada), não `403`: o teste negativo precisou de um escopo com a audiência do próprio SecureGate para exercitar a autorização.
- Mutação: 10 de 10; a segunda camada do filtro da `AllowTenantAdmin` só é detectável junto com a policy, por desenho.

## Delegação na trilha de auditoria (ADR-0053, 2026-10-22)

> **Bloco consolidado a posteriori** (revisão geral de 2026-10-31) a partir da seção "Alternativas avaliadas" da ADR-0053 — as
> perguntas desta rodada não foram transcritas na época. As opções abaixo são as que a ADR
> registra, não uma reconstrução de memória.

**A pergunta.** O backlog tratava a coluna `OnBehalfOfId` do `AuditEntry` como urgente, "antes de a trilha ganhar volume". Precisa mesmo ser agora?

**O que mudou a leitura.** Coluna anulável é barata nos dois engines; o custo real de adiar é a **história partida** — cada produto inventando a própria chave no `Metadata`. E um "em nome de" declarado pelo chamador é só a palavra dele.

**Escolha:** chave fixa `onBehalfOf` no `Metadata`, só a partir de token assinado (`sub` com `act`). Descartados: a coluna agora, sem consumidor (YAGNI — entra com o "acessar como", #6); e não decidir nada.

## Trilha da gestão do próprio tenant no SecureGate (issue #48, ADR-0054, 2026-10-22)

> **Bloco consolidado a posteriori** (revisão geral de 2026-10-31) a partir da seção "Alternativas avaliadas" da ADR-0054.

**A pergunta.** A ADR-0052 gravava a trilha no LogStream do tenant e, com isso, tornou o LogStream obrigatório para quem administra o próprio tenant. A trilha não pode sair nem virar falha-aberta; onde ela mora?

**Escolha:** no banco do SecureGate (`tb_authority_audit_entries`), fonte única, síncrona e fail-closed antes da operação, leitura só do operador. Descartados:
- *Falha-aberta sem LogStream:* perde a proteção contra o secret roubado.
- *Local só quando o tenant não tem LogStream:* a mesma autoridade ficaria com trilha em dois lugares.
- *Local mais cópia de melhor esforço no LogStream:* duas fontes que podem divergir.
- *Na mesma transação da operação:* exigiria refazer todos os handlers (`UserManager`, revogador do OpenIddict, vários `SaveChanges`); "auditar antes" já garante que nada acontece sem registro.
- *Mover também as trilhas das ADR-0044/0047/0049:* estão congeladas pela ADR-0051.

**Risco assumido:** a credencial de runtime do SecureGate alcança a tabela. Uma credencial sem `DELETE` nela fica para ADR própria, se a ameaça justificar.

## Diretório federado como fonte de quem entra, sai e de qual perfil tem (issues #28/#50, ADR-0055, 2026-10-30)

> **Bloco consolidado a posteriori** (revisão geral de 2026-10-31) a partir da seção "Alternativas avaliadas" da ADR-0055.

**A pergunta.** A reconciliação grupo → perfil da ADR-0036 esperava caso real; a #50 trouxe o caso e foi além — o diretório decidindo também quem tem conta e quem é desligado.

**Escolha:** delegação só depois de ato explícito do operador (mapeamento para perfis; grupo de provisionamento, um por tenant, para contas), fail-closed na leitura do Graph e freio de massa. Descartados:
- *Provisionar qualquer pessoa do diretório que fizer login:* o tenant aceitaria a empresa inteira, convidados e contas de serviço incluídos.
- *Desativar qualquer conta federada fora do grupo:* ligar o grupo derrubaria admins, contas de serviço e quem nunca foi sincronizado — só a conta criada ou adotada pela sincronização é desativada.
- *Hangfire para o ciclo:* não roda em Postgres; virou `BackgroundService` com lease no banco de plataforma.
- *E-mail tirado do token do login:* o claim `email` do Entra não é garantidamente verificado; nome e e-mail vêm do Graph, com domínio permitido.

**Riscos assumidos:** quem administra o grupo no Entra decide quem tem conta no tenant; conta desabilitada no Entra mas ainda no grupo segue ativa até sair dele (ler `accountEnabled` exigiria `User.Read.All`).

## Perfil implícito do tenant (issue #51, ADR-0056, 2026-10-31)

> **Bloco consolidado a posteriori** (revisão geral de 2026-10-31) a partir da seção "Alternativas avaliadas" da ADR-0056.

**A pergunta.** Como dar a todo usuário ativo do tenant uma permissão (ler "Manuais" na Intranet) sem depender de alguém lembrar de atribuir um perfil a cada pessoa nova — o workaround falhava em silêncio.

**Escolha:** perfil `tenant-member`, real e marcado implícito, acrescentado pelo SecureGate ao token de pessoa com tenant de login. Descartados:
- *O resolvedor do SDK une as permissões a todo token com tenant:* atualizaria o SDK em todos os produtos e obrigaria o resolvedor a distinguir pessoa de máquina — um client de máquina herdaria o perfil se a distinção falhasse. Quem sabe quem é pessoa é o emissor.
- *Enumerar todos os membros ativos na lista de membros do perfil:* lista grande, e a tela ofereceria "remover perfil" a quem não pode perdê-lo; a lista volta vazia e a marca `isImplicit` diz o resto.
- *`409` na lista de membros do perfil implícito:* honesto, mas quebra a tela genérica de perfil.

**Risco assumido:** permissão de escrita dada ao perfil vale para todos do tenant — decisão do admin, registrada na trilha.

## Atributos de pessoa vindos do diretório federado (ADR-0059, 2026-11-17)

**A pergunta.** O `secco-intranet` digitava à mão cargo, departamento, telefone e gestor que já existem no Entra ID. Como trazer esses dados pela sincronização da ADR-0055 sem que um cliente que não conceder a permissão nova perca o provisionamento que já usa?

**Escolha:** etapa própria no fim do ciclo, com leitura separada do Graph e os campos em colunas da `tb_users`. Descartados:
- *Ampliar a leitura do provisionamento:* sem `User.Read.All` a leitura inteira voltaria 403 e o desligamento automático pararia no dia do upgrade.
- *Tabela própria 1:1:* mais uma tabela sob RLS e um join em toda leitura do diretório, para quatro campos.
- *O diretório mandar também no nome:* o nome segue editável (#30), para o produto funcionar igual sem Entra (decisão do usuário).
- *`$expand=manager` ou `$batch` para o gestor:* não confirmados contra um tenant real; ficou uma chamada por pessoa, que funciona com certeza, e a otimização espera a confirmação.
- *Mostrar os atributos também ao tenant em que a pessoa é só membro (ADR-0040):* vazaria dado organizacional do tenant dono e poria o departamento errado no organograma do outro tenant. Saem só para a conta dona (achado da revisão de segurança).

**Riscos assumidos:** `User.Read.All` lê mais do que o necessário (uso restrito por `$select` fixo); telefone e cargo expostos a clients `directory:read` do próprio tenant.

## Login federado direto (2026-11-18, pedido da ABBC)

**A pergunta.** Com máquinas que o Entra já autentica sozinho (PRT ou Seamless SSO), a tela de login do SecureGate só pedia um clique em "Entrar com Microsoft". Como tirar esse clique sem criar laço de redirecionamento, sem deixar o operador sem caminho de entrada e sem que o logout vire um login automático?

**Escolha:** opção por tenant na federação, com a decisão no `/connect/authorize` tomada a partir do registro do client (ADR-0040). Vale só sem cookie de sessão. A tela `/login` nunca redireciona, e a página "Você saiu" fica no SecureGate. Sem ADR própria: só o SecureGate muda, é opt-in e reversível. Descartados:

- *Decidir na tela `/login`:* ela teria de reinterpretar o `returnUrl` para achar o client, que é entrada externa re-analisada fora do OpenIddict. A saída de emergência passaria a depender de `?local=1` em todo caminho de erro.
- *Esquema OIDC por tenant:* a ADR-0026 fixou um esquema único e estático.
- *`prompt=none` ao Entra com repetição em caso de falha:* com o diretório fixado e as dicas, o Entra já entra sem interação quando pode. A repetição mostraria a mesma tela, ao custo de uma ida e volta e de um estado a mais contra laço.
- *Página de saída em cada aplicação:* cada adotante teria de implementá-la, e um erro ali trazia o laço de volta (decisão do usuário).
- *Encerrar também a sessão do Entra no logout:* derrubaria Office, Teams e o Windows da pessoa. A federação é só autenticação.
- *Marca de tentativa em cookie:* quando o navegador recusa o cookie de sessão, recusa a marca também, e era justamente o laço a evitar. Além disso, duas abas abertas juntas dariam erro falso. A marca foi para a URL de volta, onde só consegue desligar o modo direto.

**Riscos assumidos:** a troca do code no endpoint `organizations` depois de uma autorização no endpoint do diretório não foi provada contra um Entra real, e fica como aceite manual. A marca de logout é só do navegador, então sair num e abrir noutro entra direto.

## Cifragem de arquivo em repouso (2026-11-25, issue #54, ADR-0061)

**A pergunta.** O `secco-intranet` cifra documentos e fotos com um `EnvelopeCipher` próprio, que reimplementa o embrulho `secco-enc:v1:` do SDK. Onde e como a plataforma oferece cifragem de arquivo?

**Escolha:** `ISeccoFileCipher`/`AesGcmFileCipher` no `Secco.SDK.EntityFrameworkCore`, ao lado do `ISeccoSecretCipher`, que embrulha a chave de cada arquivo. Formato próprio (`SECCOENC` v1) no molde STREAM: blocos de 64 KiB, nonce derivado do índice e da marca de último, cabeçalho como dado associado, nada gravado por bloco além do tag. Descartados:

- *Pacote `Secco.SDK.Cryptography` com os dois cifradores:* nome melhor, mas mover o `ISeccoSecretCipher` quebra SecureGate, NotificationHub e o adotante só por nome. Fica para quando houver consumidor de criptografia sem banco.
- *`Secco.SDK.Documents`:* é geração de planilha e PDF (ADR-0058), outro assunto.
- *Copiar o formato do adotante:* correto, mas com nonce aleatório e comprimento e marca gravados por bloco (17 bytes de enquadramento que só o tag protege) e buffers de 1 MiB, que vão para o LOH. Com chave sorteada por arquivo, o nonce determinístico é seguro e dispensa tudo isso.
- *`Stream` de decifragem para leitura sob demanda e `Range`:* ninguém pediu. O formato permite, porque cada bloco é endereçável pela posição.
- *Dado associado fornecido pelo chamador (id do registro):* trocar arquivo e chave entre dois registros exige escrever no banco, e quem escreve no banco já troca o ponteiro do arquivo. Não compensa a API maior.

**Achado no desenho:** o `ISeccoSecretCipher` devolve como está o valor sem prefixo (legado em claro, ADR-0025). Herdado pela chave de arquivo, deixaria quem escreve na coluna escolher a chave. A chave sem prefixo é recusada.

**Riscos assumidos:** a chave do arquivo passa como `string` base64 pelo embrulho e não pode ser zerada; e o truncamento só é detectado no fim, depois de os blocos anteriores (autênticos) terem sido escritos.

## Imagens Docker no GHCR (2026-11-26, pedido do `secco-intranet`, ADR-0062)

**A pergunta.** Como quem adota implanta os serviços sem compilar o monorepo e sem ficar preso à estrutura interna dele?

**Escolha:** imagens públicas no GHCR, uma versão da plataforma para as quatro (`vX.Y.Z` → `X.Y.Z` e `X.Y`, sem `latest`). A release só sai depois da varredura (Trivy) e do smoke do compose do guia, e só se cada contrato for igual ao do último client publicado. O `healthcheck` é um verbo do binário, e o compose do guia é o mesmo arquivo que o CI sobe.

- *Imagens privadas:* cada host do adotante precisaria de PAT. O código já é público, e sem o `appsettings.Development.json` a imagem não carrega segredo.
- *Uma tag por produto, alinhada ao client:* são quatro tags por release, o GitHub ignora gatilho com mais de três tags num push, e o compose do adotante misturaria versões.
- *Publicar e varrer depois:* imagem reprovada já estaria pública, e no GHCR uma versão pública não se desfaz.
- *Healthcheck por `bash -c '</dev/tcp/...'` (o da intranet) ou por probe estático copiado:* o primeiro só prova a porta aberta; o segundo é mais um artefato para auditar.
- *`trivy-action`:* teve tags sequestradas. A imagem oficial fixada por digest é uma action de terceiro a menos.
- *Confiar em `X-Forwarded-*` de qualquer origem (como a intranet):* quem alcançasse a porta direto forjaria esquema e IP. A rede passou a ser obrigatória com o proxy ligado.
- *Recusar subir com migration pendente também em LogStream e NotificationHub:* eles não têm banco de plataforma EF, e a ADR-0038 recusou de propósito conferir todos os tenants na subida. Só o schema do Hangfire, que migrava na subida, foi para o `migrate`.
- *Persistir o cofre de sessão do AdminPortal:* pediria Redis, que a ADR-0035 adia até haver várias instâncias de verdade. A perda de sessão ao recriar o container fica documentada.

**Achados no caminho.**
- **Proxy reverso:** nenhum produto tratava `X-Forwarded-*`. Atrás do proxy TLS, o OpenIddict em Production recusaria todo o OIDC.
- **Certificado em Staging:** o SecureGate gerava a chave de assinatura no `$HOME` do container, e recriar invalidava todos os tokens.
- **Primeira subida com ACME:** os `migrate` que chamam o SecureGate podiam correr antes de o Caddy ter o certificado, até ganharem a espera pelo healthcheck do proxy (achado da revisão).
- **Primeiro operador:** uma instalação nova não tinha caminho documentado. O smoke prova o caminho por um client temporário com `securegate:admin`.

**Riscos assumidos.**
- A checagem do schema do Hangfire é só de existência, porque o pacote não expõe versão mínima.
- O Trivy varre só a imagem amd64.
- Trocar o certificado de assinatura derruba todos os tokens, refresh inclusive, porque o mesmo certificado os cifra.
- O SecureGate em execução recebe os segredos dos clients de plataforma, porque a configuração é a mesma do `migrate`.

## Integração de produto adotante com LogStream e NotificationHub (2026-11-27)

**A pergunta.** A Intranet chamava LogStream e NotificationHub com o client de plataforma dela. O token não tem tenant, os clients NSwag não mandam `X-Tenant-Id`, e o NotificationHub resolvia tenants e permissões só pela própria configuração. Como um produto adotante grava auditoria e notifica?

**Escolha (do Rafael):** client **de produto** do tenant (ADR-0037) para os dois serviços, com um perfil que tem as permissões das chamadas. O NotificationHub passa a ler tenants e permissões do SecureGate, como o LogStream, e o SecureGate registra `catalog:notificationhub`.

- *Só configuração no NotificationHub:* a permissão viveria em dois lugares, e revogar no SecureGate não valeria nele. É a exceção à ADR-0021 que a mudança fecha.
- *Client de plataforma com `X-Tenant-Id` por chamada:* exigiria código no adotante, e o secret sem tenant alcançaria qualquer tenant pelo cabeçalho. O de produto contém o secret no tenant.

**Riscos assumidos:** a leitura da caixa in-app pelo `userId` que o chamador informa continua no modelo "chamador confiável" (pendência já registrada). Com o SecureGate fora do ar, o NotificationHub vale do cache e depois falha fechado, como o LogStream.

## "Acessar como" (2026-11-25, issue #6, ADR-0060)

**A pergunta.** O `intranet-admin` quer ver a aplicação como um usuário dele vê, para validar os perfis que cria e dar suporte. A #6 desenhou isso como representação (token com o `sub` do alvo e `act` de quem representa). Vale construir assim?

**O que decidiu:** o caso do Moodle separou dois recursos com nomes parecidos, o "Mudar papel para…" (ver como um papel veria) e o "Acessar como" (virar a pessoa). O dono do produto quer o primeiro: o que os perfis do Fulano liberam, sem o que é pessoal dele (decisão do usuário).

**Escolha:** pré-visualização por perfis feita no produto-portal, com a identidade de quem pré-visualiza. A plataforma só entrega os perfis que o token do alvo levaria (`effectiveRoles`), e nenhum token de representação existe. Descartados:

- *Representação por token exchange (ADR-0031):* com o token só carregando `role` (ADR-0021), o token do alvo tem a escrita do alvo em todo produto. Nada no SDK lê `act`, produto com SDK antigo aceitaria a escrita, e a Intranet (MVC com cookie) teria de impor sozinha. Resolveria também o dado pessoal do alvo, que não foi pedido.
- *Só a tela de permissões efetivas (#26):* responde "o que ele pode", não "o que ele vê". Menu e páginas são dado do portal.
- *Pré-visualização genérica no `Secco.SDK.RelyingParty`:* um consumidor só, e o que é efeito colateral num `GET` é decisão de cada portal. Adiada até um segundo portal.
- *Regra "nunca pré-visualizar privilégio igual ou maior" da #6:* não se aplica. Quem administra os perfis já pode atribuir a si qualquer um, então a pré-visualização não aumenta o alcance dele. A trilha de início e fim cobre o rastro que a atribuição deixaria.

**Achado de passagem:** o detalhe do usuário calculava o acesso efetivo só com os perfis atribuídos e ignorava o implícito do tenant (ADR-0056). Corrigido fazendo o detalhe usar o mesmo ponto que monta os papéis do token.

**Riscos assumidos:** durante a pré-visualização o admin vê o que os perfis do alvo liberam e ele talvez não tenha, dentro do mesmo tenant. Áreas que dependem de chamada a outro produto não são fiéis, porque a chamada segue com o token de quem pré-visualiza.
