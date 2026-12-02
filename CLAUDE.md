# Horas por proyecto — guía para Claude

Aplicación web de imputación de horas a proyectos (usuarios) con gestión e informes (administradores).
Requisitos completos y plan por fases: [PLAN.md](PLAN.md). Marca las tareas `[x]` en PLAN.md al terminarlas.

**Mantenimiento de este archivo:** cada decisión de diseño, regla de negocio o convención nueva que no sea obvia
leyendo el código se apunta aquí (sección "Decisiones") en la misma sesión en que se toma, con fecha.
Si una decisión cambia, se edita la entrada existente; no se acumulan contradicciones.

## Stack y estructura

- `backend/HorasProyecto.Api` — ASP.NET Core **.NET 9** (requisito explícito, aunque la Intranet usa .NET 10), EF Core + SQLite.
- `frontend` — React 19 + TypeScript + Vite, react-router, MSAL (`@azure/msal-browser`), iconos `lucide-react`, fuente Inter (`@fontsource-variable/inter`).
- Desarrollo: API `http://localhost:5090`, front `http://localhost:5190` (Vite hace proxy de `/api` y `/health`).
- Repositorio: https://github.com/rtp-auto360/imputacion-horas.git (rama `main`).
- Textos de UI, mensajes de error y nombres de dominio en **español**; código (tipos, métodos) puede mezclar nombres de dominio en español.

## Despliegue

- Producción: **https://app3.berocam.com** (raíz de subdominio, sin subruta), en **IIS de una VM Windows de Azure** (el mismo servidor que IntranetBerocam). El PC de desarrollo no tiene IIS. Guía paso a paso: [DEPLOY.md](DEPLOY.md).
- Un único sitio IIS: la API sirve el front compilado desde `wwwroot`. Orden obligatorio en `Program.cs`: `UseDefaultFiles` → `UseStaticFiles` → `UseRouting` → auth → endpoints. Si `UseRouting` no va explícito tras los estáticos, la ruta comodín del SPA se come `/assets/*.js` y la app no carga (lo cubre `SpaHostingTests`).
- Publicar con `tools/publish.ps1` (pruebas + build del front + `dotnet publish` + copia a `wwwroot`). Es framework-dependent: la VM necesita el .NET 9 Hosting Bundle.
- Secretos y rutas de la VM en `appsettings.Production.json` (no versionado ni publicado; plantilla en `appsettings.Production.example.json`): `Jwt:Key`, `Intranet:FallbackDbPath`, `ConnectionStrings:Horas` (apuntando a una carpeta de datos fuera del sitio). `appsettings.Development.json` está excluido de la publicación en el csproj.
- `intranet.db` está en modo **WAL**: la identidad del pool de IIS necesita permiso de Modificar en su carpeta, aunque solo la lea (SQLite escribe `-shm`).
- Pendiente al desplegar: redirect URI SPA `https://app3.berocam.com` en Entra y la URL de "Imputación horas" en la tabla `aplicaciones` de la Intranet (hoy apunta a elpais.com).

## Autenticación y autorización

- Entra ID con registro propio (desde el 2026-12-02; antes se reutilizaba el de la Intranet, `9690d381-…`): ClientId `376395d7-6644-49d2-976a-4fe827b979d4`, tenant `common`. Redirect URIs SPA necesarias: `http://localhost:5190` y la de producción.
- Flujo (igual que IntranetBerocam): el front obtiene un id_token con MSAL → `POST /api/auth/login` → el back lo valida contra las claves de Entra y emite un **JWT propio** (HS256, `Jwt:Key` ≥ 32 caracteres).
- Usuarios y roles se leen de la BD de IntranetBerocam (`intranet.db`) **en solo lectura**:
  `usuarios(usuario_id, usuario = email, nombre, activo)`, `roles_app(rol_app_id, rol)`, `usuarios_rol(usuario_id, rol_app_id)`.
- Acceso solo si el usuario existe, está activo y tiene un rol que empiece por `imputacion-horas`.
  `imputacion-horas-admin` → Admin (prevalece); `imputacion-horas-usuario` → Usuario.
- Los permisos se revalidan contra la Intranet en cada petición (con caché corta en memoria), no solo en el login: quitar el rol en la Intranet corta el acceso en ~1 minuto.
- Ruta de `intranet.db`: valor `IntranetDbPath` de la tabla `configuracion` (editable por admin); si falta o no es válida se usa `Intranet:FallbackDbPath` de appsettings.

