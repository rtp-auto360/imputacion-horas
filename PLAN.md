# Horas por proyecto — Requisitos ordenados y plan de tareas

> v0.2 · 2026-12-01 · Dudas resueltas (sección 7).

## 1. Objetivo

Aplicación web para que los consultores **imputen horas diarias a proyectos** y para que los **administradores** gestionen proyectos, rectifiquen imputaciones y obtengan **informes por proyecto y/o persona**.

- Frontend: React + TypeScript (Vite), igual que IntranetBerocam.
- Backend: .NET 9 Web API + EF Core + SQLite (BD propia: `horas.db`).
- Autenticación: Microsoft Entra ID (MSAL en el front → el back valida el id_token y emite un JWT propio, mismo patrón que IntranetBerocam).
- Autorización: contra la BD de la Intranet (solo lectura).

## 2. Dependencia con la BD de la Intranet (verificado)

Ruta por defecto: `D:\Desarrollo\IntranetBerocam\backend\IntranetBerocam.Api\Data\intranet.db`

| Tabla | Uso |
|---|---|
| `usuarios` (`usuario_id`, `usuario` = email, `nombre`, `activo`) | Identificar al usuario por el email del token de Entra |
| `roles_app` (`rol_app_id`, `rol`) | Ya existen `imputacion-horas-usuario` (1) e `imputacion-horas-admin` (2) |
| `usuarios_rol` (`usuario_id`, `rol_app_id`) | Roles de cada usuario |

Reglas:
- Acceso solo si el usuario existe, está `activo` y tiene algún rol que empiece por `imputacion-horas`.
- `imputacion-horas-admin` → Administrador (prevalece si tiene ambos). `imputacion-horas-usuario` → Usuario.
- La BD de la Intranet se abre **en solo lectura**; los roles se reevalúan en cada login (y al refrescar el token).
- En la BD propia las imputaciones guardan el `usuario_id` **y** el email/nombre (desnormalizado) para que los informes no dependan de que la Intranet esté disponible.

## 3. Roles y funcionalidades

### 3.1 Usuario (consultor)
1. **Mis horas – vista semanal** (pantalla de inicio): semana actual por defecto, botones semana anterior / siguiente / "Semana actual". Lista de proyectos con el total de horas de la semana.
2. **Mis horas – vista mensual**: mismo listado con total del mes, mes anterior / siguiente.
3. **Detalle de proyecto**: clic en un proyecto → imputaciones día a día del periodo visible.
4. **Añadir imputación** (botón con icono en la cabecera): modal con proyecto, fecha y horas. Al elegir proyecto muestra: horas de la semana en curso, del mes actual, total del proyecto y rango de validez (si es general).
5. **Modificar** (icono lápiz en cada fila): modal con las horas por día del periodo visible + la misma información de contexto.
6. **Eliminar**: una imputación diaria o todas las de un proyecto en la semana visible (con confirmación).
7. **Resumen anual**: selector de año; matriz proyecto × mes (o × semana) con totales por fila y columna. Independiente del calendario de "Mis horas".
8. **Mis proyectos**: CRUD de proyectos personales (no puede eliminar si tienen horas). Ve los generales asignados (solo lectura, con su rango de fechas).

### 3.2 Administrador (todo lo anterior, más)
9. **Gestión de proyectos** con dos pestañas:
   - *Generales*: CRUD con fecha de validez desde/hasta.
   - *Personales*: todos los proyectos personales, filtrables por usuario (lista desplegable con búsqueda). Puede modificar y eliminar; si tiene horas: aviso "El proyecto tiene XX h imputadas" + confirmación → borra imputaciones y proyecto.
10. **Asignaciones**: asignar de forma ágil 1 proyecto → N usuarios y N proyectos → 1 usuario.
11. **Imputaciones de usuarios**: ver y **rectificar** las horas de cualquier usuario. Siempre se conservan horas imputadas (originales) y horas rectificadas.
12. **Informes**: total por proyecto (desglose por usuario), total por persona (desglose por proyecto), por rango de fechas; exportables a Excel.
13. **Impersonación**: selector "Ver como…" que muestra la aplicación exactamente como la ve el usuario elegido (banner visible mientras está activa).
14. **Configuración**: ruta de la BD de la Intranet (con botón "Probar conexión") y otros parámetros.

## 4. Reglas de negocio

