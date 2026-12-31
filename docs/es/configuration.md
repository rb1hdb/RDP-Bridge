<div align="right">
  <a href="../configuration.md">🇺🇸 English</a> &nbsp;|&nbsp;
  <a href="../pt/configuration.md">🇧🇷 Português</a> &nbsp;|&nbsp;
  <a href="configuration.md">🇪🇸 Español</a>
</div>

# RDP-Bridge — Referencia de configuración e inicialización

## Cómo se conectan los componentes

RDP-Bridge tiene cinco componentes que deben iniciarse en un orden específico. Entender sus
relaciones explica por qué importa el orden y qué hacer cuando algo falla.

```
┌─────────────────────────────────────────────────────────────────────┐
│  HOST (Windows 11)                                                  │
│                                                                     │
│  Claude Code  ──stdio──▶  MCP Server  ──Named Pipe──▶  DVC Client   │
│                           (always on)   \\.\pipe\RDPBridge  Plugin  │
│                                                          │          │
│                                               RDP DVC Channel       │
└──────────────────────────────────────────────────│──────────────────┘
                                                   │  (mstsc.exe session)
┌──────────────────────────────────────────────────│──────────────────┐
│  VM (Windows Server)                             │                  │
│                                                  ▼                  │
│                   DVC Server + RDP-Bridge Worker                    │
│           (one process: executes tools, file transfers)             │
└─────────────────────────────────────────────────────────────────────┘
```

El **MCP Server** corre en el host como proceso hijo de Claude Code (transporte stdio). Se
conecta al Named Pipe bajo demanda — no necesita conexión persistente.

El **DVC Client Plugin** es un COM LocalServer registrado en el registro del host. Cuando
`mstsc.exe` se conecta a una sesión, activa el plugin vía COM, lo que abre el Dynamic Virtual
Channel (`dvc::sample::simpleplugin`) y arranca el servidor de Named Pipe.

El **DVC Server + Worker** corren en un único proceso dentro de la sesión RDP en la VM. El
Worker lee el `worker-config.json` de su propio directorio al iniciar y lo usa para toda la
validación de rutas y todos los límites de recursos.

---

## Secuencia de inicialización (el orden es obligatorio)

El canal DVC solo puede abrirse cuando **ambos lados están listos al mismo tiempo**. No seguir
este orden produce el error 31 (`WTSVirtualChannelOpenEx failed: 31`).

```
Paso 1 ── HOST ──  Registre el DVC Client Plugin (una vez, sobrevive a reinicios)
Paso 2 ── HOST ──  Conecte mstsc.exe a la VM
              └──▶ mstsc activa el DVC Client Plugin vía COM
                   el plugin abre el servidor de Named Pipe en el lado del host
Paso 3 ── VM ───  Inicie el DVC Server dentro de la sesión RDP
              └──▶ el canal DVC queda establecido
                   el Worker empieza a aceptar solicitudes
Paso 4 ── HOST ──  (el MCP Server arranca automáticamente cuando Claude Code lo carga)
Paso 5 ──VERIF── rdp_status() → { "channel_open": true }
```

**Por qué el Paso 3 debe venir después del Paso 2:**
El DVC Server llama a `WTSVirtualChannelOpenEx` para abrir el canal en el lado de la VM. Esa
llamada solo tiene éxito después de que el lado del cliente (mstsc + plugin) ya haya registrado
el canal. Si el servidor arranca antes de que el cliente esté activo, la llamada devuelve el
error 31 y el servidor sale. Reconecte mstsc para corregirlo.

**El Paso 1 solo necesita ocurrir una vez.** El registro sobrevive a reinicios. Tras la primera
instalación, la secuencia es siempre Pasos 2 → 3 → verificar.

---

## Paso 1 — Registrar el DVC Client Plugin (solo la primera instalación)

El plugin es un COM LocalServer. mstsc.exe lo encuentra vía el registro y lo activa en el
momento de la conexión.

