#!/usr/bin/env python3
"""Creates the sample files shown in the README screenshots: PDFs and two photos (needs reportlab and Pillow).

The documents look like ordinary office files (manuals, catalog, price list...) so the
screenshots show realistic names, page counts and sizes. Their content is made up.

Usage: python tools/screenshots/make-demo-pdfs.py <output-folder>
"""
import io
import os
import random
import sys

from PIL import Image, ImageDraw, ImageFilter
from reportlab.lib.colors import Color, HexColor, white
from reportlab.lib.pagesizes import A4, landscape
from reportlab.lib.units import mm
from reportlab.lib.utils import ImageReader
from reportlab.pdfbase.pdfmetrics import stringWidth
from reportlab.pdfgen import canvas

SENTENCES = [
    "Antes de usar o produto, leia atentamente todas as instruções deste documento.",
    "Guarde este material para consultas futuras e mantenha-o próximo ao equipamento.",
    "As especificações podem ser alteradas sem aviso prévio para melhoria contínua do produto.",
    "Utilize somente acessórios originais recomendados pelo fabricante.",
    "A instalação deve ser feita por um profissional qualificado, seguindo as normas vigentes.",
    "Desligue o equipamento da tomada antes de qualquer limpeza ou manutenção.",
    "Não exponha o produto à chuva, à umidade excessiva ou a fontes de calor.",
    "Verifique se a tensão da rede elétrica é compatível com a indicada na etiqueta.",
    "Em caso de dúvidas, entre em contato com a assistência técnica autorizada.",
    "O prazo de garantia é contado a partir da data de emissão da nota fiscal de compra.",
    "Os valores apresentados são válidos para pagamento à vista e podem variar por região.",
    "A embalagem é reciclável: descarte-a corretamente, separando papel e plástico.",
    "Limpe a superfície com um pano macio e levemente umedecido, sem produtos abrasivos.",
    "Confira o conteúdo da embalagem e a integridade das peças no momento do recebimento.",
    "As imagens são meramente ilustrativas e podem não corresponder ao produto final.",
    "O atendimento funciona de segunda a sexta-feira, das 8h às 18h, exceto feriados.",
    "Recomenda-se a revisão preventiva a cada doze meses de uso contínuo.",
    "Mantenha uma distância mínima de dez centímetros entre o aparelho e as paredes.",
]

HEADINGS = [
    "Apresentação", "Conteúdo da embalagem", "Instalação", "Primeiros passos", "Operação",
    "Ajustes e configurações", "Limpeza e conservação", "Manutenção preventiva", "Solução de problemas",
    "Especificações técnicas", "Garantia", "Assistência técnica", "Condições comerciais", "Observações",
]


