<div align="right">
  <a href="../installation.md">🇺🇸 English</a> &nbsp;|&nbsp;
  <a href="../pt/installation.md">🇧🇷 Português</a> &nbsp;|&nbsp;
  <a href="installation.md">🇪🇸 Español</a>
</div>

# RDP-Bridge — Guía de instalación

## Requisitos previos

### Host (Windows 11)
- Windows 11 x64
- PowerShell 5.1+ (incluido en Windows 11 — sin instalación adicional)
- Para compilar desde el código fuente: SDK de .NET 10 (`winget install Microsoft.DotNet.SDK.10`).
  Los binarios precompilados de la página de [Releases](https://github.com/rb1hdb/rdp-bridge/releases/latest)
  no necesitan .NET.
- `mstsc.exe` (incluido en Windows — sin instalación adicional)
- Un cliente MCP (Claude Code o cualquier otro)

### VM (Windows Server)
- Windows Server con RDP habilitado y accesible desde el host
- Nada que instalar: el servidor se distribuye como un ejecutable único y autocontenido

---

## 1 — Obtener los binarios

**Desde el Release (sin SDK).** Descargue `rdp-bridge-vm.zip` (servidor de la VM),
`rdp-simple-plugin-client-csharp.exe` (plugin del host) y `rdp-bridge-mcp.exe` (servidor MCP del
host) del [último Release](https://github.com/rb1hdb/rdp-bridge/releases/latest). Los pasos
siguientes indican a dónde va cada uno. Los ejecutables no están firmados digitalmente:
SmartScreen de Windows puede avisar la primera vez que se ejecute uno desde una copia descargada
— elija **Más información → Ejecutar de todas formas**. El archivo `SHA256SUMS.txt` adjunto al
release contiene los resúmenes de los tres.

**Desde el código fuente**, en el host:

```powershell
.\scripts\build.ps1
```

O manualmente:

```powershell
# Servidor MCP
dotnet build src/rdp-bridge-mcp -c Release

# Servidor DVC (binario de la VM — archivo único, autocontenido)
dotnet publish rdp-dvc-plugin-samples/Simple/dotnet/rdp-simple-plugin-server `
    -c Release -r win-x64 --self-contained true /p:PublishSingleFile=true `
    -o vm-share/server-trim

# Plugin cliente DVC (binario del host — archivo único, autocontenido)
dotnet publish rdp-dvc-plugin-samples/Simple/dotnet/rdp-simple-plugin-client `
    -c Release -r win-x64 --self-contained true /p:PublishSingleFile=true `
    -o vm-share/client-trim
```

### Config del worker (recomendado)

El script de build copia automáticamente su config local a
`vm-share/server-trim/worker-config.json` si `config/worker-config.local.json` existe. **Este
paso es muy recomendable** — sin él, el worker solo permite `C:\Windows\System32`, de modo que
`rdp_inventory` devuelve cientos de binarios del sistema y sus propias herramientas quedan
inaccesibles.

```powershell
Copy-Item config\worker.example.json config\worker-config.local.json
# Edite config\worker-config.local.json: sustituya C:\YourTools por las rutas reales de sus herramientas
.\scripts\build.ps1   # lo copia a vm-share\server-trim\worker-config.json
```

El servidor carga el `worker-config.json` de su propio directorio al iniciar; si el archivo no
está, usa los valores predeterminados integrados (solo `C:\Windows\System32` queda accesible).

---

## 2 — Instalar el plugin cliente DVC (host)

```powershell
# Compilación local
.\scripts\install-client.ps1

# Binario del Release
.\scripts\install-client.ps1 -ClientExe "<carpeta-de-descarga>\rdp-simple-plugin-client-csharp.exe"
```

Esto registra el COM LocalServer, lo añade al inicio y lo arranca en segundo plano, sin ventana.
Debe estar en ejecución siempre que la sesión RDP esté activa.

O manualmente:

```powershell
# Registrar
vm-share\client-trim\rdp-simple-plugin-client-csharp.exe /register

# Iniciar (oculto — sin ventana de terminal)
Start-Process vm-share\client-trim\rdp-simple-plugin-client-csharp.exe -WindowStyle Hidden
```

Cuando se inicia en una ventana visible, el plugin informa de lo que hace — listener creado,
canal conectado, servidor de Named Pipe arrancado:

![Plugin cliente DVC en el host: listener creado, canal conectado, servidor de Named Pipe arrancado](../images/host-client-plugin.png)

---

## 3 — Conectar mstsc.exe a la VM (host)

Abra `mstsc.exe` y conéctese a la VM. Esto carga el plugin cliente DVC automáticamente en la
sesión RDP vía COM — no hace falta reiniciar el plugin por separado.

---

## 4 — Desplegar el servidor en la VM

Solo el servidor va a la VM; el plugin cliente y el servidor MCP se quedan en el host.

- **Compilación local:** copie el directorio `vm-share/server-trim/` completo a la VM — contiene
  el exe del servidor y su `worker-config.json` (si lo creó).
- **Release:** extraiga `rdp-bridge-vm.zip` en el directorio de instalación de la VM
  (p. ej. `C:\RDP-Bridge\`). El archivo incluye `worker-config.example.json`: renómbrelo a
  `worker-config.json` y ajuste las rutas. **¿Está actualizando?** Copie solo el exe nuevo del
  servidor y conserve su `worker-config.json` existente — el que trae el archivo es un ejemplo.

La forma más sencilla de copiar es con la ventana del Explorer del RDP o el portapapeles RDP.

Dentro de la sesión RDP en la VM, inicie el servidor:

```powershell
Start-Process C:\RDP-Bridge\rdp-simple-plugin-server-csharp.exe
```

Añada `-NoNewWindow` para mantener la salida en la ventana actual en lugar de abrir una nueva.
También puede hacer doble clic en el exe desde el Explorer dentro de la sesión RDP.

El servidor **debe ejecutarse dentro de la sesión RDP** — usa `WTSVirtualChannelOpenEx`, que
requiere contexto de sesión.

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

Si en cambio ve `Opening channel...` sin más salida, `mstsc.exe` aún no está conectado —
reconecte e inténtelo de nuevo.

---

## 5 — Registrar el servidor MCP

**Claude Code — compilación local:**

```bash
claude mcp add rdp-bridge \
    dotnet run --project "C:\ruta\a\rdp-bridge\src\rdp-bridge-mcp" --no-build -c Release \
    -s user
```

Use la ruta absoluta de su clon: el servidor se inicia desde el directorio de trabajo del
cliente MCP, así que una ruta relativa en `--project` no se resolvería.

**Claude Code — binario del Release (sin SDK):**

```bash
claude mcp add rdp-bridge "C:\ruta\a\rdp-bridge-mcp.exe" -s user
```

La opción `-s user` registra el servidor globalmente para su cuenta de usuario.

**Otros clientes MCP** — configúrelos con:

```json
{
  "command": "dotnet",
  "args": ["run", "--project", "C:\\ruta\\a\\rdp-bridge\\src\\rdp-bridge-mcp", "--no-build", "-c", "Release"]
}
```

---

## 6 — Verificar

En cualquier cliente MCP, llame a:

```
rdp_status()
```

Respuesta esperada:

```json
{ "channel_open": true, "channel_id": 1 }
```

Si `channel_open` es `false`, consulte [Solución de problemas](troubleshooting.md).

---

## Procedimiento de reinicio

Si reinicia `mstsc.exe` o la VM, ejecute en el **host**:

```powershell
.\scripts\restart.ps1 -VmInstallDir <directorio-de-instalacion-en-la-vm>
```

El script mata y reinicia el plugin cliente del host, imprime los pasos exactos a completar en
la VM y espera a que el Named Pipe confirme que el canal está arriba.

> **El orden importa:** el plugin cliente del host debe estar en ejecución y `mstsc.exe` debe
> estar conectado *antes* de iniciar el servidor de la VM. Iniciar el servidor primero produce
> `WTSVirtualChannelOpenEx failed: 31` (cliente no conectado).

<details>
<summary>Pasos manuales (sin restart.ps1)</summary>

1. **[HOST]** Mate el plugin cliente DVC:
   ```powershell
   Stop-Process -Name rdp-simple-plugin-client-csharp -Force -ErrorAction SilentlyContinue
   ```
2. **[HOST]** Inicie el plugin cliente DVC:
   ```powershell
   Start-Process "$env:LOCALAPPDATA\RDP-Bridge\rdp-simple-plugin-client-csharp.exe" -WindowStyle Hidden
   ```
3. **[HOST]** Conecte (o reconecte) `mstsc.exe` — esto carga el plugin en la sesión.
4. **[VM]** Dentro de la sesión RDP, reinicie el servidor DVC:
   ```powershell
   Stop-Process -Name rdp-simple-plugin-server-csharp -Force -ErrorAction SilentlyContinue
   Start-Sleep 1
   Start-Process <directorio-en-la-vm>\rdp-simple-plugin-server-csharp.exe
   ```
   Salida esperada: `[SimpleServer] Channel opened successfully`.
5. El servidor MCP se reconecta automáticamente en la siguiente llamada de tool.

</details>

---

## Procedimiento de actualización

1. Obtenga los binarios nuevos: `.\scripts\build.ps1` o descargue el Release nuevo.
2. Mate el plugin cliente DVC en el host.
3. Copie el exe nuevo del servidor a la VM y reinícielo dentro de la sesión RDP. Conserve su
   `worker-config.json` existente — el que trae `rdp-bridge-vm.zip` es un ejemplo.
4. Inicie el plugin cliente DVC en el host: `.\scripts\install-client.ps1` (o
   `.\scripts\install-client.ps1 -ClientExe "<carpeta-de-descarga>\rdp-simple-plugin-client-csharp.exe"`
   con el binario del Release).
5. No hace falta reiniciar el servidor MCP si solo cambió el worker/servidor.