## Decisiones

### Dominio (2026-12-01)
- La identidad de un usuario en la BD propia es su **email normalizado** (minúsculas), no el `usuario_id` de la Intranet, para no depender de esos IDs si la BD de la Intranet cambia. Se guarda también el nombre como snapshot.
- Imputación única por (proyecto, usuario, fecha). Horas en múltiplos de 0,5 y > 0. Se guardan como `double` (0,5 es exacto en binario; SQLite no agrega `decimal`).
- `horas_imputadas` = lo que puso el consultor; `horas_rectificadas` = valor vigente. Al crear, ambos iguales.
- **Rectificar** = un admin cambia `horas_rectificadas` de la imputación de otro usuario desde la pantalla de administración. Marca `rectificado_por/en` y la imputación queda **bloqueada** para el consultor. Todos los totales e informes usan `horas_rectificadas`.
- **Impersonación**: el admin actúa *como* el usuario (lee y escribe con sus permisos y restricciones). Se envía en la cabecera `X-Impersonate-User: <email>`; solo la aceptan admins; las escrituras en impersonación cambian imputadas y rectificadas igual que el propio usuario (no cuentan como rectificación). La auditoría guarda el admin real y el usuario impersonado.
- Proyectos imputables por un usuario: sus **personales** + los **generales asignados** a él y solo dentro de `[fecha_desde, fecha_hasta]`.
- Proyecto: código, nombre, **cliente**, **fase**, descripción. Fechas de validez solo en generales. Cliente y fase (añadidos el 2026-12-01 para cuadrar con `datos.xlsx`) son texto libre opcional (≤200) en todos los proyectos; salen en las tablas de proyectos, la vista semanal/mensual y los informes.
- **Código de proyecto** (2026-12-01): alfanumérico `[A-Z0-9]`, máximo 10 caracteres, se guarda en mayúsculas. Obligatorio en generales; opcional en personales (mismo formato si se indica, sin unicidad). Validación centralizada en `Data/ProyectoCodigo.Normalizar`.
- **Unicidad de generales = código + fase** (decisión del 2026-12-01 al importar `datos.xlsx`: P205 tiene 3 fases con fechas y usuarios distintos). Cada código + fase es un proyecto general independiente; "sin fase" cuenta como fase vacía. Lo garantiza el índice de expresión `UX_proyectos_general_codigo_fase` (`codigo, ifnull(fase,'')` filtrado a generales), creado con SQL en la migración `CodigoFaseUnicos`, y `ProyectosService.ComprobarCodigoGeneralUnicoAsync`.
- **Presupuesto** (2026-12-02): horas presupuestadas, solo en generales (`proyectos.presupuesto`, `double`, por defecto 0, entre 0 y 1.000.000, admite decimales). En personales se ignora y queda a 0. Se edita en el formulario de Gestión de proyectos y sale en la tabla de generales. En `ProyectoRequest`, `Presupuesto = null` significa "no tocar": así la importación desde Excel (que no trae esa columna) no lo pisa.
- **Tipo de presupuesto** (2026-12-02): en pantalla se llama "Tipo", pero en el código es `TipoPresupuesto`, para no confundirlo con General/Personal. Valores: C (Presupuesto cerrado), A (anual), S (semanal), M (mensual), en `Data/TiposPresupuesto.cs` y su espejo `frontend/src/lib/tiposPresupuesto.ts`. Solo en generales, por defecto C; en personales es null. Se edita en el formulario de Gestión de proyectos; columna "Tipo" y leyenda sobre la tabla de generales. La importación no lo toca: crea con C y conserva el de los existentes (`TipoPresupuesto = null` en `ProyectoRequest` = no tocar). La migración `TipoPresupuestoProyecto` pone C a los generales que ya existían. Determina el periodo del saldo (ver siguiente punto).
- **Supervisor** (2026-12-02): solo en generales y opcional. Es un usuario de la Intranet **con acceso a la aplicación** (si no, 400); se guarda `supervisor_email` y `supervisor_nombre` (snapshot). En `ProyectoRequest`, `SupervisorEmail` null = no tocar y "" = quitar; si se reenvía el mismo, no se revalida (puede haber perdido el acceso después). **No es columna**: se ve como tooltip de la fila en la tabla de generales (`DataTable.rowTitle`) y se edita en el formulario con `SearchSelect` ("Sin supervisor"). Si el supervisor actual ya no tiene acceso, sale igualmente en el desplegable marcado "(sin acceso)". La importación no lo toca.
- Dentro de un modal, el panel de `SearchSelect` se abre integrado en el formulario (no flotante), porque el cuerpo del modal tiene scroll y lo cortaría.
- **Saldo / contabilidad de horas** (2026-12-02): `Saldo = Presupuesto − horas vigentes (rectificadas) imputadas por todos los usuarios en el periodo del tipo de presupuesto`; sin presupuesto, 0. **Periodo por tipo**: C = desde siempre ("total"); A = año; M = mes; S = semana de lunes a domingo; siempre el que contiene la fecha de referencia. Referencia: **hoy** (Madrid) en las tablas de proyectos y en los modales; en el resumen anual, hoy si es el año en curso, el 31/12 en años pasados y el 1/1 en años futuros (`Contabilidad.ReferenciaAnual`). Cada saldo viaja con `saldoPeriodo` ("total", "año 2026", "diciembre 2026", "semana del 30/11 al 06/12/2026"), que se ve en el modal ("Saldo · …") y al pasar el ratón por la cifra en tablas y resumen. Puede ser negativo (presupuesto superado → en rojo, componente `Saldo`). **Nunca se guarda ni se edita**: se calcula en cada consulta (`Proyectos/Contabilidad` + `ProyectosService.SaldosAsync`, una consulta por periodo distinto), así que siempre refleja altas, rectificaciones y borrados.
  Se muestra en: tablas de Gestión de proyectos (generales) y Mis proyectos (columnas Presupuesto y Saldo; en Mis proyectos la columna de horas del usuario pasa a llamarse "Mis horas"), en el panel de contexto de los modales Añadir/Modificar (solo si hay presupuesto) y como dos últimas columnas del resumen anual (meses y semanas). En el resumen anual el Total es del usuario en el año, pero Presupuesto y Saldo son del proyecto (todos los usuarios, en su periodo). Total, Presupuesto y Saldo quedan fijos a la derecha de la matriz.
