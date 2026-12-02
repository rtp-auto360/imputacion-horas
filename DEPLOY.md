# Despliegue de Horas por proyecto

Producción: **https://app3.berocam.com**, en el IIS de la VM Windows de Azure donde ya está IntranetBerocam.
Un único sitio IIS: la API (.NET 9) sirve también el frontend compilado desde `wwwroot`.

## 1. Requisitos en la VM (una sola vez)

- IIS con el **ASP.NET Core 9 Hosting Bundle** instalado (incluye el AspNetCoreModuleV2). Tras instalarlo, `iisreset`.
- DNS de `app3.berocam.com` apuntando a la VM y certificado TLS para ese nombre (o comodín `*.berocam.com`).
- Puerto 443 abierto en el NSG de Azure (si no lo está ya por la Intranet).

## 2. Generar la publicación (en el PC de desarrollo)

```powershell
./tools/publish.ps1
```

El script ejecuta las pruebas, compila el frontend y publica la API en `publish/` (con `wwwroot` dentro).
La publicación **no** incluye `appsettings.Development.json` ni `appsettings.Production.json`.

## 3. Primera instalación

1. **Carpeta del sitio**: copiar el contenido de `publish/` a, por ejemplo, `C:\inetpub\HorasProyecto`.
2. **Carpeta de datos** fuera del sitio (para que los despliegues no la toquen): por ejemplo `D:\Datos\HorasProyecto`.
3. **Configuración**: copiar `appsettings.Production.example.json` como `appsettings.Production.json` en la carpeta del sitio y rellenar:
   - `ConnectionStrings:Horas`: ruta de `horas.db` en la carpeta de datos. La base de datos y su esquema se crean solos al arrancar.
   - `Intranet:FallbackDbPath`: ruta real de `intranet.db` en la VM (la de la Intranet, normalmente `<sitio de la Intranet>\data\intranet.db`). Luego se puede cambiar desde *Configuración* en la propia aplicación.
   - `Jwt:Key`: clave aleatoria propia (no reutilizar la de la Intranet). Para generarla:
     ```powershell
     $b = New-Object byte[] 48; [Security.Cryptography.RandomNumberGenerator]::Create().GetBytes($b); [Convert]::ToBase64String($b)
     ```
   - Borrar la línea `"//"` de comentario si se quiere.
4. **Grupo de aplicaciones** `HorasProyecto`: versión de .NET CLR **Sin código administrado**, canalización **Integrada**.
5. **Sitio** `HorasProyecto`: ruta física la carpeta del sitio, grupo `HorasProyecto`, enlace **https 443** con nombre de host `app3.berocam.com` y su certificado. Opcional: enlace http 80 con redirección a https.
6. **Permisos** para la identidad `IIS AppPool\HorasProyecto`:
   - Lectura y ejecución en la carpeta del sitio.
   - **Modificar** en la carpeta de datos (`D:\Datos\HorasProyecto`).
   - **Modificar en la carpeta que contiene `intranet.db`**. La aplicación solo lee esa base de datos, pero está en modo WAL, y SQLite necesita escribir el archivo `intranet.db-shm` incluso para leer.
   ```powershell
   icacls "C:\inetpub\HorasProyecto" /grant "IIS AppPool\HorasProyecto:(OI)(CI)RX"
   icacls "D:\Datos\HorasProyecto" /grant "IIS AppPool\HorasProyecto:(OI)(CI)M"
   icacls "<carpeta de intranet.db>" /grant "IIS AppPool\HorasProyecto:(OI)(CI)M"
   ```
7. **Microsoft Entra** (registro `376395d7-6644-49d2-976a-4fe827b979d4`) → *Authentication* → plataforma **SPA** → añadir la redirect URI `https://app3.berocam.com`.
8. **Intranet**:
   - Actualizar la aplicación "Imputación horas" (hoy apunta a elpais.com) con la URL `https://app3.berocam.com`, desde la administración de la Intranet o con:
     ```sql
     UPDATE aplicaciones SET url = 'https://app3.berocam.com' WHERE aplicacion = 'Imputación horas';
     ```
   - Asignar los roles `imputacion-horas-admin` (al menos un administrador) e `imputacion-horas-usuario` a quien deba entrar.

## 4. Comprobación

1. `https://app3.berocam.com/health` → `{"status":"ok"}`.
2. Abrir `https://app3.berocam.com`, iniciar sesión con Microsoft y entrar como administrador.
3. *Configuración* → el estado de la base de datos de usuarios debe decir **Conexión correcta**, con el número de usuarios con acceso.
4. En la pantalla de login **no** debe aparecer el bloque "Solo desarrollo".

## 5. Actualizaciones

1. `./tools/publish.ps1` en el PC de desarrollo.
2. En la VM, copia de seguridad de la carpeta de datos (ver punto 6).
3. Parar el sitio, o dejar un `app_offline.htm` en la carpeta del sitio.
4. Copiar el contenido de `publish/` **encima** de la carpeta del sitio, sin borrar `appsettings.Production.json` ni `logs\`.
5. Arrancar el sitio (o quitar `app_offline.htm`). Las migraciones de base de datos se aplican solas al arrancar.

## 6. Copias de seguridad

Toda la información está en la carpeta de datos (`horas.db` y, mientras la aplicación está en marcha, `horas.db-wal` y `horas.db-shm`).
Para una copia consistente, parar el grupo de aplicaciones y copiar los tres archivos, o programar una copia nocturna con el sitio parado.

## 7. Problemas frecuentes

| Síntoma | Causa probable |
|---|---|
| Error 500.30 al arrancar | Falta `Jwt:Key` o tiene menos de 32 caracteres, o no hay permiso de escritura en la carpeta de datos. Activar temporalmente `stdoutLogEnabled="true"` en `web.config` (crear la carpeta `logs`) y mirar el log. |
| Error 500.19 / 500.31 | Falta el Hosting Bundle de .NET 9, o se instaló antes que IIS (reinstalar y `iisreset`). |
| "No se puede acceder a la base de datos de usuarios de la Intranet" | Ruta de `intranet.db` incorrecta, o faltan permisos de Modificar en su carpeta (modo WAL). |
| Login de Microsoft falla con *redirect_uri mismatch* | Falta la redirect URI SPA `https://app3.berocam.com` en Entra. |
| "No tienes permiso para usar Horas por proyecto" | Al usuario le falta el rol `imputacion-horas-*` en la Intranet, o está inactivo. |
