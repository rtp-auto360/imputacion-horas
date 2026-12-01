"""
Prueba de punta a punta de la API (reglas de negocio, permisos, impersonación, informes).

Uso: arrancar la API con una BD propia vacía y una COPIA de intranet.db en la que
rtp@berocam.es tenga imputacion-horas-admin, mrb@berocam.es imputacion-horas-usuario
y cra@berocam.es ningún rol (ver CLAUDE.md, "Pruebas manuales del backend"):

    ConnectionStrings__Horas="Data Source=<tmp>/horas-test.db" \
    Intranet__FallbackDbPath="<tmp>/intranet-test.db" dotnet run --project backend/HorasProyecto.Api

    python tools/e2e_api.py

Asume la configuración por defecto (8 h/día, sin fines de semana).
"""
import base64, hmac, hashlib, json, time, urllib.request, urllib.error, datetime as dt

BASE = "http://localhost:5090"
KEY = b"dev-only-key-horas-proyecto-change-me-0123456789"
ADMIN, USER, OTRO = "rtp@berocam.es", "mrb@berocam.es", "cra@berocam.es"

def tok(sub):
    b = lambda d: base64.urlsafe_b64encode(d).rstrip(b"=").decode()
    now = int(time.time())
    h = b(json.dumps({"alg": "HS256", "typ": "JWT"}).encode())
    p = b(json.dumps({"sub": sub, "name": "x", "iss": "HorasProyecto", "aud": "HorasProyecto", "nbf": now, "exp": now + 600}).encode())
    s = b(hmac.new(KEY, f"{h}.{p}".encode(), hashlib.sha256).digest())
    return f"{h}.{p}.{s}"

def call(method, path, who, body=None, imp=None):
    req = urllib.request.Request(BASE + path, method=method)
    req.add_header("Authorization", "Bearer " + tok(who))
    if imp: req.add_header("X-Impersonate-User", imp)
    data = None
    if body is not None:
        data = json.dumps(body).encode(); req.add_header("Content-Type", "application/json")
    try:
        with urllib.request.urlopen(req, data) as r:
            raw = r.read(); return r.status, (json.loads(raw) if raw and r.headers.get_content_type() == "application/json" else raw)
    except urllib.error.HTTPError as e:
        raw = e.read(); return e.code, (json.loads(raw) if raw else None)

fails = 0
def check(name, cond, extra=""):
    global fails
    print(("OK   " if cond else "FAIL ") + name + ("" if cond else f"  -> {extra}"))
    if not cond: fails += 1

today = dt.date.today()
lun = today - dt.timedelta(days=today.weekday() + 7)  # lunes de la semana pasada
mar = lun + dt.timedelta(days=1)
vie_ant = lun - dt.timedelta(days=3); sab = lun + dt.timedelta(days=5)
iso = lambda d: d.isoformat()
fin = iso(today + dt.timedelta(days=60))

# --- Proyectos generales (admin)
s, r = call("POST", "/api/admin/proyectos/generales", ADMIN, {"codigo": "ab-1", "nombre": "X", "fechaDesde": "2026-01-01"})
check("código con guion rechazado", s == 400, r)
s, r = call("POST", "/api/admin/proyectos/generales", ADMIN, {"codigo": "", "nombre": "X", "fechaDesde": "2026-01-01"})
check("código obligatorio en general", s == 400, r)
s, r = call("POST", "/api/admin/proyectos/generales", ADMIN, {"codigo": "abcdefghijk", "nombre": "X", "fechaDesde": "2026-01-01"})
check("código > 10 rechazado", s == 400, r)
s, r = call("POST", "/api/admin/proyectos/generales", ADMIN, {"codigo": "gen01", "nombre": "General Uno", "cliente": "Masorange", "fase": "OyM", "fechaDesde": iso(lun - dt.timedelta(days=30)), "fechaHasta": fin})
check("crear general", s == 201, r); g1 = r["id"]
s, r = call("GET", "/api/admin/proyectos/generales?f.cliente=masor", ADMIN)
check("general con cliente y fase", s == 200 and r["filtered"] == 1 and r["items"][0]["fase"] == "OyM", r)
s, r = call("POST", "/api/admin/proyectos/generales", ADMIN, {"codigo": "GEN01", "nombre": "Dup", "fechaDesde": "2026-01-01"})
check("código general duplicado (mayúsc/minúsc)", s == 409, r)
s, r = call("POST", "/api/admin/proyectos/generales", ADMIN, {"codigo": "GEN02", "nombre": "Desde el martes", "fechaDesde": iso(mar), "fechaHasta": fin})
g2 = r["id"]
s, r = call("POST", "/api/admin/proyectos/generales", USER, {"codigo": "U1", "nombre": "x", "fechaDesde": "2026-01-01"})
check("usuario no crea generales", s == 403, s)

