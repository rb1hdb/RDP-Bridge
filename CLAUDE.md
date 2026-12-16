# RDP-Bridge

## Objetivo

Permitir que o Claude Code (host Windows 11) solicite execução de ferramentas instaladas em uma VM Windows Server através da sessão `mstsc.exe` já estabelecida, sem SSH e sem TCP adicional entre host e VM.

Transporte: **RDP Dynamic Virtual Channel (DVC)** — projeto de referência `microsoft/rdp-dvc-plugin-samples`, exemplo Simple .NET.

## Arquitetura (5 componentes)

```
Claude Code
  → RDP-Bridge MCP Server (host, processo local)
    → Named Pipe \\.\pipe\RDPBridge
      → DVC Client Plugin (carregado pelo mstsc.exe)
        → DVC — sessão RDP existente
          → DVC Server (VM)
            → RDP-Bridge Worker (VM)
              → C:\AIRedTeam\Tools\<ferramenta>
```

## Arquivos neste diretório

- `docs/project/RDP-Bridge-Especificacao-v1.md` — especificação técnica completa (v1.0, 15/12/2026). **Fonte de verdade** — ler antes de implementar qualquer componente.
- `docs/project/Sprint-N-*.md` — planejamento de cada sprint.
- `docs/installation.md`, `docs/troubleshooting.md` — guias operacionais.
- `config/worker.example.json` — configuração de referência do Worker.

## Status atual

**Sprint 5 aceita (15/12/2026).** Todas as ferramentas MCP funcionando end-to-end.

| Sprint | Status |
|---|---|
| 1 — Base DVC | ✅ Aceita |
| 2 — Protocolo e DVC | ✅ Aceita |
| 3 — Worker | ✅ Aceita |
| 4 — MCP e IPC | ✅ Aceita |
| 5 — Transferência (upload/download) | ✅ Aceita |
| 6 — Instalação e configuração | Planejamento |
| 7 — Hardening | Planejamento |

## Ambiente

- **Host:** Windows 11, `C:\Users\renat\Desktop\CAIRPT-AS\RDP-Bridge\`, branch `master`
- **VM:** Windows Server, servidor em `C:\AIRedTeam\RDP-Bridge\rdp-simple-plugin-server-csharp.exe`
- **Drive V:** `subst V: C:\Users\renat\Desktop\CAIRPT-AS\RDP-Bridge\vm-share` (não persiste reboot)
- **Default.rdp:** `drivestoredirect:s:V:` — mstsc sobrescreve no disconnect; reconfigurar antes de reconectar
- **MCP registrado:** `claude mcp add rdp-bridge -s user` — usa `dotnet run --no-build -c Release`

## Componentes implementados

| Componente | Stack | Localização |
|---|---|---|
| Protocolo (FrameCodec, fragmentação) | .NET 8 | `src\rdp-bridge-protocol\` |
| Worker (PathValidator, ProcessExecutor, ToolInventory, TaskManager, FileTransferHandler) | .NET 8 | `src\rdp-bridge-worker\` |
| MCP Server | .NET 8 (ModelContextProtocol 2.4.1) | `src\rdp-bridge-mcp\` |
| DVC Client Plugin (Named Pipe server) | .NET 8 | `rdp-dvc-plugin-samples\Simple\dotnet\rdp-simple-plugin-client\` |
| DVC Server | .NET 8 | `rdp-dvc-plugin-samples\Simple\dotnet\rdp-simple-plugin-server\` |

## Ferramentas MCP expostas

`rdp_execute`, `rdp_inventory`, `rdp_task_status`, `rdp_cancel`, `rdp_upload`, `rdp_download`, `rdp_status`.

## Configuração do Worker

- `AllowedDirectories`: `C:\AIRedTeam\Tools`, `C:\Windows\System32`
- `AllowedUploadDirectories`: `C:\AIRedTeam\Workspace`
- `MaxFileSizeBytes`: 10 MB
- Download aceita arquivos de `AllowedDirectories` **e** `AllowedUploadDirectories`

## Protocolo

JSON UTF-8 com envelope versionado (`protocol_version`, `message_type`, `request_id`, `operation`, `created_at`, `payload`). Framing e fragmentação obrigatórios — não tratar DVC como TCP.

## Regras de implementação

1. Sempre ler `docs/project/RDP-Bridge-Especificacao-v1.md` antes de propor ou implementar qualquer componente.
2. Confirmar interfaces COM, contratos e ciclo de vida no código-fonte do projeto Microsoft antes de assumir assinaturas.
3. Worker: identidade dedicada, menor privilégio, sem execução como `SYSTEM` (Sprint 7).
4. Validação de caminhos: `Path.GetFullPath` + verificação de prefixo canônico — comparação textual simples não é suficiente.
5. IPC (Named Pipe): ACL explícita (Sprint 7), limite de tamanho, timeout, sem TCP.
6. `rdp_execute` prefere `ProcessStartInfo.ArgumentList` — sem concatenação de linha de comando, sem `cmd.exe /c` como padrão.
7. Logs não devem armazenar tokens/segredos; retenção de stdout/stderr configurável.
8. Projeto de referência: <https://github.com/microsoft/rdp-dvc-plugin-samples> — clonar localmente antes de editar.

## Fluxo de trabalho com o usuário

- Implementar em sprints; não iniciar próxima sprint sem revisão da anterior.
- Propor e confirmar design antes de codificar componentes não-triviais.
- Rebuild do servidor VM: `dotnet publish rdp-dvc-plugin-samples\Simple\dotnet\rdp-simple-plugin-server\... -c Release -r win-x64 --self-contained true /p:PublishSingleFile=true -o vm-share\server-trim`
- Reinício do cliente: matar processo + `Start-Process vm-share\client-trim\rdp-simple-plugin-client-csharp.exe`
- Erro 31 no servidor (`WTSVirtualChannelOpenEx failed: 31`): cliente não conectado — reconectar `mstsc.exe`
