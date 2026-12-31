<div align="right">
  <a href="../troubleshooting.md">🇺🇸 English</a> &nbsp;|&nbsp;
  <a href="../pt/troubleshooting.md">🇧🇷 Português</a> &nbsp;|&nbsp;
  <a href="troubleshooting.md">🇪🇸 Español</a>
</div>

# RDP-Bridge — Solución de problemas

## `rdp_status` devuelve `channel_open: false`

**Causa:** El canal DVC no está establecido.

**Compruebe:**
1. ¿El plugin cliente DVC está en ejecución en el host?
   ```powershell
   Get-Process rdp-simple-plugin-client-csharp -ErrorAction SilentlyContinue
   ```
2. ¿El servidor DVC está en ejecución dentro de la sesión RDP en la VM?
3. ¿La sesión de `mstsc.exe` está activa (no desconectada)?

**Corrección:** Asegúrese de que el servidor esté en ejecución en la sesión de la VM y, después,
reinicie el plugin cliente en el host. Si la sesión se desconectó y reconectó, haga ambas cosas.

---

## `WTSVirtualChannelOpenEx failed: 31` en el servidor de la VM

**Causa:** Error 31 (`ERROR_GEN_FAILURE`) — el registro del canal DVC en el lado del cliente
(mstsc.exe / host) no está listo cuando el servidor intenta abrirlo.

**Corrección:** Desconecte y reconecte la sesión de `mstsc.exe`. El plugin cliente debe estar en
ejecución **antes** de que el servidor intente abrir el canal.

---

## Tools MCP no disponibles en la sesión de Claude Code

**Causa:** El servidor MCP no pudo iniciarse cuando comenzó la sesión — por ejemplo, la sesión
empezó mientras `build.ps1` lo recompilaba. La lista de tools se fija al iniciar la sesión y no
se recupera dentro de ella.

**Corrección:** Reinicie Claude Code para empezar una sesión nueva. (Un servidor muerto a mitad
de sesión es otro caso: si vuelve en la siguiente llamada depende del cliente MCP. Si las tools
`rdp_*` siguen no disponibles, reinicie el cliente.)

---

## Error `pipe_unavailable` en cualquier tool MCP

**Causa:** El Named Pipe `\\.\pipe\RDPBridge` no está abierto — el plugin cliente DVC no está
en ejecución.

**Corrección:** Inicie el ejecutable del plugin cliente DVC en el host (vea la
[guía de instalación](installation.md), paso 2).

---

## `rdp_status` funciona, pero todas las demás llamadas agotan el tiempo

**Causa:** El servidor de la VM atiende una solicitud a la vez. Un `rdp_execute` anterior sigue
en ejecución — un cliente que abandonó un comando largo no lo detiene — y toda llamada enviada
mientras tanto espera en la cola. La ventana del servidor en la VM lo muestra como una línea
`[Executor] exec=` sin la línea `done` correspondiente.

**Corrección:** El comando termina cuando acaba o cuando su `timeout_seconds` (300 s por
defecto) se agota; las llamadas en cola se responden después en orden. Para detenerlo de
inmediato, reinicie el servidor dentro de la sesión RDP (esto mata el comando en ejecución).
Elija un `timeout_seconds` que el cliente pueda esperar — vea [usage.md](usage.md),
"Ejecución de una herramienta".

---

## `rdp_execute` devuelve `completed` con un `exit_code` distinto de cero

**Causa:** Nada falla en el puente. `completed` significa que el proceso corrió hasta su
terminación; el exit code es el resultado del propio programa (argumentos que faltan,
credenciales inválidas, ...).

**Corrección:** Lea `stderr` (y `stdout`). Para la mayoría de las herramientas, el éxito es
`completed` con `exit_code: 0`. Vea [usage.md](usage.md), "Interpretación del resultado".

---

## `rdp_execute` devuelve `{"status":"failed","error_code":null,"error_message":null}`

**Causa:** El servidor MCP y el Worker están ambos en el build antiguo, que convertía un exit
code distinto de cero en `failed` y luego descartaba el exit code y la salida.

**Corrección:** Recompile el host (`.\scripts\build.ps1`) y redespliegue el servidor de la VM.
Hasta entonces, termine el comando con `; exit 0` e imprima el `$LASTEXITCODE` para ver el
resultado real.

---

## `rdp_execute` devuelve `timed_out`

**Causa:** La herramienta corrió más de `timeout_seconds` (300 s por defecto).

**Corrección:**
- Pase un `timeout_seconds` mayor (hasta `max_timeout_seconds`, 1800 s por defecto).
- Si se espera que la herramienta tarde, aumente `max_timeout_seconds` en `worker-config.json`.

---

## `path_denied` en `rdp_execute`

**Causa:** La ruta del ejecutable resuelve fuera de `allowed_directories`.

**Corrección:** Añada el directorio a `allowed_directories` en el `worker-config.json` de la VM
y reinicie el servidor.

---

## `path_denied` en `rdp_upload`

**Causa:** El directorio de destino no está en `allowed_upload_directories`.

**Corrección:** Añada el directorio a `allowed_upload_directories` en el `worker-config.json`
de la VM y reinicie el servidor.

---

## `hash_mismatch` en `rdp_upload`

**Causa:** El archivo se corrompió en tránsito o el SHA-256 indicado es incorrecto.

**Corrección:** Repita la carga. Si el error persiste, compruebe el espacio en disco de la VM.

---

## `file_too_large` en `rdp_upload` o `rdp_download`

**Causa:** El archivo excede `max_file_size_bytes` (10 MB por defecto).

**Corrección:** Aumente `max_file_size_bytes` en el `worker-config.json` de la VM (note también
el techo del protocolo: `MaxMessageBytes` = 16 MB en `ProtocolConstants.cs`).

---

## El stdout está truncado (`truncated: true`)

**Causa:** La salida de la herramienta excedió `max_output_bytes` (10 MB por defecto).

**Corrección:**
- Aumente `max_output_bytes` en `worker-config.json` y reinicie el servidor.
- O redirija la salida de la herramienta a un archivo en la VM y use `rdp_download` para
  recuperarlo.

---

## El servidor MCP no aparece tras `claude mcp add`

**Corrección:**
```bash
claude mcp list          # comprueba que el registro exista
claude mcp remove rdp-bridge
claude mcp add rdp-bridge \
    dotnet run --project "C:\ruta\a\rdp-bridge\src\rdp-bridge-mcp" --no-build -c Release \
    -s user
```

Después reinicie Claude Code.
