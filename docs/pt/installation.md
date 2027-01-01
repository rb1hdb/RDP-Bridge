<div align="right">
  <a href="../installation.md">🇺🇸 English</a> &nbsp;|&nbsp;
  <a href="installation.md">🇧🇷 Português</a> &nbsp;|&nbsp;
  <a href="../es/installation.md">🇪🇸 Español</a>
</div>

# RDP-Bridge — Guia de instalação

## Pré-requisitos

### Host (Windows 11)
- Windows 11 x64
- PowerShell 5.1+ (já vem no Windows 11 — sem instalação extra)
- Para compilar do código-fonte: SDK do .NET 10 (`winget install Microsoft.DotNet.SDK.10`). Os
  binários pré-compilados na página de [Releases](https://github.com/rb1hdb/rdp-bridge/releases/latest)
  não precisam de .NET.
- `mstsc.exe` (já vem no Windows — sem instalação extra)
- Um cliente MCP (Claude Code ou qualquer outro)

### VM (Windows Server)
- Windows Server com RDP habilitado e acessível a partir do host
- Nada a instalar: o servidor vem como executável único e autocontido

---

## 1 — Obter os binários

**Pelo Release (sem SDK).** Baixe `rdp-bridge-vm.zip` (servidor da VM),
`rdp-simple-plugin-client-csharp.exe` (plugin do host) e `rdp-bridge-mcp.exe` (servidor MCP do
host) no [último Release](https://github.com/rb1hdb/rdp-bridge/releases/latest). Os passos abaixo
dizem para onde vai cada um. Os executáveis não têm assinatura digital: o SmartScreen do Windows
pode avisar na primeira vez que um deles for executado a partir de uma cópia baixada — escolha
**Mais informações → Executar assim mesmo**. O arquivo `SHA256SUMS.txt` anexado ao release traz
os digests dos três.

**Do código-fonte**, no host:

```powershell
.\scripts\build.ps1
```

Ou manualmente:

```powershell
# Servidor MCP
dotnet build src/rdp-bridge-mcp -c Release

# Servidor DVC (binário da VM — arquivo único, autocontido)
dotnet publish rdp-dvc-plugin-samples/Simple/dotnet/rdp-simple-plugin-server `
    -c Release -r win-x64 --self-contained true /p:PublishSingleFile=true `
    -o vm-share/server-trim

# Plugin cliente DVC (binário do host — arquivo único, autocontido)
dotnet publish rdp-dvc-plugin-samples/Simple/dotnet/rdp-simple-plugin-client `
    -c Release -r win-x64 --self-contained true /p:PublishSingleFile=true `
    -o vm-share/client-trim
```

### Config do worker (recomendado)

O script de build copia automaticamente a sua config local para
`vm-share/server-trim/worker-config.json` se `config/worker-config.local.json` existir. **Este
passo é fortemente recomendado** — sem ele o worker só permite `C:\Windows\System32`, então o
`rdp_inventory` retorna centenas de binários do sistema e as suas ferramentas ficam inalcançáveis.

```powershell
Copy-Item config\worker.example.json config\worker-config.local.json
# Edite config\worker-config.local.json: troque C:\YourTools pelos caminhos reais das suas ferramentas
.\scripts\build.ps1   # copia para vm-share\server-trim\worker-config.json
```

O servidor carrega o `worker-config.json` do próprio diretório na inicialização; se o arquivo
estiver ausente, usa os padrões embutidos (só `C:\Windows\System32` fica acessível).

---

## 2 — Instalar o plugin cliente DVC (host)

```powershell
# Compilação local
.\scripts\install-client.ps1

# Binário do Release
.\scripts\install-client.ps1 -ClientExe "<pasta-do-download>\rdp-simple-plugin-client-csharp.exe"
```

Isso registra o COM LocalServer, adiciona-o à inicialização e o inicia em segundo plano,
sem janela. Ele precisa estar em execução sempre que a sessão RDP estiver ativa.

Ou manualmente:

```powershell
# Registrar
vm-share\client-trim\rdp-simple-plugin-client-csharp.exe /register

# Iniciar (oculto — sem janela de terminal)
Start-Process vm-share\client-trim\rdp-simple-plugin-client-csharp.exe -WindowStyle Hidden
```

Quando iniciado em uma janela visível, o plugin informa o que está fazendo — listener criado,
canal conectado, servidor de Named Pipe iniciado:

![Plugin cliente DVC no host: listener criado, canal conectado, servidor de Named Pipe iniciado](../images/host-client-plugin.png)

---

## 3 — Conectar o mstsc.exe à VM (host)

Abra o `mstsc.exe` e conecte à VM. Isso carrega o plugin cliente DVC automaticamente na sessão
RDP via COM — o plugin não precisa ser reiniciado separadamente.

---

## 4 — Fazer o deploy do servidor na VM

Só o servidor vai para a VM; o plugin cliente e o servidor MCP ficam no host.

- **Compilação local:** copie o diretório `vm-share/server-trim/` inteiro para a VM — ele contém
  o exe do servidor e o seu `worker-config.json` (se você o criou).
- **Release:** extraia `rdp-bridge-vm.zip` no diretório de instalação da VM (ex.: `C:\RDP-Bridge\`).
  O arquivo traz `worker-config.example.json`: renomeie para `worker-config.json` e ajuste os
  caminhos. **Está atualizando?** Copie só o exe novo do servidor e mantenha o seu
  `worker-config.json` existente — o que vem no arquivo é um exemplo.

A forma mais fácil de copiar é pela janela do Explorer do RDP ou pela área de transferência RDP.

Dentro da sessão RDP na VM, inicie o servidor:

```powershell
Start-Process C:\RDP-Bridge\rdp-simple-plugin-server-csharp.exe
```

Adicione `-NoNewWindow` para manter a saída na janela atual em vez de abrir uma nova. Você
também pode dar dois cliques no exe no Explorer dentro da sessão RDP.

O servidor **precisa rodar dentro da sessão RDP** — ele usa `WTSVirtualChannelOpenEx`, que
exige contexto de sessão.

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

Se em vez disso aparecer `Opening channel...` sem mais saída, o `mstsc.exe` ainda não está
conectado — reconecte e tente de novo.

---

## 5 — Registrar o servidor MCP

**Claude Code — compilação local:**

```bash
claude mcp add rdp-bridge \
    dotnet run --project "C:\caminho\para\rdp-bridge\src\rdp-bridge-mcp" --no-build -c Release \
    -s user
```

Use o caminho absoluto do seu clone: o servidor é iniciado a partir do diretório de trabalho do
cliente MCP, então um caminho relativo em `--project` não seria resolvido.

**Claude Code — binário do Release (sem SDK):**

```bash
claude mcp add rdp-bridge "C:\caminho\para\rdp-bridge-mcp.exe" -s user
```

A flag `-s user` registra o servidor globalmente para a sua conta de usuário.

**Outros clientes MCP** — configure com:

```json
{
  "command": "dotnet",
  "args": ["run", "--project", "C:\\caminho\\para\\rdp-bridge\\src\\rdp-bridge-mcp", "--no-build", "-c", "Release"]
}
```

---

## 6 — Verificar

Em qualquer cliente MCP, chame:

```
rdp_status()
```

Resposta esperada:

```json
{ "channel_open": true, "channel_id": 1 }
```

Se `channel_open` for `false`, consulte o [Troubleshooting](troubleshooting.md).

---

## Procedimento de reinício

Se reiniciar o `mstsc.exe` ou a VM, execute no **host**:

```powershell
.\scripts\restart.ps1 -VmInstallDir <diretorio-de-instalacao-na-vm>
```

O script mata e reinicia o plugin cliente do host, imprime os passos exatos a completar na VM
e espera o Named Pipe confirmar que o canal subiu.

> **A ordem importa:** o plugin cliente do host precisa estar em execução e o `mstsc.exe`
> precisa estar conectado *antes* de o servidor da VM ser iniciado. Iniciar o servidor primeiro
> resulta em `WTSVirtualChannelOpenEx failed: 31` (cliente não conectado).

<details>
<summary>Passos manuais (sem o restart.ps1)</summary>

1. **[HOST]** Mate o plugin cliente DVC:
   ```powershell
   Stop-Process -Name rdp-simple-plugin-client-csharp -Force -ErrorAction SilentlyContinue
   ```
2. **[HOST]** Inicie o plugin cliente DVC:
   ```powershell
   Start-Process "$env:LOCALAPPDATA\RDP-Bridge\rdp-simple-plugin-client-csharp.exe" -WindowStyle Hidden
   ```
3. **[HOST]** Conecte (ou reconecte) o `mstsc.exe` — isso carrega o plugin na sessão.
4. **[VM]** Dentro da sessão RDP, reinicie o servidor DVC:
   ```powershell
   Stop-Process -Name rdp-simple-plugin-server-csharp -Force -ErrorAction SilentlyContinue
   Start-Sleep 1
   Start-Process <diretorio-na-vm>\rdp-simple-plugin-server-csharp.exe
   ```
   Saída esperada: `[SimpleServer] Channel opened successfully`.
5. O servidor MCP reconecta automaticamente na próxima chamada de tool.

</details>

---

## Procedimento de atualização

1. Obtenha os binários novos: `.\scripts\build.ps1` ou baixe o Release novo.
2. Mate o plugin cliente DVC no host.
3. Copie o exe novo do servidor para a VM e reinicie-o dentro da sessão RDP. Mantenha o seu
   `worker-config.json` existente — o que vem no `rdp-bridge-vm.zip` é um exemplo.
4. Inicie o plugin cliente DVC no host: `.\scripts\install-client.ps1` (ou
   `.\scripts\install-client.ps1 -ClientExe "<pasta-do-download>\rdp-simple-plugin-client-csharp.exe"`
   com o binário do Release).
5. Não é preciso reiniciar o servidor MCP se só o worker/servidor mudou.
