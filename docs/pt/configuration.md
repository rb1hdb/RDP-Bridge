<div align="right">
  <a href="../configuration.md">🇺🇸 English</a> &nbsp;|&nbsp;
  <a href="configuration.md">🇧🇷 Português</a> &nbsp;|&nbsp;
  <a href="../es/configuration.md">🇪🇸 Español</a>
</div>

# RDP-Bridge — Referência de configuração e inicialização

## Como os componentes se conectam

O RDP-Bridge tem cinco componentes que precisam ser iniciados em uma ordem específica.
Entender as relações entre eles explica por que a ordem importa e o que fazer quando algo falha.

```
┌─────────────────────────────────────────────────────────────────────┐
│  HOST (Windows 11)                                                  │
│                                                                     │
│  Claude Code  ──stdio──▶  MCP Server  ──Named Pipe──▶  DVC Client   │
│                           (always on)   \\.\pipe\RDPBridge  Plugin  │
│                                                          │          │
│                                               RDP DVC Channel       │
└──────────────────────────────────────────────────│──────────────────┘
                                                   │  (mstsc.exe session)
┌──────────────────────────────────────────────────│──────────────────┐
│  VM (Windows Server)                             │                  │
│                                                  ▼                  │
│                   DVC Server + RDP-Bridge Worker                    │
│           (one process: executes tools, file transfers)             │
└─────────────────────────────────────────────────────────────────────┘
```

O **MCP Server** roda no host como processo filho do Claude Code (transporte stdio). Ele se
conecta ao Named Pipe sob demanda — não precisa de conexão persistente.

O **DVC Client Plugin** é um COM LocalServer registrado no registro do host. Quando o
`mstsc.exe` conecta a uma sessão, ele ativa o plugin via COM, o que abre o Dynamic Virtual
Channel (`dvc::sample::simpleplugin`) e inicia o servidor de Named Pipe.

O **DVC Server + Worker** rodam em um único processo dentro da sessão RDP na VM. O Worker lê o
`worker-config.json` do próprio diretório na inicialização e o usa para toda a validação de
caminhos e todos os limites de recursos.

---

## Sequência de inicialização (a ordem é obrigatória)

O canal DVC só pode ser aberto quando **os dois lados estão prontos no mesmo momento**.
Não seguir essa ordem produz o erro 31 (`WTSVirtualChannelOpenEx failed: 31`).

```
Passo 1 ── HOST ──  Registre o DVC Client Plugin (uma vez, sobrevive a reinícios)
Passo 2 ── HOST ──  Conecte o mstsc.exe à VM
              └──▶ o mstsc ativa o DVC Client Plugin via COM
                   o plugin abre o servidor de Named Pipe no lado do host
Passo 3 ── VM ───  Inicie o DVC Server dentro da sessão RDP
              └──▶ o canal DVC é estabelecido
                   o Worker começa a aceitar requisições
Passo 4 ── HOST ──  (o MCP Server inicia automaticamente quando o Claude Code o carrega)
Passo 5 ──VERIF── rdp_status() → { "channel_open": true }
```

**Por que o Passo 3 deve vir depois do Passo 2:**
O DVC Server chama `WTSVirtualChannelOpenEx` para abrir o canal no lado da VM. Essa chamada só
tem sucesso depois de o lado do cliente (mstsc + plugin) já ter registrado o canal. Se o
servidor iniciar antes de o cliente estar ativo, a chamada retorna o erro 31 e o servidor sai.
Reconecte o mstsc para corrigir.

**O Passo 1 só precisa acontecer uma vez.** O registro sobrevive a reinícios. Depois da primeira
instalação, a sequência é sempre Passos 2 → 3 → verificar.

---

## Passo 1 — Registrar o DVC Client Plugin (só na primeira instalação)

O plugin é um COM LocalServer. O mstsc.exe o encontra pelo registro e o ativa no momento da
conexão.

```powershell
# Da raiz do repositório no host:
.\scripts\install-client.ps1
```

