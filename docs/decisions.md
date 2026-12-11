# Decisões técnicas

Este documento reúne as decisões técnicas do projeto: a solução adotada, as alternativas consideradas e os trade-offs de cada escolha. As seções seguem os critérios da seção "O que avaliamos" do enunciado.

## Arquitetura e separação de responsabilidades

O código está dividido em quatro projetos (Domain, Application, Infrastructure e Api), com as dependências apontando para dentro. O objetivo principal é manter as regras de negócio independentes de banco e de HTTP. Assim, o agregado `Order` pode ser testado apenas com instâncias em memória.

Cada caso de uso é implementado como um *handler* dedicado, injetado diretamente no endpoint. Avaliei o uso de MediatR, mas, com seis operações, ele adicionaria uma camada de indireção sem ganho real de desacoplamento e tornaria mais difícil rastrear o fluxo de uma requisição.

Leitura e escrita seguem caminhos distintos, em um CQRS leve. Comandos passam pelo agregado (`IOrderRepository` + `IUnitOfWork`), onde estão as invariantes. Consultas usam `IOrderQueries` e projetam diretamente para o DTO, já que não há regra de negócio a proteger. Não há bancos separados: a intenção é apenas não materializar o agregado quando o objetivo é exibir dados.

Optei por Minimal API em vez de controllers pelo tamanho do projeto. Com `MapGroup` e `TypedResults`, os endpoints ficam organizados e o documento OpenAPI reflete os tipos de retorno corretos.

## Domínio

- **`Order` é o aggregate root.** `OrderItem` só existe dentro dele, e toda mudança de estado passa por `Place`, `Confirm` e `Cancel`. Não há caminho para alterar o status sem passar pelas invariantes.
- **`Currency` é um value object.** Normaliza o código ISO 4217 (`brl` → `BRL`) e rejeita códigos inválidos. Valores monetários são `decimal`, sempre na moeda do pedido. Produtos em outra moeda são rejeitados: uma conversão exigiria uma fonte de cotação fora do escopo, e uma conversão implícita seria mais arriscada do que um erro explícito.
- **Snapshot de preço.** O `OrderItem` registra o `UnitPrice` no momento da criação. Alterações de preço no catálogo não afetam pedidos existentes.
- **Consolidação de itens repetidos.** O mesmo produto informado mais de uma vez tem as quantidades somadas. Além de simplificar o modelo, isso impede que a validação de estoque seja contornada com a divisão do item em várias linhas. No banco, a chave da tabela de itens é `(order_id, product_id)`.
- **Erros de negócio com código estável** (`stock.insufficient`, `order.invalid_status_transition`…), retornados no Problem Details. A mensagem pode mudar, mas o código é um contrato da API.
- **IDs de pedido em UUID v7.** Por serem ordenáveis no tempo, as inserções acontecem no fim do índice primário, evitando a fragmentação causada por GUIDs aleatórios.
- **Timestamps com precisão de microssegundos.** Identifiquei esse ponto pelos testes de integração. O .NET trabalha com precisão de 100 ns e o `timestamptz` do Postgres com 1 µs. Com isso, a resposta de uma confirmação (valor em memória) e uma consulta posterior (valor persistido) exibiam `confirmedAt` ligeiramente diferentes. A correção foi feita no agregado, que trunca os timestamps para microssegundos no momento da atribuição, mantendo o valor retornado consistente com o persistido.

## Modelo de estoque

O enunciado deixa o modelo de estoque em aberto. A modelagem adotada:

| Momento | Efeito no estoque |
| --- | --- |
| Criação (`Placed`) | Apenas valida a disponibilidade, sem reserva |
| Confirmação | Baixa o estoque de todos os itens de forma atômica |
| Cancelamento de pedido `Placed` | Nenhum, pois não houve baixa |
| Cancelamento de pedido `Confirmed` | Devolve o estoque |

A justificativa é que o enunciado atribui à *confirmação* a reserva ou baixa do estoque. Reservar na criação exigiria um mecanismo de expiração para pedidos abandonados (job ou TTL), fora do escopo.