# --- Asignaciones
s, r = call("PUT", f"/api/admin/asignaciones/proyecto/{g1}", ADMIN, {"usuarios": [USER, ADMIN]})
check("asignar 1 proyecto -> N usuarios", s == 200 and r["altas"] == 2, r)
s, r = call("PUT", f"/api/admin/asignaciones/usuario/{USER}", ADMIN, {"proyectos": [g1, g2]})
check("asignar N proyectos -> 1 usuario", s == 200 and r["altas"] == 1 and r["bajas"] == 0, r)
s, r = call("PUT", f"/api/admin/asignaciones/proyecto/{g1}", ADMIN, {"usuarios": [OTRO]})
check("no asignar a usuario sin rol", s == 400, r)

# --- Proyectos personales
s, r = call("POST", "/api/proyectos", USER, {"codigo": "", "nombre": "Mi personal"})
check("personal sin código", s == 201, r); p1 = r["id"]
s, r = call("POST", "/api/proyectos", USER, {"codigo": "gen01", "nombre": "Personal con código repetido"})
check("personal puede repetir código de general", s == 201, r); p2 = r["id"]
s, r = call("GET", "/api/proyectos?sort=nombre", USER)
check("mis proyectos = 2 personales + 2 generales", s == 200 and r["total"] == 4, r)
s, r = call("PUT", f"/api/proyectos/{g1}", USER, {"nombre": "hack"})
check("usuario no modifica general", s == 404, r)
s, r = call("PUT", f"/api/proyectos/{p1}", ADMIN, {"nombre": "hack"})
check("admin no modifica personal ajeno por ruta de usuario", s == 404, r)

# --- Imputaciones
s, r = call("POST", "/api/imputaciones", USER, {"proyectoId": g1, "fecha": iso(lun), "horas": 4})
check("crear imputación", s == 201, r); i1 = r["id"]
s, r = call("POST", "/api/imputaciones", USER, {"proyectoId": g1, "fecha": iso(lun), "horas": 1})
check("duplicado proyecto-usuario-día", s == 409, r)
s, r = call("POST", "/api/imputaciones", USER, {"proyectoId": p1, "fecha": iso(lun), "horas": 1.25})
check("fracción no múltiplo de 0,5", s == 400, r)
s, r = call("POST", "/api/imputaciones", USER, {"proyectoId": p1, "fecha": iso(lun), "horas": 4.5})
check("superar 8 h/día", s == 400 and "máximo" in r["detail"], r)
s, r = call("POST", "/api/imputaciones", USER, {"proyectoId": p1, "fecha": iso(lun), "horas": 4})
check("completar 8 h/día", s == 201, r)
s, r = call("POST", "/api/imputaciones", USER, {"proyectoId": p1, "fecha": iso(today + dt.timedelta(days=1)), "horas": 1})
check("fecha futura", s == 400, r)
s, r = call("POST", "/api/imputaciones", USER, {"proyectoId": p1, "fecha": iso(sab), "horas": 1})
check("fin de semana no permitido", s == 400, r)
s, r = call("POST", "/api/imputaciones", USER, {"proyectoId": g2, "fecha": iso(vie_ant), "horas": 1})
check("fuera de rango del general", s == 400 and "solo admite" in r["detail"], r)
s, r = call("POST", "/api/imputaciones", OTRO, {"proyectoId": g1, "fecha": iso(lun), "horas": 1})
check("usuario sin rol no imputa", s == 403, r)
s, r = call("POST", "/api/imputaciones", ADMIN, {"proyectoId": g2, "fecha": iso(mar), "horas": 1})
check("admin no asignado no imputa en general", s == 404, r)

# Guardar días (modal semanal)
semana = [{"fecha": iso(lun + dt.timedelta(days=k)), "horas": None} for k in range(7)]
semana[0]["horas"] = 3; semana[1]["horas"] = 2
s, r = call("PUT", f"/api/imputaciones/proyecto/{g1}", USER, {"dias": semana})
check("rejilla semanal (incluye días futuros vacíos)", s == 204, r)
s, r = call("GET", f"/api/imputaciones/resumen?desde={iso(lun)}&hasta={iso(lun + dt.timedelta(days=6))}", USER)
fila = next(p for p in r["proyectos"] if p["proyectoId"] == g1)
check("resumen semana g1 = 5 h", fila["horas"] == 5, fila)
check("resumen total semana = 9 h", r["total"] == 9, r["total"])
s, r = call("GET", f"/api/imputaciones/contexto?proyectoId={g1}&fecha={iso(mar)}", USER)
check("contexto semana/mes/total", s == 200 and r["horasSemana"] == 5 and r["horasTotal"] == 5 and r["horasDiaTotal"] == 2, r)