- Usuario no puede borrar un proyecto personal con horas. Admin sí, previa confirmación con el total de horas, borrando también las imputaciones.
- Límite diario: suma de todos los proyectos ≤ `MaxHorasDia` (config, por defecto 8). Fines de semana según `PermitirFinDeSemana` (config, por defecto false). Sin fechas futuras.
- Eliminar "semanal" = borrar las imputaciones de ese proyecto en la semana visible.

### Técnicas (2026-12-01)
- Esquema con **migraciones de EF Core** (`dotnet ef`, herramienta local en `dotnet-tools.json` en la raíz), aplicadas al arrancar (`Database.Migrate()`). Nada de `EnsureCreated` ni parches SQL manuales.
- Tablas de la BD propia en snake_case y español (`proyectos`, `imputaciones`, `proyecto_usuarios`, `auditoria`, `configuracion`).
- **Tablas de la UI** (todas iguales): orden por cualquier columna, fila de filtros de texto por columna, scroll infinito de 100 en 100, contador "N registros" / "M de N registros" arriba a la izquierda, export .xlsx arriba a la derecha.
  Backend: motor genérico (`Tables/`) que recibe `sort`, `dir`, `f.<columna>`, `offset`, `limit` y devuelve `{ total, filtered, items }`; el export usa el mismo pipeline con `format=xlsx` (ClosedXML). Filtrado/orden **en memoria en el servidor** sobre la proyección: el volumen esperado es pequeño (decenas de miles de filas). Revisar si se superan ~100k filas.
- Errores de API: `{ "detail": "mensaje en español" }` con el código HTTP adecuado (excepción `ApiException`).
- Toda escritura de negocio pasa por el servicio de auditoría (`auditoria`: entidad, id, acción, actor, impersonado, antes/después en JSON).

