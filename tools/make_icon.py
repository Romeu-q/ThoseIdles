"""Gera o ícone do ThoseIdles: ladrilho de grafite com um laço de latão (seta de ciclo: farmar em loop) e um ponto no centro.

Cada tamanho é desenhado 8x maior e reduzido, e os tamanhos pequenos usam traço mais grosso e sem a ponta da seta,
para continuar legível na barra de tarefas. O arquivo mantém o nome antigo (pokeball.ico) porque o instalador e os
atalhos já criados apontam para ele.

Uso: python tools/make_icon.py   (requer Pillow)
"""
import math
import pathlib

from PIL import Image, ImageChops, ImageDraw, ImageFilter

RAIZ = pathlib.Path(__file__).resolve().parent.parent
SAIDA = RAIZ / "src" / "ThoseIdles" / "Assets" / "pokeball.ico"
PREVIA = RAIZ / "src" / "ThoseIdles" / "Assets" / "pokeball.preview.png"
TAMANHOS = [16, 20, 24, 32, 40, 48, 64, 128, 256]
S = 8  # superamostragem


def degrade(w, h, topo, base):
    img = Image.new("RGBA", (w, h))
    px = img.load()
    for y in range(h):
        t = y / max(1, h - 1)
        c = tuple(round(topo[i] + (base[i] - topo[i]) * t) for i in range(4))
        for x in range(w):
            px[x, y] = c
    return img


def desenhar(n):
    W = n * S
    pequeno = n <= 24
    img = Image.new("RGBA", (W, W), (0, 0, 0, 0))

    # Ladrilho de grafite (cantos de 23%) com luz por cima.
    m = round(W * (0.03 if pequeno else 0.04))
    raio = round(W * 0.23)
    mascara = Image.new("L", (W, W), 0)
    ImageDraw.Draw(mascara).rounded_rectangle([m, m, W - m - 1, W - m - 1], raio, fill=255)
    fundo = degrade(W, W, (46, 50, 57, 255), (15, 17, 20, 255))
    img.paste(fundo, (0, 0), mascara)
    # Borda fina clara no topo, sumindo para baixo.
    aro = Image.new("L", (W, W), 0)
    e = max(S, round(W * 0.012))
    ImageDraw.Draw(aro).rounded_rectangle([m, m, W - m - 1, W - m - 1], raio, outline=255, width=e)
    luz = degrade(W, W, (255, 255, 255, 70), (255, 255, 255, 0))
    img.paste(luz, (0, 0), ImageChops.multiply(aro, luz.getchannel("A").point(lambda a: 255 if a else 0)))

    # Órbita de latão: anel com uma abertura e uma pequena esfera "girando" nela, e o núcleo no centro.
    c = W / 2
    r = W * (0.27 if pequeno else 0.26)
    traco = W * (0.12 if pequeno else 0.085)
    vao = 112 if pequeno else 92  # graus livres em volta do satélite
    sat = -42  # posição do satélite (PIL: 0 = direita, sentido horário; negativo = acima)
    arco = Image.new("L", (W, W), 0)
    d = ImageDraw.Draw(arco)
    caixa = [c - r, c - r, c + r, c + r]
    inicio, fim = sat + vao / 2, sat + 360 - vao / 2
    d.arc(caixa, inicio, fim, fill=255, width=round(traco))
    rm = r - traco / 2
    for ang in (inicio, fim):
        a = math.radians(ang)
        px, py = c + rm * math.cos(a), c + rm * math.sin(a)
        d.ellipse([px - traco / 2, py - traco / 2, px + traco / 2, py + traco / 2], fill=255)
    a = math.radians(sat)
    sr = traco * (0.8 if pequeno else 0.86)
    sx, sy = c + rm * math.cos(a), c + rm * math.sin(a)
    d.ellipse([sx - sr, sy - sr, sx + sr, sy + sr], fill=255)
    # Núcleo.
    pr = W * (0.1 if pequeno else 0.095)
    d.ellipse([c - pr, c - pr, c + pr, c + pr], fill=255)

    latao = degrade(W, W, (244, 214, 150, 255), (190, 136, 58, 255))
    # Brilho quente difuso atrás do laço (só nos tamanhos grandes).
    if not pequeno:
        brilho = arco.filter(ImageFilter.GaussianBlur(W * 0.04)).point(lambda a: int(a * 0.45))
        cor = Image.new("RGBA", (W, W), (214, 166, 90, 255))
        img.paste(cor, (0, 0), ImageChops.multiply(brilho, mascara))
    img.paste(latao, (0, 0), arco)
    return img.resize((n, n), Image.LANCZOS)


def main():
    imagens = [desenhar(n) for n in TAMANHOS]
    imagens[-1].save(SAIDA, format="ICO", sizes=[(n, n) for n in TAMANHOS], append_images=imagens[:-1])
    # Prévia: todos os tamanhos lado a lado sobre fundo escuro e claro.
    larg = sum(TAMANHOS) + 12 * (len(TAMANHOS) + 1)
    prev = Image.new("RGBA", (larg, 2 * 256 + 36), (11, 12, 14, 255))
    ImageDraw.Draw(prev).rectangle([0, 256 + 18, larg, 2 * 256 + 36], fill=(236, 237, 239, 255))
    x = 12
    for n, im in zip(TAMANHOS, imagens):
        prev.alpha_composite(im, (x, 6 + (256 - n)))
        prev.alpha_composite(im, (x, 256 + 30 + (256 - n) - 6))
        x += n + 12
    prev.save(PREVIA)
    print("ícone:", SAIDA)
    print("prévia:", PREVIA)


if __name__ == "__main__":
    main()
