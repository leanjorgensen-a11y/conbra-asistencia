#!/bin/bash
# Genera el paquete de instalacion para Windows Server: dist/Asistencia_<fecha>.zip
# Contiene: Conector y Web (ejecutables autocontenidos win-x64), instalacion, db, docs y LEEME.md.
set -euo pipefail
cd "$(dirname "$0")"
export PATH="$HOME/.dotnet:$PATH" DOTNET_NOLOGO=1 DOTNET_CLI_TELEMETRY_OPTOUT=1

nombre="Asistencia_$(date +%Y%m%d_%H%M)"
destino="dist/$nombre"
rm -rf "$destino" && mkdir -p "$destino"

# El servidor de compilacion a veces queda con el generador de Razor trabado (cientos de errores falsos en vistas
# que no cambiaron): se reinicia antes de compilar el paquete.
dotnet build-server shutdown >/dev/null 2>&1 || true
dotnet test --nologo -v q
dotnet publish src/Asistencia.Conector -c Release -r win-x64 --self-contained \
    -p:DebugType=none -o "$destino/Conector" --nologo -v q
dotnet publish src/Asistencia.Web -c Release -r win-x64 --self-contained \
    -p:DebugType=none -o "$destino/Web" --nologo -v q
cp -r instalacion db docs LEEME.md "$destino/"

python3 - "$destino" <<'PY'
import os, sys, zipfile
raiz = sys.argv[1]
with zipfile.ZipFile(raiz + ".zip", "w", zipfile.ZIP_DEFLATED) as z:
    for carpeta, _, archivos in os.walk(raiz):
        for a in archivos:
            ruta = os.path.join(carpeta, a)
            z.write(ruta, os.path.relpath(ruta, os.path.dirname(raiz)))
PY
echo "Paquete: $(pwd)/$destino.zip"