### Backend fase 1 (2026-12-01)
- Organización por carpetas de dominio: `Auth/`, `Intranet/`, `Configuracion/`, `Auditing/`, `Tables/`, `Data/` (entidades, DbContext, `Migrations/`), `Common/`.
- El JWT propio solo lleva `sub` = email y `name`. El rol **no** va en el token: `CurrentUserMiddleware` lo resuelve en cada petición (`IntranetDirectory`, caché de 60 s) y añade un claim de rol efectivo (`admin`/`usuario`), así que `[Authorize(Roles = Roles.Admin)]` funciona. El servicio scoped `CurrentUser` expone el usuario efectivo (`Email`, `Rol`) y el real (`RealEmail`, `RealRol`).
- Mientras un admin impersona a un usuario, su rol efectivo es el del usuario: los endpoints de admin le devuelven 403 (ve exactamente lo que vería el usuario). Para volver a administrar, el front quita la cabecera.
- Un rol de la Intranet que empiece por `imputacion-horas` y no sea `-admin` da acceso como Usuario.
- `IntranetDirectory` abre `intranet.db` con `Mode=ReadOnly` y **sin pooling** (no retener el archivo, la Intranet puede sustituirlo). `SetConfiguredPath` limpia sus cachés; se llama al arrancar y al guardar la configuración.
- Al guardar la configuración, una ruta de Intranet que no se pueda abrir se rechaza (400); vacía = usar la de respaldo.
- `GET /api/configuracion/reglas` (cualquier usuario) expone `maxHorasDia` y `permitirFinDeSemana` para validar en el front; el resto de `/api/configuracion` es solo admin.
- Los `DateTime` se guardan en UTC; un value converter del DbContext restaura `Kind=Utc` al leer (SQLite lo pierde).
- La API devuelve 404 para `/api/*` inexistentes y `index.html` para el resto de rutas (SPA), si existe `wwwroot`.
- Versiones de paquetes fijadas (EF Core / JwtBearer 9.0.23), sin comodines.

### API de negocio, fase 2 (2026-12-01)
- Rutas: `/api/proyectos` (mis proyectos, CRUD de personales propios, `imputables`), `/api/imputaciones` (`resumen`, `contexto`, `anual`, crear, `PUT proyecto/{id}` para fijar días, borrar día y rango), `/api/admin/proyectos` (generales, personales, `impacto`, borrar con `?confirmar=true`), `/api/admin/asignaciones`, `/api/admin/imputaciones` (tabla y `rectificacion`), `/api/admin/informes/horas?agrupar=proyecto|usuario|detalle`.
- Lógica en servicios (`ProyectosService`, `ImputacionesService`); los controladores admin sencillos usan el DbContext directamente.
- "Hoy" es la fecha de Europe/Madrid (`Calendario.Hoy`), no la del servidor. Semanas de lunes a domingo; el resumen anual por semanas usa semanas ISO del año ISO.
- Proyectos generales: `fecha_desde` obligatoria, `fecha_hasta` opcional (sin fin). No se puede cambiar el rango si deja fuera horas ya imputadas (409).
- Un admin imputa con las mismas reglas que un usuario: para imputar en un general debe asignárselo.
- Desasignar un proyecto no borra horas; esas horas siguen saliendo en el resumen del usuario, pero ya no puede modificarlas.
- `PUT /api/imputaciones/proyecto/{id}` fija el valor de cada día enviado (null/0 = borrar), todo o nada. Los días sin cambios no se validan, para que la rejilla pueda reenviar días antiguos o futuros vacíos.
- Imputación rectificada: el usuario no puede modificarla ni borrarla (409), y un borrado semanal que la incluya falla entero. El admin puede deshacer la rectificación (`DELETE .../rectificacion`), que restaura las horas imputadas. La rectificación admite 0–24 h y no aplica el límite diario.
- Límite diario: se suman las horas rectificadas de los demás proyectos del día más las nuevas.
- Periodos de resumen y edición por días: máximo 62 días.

