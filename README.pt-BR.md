[English](README.en-US.md) · **Português**

# FIAP Games — Users API

Cadastro, login, login com Google, emissão de JWT e gerenciamento de papéis (`Player`/`Admin`) — o único serviço em que qualquer outro confia para emitir tokens. Dono do schema `users` no Postgres.

## Rodar de forma independente

```bash
cp .env.example .env
docker compose up --build
```

Sobe este serviço mais seu próprio Postgres (e RabbitMQ, já que ele publica `UserCreatedEvent`). API em `localhost:8081`, Swagger em `/swagger`.

## Rodar como parte do sistema

Implantado pelo chart Helm [`orchestration`](https://github.com/tc2-fiap/orchestration) junto com os outros serviços e o frontend — ver [`../orchestration/README.pt-BR.md`](../orchestration/README.pt-BR.md). Acessado pelo API Gateway Kong (a entrada única) em `/api/users/*`. Expõe métricas de requisições para o Prometheus em `/metrics` (interno ao cluster: o Kong não tem rota para ele, e uma NetworkPolicy só deixa o Prometheus alcançá-lo — `notes.md` 101).

## O que tem aqui

- `Domain/User.cs` — `PasswordHash` é anulável (nulo para contas somente-Google); `GoogleSubjectId`; `Role`.
- `Domain/UserEvent.cs` — um log de auditoria de todo o sistema com cada `UserCreatedEvent` publicado (payload bruto, não um resumo), espelhando o `OrderEvent` do [orders-api](https://github.com/tc2-fiap/orders-api) (`../documentation/spec/notes.md` 43).
- Publica `UserCreatedEvent` no cadastro (e uma vez, de forma idempotente, para o admin semeado — ver `../documentation/spec/notes.md` 32).
- `GET /api/users/config` — anônimo; informa ao frontend se o login com Google está configurado, para que ele nunca renderize um botão fadado a falhar.
- `GET /api/users/admin/events` — somente admin, paginado, filtrável por `eventType`/`from`/`to`; a listagem de eventos de todo o sistema (não por pedido) por trás da página `/admin/events` do frontend (`../documentation/spec/notes.md` 43).
- `PUT /api/users/{id}/role` — somente admin; promove outro usuário (o primeiro admin é semeado a partir de configuração na inicialização, já que a promoção exige um admin existente). Recusa `id == callerId` — um admin não pode mudar a própria role — e publica `RoleChangedEvent`, persistido no mesmo log de auditoria `UserEvent`.
- `DELETE /api/users/{id}` — somente admin; também recusa `id == callerId`, então um admin não pode excluir a própria conta.
- `POST /api/users/login` bloqueia uma conta por 15 minutos depois de 5 tentativas seguidas com falha (`User.FailedLoginAttempts`/`LockedUntilUtc`), zerado num login bem-sucedido.
- `POST /api/users/logout` — publica `TokenRevokedEvent`, consumido pelos seis serviços para rejeitar aquele token imediatamente em vez de esperar sua expiração natural.
- Regra de `Password` do cadastro: 12+ caracteres, as quatro classes de caractere (maiúscula/minúscula/dígito/especial), e uma pequena lista de senhas fracas comuns recusadas.
- Uma conta `Admin` é semeada na inicialização a partir das configurações `Admin:Email`/`Admin:Password`, de forma idempotente.

## Testar

```bash
cd tests/FiapGames.Users.Tests && dotnet test
```

Os testes de integração sobem Postgres (e, no catálogo, MongoDB; nas notificações, DynamoDB Local) de verdade por Testcontainers, então precisam de **Docker** com acesso ao socket; sem ele são pulados com uma mensagem. A forma que roda em qualquer máquina, e mede a cobertura, é `scripts/test-all.sh` no repositório `orchestration` (ver [`TEST_COVERAGE.md`](https://github.com/tc2-fiap/documentation/blob/main/test-coverage/TEST_COVERAGE.md)).

## Documentação

A arquitetura completa, os contratos de eventos e o registro de decisões do projeto vivem no repositório `documentation` — [`github.com/tc2-fiap/documentation`](https://github.com/tc2-fiap/documentation) (ou `../documentation/` se você o tiver clonado como irmão) — ver [`ARCHITECTURE.pt-BR.md`](https://github.com/tc2-fiap/documentation/blob/main/architecture/ARCHITECTURE.pt-BR.md) e [`instructions.md`](https://github.com/tc2-fiap/documentation/blob/main/spec/instructions.md) §4.1 (em inglês).
