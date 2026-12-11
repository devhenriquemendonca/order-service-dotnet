# Order Service

Solução do teste técnico de .NET: uma API REST para gestão de pedidos com itens e validação de estoque. O enunciado está em [docs/CHALLENGE.md](docs/CHALLENGE.md).

Este README tem duas partes. A primeira descreve como executar, testar e usar a API. A segunda percorre o enunciado item a item, com a solução adotada e a justificativa de cada uma. As alternativas consideradas e os trade-offs estão detalhados em [docs/decisions.md](docs/decisions.md).

---

## Execução

### Com Docker

Pré-requisitos: Git e Docker com Docker Compose.

```bash
git clone https://github.com/devhenriquemendonca/order-service-dotnet.git
cd order-service-dotnet
docker compose up --build
```

Conforme o enunciado, o `docker compose up` sobe a API e o banco em um único comando.

Na inicialização, a API aplica as migrations automaticamente, incluindo um catálogo de produtos de exemplo. Endereços disponíveis:

| Recurso | Endereço |
| --- | --- |
| API | http://localhost:8080 |
| Documentação (Scalar) | http://localhost:8080/scalar |
| Documentação (Swagger UI) | http://localhost:8080/swagger |
| Especificação OpenAPI | http://localhost:8080/openapi/v1.json |
| Health check | http://localhost:8080/health |

Para parar e remover os dados: `docker compose down -v`.

O banco usa o usuário `orders_app`, com uma senha de demonstração definida no `docker-compose.yml`. As credenciais podem ser substituídas pelas variáveis `POSTGRES_USER` e `POSTGRES_PASSWORD` em um arquivo `.env` na raiz. O Postgres só aplica essas variáveis na criação do volume, então elas precisam estar definidas antes do primeiro `up`.

### Execução local da API

