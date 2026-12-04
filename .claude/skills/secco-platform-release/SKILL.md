---
name: secco-platform-release
description: Processo de publicação de pacotes NuGet da Secco Platform via tag git (ADR-0011/0014, workflow `.github/workflows/publish-packages.yml`). Usar SEMPRE que a tarefa for publicar/versionar um pacote (Secco.SharedKernel, Secco.SDK.AspNetCore, Secco.SDK.EntityFrameworkCore, Secco.SDK.Testing, Secco.LogStream.Client, Secco.SecureGate.Client, Secco.NotificationHub.Client, Secco.Templates, ou um novo pacote publicável), criar/empurrar uma tag de release, ou quando o usuário mencionar "publicar pacote", "release", "tag de versão", "NuGet", "MinVer", "pacote amadureceu" ou o workflow `publish-packages.yml` — e também para publicar as imagens Docker da plataforma (tag `vX.Y.Z`, workflow `publish-images.yml`, GHCR).
---

# Secco Platform — Publicação de pacotes NuGet

Publicação é disparada por **tag git**: criar a tag certa = publicar o pacote (ADR-0011/0014). O MinVer calcula a versão a partir da tag; não há passo manual de "definir versão" em nenhum csproj.

## 1. Pré-requisito no csproj do pacote

Antes da primeira publicação de um projeto, confirmar que o csproj tem:

- `<IsPackable>true</IsPackable>`
- `<MinVerTagPrefix>` — precisa bater **exatamente** com o prefixo usado no padrão de tag do workflow (ver tabela abaixo).
- `<Description>` e `<PackageTags>` preenchidos.
- README empacotado: `<None Include="README.md" Pack="true" PackagePath="\" />`.

Pacote sem `IsPackable=true` não gera `.nupkg` mesmo com a tag certa — o Pack roda mas não produz artefato.

## 2. Pacote novo: três lugares a atualizar

Um projeto publicável novo precisa entrar em **três lugares** de `.github/workflows/publish-packages.yml`, todos no mesmo PR:

1. A lista `on.push.tags` (padrão glob da tag, ex. `"meupacote/v*"`).
2. O script de mapeamento tag→projeto (bloco `case ... esac`, associando o padrão ao caminho do `.csproj`).
3. A tabela de referência desta skill (seção 4), para não precisar abrir o YAML da próxima vez.

## 3. Formato de tag e push

Formato: `<prefixo>/v<semver>` — ex. `sharedkernel/v0.3.0`.

**Empurrar tags uma de cada vez**: `git push origin <tag>` por tag, nunca várias tags no mesmo `git push`. Confirmado empiricamente nesta plataforma: o GitHub Actions **não dispara o evento de tag-push (`create`) para mais de 3 tags empurradas juntas** no mesmo comando — falha silenciosa, sem erro no push, o workflow simplesmente não roda para as tags excedentes. Publicando vários pacotes de uma vez, iterar o push tag por tag (loop), não montar `git push origin tag1 tag2 tag3 tag4 tag5`.

**Reincidiu em 2026-09-06**, numa levada de seis tags empurradas num comando só — escolhido, ironicamente, para evitar uma corrida entre os workflows. As seis tags entraram no remoto, **zero** workflows rodaram, e nada avisou. A regra acima já estava escrita aqui; o que faltou foi ler a skill antes de publicar. Se você chegou até aqui só depois do push, veja a seção 6.

### Dependência entre pacotes: tag estável exige tag estável da dependência no mesmo commit

**Não faça essa conferência de cabeça — rode o script:**

```bash
python scripts/check-release-chain.py <prefixo-da-tag>/v    # ex.: sdk-logging/v
```

Ele lê os `.csproj` (a fonte da verdade: `IsPackable` + `MinVerTagPrefix`), percorre os `ProjectReference` **transitivamente** e diz, para cada dependência publicável, se a tag dela está neste commit ou quantos commits atrás está. Sai com 1 se faltar alguma, e também acusa pacote publicável que não esteja registrado no `publish-packages.yml`. Aceita **vários alvos** no mesmo comando; alvo que não resolve é erro, nunca omissão silenciosa. Sem alvo, faz apenas um levantamento de todos os pacotes e nunca falha.

O terceiro modo responde à pergunta inversa — **existe código entregue que nunca virou pacote?**:

```bash
python scripts/check-release-chain.py --pendentes    # sai 1 se houver fonte por publicar
```

A diferença entre os dois é o que se mede: a guarda olha distância de commit até o HEAD (que é ruído — um pacote fica dezenas de commits atrás sem ter mudado uma linha); o vigia olha commit que tocou o **diretório do projeto** desde a tag dele.

O quarto modo olha a aresta contrária — **quem depende do que acabou de sair e ficou para trás**:

```bash
python scripts/check-release-chain.py --dependentes logstream-client/v
```

Este roda sozinho, no último passo do `publish-packages.yml`, e escreve no resumo do run. Não reprova o job: a publicação já aconteceu, e o script não sabe se ela mudou API — ficar para trás só machuca quando mudou, e quem sabe disso é quem publicou.

