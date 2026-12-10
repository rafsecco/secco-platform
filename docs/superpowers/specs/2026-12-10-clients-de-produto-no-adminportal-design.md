# Clients de produto no AdminPortal — design

Data: 2026-12-10. ADRs: 0023 (AdminPortal on-behalf-of), 0037 (client de produto), 0040 (client interativo),
0045 (`directory:read`), 0052 (`securegate:tenant-manage`), 0057 (CSP), 0020 (segurança). Sem ADR nova: é tela sobre
API existente.

## Por quê

O README do AdminPortal lista "clients de produto (ADR-0037)" em "Ainda não tem tela". Sem a tela, quem implanta um
produto-portal (a Intranet) cria pela API os clients de máquina do tenant dele: o de gestão (`securegate:tenant-manage`
+ `directory:read`) e o de integração (`logstream` + `notificationhub` + perfil). Na prática o operador recria o client
temporário de bootstrap com `securegate:admin` só para rodar `curl` — devolve à instalação o segredo com poder total que
o console existe para evitar. O guia de deploy da Intranet já diz "pelo AdminPortal ou pela API".

## O que a API já oferece (nada muda nela)

`/api/v1/tenants/{tenantId}/clients` — `CreateProductClient`, `ListProductClients`, `GetProductClient`,
`UpdateProductClient` (PUT, conjunto completo, idempotente, não troca o secret), `RotateProductClientSecret`,
`DeleteProductClient`. Os seis métodos já estão no `Secco.SecureGate.Client` 0.27.0 — **contrato inalterado**.

Regras que a API impõe e a tela espelha (não oferece o que vai ser recusado):

- tipo `client_credentials` (padrão) ou `authorization_code`; **imutável** depois de criado;
- escopos: `logstream`, `notificationhub` para os dois tipos; `directory:read` e `securegate:tenant-manage` só em
  `client_credentials`; 1–10 escopos, sem repetição;
- perfis: só em `client_credentials` (client interativo recusa perfis — o perfil é da pessoa que entra);
- `authorization_code`: 1–10 redirect URIs obrigatórias, até 10 post-logout, HTTPS (http só em Development);
- tenant de plataforma: client interativo e `securegate:tenant-manage` recusados.

## Escopo

Seção **Clients** na página do tenant (`/tenants/{id}`), on-behalf-of o operador, via `ISecureGateClientFactory`:

1. **Listar** clientId, nome, tipo, escopos, perfis, criado em; redirect URIs quando interativo. Nunca o secret
   (o DTO de listagem nem tem o campo).
2. **Criar** nome, tipo, escopos (só os válidos para o tipo), perfis (só `client_credentials`; nunca o implícito
   `tenant-member`), redirect URIs e post-logout URIs (só `authorization_code`, uma por linha).
3. **Secret exibido uma única vez** depois de criar ou rotacionar: caixa com o secret, botão de copiar e o aviso
   "guarde agora; ele não aparece de novo".
4. **Alterar acesso** nome, escopos, perfis e URIs pelo PUT com o conjunto completo; o formulário diz que não troca o
   secret; tipo exibido, não editável.
5. **Rotacionar secret** com confirmação ("o secret anterior deixa de valer na hora"); mostra o novo como no item 3.
6. **Excluir** com confirmação ("tokens já emitidos valem até expirar").

No tenant de plataforma a seção lista o que existir, sem formulário de criação.

## Fora do escopo

- Primeiro operador de instalação nova (segue pelo client de bootstrap).
- Clients de plataforma (`SecureGate:PlatformClients`, configuração).
- Trilha nova na UI. A trilha da ADR-0054 registra só escrita feita com `securegate:tenant-manage`; operação do
  operador sobre clients não entra nela, então a seção *Trilha* não muda.
- Ramo para admin de tenant: o AdminPortal exige a policy `Operator` em todas as páginas (ADR-0023/0051); o admin de
  tenant (ADR-0044/0048, congeladas pela ADR-0051) não entra aqui, então o critério "não vê tenant-manage e
  directory:read" é satisfeito por construção.

## Abordagens consideradas

1. **Componente próprio `ProductClientsSection` incluído na página do tenant + serviço `IProductClientAdminService`**
   (escolhida). A página já tem 765 linhas e dez seções; o componente leva seu próprio estado (mensagem, erro,
   confirmação, secret), e o estado do secret fica isolado e descartável num lugar só.
