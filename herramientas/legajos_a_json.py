"""Pasa la planilla de legajos de RRHH (Lega.xlsx) al JSON que importa
   'Asistencia.Conector --importar-legajos <json> [--aplicar]'.
   Uso: python3 -I legajos_a_json.py Lega.xlsx legajos.json
   Columnas: Legajo, Apellido, Nombre, DNI, FchNacimi, Sexo (0 = F, 1 = M), CUIL, Calle, Altura, CP, Localidad, Tel,
   FchIngre, FchEgreso, IdSector, Sector. Las fechas vienen como numero de Excel."""
import datetime, json, os, sys
sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
from xlsx import leer

def fecha(v):
    if v in (None, ''): return None
    return (datetime.date(1899, 12, 30) + datetime.timedelta(days=int(float(v)))).isoformat()

def texto(v):
    v = (v or '').strip()
    return v or None

hoja = next(iter(leer(sys.argv[1]).values()))
cab = {(v or '').strip().lower(): k for k, v in hoja[0].items()}
def col(fila, nombre): return fila.get(cab[nombre.lower()])
filas = []
for f in hoja[1:]:
    leg = texto(col(f, 'Legajo'))
    if not leg or not leg.isdigit(): continue
    sexo = texto(col(f, 'Sexo'))
    filas.append({
        'legajo': int(leg), 'apellido': texto(col(f, 'Apellido')), 'nombre': texto(col(f, 'Nombre')), 'dni': texto(col(f, 'DNI')),
        'nacimiento': fecha(col(f, 'FchNacimi')), 'sexo': {'0': 'F', '1': 'M'}.get(sexo), 'cuil': texto(col(f, 'CUIL')),
        'calle': texto(col(f, 'Calle')), 'altura': texto(col(f, 'Altura')), 'codigoPostal': texto(col(f, 'CP')),
        'localidad': texto(col(f, 'Localidad')), 'telefono': texto(col(f, 'Tel')), 'ingreso': fecha(col(f, 'FchIngre')),
        'egreso': fecha(col(f, 'FchEgreso')), 'sector': texto(col(f, 'Sector')),
    })
json.dump(filas, open(sys.argv[2], 'w', encoding='utf-8'), ensure_ascii=False)
print(f'{len(filas)} legajos -> {sys.argv[2]}')
