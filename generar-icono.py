# generar-icono.py
# Genera el icono de la app a partir del logo oficial de CSDb
# (logo-csdb.gif, bajado de https://csdb.dk/gfx/csdb-logo.gif):
# letras blancas «CSDb / THE C-64 SCENE DATABASE» sobre el azul
# oscuro de la cabecera de la app, en un cuadrado redondeado.
#
# Salidas en src/icono/:
#   icono.png   1024x1024, para la ventana (Avalonia) y Linux
#   icono.ico   multirresolución, para el .exe de Windows
#   AppIcon.icns para el paquete .app de macOS
#
# Uso: python3 generar-icono.py   (necesita Pillow)

from PIL import Image, ImageDraw
import os

AQUI = os.path.dirname(os.path.abspath(__file__))
SALIDA = os.path.join(AQUI, "src", "icono")
os.makedirs(SALIDA, exist_ok=True)

TAM = 1024                      # tamaño maestro del icono
FONDO = (35, 35, 95, 255)       # azul oscuro de la cabecera (#23235F)
BORDE = (64, 64, 192, 255)      # azul de acento (#4040C0)

# Lienzo transparente y cuadrado redondeado con borde de acento,
# al estilo de los iconos de macOS (margen y radio proporcionales).
icono = Image.new("RGBA", (TAM, TAM), (0, 0, 0, 0))
dibujo = ImageDraw.Draw(icono)
margen = int(TAM * 0.06)
radio = int(TAM * 0.20)
dibujo.rounded_rectangle(
    [margen, margen, TAM - margen, TAM - margen],
    radius=radio, fill=FONDO, outline=BORDE, width=int(TAM * 0.012))

# Logo oficial: blanco sobre transparente, 109x55. Se escala
# suave al 76 % del ancho del icono y se centra. Al ser pequeño
# de origen queda algo blando a 1024, pero a tamaños de icono
# (16-256) se lee perfectamente.
logo = Image.open(os.path.join(AQUI, "logo-csdb.gif")).convert("RGBA")
ancho = int(TAM * 0.76)
alto = int(logo.height * ancho / logo.width)
logo = logo.resize((ancho, alto), Image.LANCZOS)
icono.alpha_composite(logo, ((TAM - ancho) // 2, (TAM - alto) // 2))

# PNG maestro (ventana de Avalonia y Linux).
icono.save(os.path.join(SALIDA, "icono.png"))

# ICO multirresolución para Windows.
icono.save(os.path.join(SALIDA, "icono.ico"),
           sizes=[(16, 16), (24, 24), (32, 32), (48, 48),
                  (64, 64), (128, 128), (256, 256)])

# ICNS para macOS (Pillow lo escribe a partir del PNG maestro).
icono.save(os.path.join(SALIDA, "AppIcon.icns"))

print("Icono generado en", SALIDA)
for nombre in ("icono.png", "icono.ico", "AppIcon.icns"):
    ruta = os.path.join(SALIDA, nombre)
    print(" ", nombre, os.path.getsize(ruta), "bytes")
