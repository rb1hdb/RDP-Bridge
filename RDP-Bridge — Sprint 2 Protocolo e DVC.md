# RDP-Bridge — Sprint 2: Protocolo e DVC

**Versão:** 1.0  
**Status:** Planejamento  
**Data:** 15/12/2026

---

## 1. Objetivo

Definir e implementar o protocolo de comunicação do RDP-Bridge sobre o transporte DVC validado na Sprint 1: envelope JSON com framing, fragmentação, IDs de requisição, tratamento de erros e validação de desconexão e reconexão.

Ao final desta sprint, mensagens estruturadas com envelope versionado devem trafegar de forma confiável pelo DVC, independentemente do tamanho e da sequência.

## 2. Critério de entrada

Sprint 1 aceita: comunicação bidirecional DVC demonstrada pelo exemplo Microsoft original.

## 3. Escopo

### 3.1 Incluído

- Projeto `rdp-bridge-protocol` com tipos compartilhados.
- Envelope JSON versionado (`protocol_version`, `message_type`, `request_id`, `operation`, `created_at`, `payload`).
- Framing de mensagens com delimitador inequívoco.
- Fragmentação e remontagem de mensagens maiores que o limite do canal.
- Validação de UTF-8 e JSON.
- Correlação de resposta por `request_id`.
- Tratamento de mensagens malformadas (descarte com log).
- Detecção de desconexão no host e na VM.
- Reconexão: renegociação de versão e reconciliação de estado.

### 3.2 Não incluído

- Execução de processos na VM (Sprint 3).
- Named Pipe e MCP Server (Sprint 4).
- Upload e download de arquivos (Sprint 5).

## 4. Componentes a implementar

| Componente | Localização | Responsabilidade |
|---|---|---|
| `rdp-bridge-protocol` | host + VM | Tipos, envelope, framing, fragmentação |
| Adaptação `rdp-simple-plugin-client` | host | Integrar o protocolo ao plugin DVC cliente |
| Adaptação `rdp-simple-plugin-server` | VM | Integrar o protocolo ao servidor DVC |

## 5. Tarefas

### 5.1 Definição do protocolo

- [ ] Definir tipos de envelope: `request`, `response`, `event`.
- [ ] Definir campos obrigatórios: `protocol_version`, `message_type`, `request_id`, `operation`, `created_at`.
- [ ] Definir campos de resposta: `status`, `error_code`, `error_message`.
- [ ] Definir eventos iniciais: `task_started`, `task_completed`, `task_failed`.
- [ ] Documentar limites: tamanho máximo de mensagem, tamanho máximo de fragmento.

### 5.2 Implementação do framing

- [ ] Escolher e implementar delimitador (comprimento prefixado ou delimitador de bytes).
- [ ] Implementar serialização e desserialização de frames.
- [ ] Cobrir casos: frame vazio, frame truncado, frame maior que o buffer.

### 5.3 Implementação da fragmentação

- [ ] Implementar fragmentação de mensagens no lado emissor.
- [ ] Implementar remontagem de mensagens no lado receptor.
- [ ] Definir limite máximo configurável por mensagem.
- [ ] Tratar timeout de remontagem (fragmentos parciais sem conclusão).

### 5.4 Correlação de requisições

- [ ] Garantir unicidade de `request_id` (UUID v4).
- [ ] Implementar mapa de requisições pendentes.
- [ ] Implementar timeout por requisição.
- [ ] Descartar respostas sem requisição correspondente (com log).

### 5.5 Tratamento de desconexão e reconexão

- [ ] Detectar desconexão no lado cliente (host).
- [ ] Detectar desconexão no lado servidor (VM).
- [ ] Rejeitar novas requisições quando o canal estiver indisponível.
- [ ] Ao reconectar, renegociar versão do protocolo.
- [ ] Não executar automaticamente requisições antigas após reconexão.
- [ ] Documentar o estado das tarefas pendentes após reconexão.

### 5.6 Testes do protocolo

- [ ] Teste: mensagem pequena (cabe em um frame).
- [ ] Teste: mensagem grande (exige fragmentação e remontagem).
- [ ] Teste: mensagem malformada (deve ser descartada com log, sem crash).
- [ ] Teste: requisição sem resposta (timeout deve ocorrer no prazo configurado).
- [ ] Teste: desconexão durante transmissão.
- [ ] Teste: reconexão e renegociação de versão.

## 6. Critério de aceite

- Mensagens com envelope JSON versionado trafegam pelo DVC.
- Mensagens maiores que o limite do frame são fragmentadas e remontadas sem perda.
- Mensagens malformadas são descartadas sem travar o canal.
- Desconexão é detectada em ambos os lados.
- Reconexão renegocia versão sem repetir operações antigas.
- Nenhuma execução de processos nesta sprint (escopo isolado).

## 7. Riscos

| Risco / incerteza | Tratamento |
|---|---|
| Limite real do frame DVC não documentado | Medir experimentalmente com o exemplo da Sprint 1 |
| Backpressure não suportado pelo DVC | Implementar controle de fluxo na camada de aplicação |
| Latência de reconexão alta | Documentar e ajustar política de timeout |
| Fragmentação simultânea de múltiplas mensagens | Usar `request_id` para separar streams de fragmentos |

## 8. Saídas desta sprint

- Projeto `rdp-bridge-protocol` com tipos e lógica de framing/fragmentação.
- Versão adaptada dos componentes Microsoft integrando o protocolo.
- Resultados de todos os testes do protocolo.
- Decisão explícita: avançar para Sprint 3 ou endereçar problemas identificados.
