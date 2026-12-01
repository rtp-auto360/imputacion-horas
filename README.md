# Horas por proyecto

Imputación de horas a proyectos con informes para administradores. React + Vite en el front, ASP.NET Core (.NET 9) en el back, SQLite como base de datos. Autenticación con Microsoft Entra ID; autorización contra la base de datos de usuarios de IntranetBerocam (roles `imputacion-horas-usuario` / `imputacion-horas-admin`).

Requisitos y plan de tareas: [PLAN.md](PLAN.md).

## Desarrollo

Terminal 1, API en http://localhost:5090:

```powershell
cd backend\HorasProyecto.Api
dotnet run
```

Terminal 2, frontend en http://localhost:5190:

```powershell
cd frontend
npm install
npm run dev
```

En Azure Portal (registro `9690d381-b489-4459-9a26-24205a60b7eb`), plataforma SPA, añadir la redirect URI `http://localhost:5190` y la de producción.

## Despliegue

Producción en IIS en la VM Windows de Azure donde está la Intranet (no en el PC de desarrollo). La API sirve también el frontend compilado (`frontend/dist` → `wwwroot`), así que es un único sitio IIS. En la VM hay que configurar `appsettings.Production.json` con `Jwt:Key`, `Intranet:FallbackDbPath` (ruta de `intranet.db` en la VM) y `ConnectionStrings:Horas`.
