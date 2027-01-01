<div align="right">
  <a href="../security.md">🇺🇸 English</a> &nbsp;|&nbsp;
  <a href="security.md">🇧🇷 Português</a> &nbsp;|&nbsp;
  <a href="../es/security.md">🇪🇸 Español</a>
</div>

# RDP-Bridge — Segurança

## Threat model

O RDP-Bridge assume:

- A **máquina host** (Windows 11) é confiável e controlada pelo operador.
- A **VM** (Windows Server) é um ambiente de teste ou laboratório que o operador possui ou tem
  autorização explícita para acessar.
- A **sessão RDP** (`mstsc.exe`) foi estabelecida legitimamente pelo operador.
- Um atacante não tem sessão interativa na máquina host.

O objetivo dos controles de segurança é **limitar o raio de explosão**: mesmo que a camada MCP
seja abusada (por exemplo, por um prompt malicioso ou um cliente MCP comprometido), o Worker na
VM não deve permitir acesso além do escopo explicitamente configurado.

O RDP-Bridge **não** foi projetado para se defender de um host totalmente comprometido.

---

## Identidade e privilégios

### Estado atual (v1.0.0)

O Worker roda como o usuário RDP interativo. Esta é uma limitação intencional, documentada abaixo.

### Planejado (v1.3.0 — sem data)

- Uma conta local dedicada `rdpbridge-worker` será criada na VM com o mínimo de privilégios
  (sem admin, sem direito de logon interativo).
- O processo do Worker rodará sob essa conta.
- `rdp_execute whoami.exe` deve retornar `rdpbridge-worker`, não o usuário da sessão RDP.

---

## IPC — Named Pipe (`\\.\pipe\RDPBridge`)

### Estado atual (v1.0.0)

O Named Pipe é criado sem `PipeSecurity` explícito. Qualquer processo local no host pode conectar.

### Planejado (v1.3.0 — sem data)

- Um `PipeSecurity` explícito restringirá as conexões ao SID do processo do MCP Server.
- Outros processos locais serão rejeitados.
- Uma primeira tentativa de `PipeSecurity` explícito quebrou o canal DVC (`E_FAIL` no plugin
  cliente) e foi revertida, então este item precisa de uma abordagem diferente.

---

## Validação de caminhos

O Worker valida todos os caminhos antes da execução ou do acesso a arquivos:

- `Path.GetFullPath` resolve caminhos canônicos, eliminando traversal com `..`.
- O caminho resolvido é conferido contra cada entrada de `allowed_directories` /
  `allowed_upload_directories` por comparação de prefixo na forma canônica.
- `GetFinalPathNameByHandle` resolve symlinks e junctions antes da checagem de prefixo,
  impedindo escape por reparse points.

Um caminho que não resolva para um prefixo dentro da lista permitida é rejeitado com erro;
não há fallback nem correspondência parcial.

---

## Execução de processos

- Todos os processos são lançados via `ProcessStartInfo.ArgumentList` — os argumentos são
  passados como lista, nunca concatenados em uma linha de comando.
- `cmd.exe /c` nunca é usado como wrapper padrão.
- O diretório de trabalho vem de `worker-config.json → working_directory`; o padrão é a primeira
  entrada de `allowed_directories`.

---

## Transferência de arquivos

Fluxo de upload:

1. O nome do arquivo é verificado quanto a separadores de caminho (`/`, `\`) e sequências de
   traversal antes de qualquer escrita em disco.
2. Os bytes são gravados em um arquivo temporário (sufixo `.tmp`).
3. O digest SHA-256 dos bytes recebidos é calculado e comparado com o digest enviado pelo host.
4. Só se os digests coincidirem o arquivo temporário é renomeado atomicamente para o destino
   final.
5. Em caso de divergência, o arquivo temporário é apagado e um erro é retornado; nenhum arquivo
   parcial permanece.

Fluxo de download:

1. O caminho solicitado é validado contra `allowed_directories` e `allowed_upload_directories`.
2. O arquivo é lido e fragmentado; o SHA-256 do conteúdo completo é incluído no quadro final de
   resposta.
3. O host verifica o digest após o reassembly.

---

## Logs

- Por padrão, `capture_stdout` e `capture_stderr` são `true`; a saída é retornada ao chamador
  MCP e não é persistida em disco.
- Nenhum token, chave de API ou segredo é registrado pelo Worker ou pelo MCP Server.
- Desativar `capture_stdout` / `capture_stderr` no `worker-config.json` impede que a saída chegue
  ao chamador MCP.

---

## Protocolo

- Toda mensagem carrega os campos `protocol_version`, `message_type`, `request_id`, `operation`
  e `created_at`.
- As respostas são correlacionadas às requisições pelo `request_id`; IDs divergentes são
  descartados.
- Mensagens fragmentadas são reassembladas antes do despacho; um quadro com índice de
  fragmento inesperado é rejeitado.

---

## Limitações conhecidas e riscos residuais

| Risco | Severidade | Mitigação / Estado |
|---|---|---|
| Worker roda como o usuário RDP interativo | Alta | Planejado — conta dedicada na v1.3.0 (sem data) |
| Named Pipe sem ACL | Média | Planejado — ACL do pipe na v1.3.0 (sem data) |
| Sem rate limiting no `rdp_execute` | Baixa | Fora do escopo da v1 |
| Sem log de auditoria dos comandos executados | Baixa | stdout/stderr retornados ao chamador; log de auditoria persistente fora do escopo da v1 |

---

## Suporte de segurança

O RDP-Bridge não oferece suporte de segurança e não aceita relatórios de vulnerabilidade. Veja
o [SECURITY.md](../../.github/SECURITY.md) para a política e a alternativa de fork.
