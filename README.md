# Order Service

API REST para gestão de **pedidos** com itens e validação de estoque, em **.NET 10**, com Clean Architecture, EF Core + PostgreSQL, autenticação JWT e testes automatizados.

> Enunciado: [docs/CHALLENGE.md](docs/CHALLENGE.md) · Decisões técnicas: [docs/decisions.md](docs/decisions.md)

## Sumário

- [Como rodar (Docker)](#como-rodar-docker)
- [Como rodar localmente](#como-rodar-localmente)
- [Testes](#testes)
- [Usando a API](#usando-a-api)
- [Arquitetura](#arquitetura)
- [Regras de negócio](#regras-de-negócio)

## Como rodar (Docker)

Pré-requisito: Docker com Docker Compose.

```bash
docker compose up --build
```

Isso sobe o **PostgreSQL** e a **API**; as migrations (incluindo um catálogo de produtos de exemplo) são aplicadas automaticamente na inicialização.

| Recurso | URL |
| --- | --- |
| API | http://localhost:8080 |
| Documentação interativa (Scalar) | http://localhost:8080/scalar |
| OpenAPI JSON | http://localhost:8080/openapi/v1.json |
| Health check | http://localhost:8080/health |

Para parar e apagar os dados: `docker compose down -v`.

## Como rodar localmente

Pré-requisitos: [.NET SDK 10](https://dotnet.microsoft.com/download) e um PostgreSQL acessível (o do compose serve):

```bash
docker compose up -d postgres
dotnet run --project src/OrderService.Api
```

A API sobe em http://localhost:5080 (ambiente `Development`, que já traz chave JWT e usuários de demonstração em `appsettings.Development.json`).

## Testes

```bash
dotnet test
```

| Projeto | O que cobre | Dependências |
| --- | --- | --- |
| `OrderService.UnitTests` | Invariantes do domínio (`Order`, `Product`, `Currency`), casos de uso, autorização por recurso e validação | nenhuma |
| `OrderService.IntegrationTests` | API ponta a ponta (HTTP → EF Core → PostgreSQL real), JWT, idempotência, concorrência, paginação e filtros | Docker (sobe um PostgreSQL via Testcontainers) |

Para rodar só os testes unitários: `dotnet test tests/OrderService.UnitTests`.

## Usando a API

### Usuários de demonstração

| Usuário | Senha | Papel | CustomerId |
| --- | --- | --- | --- |
| `admin` | `admin123` | Admin | – (acessa todos os pedidos) |
| `alice` | `alice123` | Customer | `11111111-1111-1111-1111-111111111111` |
| `bob` | `bob123` | Customer | `22222222-2222-2222-2222-222222222222` |

### Produtos de exemplo (seed)

| ProductId | Nome | Preço | Estoque |
| --- | --- | --- | --- |
| `0196a1b0-0000-7000-8000-000000000001` | Teclado mecânico | 349,90 BRL | 100 |
| `0196a1b0-0000-7000-8000-000000000002` | Mouse sem fio | 129,90 BRL | 200 |
| `0196a1b0-0000-7000-8000-000000000003` | Monitor 27" 4K | 2199,00 BRL | 25 |
| `0196a1b0-0000-7000-8000-000000000004` | Headset USB | 299,00 BRL | 50 |
| `0196a1b0-0000-7000-8000-000000000005` | Webcam Full HD | 249,90 BRL | 5 |
| `0196a1b0-0000-7000-8000-000000000006` | Laptop (importado) | 1299,00 USD | 10 |

### Endpoints

| Método | Rota | Descrição |
| --- | --- | --- |
| `POST` | `/auth/token` | Troca usuário/senha por um JWT |
| `POST` | `/orders` | Cria um pedido (`Placed`) |
| `POST` | `/orders/{id}/confirm` | Confirma e baixa o estoque (idempotente) |
| `POST` | `/orders/{id}/cancel` | Cancela e devolve o estoque se já confirmado (idempotente) |
| `GET` | `/orders/{id}` | Pedido com itens |
| `GET` | `/orders?customerId=&status=&from=&to=&page=&pageSize=` | Listagem paginada (mais recentes primeiro) |

### Exemplo com curl

```bash
# 1. token
TOKEN=$(curl -s -X POST http://localhost:8080/auth/token \
  -H "Content-Type: application/json" \
  -d '{"username":"alice","password":"alice123"}' | jq -r .accessToken)

# 2. criar pedido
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

# 3. confirmar / cancelar (podem ser repetidos com o mesmo resultado)
curl -s -X POST http://localhost:8080/orders/{id}/confirm -H "Authorization: Bearer $TOKEN"
curl -s -X POST http://localhost:8080/orders/{id}/cancel  -H "Authorization: Bearer $TOKEN"

# 4. consultar / listar
curl -s http://localhost:8080/orders/{id} -H "Authorization: Bearer $TOKEN"
curl -s "http://localhost:8080/orders?status=Confirmed&from=2026-01-01T00:00:00Z&page=1&pageSize=20" \
  -H "Authorization: Bearer $TOKEN"
```

Na UI do Scalar (`/scalar`), gere o token em `POST /auth/token` e informe-o na autenticação *Bearer*.

### Respostas de erro

Erros seguem o padrão **Problem Details (RFC 9457)**. Violações de regra de negócio trazem um `code` estável:

| Status | Quando | `code` |
| --- | --- | --- |
| 400 | Payload/parâmetros inválidos (sem itens, quantidade ≤ 0, `pageSize` > 100…) | – (lista `errors` por campo) |
| 401 | Sem token, token inválido/expirado ou credenciais erradas | – |
| 403 | Cliente tentando criar/listar pedidos de outro cliente | – |
| 404 | Pedido inexistente (ou de outro cliente) | – |
| 409 | Estoque insuficiente / transição de status inválida | `stock.insufficient`, `order.invalid_status_transition` |
| 422 | Produto inexistente, moeda divergente do produto | `product.not_found`, `order.currency_mismatch` |

## Arquitetura

```
src/
  OrderService.Domain          Entidades, value objects e invariantes (sem dependências)
  OrderService.Application     Casos de uso, portas (interfaces), DTOs, validação, autorização por recurso
  OrderService.Infrastructure  EF Core/PostgreSQL, migrations, repositórios, queries de leitura, emissão de JWT
  OrderService.Api             Minimal API: endpoints, autenticação, Problem Details, OpenAPI
tests/
  OrderService.UnitTests
  OrderService.IntegrationTests
```

As dependências apontam para dentro: `Api → Infrastructure → Application → Domain`. A camada Application define as interfaces (`IOrderRepository`, `IUnitOfWork`, `IOrderQueries`, `ITokenIssuer`…) e a Infrastructure as implementa.

## Regras de negócio

- Pedido nasce como **`Placed`**; precisa de ao menos um item, quantidades > 0, produtos existentes, todos na moeda do pedido e com estoque disponível.
- Itens repetidos do mesmo produto são consolidados em uma linha; o preço unitário é congelado no momento da criação.
- `Total = Σ (unitPrice × quantity)`.
- **Confirmar** (`Placed → Confirmed`) baixa o estoque de forma atômica (tudo ou nada). Repetir a chamada retorna o mesmo pedido, sem baixar de novo.
- **Cancelar** (`Placed/Confirmed → Canceled`) devolve o estoque somente se o pedido já estava confirmado. Repetir a chamada retorna o mesmo pedido.
- Confirmar um pedido cancelado → `409`.
- Clientes só enxergam e alteram os próprios pedidos; `Admin` acessa todos.

Detalhes e trade-offs em [docs/decisions.md](docs/decisions.md).