### Frontend, fase 3 (2026-12-01)
- Estructura: `src/api` (cliente `api.*`, tipos espejo de los DTO), `src/auth` (MSAL + `AuthContext`), `src/components` (Layout/PageHeader/PageBody, DataTable, Modal, ConfirmDialog, Toast, HoursInput, PeriodNav, ImpersonateModal), `src/pages`, `src/lib` (fechas y formato).
- Fechas en el front como strings ISO `yyyy-mm-dd` (helpers de `lib/dates.ts` con componentes locales, nunca `toISOString()`, que desplaza el día).
- Token propio en `localStorage` (`hp.token`); email impersonado en `localStorage` (`hp.impersonate`) y enviado en cada petición como `X-Impersonate-User`. Un 401 cierra la sesión.
- **Toda tabla de la app usa `components/DataTable`** contra un endpoint del `TableEngine`; no crear tablas a mano. Columnas con `kind` (`date`, `datetime`, `hours`, `number`) para el formato y la alineación.
- Errores al usuario con `useToast().error(e)`; el mensaje viene del `detail` de la API.
- **Login de desarrollo**: `POST /api/auth/dev-login {email}` solo existe con entorno Development **y** `Auth:DevLogin = true` (en `appsettings.Development.json`); si no, devuelve 404. La pantalla de login muestra "Entrar como" solo si `GET /api/auth/dev-login` responde 200. Nunca activarlo en producción.
- **MSAL 5 y la ventana emergente de login** (2026-12-02): la redirectUri es el origen de la app, así que la página de retorno se carga dentro de la ventana emergente y de los iframes silenciosos. `main.tsx` detecta una respuesta de Microsoft en la URL (`state` + `code`/`error`) y en ese caso **solo** llama a `broadcastResponseToMainFrame()` (`@azure/msal-browser/redirect-bridge`) sin montar React. Si se montara la app ahí, pediría tokens y MSAL lanzaría `block_nested_popups`. No hace falta una redirectUri aparte en Entra.
- Si el navegador muestra "Invalid hook call" tras instalar dependencias con Vite arrancado, es una optimización de dependencias antigua: reiniciar el servidor de Vite.

### Pantallas de usuario, fase 4 (2026-12-01)
- **Mis horas** (`pages/MisHorasPage`) no usa DataTable: es un resumen (lista de proyectos con total y detalle desplegable por día), no una tabla CRUD. DataTable se reserva para los listados CRUD y de consulta.
- Muestra todos los proyectos imputables del periodo (también con 0 h) para poder imputar desde el lápiz; el check "Solo proyectos con horas" los filtra. En la vista semanal hay una franja con el total de cada día frente al máximo.
- El periodo elegido (semana/mes) se guarda en `sessionStorage` (`hp.periodo`); una pestaña nueva arranca en la semana actual.
- La papelera de la fila borra las horas del proyecto en el **periodo visible** (semana o mes); la del detalle borra un día.
- Modal Modificar (`EditHorasModal`): rejilla de 7 días o lista del mes. Solo envía los días cambiados. Bloquea días futuros, fines de semana (según config), fuera de rango y rectificados (candado), y avisa si se supera el máximo diario sumando los otros proyectos.
- El panel de contexto (`ContextPanel`) calcula siempre con la fecha de **hoy**: "semana en curso" y "mes actual" son los reales, no los del periodo visible.
- `lib/reglas.ts` (`motivoBloqueo`) replica en el front las reglas del backend para avisar antes de guardar; el backend sigue siendo quien valida.
- El modal Añadir consulta las horas ya imputadas el día elegido aunque esté fuera del periodo visible.
- `ProyectoFormModal` sirve para personales y generales (`general` = código obligatorio y fechas de validez); se reutilizará en la gestión de admin.
- `ConfirmDialog`: si `onConfirm` lanza, el diálogo no se cierra y se da por hecho que el llamador ya mostró el error.
- El resumen anual es una matriz de consulta, sin export ni filtros.

