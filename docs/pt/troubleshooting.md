<div align="right">
  <a href="../troubleshooting.md">🇺🇸 English</a> &nbsp;|&nbsp;
  <a href="troubleshooting.md">🇧🇷 Português</a> &nbsp;|&nbsp;
  <a href="../es/troubleshooting.md">🇪🇸 Español</a>
</div>

# RDP-Bridge — Troubleshooting

## `rdp_status` retorna `channel_open: false`

**Causa:** O canal DVC não está estabelecido.

**Verifique:**
1. O plugin cliente DVC está em execução no host?
   ```powershell
   Get-Process rdp-simple-plugin-client-csharp -ErrorAction SilentlyContinue
   ```
2. O servidor DVC está em execução dentro da sessão RDP na VM?
3. A sessão do `mstsc.exe` está ativa (não desconectada)?

**Correção:** Garanta que o servidor está em execução na sessão da VM e, depois, reinicie o
plugin cliente no host. Se a sessão foi desconectada e reconectada, faça os dois.

---

## `WTSVirtualChannelOpenEx failed: 31` no servidor da VM

**Causa:** Erro 31 (`ERROR_GEN_FAILURE`) — o registro do canal DVC no lado do cliente
(mstsc.exe / host) não está pronto quando o servidor tenta abrir o canal.

**Correção:** Desconecte e reconecte a sessão do `mstsc.exe`. O plugin cliente precisa estar em
execução **antes** de o servidor tentar abrir o canal.

---

## Tools MCP indisponíveis na sessão do Claude Code

**Causa:** O servidor MCP não pôde ser iniciado quando a sessão começou — por exemplo, a sessão
começou enquanto o `build.ps1` o recompilava. A lista de tools é fixada no início da sessão e
não se recupera dentro dela.

**Correção:** Reinicie o Claude Code para começar uma sessão nova. (Um servidor morto no meio
da sessão é outro caso: se ele volta na próxima chamada depende do cliente MCP. Se as tools
`rdp_*` continuarem indisponíveis, reinicie o cliente.)

---

## Erro `pipe_unavailable` em qualquer tool MCP

**Causa:** O Named Pipe `\\.\pipe\RDPBridge` não está aberto — o plugin cliente DVC não está em
execução.

**Correção:** Inicie o executável do plugin cliente DVC no host (veja o
[guia de instalação](installation.md), passo 2).

---

## `rdp_status` funciona, mas todas as outras chamadas dão timeout

**Causa:** O servidor da VM trata uma requisição por vez. Um `rdp_execute` anterior ainda está
em execução — um cliente que desistiu de um comando longo não o interrompe — e toda chamada
enviada nesse meio-tempo espera na fila. A janela do servidor na VM mostra isso como uma linha
`[Executor] exec=` sem a linha `done` correspondente.

**Correção:** O comando termina quando acaba ou quando o `timeout_seconds` (padrão 300 s) se
esgota; as chamadas na fila são então respondidas em ordem. Para pará-lo de imediato, reinicie o
servidor dentro da sessão RDP (isso mata o comando em execução). Escolha um `timeout_seconds`
que o cliente possa esperar — veja o [usage.md](usage.md), "Executando uma ferramenta".

---

## `rdp_execute` retorna `completed` com `exit_code` não zero

**Causa:** Nada de errado com a ponte. `completed` significa que o processo rodou até o término;
o exit code é o resultado do próprio programa (argumentos faltando, credenciais inválidas, ...).

**Correção:** Leia o `stderr` (e o `stdout`). Para a maioria das ferramentas, sucesso é
`completed` com `exit_code: 0`. Veja o [usage.md](usage.md), "Interpretando o resultado".

---

## `rdp_execute` retorna `{"status":"failed","error_code":null,"error_message":null}`

**Causa:** O servidor MCP e o Worker estão ambos no build antigo, que convertia um exit code não
zero em `failed` e depois descartava o exit code e a saída.

**Correção:** Recompile o host (`.\scripts\build.ps1`) e faça o redeploy do servidor da VM. Até
lá, termine o comando com `; exit 0` e imprima o `$LASTEXITCODE` para ver o resultado real.

---

## `rdp_execute` retorna `timed_out`

**Causa:** A ferramenta rodou por mais tempo que `timeout_seconds` (padrão 300 s).

**Correção:**
- Passe um `timeout_seconds` maior (até `max_timeout_seconds`, padrão 1800 s).
- Se a ferramenta é esperada demorar, aumente o `max_timeout_seconds` no `worker-config.json`.

---

## `path_denied` no `rdp_execute`

**Causa:** O caminho do executável resolve fora de `allowed_directories`.

**Correção:** Adicione o diretório a `allowed_directories` no `worker-config.json` da VM e
reinicie o servidor.

---

## `path_denied` no `rdp_upload`

**Causa:** O diretório de destino não está em `allowed_upload_directories`.

**Correção:** Adicione o diretório a `allowed_upload_directories` no `worker-config.json` da VM
e reinicie o servidor.

---

## `hash_mismatch` no `rdp_upload`

**Causa:** O arquivo foi corrompido em trânsito ou o SHA-256 informado está errado.

**Correção:** Repita o upload. Se o erro persistir, verifique o espaço em disco na VM.

---

## `file_too_large` no `rdp_upload` ou no `rdp_download`

**Causa:** O arquivo excede `max_file_size_bytes` (padrão 10 MB).

**Correção:** Aumente `max_file_size_bytes` no `worker-config.json` da VM (note também o teto
do protocolo: `MaxMessageBytes` = 16 MB no `ProtocolConstants.cs`).

---

## O stdout está truncado (`truncated: true`)

**Causa:** A saída da ferramenta excedeu `max_output_bytes` (padrão 10 MB).

**Correção:**
- Aumente `max_output_bytes` no `worker-config.json` e reinicie o servidor.
- Ou redirecione a saída da ferramenta para um arquivo na VM e use o `rdp_download` para
  recuperá-lo.

---

## O servidor MCP não aparece depois do `claude mcp add`

**Correção:**
```bash
claude mcp list          # confere se o registro existe
claude mcp remove rdp-bridge
claude mcp add rdp-bridge \
    dotnet run --project "C:\caminho\para\rdp-bridge\src\rdp-bridge-mcp" --no-build -c Release \
    -s user
```

Depois reinicie o Claude Code.