2. Tudo inline em `TenantManagement.razor`, como as seções antigas. Mais simples de ligar, mas mistura o secret com o
   estado do resto da página e espalha a regra "só aqui o secret existe".
3. Página própria `/tenants/{id}/clients`. Separaria bem, mas o pedido é seção na página do tenant e o operador já
   navega por ela; descartada.

## Desenho

- **Serviço** `IProductClientAdminService` / `SecureGateProductClientAdminService` (scoped, como os demais):
  `ListAsync`, `CreateAsync` → `IssuedClientSecret`, `UpdateAsync` (envia o conjunto completo, `Type` incluído, listas
  vazias onde o tipo não admite), `RotateSecretAsync` → `IssuedClientSecret`, `DeleteAsync`.
- **Modelos**: `ProductClientSummary` (sem secret), `ProductClientInput` (entrada do formulário),
  `IssuedClientSecret` (`ClientId`, `Secret`) com `ToString()` que **não** inclui o secret — record imprime todas as
  propriedades e um log acidental do objeto vazaria o valor.
- **Escopos oferecidos**: `ProductClientScopes` no AdminPortal espelha `SecureGateScopes.ProductScopes` e
  `ClientCredentialsOnlyProductScopes` (a lista é fechada no código do SecureGate, sem endpoint de descoberta; produto
  novo entra nos dois lugares). Na alteração, escopo que o client já tem e a lista não conhece aparece marcado e é
  preservado no PUT — a tela não apaga o que não entende.
- **Tenant de plataforma**: `PlatformTenant.Id` (`018f0000-0000-7000-8000-0000000000ff`, Guid fixo do seed de
  referência, já público no guia de implantação) decide se o formulário de criação aparece.
- **Secret**: campo do componente, preenchido só pela resposta de criar/rotacionar; zerado ao fechar a caixa e no
  `Dispose` (sair da página encerra o componente; recarregar abre circuito novo). Nunca vai para URL, log,
  `ProtectedSessionStorage`, mensagem de sucesso ou de erro. Renderizado num `<code>` dentro da caixa; aparece só depois
  de ação do operador, nunca no pré-render.
- **Copiar**: `wwwroot/admin.js` (servido de `'self'`, sem script inline — CSP da ADR-0057) com
  `seccoAdmin.copyText(elemento)`, que lê o texto do próprio elemento; a interop recebe um `ElementReference`, então o
  secret não trafega de novo.
- **Erros**: `ApiErrorFormatter` (detail do ProblemDetails). Ajuste pequeno: `403` com `detail` mostra o `detail`;
  sem corpo continua "Você não tem permissão para esta operação." Hoje o 403 sempre esconde o motivo.
- **Validação local** só do óbvio (nome vazio, nenhum escopo, interativo sem redirect URI); o resto é da API.

## Segurança (ADR-0020)

- Input externo: nada do operador vira URL ou HTML cru; Blazor codifica a saída. `clientId` na rota vai pelo client
  NSwag (escapado).
- Vazamento: o secret só existe na memória do circuito entre a resposta e o fechamento da caixa; não é logado (o
  `RunAsync` loga só a exceção, e as exceções do client não carregam o secret da resposta de sucesso); `ToString`
  redigido.
- Autorização: on-behalf-of; quem decide é o SecureGate (`securegate:admin`). A tela não oferece o que vai ser recusado,
  mas não é a barreira.
- Tenant: sempre o `TenantId` da rota, como as outras seções.
- Dependência nova: nenhuma.

## Testes

`Secco.AdminPortal.Tests` com client substituído: projeção dos DTOs (lista sem secret, tipo padrão
`client_credentials` quando nulo), criação e rotação devolvem o secret, PUT envia o conjunto completo (inclusive listas
vazias e o tipo), tradução de erro 409/403 com detail, `IssuedClientSecret.ToString()` sem o secret, `ProductClientSummary`
sem propriedade de secret, escopos oferecidos por tipo e preservação de escopo desconhecido.

## Entrega

README do AdminPortal, guia de implantação (clients de produto pela tela, API como equivalente), roadmap, CHANGELOG.
Sai na próxima imagem do AdminPortal (a 0.3.0 já está publicada; a tela entra numa tag nova, só com autorização).
