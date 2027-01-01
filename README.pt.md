<div align="right">
  <a href="README.md">🇺🇸 English</a> &nbsp;|&nbsp;
  <a href="README.pt.md">🇧🇷 Português</a> &nbsp;|&nbsp;
  <a href="README.es.md">🇪🇸 Español</a>
</div>

# RDP-Bridge

[![.NET 8](https://img.shields.io/badge/.NET-8.0-512BD4?logo=dotnet&logoColor=white)](https://dotnet.microsoft.com)
[![Platform](https://img.shields.io/badge/platform-Windows-0078D4?logo=windows&logoColor=white)](https://www.microsoft.com/windows)
[![License: MIT](https://img.shields.io/badge/License-MIT-F7D460.svg)](LICENSE)
[![MCP](https://img.shields.io/badge/MCP-compatible-00A67E?logo=anthropic&logoColor=white)](https://modelcontextprotocol.io)
[![Transport](https://img.shields.io/badge/transport-RDP%20DVC-1E3A5F)](https://github.com/microsoft/rdp-dvc-plugin-samples)
[![Build](https://github.com/rb1hdb/RDP-Bridge/actions/workflows/build.yml/badge.svg)](https://github.com/rb1hdb/RDP-Bridge/actions/workflows/build.yml)
[![Release](https://img.shields.io/github/v/release/rb1hdb/RDP-Bridge)](https://github.com/rb1hdb/RDP-Bridge/releases/latest)

> **Status:** ferramenta de laboratório funcional, em desenvolvimento — hardening de segurança pendente (v1.3.0, sem data). Veja o [ROADMAP.md](ROADMAP.md).

> Execute ferramentas em um Windows Server através de uma sessão `mstsc.exe` já estabelecida — sem SSH, sem portas TCP extras.

O RDP-Bridge expõe um servidor [Model Context Protocol](https://modelcontextprotocol.io) que permite a qualquer cliente MCP executar comandos, transferir arquivos e consultar o inventário de ferramentas em um Windows Server remoto, usando o **RDP Dynamic Virtual Channel** como único transporte.

> **Apenas uso autorizado.** Utilize o RDP-Bridge exclusivamente em sistemas de sua propriedade ou para os quais você tenha permissão escrita explícita para testar. Os autores não se responsabilizam por uso não autorizado ou ilegal.

## Arquitetura

```
Claude Code (host · Windows 11)
  │  stdio
  ▼
RDP-Bridge MCP Server          src/rdp-bridge-mcp/
  │  Named Pipe  \\.\pipe\RDPBridge
  ▼
DVC Client Plugin              rdp-dvc-plugin-samples/Simple/dotnet/rdp-simple-plugin-client/
  │  RDP Dynamic Virtual Channel  (sessão mstsc.exe existente)
  ▼
DVC Server (VM · Windows Server)
  │
  ▼
RDP-Bridge Worker              src/rdp-bridge-worker/
  │
  ▼
<vm-tools-dir>\<ferramenta>
```

## Ferramentas MCP

| Ferramenta | Descrição |
|---|---|
| `rdp_status` | Verifica o status do canal DVC e do worker |
| `rdp_execute` | Executa uma ferramenta na VM (stdout, stderr, exit code) |
| `rdp_inventory` | Lista os executáveis disponíveis nos diretórios autorizados |
| `rdp_task_status` | Obtém o resultado completo de uma tarefa pelo `task_id` (ou o estado em execução) |
| `rdp_cancel` | Solicita o cancelamento de uma tarefa pelo `task_id` |
| `rdp_upload` | Envia um arquivo do host para a VM (verificação SHA-256) |
| `rdp_download` | Baixa um arquivo da VM para o host (verificação SHA-256) |

## Requisitos

| Componente | Requisito |
|---|---|
| SO do host | Windows 11 x64 |
| SO da VM | Windows Server (qualquer edição com RDP) — nada a instalar: o servidor é autocontido |
| Compilar a partir do código-fonte | SDK do .NET 8 no host (os binários pré-compilados do Release não precisam de .NET) |
| PowerShell | 5.1+ (já vem no Windows 11 — sem instalação extra) |
| Cliente RDP | `mstsc.exe` com sessão ativa para a VM |

> O .NET 8 chegou ao fim do suporte da Microsoft em novembro de 2026. Os binários pré-compilados
> embutem esse runtime; a migração para o .NET 10 (v1.2.0) está no [roadmap](ROADMAP.md).

*Testado em um host (Windows 11 x64) e duas VMs Windows Server. Outros ambientes não foram testados.*

## Início rápido

### 1 — Obter o código-fonte e os binários

```powershell
git clone https://github.com/rb1hdb/rdp-bridge.git
cd rdp-bridge
```

**Opção A — baixar os binários pré-compilados (sem precisar do SDK do .NET).** Obtenha
`rdp-simple-plugin-client-csharp.exe`, `rdp-bridge-vm.zip` e `rdp-bridge-mcp.exe` no último
[Release](https://github.com/rb1hdb/rdp-bridge/releases/latest) e guarde-os para os passos 2 e 3.
Os executáveis não têm assinatura digital: o SmartScreen do Windows pode avisar na primeira vez
que um deles for executado a partir de uma cópia baixada — escolha **Mais informações → Executar
assim mesmo**.

**Opção B — compilar a partir do código-fonte (requer o SDK do .NET 8).**

```powershell
.\scripts\build.ps1
```

**Recomendado — configurar o worker antes de compilar:**

```powershell
Copy-Item config\worker.example.json config\worker-config.local.json
# Edite config\worker-config.local.json: troque C:\YourTools pelos caminhos reais das suas ferramentas
.\scripts\build.ps1   # copia automaticamente → vm-share\server-trim\worker-config.json
```

> **Por que isso importa?** Sem config, o worker só permite `C:\Windows\System32`: o
> `rdp_inventory` retorna centenas de binários do sistema e as suas ferramentas ficam
> inacessíveis. Adicione o diretório das suas ferramentas para obter um inventário limpo e útil.

### 2 — Instalar o plugin cliente (host) e fazer o deploy do servidor (VM)

A partir da compilação local:

```powershell
.\scripts\install-client.ps1
```

Com os binários pré-compilados, aponte o script para o plugin baixado:

```powershell
.\scripts\install-client.ps1 -ClientExe "$env:USERPROFILE\Downloads\rdp-simple-plugin-client-csharp.exe"
```

Isso instala e inicia o plugin cliente DVC no **host**. Depois, dentro da sessão RDP,
faça o deploy e inicie o servidor na **VM**. Só o `rdp-bridge-vm.zip` vai para a VM; o plugin
cliente e o servidor MCP ficam no host.

1. Conecte o `mstsc.exe` à VM (carrega o plugin cliente automaticamente ao conectar).
2. Copie o servidor para a VM (ex.: `C:\RDP-Bridge\`) pela área de transferência RDP ou pelo Explorer:
   - **Compilação local:** o diretório `vm-share\server-trim\` inteiro — o exe do servidor e,
     se você o criou, o seu `worker-config.json`.
   - **Release:** extraia `rdp-bridge-vm.zip` — o exe do servidor e
     `worker-config.example.json`. Renomeie o exemplo para `worker-config.json` e ajuste
     os caminhos.
3. Inicie o servidor dentro da sessão RDP:
   ```powershell
   Start-Process C:\RDP-Bridge\rdp-simple-plugin-server-csharp.exe
   ```
   Aguarde `[SimpleServer] Channel opened successfully` na nova janela de console.

![Servidor DVC em execução dentro da sessão RDP na VM, terminando em "Channel opened successfully"](docs/images/vm-server-channel-open.png)

*Saída esperada na VM (no exemplo, instalado em `C:\RDP-Bridge`).*

### 3 — Registrar o servidor MCP

**A partir do código-fonte (requer o SDK do .NET 8):**

```bash
claude mcp add rdp-bridge \
    dotnet run --project "C:\caminho\para\rdp-bridge\src\rdp-bridge-mcp" --no-build -c Release \
    -s user
```

Use o caminho absoluto do seu clone: o servidor é iniciado a partir do diretório de trabalho do
cliente MCP, então um caminho relativo em `--project` não seria resolvido.

**A partir do exe pré-compilado (sem SDK — `rdp-bridge-mcp.exe` dos Releases):**

```bash
claude mcp add rdp-bridge "C:\caminho\para\rdp-bridge-mcp.exe" -s user
```

**Outros clientes MCP** — configure com:

```json
{
  "command": "dotnet",
  "args": ["run", "--project", "C:\\caminho\\para\\rdp-bridge\\src\\rdp-bridge-mcp", "--no-build", "-c", "Release"]
}
```

### 4 — Verificar

Em qualquer cliente MCP:

```
rdp_status()  →  { "channel_open": true, "channel_id": 1 }
```

Se `channel_open` for `false`, o canal DVC não está estabelecido — reconecte o `mstsc.exe`.

## Configuração

Copie `config/worker.example.json` para o diretório do servidor na VM e renomeie para
`worker-config.json`. O servidor carrega o arquivo na inicialização; se ausente, usa os
valores padrão embutidos.

Campos principais:

| Campo | Descrição |
|---|---|
| `allowed_directories` | Diretórios de onde ferramentas podem ser executadas ou baixadas |
| `allowed_upload_directories` | Diretórios onde uploads do host são aceitos |
| `max_file_size_bytes` | Tamanho máximo de arquivo para upload/download (padrão: 10 MB) |
| `default_timeout_seconds` | Timeout padrão de execução (padrão: 300 s) |
| `max_timeout_seconds` | Limite máximo de timeout (padrão: 1800 s) |
| `max_output_bytes` | Máximo de stdout+stderr por tarefa (padrão: 10 MB) |

## Segurança

- O worker valida todos os caminhos com resolução física (`GetFinalPathNameByHandle`) para prevenir escapes via symlink/junction.
- Nomes de arquivo em uploads são verificados para separadores de caminho e sequências de traversal antes da escrita.
- Arquivos são gravados em caminho temporário e renomeados atomicamente somente após verificação SHA-256.
- O Worker roda como o usuário RDP interativo e o Named Pipe do host não tem ACL. Uma conta de
  worker dedicada, com menos privilégios, e uma ACL do pipe estão planejadas para a v1.3.0, ainda
  sem data — veja o [ROADMAP.md](ROADMAP.md).

Veja [`docs/security.md`](docs/security.md) para o threat model completo, controles implementados e limitações conhecidas.
O RDP-Bridge não oferece suporte de segurança — consulte o [`SECURITY.md`](.github/SECURITY.md).

## Documentação

- [Guia de instalação](docs/pt/installation.md)
- [Referência de configuração e inicialização](docs/pt/configuration.md)
- [Guia de uso](docs/pt/usage.md)
- [Troubleshooting](docs/pt/troubleshooting.md)
- [Segurança](docs/pt/security.md)

Os guias também existem em [English](docs/installation.md) e
[Español](docs/es/installation.md) — cada guia tem um seletor de idioma no topo.

## Manutenção

Este projeto é mantido para um caso de uso específico. Issues, pull requests e relatórios de
vulnerabilidade não são triados. Sinta-se à vontade para fazer um fork e adaptá-lo às suas necessidades.

## Licença

Este projeto está licenciado sob a **Licença MIT** — veja [LICENSE](LICENSE).

Avisos de terceiros (Microsoft `rdp-dvc-plugin-samples`, MIT): [LICENSES/](LICENSES/).
