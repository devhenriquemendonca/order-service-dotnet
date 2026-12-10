# Decisões técnicas

## 1. Arquitetura

- **Clean Architecture em 4 projetos** (`Domain`, `Application`, `Infrastructure`, `Api`) com dependências apontando para dentro. O domínio não conhece EF Core nem ASP.NET.
- **Casos de uso como classes pequenas** (`PlaceOrderHandler`, `ConfirmOrderHandler`…), uma responsabilidade cada, injetadas diretamente nos endpoints. Não usei MediatR: para seis operações, um mediador adicionaria indireção sem ganho real.
- **CQRS leve**: comandos passam pelo agregado (`IOrderRepository` + `IUnitOfWork`); leituras usam `IOrderQueries`, com `AsNoTracking` e projeção direta para DTO.
- **Minimal API** com `MapGroup`, `TypedResults` e metadados OpenAPI.
- **Validação em duas camadas**: FluentValidation valida o *formato* da entrada (400); o domínio protege as *invariantes* (422/409), independentemente de quem o chama.

## 2. Domínio

- `Order` é o **aggregate root**; `OrderItem` só existe dentro dele (owned entity). Toda mudança de estado passa por `Order.Place`, `Confirm` e `Cancel`.
- `Currency` é um **value object** (código ISO-4217 normalizado). Preços ficam em `decimal`, sempre na moeda do pedido. Um produto em outra moeda é rejeitado, em vez de convertido implicitamente.
- **Snapshot de preço**: o item guarda o `UnitPrice` do momento da criação; mudanças de catálogo não alteram pedidos existentes.
- Itens repetidos são **consolidados**. A validação de estoque considera a quantidade somada, e por isso `(order_id, product_id)` é a chave da tabela de itens.
- Erros de negócio são `DomainException` com **código estável** (`stock.insufficient`, `order.invalid_status_transition`…), devolvido no Problem Details.
- IDs de pedido são **UUID v7** (`Guid.CreateVersion7`), ordenáveis no tempo, o que evita fragmentação do índice primário.

## 3. Modelo de estoque

O enunciado deixa o modelo em aberto. Escolhi:

| Momento | Efeito no estoque |
| --- | --- |
| Criar (`Placed`) | Apenas **valida** que há estoque disponível; não reserva |
| Confirmar | **Baixa** o estoque (tudo ou nada); falha com 409 se não houver mais |
| Cancelar `Placed` | Nada a devolver |
| Cancelar `Confirmed` | **Devolve** o estoque |

Motivo: o enunciado diz que a *confirmação* reserva/baixa estoque. Reservar já na criação exigiria expirar reservas de pedidos abandonados (job, TTL), fora do escopo. A desvantagem é que um pedido `Placed` pode não conseguir ser confirmado se o estoque acabar antes, o que é tratado com 409 explícito.

Um modelo com reserva (`Reserved` vs. `OnHand`) seria a evolução natural se a regra de negócio exigir garantir o estoque no momento da criação.

## 4. Idempotência e concorrência

- **Idempotência por estado**: confirmar um pedido `Confirmed` ou cancelar um `Canceled` retorna `200` com o mesmo pedido, sem efeitos colaterais. Isso cobre retries de cliente e de rede sem precisar de uma tabela de *idempotency keys*.
- **Lock pessimista** (`SELECT … FOR UPDATE`) em confirm/cancel, dentro de uma transação:
  1. trava a linha do pedido, o que serializa chamadas concorrentes ao *mesmo* pedido: a segunda espera e então vê `Confirmed`, sem baixar estoque duas vezes;
  2. trava as linhas dos produtos **em ordem de id**, o que serializa pedidos concorrentes do *mesmo* produto sem deadlock, impedindo overselling.
- Há também um `CHECK (available_quantity >= 0)` no banco como última linha de defesa.
- Os dois cenários são cobertos por testes de integração com chamadas paralelas (`Concurrent_confirmations_*`).
- *Alternativa considerada:* concorrência otimista (`xmin`) com retry. Ela é mais escalável sob baixa contenção, mas exige lógica de retry e devolve conflitos ao cliente sob alta contenção, que é exatamente o caso de produtos populares. Para baixa de estoque, o lock curto por linha é mais simples e previsível.
- *Não implementado:* `Idempotency-Key` em `POST /orders`. Hoje, um retry de criação gera um novo pedido. Seria o próximo passo (tabela com chave + hash do payload + resposta).

