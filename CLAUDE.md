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
            → RDP-Bridge Worker (VM, conta dedicada, menor privilégio)
              → C:\tools\<ferramenta>
```

## Arquivos neste diretório

- `RDP-Bridge-Especificacao-v1.md` — especificação técnica completa (v1.0, 15/12/2026). **Fonte de verdade** — ler antes de implementar qualquer componente.
- `RDP-Bridge — Sprint 1 Preparação e validação da base DVC.md` — planejamento da Sprint 1.

## Status atual

Fase de especificação. Nenhum código implementado ainda. Sprint 1 = validar exemplo Simple .NET do projeto Microsoft sem modificações.

## Componentes a implementar (sobre o exemplo Microsoft)

| Componente | Stack | Localização |
|---|---|---|
| RDP-Bridge Core | .NET 8 | host + VM |
| RDP-Bridge Worker | .NET 8 | VM |
| RDP-Bridge MCP Server | .NET 8 (ou Python) | host |
| IPC local (Named Pipe) | .NET 8 | host |
| Integração DVC | C#/.NET 8 sobre o exemplo Microsoft | host + VM |

## Ferramentas MCP expostas

`rdp_execute`, `rdp_inventory`, `rdp_task_status`, `rdp_cancel`, `rdp_upload`, `rdp_download`, `rdp_status`.

## Protocolo

JSON UTF-8 com envelope versionado (`protocol_version`, `message_type`, `request_id`, `operation`, `created_at`, `payload`). Framing e fragmentação obrigatórios — não tratar DVC como TCP.

## Regras de implementação

1. Sempre ler `RDP-Bridge-Especificacao-v1.md` antes de propor ou implementar qualquer componente.
2. Confirmar interfaces COM, contratos e ciclo de vida no código-fonte do projeto Microsoft antes de assumir assinaturas.
3. Worker: identidade dedicada, menor privilégio, sem execução como `SYSTEM`.
4. Validação de caminhos: `Path.GetFullPath` + verificação de prefixo canônico — comparação textual simples não é suficiente.
5. IPC (Named Pipe): ACL explícita, limite de tamanho, timeout, sem TCP.
6. `rdp_execute` prefere `ProcessStartInfo.ArgumentList` — sem concatenação de linha de comando, sem `cmd.exe /c` como padrão.
7. Logs não devem armazenar tokens/segredos; retenção de stdout/stderr configurável.
8. Projeto de referência: <https://github.com/microsoft/rdp-dvc-plugin-samples> — clonar localmente antes de editar.

## Fluxo de trabalho com o usuário

- Implementar em sprints; não iniciar próxima sprint sem revisão da anterior.
- Propor e confirmar design antes de codificar componentes não-triviais.
- Sprint 1 objetivo: compilar o exemplo Simple .NET sem modificações e confirmar transporte DVC funcionando.
