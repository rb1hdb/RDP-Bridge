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

### 1 — Clone

```powershell
git clone https://github.com/rb1hdb/rdp-bridge.git
cd rdp-bridge
```

### 2 — Build

```powershell
.\scripts\build.ps1
```

Este comando compila todos os componentes e prepara `vm-share/server-trim/` (exe do servidor + config).

**Opcional — personalizar a config do worker antes do build:**

```powershell
Copy-Item config\worker.example.json config\worker-config.local.json
# Edite config\worker-config.local.json (defina allowed_directories, etc.)
.\scripts\build.ps1   # copia automaticamente → vm-share\server-trim\worker-config.json
```

Sem config, apenas as ferramentas de `C:\Windows\System32` ficam acessíveis na VM.

### 3 — Instalar o plugin cliente e fazer deploy do servidor na VM

```powershell
.\scripts\install-client.ps1
```

Isso instala e inicia o plugin cliente DVC no **host**. Depois, dentro da sessão RDP,
faça o deploy e inicie o servidor na **VM**:

1. Conecte o `mstsc.exe` à VM (carrega o plugin cliente automaticamente ao conectar).
2. Copie `vm-share\server-trim\` para a VM (ex.: `C:\RDPBridge\`) via área de
   transferência RDP ou Explorer. Contém o exe do servidor e o `worker-config.json`.
3. Inicie o servidor dentro da sessão RDP:
   ```powershell
   Start-Process C:\RDPBridge\rdp-simple-plugin-server-csharp.exe
   ```
   Aguarde `[SimpleServer] Channel opened successfully` na nova janela de console.

### 4 — Registrar o servidor MCP

**Claude Code:**

```bash
claude mcp add rdp-bridge \
    dotnet run --project src/rdp-bridge-mcp --no-build -c Release \
    -s user
```

**Outros clientes MCP** — configure com:

```json
{
  "command": "dotnet",
  "args": ["run", "--project", "src/rdp-bridge-mcp", "--no-build", "-c", "Release"],
  "cwd": "<raiz-do-repo>"
}
```

### 5 — Verificar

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