### Pantallas de administración, fase 5 (2026-12-01)
- Rutas: `/admin/proyectos` (pestañas Generales/Personales), `/admin/asignaciones` (Por proyecto / Por usuario / Todas), `/admin/imputaciones`, `/admin/informes`, `/admin/configuracion`. Todas detrás de `RequireAdmin` (rol efectivo: no accesibles mientras se impersona).
- Componentes de admin reutilizables: `Tabs`, `SearchSelect` (desplegable con buscador para elegir usuario o proyecto; `emptyLabel` permite "Todos"), `CheckList` (casillas con buscador y marcar/desmarcar visibles), `DateRangeFilter` (desde/hasta con atajos). Listas de usuarios y generales con `lib/useUsuarios.ts`.
- Asignaciones: se edita el conjunto completo y se guarda con un PUT (altas y bajas a la vez); muestra los cambios pendientes y permite descartarlos. La selección va en la URL (`?proyecto=` / `?usuario=`), y Gestión de proyectos enlaza ahí con el botón "Asignar usuarios".
- Borrar un proyecto como admin: primero se pide `impacto` y el diálogo dice cuántas horas, imputaciones y usuarios se pierden; se borra con `?confirmar=true`.
- Imputaciones de usuarios: por defecto, el mes actual. "Rectificar" abre un modal con las horas imputadas como referencia; "Deshacer rectificación" vuelve a las imputadas.
- Informes: por defecto, el año actual. En "Por proyecto" y "Por persona", pulsar una fila abre el desglose (`agrupar=detalle` filtrado por proyecto o usuario).
- Configuración: "Probar conexión" no guarda nada; al guardar se llama a `invalidateReglas()` para que el resto de pantallas relean el máximo diario y los fines de semana.
- DataTable tiene **scroll vertical propio** (2026-12-02): su caja ocupa el alto disponible hasta el final de la ventana (medido con `getBoundingClientRect` + `ResizeObserver`, mínimo 280 px) y la cabecera con la fila de filtros es `sticky`. El centinela del scroll infinito va dentro de esa caja y el `IntersectionObserver` usa la caja como `root`. La página no debe desplazarse por una tabla.
- En DataTable, la columna de acciones se queda fija a la derecha (`position: sticky`) para que se vea aunque la tabla tenga scroll horizontal. Las acciones van dentro de un `div.td-actions-inner`: nunca poner `display: flex` en un `td`.

### Resumen proyectos (2026-12-02)
- Opción de menú para todos, debajo de "Resumen anual": `/resumen-proyectos` (`pages/ResumenProyectosPage`) → `api/resumen-proyectos` (`Proyectos/ResumenProyectosController`). El proyecto elegido va en la URL (`?proyecto=`).
- **Proyectos elegibles** (solo generales y **sin mirar fechas**): admin = todos; resto = los asignados y los que supervisa. Se eligen con `SearchSelect` (busca por código, nombre, fase y cliente). Cualquier otro devuelve 404.
- **Situación** (cifras de todo el proyecto, las vea quien las vea): inicio, fin, personas (asignadas ∪ con horas), personas con horas, total de horas vigentes de todos desde siempre, presupuesto con tipo y saldo con su periodo.
- **Personas** (DataTable): asignadas o con horas, con Asignado sí/no, horas, días con horas y última imputación. **Admin y supervisor del proyecto ven a todos; un usuario normal, solo su fila** (`veTodasLasPersonas`). Siempre sobre el usuario efectivo (respeta "Ver como").

### Importación de proyectos generales desde Excel (2026-12-01)
- Gestión de proyectos → Generales → "Importar Excel" (`ImportarProyectosModal`) → `POST /api/admin/importacion/proyectos` (multipart, campo `archivo`, ≤5 MB). Sin `?aplicar=true` solo simula.
- Formato de `datos.xlsx`: columnas por nombre de cabecera `codigo_proyecto, proyecto, fase, fecha_inicio, fecha_fin, cliente, usuario` (`nombre_usuario` se ignora; el nombre se toma de la Intranet). Fechas como fecha de Excel, número de serie o texto `dd/MM/yyyy` / `yyyy-MM-dd`.
- Idempotente: crea los proyectos que falten; actualiza nombre, cliente y fechas (nunca la descripción); añade asignaciones; **nunca** borra proyectos ni quita asignaciones. Filas vacías e idénticas se ignoran.
- Cualquier error (código no válido, fechas, datos distintos para el mismo código + fase, rango que deja horas fuera) bloquea la importación entera. Los usuarios que no existen, están inactivos o no tienen rol generan **avisos** (uno por usuario) y no se asignan, pero no bloquean.
- Dato real: en la Intranet, la mayoría de los usuarios del Excel estaban **inactivos** (`activo = 0`) y sin roles. Hay que activarlos y darles el rol en la Intranet, y después reimportar.