O trade-off é que um pedido `Placed` pode não ser confirmado se o estoque se esgotar no intervalo. Esse caso retorna 409 com uma mensagem explícita. Se o negócio exigir garantia de estoque desde a criação, a evolução natural é separar estoque reservado de estoque físico (`Reserved` × `OnHand`).

## Idempotência e concorrência

**Idempotência por estado.** Confirmar um pedido já confirmado, ou cancelar um já cancelado, retorna 200 com o mesmo pedido e sem efeitos colaterais. Isso cobre retentativas de cliente e de rede sem exigir uma tabela de *idempotency keys*.

**Concorrência.** Os dois cenários críticos são confirmações simultâneas do mesmo pedido, que poderiam baixar o estoque duas vezes, e pedidos diferentes disputando as últimas unidades de um produto, o que poderia gerar overselling. Confirmação e cancelamento executam em uma transação com lock pessimista (`SELECT ... FOR UPDATE`):

1. Lock na linha do pedido. Chamadas concorrentes ao mesmo pedido são serializadas, e a segunda encontra o pedido já `Confirmed`.
2. Lock nas linhas dos produtos, sempre em ordem de ID. Pedidos que disputam os mesmos produtos são serializados sem risco de deadlock, o que impede overselling.

Como última linha de defesa, o banco tem a constraint `CHECK (available_quantity >= 0)`. Os dois cenários são cobertos por testes de integração com chamadas paralelas (`Concurrent_confirmations_*`).

**Alternativa considerada:** concorrência otimista com a coluna `xmin` do Postgres e retry. Ela escala melhor sob baixa contenção, mas produtos populares são justamente o cenário de alta contenção, em que o cliente receberia conflitos com frequência. Para baixa de estoque, um lock curto por linha é mais simples e previsível.

**Fora do escopo:** idempotência em `POST /orders`. Hoje, uma retentativa de criação gera um novo pedido. O próximo passo seria aceitar um cabeçalho `Idempotency-Key` e persistir a chave com o hash do payload e a resposta.

## Catálogo de produtos (`GET /products`)

O enunciado não prevê endpoints de produto. Durante os testes manuais, porém, ficou claro que o consumidor da API não tinha como descobrir os IDs válidos nem acompanhar o estoque. Por isso incluí uma listagem somente leitura, paginada como `/orders`, que segue o mesmo caminho de leitura (`IProductQueries`, sem *change tracking*, projeção direta para DTO).

Avaliei também endpoints de cadastro de produto e de cliente e optei por não implementá-los:

- **Cadastro de produto** traria decisões fora do escopo: quem pode cadastrar e como alterações de preço e estoque interagem com pedidos em aberto. O seed já cobre os cenários relevantes, como estoque baixo e moeda diferente.
- **Cadastro de cliente** não pertence a este serviço. O `customerId` é uma referência a um cliente gerenciado externamente, por outro serviço ou pelo identity provider, e por isso não é validado aqui.

## Persistência (EF Core + PostgreSQL)

- **Migrations** versionadas em `Infrastructure/Persistence/Migrations` e aplicadas na inicialização (`Database:ApplyMigrationsOnStartup`), com retry enquanto o banco não estiver disponível. Para a avaliação, isso garante que `docker compose up` seja suficiente. Em produção com múltiplas réplicas, a aplicação das migrations passaria para uma etapa do deploy (migration bundle ou job), evitando concorrência entre instâncias.
- **Analisadores fora das migrations.** O projeto usa `TreatWarningsAsErrors`, e o código gerado pelo EF dispara regras de análise. Um `.editorconfig` na pasta marca esse código como gerado (`generated_code = true`).
- **Convenções.** Tabelas e colunas em `snake_case`, padrão no Postgres. O status é persistido como texto, legível em consultas e imune a reordenações do enum. Valores monetários em `numeric(18,2)`.
- **Índices** alinhados à listagem, que sempre ordena por `created_at desc`: `(customer_id, created_at desc)` para o filtro mais comum, `(status, created_at desc)` e `(created_at desc)` para listagem geral e por período.
- **Leituras sem *change tracking*.** A listagem projeta apenas as colunas do resumo, com a quantidade de itens calculada por subquery, sem carregar os itens. O detalhe carrega pedido e itens em uma única consulta.
- **Paginação por offset** (`page`/`pageSize`, máximo de 100), como pede o enunciado. Em volumes grandes, `OFFSET` alto se torna custoso, e a alternativa seria paginação por keyset (`created_at, id`). A ordenação já é estável nesses campos, o que facilita essa evolução.
- **Datas em UTC** (`timestamptz`). Os filtros `from` e `to` são normalizados para UTC antes da consulta.

