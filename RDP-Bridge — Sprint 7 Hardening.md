# RDP-Bridge — Sprint 7: Hardening

**Versão:** 1.0  
**Status:** Planejamento  
**Data:** 15/12/2026

---

## 1. Objetivo

Reduzir a superfície de ataque do RDP-Bridge: criar conta de serviço dedicada para o Worker com menor privilégio, aplicar ACL explícita no Named Pipe restrita a essa conta, e produzir documentação de segurança.

Ao final desta sprint, o Worker não executa mais como o usuário RDP interativo, o Named Pipe rejeita conexões de processos locais não autorizados, e o modelo de ameaças está documentado.

## 2. Critério de entrada

Sprint 6 aceita: instalação reproduzível, configuração via arquivo externo, `CLAUDE.md` atualizado.

## 3. Escopo

### 3.1 Incluído

- Conta de serviço dedicada para o Worker na VM (menor privilégio, não `SYSTEM`).
- Permissões mínimas da conta de serviço em `C:\AIRedTeam\Tools`, `C:\AIRedTeam\Workspace`, `C:\AIRedTeam\RDP-Bridge`.
- ACL explícita no Named Pipe `\\.\pipe\RDPBridge`: acesso restrito ao usuário do processo MCP Server (host).
- Atualização de `install-worker.ps1` para criar e configurar a conta de serviço.
- Atualização de `install-client.ps1` para aplicar ACL ao pipe.
- Revisão final de segurança: logs, retenção de stdout/stderr, caminhos, argumentos.
- `docs/security.md`: modelo de ameaças, decisões e limitações de segurança.

### 3.2 Não incluído

- Elevação automática de privilégios.
- Suporte a múltiplos usuários concorrentes no Named Pipe.
- Integração com Active Directory ou políticas de grupo.

## 4. Tarefas

### 4.1 Conta de serviço na VM

- [ ] Criar conta local `rdpbridge-worker` na VM com senha aleatória, sem login interativo, sem direitos de administrador.
- [ ] Conceder acesso de leitura/execução em `C:\AIRedTeam\Tools` e `C:\Windows\System32` (AllowedDirectories).
- [ ] Conceder acesso de leitura/escrita em `C:\AIRedTeam\Workspace` (AllowedUploadDirectories).
- [ ] Conceder acesso de leitura ao diretório de binários `C:\AIRedTeam\RDP-Bridge`.
- [ ] Configurar o Worker para ser executado como `rdpbridge-worker` (tarefa agendada com `RunAs`, ou serviço do Windows).
- [ ] Verificar com `rdp_execute whoami.exe` que o resultado é `rdpbridge-worker`, não o usuário RDP.

### 4.2 ACL do Named Pipe

- [ ] Em `RdpPlugin.cs` (DVC client plugin): adicionar `PipeSecurity` ao `NamedPipeServerStream` restringindo acesso ao SID do usuário atual (processo MCP Server).
- [ ] Testar que outro processo local não consegue abrir o pipe.
- [ ] Documentar que a ACL atual (baseada em usuário, não em conta de serviço) é suficiente para o modelo de ameaça desta versão.
- [ ] Atualizar `install-client.ps1` para verificar e documentar a ACL aplicada.

### 4.3 Atualização dos scripts de instalação

- [ ] `install-worker.ps1`: adicionar criação de `rdpbridge-worker`, configuração de permissões e execução como essa conta.
- [ ] `uninstall-worker.ps1`: remover conta e permissões.
- [ ] Testar sequência completa em ambiente limpo.

### 4.4 Revisão final de segurança

- [ ] Verificar que logs do Worker não registram stdout/stderr integral por padrão (configurável).
- [ ] Verificar que argumentos de `rdp_execute` não são concatenados em linha de comando.
- [ ] Verificar que caminhos com junctions e symbolic links são canonicalizados (`PathValidator`).
- [ ] Verificar que `AllowedUploadDirectories` não inclui diretórios de ferramentas ou sistema.
- [ ] Verificar que o campo `sha256_hex` em uploads é verificado antes de renomear o arquivo temporário.
- [ ] Revisar tratamento de erros: nenhuma resposta de sucesso sem confirmação real.

### 4.5 Documentação de segurança (`docs/security.md`)

- [ ] Modelo de ameaças: o que o RDP-Bridge protege e contra o quê.
- [ ] Identidade e privilégios: conta de serviço, permissões no sistema de arquivos.
- [ ] IPC: Named Pipe, ACL, proteção contra clientes locais não autorizados.
- [ ] Protocolo: correlação por `request_id`, validação de envelope.
- [ ] Transferências: verificação de hash, destinos autorizados, limites de tamanho.
- [ ] Logs: o que é registrado, o que é omitido, política de retenção.
- [ ] Limitações conhecidas e riscos residuais.

## 5. Critério de aceite

- `rdp_execute whoami.exe` retorna `rdpbridge-worker`, não o usuário RDP interativo.
- Named Pipe rejeita conexão de processo local com identidade diferente do MCP Server.
- Logs do Worker não contêm stdout/stderr por padrão; campo configurável funciona.
- Scripts de instalação criam e configuram a conta de serviço sem passos manuais.
- `docs/security.md` cobre modelo de ameaças e decisões de projeto.
- Revisão final de segurança sem achados críticos abertos.

## 6. Riscos

| Risco / incerteza | Tratamento |
|---|---|
| Conta de serviço sem permissões suficientes para alguma ferramenta | Documentar; a conta é de menor privilégio por design — ferramentas que precisam de mais privilégio devem ser avaliadas individualmente |
| ACL baseada em usuário insuficiente se o host for multiusuário | Documentar como limitação; multiusuário fora do escopo da versão 1 |
| Tarefa agendada com `RunAs` exige senha armazenada | Avaliar alternativa de serviço do Windows com `LogOnAsService`; documentar escolha |
| Conta de serviço bloqueada por política do laboratório | Verificar políticas antes de implementar; documentar requisito |

## 7. Saídas desta sprint

- Worker executando como conta dedicada `rdpbridge-worker`.
- Named Pipe com ACL explícita.
- Scripts de instalação atualizados.
- `docs/security.md` completo.
- RDP-Bridge v1.0 com hardening aplicado.
