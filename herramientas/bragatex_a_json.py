"""Lee las tablas central_* de un volcado de phpMyAdmin de Bragatex RRHH.
Uso: bragatex.py json <volcado.sql> <salida.json>   -> JSON para Asistencia.Conector --importar-vacaciones
     bragatex.py diff <viejo.sql> <nuevo.sql>        -> que cambio entre dos volcados"""
import json, re, sys

def filas(texto, tabla):
    out = []
    for m in re.finditer(r"INSERT INTO `%s` \(([^)]*)\) VALUES\s*(.*?);\s*$" % tabla, texto, re.S | re.M):
        cols = [c.strip(' `') for c in m.group(1).split(',')]
        for vals in tuplas(m.group(2)):
            out.append(dict(zip(cols, vals)))
    return out

def tuplas(s):
    i, n = 0, len(s)
    while i < n:
        if s[i] != '(':
            i += 1; continue
        i += 1; vals = []; cur = None
        while True:
            c = s[i]
            if c == "'":
                i += 1; b = []
                while True:
                    c = s[i]
                    if c == '\\': b.append({'n': '\n', 'r': '\r', 't': '\t', '0': '\0'}.get(s[i+1], s[i+1])); i += 2
                    elif c == "'" and s[i+1] == "'": b.append("'"); i += 2
                    elif c == "'": i += 1; break
                    else: b.append(c); i += 1
                cur = ''.join(b)
            elif c in ',)':
                vals.append(cur); cur = None; i += 1
                if c == ')': break
            elif c.isspace(): i += 1
            else:
                j = i
                while s[j] not in ',)': j += 1
                t = s[i:j].strip(); i = j
                cur = None if t == 'NULL' else (int(t) if re.fullmatch(r'-?\d+', t) else t)
        yield vals

def leer(ruta):
    t = open(ruta, encoding='utf-8').read()
    return {k: filas(t, 'central_' + k) for k in ('empleados', 'saldos', 'periodos', 'periodo_detalle')}

def fecha(v): return v if v and not str(v).startswith('0000') else None
def fh(v): return v.replace(' ', 'T') if v and not str(v).startswith('0000') else None

def a_json(d):
    return {
        'empleados': [{'id': e['IdEmpleadoCentral'], 'legajo': e['Legajo'], 'ingreso': fecha(e['FechaIngreso']), 'reconocida': fecha(e['FechaReconocida']),
                       'status': e['Status'], 'baja': fecha(e['FechaBaja']), 'apellido': e['Apellido'], 'nombre': e['Nombre'], 'dni': e['DNI'], 'seccion': e['Seccion']}
                      for e in d['empleados']],
        'saldos': [{'empleado': s['IdEmpleadoCentral'], 'anio': s['Anio'], 'generados': s['DiasGenerados'], 'antig': s['AntiguedadAniosAlCorte'], 'tipo': s['TipoCalculo'],
                    'acreditacion': fecha(s['FechaAcreditacion']), 'ajustado': s['DiasAjustado'], 'ajustadoEn': fh(s['FechaAjuste'])} for s in d['saldos']],
        'periodos': [{'id': p['IdPeriodo'], 'empleado': p['IdEmpleadoCentral'], 'tipo': p['Tipo'], 'desde': fecha(p['FechaDesde']), 'hasta': fecha(p['FechaHasta']),
                      'dias': p['DiasHabiles'], 'obs': p['Observacion'], 'recibo': p['NumeroRecibo'], 'firmado': p['ArchivoReciboFirmado'], 'carga': fh(p['FechaCarga']),
                      'eliminada': bool(p['Eliminada']), 'eliminadaEn': fh(p['FechaEliminacion'])} for p in d['periodos']],
        'detalle': [{'periodo': x['IdPeriodo'], 'anio': x['Anio'], 'dias': x['DiasImputados']} for x in d['periodo_detalle']],
    }

def diff(a, b):
    emp = {e['IdEmpleadoCentral']: e for e in b['empleados']}
    nom = lambda i: f"{emp[i]['Apellido']}, {emp[i]['Nombre']} (leg. {emp[i]['Legajo']})" if i in emp else f"empleado {i}"
    print('Cantidades (13/10 -> hoy):', {k: (len(a[k]), len(b[k])) for k in a})
    pa = {p['IdPeriodo']: p for p in a['periodos']}
    for p in b['periodos']:
        v = pa.get(p['IdPeriodo'])
        desc = f"{p['Tipo']} {p['FechaDesde']} a {p['FechaHasta']} ({p['DiasHabiles']} d) cargada {p['FechaCarga']}" + (' ELIMINADA' if p['Eliminada'] else '')
        if v is None: print('NUEVO   ', nom(p['IdEmpleadoCentral']), desc)
        else:
            cambios = [k for k in p if k not in ('FechaModificacion', 'IdUsuarioMod') and p[k] != v.get(k)]
            if cambios: print('CAMBIO  ', nom(p['IdEmpleadoCentral']), desc, '->', ', '.join(f"{k}: {v.get(k)!r} -> {p[k]!r}" for k in cambios))
    sa = {(s['IdEmpleadoCentral'], s['Anio']): s for s in a['saldos']}
    for s in b['saldos']:
        v = sa.get((s['IdEmpleadoCentral'], s['Anio']))
        if v is None: print('SALDO NUEVO', nom(s['IdEmpleadoCentral']), s['Anio'], s['DiasGenerados'], 'ajustado', s['DiasAjustado'])
        elif (v['DiasGenerados'], v['DiasAjustado']) != (s['DiasGenerados'], s['DiasAjustado']):
            print('SALDO   ', nom(s['IdEmpleadoCentral']), s['Anio'], f"{v['DiasGenerados']}/{v['DiasAjustado']} -> {s['DiasGenerados']}/{s['DiasAjustado']}")
    ea = {e['IdEmpleadoCentral']: e for e in a['empleados']}
    for e in b['empleados']:
        v = ea.get(e['IdEmpleadoCentral'])
        if v is None: print('PERSONA NUEVA', nom(e['IdEmpleadoCentral']), e['FechaIngreso'], e['Status'])
        else:
            cambios = [k for k in ('Legajo', 'FechaIngreso', 'FechaReconocida', 'Status', 'FechaBaja', 'Seccion', 'DNI') if e[k] != v[k]]
            if cambios: print('PERSONA ', nom(e['IdEmpleadoCentral']), ', '.join(f"{k}: {v[k]} -> {e[k]}" for k in cambios))

if __name__ == '__main__':
    if sys.argv[1] == 'json': json.dump(a_json(leer(sys.argv[2])), open(sys.argv[3], 'w', encoding='utf-8'), ensure_ascii=False); print('ok')
    else: diff(leer(sys.argv[2]), leer(sys.argv[3]))