Pré-requisitos: [.NET SDK 10](https://dotnet.microsoft.com/download) e um Postgres acessível (o do compose atende):

```bash
docker compose up -d postgres
dotnet run --project src/OrderService.Api
```

A API sobe em http://localhost:5080. No ambiente `Development`, a connection string, a chave do JWT e o usuário de demonstração vêm do `appsettings.Development.json`.

### Testes

```bash
dotnet test
```

| Projeto | Escopo | Dependências |
| --- | --- | --- |
| `OrderService.UnitTests` | Regras de negócio e casos de uso, sem banco ou rede | nenhuma |
| `OrderService.IntegrationTests` | API completa via HTTP, contra um Postgres real provisionado pelo Testcontainers | Docker em execução |

Para executar apenas os testes unitários: `dotnet test tests/OrderService.UnitTests`.

---

## Uso da API

### Autenticação

Há um único usuário de demonstração:

| Usuário | Senha | Papel |
| --- | --- | --- |
| `backoffice` | `senha123` | Admin (acesso a todos os pedidos) |

A API também implementa o papel `Customer`, restrito aos pedidos do próprio cliente. Esse papel é coberto pelos testes de integração, mas não possui usuário de demonstração.

No Scalar ou no Swagger UI, basta chamar `POST /auth/token` e informar o `accessToken` retornado na autenticação Bearer (no Swagger UI, pelo botão **Authorize**).

### Produtos do catálogo de exemplo

| ProductId | Nome | Preço | Estoque |
| --- | --- | --- | --- |
| `0196a1b0-0000-7000-8000-000000000001` | Teclado mecânico | 349,90 BRL | 100 |
| `0196a1b0-0000-7000-8000-000000000002` | Mouse sem fio | 129,90 BRL | 200 |
| `0196a1b0-0000-7000-8000-000000000003` | Monitor 27" 4K | 2199,00 BRL | 25 |
| `0196a1b0-0000-7000-8000-000000000004` | Headset USB | 299,00 BRL | 50 |
| `0196a1b0-0000-7000-8000-000000000005` | Webcam Full HD | 249,90 BRL | 5 |
| `0196a1b0-0000-7000-8000-000000000006` | Laptop (importado) | 1299,00 USD | 10 |

A webcam tem estoque baixo para facilitar o teste de estoque insuficiente, e o laptop está em dólar para exercitar a regra de moeda.

O catálogo, com o estoque atualizado, também está disponível em `GET /products`. É útil para obter os IDs e acompanhar a baixa e a devolução de estoque após confirmações e cancelamentos.

### Fluxo completo com curl

```bash
# 1. obter o token
TOKEN=$(curl -s -X POST http://localhost:8080/auth/token \
  -H "Content-Type: application/json" \
  -d '{"username":"backoffice","password":"senha123"}' | jq -r .accessToken)

# 2. consultar o catálogo (IDs, preços e estoque atual)
curl -s "http://localhost:8080/products?page=1&pageSize=20" -H "Authorization: Bearer $TOKEN"

# 3. criar um pedido
curl -s -X POST http://localhost:8080/orders \
  -H "Authorization: Bearer $TOKEN" -H "Content-Type: application/json" \
  -d '{
        "customerId": "11111111-1111-1111-1111-111111111111",
        "currency": "BRL",
        "items": [
          { "productId": "0196a1b0-0000-7000-8000-000000000001", "quantity": 1 },
          { "productId": "0196a1b0-0000-7000-8000-000000000002", "quantity": 2 }
        ]
      }'

# 4. confirmar ou cancelar (chamadas repetidas retornam o mesmo resultado)
curl -s -X POST http://localhost:8080/orders/{id}/confirm -H "Authorization: Bearer $TOKEN"
curl -s -X POST http://localhost:8080/orders/{id}/cancel  -H "Authorization: Bearer $TOKEN"

# 5. consultar ou listar
curl -s http://localhost:8080/orders/{id} -H "Authorization: Bearer $TOKEN"
curl -s "http://localhost:8080/orders?status=Confirmed&from=2026-01-01T00:00:00Z&page=1&pageSize=20" \
  -H "Authorization: Bearer $TOKEN"
```

### Respostas de erro

Todos os erros seguem o padrão Problem Details (RFC 9457). Violações de regra de negócio incluem um `code` estável, para que o cliente da API não dependa do texto da mensagem:

| Status | Situação | `code` |
| --- | --- | --- |
| 400 | Payload inválido: sem itens, quantidade ≤ 0, `pageSize` > 100… | (erros por campo em `errors`) |
| 401 | Token ausente, inválido ou expirado; credenciais incorretas | |
| 403 | Cliente tentando criar ou listar pedidos de outro cliente | |
| 404 | Pedido inexistente ou pertencente a outro cliente | |
| 409 | Estoque insuficiente ou transição de status inválida | `stock.insufficient`, `order.invalid_status_transition` |
| 422 | Produto inexistente ou em moeda diferente da do pedido | `product.not_found`, `order.currency_mismatch` |

---

## Requisitos do enunciado e solução adotada

### Stack e restrições

- **.NET 8+ e C#**: .NET 10, a versão LTS atual.
- **EF Core com migrations**: as migrations ficam em `src/OrderService.Infrastructure/Persistence/Migrations`.
- **Postgres via Docker**: provisionado pelo `docker-compose.yml`.
- **Web API ou Minimal API**: optei por Minimal API. Para seis endpoints, controllers acrescentariam estrutura sem benefício. Os endpoints são agrupados por contexto (`MapGroup`).
- **Async/await de ponta a ponta**: todo acesso a banco e rede é assíncrono e propaga `CancellationToken` do endpoint até o EF Core.
- **Separação Domain / Application / Infrastructure / API**: quatro projetos, um por camada (detalhes em [Clean Architecture e SOLID](#clean-architecture-e-solid)).
- **xUnit**: utilizado nos dois projetos de teste.
- **`docker compose up` sobe API e banco**: atendido. A API só inicia depois que o healthcheck do Postgres indica que o banco está disponível.

### Entidades

O modelo segue a sugestão do enunciado (`Order`, `OrderItem` e `Product`/`Stock`):

- **`Order`** é o aggregate root. Toda mudança de estado passa por seus métodos (`Place`, `Confirm`, `Cancel`), o que impede que código externo deixe um pedido em estado inválido.
- **`OrderItem`** existe apenas dentro de um pedido e guarda o preço unitário do momento da criação. Alterações posteriores no catálogo não afetam pedidos existentes.
- **`Product`** concentra preço, moeda e estoque disponível (`AvailableQuantity`). Como o enunciado permite um modelo simples, produto e estoque ficaram na mesma entidade.
- **`Currency`** é um value object: normaliza o código (`brl` → `BRL`) e rejeita códigos inválidos antes que cheguem ao domínio.

### 1. Criar pedido — `POST /orders`

Regras do enunciado:

| Regra | Comportamento |
| --- | --- |
| Pedido sem itens | 400 |
| Quantidade deve ser > 0 | 400 |
| Produto deve existir | 422, `product.not_found` |
| Não exceder o estoque disponível | 409, `stock.insufficient` |
| Total = Σ (`unitPrice * quantity`) | Calculado pelo próprio `Order`, nunca recebido do cliente |

Regras adicionais:

- **Itens repetidos são consolidados.** Se o mesmo produto aparece mais de uma vez no payload, as quantidades são somadas em uma única linha, e a validação de estoque considera o total. Sem isso, seria possível contornar o limite de estoque dividindo o item em várias linhas.
- **A moeda do produto deve ser a do pedido.** Um produto em USD em um pedido em BRL é rejeitado, em vez de convertido implicitamente.

O pedido é criado diretamente como **`Placed`**, como o enunciado sugere. O status `Draft` está presente no enum, mas não é utilizado, porque não há um fluxo de edição do pedido antes do fechamento que justifique um rascunho.

A criação apenas **valida** a disponibilidade de estoque, sem reservar. A baixa ocorre na confirmação, conforme descrito no enunciado.

### 2. Confirmar pedido — `POST /orders/{id}/confirm`

- **Somente pedidos `Placed` podem ser confirmados.** Confirmar um pedido cancelado retorna 409.
- **A baixa de estoque é atômica.** O agregado valida o estoque de todos os itens antes de baixar qualquer um. Se algum item não tiver estoque, nenhuma baixa ocorre e a resposta é 409.
- **Idempotência.** Se o pedido já está `Confirmed`, a resposta é 200 com o mesmo pedido, sem nova baixa. A idempotência é garantida pelo estado do pedido, o que é suficiente para confirmação e cancelamento e dispensa uma tabela de chaves de idempotência.

**Concorrência.** Duas confirmações simultâneas do mesmo pedido poderiam ler o status `Placed` ao mesmo tempo e baixar o estoque duas vezes. Para evitar isso, a operação roda em uma transação com lock pessimista (`SELECT ... FOR UPDATE`): primeiro na linha do pedido, depois nas linhas dos produtos, sempre na ordem dos IDs. A segunda chamada aguarda a primeira e encontra o pedido já confirmado. A ordenação dos locks evita deadlock entre pedidos que disputam os mesmos produtos. Os dois cenários são cobertos por testes de integração com chamadas paralelas.

### 3. Cancelar pedido — `POST /orders/{id}/cancel`

- **Pedidos `Placed` e `Confirmed` podem ser cancelados.**
- **O estoque é devolvido apenas se o pedido estava confirmado**, já que só nesse caso houve baixa. Cancelar um pedido `Placed` não altera o estoque.
- **Idempotência.** Cancelar novamente retorna 200 com o mesmo pedido, sem devolver o estoque duas vezes.

O cancelamento usa o mesmo esquema de lock da confirmação.

### 4. Consultar pedido — `GET /orders/{id}`

Retorna o pedido com seus itens em um DTO dedicado. Entidades de domínio não são expostas pela API. A consulta carrega pedido e itens em uma única ida ao banco, sem *change tracking*.

### 5. Listar pedidos — `GET /orders`

- **Paginação obrigatória**: `page` e `pageSize` (máximo de 100). A resposta inclui o total de registros e de páginas.
- **Filtros**: `customerId`, `status` e intervalo de criação (`from`/`to`).
- **Ordenação**: mais recentes primeiro.

A listagem retorna um resumo de cada pedido, com a quantidade de itens calculada no banco, sem carregar os itens.

### Adicional: catálogo de produtos — `GET /products`

Não faz parte do enunciado. Foi incluído para que o consumidor da API descubra os IDs de produto e acompanhe o estoque sem consultar o banco ou a documentação.

- Somente leitura, exige autenticação e é acessível a `Admin` e `Customer`.
- Paginado nos mesmos moldes de `/orders` (máximo de 100 por página), ordenado por nome.
- Consulta sem *change tracking*, projetada diretamente para o DTO.

Optei por não incluir cadastro de produtos nem de clientes. O enunciado não os exige, e o `customerId` é tratado como referência a um cliente gerenciado fora deste serviço.

### Clean Architecture e SOLID

```
src/
  OrderService.Domain          entidades, value objects e invariantes, sem dependências externas
  OrderService.Application     casos de uso, interfaces (portas), DTOs, validação e autorização por recurso
  OrderService.Infrastructure  EF Core, Postgres, migrations, repositórios e emissão do JWT
  OrderService.Api             endpoints, autenticação, tratamento de erros e OpenAPI
tests/
  OrderService.UnitTests
  OrderService.IntegrationTests
```

As dependências apontam para dentro: `Api → Infrastructure → Application → Domain`. O domínio não conhece EF Core nem HTTP. A Application declara as abstrações de que precisa (`IOrderRepository`, `IOrderQueries`, `ITokenIssuer`…) e a Infrastructure as implementa.

Cada caso de uso é uma classe com uma única responsabilidade (`PlaceOrderHandler`, `ConfirmOrderHandler`…), injetada diretamente no endpoint. Não utilizei MediatR: com seis operações, o mediador acrescentaria indireção sem ganho de desacoplamento.

A validação ocorre em duas camadas, com papéis distintos:

- **FluentValidation**, na entrada, valida o formato da requisição (400).
- **O domínio** protege as invariantes de negócio (409/422), independentemente de quem o invoca.

### Testes

O enunciado pede cobertura de regras de negócio, casos de borda e cenários importantes, executável com `dotnet test`. A suíte tem 83 testes:

- **59 unitários**: invariantes de `Order`, `Product` e `Currency`; transições de status válidas e inválidas; idempotência; atomicidade da baixa de estoque; validação e regras de acesso. Os casos de uso são testados com fakes em memória em vez de mocks, para verificar o comportamento e não a sequência de chamadas.
- **24 de integração**: a API completa contra um Postgres real, cobrindo autenticação, ciclo de vida do pedido, idempotência, confirmações concorrentes, paginação, filtros e o catálogo de produtos. O banco real é necessário porque os pontos críticos (lock `FOR UPDATE`, migrations, índices) não têm o mesmo comportamento em um provider em memória.

### Segurança (JWT)

- `POST /auth/token` emite um JWT com validade de 60 minutos.
- Todos os endpoints exigem autenticação, exceto login, health check e documentação.
- **Autorização básica**, conforme o checklist: `Admin` acessa todos os pedidos e `Customer` apenas os do próprio cliente. O acesso a um pedido de outro cliente retorna 404, e não 403, para não revelar a existência do ID.

Os usuários são definidos em configuração por se tratar de um teste. Em produção, a autenticação seria delegada a um identity provider (Keycloak, Entra ID…), e a API apenas validaria os tokens.

### Performance

- Consultas de leitura sem *change tracking*, projetadas diretamente para o DTO.
- Índices alinhados à listagem, que sempre ordena por data de criação: `(customer_id, created_at desc)`, `(status, created_at desc)` e `(created_at desc)`.
- IDs de pedido em UUID v7, ordenáveis no tempo, o que reduz a fragmentação do índice primário em relação a GUIDs aleatórios.
- Locks restritos às linhas envolvidas e mantidos apenas durante a confirmação ou o cancelamento.

### Operacional

- **`docker compose up` sobe API e banco**: atendido.
- **Migrations aplicadas automaticamente**: atendido. A API aplica as migrations na inicialização, com novas tentativas enquanto o banco não estiver disponível.
- **README com passos para executar, testar e usar**: este documento.

### Checklist do enunciado

- [x] API roda local e via Docker
- [x] Migrations aplicadas automaticamente
- [x] Endpoints obrigatórios implementados
- [x] JWT + autorização básica funcionando
- [x] `dotnet test` passando
- [x] README com passo a passo

---

Alternativas consideradas e trade-offs: [docs/decisions.md](docs/decisions.md).