## Segurança

- **JWT (HS256)** emitido por `POST /auth/token`, com validação de emissor, audiência, assinatura, algoritmo e expiração (60 minutos, com tolerância de 30 segundos de diferença de relógio).
- **Autenticação obrigatória por padrão**, via *fallback policy*: um novo endpoint já nasce protegido. Apenas login, health check e documentação são anônimos.
- **Autorização por papel e por recurso.** `Admin` acessa todos os pedidos e `Customer` apenas os do próprio `customerId`, informado no token. A verificação ocorre no caso de uso (`OrderAccessPolicy`), não apenas no endpoint. O acesso a um pedido de outro cliente retorna 404, e não 403, para não revelar a existência do ID.
- **Usuário de demonstração.** Há um único usuário (`backoffice` / `senha123`), para simplificar a avaliação. A comparação de senha tem tempo constante, inclusive para usuários inexistentes, evitando a enumeração de usuários por tempo de resposta. Em produção, a autenticação seria delegada a um identity provider (Keycloak, Entra ID, Auth0…), e a API apenas validaria os tokens.
- **Segredos por variável de ambiente.** A chave do JWT e a senha do banco são configuráveis por ambiente. Os valores do `docker-compose.yml` e do `appsettings.Development.json` são exclusivamente para demonstração, e as credenciais do banco no compose podem ser substituídas por um `.env`. O `appsettings.json` base não contém connection string: sem configuração explícita, a API falha na inicialização em vez de tentar uma credencial padrão.
- **Container sem root**, com o usuário não privilegiado (`$APP_UID`) da imagem oficial do .NET.

## Erros, documentação e observabilidade

- **Problem Details (RFC 9457)** para todas as falhas, por meio de um `IExceptionHandler` central. Exceções não tratadas resultam em 500 sem expor detalhes internos.
- **`/health`** verifica a conexão com o banco, para uso por orquestradores e pelo próprio Docker.
- **Logging** com `LoggerMessage` gerado em tempo de compilação, sem alocações desnecessárias.
- **Scalar e Swagger UI.** A partir do .NET 9, o documento OpenAPI é gerado pelo pacote oficial `Microsoft.AspNetCore.OpenApi`, que não inclui interface visual. Adicionei duas interfaces sobre o mesmo documento: o Scalar, a combinação mais adotada com o pacote oficial, e o Swagger UI, por ser a interface mais conhecida. Como ambas consomem o mesmo `/openapi/v1.json`, não há divergência entre elas.

## Testes

- **Unitários**, sem I/O: invariantes do agregado, transições de status, idempotência, atomicidade da baixa de estoque, validação e regras de acesso. Os casos de uso são testados com fakes em memória em vez de mocks, para verificar o comportamento (por exemplo, se o estoque foi baixado) e não a sequência de chamadas. Isso torna os testes menos sensíveis a refatorações internas.
- **Integração**, com `WebApplicationFactory` e um Postgres real via Testcontainers. Os pontos críticos (lock `FOR UPDATE`, migrations, índices e conversões de tipo) não se comportam da mesma forma em um provider em memória. Cada teste cria seus próprios produtos e clientes, de modo que os testes são independentes entre si e do seed.

## Qualidade de código

- `TreatWarningsAsErrors`, analisadores do .NET em `latest-recommended` e *nullable reference types* habilitado.
- **Central Package Management** (`Directory.Packages.props`), com *transitive pinning* para corrigir uma vulnerabilidade conhecida em uma dependência transitiva.