O que ele faz:
1. Copia `vm-share\client-trim\rdp-simple-plugin-client-csharp.exe` para
   `%LOCALAPPDATA%\RDP-Bridge\`
2. Executa `rdp-simple-plugin-client-csharp.exe /register` — grava a entrada do COM LocalServer
   em `HKCU\SOFTWARE\Classes\CLSID\{d9b80669-c06a-4bd1-9cb1-3b7168c9e3a3}`
3. Adiciona uma entrada de inicialização para o processo relançar automaticamente após um
   reinício do host

Para registrar para toda a máquina (todos os usuários, requer admin):
```powershell
.\scripts\install-client.ps1 -Machine
```

Para desinstalar:
```powershell
.\scripts\uninstall-client.ps1
```

---

## Passo 2 — Conectar o mstsc.exe

Abra uma sessão RDP padrão para a VM. Nenhuma flag especial além do que o seu arquivo `.rdp` já
tem.

Quando o mstsc conecta, ele lê o registro, encontra o CLSID do plugin e ativa o nosso COM
LocalServer. O processo do plugin abre `\\.\pipe\RDPBridge` e espera o DVC Server do lado da
VM. Iniciado em uma janela visível, ele informa cada um desses passos:

![Plugin cliente DVC no host: listener criado, canal conectado, servidor de Named Pipe iniciado](../images/host-client-plugin.png)

**Depois de uma desconexão/reconexão** o plugin é reativado automaticamente. Nenhuma ação é
precisa no lado do host, a menos que o processo do plugin tenha sido morto — nesse caso execute
`.\scripts\install-client.ps1` de novo ou inicie o exe manualmente.

---

## Passo 3 — Iniciar o DVC Server dentro da sessão RDP

Dentro da sessão RDP na VM, execute (a partir do diretório de instalação, ex. `C:\RDP-Bridge`):

```
<diretorio-do-servidor>\rdp-simple-plugin-server-csharp.exe
```

Saída esperada:

```
RDP DVC Simple Plugin Server (C#)
This application must run inside an RDP session.

Using WTS API mode (default)
[SimpleServer] Starting SimpleServer (PID=XXXX)
[SimpleServer] Mode: WTS API
[SimpleServer] Opening channel 'dvc::sample::simpleplugin'...
[SimpleServer] Channel opened successfully
[SimpleServer] Entering WTS API mode (Ctrl+C to exit)...
```

![Servidor DVC em execução dentro da sessão RDP na VM, terminando em "Channel opened successfully"](../images/vm-server-channel-open.png)

Se aparecer `WTSVirtualChannelOpenEx failed: 31`, o plugin cliente não está ativo — volte ao
Passo 2 (reconecte o mstsc.exe) e tente de novo.

O servidor **precisa rodar dentro da sessão RDP**, não como um Serviço do Windows nem na
Session 0. Para mantê-lo em execução depois de fechar o terminal, use uma tarefa agendada
disparada no logon da sessão:

```powershell
# Execute dentro da sessão RDP na VM
schtasks /Create /TN "RDP-Bridge-Server" /TR "<diretorio-do-servidor>\rdp-simple-plugin-server-csharp.exe" /SC ONLOGON /RL HIGHEST /F
```

---

## worker-config.json — referência completa

Coloque este arquivo junto ao `rdp-simple-plugin-server-csharp.exe` na VM. O servidor o carrega
na inicialização; se o arquivo estiver ausente, os padrões embutidos valem. O arquivo aceita
comentários de linha com `//`.

Veja o `config/worker.example.json` para um modelo pronto para editar.

### `allowed_directories` (lista de strings, necessário para executar ferramentas)

Diretórios de onde ferramentas podem ser **executadas** (`rdp_execute`) ou **baixadas**
(`rdp_download`). Subdiretórios não são incluídos automaticamente — adicione-os explicitamente
se precisar.

```json
"allowed_directories": [
  "C:\\MyTools\\bin",
  "C:\\Windows\\System32"
]
```

A validação de caminhos usa resolução física (`GetFinalPathNameByHandle`) — symlinks e
junctions que escapem desses diretórios são rejeitados.

### `allowed_upload_directories` (lista de strings, necessário para uploads)

Diretórios para onde o host pode **enviar** arquivos (`rdp_upload`). Esses diretórios também
são aceitos como origem do `rdp_download`. Mantenha-os separados de `allowed_directories`
para impedir que uploads sobrescrevam executáveis confiáveis.

```json
"allowed_upload_directories": [
  "C:\\MyTools\\workspace",
  "C:\\MyTools\\scripts"
]
```

### `working_directory` (string, padrão: primeira entrada de `allowed_directories`)

Diretório de trabalho padrão para a execução de ferramentas. Pode ser sobrescrito por chamada.

```json
"working_directory": "C:\\MyTools\\bin"
```

### `max_file_size_bytes` (inteiro, padrão: `10485760` — 10 MB)

Tamanho máximo de um único upload ou download. O teto rígido do protocolo é 16 MB
(`MaxMessageBytes` no `ProtocolConstants.cs`) — não exceda.

```json
"max_file_size_bytes": 10485760
```

### `default_timeout_seconds` (inteiro, padrão: `300`)

Timeout aplicado ao `rdp_execute` quando o chamador não especifica um.

### `max_timeout_seconds` (inteiro, padrão: `1800`)

Teto rígido do timeout que o chamador pode pedir. Pedidos acima desse valor são limitados.

### `capture_stdout` / `capture_stderr` (booleano, padrão: `true`)

Se o stdout/stderr das execuções é coletado. Defina `false` para ferramentas que produzem saída
muito grande e que você não precisa.

### `max_output_bytes` (inteiro, padrão: `10485760` — 10 MB)

Máximo combinado de stdout+stderr por tarefa. Saída além desse limite é truncada
(`truncated: true` na resposta).

### `scan_depth` (inteiro, padrão: `2`)

Quantos níveis de diretório o `rdp_inventory` percorre dentro de cada `allowed_directory`.

---

## Atualizando o worker-config.json sem recompilar

1. Edite a config localmente.
2. Faça o upload para um diretório de upload na VM:
   ```
   rdp_upload("<caminho-local>\\worker-config.json", "<diretorio-de-upload>")
   ```
3. Copie-o para junto do exe do servidor:
   ```
   rdp_execute("powershell", ["-NonInteractive", "-Command",
     "Copy-Item '<diretorio-de-upload>\\worker-config.json' '<diretorio-do-servidor>\\worker-config.json' -Force"])
   ```
4. Reinicie o servidor dentro da sessão RDP (o reinício pelo rdp_execute mata o canal antes de
   ele poder responder — faça manualmente ou via tarefa agendada).
5. Verifique: `rdp_status()` → `{ "channel_open": true }`

---

## Referência de reconexão / reinício

| Situação | Ação |
|---|---|
| mstsc desconectou e reconectou | Inicie o DVC Server na sessão da VM (Passo 3) |
| O DVC Server caiu | Inicie-o de novo na sessão da VM |
| Plugin cliente morto no host | Execute `.\scripts\install-client.ps1` ou inicie o exe manualmente |
| `pipe_unavailable` em qualquer tool | Plugin cliente não está em execução — veja acima |
| `channel_open: false` no `rdp_status` | DVC Server não está em execução na sessão da VM |
| Erro 31 no servidor da VM | Plugin cliente não está ativo — reconecte o mstsc primeiro |
| Tools MCP ausentes no Claude Code | Reinicie o Claude Code (a lista de tools é fixada no início da sessão) |
