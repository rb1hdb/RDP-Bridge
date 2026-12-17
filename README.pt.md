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

> Execute ferramentas em um Windows Server através de uma sessão `mstsc.exe` já estabelecida — sem SSH, sem portas TCP extras.

O RDP-Bridge expõe um servidor [Model Context Protocol](https://modelcontextprotocol.io) que permite ao Claude Code executar comandos, transferir arquivos e consultar o inventário de ferramentas em um Windows Server remoto, usando o **RDP Dynamic Virtual Channel** como único transporte.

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

Copie `vm-share/server-trim/rdp-simple-plugin-server-csharp.exe` para qualquer diretório
na VM e execute-o **dentro da sessão RDP** (deve rodar na sessão, não como serviço fora dela).

```powershell
Start-Process <vm-install-dir>\rdp-simple-plugin-server-csharp.exe -NoNewWindow
```

Ou manualmente, após copiar o exe (duplo clique no Explorer dentro da sessão RDP):

```
<vm-install-dir>\rdp-simple-plugin-server-csharp.exe
```

Coloque um `worker-config.json` ao lado do exe para configurar diretórios autorizados,
timeouts e limites de tamanho. Veja `config/worker.example.json` para todas as opções.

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
- ACL do Named Pipe e conta de worker dedicada com menor privilégio estão planejados para a v1.0.

Veja [`docs/security.md`](docs/security.md) para o threat model completo, controles implementados e limitações conhecidas.
Para reportar uma vulnerabilidade, consulte [`SECURITY.md`](.github/SECURITY.md).

## Documentação

- [Guia de instalação](docs/installation.md)
- [Referência de configuração e inicialização](docs/configuration.md)
- [Guia de uso](docs/usage.md)
- [Troubleshooting](docs/troubleshooting.md)
- [Segurança](docs/security.md)

## Manutenção

Este projeto é mantido para um caso de uso específico e não está ativamente buscando contribuições externas. Sinta-se livre para fazer um fork e adaptá-lo às suas necessidades.

## Licença

Este projeto está licenciado sob a **Licença MIT** — veja [LICENSE](LICENSE).

Avisos de terceiros (Microsoft `rdp-dvc-plugin-samples`, MIT): [LICENSES/](LICENSES/).