def photo_image(rng, width, height):
    """A made-up "product photo": soft gradient, a few shapes and a little grain."""
    top = [rng.randint(150, 235) for _ in range(3)]
    bottom = [max(0, c - rng.randint(40, 90)) for c in top]
    img = Image.new("RGB", (width, height))
    draw = ImageDraw.Draw(img)
    for y in range(height):
        t = y / max(1, height - 1)
        draw.line([(0, y), (width, y)], fill=tuple(int(a + (b - a) * t) for a, b in zip(top, bottom)))
    for _ in range(rng.randint(2, 4)):
        w = rng.randint(width // 6, width // 3)
        h = rng.randint(height // 4, height // 2)
        x = rng.randint(0, width - w)
        y = rng.randint(height // 4, height - h)
        color = tuple(rng.randint(30, 220) for _ in range(3))
        if rng.random() < 0.5:
            draw.rounded_rectangle([x, y, x + w, y + h], radius=min(w, h) // 6, fill=color)
        else:
            draw.ellipse([x, y, x + w, y + h], fill=color)
    img = img.filter(ImageFilter.GaussianBlur(2))
    grain = Image.effect_noise((width, height), 28).convert("RGB")
    img = Image.blend(img, grain, 0.10)
    return img


def photo(rng, width, height):
    """The made-up photo, ready to draw on a PDF page."""
    buf = io.BytesIO()
    photo_image(rng, width, height).save(buf, "JPEG", quality=88)
    buf.seek(0)
    return ImageReader(buf)


def wrap(text, font, size, width):
    lines, line = [], ""
    for word in text.split():
        candidate = (line + " " + word).strip()
        if stringWidth(candidate, font, size) <= width:
            line = candidate
        else:
            lines.append(line)
            line = word
    if line:
        lines.append(line)
    return lines


class Doc:
    def __init__(self, path, title, accent, size=A4, seed=1):
        self.c = canvas.Canvas(path, pagesize=size)
        self.c.setTitle(title)
        self.c.setAuthor("MultiPrint - documento de demonstração")
        self.title = title
        self.accent = HexColor(accent)
        self.w, self.h = size
        self.rng = random.Random(seed)
        self.pages = 0
        self.total = 0

    def frame(self):
        c, w, h = self.c, self.w, self.h
        c.setFillColor(self.accent)
        c.rect(0, h - 16 * mm, w, 16 * mm, stroke=0, fill=1)
        c.setFillColor(white)
        c.setFont("Helvetica-Bold", 11)
        c.drawString(15 * mm, h - 10 * mm, self.title)
        c.setStrokeColor(Color(0.8, 0.82, 0.85))
        c.setLineWidth(0.6)
        c.line(15 * mm, 14 * mm, w - 15 * mm, 14 * mm)
        c.setFillColor(Color(0.45, 0.48, 0.52))
        c.setFont("Helvetica", 8)
        c.drawString(15 * mm, 9 * mm, "Documento de demonstração")
        c.drawRightString(w - 15 * mm, 9 * mm, "Página %d de %d" % (self.pages + 1, self.total))

    def end_page(self):
        self.c.showPage()
        self.pages += 1

    def paragraphs(self, y, count, width=None, size=10, x=15 * mm):
        c = self.c
        width = width or self.w - 30 * mm
        c.setFillColor(Color(0.15, 0.17, 0.2))
        for _ in range(count):
            text = " ".join(self.rng.sample(SENTENCES, self.rng.randint(3, 5)))
            for line in wrap(text, "Helvetica", size, width):
                if y < 24 * mm:
                    return y
                c.setFont("Helvetica", size)
                c.drawString(x, y, line)
                y -= size * 1.45
            y -= size * 0.8
        return y

    def heading(self, y, text, size=15):
        self.c.setFillColor(self.accent)
        self.c.setFont("Helvetica-Bold", size)
        self.c.drawString(15 * mm, y, text)
        return y - size * 1.6

    def cover(self, subtitle, image=True):
        c, w, h = self.c, self.w, self.h
        c.setFillColor(self.accent)
        c.rect(0, 0, w, h, stroke=0, fill=1)
        if image:
            img_h = h * 0.45
            c.drawImage(photo(self.rng, 1100, int(1100 * img_h / w)), 0, h * 0.30, w, img_h)
        c.setFillColor(white)
        c.setFont("Helvetica-Bold", 30)
        y = h * 0.22
        for line in wrap(self.title, "Helvetica-Bold", 30, w - 40 * mm):
            c.drawString(20 * mm, y, line)
            y -= 36
        c.setFont("Helvetica", 14)
        c.drawString(20 * mm, y - 6, subtitle)
        self.end_page()

    def text_page(self, images=False):
        self.frame()
        y = self.heading(self.h - 32 * mm, self.rng.choice(HEADINGS))
        if images:
            img_w, img_h = self.w - 30 * mm, 70 * mm
            self.c.drawImage(photo(self.rng, 640, 300), 15 * mm, y - img_h, img_w, img_h)
            y -= img_h + 8 * mm
        y = self.paragraphs(y, 6)
        self.end_page()

    def table_page(self, columns, rows, widths):
        c = self.c
        self.frame()
        y = self.heading(self.h - 32 * mm, self.rng.choice(["Tabela de valores", "Itens e quantidades", "Relação de produtos"]))
        x0 = 15 * mm
        row_h = 7.5 * mm
        c.setFillColor(self.accent)
        c.rect(x0, y - row_h + 5, sum(widths), row_h, stroke=0, fill=1)
        c.setFillColor(white)
        c.setFont("Helvetica-Bold", 9)
        x = x0
        for col, cw in zip(columns, widths):
            c.drawString(x + 2 * mm, y - 2 * mm, col)
            x += cw
        y -= row_h
        for i in range(rows):
            if i % 2 == 0:
                c.setFillColor(Color(0.95, 0.96, 0.97))
                c.rect(x0, y - row_h + 5, sum(widths), row_h, stroke=0, fill=1)
            c.setFillColor(Color(0.15, 0.17, 0.2))
            c.setFont("Helvetica", 9)
            values = [
                "%04d" % self.rng.randint(1000, 9999),
                self.rng.choice(["Modelo", "Kit", "Peça", "Acessório", "Conjunto"]) + " " + self.rng.choice("ABCDEFGHJKLMNPRSTUVX") + str(self.rng.randint(10, 990)),
                str(self.rng.randint(1, 48)),
                "R$ " + ("%.2f" % (self.rng.randint(990, 489000) / 100.0)).replace(".", ","),
            ]
            x = x0
            for value, cw in zip(values, widths):
                c.drawString(x + 2 * mm, y - 2 * mm, value)
                x += cw
            y -= row_h
            if y < 30 * mm:
                break
        self.end_page()

    def save(self):
        self.c.save()


def make(out, name, title, accent, total, kind, size=A4, seed=1):
    doc = Doc(os.path.join(out, name), title, accent, size, seed)
    doc.total = total
    if kind == "manual":
        doc.cover("Manual de instruções")
        while doc.pages < total:
            doc.text_page(images=doc.pages % 6 == 1)
    elif kind == "catalog":
        doc.cover("Linha completa de produtos")
        while doc.pages < total:
            doc.text_page(images=True)
    elif kind == "table":
        while doc.pages < total:
            doc.table_page(["Código", "Descrição", "Qtd.", "Preço"], 30, [25 * mm, 90 * mm, 20 * mm, 45 * mm])
    elif kind == "flyer":
        for _ in range(total):
            doc.frame()
            w, h = doc.w, doc.h
            doc.c.drawImage(photo(doc.rng, 1400, 900), 15 * mm, 24 * mm, w * 0.55, h - 50 * mm)
            doc.c.setFillColor(doc.accent)
            doc.c.setFont("Helvetica-Bold", 28)
            doc.c.drawString(w * 0.55 + 25 * mm, h - 50 * mm, "Ofertas da estação")
            doc.paragraphs(h - 62 * mm, 3, width=w * 0.35, size=11, x=w * 0.55 + 25 * mm)
            doc.end_page()
    else:  # letter-like documents
        while doc.pages < total:
            doc.text_page()
    doc.save()


def picture(out, name, width, height, seed):
    """A made-up photo, saved as a camera would (JPEG, 96 dpi)."""
    rng = random.Random(seed)
    photo_image(rng, width, height).save(os.path.join(out, name), "JPEG", quality=88, dpi=(96, 96))


def main():
    out = sys.argv[1]
    os.makedirs(out, exist_ok=True)
    make(out, "Catálogo 2027.pdf", "Catálogo 2027", "#1E63D6", 40, "catalog", seed=11)
    make(out, "Certificado de garantia.pdf", "Certificado de garantia", "#16803D", 1, "letter", seed=12)
    make(out, "Contrato de prestação de serviço.pdf", "Contrato de prestação de serviço", "#374151", 7, "letter", seed=13)
    make(out, "Ficha técnica - Modelo X200.pdf", "Ficha técnica - Modelo X200", "#0E7490", 2, "table", seed=14)
    make(out, "Folheto promocional.pdf", "Folheto promocional", "#C2410C", 2, "flyer", size=landscape(A4), seed=15)
    make(out, "Guia de instalação rápida.pdf", "Guia de instalação rápida", "#7C3AED", 4, "letter", seed=16)
    make(out, "Manual do produto - Linha A.pdf", "Manual do produto - Linha A", "#1E63D6", 48, "manual", seed=17)
    make(out, "Manual do produto - Linha B.pdf", "Manual do produto - Linha B", "#0F766E", 36, "manual", seed=18)
    make(out, "Política de troca e devolução.pdf", "Política de troca e devolução", "#374151", 3, "letter", seed=19)
    make(out, "Proposta comercial 2027-018.pdf", "Proposta comercial 2027-018", "#B45309", 9, "letter", seed=20)
    make(out, "Relatório mensal - Novembro.pdf", "Relatório mensal - Novembro", "#BE123C", 14, "table", seed=21)
    make(out, "Tabela de preços - Dezembro.pdf", "Tabela de preços - Dezembro", "#15803D", 6, "table", seed=22)
    picture(out, "Foto do produto - X200.jpg", 1600, 1200, seed=23)
    picture(out, "Vitrine da loja.jpg", 2000, 1333, seed=24)
    for name in sorted(os.listdir(out)):
        print("%-40s %8.0f KB" % (name, os.path.getsize(os.path.join(out, name)) / 1024.0))


if __name__ == "__main__":
    main()
