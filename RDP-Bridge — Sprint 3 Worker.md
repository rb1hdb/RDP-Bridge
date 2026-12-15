# RDP-Bridge — Sprint 3: Worker

**Versão:** 1.0  
**Status:** Planejamento  
**Data:** 15/12/2026

---

## 1. Objetivo

Implementar o RDP-Bridge Worker na VM: o componente responsável por receber operações do canal DVC e executá-las de forma controlada, capturando resultados e registrando operações.

Ao final desta sprint, uma ferramenta de teste em `C:\tools` deve ser executada pelo Worker com identidade dedicada, resultado capturado e retornado pelo canal DVC para o host.

## 2. Critério de entrada

Sprint 2 aceita: mensagens com envelope JSON trafegam de forma confiável pelo DVC.

## 3. Escopo

### 3.1 Incluído

- Projeto `rdp-bridge-worker` na VM.
- Integração com o servidor DVC (Sprint 2).
- Validação e resolução segura de caminhos.
- Execução controlada de processos com `ProcessStartInfo.ArgumentList`.
- Captura de `stdout`, `stderr` e exit code.
- Timeout e cancelamento.
- Inventário de ferramentas em `C:\tools`.
- Logging de operações.
- Identidade dedicada e menor privilégio.

### 3.2 Não incluído

- Named Pipe e MCP Server (Sprint 4).
- Upload e download de arquivos (Sprint 5).
- Scripts `.ps1`, `.bat`, `.py` (escopo da Sprint 5; esta sprint cobre `.exe` e `.com`).

## 4. Configuração inicial

```json
{
  "remote": {
    "working_directory": "C:\\tools",
    "allowed_directories": [
      "C:\\tools",
      "C:\\CTF\\workspace"
    ]
  },
  "execution": {
    "default_timeout_seconds": 300,
    "max_timeout_seconds": 1800,
    "max_output_bytes": 10485760,
    "capture_stdout": true,
    "capture_stderr": true
  }
}
```

Os diretórios são ilustrativos e devem ser ajustados ao ambiente real.

## 5. Tarefas

### 5.1 Identidade e privilégio

- [ ] Criar conta de serviço dedicada para o Worker na VM.
- [ ] Conceder acesso explícito a `C:\tools` e diretórios de trabalho.
- [ ] Confirmar que a conta não tem privilégio de SYSTEM.
- [ ] Documentar privilégios mínimos necessários.

### 5.2 Validação e resolução de caminhos

- [ ] Implementar resolução com `Path.GetFullPath`.
- [ ] Verificar que o caminho resolvido permanece dentro do diretório autorizado.
- [ ] Rejeitar traversal (`..`) e caminhos com componentes ambíguos.
- [ ] Tratar junctions e symbolic links (canonicalizar com `GetFinalPathNameByHandle` antes de comparar).
- [ ] Rejeitar caminhos fora dos diretórios autorizados.
- [ ] Registrar o caminho efetivamente executado.

### 5.3 Execução de processos

- [ ] Implementar execução com `ProcessStartInfo.ArgumentList` (sem concatenação de linha de comando).
- [ ] Configurar diretório de trabalho por requisição.
- [ ] Capturar `stdout` e `stderr` assincronamente.
- [ ] Capturar exit code.
- [ ] Aplicar timeout configurável.
- [ ] Implementar cancelamento por `request_id`.
- [ ] Encerrar árvore de processos no cancelamento (usar Job Objects para incluir processos filhos).

### 5.4 Inventário de ferramentas

- [ ] Implementar scan de diretórios configurados.
- [ ] Retornar: nome, caminho, extensão, tamanho, data de modificação.
- [ ] Retornar versão quando disponível.
- [ ] Respeitar `scan_depth` configurado.
- [ ] Documentar que presença no inventário não garante funcionalidade.

### 5.5 Logging

- [ ] Registrar: data/hora, identidade efetiva, `request_id`, executável, argumentos, diretório de trabalho, exit code, duração, timeout/cancelamento.
- [ ] Registrar erros de comunicação com o canal DVC.
- [ ] Não registrar tokens, senhas ou dados sensíveis.
- [ ] Implementar política de retenção de stdout/stderr configurável.

### 5.6 Tratamento de estados de tarefa

- [ ] Implementar estados: `queued`, `running`, `completed`, `failed`, `timed_out`, `cancelled`.
- [ ] Responder a consultas de status por `request_id`.
- [ ] Descartar tarefas antigas após intervalo configurável.

### 5.7 Testes do Worker

- [ ] Teste: executar `hostname.exe` na VM, receber resultado no host.
- [ ] Teste: executar `whoami.exe`, verificar que a identidade é a conta dedicada (não SYSTEM).
- [ ] Teste: executar caminho fora do diretório autorizado (deve ser rejeitado com erro).
- [ ] Teste: executar caminho com traversal `..` (deve ser rejeitado com erro).
- [ ] Teste: timeout — processo que excede o limite deve ser encerrado.
- [ ] Teste: cancelamento — operação de cancelamento deve encerrar o processo e processos filhos.
- [ ] Teste: inventário — listar `C:\tools` e confirmar resultado.
- [ ] Teste: saída grande — processo que gera mais de 1 MB de saída (fragmentação e limite).

## 6. Critério de aceite

- Ferramenta de teste em `C:\tools` executada pelo Worker com identidade dedicada.
- `stdout`, `stderr` e exit code retornados ao host via DVC.
- Caminhos fora dos diretórios autorizados rejeitados.
- Timeout e cancelamento funcionam corretamente, incluindo encerramento de processos filhos.
- Inventário de `C:\tools` retornado corretamente.
- Operações registradas no log.
- Worker não executa como SYSTEM.

## 7. Riscos

| Risco / incerteza | Tratamento |
|---|---|
| Árvore de processos difícil de encerrar completamente no Windows | Usar Job Objects; documentar limitações conhecidas |
| Junctions em diretórios autorizados burlar validação | Canonicalizar com `GetFinalPathNameByHandle` antes de comparar |
| Ferramentas em `C:\tools` com dependências externas | Documentar dependências conhecidas; não tentar resolver nesta sprint |
| Saídas muito grandes causarem problema de memória | Implementar limite com truncamento e flag `truncated` na resposta |
| Conta dedicada sem permissão para abrir o canal DVC | Confirmar e ajustar ACL do canal |

## 8. Saídas desta sprint

- Projeto `rdp-bridge-worker` funcionando na VM.
- Conta de serviço dedicada configurada.
- Resultados documentados de todos os testes.
- Lista de ferramentas em `C:\tools` com dependências conhecidas.
- Decisão explícita: avançar para Sprint 4 ou endereçar problemas identificados.