# --- Rectificación
s, r = call("PUT", f"/api/admin/imputaciones/{i1}/rectificacion", ADMIN, {"horas": 2.5})
check("admin rectifica", s == 204, r)
s, r = call("PUT", f"/api/imputaciones/proyecto/{g1}", USER, {"dias": [{"fecha": iso(lun), "horas": 1}]})
check("usuario no modifica rectificada", s == 409, r)
s, r = call("DELETE", f"/api/imputaciones/{i1}", USER)
check("usuario no borra rectificada", s == 409, r)
s, r = call("GET", f"/api/imputaciones/resumen?desde={iso(lun)}&hasta={iso(lun)}", USER)
dia = next(p for p in r["proyectos"] if p["proyectoId"] == g1)["dias"][0]
check("usuario ve imputadas (3) y rectificadas (2,5)", dia["horas"] == 2.5 and dia["horasImputadas"] == 3 and dia["rectificada"], dia)
s, r = call("DELETE", f"/api/imputaciones/proyecto/{g1}?desde={iso(lun)}&hasta={iso(lun + dt.timedelta(days=6))}", USER)
check("borrado semanal bloqueado si hay rectificada", s == 409, r)
s, r = call("DELETE", f"/api/admin/imputaciones/{i1}/rectificacion", ADMIN)
check("deshacer rectificación", s == 204, r)

# --- Impersonación
s, r = call("POST", "/api/imputaciones", ADMIN, {"proyectoId": p1, "fecha": iso(vie_ant), "horas": 1}, imp=USER)
check("admin imputa como usuario", s == 201, r)
s, r = call("GET", "/api/admin/imputaciones?sort=fecha", ADMIN, imp=USER)
check("admin impersonando no entra en admin", s == 403, s)

# --- Borrado semanal y borrado de proyectos
s, r = call("DELETE", f"/api/imputaciones/proyecto/{g1}?desde={iso(lun)}&hasta={iso(lun + dt.timedelta(days=6))}", USER)
check("borrado semanal", s == 200 and r["borradas"] == 2, r)
s, r = call("DELETE", f"/api/proyectos/{p1}", USER)
check("usuario no borra personal con horas", s == 409 and "h imputadas" in r["detail"], r)
s, r = call("DELETE", f"/api/proyectos/{p2}", USER)
check("usuario borra personal sin horas", s == 204, r)
s, r = call("GET", f"/api/admin/proyectos/{p1}/impacto", ADMIN)
check("impacto borrado", s == 200 and r["horas"] == 5 and r["imputaciones"] == 2, r)
s, r = call("DELETE", f"/api/admin/proyectos/{p1}", ADMIN)
check("admin borrar con horas pide confirmación", s == 409, r)

# --- Cambio de rango que deja horas fuera
call("POST", "/api/imputaciones", USER, {"proyectoId": g1, "fecha": iso(lun - dt.timedelta(days=10)), "horas": 2})
s, r = call("PUT", f"/api/admin/proyectos/{g1}", ADMIN, {"codigo": "GEN01", "nombre": "General Uno", "fechaDesde": iso(lun - dt.timedelta(days=5))})
check("rango que deja horas fuera rechazado", s == 409, r)

# --- Anual e informes
s, r = call("GET", f"/api/imputaciones/anual?anio={mar.year}&agrupacion=mes", USER)
check("anual por meses", s == 200 and len(r["periodos"]) == 12 and r["total"] > 0, r.get("total") if isinstance(r, dict) else r)
s, r = call("GET", "/api/imputaciones/anual?anio=2026&agrupacion=semana", USER)
check("anual por semanas ISO (53 en 2026)", s == 200 and len(r["periodos"]) == 53, len(r.get("periodos", [])))
for modo in ["proyecto", "usuario", "detalle"]:
    s, r = call("GET", f"/api/admin/informes/horas?agrupar={modo}&sort=horas&dir=desc", ADMIN)
    check(f"informe {modo}", s == 200 and r["total"] >= 1, r)
s, r = call("GET", "/api/admin/informes/horas?agrupar=proyecto&format=xlsx", ADMIN)
check("informe exporta xlsx", s == 200 and r[:2] == b"PK", s)

s, r = call("DELETE", f"/api/admin/proyectos/{p1}?confirmar=true", ADMIN)
check("admin borra proyecto con horas confirmando", s == 200 and r["imputaciones"] == 2, r)

print(f"\n{fails} fallo(s)")
