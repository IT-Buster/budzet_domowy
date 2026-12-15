"""
Tworzy ikonę programu Windows (BudzetDomowy/budzet.ico) – ten sam wzór co ikona aplikacji na Androida
(BudzetDomowy.Mobile/Resources/AppIcon): biały portfel na zielonym tle.
Uruchom: python tools/ikona.py   (wymaga Pillow)
"""
from pathlib import Path
from PIL import Image, ImageDraw

ZIELONY = (46, 125, 50, 255)        # #2E7D32
JASNY = (165, 214, 167, 255)        # #A5D6A7
BIALY = (255, 255, 255, 255)

S = 1024                            # rysujemy duży obraz i zmniejszamy – gładkie krawędzie
k = S / 456                         # współrzędne jak w appiconfg.svg (456×456)

img = Image.new("RGBA", (S, S), (0, 0, 0, 0))
d = ImageDraw.Draw(img)
d.rounded_rectangle([0, 0, S - 1, S - 1], radius=int(S * 0.18), fill=ZIELONY)

# portfel trochę większy niż na Androidzie (tam ikona jest przycinana do koła)
def p(x): return int((x - 228) * 1.45 * k + S / 2)
d.rounded_rectangle([p(118), p(150), p(338), p(310)], radius=int(22 * 1.45 * k), fill=BIALY)
d.rectangle([p(118), p(182), p(338), p(212)], fill=JASNY)
r = int(18 * 1.45 * k)
d.ellipse([p(290) - r, p(262) - r, p(290) + r, p(262) + r], fill=ZIELONY)

cel = Path(__file__).resolve().parent.parent / "BudzetDomowy" / "budzet.ico"
img.save(cel, sizes=[(16, 16), (20, 20), (24, 24), (32, 32), (40, 40), (48, 48), (64, 64), (128, 128), (256, 256)])
print("zapisano", cel)
