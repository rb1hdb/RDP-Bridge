# RDP-Bridge — Sprint 5: Transferência e robustez

**Versão:** 1.0  
**Status:** Planejamento  
**Data:** 15/12/2026

---

## 1. Objetivo

Implementar as ferramentas de transferência de arquivos (`rdp_upload`, `rdp_download`), adicionar adaptadores de script, e validar o comportamento do sistema sob condições adversas: desconexão, saídas grandes e concorrência. Executar o benchmark de desempenho e revisar permissões e logs.

Ao final desta sprint, os testes de integração completos devem estar concluídos e as limitações documentadas.

## 2. Critério de entrada

Sprint 4 aceita: Claude Code chama ferramentas MCP e recebe resultados da VM via DVC.

## 3. Escopo

### 3.1 Incluído

- Ferramenta `rdp_upload` (host → VM).
- Ferramenta `rdp_download` (VM → host).
- Verificação de integridade por hash (SHA-256).
- Adaptadores de script: `.ps1`, `.bat`, `.cmd`, `.py`.
- Testes de saídas grandes com fragmentação.
- Testes de desconexão RDP durante operação.
- Testes de concorrência.
- Benchmark de desempenho.
- Revisão de permissões e logs.

### 3.2 Não incluído

- Scripts de instalação e documentação final (Sprint 6).

## 4. Tarefas

### 4.1 Ferramenta `rdp_upload`

- [ ] Receber: caminho local, diretório remoto de destino.
- [ ] Validar destino: deve estar em diretório autorizado na VM.
- [ ] Validar nome do arquivo (sem traversal, sem caracteres inválidos).
- [ ] Implementar limite de tamanho configurável.
- [ ] Gravar em caminho temporário na VM; renomear após conclusão.
- [ ] Calcular e verificar hash SHA-256 ao final.
- [ ] Retornar: caminho remoto, tamanho, hash.

### 4.2 Ferramenta `rdp_download`

- [ ] Receber: caminho remoto, diretório local de destino.
- [ ] Validar origem: deve estar em diretório autorizado na VM.
- [ ] Validar destino local.
- [ ] Implementar limite de tamanho configurável.
- [ ] Calcular e verificar hash SHA-256.
- [ ] Retornar: caminho local, tamanho, hash.

### 4.3 Adaptadores de script

- [ ] Implementar adaptador para `.ps1` (caminho explícito para `powershell.exe` ou `pwsh.exe`).
- [ ] Implementar adaptador para `.bat` / `.cmd` (caminho explícito para `cmd.exe`).
- [ ] Implementar adaptador para `.py` (caminho explícito para `python.exe`).
- [ ] Garantir que nenhum adaptador concatene linha de comando de forma insegura.
- [ ] Testar cada adaptador com script de teste.

### 4.4 Testes de robustez

- [ ] Teste: saída volumosa — processo que gera 50 MB de saída (fragmentação, backpressure, truncamento com flag `truncated`).
- [ ] Teste: processo de duração conhecida — validar que timeout ocorre no tempo configurado.
- [ ] Teste: desconexão RDP durante `rdp_execute` em andamento — Worker deve detectar e registrar; host não deve reportar false success.
- [ ] Teste: desconexão RDP durante `rdp_upload` — transferência deve ser abortada limpa.
- [ ] Teste: reconexão após desconexão — estado de tarefas anteriores retornado como `unknown`.
- [ ] Teste: múltiplas execuções concorrentes — verificar filas e estabilidade.
- [ ] Teste: upload com hash incorreto no destino — deve ser detectado.
- [ ] Teste: download de arquivo que não existe — deve retornar erro.

### 4.5 Benchmark

Executar os seguintes testes e registrar métricas:

| Teste | Objetivo |
|---|---|
| Ping/echo | Medir latência de ida e volta |
| `hostname` | Medir execução simples |
| `whoami` | Verificar identidade efetiva |
| Inventário de `C:\tools` | Medir tempo de descoberta |
| Saída volumosa controlada | Validar fragmentação e throughput |
| Processo de duração conhecida | Validar precisão do timeout |
| Cancelamento | Validar tempo de encerramento |
| Desconexão e reconexão RDP | Validar detecção e tempo de recuperação |
| Upload/download | Validar throughput e verificação de hash |
| Execuções concorrentes | Avaliar filas e estabilidade |

Métricas a registrar: latência média, p50, p95, duração total, throughput, volume de saída, taxa de falhas, tempo de reconexão. Separar tempo de transporte DVC, inicialização de processo e execução remota.

### 4.6 Revisão de segurança

- [ ] Revisar ACL do Named Pipe.
- [ ] Revisar permissões da conta de serviço Worker.
- [ ] Verificar que logs não contêm tokens, senhas ou dados sensíveis.
- [ ] Revisar política de retenção de stdout/stderr.
- [ ] Verificar que caminhos com junctions e symbolic links são canonicalizados.
- [ ] Revisar tratamento de argumentos das ferramentas (sem concatenação de shell).

## 5. Critério de aceite

- `rdp_upload` e `rdp_download` funcionam com verificação de hash.
- Desconexão RDP durante operação não resulta em false success.
- Saídas grandes são tratadas com fragmentação e truncamento configurável.
- Benchmark completo com métricas registradas.
- Revisão de permissões e logs concluída sem achados críticos abertos.
- Adaptadores de script funcionam para `.ps1`, `.bat` e `.py`.
- Limitações conhecidas documentadas.

## 6. Riscos

| Risco / incerteza | Tratamento |
|---|---|
| Transferência de arquivos grandes lenta demais pelo DVC | Medir e documentar; considerar limitação da versão 1 |
| Estado de tarefas após reconexão ambíguo | Definir política explícita: retornar `unknown` para tarefas sem confirmação |
| Adaptadores de script introduzem vetores de injeção de argumento | Revisar cada adaptador com exemplos de argumentos adversariais |
| Backpressure insuficiente para saídas de 50 MB | Ajustar limite e implementar truncamento com sinalização |

## 7. Saídas desta sprint

- `rdp_upload` e `rdp_download` implementados e testados.
- Adaptadores de script implementados e testados.
- Resultados completos do benchmark.
- Relatório de revisão de segurança.
- Lista de limitações conhecidas.
- Decisão explícita: avançar para Sprint 6 ou endereçar problemas críticos.