```powershell
# Desde la raíz del repositorio en el host:
.\scripts\install-client.ps1
```

Qué hace:
1. Copia `vm-share\client-trim\rdp-simple-plugin-client-csharp.exe` a
   `%LOCALAPPDATA%\RDP-Bridge\`
2. Ejecuta `rdp-simple-plugin-client-csharp.exe /register` — escribe la entrada del COM
   LocalServer bajo `HKCU\SOFTWARE\Classes\CLSID\{d9b80669-c06a-4bd1-9cb1-3b7168c9e3a3}`
3. Añade una entrada de inicio para que el proceso se relance automáticamente tras un reinicio
   del host

Para registrarlo para toda la máquina (todos los usuarios, requiere admin):
```powershell
.\scripts\install-client.ps1 -Machine
```

Para desinstalar:
```powershell
.\scripts\uninstall-client.ps1
```

---

## Paso 2 — Conectar mstsc.exe

Abra una sesión RDP estándar a la VM. No hacen falta flags especiales más allá de las que su
archivo `.rdp` ya tenga.

Cuando mstsc se conecta, lee el registro, encuentra el CLSID del plugin y activa nuestro COM
LocalServer. El proceso del plugin abre `\\.\pipe\RDPBridge` y espera al DVC Server del lado de
la VM. Iniciado en una ventana visible, informa cada uno de estos pasos:

![Plugin cliente DVC en el host: listener creado, canal conectado, servidor de Named Pipe arrancado](../images/host-client-plugin.png)

**Tras una desconexión/reconexión** el plugin se reactiva automáticamente. No se necesita acción
en el lado del host salvo que el proceso del plugin haya sido muerto — en ese caso ejecute
`.\scripts\install-client.ps1` de nuevo o inicie el exe manualmente.

---

## Paso 3 — Iniciar el DVC Server dentro de la sesión RDP

Dentro de la sesión RDP en la VM, ejecute (desde el directorio de instalación, p. ej.
`C:\RDP-Bridge`):

```
<directorio-del-servidor>\rdp-simple-plugin-server-csharp.exe
```

Salida esperada:

```
RDP DVC Simple Plugin Server (C#)
This application must run inside an RDP session.

Using WTS API mode (default)
[SimpleServer] Starting SimpleServer (PID=XXXX)
[SimpleServer] Mode: WTS API
[SimpleServer] Opening channel 'dvc::sample::simpleplugin'...
[SimpleServer] Channel opened successfully
[SimpleServer] Entering WTS API mode (Ctrl+C to exit)...
```

![Servidor DVC en ejecución dentro de la sesión RDP en la VM, terminando en "Channel opened successfully"](../images/vm-server-channel-open.png)

Si ve `WTSVirtualChannelOpenEx failed: 31`, el plugin cliente no está activo — vuelva al Paso 2
(reconecte mstsc.exe) e inténtelo de nuevo.

El servidor **debe ejecutarse dentro de la sesión RDP**, no como un Servicio de Windows ni en
la Session 0. Para mantenerlo en ejecución tras cerrar el terminal, use una tarea programada
disparada al iniciar sesión:

```powershell
# Ejecute dentro de la sesión RDP en la VM
schtasks /Create /TN "RDP-Bridge-Server" /TR "<directorio-del-servidor>\rdp-simple-plugin-server-csharp.exe" /SC ONLOGON /RL HIGHEST /F
```

---

## worker-config.json — referencia completa

Coloque este archivo junto al `rdp-simple-plugin-server-csharp.exe` en la VM. El servidor lo
carga al iniciar; si el archivo no está, valen los valores predeterminados integrados. El
archivo admite comentarios de línea con `//`.

Vea `config/worker.example.json` para una plantilla lista para editar.

### `allowed_directories` (lista de strings, necesario para ejecutar herramientas)

Directorios desde los que se pueden **ejecutar** (`rdp_execute`) o **descargar**
(`rdp_download`) herramientas. Los subdirectorios no se incluyen automáticamente — añádalos
explícitamente si hace falta.

```json
"allowed_directories": [
  "C:\\MyTools\\bin",
  "C:\\Windows\\System32"
]
```

La validación de rutas usa resolución física (`GetFinalPathNameByHandle`) — symlinks y
junctions que escapen de estos directorios se rechazan.

### `allowed_upload_directories` (lista de strings, necesario para cargas)

Directorios donde el host puede **cargar** archivos (`rdp_upload`). Estos directorios también
se aceptan como origen de `rdp_download`. Manténgalos separados de `allowed_directories` para
evitar que una carga sobrescriba ejecutables de confianza.

```json
"allowed_upload_directories": [
  "C:\\MyTools\\workspace",
  "C:\\MyTools\\scripts"
]
```

### `working_directory` (string, predeterminado: primera entrada de `allowed_directories`)

Directorio de trabajo predeterminado para la ejecución de herramientas. Puede sobrescribirse
por llamada.

```json
"working_directory": "C:\\MyTools\\bin"
```

### `max_file_size_bytes` (entero, predeterminado: `10485760` — 10 MB)

Tamaño máximo de una sola carga o descarga. El techo estricto del protocolo es 16 MB
(`MaxMessageBytes` en `ProtocolConstants.cs`) — no lo exceda.

```json
"max_file_size_bytes": 10485760
```

### `default_timeout_seconds` (entero, predeterminado: `300`)

Timeout aplicado a `rdp_execute` cuando el llamador no especifica uno.

### `max_timeout_seconds` (entero, predeterminado: `1800`)

Techo estricto del timeout que el llamador puede pedir. Las peticiones por encima se limitan.

### `capture_stdout` / `capture_stderr` (booleano, predeterminado: `true`)

Si se recoge el stdout/stderr de las ejecuciones. Póngalo en `false` para herramientas que
producen una salida muy grande que no necesita.

### `max_output_bytes` (entero, predeterminado: `10485760` — 10 MB)

Máximo combinado de stdout+stderr por tarea. La salida que exceda este límite se trunca
(`truncated: true` en la respuesta).

### `scan_depth` (entero, predeterminado: `2`)

Cuántos niveles de directorio recorre `rdp_inventory` dentro de cada `allowed_directory`.

---

## Actualizar worker-config.json sin recompilar

1. Edite la config localmente.
2. Cárguela a un directorio de carga en la VM:
   ```
   rdp_upload("<ruta-local>\\worker-config.json", "<directorio-de-carga>")
   ```
3. Cópiela junto al exe del servidor:
   ```
   rdp_execute("powershell", ["-NonInteractive", "-Command",
     "Copy-Item '<directorio-de-carga>\\worker-config.json' '<directorio-del-servidor>\\worker-config.json' -Force"])
   ```
4. Reinicie el servidor dentro de la sesión RDP (el reinicio vía rdp_execute mata el canal
   antes de que pueda responder — hágalo manualmente o vía tarea programada).
5. Verifique: `rdp_status()` → `{ "channel_open": true }`

---

## Referencia de reconexión / reinicio

| Situación | Acción |
|---|---|
| mstsc se desconectó y reconectó | Inicie el DVC Server en la sesión de la VM (Paso 3) |
| El DVC Server se cayó | Inícielo de nuevo en la sesión de la VM |
| Plugin cliente muerto en el host | Ejecute `.\scripts\install-client.ps1` o inicie el exe manualmente |
| `pipe_unavailable` en cualquier tool | El plugin cliente no está en ejecución — vea arriba |
| `channel_open: false` en `rdp_status` | El DVC Server no está en ejecución en la sesión de la VM |
| Error 31 en el servidor de la VM | El plugin cliente no está activo — reconecte mstsc primero |
| Tools MCP ausentes en Claude Code | Reinicie Claude Code (la lista de tools se fija al inicio de la sesión) |
