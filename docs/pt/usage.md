<div align="right">
  <a href="../usage.md">🇺🇸 English</a> &nbsp;|&nbsp;
  <a href="usage.md">🇧🇷 Português</a> &nbsp;|&nbsp;
  <a href="../es/usage.md">🇪🇸 Español</a>
</div>

# RDP-Bridge — Guia de uso

## Enviando arquivos para a VM

### Upload para um diretório de upload permitido (simples)

Se o destino estiver listado em `allowed_upload_directories` no `worker-config.json`:

```
rdp_upload("<caminho-local>", "<diretorio-de-upload-remoto>", "<nome-do-arquivo>")
```

### Upload para um diretório de ferramentas (dois passos)

`allowed_directories` (execução de ferramentas) e `allowed_upload_directories` (uploads) são
separados de propósito — isso impede que uploads substituam silenciosamente executáveis
confiáveis. Para colocar um binário novo em um diretório de execução, faça o upload para o
workspace primeiro e depois mova-o com `rdp_execute`:

```
rdp_upload("<caminho-local>/<tool.exe>", "<diretorio-de-upload>")

rdp_execute("powershell", ["-NonInteractive", "-Command",
  "Move-Item '<diretorio-de-upload>\\<tool.exe>' '<diretorio-de-tools>\\' -Force"])
```

Substitua `<diretorio-de-upload>` e `<diretorio-de-tools>` pelos caminhos configurados no
`worker-config.json`.

---

## Baixando arquivos da VM

```
rdp_download("<caminho-remoto>", "<diretorio-local>", "<nome-do-arquivo>")
```

O caminho de origem deve estar sob `allowed_directories` ou `allowed_upload_directories`.

---

## Atualizando o worker-config.json

Para adicionar um diretório, mudar um timeout ou ajustar limites de tamanho sem recompilar:

1. Edite o `worker-config.json` localmente (use o `config/worker.example.json` como referência).
2. Faça o upload para o workspace:
   ```
   rdp_upload("worker-config.json", "<diretorio-de-upload>", "worker-config.json")
   ```
3. Mova-o para junto do exe do servidor:
   ```
   rdp_execute("powershell", ["-NonInteractive", "-Command",
     "Copy-Item '<diretorio-de-upload>\\worker-config.json' '<diretorio-do-servidor>\\worker-config.json' -Force"])
   ```
4. Reinicie o servidor:
   ```
   rdp_execute("powershell", ["-NonInteractive", "-Command",
     "Stop-Process -Name rdp-simple-plugin-server-csharp -Force -ErrorAction SilentlyContinue; Start-Sleep 1; Start-Process '<diretorio-do-servidor>\\rdp-simple-plugin-server-csharp.exe' -NoNewWindow"])
   ```
5. Verifique: `rdp_status()` → `{ "channel_open": true }`

---

## Listando as ferramentas disponíveis

```
rdp_inventory()
```

Retorna todos os executáveis encontrados em `allowed_directories` até `scan_depth` níveis de
profundidade.

---

## Executando uma ferramenta

```
rdp_execute("<nome-ou-caminho-do-executavel>", ["arg1", "arg2"])
```

- Passe o nome do executável (ex.: `"python"`) se ele estiver em `allowed_directories`; o
  worker o resolve em cada diretório permitido, em ordem.
- Passe o caminho completo para executáveis fora do caminho de busca.
- Use `timeout_seconds` para sobrescrever o timeout padrão em ferramentas demoradas.

O `rdp_execute` é síncrono: ele só retorna quando o processo termina ou quando `timeout_seconds`
se esgota, e o servidor da VM trata uma requisição por vez. Um comando demorado, portanto,
bloqueia todas as outras chamadas `rdp_*` até terminar — e um cliente MCP pode abandonar a
chamada bem antes de `timeout_seconds`. Escolha um `timeout_seconds` que o cliente possa esperar.
Para trabalhos longos, inicie a ferramenta destacada (por exemplo com `Start-Process` do
PowerShell), com a saída gravada em um arquivo em um diretório que o `rdp_download` possa ler,
e recupere o arquivo depois.

A resposta traz o `task_id` da execução. O `rdp_task_status` retorna o estado registrado dessa
tarefa (guardado por 30 minutos); o `rdp_cancel` apenas solicita o cancelamento e não consegue
interromper uma tarefa que ainda está em execução.

### Interpretando o resultado

O `rdp_execute` retorna `status` mais `exit_code`, `stdout`, `stderr` e `duration_ms`. O status
diz o que a ponte pôde fazer — ele nunca deriva do exit code:

| `status` | Significado | `exit_code` |
|---|---|---|
| `completed` | O processo rodou até o término por conta própria | O exit code do próprio programa, zero ou não |
| `timed_out` | O worker o matou no prazo | -1 |
| `cancelled` | O worker o matou a pedido do `rdp_cancel` | -1 |
| `error` | Nada rodou (falha de validação ou de inicialização) | — veja `error_code` |

`completed` **não** significa que o comando teve sucesso. Julgue o resultado pelo `exit_code` e
pelo `stderr`: para a maioria das ferramentas, sucesso é `completed` com `exit_code: 0`, mas
algumas usam códigos não zero como resultados ordinários (`robocopy`, `findstr`). A descrição
da tool diz isso — é assim que os clientes MCP são avisados a cada chamada.

### O que o servidor da VM registra

A janela do servidor na VM registra cada requisição que ele atende: a linha de comando
executada, o exit code, quanto tempo levou e se esgotou o prazo. É o primeiro lugar a olhar
quando uma chamada não retorna o esperado — a linha `exec=` mostra o que de fato rodou, e a
linha `done` mostra `exit=` e `timedOut=`.

![Log do servidor DVC na VM: cada requisição com linha de comando, exit code, duração e flag timedOut — incluindo um exit não zero reportado como conclusão normal e um ping morto no prazo](../images/vm-server-execution-log.png)

Na captura, `exit=3` é registrado como uma conclusão ordinária (`timedOut=False`), e o `ping`
morto no prazo aparece como `exit=-1 timedOut=True`.

---

## Limites de tamanho de arquivo

O tamanho máximo padrão para upload e download é **10 MB**. Para arquivos maiores, aumente
`max_file_size_bytes` no `worker-config.json` (note também o teto do protocolo:
`MaxMessageBytes` = 16 MB no `ProtocolConstants.cs`).
