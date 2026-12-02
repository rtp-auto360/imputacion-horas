<#
.SYNOPSIS
  Genera la carpeta lista para copiar al sitio IIS de la VM (app3.berocam.com).

.DESCRIPTION
  1. Ejecuta las pruebas del backend (salvo -SkipTests).
  2. Compila el frontend (npm ci + vite build, con frontend/.env.production).
  3. Publica la API en Release (framework-dependent: la VM necesita el .NET 9 Hosting Bundle).
  4. Copia el frontend compilado a wwwroot.
  El resultado NO incluye appsettings.Development.json ni appsettings.Production.json.

.EXAMPLE
  ./tools/publish.ps1
  ./tools/publish.ps1 -Output D:\Publicaciones\HorasProyecto -SkipTests
#>
param(
  [string]$Output = (Join-Path $PSScriptRoot '..\publish'),
  [switch]$SkipTests
)

$ErrorActionPreference = 'Stop'
$root = Resolve-Path (Join-Path $PSScriptRoot '..')
$api = Join-Path $root 'backend\HorasProyecto.Api'
$front = Join-Path $root 'frontend'

function Step($text) { Write-Host "`n==> $text" -ForegroundColor Cyan }
function Check($what) { if ($LASTEXITCODE -ne 0) { throw "$what falló (código $LASTEXITCODE)." } }

if (-not $SkipTests) {
  Step 'Pruebas del backend'
  dotnet test (Join-Path $root 'backend\HorasProyecto.Tests') -c Release --nologo
  Check 'dotnet test'
}

Step 'Compilando frontend'
Push-Location $front
try {
  npm ci --no-audit --no-fund
  Check 'npm ci'
  npm run build
  Check 'npm run build'
} finally { Pop-Location }

Step "Publicando API en $Output"
if (Test-Path $Output) { Remove-Item $Output -Recurse -Force }
dotnet publish $api -c Release -o $Output --nologo
Check 'dotnet publish'

Step 'Copiando frontend a wwwroot'
$wwwroot = Join-Path $Output 'wwwroot'
New-Item -ItemType Directory -Force $wwwroot | Out-Null
Copy-Item (Join-Path $front 'dist\*') $wwwroot -Recurse -Force

foreach ($forbidden in 'appsettings.Development.json', 'appsettings.Production.json') {
  if (Test-Path (Join-Path $Output $forbidden)) { throw "$forbidden no debería estar en la publicación." }
}

Step 'Listo'
Write-Host "Carpeta: $(Resolve-Path $Output)"
Write-Host 'Siguiente paso: ver DEPLOY.md (copiar al servidor sin borrar appsettings.Production.json ni la carpeta de datos).'
