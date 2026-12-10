# Secco.SDK.Testing

Base das factories de teste de integração da Secco Platform (ADR-0012, ADR-0027). Sobe a API real no ambiente `Testing` contra um SQL Server real, emite tokens compatíveis com a configuração de autenticação da plataforma e monta as chaves de tenancy e de permissões.

Produto novo **herda** desta base e não escreve a própria `ApiFactory` — foi a duplicação entre cinco cópias divergentes que motivou o pacote.

## Uso

```csharp
public sealed class MeuProdutoApiFactory : SeccoApiFactory<Program>
{
    protected override string Audience => "secco-meuproduto";

    public Guid TenantAlfa { get; } = Guid.NewGuid();

    protected override Task MigrateAsync(IServiceProvider services) =>
        services.MigrateMeuProdutoTenantDatabasesAsync();

    protected override void ConfigureTestConfiguration(IDictionary<string, string?> settings)
    {
        AddTenant(settings, TenantAlfa, GetConnectionStringFor("secco_meuproduto_alfa"));
        AddRolePermissions(settings, DefaultTestRole, "recursos:read", "recursos:write");
    }
}
```

Nos testes: `factory.CreateToken(factory.TenantAlfa)` para token com tenant e role, `factory.CreateTokenWithScopes("catalog:meuproduto")` para o formato de client credentials, e `factory.EnsureDatabaseMigratedAsync()` antes do primeiro acesso a dados.

## O que a base fixa

- **`ConfigureWebHost` é selado.** A extensão acontece por `ConfigureTestConfiguration`, `ConfigureTestServices` e `OnInitializedAsync`. Selar é o que impede uma cópia divergente de reaparecer por herança.
- **`Audience` e `MigrateAsync` são abstratos** — esquecer de definí-los é erro de compilação, não teste vermelho no CI.
- **Chave de assinatura aleatória por instância** (32 bytes), nunca uma constante. Uma chave embutida num pacote publicado seria de conhecimento público (ADR-0020).
- **Nome de database validado por allowlist** antes de entrar em `CREATE`/`DROP DATABASE`, com sufixo de execução por instância — duas suítes concorrentes não colidem.

## Instância de SQL Server

Por padrão, sobe **um container de SQL Server por processo de teste** (ADR-0063). A primeira factory que inicializa sobe o container, e as seguintes do mesmo processo o reusam. Num projeto de teste com dezenas de classes, sobe um SQL Server só, e não um por classe. Nada é compartilhado entre processos nem entre rodadas: o Resource Reaper (Ryuk) do Testcontainers remove o container no fim do processo.

Com `SECCO_TEST_SQLSERVER` definida com a connection string de um servidor existente, a base usa aquela instância e não sobe container. O `docker compose up -d` da raiz do monorepo serve como essa instância.

Nos dois modos, cada factory recebe os próprios databases, com um sufixo aleatório no nome, e os derruba ao encerrar, best-effort.

**Para quem escreve teste:** o servidor é dividido entre as classes do processo. Por isso:

- objeto de servidor (login, credential) leva sufixo aleatório no nome, nunca nome fixo;
- configuração do servidor inteiro (`sp_configure`) não se altera em teste.

## Databases sem subir a API

Teste de migration, de concorrência ou de engine precisa de banco real, mas não da API. Para ele há o `SeccoTestSqlServer` (ADR-0064). Ele usa o mesmo servidor da factory, o container do processo ou o `SECCO_TEST_SQLSERVER`, sem subir um segundo SQL Server.

```csharp
public sealed class BancosFixture : IAsyncLifetime
{
    private readonly SeccoTestSqlServer _sqlServer = new();

    public Task InitializeAsync() => _sqlServer.StartAsync();

    public string ConnectionStringFor(string nome) => _sqlServer.GetConnectionStringFor(nome);

    public async Task DisposeAsync() => await _sqlServer.DisposeAsync();
}
```

- `GetConnectionStringFor` só monta a connection string: as migrations do EF Core criam o banco. Para quem não cria o próprio banco, há `CreateDatabaseAsync`.
- O nome segue a mesma regra da factory: minúsculas, dígitos e `_`, começando por letra. Ele recebe o sufixo da instância, e o database é derrubado no `DisposeAsync`.
- O tipo não implementa o `IAsyncLifetime` do xUnit de propósito: o ciclo de vida fica com a sua fixture.
