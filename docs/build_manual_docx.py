"""把 docs/操作手册.md 转成排版好的 Word 文档（中文，A4，含表格与代码块）。"""

import re
import sys
from pathlib import Path

from docx import Document
from docx.enum.section import WD_SECTION
from docx.enum.table import WD_TABLE_ALIGNMENT
from docx.enum.text import WD_ALIGN_PARAGRAPH
from docx.oxml import OxmlElement
from docx.oxml.ns import qn
from docx.shared import Cm, Pt, RGBColor

ROOT = Path(__file__).resolve().parent.parent
SRC = ROOT / "docs" / "操作手册.md"
DST = ROOT / "docs" / "FF14骰子桥-操作手册.docx"

BODY_FONT = "Microsoft YaHei"
MONO_FONT = "Consolas"
ACCENT = RGBColor(0x1F, 0x4E, 0x79)


def set_east_asian(style_or_run, font_name):
    """python-docx 需要显式设置 w:eastAsia，否则中文会掉回默认字体。"""
    rpr = style_or_run._element.get_or_add_rPr()
    fonts = rpr.find(qn("w:rFonts"))
    if fonts is None:
        fonts = OxmlElement("w:rFonts")
        rpr.append(fonts)
    fonts.set(qn("w:eastAsia"), font_name)


def shade(cell_or_par, hex_color):
    el = cell_or_par._element
    pr = el.find(qn("w:tcPr")) if el.tag.endswith("tc") else el.find(qn("w:pPr"))
    if pr is None:
        pr = OxmlElement("w:tcPr" if el.tag.endswith("tc") else "w:pPr")
        el.append(pr)
    shd = OxmlElement("w:shd")
    shd.set(qn("w:val"), "clear")
    shd.set(qn("w:color"), "auto")
    shd.set(qn("w:fill"), hex_color)
    pr.append(shd)


def add_inline(paragraph, text):
    """处理 **粗体** 与 `行内代码`。"""
    tokens = re.split(r"(\*\*[^*]+\*\*|`[^`]+`)", text)
    for token in tokens:
        if not token:
            continue
        if token.startswith("**") and token.endswith("**") and len(token) > 4:
            run = paragraph.add_run(token[2:-2].replace("`", ""))
            run.bold = True
        elif token.startswith("`") and token.endswith("`") and len(token) > 2:
            run = paragraph.add_run(token[1:-1])
            run.font.name = MONO_FONT
            run.font.size = Pt(9.5)
            run.font.color.rgb = RGBColor(0xC0, 0x39, 0x2B)
        else:
            paragraph.add_run(token)


def add_code_block(doc, lines):
    for i, line in enumerate(lines):
        par = doc.add_paragraph()
        fmt = par.paragraph_format
        fmt.space_before = Pt(0)
        fmt.space_after = Pt(0)
        fmt.left_indent = Cm(0.6)
        fmt.line_spacing = 1.0
        run = par.add_run(line if line else " ")
        run.font.name = MONO_FONT
        run.font.size = Pt(9)
        set_east_asian(run, BODY_FONT)
        shade(par, "F2F4F7")
        if i == len(lines) - 1:
            fmt.space_after = Pt(8)


def add_table(doc, rows):
    header, body = rows[0], rows[1:]
    table = doc.add_table(rows=1, cols=len(header))
    table.style = "Table Grid"
    table.alignment = WD_TABLE_ALIGNMENT.CENTER

    for idx, cell_text in enumerate(header):
        cell = table.rows[0].cells[idx]
        cell.text = ""
        par = cell.paragraphs[0]
        add_inline(par, cell_text)
        for run in par.runs:
            run.bold = True
        shade(cell, "DEEAF6")

    for row in body:
        cells = table.add_row().cells
        for idx in range(len(header)):
            value = row[idx] if idx < len(row) else ""
            cells[idx].text = ""
            add_inline(cells[idx].paragraphs[0], value)

    for row in table.rows:
        for cell in row.cells:
            for par in cell.paragraphs:
                par.paragraph_format.space_after = Pt(2)
                for run in par.runs:
                    if run.font.size is None:
                        run.font.size = Pt(9.5)
                    set_east_asian(run, BODY_FONT)

    doc.add_paragraph().paragraph_format.space_after = Pt(4)


