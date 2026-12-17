#!/usr/bin/env python3
"""Creates sample PDFs used by the smoke test (needs reportlab).

Usage: python3 tests/make-test-pdfs.py <output-folder>
"""
import os
import sys

from reportlab.lib.colors import Color, black, blue, red, green, white
from reportlab.lib.pagesizes import A3, A4, A5, letter, landscape
from reportlab.lib.units import mm
from reportlab.pdfgen import canvas
from reportlab.lib import pdfencrypt


def page(c, size, title, number, total):
    w, h = size
    c.setPageSize(size)
    # Frame 10 mm inside the sheet edges and a cross, to check scaling and centring.
    c.setStrokeColor(blue)
    c.setLineWidth(2)
    c.rect(10 * mm, 10 * mm, w - 20 * mm, h - 20 * mm)
    c.setLineWidth(0.5)
    c.line(10 * mm, 10 * mm, w - 10 * mm, h - 10 * mm)
    c.line(10 * mm, h - 10 * mm, w - 10 * mm, 10 * mm)
    # Arrow pointing to the top of the page, to check rotation.
    c.setFillColor(red)
    p = c.beginPath()
    p.moveTo(w / 2, h - 18 * mm)
    p.lineTo(w / 2 - 12 * mm, h - 34 * mm)
    p.lineTo(w / 2 + 12 * mm, h - 34 * mm)
    p.close()
    c.drawPath(p, fill=1, stroke=0)
    c.setFillColor(black)
    c.setFont("Helvetica-Bold", min(w, h) / 6)
    c.drawCentredString(w / 2, h / 2 - min(w, h) / 18, str(number))
    c.setFont("Helvetica", 14)
    c.drawCentredString(w / 2, h / 2 - min(w, h) / 6, "%s - pagina %d de %d" % (title, number, total))
    c.drawCentredString(w / 2, 14 * mm, "%.0f x %.0f mm" % (w / mm, h / mm))
    c.showPage()


def simple(path, title, sizes):
    c = canvas.Canvas(path)
    for i, size in enumerate(sizes):
        page(c, size, title, i + 1, len(sizes))
    c.save()


def raw_pdf(path, content, page_extra):
    """Minimal one-page A4 PDF written by hand (for features reportlab does not expose)."""
    objects = [
        b"<< /Type /Catalog /Pages 2 0 R >>",
        b"<< /Type /Pages /Kids [3 0 R] /Count 1 >>",
        b"<< /Type /Page /Parent 2 0 R /MediaBox [0 0 595 842] /Contents 4 0 R " + page_extra + b" >>",
        b"<< /Length %d >>\nstream\n" % len(content) + content + b"endstream",
    ]
    out = bytearray(b"%PDF-1.4\n")
    offsets = []
    for i, body in enumerate(objects):
        offsets.append(len(out))
        out += b"%d 0 obj\n" % (i + 1) + body + b"\nendobj\n"
    xref = len(out)
    out += b"xref\n0 %d\n0000000000 65535 f \n" % (len(objects) + 1)
    for off in offsets:
        out += b"%010d 00000 n \n" % off
    out += b"trailer\n<< /Size %d /Root 1 0 R >>\nstartxref\n%d\n%%%%EOF\n" % (len(objects) + 1, xref)
    with open(path, "wb") as f:
        f.write(out)


def main():
    out = sys.argv[1]
    os.makedirs(out, exist_ok=True)
    simple(os.path.join(out, "01 - A4 retrato.pdf"), "A4 retrato", [A4] * 3)
    simple(os.path.join(out, "02 - A4 paisagem.pdf"), "A4 paisagem", [landscape(A4)] * 2)
    simple(os.path.join(out, "03 - A3.pdf"), "A3", [A3])
    simple(os.path.join(out, "04 - tamanhos misturados.pdf"), "Misto", [A4, letter, landscape(A5), A3])

    # Transparency: page group + blend mode (what makes PDFium flatten the page when printing)
    content = (b"q /G1 gs 1 0 0 rg 120 300 260 260 re f 0 0 1 rg 220 400 260 260 re f Q\n"
               b"BT /F1 18 Tf 200 200 Td (Transparencia) Tj ET\n")
    raw_pdf(os.path.join(out, "05 - transparencia.pdf"), content,
            b"/Group << /S /Transparency /CS /DeviceRGB >> "
            b"/Resources << /ExtGState << /G1 << /ca 0.6 /BM /Screen >> >> "
            b"/Font << /F1 << /Type /Font /Subtype /Type1 /BaseFont /Helvetica >> >> >>")

    # Password protected (user password 1234)
    path = os.path.join(out, "06 - com senha.pdf")
    enc = pdfencrypt.StandardEncryption("1234", ownerPassword="dono", canPrint=1)
    c = canvas.Canvas(path, pagesize=A4, encrypt=enc)
    page(c, A4, "Com senha", 1, 1)
    c.save()

    # Many pages
    path = os.path.join(out, "07 - 300 paginas.pdf")
    c = canvas.Canvas(path, pagesize=A4)
    for i in range(300):
        c.setFont("Helvetica-Bold", 120)
        c.drawCentredString(A4[0] / 2, A4[1] / 2, str(i + 1))
        c.setFont("Helvetica", 12)
        c.drawCentredString(A4[0] / 2, 20 * mm, "Documento longo - pagina %d de 300" % (i + 1))
        c.showPage()
    c.save()

    # Unicode file name
    simple(os.path.join(out, "08 - Relatório de inspeção ção.pdf"), "Acentos", [A4])

    # Not a PDF / damaged
    with open(os.path.join(out, "09 - corrompido.pdf"), "wb") as f:
        f.write(b"%PDF-1.4\n" + os.urandom(2000))
    with open(os.path.join(out, "leia-me.txt"), "w") as f:
        f.write("nao e pdf\n")

    sub = os.path.join(out, "subpasta")
    os.makedirs(sub, exist_ok=True)
    simple(os.path.join(sub, "10 - na subpasta.pdf"), "Subpasta", [A4] * 2)
    print("PDFs criados em", out)


if __name__ == "__main__":
    main()
