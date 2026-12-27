#!/bin/bash
# Autoriza ExploradorCSDb.app en este Mac y la abre.
# Doble clic sobre este fichero: no hay que copiar ni pegar nada
# en Terminal. Busca la app en Aplicaciones o en Descargas, le
# quita la cuarentena de descarga, la firma en este Mac y la abre.

for carpeta in "/Applications" "$HOME/Applications" "$HOME/Downloads"; do
    app="$carpeta/ExploradorCSDb.app"
    if [ -d "$app" ]; then
        echo "Autorizando $app ..."
        xattr -cr "$app"
        codesign --force --deep --sign - "$app"
        echo "Abriendo Explorador CSDb ..."
        open "$app"
        exit 0
    fi
done

echo "No encuentro ExploradorCSDb.app ni en Aplicaciones ni en Descargas."
echo "Descomprime primero el zip de la app y vuelve a hacer doble clic aquí."
read -n 1 -s -r -p "Pulsa una tecla para cerrar."
echo