### Exportación "Fichero reporte horas" (2026-12-02)
- Botón "Exportar Excel" en Mis horas, a la izquierda de Semana/Mes, **solo en la vista semanal** → `GET /api/imputaciones/reporte-semanal?fecha=&soloConHoras=` (`Exportacion/ReporteSemanalService`). Respeta la impersonación.
- Reproduce el Excel de ejemplo de Berocam (`Reporte horas/2026/20261106-rtp-Fichero reporte horas.xlsx`): hoja "Horas semanales", logo (`Exportacion/logo-berocam.jpeg`, recurso incrustado), título azul `#0081FF`, columnas Mes | Semana | Cliente + Proyecto | Cantidad de horas, Mes y Semana combinados, mínimo 10 filas de datos (más si hay más proyectos), TOTAL con `SUM`. Fuentes Source Sans Pro, anchos y altos del ejemplo, sin cuadrícula, zoom 130 %.
- Nombre: `{viernes de la semana yyyyMMdd}-{parte del email antes de @}-Fichero reporte horas.xlsx`.
- Proyectos: los mismos que se ven en pantalla (también los de 0 h, salvo con "Solo proyectos con horas"); texto "Cliente. Proyecto" o solo el nombre si no hay cliente; si dos coinciden, se añade la fase. Horas vigentes (rectificadas).
- Semana: "Del 2 al 6 de noviembre
de 2026" (lunes a viernes; hasta el último día con horas si hay en fin de semana). Si cruza meses, Mes = "Noviembre / Diciembre".
- Se guarda con `EvaluateFormulasBeforeSaving` para que el TOTAL tenga valor en las vistas previas (Outlook, Teams), que no recalculan.

### Pruebas del backend
- **`backend/HorasProyecto.Tests`** (xUnit, `dotnet test backend`): arrancan la API real con `WebApplicationFactory` (`TestApp`). Cada prueba tiene su BD propia temporal, una `intranet.db` de prueba generada con el mismo esquema y un reloj fijo (`FakeTimeProvider`, martes 01/12/2026, que no puede retroceder: la hora inicial se pasa al constructor). Usuarios de prueba en `TestApp` (admin, usuario, otro, sin rol, inactivo). Cubren auth, impersonación, reglas de imputación, proyectos, asignaciones, rectificación, informes, motor de tablas y hosting del SPA. Toda regla nueva lleva su prueba aquí.
- Las pruebas corren en paralelo: para soltar una BD SQLite usar `SqliteConnection.ClearPool(conexión de esa BD)`, **nunca `ClearAllPools()`**, que cierra conexiones de otras pruebas en curso y provoca fallos intermitentes (`ObjectDisposedException: SQLitePCL.sqlite3`) (2026-12-02).
- `tools/publish.ps1` se guarda en UTF-8 **con BOM**: sin él, Windows PowerShell 5.1 lo lee como ANSI y los acentos salen rotos.
- Entorno `Testing` en las pruebas: no carga `appsettings.Development.json`, así que el login de desarrollo no existe.
- `imagenes/datos.xlsx` (no versionado, en `.gitignore`): datos reales de prueba del usuario. Hoja `datos` con columnas `codigo_proyecto, proyecto, fase, fecha_inicio, fecha_fin, cliente, usuario` (proyectos generales y su asignación a usuarios). Nunca subirlo al repositorio.
- `tools/e2e_api.py`: batería de punta a punta (≈50 comprobaciones de reglas, permisos, impersonación e informes). Instrucciones en su cabecera. Ejecutarla tras cambiar reglas de negocio.
- No usar la `intranet.db` real para pruebas que necesiten roles: copiarla al scratchpad, asignar roles en la copia y arrancar la API con `Intranet__FallbackDbPath=<copia>` y `ConnectionStrings__Horas` apuntando a una BD temporal.
- Para llamar a la API sin pasar por Microsoft se puede firmar un JWT HS256 con la `Jwt:Key` de `appsettings.Development.json` (`iss`/`aud` = `HorasProyecto`, `sub` = email).

### Diseño de UI (2026-12-01)
- Referencia: `imagenes/original-*.webp`. Menú lateral izquierdo con logo (`berocam_logo.svg`), cabecera beige claro (`--surface: #f3f1ea`), botones primarios negros, bordes finos y radios de 8–12 px. Tokens CSS en `frontend/src/index.css`.
- Todos los botones llevan icono (lucide). Las secciones van en el menú lateral; en la cabecera de cada página (`PageHeader`) solo navegación de periodo y acciones como "Añadir imputación".
- "Ver como…" (impersonación) está en el pie del menú lateral, junto al usuario. Mientras se impersona se muestra un aviso amarillo fijo con "Volver a mi usuario" y desaparece el menú de administración.
