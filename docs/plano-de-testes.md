# Plano de testes manuais

Roteiro para validar a API localmente, cobrindo os requisitos do enunciado. Todos os resultados esperados foram verificados contra a API em execução.

## Preparação

1. Subir o ambiente a partir de um banco limpo: `docker compose down -v` seguido de `docker compose up --build`. Os estoques e as contagens de pedidos esperados neste roteiro partem desse estado.
2. Abrir o Swagger UI em http://localhost:8080/swagger (ou o Scalar em http://localhost:8080/scalar).
3. Executar `POST /auth/token` com `{"username":"backoffice","password":"senha123"}` e copiar o `accessToken`.
4. Clicar em **Authorize** e colar **apenas o token**, sem o prefixo `Bearer` e sem aspas.

Os cenários devem ser executados **na ordem**, porque os testes de estoque dependem dos anteriores. Estoque inicial: teclado 100, mouse 200, webcam 5. Para repetir o roteiro, recrie o banco como no passo 1.

IDs usados no roteiro:

| Referência | Valor |
| --- | --- |
| Cliente A | `11111111-1111-1111-1111-111111111111` |
| Cliente B | `22222222-2222-2222-2222-222222222222` |
| Teclado (BRL, estoque 100) | `0196a1b0-0000-7000-8000-000000000001` |
| Mouse (BRL, estoque 200) | `0196a1b0-0000-7000-8000-000000000002` |
| Webcam (BRL, estoque 5) | `0196a1b0-0000-7000-8000-000000000005` |
| Laptop (USD) | `0196a1b0-0000-7000-8000-000000000006` |

---

## 1. Ambiente

| # | Ação | Resultado esperado | OK |
| --- | --- | --- | --- |
| 1.1 | `GET /health` | 200, `Healthy` | [ ] |
| 1.2 | Abrir `/swagger` e `/scalar` | Ambas as interfaces carregam e listam os endpoints de Auth, Orders e Products | [ ] |
| 1.3 | Conferir as tabelas no banco | `orders`, `order_items`, `products` e `__EFMigrationsHistory` criadas automaticamente | [ ] |

Para o item 1.3: `docker exec -it nstech-postgres-1 psql -U orders_app -d orders -c "\dt"`.

## 2. Autenticação

| # | Ação | Resultado esperado | OK |
| --- | --- | --- | --- |
| 2.1 | `POST /auth/token` com `backoffice` / `senha123` | 200, com `accessToken` | [ ] |
| 2.2 | `POST /auth/token` com senha incorreta | 401 | [ ] |
| 2.3 | `GET /orders` sem token (Logout no Authorize) | 401 | [ ] |
| 2.4 | `GET /orders` com o header `Bearer Bearer <token>` | 401, com `WWW-Authenticate: Bearer error="invalid_token"` | [ ] |

Depois do item 2.3, autorize novamente.

## 3. Catálogo de produtos

| # | Ação | Resultado esperado | OK |
| --- | --- | --- | --- |
| 3.1 | `GET /products` | 200, 6 produtos ordenados por nome, com o estoque atual | [ ] |
| 3.2 | `GET /products?pageSize=101` | 400 | [ ] |
| 3.3 | `GET /products?page=0` | 400 | [ ] |

## 4. Criar pedido — `POST /orders`

| # | Payload | Resultado esperado | OK |
| --- | --- | --- | --- |
| 4.1 | Cliente A, BRL, teclado × 1 + mouse × 2 | 201, `status: Placed`, `total: 609.70`, header `Location` com `/orders/{id}`. **Guardar o id como Pedido 1** | [ ] |
| 4.2 | `items: []` | 400, erro de validação em `items` | [ ] |
| 4.3 | Teclado com `quantity: 0` | 400 | [ ] |
| 4.4 | `productId` inexistente (`00000000-0000-0000-0000-000000000001`) | 422, `code: product.not_found` | [ ] |
| 4.5 | Pedido em BRL com o laptop (USD) | 422, `code: order.currency_mismatch` | [ ] |
| 4.6 | Webcam × 6 (estoque 5) | 409, `code: stock.insufficient` | [ ] |
| 4.7 | Cliente A, teclado × 1 + teclado × 2 (mesmo produto repetido) | 201, **uma** linha com `quantity: 3`. **Guardar como Pedido 2** | [ ] |
| 4.8 | `GET /products` | Estoques **inalterados** (teclado 100, mouse 200). A criação apenas valida, sem reservar | [ ] |

Payload base do item 4.1:

```json
{
  "customerId": "11111111-1111-1111-1111-111111111111",
  "currency": "BRL",
  "items": [
    { "productId": "0196a1b0-0000-7000-8000-000000000001", "quantity": 1 },
    { "productId": "0196a1b0-0000-7000-8000-000000000002", "quantity": 2 }
  ]
}
```