## 5. Persistência (EF Core + PostgreSQL)

- **Migrations** versionadas em `Infrastructure/Persistence/Migrations`, aplicadas automaticamente na inicialização (`Database:ApplyMigrationsOnStartup`), com retry enquanto o banco sobe. Em produção com várias réplicas, eu moveria isso para um passo de deploy (bundle de migrations ou job), evitando corrida entre instâncias.
- Tabelas/colunas em `snake_case`; `status` gravado como texto (legível em consultas e estável a reordenação do enum); dinheiro em `numeric(18,2)`.
- **Índices** pensados para a listagem, que sempre ordena por `created_at desc`:
  - `(customer_id, created_at desc)`: listagem por cliente, o caso mais comum;
  - `(status, created_at desc)`: filtro por status;
  - `(created_at desc)`: listagem geral e filtro por período.
- **Leituras sem tracking**. A listagem projeta só as colunas do resumo, com `ItemCount` via subquery, sem carregar os itens. O detalhe carrega pedido + itens em uma única consulta.
- **Paginação por offset** (`page`/`pageSize`, máx. 100), como pedido no enunciado. Para volumes muito grandes, paginação por *keyset* (`created_at, id`) evitaria o custo de `OFFSET` alto; a ordenação estável `created_at desc, id desc` já deixa isso preparado.
- `DateTimeOffset` sempre em UTC (`timestamptz`); os filtros `from`/`to` são normalizados para UTC.

## 6. Segurança

- **JWT (HS256)** emitido por `POST /auth/token`, validando emissor, audiência, assinatura, algoritmo e expiração (60 min, *clock skew* de 30 s).
- **Autorização**:
  - *Fallback policy*: todo endpoint exige autenticação, salvo os marcados como anônimos (`/auth/token`, `/health`, docs).
  - **Papéis**: `Admin` acessa tudo; `Customer` acessa apenas pedidos do seu `customer_id` (claim no token).
  - **Autorização por recurso** no caso de uso (`OrderAccessPolicy`): pedido de outro cliente responde **404** (não 403), para não revelar a existência de IDs. Criar ou listar em nome de outro cliente responde 403.
- **Usuários de demonstração** vêm de configuração, e a comparação de senha é em tempo constante, inclusive para usuário inexistente. Em produção isso seria substituído por um *identity provider* (Keycloak, Entra ID, Auth0…), e a API apenas validaria tokens.
- Segredos (chave JWT, senha do banco) entram por variável de ambiente. Os valores do `docker-compose.yml` e do `appsettings.Development.json` são **apenas para demonstração**.
- O container roda com usuário **não-root** (`$APP_UID` da imagem oficial).

## 7. Erros e observabilidade

- Todas as falhas viram **Problem Details (RFC 9457)** por um `IExceptionHandler` central. Exceções inesperadas viram `500` sem vazar detalhes.
- `/health` verifica a conexão com o banco (útil para orquestradores).
- Logging com `LoggerMessage` gerado em compilação.

## 8. Testes

- **Unitários** (rápidos, sem I/O): invariantes do agregado, transições de status, idempotência, atomicidade da baixa de estoque, validação e regras de acesso. Os casos de uso usam *fakes* em memória escritos à mão, em vez de mocks, para testar comportamento e não chamadas.
- **Integração**: `WebApplicationFactory` + **Testcontainers** com PostgreSQL real, porque os pontos críticos (migrations, `FOR UPDATE`, índices, conversões) não se comportam igual em banco em memória. Cada teste cria seus próprios produtos e clientes, então os testes são independentes entre si e não dependem do seed.

## 9. Qualidade

- `TreatWarningsAsErrors` + analisadores .NET (`latest-recommended`), *nullable* habilitado.
- **Central Package Management** (`Directory.Packages.props`), com *transitive pinning* para corrigir uma vulnerabilidade conhecida em dependência transitiva.

## 10. Melhorias futuras

- `Idempotency-Key` para `POST /orders`.
- Paginação por keyset.
- Outbox + eventos de domínio (`OrderConfirmed`, `OrderCanceled`) para integração com outros serviços.
- Rate limiting em `/auth/token`.
- OpenTelemetry (traces/métricas) e logs estruturados em JSON.
- Pipeline de CI (build, testes, análise de vulnerabilidades, imagem).