- Unicidad: una sola imputación por **(proyecto, usuario, día)**.
- Horas en múltiplos de **0,5** (> 0). Suma diaria de todos los proyectos ≤ máximo configurado (8 por defecto).
- Fines de semana permitidos o no según configuración. Sin fechas futuras.
- Un usuario solo imputa en sus personales y en los generales asignados dentro de su rango de fechas.
- Imputación rectificada por admin → bloqueada para el consultor; los totales usan horas rectificadas.
- Al imputar, `horas_rectificadas = horas_imputadas`. Solo el admin puede hacer que difieran.
- Proyectos generales: solo se imputa dentro de `[fecha_desde, fecha_hasta]` (validado en back y front).
- Proyecto personal: lo crea y gestiona su propietario; un usuario no puede borrarlo si tiene horas.
- Proyecto general: solo lo crea/modifica/borra un admin.
- Todos los cambios quedan auditados (quién, cuándo, valor anterior/nuevo).

## 5. Estándares de UI

**Diseño** (según imagen de referencia): menú lateral izquierdo fijo con logo arriba, secciones agrupadas ("Mis horas", "Administración") y usuario + cerrar sesión abajo; área de contenido con cabecera beige claro (`#F3F1EA` aprox.), fondo blanco, botón primario negro con icono, tarjetas con borde fino gris y esquinas redondeadas, tipografía sans-serif geométrica (propuesta: *Inter*), iconos de línea (propuesta: *lucide-react*). Todos los botones llevan icono.

**Menú propuesto** (en lugar de botones sueltos):
- Mis horas (semana / mes como conmutador en la cabecera)
- Resumen anual
- Mis proyectos
- — Administración —
- Gestión de proyectos · Asignaciones · Imputaciones de usuarios · Informes · Configuración
- Cabecera: navegación de periodo, "Añadir imputación", selector de impersonación (admin)

**Componente de tabla común (DataTable)** para todos los CRUD/listados:
- Ordenable por cualquier cabecera.
- Fila de filtros bajo la cabecera, una caja de texto por columna.
- Scroll infinito en bloques de 100.
- Arriba a la izquierda (fuera de la tabla), en pequeño: "N registros" o "M de N registros" si hay filtro.
- Arriba a la derecha: icono de exportar a .xlsx (todo o lo filtrado).
- Ordenación, filtro y paginación en servidor; la exportación pide al servidor el conjunto completo filtrado.

## 6. Modelo de datos (BD propia `horas.db`)

```
proyectos
  id, codigo (general: obligatorio, único, A-Z0-9 ≤10; personal: opcional), nombre, descripcion?, tipo (General|Personal),
  propietario_usuario_id? (personales), fecha_desde?, fecha_hasta? (generales),
  activo, creado_por, creado_en, modificado_por, modificado_en

proyecto_usuarios            -- asignación de proyectos generales
  proyecto_id, usuario_id, asignado_por, asignado_en   PK(proyecto_id, usuario_id)

imputaciones
  id, proyecto_id, usuario_id, usuario_email, usuario_nombre, fecha (DATE),
  horas_imputadas, horas_rectificadas,
  creado_en, modificado_en, rectificado_por?, rectificado_en?
  UNIQUE(proyecto_id, usuario_id, fecha)

auditoria
  id, entidad, entidad_id, accion, usuario, impersonando?, fecha, valores_antes, valores_despues

configuracion
  clave, valor        -- IntranetDbPath, MaxHorasDia (8), PermitirFinDeSemana (false)
```

## 7. Decisiones (respuestas del 2026-12-01)

1. **Proyectos imputables por un usuario:** sus proyectos personales + los generales que tenga asignados, solo dentro de su rango de fechas.
2. **Rectificación:** el consultor ve horas imputadas y rectificadas; sus totales se calculan sobre las **rectificadas**. Una imputación rectificada por un admin queda **bloqueada** para el consultor.
3. **Modal Modificar:** rejilla de 7 días en vista semanal; lista de días del mes en vista mensual.
4. **Límites:** máximo de horas por día **sumando todos los proyectos**, configurable por el admin (por defecto **8**). Imputación en **fin de semana** configurable por el admin (sí/no). No se permiten fechas futuras.
5. **Eliminar semanal:** borra todas las horas de ese proyecto en la semana visible.
6. **Impersonación:** el admin actúa como el usuario (lectura y escritura); todo queda en auditoría con el admin real.
7. **Campos de proyecto:** código, nombre, descripción. Fechas de validez solo en generales.
8. **Entra ID:** se reutiliza el registro `376395d7-6644-49d2-976a-4fe827b979d4` (tenant `common`); hay que añadir los redirect URI SPA del nuevo front (local y producción).
9. **Ruta BD Intranet:** gestionada por el admin en Configuración; `appsettings.json` guarda una ruta de respaldo que se usa si la configurada no es válida.
10. **Despliegue:** IIS, en el mismo servidor público que la Intranet. Se actualizará la entrada "Imputación horas" de la tabla `aplicaciones` cuando haya URL definitiva.
11. **Diseño:** fondo beige claro, botones negros, menú lateral, Inter, iconos lucide, logo `berocam_logo.svg`.

