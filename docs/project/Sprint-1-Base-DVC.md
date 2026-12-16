# RDP-Bridge — Sprint 1: Preparação e validação da base DVC

**Versão:** 1.0  
**Status:** Planejamento  
**Data:** 15/12/2026

---

## 1. Objetivo

Preparar a base técnica do RDP-Bridge e validar o RDP Dynamic Virtual Channel (DVC) entre o host Windows 11 e a VM Windows Server Standard, compilando e executando o exemplo **Simple .NET** do projeto Microsoft sem modificações.

A demonstração funcional pretendida é a troca de mensagens pelo canal DVC — um ping/echo entre host e VM — comprovando o transporte antes de qualquer código RDP-Bridge ser escrito.

> **Escopo:** esta sprint cobre exclusivamente a validação do transporte DVC com o exemplo Microsoft original. Nenhum código RDP-Bridge é implementado aqui.

## 2. Critério de entrada

Primeira sprint — sem dependência de sprint anterior. Requer apenas ambiente disponível (host, VM e sessão RDP estabelecível).

## 3. Ambiente-alvo

| Item | Definição |
|---|---|
| Host | Windows 11 x64 |
| Cliente RDP | `mstsc.exe` |
| Transporte | RDP Dynamic Virtual Channel (DVC) |
| Projeto de referência | Microsoft RDP DVC Plugin Samples — Simple .NET |
| Runtime | .NET 8 |
| VM | Windows Server Standard |
| Diretório de ferramentas na VM | `C:\tools` |
| Agente | Claude Code |
| Integração do agente | MCP Server local no host (sprints futuras) |

## 4. Separação entre a base existente e o código a desenvolver

O exemplo Microsoft fornece a base de comunicação DVC. Não deve ser tratado como executor remoto nem como MCP Server.

### 4.1 Componentes do exemplo Microsoft

A estrutura Simple .NET contém três projetos principais:

| Projeto | Responsabilidade |
|---|---|
| `rdp-simple-plugin-protocol` | Definições do protocolo compartilhado |
| `rdp-simple-plugin-client` | Plugin COM LocalServer do lado cliente (host) |
| `rdp-simple-plugin-server` | Aplicação servidora executada na VM |

O canal utilizado pelo exemplo é `dvc::sample::simpleplugin`.

A implementação do servidor contempla dois modos de I/O: WTS síncrono e File Handle assíncrono. As interfaces e detalhes devem ser confirmados diretamente nos fontes da versão obtida.

### 4.2 Componentes adicionais do RDP-Bridge (sprints futuras)

| Componente | Responsabilidade | Sprint |
|---|---|---|
| RDP-Bridge Core | Mensagens, IDs de requisição, estados, limites e controle de tarefas | 2 |
| RDP-Bridge Worker | Recepção e execução de operações autorizadas na VM | 3 |
| RDP-Bridge MCP | Exposição das operações ao Claude Code | 4 |
| IPC local | Comunicação entre MCP Server e cliente DVC por Named Pipes | 4 |
| Integração DVC | Adaptação dos projetos Microsoft para o protocolo RDP-Bridge | 2–4 |

## 5. Tarefas

### 5.1 Levantamento do ambiente

- [ ] Confirmar versão exata do Windows 11 no host.
- [ ] Confirmar versão exata do Windows Server na VM.
- [ ] Confirmar versão do .NET 8 instalada nos dois lados.
- [ ] Confirmar que a sessão RDP pode ser estabelecida entre host e VM.
- [ ] Verificar se políticas de grupo ou de firewall restringem canais DVC customizados.
- [ ] Verificar disponibilidade de `dotnet build` ou Visual Studio no host.

### 5.2 Obtenção e compilação no host

```powershell
git clone https://github.com/microsoft/rdp-dvc-plugin-samples.git

cd rdp-dvc-plugin-samples\Simple\dotnet

dotnet --info

.\build.ps1 -Configuration Release -Platform x64
```

Verificar:

- [ ] Build conclui sem erros.
- [ ] `rdp-simple-plugin-client.dll` gerado em `Release\x64` (ou equivalente indicado pelo README).
- [ ] `rdp-simple-plugin-server.exe` gerado.
- [ ] README lido para confirmar pré-requisitos de build.

### 5.3 Exame do código-fonte

Antes de prosseguir, examinar e registrar:

- [ ] Interfaces COM e contratos do plugin cliente.
- [ ] Ciclo de vida do canal (abertura, manutenção, encerramento).
- [ ] Mecanismo de framing e limites de mensagem.
- [ ] Processo de registro e desregistro do plugin.
- [ ] Requisitos de execução no host (privilégios, registro, dependências).
- [ ] Requisitos de execução na VM.
- [ ] Licença e avisos de terceiros.

### 5.4 Registro do plugin cliente no host

Seguir o procedimento documentado no README do projeto:

- [ ] Registrar `rdp-simple-plugin-client` conforme o mecanismo suportado.
- [ ] Verificar log ou saída de registro.
- [ ] Confirmar que `mstsc.exe` carregará o plugin na próxima sessão.

### 5.5 Execução do servidor DVC na VM

Na VM Windows Server:

- [ ] Copiar `rdp-simple-plugin-server.exe` e dependências para a VM.
- [ ] Iniciar o servidor DVC antes de conectar via RDP.
- [ ] Confirmar que o servidor está aguardando a abertura do canal.

### 5.6 Validação do transporte DVC

Com o plugin registrado no host e o servidor em execução na VM:

- [ ] Iniciar sessão RDP com `mstsc.exe`.
- [ ] Verificar no log do servidor que o canal `dvc::sample::simpleplugin` foi aberto.
- [ ] Enviar mensagem de teste do host para a VM.
- [ ] Confirmar recepção e resposta na VM.
- [ ] Confirmar recepção da resposta no host.

## 6. Critério de aceite

- Exemplo Microsoft compila sem modificações no host.
- Plugin DVC cliente é carregado pelo `mstsc.exe`.
- Servidor DVC na VM abre o canal correspondente.
- Comunicação bidirecional demonstrada (ping/echo ou equivalente).
- Nenhuma dependência de SSH.
- Nenhuma conexão TCP adicional entre host e VM além da sessão RDP.

## 7. Riscos e pontos a validar

| Risco / incerteza | Tratamento |
|---|---|
| Versão do SDK .NET incompatível com o exemplo | Confirmar antes de compilar; ajustar se necessário |
| Registro do plugin requer privilégio elevado | Executar com elevação e documentar o procedimento |
| Políticas de grupo bloqueiam canais DVC customizados | Verificar com o administrador antes de prosseguir |
| Incompatibilidade entre versões do Windows Server e cliente | Documentar e informar antes de avançar para Sprint 2 |
| README incompleto ou desatualizado | Confirmar no código-fonte; abrir issue no repositório Microsoft se aplicável |

## 8. Saídas desta sprint

- Resultado do build documentado (sucesso ou bloqueio identificado).
- Versões exatas dos componentes registradas.
- Comunicação bidirecional DVC comprovada, ou bloqueios identificados com análise.
- Notas sobre o código Microsoft: interfaces, ciclo de vida, limitações observadas.
- Decisão explícita: avançar para Sprint 2 ou endereçar bloqueios primeiro.