Foi desenhado sobre a falha real: quando o `logstream-client/v0.3.0` saiu renomeando `BatchAsync`, a `sdk-logging/v0.1.0` estava **5 commits atrás**, já no feed compilada contra a 0.2.0. Um aviso naquele run teria fechado a janela no mesmo dia. Cron foi descartado de propósito — o GitHub **desativa workflow agendado após 60 dias sem atividade no repositório público**, ou seja, a vigia se desligaria exatamente no período de silêncio em que ela seria mais útil.

O mesmo script roda como **guarda no workflow**, antes do Pack: a tag que não tem cadeia íntegra falha cedo, com a mensagem dizendo qual tag criar, em vez de terminar em `NU5104` — que não diz.


O MinVer versiona cada pacote pela **própria** tag: um `ProjectReference` para outro pacote publicável (ex.: SDK → SharedKernel) entra no `.nupkg` com a versão que o MinVer calcula para a dependência **naquele commit**. Se a última tag da dependência não estiver no commit sendo empacotado (height > 0), a dependência resolve como pré-release (`0.3.1-alpha.0.N`) e o Pack falha com NU5104 — "a stable release should not have a prerelease dependency" (warnings = erros).

Confirmado empiricamente: `sdk/v0.4.0` falhou no Pack porque a última tag do SharedKernel (`sharedkernel/v0.3.0`) estava 24 commits atrás. Correção: taguear a dependência no **mesmo commit** (patch bump se ela não mudou de forma relevante), publicar a dependência primeiro e então (re)executar o publish do dependente. Ao liberar qualquer pacote com `ProjectReference` publicável, conferir isso ANTES de empurrar a tag.

## 4. Tabela de referência: prefixo → projeto

Espelha o script `case` do workflow — atualizar aqui sempre que o workflow mudar.

| Prefixo da tag | Projeto |
|---|---|
| `sharedkernel/v*` | `src/SharedKernel/Secco.SharedKernel/Secco.SharedKernel.csproj` |
| `sdk/v*` | `src/SDK/Secco.SDK.AspNetCore/Secco.SDK.AspNetCore.csproj` |
| `sdk-efcore/v*` | `src/SDK/Secco.SDK.EntityFrameworkCore/Secco.SDK.EntityFrameworkCore.csproj` |
| `sdk-testing/v*` | `src/SDK/Secco.SDK.Testing/Secco.SDK.Testing.csproj` |
| `sdk-credentials/v*` | `src/SDK/Secco.SDK.ClientCredentials/Secco.SDK.ClientCredentials.csproj` |
| `sdk-relyingparty/v*` | `src/SDK/Secco.SDK.RelyingParty/Secco.SDK.RelyingParty.csproj` |
| `sdk-email/v*` | `src/SDK/Secco.SDK.Email/Secco.SDK.Email.csproj` |
| `sdk-logging/v*` | `src/SDK/Secco.SDK.Logging/Secco.SDK.Logging.csproj` |
| `sdk-imaging/v*` | `src/SDK/Secco.SDK.Imaging/Secco.SDK.Imaging.csproj` |
| `sdk-documents/v*` | `src/SDK/Secco.SDK.Documents/Secco.SDK.Documents.csproj` |
| `logstream-client/v*` | `src/LogStream/Secco.LogStream.Client/Secco.LogStream.Client.csproj` |
| `notificationhub-client/v*` | `src/NotificationHub/Secco.NotificationHub.Client/Secco.NotificationHub.Client.csproj` |
| `securegate-client/v*` | `src/SecureGate/Secco.SecureGate.Client/Secco.SecureGate.Client.csproj` |
| `templates/v*` | `templates/Secco.Templates.csproj` |

## 5. Projeto fora da `Secco.Platform.slnx`

Hoje só `templates/Secco.Templates.csproj` está nesse caso — fora da `.slnx` **de propósito** (não é produto buildável, é o gerador de templates). Consequência: o step de Pack do workflow **não pode usar `--no-build`**. O `dotnet build Secco.Platform.slnx` do job nunca restaura nem builda esse projeto, então `--no-build` no Pack falha com `NETSDK1004` (assets file não encontrado). O workflow atual já reflete isso (Pack deixa o `dotnet pack` restaurar/buildar por conta própria) — este item existe para ninguém "otimizar" reintroduzindo `--no-build` e quebrar esse pacote de novo.

## 5.1. O que avisa que falta publicar

Publicar é o passo que mais escapa: o código entra na `main` e a tag fica para depois. Três automações cobrem isso, todas em `scripts/check-release-chain.py`:

| Comando | Quando roda | O que responde |
|---|---|---|
| `--pendentes` | job `release-pendente` do CI, **a cada push na `main`** | que pacote tem fonte entregue e não publicada |
| (alvo, ex. `sdk/v`) | passo `Check release chain` do publish, **antes do Pack** | que tag de dependência falta neste commit — em vez de NU5104, que não diz qual |
| `--dependentes <alvo>` | último passo do publish | quem depende do que acabou de sair e ficou com versão antiga no feed |

Os três **avisam, não reprovam**: release pendente não é build quebrado, e reprovar a `main` a cada commit até alguém publicar vira ruído que se aprende a ignorar. O relatório vai para o resumo do run.

