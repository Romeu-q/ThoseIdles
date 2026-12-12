"""Copia o kit visual (tools/ui-kit) para dentro das páginas web do app.

Cada página recebe o CSS logo após <head ...> e o JS logo antes de </body>, entre marcadores
<!--ti-ui-css-->...<!--/ti-ui-css--> e <!--ti-ui-js-->...<!--/ti-ui-js-->. Rodar de novo só troca o
que está entre os marcadores, então as páginas ficam sempre iguais ao kit.

Uso: python tools/aplicar_kit_ui.py
"""
import pathlib
import re

RAIZ = pathlib.Path(__file__).resolve().parent.parent
KIT = RAIZ / "tools" / "ui-kit"
WEB = RAIZ / "src" / "ThoseIdles" / "Assets" / "Web"
PAGINAS = ["mercado-pvp.html", "montador-pvp.html", "gacha-ovo.html"]


def bloco(nome, conteudo):
    return f"<!--ti-ui-{nome}-->\n{conteudo.strip()}\n<!--/ti-ui-{nome}-->"


def aplicar(texto, nome, conteudo, onde):
    novo = bloco(nome, conteudo)
    padrao = re.compile(rf"<!--ti-ui-{nome}-->.*?<!--/ti-ui-{nome}-->", re.S)
    if padrao.search(texto):
        return padrao.sub(lambda _: novo, texto)
    return onde(texto, novo)


def depois_do_head(texto, novo):
    m = re.search(r"<head[^>]*>", texto, re.I)
    if not m:
        raise SystemExit("página sem <head>")
    # Depois do <meta charset> se ele vier logo em seguida, para o charset continuar no topo.
    fim = m.end()
    mc = re.match(r"\s*<meta charset=[^>]*>", texto[fim:], re.I)
    if mc:
        fim += mc.end()
    return texto[:fim] + "\n" + novo + "\n" + texto[fim:]


def antes_do_body(texto, novo):
    i = texto.lower().rfind("</body>")
    if i < 0:
        return texto.rstrip() + "\n" + novo + "\n"
    return texto[:i] + novo + "\n" + texto[i:]


def main():
    css = (KIT / "kit-css.html").read_text(encoding="utf-8")
    js = (KIT / "kit-js.html").read_text(encoding="utf-8")
    for nome in PAGINAS:
        p = WEB / nome
        t = p.read_text(encoding="utf-8")
        t2 = aplicar(t, "css", css, depois_do_head)
        t2 = aplicar(t2, "js", js, antes_do_body)
        if t2 != t:
            p.write_text(t2, encoding="utf-8", newline="")
            print("atualizada:", nome)
        else:
            print("igual:", nome)


if __name__ == "__main__":
    main()