Notas técnicas:
- Target **.NET 9** (la Intranet usa .NET 10; se mantiene .NET 9 según requisito).
- Puertos de desarrollo: API `http://localhost:5090`, front `http://localhost:5190`.

## 8. Lista de tareas

### Fase 0 — Andamiaje
- [x] 0.1 Crear solución: `backend/HorasProyecto.Api` (.NET 9) y `frontend` (Vite + React + TS), `git init`, `.gitignore`, README.
- [ ] 0.2 Registro de app en Entra ID (o reutilizar el de la Intranet) y redirect URI del nuevo front. *(Pendiente del usuario: SPA `http://localhost:5190` y `https://app3.berocam.com`.)*
- [x] 0.3 Configuración por entorno (`appsettings`, `.env` del front), CORS, puertos.

### Fase 1 — Backend base
- [x] 1.1 EF Core + SQLite: entidades, `DbContext`, migraciones, índice único de imputaciones.
- [x] 1.2 `IntranetUserDirectory`: lectura solo-lectura de usuarios y roles con ruta configurable (recargable sin reiniciar).
- [x] 1.3 Login: validar id_token de Entra → comprobar rol en Intranet → emitir JWT con rol (`user`/`admin`).
- [x] 1.4 Políticas de autorización (`User`, `Admin`) e **impersonación** (cabecera `X-Impersonate-User`, solo admin, auditada).
- [x] 1.5 Servicio de auditoría.
- [x] 1.6 Infraestructura de listados: consulta genérica con sort/filtros por columna/paginación (offset 100) + exportación .xlsx (ClosedXML).

### Fase 2 — API de negocio
- [x] 2.1 Proyectos: CRUD personal (propietario) y general (admin), validaciones de borrado.
- [x] 2.2 Borrado admin con imputaciones (endpoint previo que devuelve horas imputadas + borrado en transacción).
- [x] 2.3 Asignaciones 1→N y N→1.
- [x] 2.4 Imputaciones: alta, edición en lote (semana), borrado diario/semanal; validación 0,5, rango de validez, unicidad, asignación.
- [x] 2.5 Consultas: totales semana/mes por proyecto, detalle diario, contexto (semana/mes/total) de un proyecto.
- [x] 2.6 Resumen anual (proyecto × mes / × semana ISO).
- [x] 2.7 Rectificación admin de imputaciones de otros usuarios.
- [x] 2.8 Informes admin por proyecto / persona / rango de fechas.
- [x] 2.9 Configuración: ruta BD Intranet + "probar conexión", máximo de horas/día, permitir fin de semana.

### Fase 3 — Frontend base
- [x] 3.1 Tema visual (tokens de color, Inter, lucide-react), layout con menú lateral y cabecera.
- [x] 3.2 MSAL + contexto de auth + rutas protegidas por rol + página "sin acceso". (Login real con Microsoft pendiente de probar: falta la redirect URI, tarea 0.2.)
- [x] 3.3 Cliente API (token, impersonación, errores).
- [x] 3.4 Componente **DataTable** reutilizable (sort, filtros, scroll infinito, contador, export xlsx).
- [x] 3.5 Componentes comunes: Modal, ConfirmDialog, selector de periodo semana/mes, input de horas (paso 0,5), toasts.

### Fase 4 — Pantallas de usuario
- [x] 4.1 Mis horas (semana/mes) + detalle diario por proyecto.
- [x] 4.2 Modal Añadir imputación con panel de contexto.
- [x] 4.3 Modal Modificar (rejilla de días) + eliminar diaria/semanal.
- [x] 4.4 Resumen anual con selector de año y conmutador mes/semana.
- [x] 4.5 Mis proyectos (CRUD personales + generales asignados con fechas).

### Fase 5 — Pantallas de administrador
- [x] 5.1 Gestión de proyectos: pestañas Generales / Personales (filtro por usuario, borrado con aviso de horas).
- [x] 5.2 Asignaciones (por proyecto y por usuario, selección múltiple).
- [x] 5.3 Imputaciones de usuarios con columnas imputadas vs rectificadas y edición.
- [x] 5.4 Informes por proyecto (usuarios y horas) y por persona.
- [x] 5.5 Impersonación ("Ver como…" + banner).
- [x] 5.6 Configuración.

### Fase 6 — Calidad y entrega
- [x] 6.1 Tests de backend (reglas de negocio, autorización, impersonación). `backend/HorasProyecto.Tests`, 80 pruebas.
- [ ] 6.2 Pruebas E2E de los flujos principales. *(Cubierto por `tools/e2e_api.py` (API) y pruebas manuales en navegador; sin tests automáticos de UI.)*
- [ ] 6.3 Alta de la app en la tabla `aplicaciones` de la Intranet (URL real) y despliegue. *(Preparado: `tools/publish.ps1` + [DEPLOY.md](DEPLOY.md). Pendiente ejecutar en la VM.)*