## 5. Confirmar pedido — `POST /orders/{id}/confirm`

| # | Ação | Resultado esperado | OK |
| --- | --- | --- | --- |
| 5.1 | Confirmar o Pedido 1 | 200, `status: Confirmed`, `confirmedAt` preenchido | [ ] |
| 5.2 | `GET /products` | Teclado 99, mouse 198 | [ ] |
| 5.3 | Confirmar o Pedido 1 novamente | 200, **mesmo** `confirmedAt` do item 5.1 | [ ] |
| 5.4 | `GET /products` | Teclado continua 99 (sem baixa duplicada) | [ ] |
| 5.5 | Criar dois pedidos (Cliente B) com webcam × 3 cada | Ambos 201, porque cada um isoladamente cabe no estoque de 5. **Guardar como Webcam 1 e Webcam 2** | [ ] |
| 5.6 | Confirmar Webcam 1 | 200; webcam passa para 2 | [ ] |
| 5.7 | Confirmar Webcam 2 | 409, `code: stock.insufficient`; webcam continua 2 | [ ] |
| 5.8 | Confirmar um id inexistente (`12345678-1234-1234-1234-123456789012`) | 404 | [ ] |

## 6. Cancelar pedido — `POST /orders/{id}/cancel`

| # | Ação | Resultado esperado | OK |
| --- | --- | --- | --- |
| 6.1 | Cancelar o Pedido 2 (`Placed`) | 200, `status: Canceled`; teclado continua 99 (nada a devolver) | [ ] |
| 6.2 | Cancelar o Pedido 1 (`Confirmed`) | 200; teclado volta a 100 e mouse a 200 | [ ] |
| 6.3 | Cancelar o Pedido 1 novamente | 200; teclado continua 100 (sem devolução duplicada) | [ ] |
| 6.4 | Confirmar o Pedido 1 (já cancelado) | 409, `code: order.invalid_status_transition` | [ ] |
| 6.5 | Cancelar Webcam 1 (`Confirmed`) | 200; webcam volta a 5 | [ ] |

## 7. Consultar pedido — `GET /orders/{id}`

| # | Ação | Resultado esperado | OK |
| --- | --- | --- | --- |
| 7.1 | Consultar o Pedido 1 | 200, com os 2 itens, `unitPrice`, `subtotal`, `confirmedAt` e `canceledAt` | [ ] |
| 7.2 | Consultar um id inexistente | 404 | [ ] |
| 7.3 | Consultar `/orders/abc` (id inválido) | 404 | [ ] |

## 8. Listar pedidos — `GET /orders`

| # | Ação | Resultado esperado | OK |
| --- | --- | --- | --- |
| 8.1 | Sem filtros | 200, mais recentes primeiro, com `page`, `pageSize`, `totalCount` e `totalPages` | [ ] |
| 8.2 | `customerId` = Cliente A | Apenas os Pedidos 1 e 2 | [ ] |
| 8.3 | `customerId` = Cliente B e `status=Canceled` | Apenas o Webcam 1 | [ ] |
| 8.4 | `status=confirmed` (minúsculo) | 200 (o filtro não diferencia maiúsculas) | [ ] |
| 8.5 | `status=Xpto` | 400, com os valores válidos na mensagem | [ ] |
| 8.6 | `from=2030-01-01T00:00:00Z` | 200, lista vazia | [ ] |
| 8.7 | `from` posterior a `to` | 400 | [ ] |
| 8.8 | `pageSize=101` | 400 | [ ] |
| 8.9 | Cliente A com `page=2&pageSize=1` | 1 item, `totalCount: 2`, `totalPages: 2` | [ ] |

## 9. Concorrência (opcional)

Confirmações simultâneas do mesmo pedido não devem baixar o estoque duas vezes. Esse cenário é coberto pelos testes de integração (`Concurrent_confirmations_*`), mas pode ser reproduzido manualmente com o bash:

```bash
TOKEN=<token>
ID=<id de um pedido Placed>
for i in 1 2 3 4 5; do
  curl -s -o /dev/null -w "%{http_code}\n" -X POST http://localhost:8080/orders/$ID/confirm \
    -H "Authorization: Bearer $TOKEN" &
done; wait
```

Resultado esperado: todas as chamadas retornam 200, e `GET /products` mostra o estoque baixado **uma única vez**.

## 10. Testes automatizados

| # | Ação | Resultado esperado | OK |
| --- | --- | --- | --- |
| 10.1 | `dotnet test` (com o Docker em execução) | 59 testes unitários e 24 de integração passando | [ ] |