def main():
    text = SRC.read_text(encoding="utf-8")
    lines = text.splitlines()

    doc = Document()
    section = doc.sections[0]
    section.page_height = Cm(29.7)
    section.page_width = Cm(21.0)
    section.left_margin = Cm(2.4)
    section.right_margin = Cm(2.4)
    section.top_margin = Cm(2.2)
    section.bottom_margin = Cm(2.2)

    normal = doc.styles["Normal"]
    normal.font.name = BODY_FONT
    normal.font.size = Pt(10.5)
    set_east_asian(normal, BODY_FONT)
    normal.paragraph_format.line_spacing = 1.4
    normal.paragraph_format.space_after = Pt(6)

    for name, size in (("Heading 1", 16), ("Heading 2", 13), ("Heading 3", 11.5)):
        style = doc.styles[name]
        style.font.name = BODY_FONT
        style.font.size = Pt(size)
        style.font.color.rgb = ACCENT
        style.font.bold = True
        set_east_asian(style, BODY_FONT)

    i = 0
    while i < len(lines):
        line = lines[i].rstrip()

        if line.startswith("```"):
            j = i + 1
            block = []
            while j < len(lines) and not lines[j].startswith("```"):
                block.append(lines[j])
                j += 1
            add_code_block(doc, block)
            i = j + 1
            continue

        if line.startswith("|"):
            rows = []
            while i < len(lines) and lines[i].strip().startswith("|"):
                raw = lines[i].strip().strip("|")
                cells = [c.strip() for c in raw.split("|")]
                if not all(re.fullmatch(r":?-{2,}:?", c) for c in cells if c):
                    rows.append(cells)
                i += 1
            if rows:
                add_table(doc, rows)
            continue

        if line.startswith("# "):
            doc.add_heading(line[2:].strip(), level=0)
            i += 1
            continue

        if line.startswith("## "):
            doc.add_heading(line[3:].strip(), level=1)
            i += 1
            continue

        if line.startswith("### "):
            doc.add_heading(line[4:].strip(), level=2)
            i += 1
            continue

        if line.strip() == "---":
            par = doc.add_paragraph()
            par.paragraph_format.space_before = Pt(2)
            par.paragraph_format.space_after = Pt(2)
            ppr = par._element.get_or_add_pPr()
            borders = OxmlElement("w:pBdr")
            bottom = OxmlElement("w:bottom")
            bottom.set(qn("w:val"), "single")
            bottom.set(qn("w:sz"), "6")
            bottom.set(qn("w:color"), "BFBFBF")
            borders.append(bottom)
            ppr.append(borders)
            i += 1
            continue

        if re.match(r"^\s*[-*]\s+", line):
            text_part = re.sub(r"^\s*[-*]\s+", "", line)
            par = doc.add_paragraph(style="List Bullet")
            par.paragraph_format.space_after = Pt(3)
            add_inline(par, text_part)
            i += 1
            continue

        if re.match(r"^\s*\d+\.\s+", line):
            text_part = re.sub(r"^\s*\d+\.\s+", "", line)
            par = doc.add_paragraph(style="List Number")
            par.paragraph_format.space_after = Pt(3)
            add_inline(par, text_part)
            i += 1
            continue

        if line.strip() == "":
            i += 1
            continue

        par = doc.add_paragraph()
        add_inline(par, line.strip())
        i += 1

    # 页脚页码
    footer = doc.sections[0].footer
    footer_par = footer.paragraphs[0]
    footer_par.alignment = WD_ALIGN_PARAGRAPH.CENTER
    run = footer_par.add_run()
    fld = OxmlElement("w:fldSimple")
    fld.set(qn("w:instr"), "PAGE")
    run._element.addnext(fld)

    doc.save(DST)
    print("saved:", DST)
    print("paragraphs:", len(doc.paragraphs), "tables:", len(doc.tables))


if __name__ == "__main__":
    main()
