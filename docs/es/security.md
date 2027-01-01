<div align="right">
  <a href="../security.md">🇺🇸 English</a> &nbsp;|&nbsp;
  <a href="../pt/security.md">🇧🇷 Português</a> &nbsp;|&nbsp;
  <a href="security.md">🇪🇸 Español</a>
</div>

# RDP-Bridge — Seguridad

## Modelo de amenazas

RDP-Bridge asume:

- La **máquina host** (Windows 11) es de confianza y está controlada por el operador.
- La **VM** (Windows Server) es un entorno de pruebas o laboratorio que el operador posee o para
  el que tiene autorización explícita de acceso.
- La **sesión RDP** (`mstsc.exe`) fue establecida legítimamente por el operador.
- Un atacante no tiene sesión interactiva en la máquina host.

El propósito de los controles de seguridad es **limitar el radio de explosión**: incluso si la
capa MCP es abusada (p. ej., por un prompt malicioso o un cliente MCP comprometido), el Worker
en la VM no debe permitir acceso más allá del alcance configurado explícitamente.

RDP-Bridge **no** está diseñado para defenderse de un host totalmente comprometido.

---

## Identidad y privilegios

### Estado actual (v1.0.0)

El Worker se ejecuta como el usuario RDP interactivo. Esta es una limitación intencional,
documentada más abajo.

### Planificado (v1.3.0 — sin fecha)

- Se creará una cuenta local dedicada `rdpbridge-worker` en la VM con privilegios mínimos
  (sin admin, sin derecho de inicio de sesión interactivo).
- El proceso del Worker correrá bajo esta cuenta.
- `rdp_execute whoami.exe` debe devolver `rdpbridge-worker`, no el usuario de la sesión RDP.

---

## IPC — Named Pipe (`\\.\pipe\RDPBridge`)

### Estado actual (v1.0.0)

El Named Pipe se crea sin `PipeSecurity` explícito. Cualquier proceso local del host puede
conectar.

### Planificado (v1.3.0 — sin fecha)

- Un `PipeSecurity` explícito restringirá las conexiones al SID del proceso del MCP Server.
- Los demás procesos locales serán rechazados.
- Un primer intento de `PipeSecurity` explícito rompió el canal DVC (`E_FAIL` en el plugin
  cliente) y fue revertido, así que este punto necesita otro enfoque.

---

## Validación de rutas

El Worker valida todas las rutas antes de ejecutar o acceder a archivos:

- `Path.GetFullPath` resuelve rutas canónicas, eliminando el traversal con `..`.
- La ruta resuelta se comprueba contra cada entrada de `allowed_directories` /
  `allowed_upload_directories` mediante comparación de prefijo en la forma canónica.
- `GetFinalPathNameByHandle` resuelve symlinks y junctions antes de la comprobación de prefijo,
  impidiendo el escape vía reparse points.

Una ruta que no resuelva a un prefijo dentro de la lista permitida se rechaza con error; no hay
fallback ni coincidencia parcial.

---

## Ejecución de procesos

- Todos los procesos se lanzan vía `ProcessStartInfo.ArgumentList` — los argumentos se pasan
  como lista, nunca concatenados en una línea de comando.
- `cmd.exe /c` nunca se usa como wrapper predeterminado.
- El directorio de trabajo viene de `worker-config.json → working_directory`; por defecto es la
  primera entrada de `allowed_directories`.

---

## Transferencia de archivos

Flujo de carga:

1. El nombre del archivo se comprueba por separadores de ruta (`/`, `\`) y secuencias de
   traversal antes de cualquier escritura en disco.
2. Los bytes se escriben en un archivo temporal (sufijo `.tmp`).
3. Se calcula el digest SHA-256 de los bytes recibidos y se compara con el digest enviado por
   el host.
4. Solo si los digests coinciden, el archivo temporal se renombra atómicamente al destino final.
5. Si no coinciden, el archivo temporal se elimina y se devuelve un error; no queda ningún
   archivo parcial.

Flujo de descarga:

1. La ruta solicitada se valida contra `allowed_directories` y `allowed_upload_directories`.
2. El archivo se lee y se fragmenta; el SHA-256 del contenido completo va incluido en el marco
   final de respuesta.
3. El host verifica el digest tras el reassembly.

---

## Logs

- Por defecto, `capture_stdout` y `capture_stderr` son `true`; la salida se devuelve al llamador
  MCP y no se persiste en disco.
- Ningún token, clave de API o secreto queda registrado por el Worker o el MCP Server.
- Desactivar `capture_stdout` / `capture_stderr` en `worker-config.json` impide que la salida
  llegue al llamador MCP.

---

## Protocolo

- Cada mensaje lleva los campos `protocol_version`, `message_type`, `request_id`, `operation` y
  `created_at`.
- Las respuestas se correlacionan con las solicitudes por `request_id`; los IDs que no
  coinciden se descartan.
- Los mensajes fragmentados se reensamblan antes del despacho; un marco con un índice de
  fragmento inesperado se rechaza.

---

## Limitaciones conocidas y riesgos residuales

| Riesgo | Severidad | Mitigación / Estado |
|---|---|---|
| El Worker corre como el usuario RDP interactivo | Alta | Planificado — cuenta dedicada en v1.3.0 (sin fecha) |
| Named Pipe sin ACL | Media | Planificado — ACL del pipe en v1.3.0 (sin fecha) |
| Sin rate limiting en `rdp_execute` | Baja | Fuera del alcance de la v1 |
| Sin log de auditoría de los comandos ejecutados | Baja | stdout/stderr devueltos al llamador; log de auditoría persistente fuera del alcance de la v1 |

---

## Soporte de seguridad

RDP-Bridge no ofrece soporte de seguridad y no acepta reportes de vulnerabilidades. Vea
[SECURITY.md](../../.github/SECURITY.md) para la política y la alternativa de fork.
