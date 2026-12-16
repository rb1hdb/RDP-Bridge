# RDP-Bridge — Sprint 4: MCP e IPC

**Versão:** 1.0  
**Status:** Planejamento  
**Data:** 15/12/2026

---

## 1. Objetivo

Implementar o RDP-Bridge MCP Server no host e a camada IPC (Named Pipe) que o conecta ao cliente DVC, expondo todas as ferramentas MCP definidas na especificação e permitindo que o Claude Code execute operações na VM sem conhecer DVC, Named Pipes ou o protocolo interno.

Ao final desta sprint, o Claude Code deve conseguir chamar `rdp_execute` e receber o resultado produzido pelo Worker na VM.

## 2. Critério de entrada

Sprint 3 aceita: Worker executa ferramentas em `C:\tools` e retorna resultados via DVC.

## 3. Escopo

### 3.1 Incluído

- Named Pipe protegido com ACL explícita (`\\.\pipe\RDPBridge`).
- Projeto `rdp-bridge-mcp` no host.
- Ferramentas MCP: `rdp_execute`, `rdp_inventory`, `rdp_task_status`, `rdp_cancel`, `rdp_status`.
- Concorrência controlada (múltiplas requisições simultâneas).
- Correlação de requisições e respostas.
- Timeouts locais no MCP Server.
- Registro do MCP Server no Claude Code.

### 3.2 Não incluído

- `rdp_upload` e `rdp_download` (Sprint 5).
- Benchmark completo (Sprint 5).

## 4. Arquitetura local (host)

```text
Claude Code
    │  (MCP protocol)
    ▼
RDP-Bridge MCP Server
    │  (Named Pipe: \\.\pipe\RDPBridge)
    ▼
DVC Client Plugin (carregado pelo mstsc.exe)
    │  (DVC channel)
    ▼
VM → Worker → C:\tools
```

## 5. Tarefas

### 5.1 IPC local — Named Pipe

- [ ] Implementar servidor Named Pipe `\\.\pipe\RDPBridge`.
- [ ] Configurar ACL restrita ao usuário autorizado (sem acesso anônimo).
- [ ] Implementar validação de tamanho máximo de mensagem.
- [ ] Implementar timeout de leitura e escrita.
- [ ] Implementar tratamento de desconexão do cliente IPC.
- [ ] Garantir que nenhuma porta TCP seja aberta.

### 5.2 MCP Server — estrutura

- [ ] Escolher implementação MCP para .NET 8 (ou Python, se preferível).
- [ ] Registrar o servidor no Claude Code.
- [ ] Implementar roteamento de ferramentas para o IPC.
- [ ] Implementar correlação de `request_id` entre MCP e DVC.
- [ ] Implementar tratamento de erros: canal indisponível, timeout, Worker unreachable.

### 5.3 Ferramenta `rdp_execute`

- [ ] Receber: `executable`, `arguments`, `working_directory`, `timeout_seconds`.
- [ ] Validar parâmetros antes de encaminhar.
- [ ] Encaminhar ao Worker via IPC → DVC.
- [ ] Retornar: `task_id`, `status`, `exit_code`, `stdout`, `stderr`, `duration_ms`, `truncated`.
- [ ] Preferir `ProcessStartInfo.ArgumentList` nos argumentos repassados ao Worker (sem concatenação de shell).

### 5.4 Ferramenta `rdp_inventory`

- [ ] Encaminhar requisição de inventário ao Worker.
- [ ] Retornar lista de ferramentas com metadados disponíveis.

### 5.5 Ferramenta `rdp_task_status`

- [ ] Receber: `task_id`.
- [ ] Consultar Worker via DVC.
- [ ] Retornar: `status` (`queued`, `running`, `completed`, `failed`, `timed_out`, `cancelled`, `unknown`).

### 5.6 Ferramenta `rdp_cancel`

- [ ] Receber: `task_id`.
- [ ] Encaminhar cancelamento ao Worker.
- [ ] Retornar confirmação ou erro.

### 5.7 Ferramenta `rdp_status`

- [ ] Retornar: estado do canal DVC, estado do Worker, versões, última comunicação, tamanho máximo de mensagem negociado.

### 5.8 Concorrência

- [ ] Suportar múltiplas requisições MCP simultâneas.
- [ ] Garantir isolamento por `request_id`.
- [ ] Definir limite máximo de requisições concorrentes (configurável).
- [ ] Enfileirar requisições que excedam o limite.

### 5.9 Registro no Claude Code

- [ ] Configurar entrada MCP no Claude Code apontando para o servidor local.
- [ ] Verificar que as ferramentas aparecem disponíveis no Claude Code.
- [ ] Registrar configuração necessária no CLAUDE.md do projeto.

### 5.10 Testes de integração MCP

- [ ] Teste: Claude Code chama `rdp_execute hostname` e recebe o resultado.
- [ ] Teste: Claude Code chama `rdp_inventory` e recebe a lista de ferramentas.
- [ ] Teste: Claude Code chama `rdp_status` e recebe estado do canal.
- [ ] Teste: Claude Code chama `rdp_task_status` para tarefa concluída.
- [ ] Teste: canal DVC indisponível — `rdp_execute` deve retornar erro explícito (sem false success).
- [ ] Teste: duas requisições MCP simultâneas — ambas devem concluir corretamente.

## 6. Critério de aceite

- Claude Code chama `rdp_execute` e recebe resultado produzido pelo Worker na VM via DVC.
- Ferramentas `rdp_inventory`, `rdp_task_status`, `rdp_cancel` e `rdp_status` funcionam.
- Named Pipe tem ACL explícita — cliente não autorizado é rejeitado.
- Múltiplas requisições simultâneas são correlacionadas corretamente.
- Canal DVC indisponível resulta em erro explícito, sem false success.
- Skills existentes do Claude Code não precisam ser alteradas.

## 7. Riscos

| Risco / incerteza | Tratamento |
|---|---|
| SDK MCP para .NET pode ter limitações | Avaliar alternativa Python antes de codificar |
| Claude Code não carregar o MCP Server automaticamente | Documentar procedimento de inicialização manual |
| Deadlock entre Named Pipe e canal DVC | Usar operações assíncronas em toda a cadeia |
| Resposta correlacionada à requisição errada | Cobrir com testes de requisições concorrentes |

## 8. Saídas desta sprint

- Projeto `rdp-bridge-mcp` com todas as ferramentas definidas na especificação (exceto upload/download).
- Named Pipe funcionando com ACL.
- Claude Code com MCP Server configurado e ferramentas disponíveis.
- Resultados documentados de todos os testes de integração.
- Decisão explícita: avançar para Sprint 5 ou endereçar problemas identificados.
