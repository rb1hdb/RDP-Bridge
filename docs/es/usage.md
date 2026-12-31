<div align="right">
  <a href="../usage.md">🇺🇸 English</a> &nbsp;|&nbsp;
  <a href="../pt/usage.md">🇧🇷 Português</a> &nbsp;|&nbsp;
  <a href="usage.md">🇪🇸 Español</a>
</div>

# RDP-Bridge — Guía de uso

## Envío de archivos a la VM

### Carga a un directorio de carga permitido (simple)

Si el destino está listado en `allowed_upload_directories` en `worker-config.json`:

```
rdp_upload("<ruta-local>", "<directorio-de-carga-remoto>", "<nombre-del-archivo>")
```

### Carga a un directorio de herramientas (dos pasos)

`allowed_directories` (ejecución de herramientas) y `allowed_upload_directories` (cargas) están
separados a propósito — esto evita que una carga sustituya silenciosamente ejecutables de
confianza. Para desplegar un binario nuevo en un directorio de ejecución, cárguelo primero al
workspace y muévalo después con `rdp_execute`:

```
rdp_upload("<ruta-local>/<tool.exe>", "<directorio-de-carga>")

rdp_execute("powershell", ["-NonInteractive", "-Command",
  "Move-Item '<directorio-de-carga>\\<tool.exe>' '<directorio-de-herramientas>\\' -Force"])
```

Sustituya `<directorio-de-carga>` y `<directorio-de-herramientas>` por las rutas configuradas en
`worker-config.json`.

---

## Descarga de archivos desde la VM

```
rdp_download("<ruta-remota>", "<directorio-local>", "<nombre-del-archivo>")
```

La ruta de origen debe estar bajo `allowed_directories` o `allowed_upload_directories`.

---

## Actualización de worker-config.json

Para añadir un directorio, cambiar un timeout o ajustar límites de tamaño sin recompilar:

1. Edite el `worker-config.json` localmente (use `config/worker.example.json` como referencia).
2. Cárguelo al workspace:
   ```
   rdp_upload("worker-config.json", "<directorio-de-carga>", "worker-config.json")
   ```
3. Muévalo junto al exe del servidor:
   ```
   rdp_execute("powershell", ["-NonInteractive", "-Command",
     "Copy-Item '<directorio-de-carga>\\worker-config.json' '<directorio-del-servidor>\\worker-config.json' -Force"])
   ```
4. Reinicie el servidor:
   ```
   rdp_execute("powershell", ["-NonInteractive", "-Command",
     "Stop-Process -Name rdp-simple-plugin-server-csharp -Force -ErrorAction SilentlyContinue; Start-Sleep 1; Start-Process '<directorio-del-servidor>\\rdp-simple-plugin-server-csharp.exe' -NoNewWindow"])
   ```
5. Verifique: `rdp_status()` → `{ "channel_open": true }`

---

## Listado de herramientas disponibles

```
rdp_inventory()
```

Devuelve todos los ejecutables encontrados en `allowed_directories` hasta `scan_depth` niveles
de profundidad.

---

## Ejecución de una herramienta

```
rdp_execute("<nombre-o-ruta-del-ejecutable>", ["arg1", "arg2"])
```

- Pase el nombre del ejecutable (p. ej. `"python"`) si está en `allowed_directories`; el worker
  lo resuelve contra cada directorio permitido, en orden.
- Pase la ruta completa para ejecutables fuera del camino de búsqueda.
- Use `timeout_seconds` para sobrescribir el timeout predeterminado en herramientas lentas.

`rdp_execute` es síncrono: solo devuelve cuando el proceso termina o cuando se agota
`timeout_seconds`, y el servidor de la VM atiende una solicitud a la vez. Un comando lento,
por lo tanto, bloquea todas las demás llamadas `rdp_*` hasta terminar — y un cliente MCP puede
abandonar la llamada mucho antes de `timeout_seconds`. Elija un `timeout_seconds` que el cliente
pueda esperar. Para trabajos largos, lance la herramienta desacoplada (por ejemplo con
`Start-Process` de PowerShell), con la salida escrita en un archivo en un directorio que
`rdp_download` pueda leer, y recupere el archivo después.

La respuesta incluye el `task_id` de la ejecución. `rdp_task_status` devuelve el estado
registrado de esa tarea (se conserva 30 minutos); `rdp_cancel` solo solicita la cancelación y no
puede interrumpir una tarea que sigue en ejecución.

### Interpretación del resultado

`rdp_execute` devuelve `status` más `exit_code`, `stdout`, `stderr` y `duration_ms`. El status
indica lo que el puente pudo hacer — nunca deriva del exit code:

| `status` | Significado | `exit_code` |
|---|---|---|
| `completed` | El proceso corrió hasta su terminación por sí mismo | El exit code del propio programa, cero o no |
| `timed_out` | El worker lo mató al vencer el plazo | -1 |
| `cancelled` | El worker lo mató a petición de `rdp_cancel` | -1 |
| `error` | Nada se ejecutó (fallo de validación o de arranque) | — vea `error_code` |

`completed` **no** significa que el comando tuviera éxito. Juzgue el resultado por `exit_code` y
por `stderr`: para la mayoría de las herramientas, el éxito es `completed` con `exit_code: 0`,
pero algunas usan códigos distintos de cero como resultados ordinarios (`robocopy`, `findstr`).
La descripción de la tool lo dice — así se avisa a los clientes MCP en cada llamada.

### Lo que el servidor de la VM registra

La ventana del servidor en la VM registra cada solicitud que atiende: la línea de comando
ejecutada, el exit code, cuánto tardó y si agotó el plazo. Es el primer lugar donde mirar cuando
una llamada no devuelve lo esperado — la línea `exec=` muestra lo que realmente corrió, y la
línea `done` muestra `exit=` y `timedOut=`.

![Log del servidor DVC en la VM: cada solicitud con línea de comando, exit code, duración y flag timedOut — incluyendo un exit distinto de cero reportado como finalización normal y un ping muerto al vencer el plazo](../images/vm-server-execution-log.png)

En la captura, `exit=3` se registra como una finalización ordinaria (`timedOut=False`), y el
`ping` muerto al vencer el plazo aparece como `exit=-1 timedOut=True`.

---

## Límites de tamaño de archivo

El tamaño máximo predeterminado para carga y descarga es **10 MB**. Para archivos más grandes,
aumente `max_file_size_bytes` en `worker-config.json` (note también el techo del protocolo:
`MaxMessageBytes` = 16 MB en `ProtocolConstants.cs`).
