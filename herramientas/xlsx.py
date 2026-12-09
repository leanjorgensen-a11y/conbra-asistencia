import zipfile, re, sys, xml.etree.ElementTree as ET
N={'m':'http://schemas.openxmlformats.org/spreadsheetml/2006/main','r':'http://schemas.openxmlformats.org/officeDocument/2006/relationships'}
def leer(path):
    z=zipfile.ZipFile(path)
    ss=[]
    if 'xl/sharedStrings.xml' in z.namelist():
        for si in ET.fromstring(z.read('xl/sharedStrings.xml')).findall('m:si',N):
            ss.append(''.join(t.text or '' for t in si.iter('{%s}t'%N['m'])))
    wb=ET.fromstring(z.read('xl/workbook.xml'))
    rels=ET.fromstring(z.read('xl/_rels/workbook.xml.rels'))
    rmap={r.get('Id'):r.get('Target') for r in rels}
    hojas={}
    for sh in wb.find('m:sheets',N):
        t=rmap[sh.get('{%s}id'%N['r'])]; t=t.lstrip('/'); t=t if t.startswith('xl/') else 'xl/'+t
        filas=[]
        for row in ET.fromstring(z.read(t)).iter('{%s}row'%N['m']):
            f={}
            for c in row.findall('m:c',N):
                col=re.match(r'[A-Z]+',c.get('r')).group(0); v=c.find('m:v',N); tp=c.get('t')
                if tp=='s' and v is not None: val=ss[int(v.text)]
                elif tp=='inlineStr': val=''.join(x.text or '' for x in c.iter('{%s}t'%N['m']))
                else: val=v.text if v is not None else None
                f[col]=val
            filas.append(f)
        hojas[sh.get('name')]=filas
    return hojas
def ci(col):
    n=0
    for ch in col: n=n*26+ord(ch)-64
    return n
if __name__ == "__main__":  # resumen de columnas, sin mostrar datos
    for nombre,filas in leer(sys.argv[1]).items():
        print('HOJA',nombre,'filas',len(filas))
        if not filas: continue
        cab=filas[0]
        for col in sorted(cab,key=ci):
            vals=[f.get(col) for f in filas[1:] if f.get(col) not in (None,'')]
            dist=set(vals)
            muestra=sorted(dist)[:12] if len(dist)<=12 else ''
            # formato de ejemplo sin datos: digitos->9, letras->a
            fmt=sorted({re.sub(r'[A-Za-zÁÉÍÓÚÑáéíóúñ]','a',re.sub(r'\d','9',str(v)))[:20] for v in vals[:200]})[:3]
            print(f'  {col}: {cab[col]!r} llenos={len(vals)} distintos={len(dist)} formatos={fmt} {muestra}')