O gatilho é push na `main`, e não cron, de propósito: o GitHub desativa workflow agendado após 60 dias sem atividade no repositório — justamente o repositório parado onde o aviso mais faria falta.

**Ponto cego já corrigido, que vale conhecer:** a detecção conta commits na fonte do pacote, e um client NSwag não tem fonte própria — é gerado do `openapi.json`, que mora no projeto da Api. Até 2026-09-07 mudança de contrato não acusava pendência no client. O script passou a somar os caminhos de `OpenApiReference` ao diretório do projeto.

## 6. Verificar, não assumir

Push de tag bem-sucedido **não** significa que o publish rodou. Depois de empurrar, confirmar o workflow de fato disparou e concluiu:

```bash
gh run list --workflow=publish-packages.yml --limit 10
```

Ou checar a aba Actions no GitHub. Se uma tag não aparecer como run recente, ela provavelmente caiu na limitação da seção 3 (batch >3 tags).

**Recuperação — republicar uma tag que já existe**, sem cirurgia em tag:

```bash
gh workflow run publish-packages.yml -f tag=sdk-logging/v0.1.1
```

O `workflow_dispatch` faz checkout **da tag** (é dela que o MinVer tira a versão) e segue idêntico ao caminho do push. Serve também para reexecutar uma publicação que falhou por motivo transitório. Apagar e reempurrar a tag continua funcionando, mas é o caminho pior: durante a janela em que a tag não existe, a guarda de cadeia de qualquer dependente em execução reprova.

## 6.1. Imagens Docker da plataforma (ADR-0062)

As imagens dos serviços (`secco-securegate`, `secco-logstream`, `secco-notificationhub`, `secco-adminportal`) têm workflow próprio, `.github/workflows/publish-images.yml`, disparado pela tag **da plataforma** `vX.Y.Z`, sem prefixo. Ela publica as quatro imagens com `X.Y.Z` e `X.Y`, nunca `latest`.

- **Client com contrato novo pede imagem nova.** Publicou `<produto>-client/vX.Y.Z` porque o `openapi.json` mudou? O serviço que atende esse contrato só existe na `main` até sair a próxima `vX.Y.Z`. O adotante que sobe o client antes disso fica com um campo que a imagem publicada não devolve. Isso aconteceu com o `Secco.SecureGate.Client` 0.27.0: a Intranet já o usava, e a última imagem era a 0.2.0, sem `effectiveRoles`. Ao publicar esse client, publique também as imagens, na mesma levada. O passo "Imagens com codigo por publicar" do job `release-pendente` (CI) lista o código de serviço que ainda não saiu em imagem. Depois da imagem, avise o adotante (o `secco-intranet`): o guia de deploy e o CHANGELOG dele citam a versão de imagem exigida.
- **Ordem: pacotes primeiro, imagem depois.** O job `verify` roda `scripts/check-image-contracts.sh` e **recusa** a release se o `openapi.json` de algum produto divergir do da última tag estável `<produto>-client/vX.Y.Z`. Mudou contrato? Publique o client antes. A linha da tabela de compatibilidade sai no resumo do run. Copie-a para o CHANGELOG e para `docs/guia-de-implantacao.md`.
- **Empurre a `vX.Y.Z` sozinha**, nunca junto com tags de pacote, pela mesma regra das três tags da seção 3.
- **O `verify` roda tudo antes de qualquer push:** build amd64, Trivy (reprova em CRITICAL com correção disponível) e `scripts/deploy-smoke.sh`. Se ele falhar, nenhuma imagem sai.
- **Republicar:** `gh workflow run publish-images.yml --ref vX.Y.Z`. Rode a partir da **tag** (`--ref`): a partir de um branch o workflow recusa, porque labels e provenance sairiam com o commit errado.
- **Republicar uma tag antiga move a `X.Y`** para ela (o `metadata-action` não sabe que existe patch mais novo). Republicou a `v0.1.0` depois de sair a `v0.1.1`? Republique a `v0.1.1` em seguida.
- **Release parcial:** o `publish` é uma matriz com `fail-fast: false`. Se uma imagem falhar no push, as outras saem. Reexecute com o comando acima. Tags de imagem são idempotentes para o mesmo commit.
- **Visibilidade no primeiro push de cada imagem:** o GHCR pode criar o pacote **privado**. Confira em `https://github.com/users/<owner>/packages/container/<nome>/settings` e troque para **Public** (passo manual, só do dono do repositório). No GitHub, pacote público não volta a ser privado. Confirme de uma máquina sem login: `docker pull ghcr.io/<owner>/secco-securegate:X.Y.Z`.
- **Conferir o que saiu:** `docker buildx imagetools inspect ghcr.io/<owner>/secco-securegate:X.Y.Z` mostra `linux/amd64`, `linux/arm64` e as attestations (SBOM e provenance).

## 7. Versões atualmente publicadas

Esta skill documenta o **mecanismo** de release, não o estado atual dos pacotes. Para saber o que está publicado agora, ver `docs/getting-started.md` (tabela de versões) — não duplicar essa tabela aqui.
