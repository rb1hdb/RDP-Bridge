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

> Execute ferramentas em uma VM Windows Server através de uma sessão `mstsc.exe` já estabelecida — sem SSH, sem portas TCP extras.

O RDP-Bridge expõe um servidor [Model Context Protocol](https://modelcontextprotocol.io) que permite ao Claude Code executar comandos, transferir arquivos e consultar o inventário de ferramentas em uma VM remota, usando o **RDP Dynamic Virtual Channel** como único transporte.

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
C:\AIRedTeam\Tools\<ferramenta>
```

## Ferramentas MCP

| Ferramenta | Descrição |
|---|---|
| `rdp_status` | Verifica o status do canal DVC e do worker |
| `rdp_execute` | Executa uma ferramenta na VM (stdout, stderr, exit code) |
| `rdp_inventory` | Lista os executáveis disponíveis nos diretórios autorizados |
| `rdp_task_status` | Consulta o estado de uma tarefa em execução ou concluída |
| `rdp_cancel` | Cancela uma tarefa em execução |
| `rdp_upload` | Envia um arquivo do host para a VM (verificação SHA-256) |
| `rdp_download` | Baixa um arquivo da VM para o host (verificação SHA-256) |

## Requisitos

| Componente | Requisito |
|---|---|
| OS do host | Windows 11 x64 |
| OS da VM | Windows Server (qualquer edição com RDP) |
| Runtime | .NET 8 SDK (host e VM) |
| Cliente RDP | `mstsc.exe` com sessão ativa para a VM |

## Início rápido

### 1 — Build

```powershell
# MCP Server (host)
dotnet build src/rdp-bridge-mcp -c Release

# DVC Server (VM) — binário único, self-contained
dotnet publish rdp-dvc-plugin-samples/Simple/dotnet/rdp-simple-plugin-server `
    -c Release -r win-x64 --self-contained true /p:PublishSingleFile=true `
    -o vm-share/server-trim
```

### 2 — Deploy do servidor na VM

Copie `vm-share/server-trim/rdp-simple-plugin-server-csharp.exe` para a VM e execute-o
**dentro da sessão RDP** (deve rodar na sessão, não como serviço em segundo plano fora dela).

```
C:\AIRedTeam\RDP-Bridge\rdp-simple-plugin-server-csharp.exe
```

Crie o diretório de workspace se não existir:

```
mkdir C:\AIRedTeam\Workspace
```

### 3 — Build e execução do plugin DVC cliente (host)

```powershell
dotnet publish rdp-dvc-plugin-samples/Simple/dotnet/rdp-simple-plugin-client `
    -c Release -r win-x64 --self-contained true /p:PublishSingleFile=true `
    -o vm-share/client-trim

Start-Process vm-share/client-trim/rdp-simple-plugin-client-csharp.exe
```

O processo cliente deve estar em execução enquanto o `mstsc.exe` tiver uma sessão ativa.
Se reiniciar o `mstsc.exe`, reinicie também o processo cliente.

### 4 — Registrar o MCP no Claude Code

```bash
claude mcp add rdp-bridge \
    dotnet run --project src/rdp-bridge-mcp --no-build -c Release \
    -s user
```

### 5 — Verificar

No Claude Code (ou em qualquer host MCP):

```
rdp_status()  →  { "channel_open": true, "channel_id": 1 }
```

Se `channel_open` for `false`, o canal DVC não está estabelecido — reconecte o `mstsc.exe`.

## Configuração

Copie `config/worker.example.json` para o diretório do servidor na VM e renomeie para
`worker-config.json`. O servidor carrega o arquivo na inicialização; se ausente, usa os
valores padrão embutidos.

Campos principais:

| Campo | Padrão | Descrição |
|---|---|---|
| `allowed_directories` | `C:\AIRedTeam\Tools`, `C:\Windows\System32` | Diretórios de onde ferramentas podem ser executadas ou baixadas |
| `allowed_upload_directories` | `C:\AIRedTeam\Workspace` | Diretórios onde uploads são aceitos |
| `max_file_size_bytes` | 10 485 760 (10 MB) | Tamanho máximo de arquivo para upload/download |
| `default_timeout_seconds` | 300 | Timeout padrão de execução |
| `max_timeout_seconds` | 1800 | Limite máximo de timeout |
| `max_output_bytes` | 10 485 760 | Máximo de stdout+stderr por tarefa |

## Segurança

- O worker valida todos os caminhos com resolução física (`GetFinalPathNameByHandle`) para prevenir escapes via symlink/junction.
- Nomes de arquivo em uploads são verificados para separadores de caminho e sequências de traversal antes da escrita.
- Arquivos são gravados em caminho temporário e renomeados atomicamente somente após verificação SHA-256.
- ACL do Named Pipe e conta de worker dedicada com menor privilégio estão planejados para a Sprint 7.

## Documentação

- [Guia de instalação](docs/installation.md)
- [Troubleshooting](docs/troubleshooting.md)
- [Especificação técnica](docs/project/RDP-Bridge-Especificacao-v1.md)
- [Planejamento das sprints](docs/project/)

## Licença

Este projeto está licenciado sob a **Licença MIT** — veja [LICENSE](LICENSE).

Avisos de terceiros (Microsoft `rdp-dvc-plugin-samples`, MIT): [LICENSES/](LICENSES/).
