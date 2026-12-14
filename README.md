# Agente de Suporte com IA: versão em Microserviços + RabbitMQ (.NET 10)

Mesmos requisitos do [AgenteSuporteIA](https://github.com/felipessferreira/AgenteSuporteIA) (o monólito):
um **agente de IA** que responde dúvidas com base na documentação interna (**RAG**) e **consulta ou abre tickets**
via **tool calling**. A diferença é a arquitetura: o sistema foi dividido em **microserviços independentes**
que conversam por **mensageria (RabbitMQ)**.

Stack: C# · .NET 10 (LTS) · ASP.NET Core Minimal APIs · Semantic Kernel · RabbitMQ (RabbitMQ.Client 7) ·
YARP (API Gateway) · EF Core · SQL Server · xUnit · React (Vite)

---

## 1. Visão geral

```
                         ┌──────────────────────┐
 Front-end React ──HTTP──►  API Gateway (YARP)  │ :5000   ponto de entrada único
   (:5173)               └───┬──────────────┬───┘
                /api/agente/**│              │/api/tickets/**
                             ▼              ▼
              ┌──────────────────┐   ┌──────────────────┐
              │   Agente.Api     │   │   Tickets.Api    │──► SQL Server
              │ :5101            │   │ :5102            │    (banco só dele)
              │ Semantic Kernel  │   │ Domínio Ticket   │
              │ RAG (docs .md)   │   │ (DDD)            │
              └──┬───────────┬───┘   └──▲───────────┬───┘
                 │ RPC       │ evento   │ RPC       │ evento
                 │ (pedido)  │          │ (resposta)│ ticket.aberto
                 ▼           ▼          │           ▼
   ┌──────────────────────────────────────────────────────────────┐
   │                          RabbitMQ                            │
   │  exchange agente-suporte.rpc     (direct) → filas tickets.rpc.*│
   │  exchange agente-suporte.eventos (topic)  → filas de cada worker│
   │  exchange agente-suporte.dlx     (direct) → filas *.dlq        │
   └───────────────┬──────────────────────────────┬───────────────┘
                   │ ticket.aberto                │ # (todos os eventos)
                   ▼                              ▼
        ┌─────────────────────┐        ┌─────────────────────┐
        │ Notificacoes.Worker │        │  Auditoria.Worker   │
        │ avisa a equipe      │        │ grava tudo (.jsonl) │
        └─────────────────────┘        └─────────────────────┘
```

| Serviço | Tipo | Porta | Responsabilidade |
|---|---|---|---|
| `AgenteSuporte.Gateway` | Web (YARP) | 5000 | Roteia `/api/agente` e `/api/tickets` para o serviço certo |
| `AgenteSuporte.Agente.Api` | Web | 5101 | Conversa com o LLM, RAG, histórico; pede coisas ao Tickets via RPC |
| `AgenteSuporte.Tickets.Api` | Web | 5102 | Dono dos tickets e do banco; atende RPC e REST; publica `ticket.aberto` |
| `AgenteSuporte.Notificacoes.Worker` | Worker | – | Consome `ticket.aberto` e notifica a equipe |
| `AgenteSuporte.Auditoria.Worker` | Worker | – | Consome **todos** os eventos (`#`) e grava em arquivo |
| `AgenteSuporte.Contratos` | Biblioteca | – | Formato das mensagens e nomes de exchanges/filas |
| `AgenteSuporte.Mensageria` | Biblioteca | – | Todo o código do RabbitMQ (conexão, publicar, consumir, RPC, retry, DLQ) |

---

## 2. Como rodar no Visual Studio 2026

### Pré-requisitos
- Visual Studio 2026 com a carga de trabalho **ASP.NET e desenvolvimento Web** (traz o .NET 10 e o SQL Server LocalDB)
- **Docker Desktop** (para o RabbitMQ)
- Node.js (só para o front-end)

### Passo a passo
1. **Suba o RabbitMQ**: no terminal, na pasta da solução:
   ```powershell
   docker compose up -d
   ```
   Abra o painel em http://localhost:15672 (usuário `agente`, senha `agente123`).

2. **Abra a solução** `AgenteSuporteMicroservicos.slnx` no Visual Studio.

3. **Configure a chave da IA** (nunca no appsettings): botão direito em `AgenteSuporte.Agente.Api` →
   **Manage User Secrets** e cole:
   ```json
   {
     "IA": {
       "Provedor": "AzureOpenAI",
       "Endpoint": "https://<seu-recurso>.openai.azure.com/",
       "Modelo": "<nome-do-deployment>",
       "ApiKey": "<sua-chave>"
     }
   }
   ```
   Usando OpenAI direto: `"Provedor": "OpenAI"` e `"Modelo": "gpt-4o-mini"` (sem Endpoint).

4. **Escolha o perfil de inicialização** na barra de ferramentas (ao lado do botão ▶):
   **"Todos os microserviços"** (definido em `AgenteSuporteMicroservicos.slnLaunch`) e aperte **F5**.
   Abrem 5 consoles, um por serviço. Se o perfil não aparecer: botão direito na solução →
   **Configure Startup Projects** → **Multiple startup projects** → marque *Start* nos 5 projetos.

5. **Teste** pelo arquivo `src/Gateway/AgenteSuporte.Gateway/AgenteSuporte.http` (botão *Send request*),
   ou pelo front-end:
   ```powershell
   cd frontend; npm install; npm run dev
   ```
   e abra http://localhost:5173.

6. **Testes de unidade**: menu **Test → Run All Tests** (ou `dotnet test`).

> Sem chave de IA? Use o perfil **"Somente Tickets + Workers (sem IA)"** e o arquivo
> `AgenteSuporte.Tickets.Api.http`: o `POST /api/tickets` já dispara o evento e você vê
> Notificações e Auditoria reagindo.

---

## 3. Os dois padrões de mensageria usados (e por quê)

### 3.1 Request/Reply (RPC): Agente → Tickets
O agente **precisa da resposta** para continuar a conversa ("Ticket #42 aberto"). Então:

1. O Agente publica `AbrirTicketRequisicao` na exchange `agente-suporte.rpc` com routing key `tickets.rpc.abrir`.
   Nas propriedades vão **`ReplyTo`** (a fila de respostas exclusiva desta instância do Agente) e
   **`CorrelationId`** (um GUID para identificar o pedido).
2. O Tickets consome a fila, executa o caso de uso e publica a resposta **na fila `ReplyTo`**, com o **mesmo `CorrelationId`**.
3. O Agente recebe a resposta, encontra o pedido pendente pelo `CorrelationId` e completa a `Task` que estava aguardando.
4. Se não chegar resposta em 15 s, o pedido é dado como falho (e a mensagem **expira** na fila, via `Expiration`).

Arquivos: `Mensageria/Rpc/ClienteRpcRabbitMq.cs` (lado de quem pede) e `Mensageria/Rpc/ServidorRpcBase.cs` (lado de quem responde).

**Por que RPC pelo RabbitMQ e não HTTP?** O Agente não precisa saber o endereço do Tickets; várias instâncias
do Tickets podem consumir a mesma fila (**balanceamento de carga de graça**, padrão *competing consumers*);
e se o Tickets reiniciar, os pedidos ficam na fila por alguns segundos em vez de falhar na hora.
**Ponto de atenção para discutir:** RPC continua sendo acoplamento temporal (o Agente espera). Para
consultas simples, HTTP/gRPC também seria uma escolha válida.

### 3.2 Publish/Subscribe (eventos): Tickets → Notificações + Auditoria
Abrir um ticket é um **fato** que outros podem querer saber. O Tickets publica `TicketAbertoEvento`
na exchange **topic** `agente-suporte.eventos` com routing key `ticket.aberto` e **não sabe quem consome**.

- `Notificacoes.Worker` tem a fila `notificacoes.ticket-aberto`, ligada (binding) a `ticket.aberto`.
- `Auditoria.Worker` tem a fila `auditoria.todos-eventos`, ligada a `#` (curinga = **todos** os eventos).

Cada fila recebe **sua própria cópia**. Adicionar um novo interessado (ex.: um serviço de métricas) é criar
uma fila nova com o binding certo, **sem alterar o Tickets**. Isso é o desacoplamento do pub/sub.

O Agente também publica `FerramentaExecutadaEvento` (`agente.ferramenta.executada`) a cada tool call.
A Auditoria recebe automaticamente por causa do `#`.

---

## 4. Confiabilidade: o que garante que nada se perde

| Mecanismo | Onde | O que resolve |
|---|---|---|
| **Exchanges/filas `durable`** + mensagens **`Persistent`** | `Topologia.cs`, `PublicadorEventosRabbitMq.cs` | Sobrevivem a um restart do RabbitMQ |
| **Publisher Confirms** | `PublicadorEventosRabbitMq.cs` | O publicador só considera publicado quando o broker confirma |
| **ACK manual** (`autoAck: false`) | `ConsumidorEventosBase.cs` | Mensagem só sai da fila depois de processada; se o worker cair no meio, é reentregue |
| **Retry** com cabeçalho `x-tentativa` | `ConsumidorEventosBase.cs` | Falhas passageiras são tentadas de novo (3x por padrão) |
| **Dead Letter Queue** (`*.dlq`) | `Topologia.cs` | Mensagens que falham sempre vão para uma fila de análise, sem travar a fila principal |
| **Prefetch (QoS)** | consumidores | Limita quantas mensagens cada instância pega sem ACK, para distribuir melhor a carga |
| **Reconexão automática** | `ConexaoRabbitMq.cs` | Se a rede ou o broker cair, o cliente reconecta e recria a topologia |
| **Timeouts** | publicador e cliente RPC | Com o RabbitMQ fora do ar, a requisição falha rápido em vez de travar |
| **Health checks** `/health` | Agente e Tickets | Mostram se o serviço está conectado ao RabbitMQ |

**Entrega "pelo menos uma vez" (at-least-once):** como o ACK vem depois do processamento, uma mensagem
pode chegar **duas vezes** (ex.: o worker processou, mas caiu antes do ACK). Por isso consumidores devem ser
**idempotentes**; o `MessageId` de cada mensagem existe para isso.

---

## 5. Princípios de arquitetura (o que explicar)

### Microserviços
- **Um serviço, uma responsabilidade de negócio** (bounded context): Agente = conversa e IA; Tickets = chamados.
- **Banco por serviço (Database per Service):** só o Tickets acessa o banco de tickets. O Agente,
  que antes usava o `DbContext` direto, agora **pede** ao Tickets. Isso permite mudar o banco do Tickets
  sem quebrar ninguém.
- **Contratos, não código de domínio:** os serviços compartilham apenas `AgenteSuporte.Contratos`
  (records simples). A entidade `Ticket` nunca sai do serviço de Tickets. A prioridade viaja como texto,
  e cada serviço tem o próprio enum.
- **API Gateway:** o front-end conhece um endereço só. Autenticação, CORS e rate limiting poderiam ficar ali.
- **Deploy e escala independentes:** dá para subir 3 instâncias do Tickets sem mexer no Agente.

### Mantidos do monólito (Clean Architecture, SOLID, DDD)
- Agregado `Ticket` com construtor privado e fábrica `Ticket.Abrir(...)`: **não existe ticket inválido**,
  nem quando quem cria é o LLM.
- **Inversão de dependência:** o `TicketsPlugin` depende de `IClienteTickets`, não do RabbitMQ.
  Se a comunicação mudar para HTTP ou gRPC, só a implementação muda.
- **Erros legíveis pelo LLM:** falhas do outro serviço (regra de negócio, timeout) viram `ResultadoFerramenta.Falha`
  e o modelo explica ou corrige os dados sozinho.
- **Human-in-the-loop**, **defesa contra prompt injection**, **segredos via User Secrets**: iguais ao original.

### O que mudou do monólito para cá

| Monólito | Microserviços |
|---|---|
| `TicketsPlugin` → `ITicketAppService` → `DbContext` (mesmo processo) | `TicketsPlugin` → `IClienteTickets` → **RPC RabbitMQ** → Tickets.Api → banco |
| `FiltroAuditoriaFuncoes` só escrevia log | Também **publica evento**; a Auditoria guarda |
| Ninguém sabia quando um ticket era aberto | Evento `ticket.aberto` dispara notificação |
| 1 processo, 1 banco | 5 processos, cada um com sua responsabilidade; banco só no Tickets |
| Falha = exceção no mesmo processo | Falha parcial: serviço fora → timeout tratado, resto continua funcionando |

---

## 6. Estrutura da solução

```
AgenteSuporteMicroservicos.slnx
├─ src/
│  ├─ BuildingBlocks/
│  │  ├─ AgenteSuporte.Contratos/      eventos, requisições RPC, nomes de filas/exchanges
│  │  └─ AgenteSuporte.Mensageria/     RabbitMQ: conexão, publicador, consumidor base, RPC, DLQ
│  ├─ Gateway/AgenteSuporte.Gateway/   YARP: rotas no appsettings.json
│  └─ Servicos/
│     ├─ Agente/AgenteSuporte.Agente.Api/        Semantic Kernel, plugins, RAG, histórico
│     ├─ Tickets/AgenteSuporte.Tickets.Domain/   agregado Ticket (regras puras)
│     ├─ Tickets/AgenteSuporte.Tickets.Api/      casos de uso, EF Core, REST, servidores RPC
│     ├─ Notificacoes/AgenteSuporte.Notificacoes.Worker/
│     └─ Auditoria/AgenteSuporte.Auditoria.Worker/
├─ tests/
│  ├─ AgenteSuporte.Tickets.Domain.Tests/   regras do Ticket
│  └─ AgenteSuporte.Mensageria.Tests/       formato das mensagens no "fio"
├─ frontend/                  React (igual ao original; fala só com o Gateway)
├─ docker-compose.yml         RabbitMQ (+ SQL Server opcional)
├─ Directory.Build.props      configurações comuns a todos os projetos (.NET 10, nullable...)
└─ Directory.Packages.props   versões de TODOS os pacotes NuGet em um lugar só
```

---

## 7. Roteiro para demonstrar (5 minutos)

1. Mostre o painel do RabbitMQ (**Exchanges** e **Queues**): as filas `tickets.rpc.*`,
   `notificacoes.ticket-aberto`, `auditoria.todos-eventos` e as `*.dlq` foram criadas pelos próprios serviços ao iniciar.
2. Pergunte ao agente sobre padrão de branch: só RAG, nenhuma mensagem de ticket.
3. Peça para abrir um ticket e confirme. Nos consoles, acompanhe:
   **Agente** (`RPC enviado`) → **Tickets** (salva e publica `ticket.aberto`) →
   **Notificações** (`[NOTIFICAÇÃO → plantao-suporte...]`) e **Auditoria** (`[AUDITORIA] ticket.aberto`).
4. **Pare o Notificacoes.Worker**, abra outro ticket e veja a mensagem **esperando** na fila
   `notificacoes.ticket-aberto` no painel. Suba o worker de novo: ela é processada. *Nada se perdeu.*
5. **Pare o Tickets.Api** e peça para listar tickets: depois de 15 s o agente responde que o serviço está
   indisponível, e o resto do sistema continua de pé (**isolamento de falhas**).

---

## 8. Próximos passos (bons para discutir em entrevista)

1. **Transactional Outbox** no Tickets: hoje o evento é publicado *depois* do `SaveChanges` (*dual write*).
   Se o RabbitMQ cair nesse intervalo, o evento se perde. O Outbox grava o evento numa tabela na mesma
   transação, e um worker publica depois (veja o comentário em `TicketAppService.cs`).
2. **Inbox / idempotência** nos consumidores usando o `MessageId`.
3. **Retry com atraso real** (fila de espera com TTL ou o plugin *delayed message exchange*), sem ocupar o consumidor.
4. **OpenTelemetry** com *trace* distribuído: propagar o `traceparent` nos cabeçalhos AMQP para ver
   Gateway → Agente → RabbitMQ → Tickets num único rastro.
5. **.NET Aspire** para orquestrar tudo (RabbitMQ, SQL, serviços) com um painel de observabilidade.
6. **Dockerfile por serviço** e deploy em Kubernetes, usando o `/health` como *liveness/readiness probe*.
7. **Histórico de conversas no Redis**, para o Agente poder ter várias instâncias (hoje o histórico fica em memória).
8. **Base de conhecimento como microserviço próprio**, com embeddings e banco vetorial.
