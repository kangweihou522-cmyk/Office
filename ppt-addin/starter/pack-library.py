"""Package the prebuilt starter content in the same format as a portable library backup."""
from argparse import ArgumentParser
from hashlib import sha256
from html import escape
from io import BytesIO
import json
from pathlib import Path
from posixpath import dirname, join, normpath
from uuid import UUID
from xml.etree import ElementTree as ET
from zipfile import ZIP_DEFLATED, ZipFile, ZipInfo

import cairosvg
from PIL import Image

HERE = Path(__file__).resolve().parent
UNSORTED = "b7196a39-cfc6-46d1-be18-e7e53e5d9512"
KINDS = ["Icon", "Shape", "Group", "Slide", "Layout", "Master", "Background", "Template"]
KIND_NAMES = ["图标", "形状", "组图", "整页", "版式", "母版", "背景", "模板"]
NS = {"p": "http://schemas.openxmlformats.org/presentationml/2006/main"}
REL_ID = "{http://schemas.openxmlformats.org/officeDocument/2006/relationships}id"
BACKGROUNDS = [
    ("sky", "晴空蓝弧", "渐变底/柔和彩雾"),
    ("navy", "深海蓝光", "功能底图/深色投影"),
    ("sand", "暖沙留白", "纯色底/低饱和色"),
    ("mint", "薄荷绿轻纹", "几何纹理/抽象几何"),
    ("pearl", "珍珠灰柔光", "纯色底/白色浅灰"),
    ("lilac", "浅紫光晕", "渐变底/径向渐变"),
    ("graphite", "石墨青光", "功能底图/深色投影"),
    ("peach", "杏色微光", "渐变底/双色过渡"),
]


def category_id(parent, name):
    prefix = UUID(parent).hex if parent else "root"
    digest = sha256(f"IconShapes.Category.v1/preset:{prefix}/{name}".encode()).digest()
    return str(UUID(bytes_le=digest[:16]))


def png_bytes(image):
    buffer = BytesIO()
    image.save(buffer, format="PNG", optimize=True)
    return buffer.getvalue()


def preview(path, crop=None):
    with Image.open(path) as source:
        if crop:
            x, y, width, height = crop
            ratio = source.width / 1280
            source = source.crop(tuple(round(value * ratio) for value in (x, y, x + width, y + height)))
        source.thumbnail((392, 245), Image.Resampling.LANCZOS)
        return png_bytes(source)


def relationships(deck, part):
    return {
        node.get("Id"): (node.get("Type").split("/")[-1],
                          node.get("Target").lstrip("/") if node.get("Target").startswith("/")
                          else normpath(join(dirname(part), node.get("Target"))))
        for node in ET.fromstring(deck.read(join(dirname(part), "_rels", part.split("/")[-1] + ".rels")))
    }


def find_layout(deck, first_slide):
    layout = next(target for kind, target in relationships(deck, first_slide).values() if kind == "slideLayout")
    master = next(target for kind, target in relationships(deck, layout).values() if kind == "slideMaster")
    order = ET.fromstring(deck.read(master)).findall("./p:sldLayoutIdLst/p:sldLayoutId", NS)
    rels = relationships(deck, master)
    number = next(number for number, item in enumerate(order, 1) if rels[item.get(REL_ID)][1] == layout)
    return layout, master, number


def check_deck(path, kind):
    with ZipFile(path) as deck:
        presentation = ET.fromstring(deck.read("ppt/presentation.xml"))
        ids = presentation.findall("./p:sldIdLst/p:sldId", NS)
        assert len(ids) == (5 if kind == "Template" else 4 if kind == "Master" else 1), path
        rels = relationships(deck, "ppt/presentation.xml")
        slides = [rels[ident.get(REL_ID)][1] for ident in ids]
        for slide in slides:
            root = ET.fromstring(deck.read(slide))
            assert root.findall("./p:cSld/p:spTree/p:sp", NS), (path, slide)
            assert not root.findall("./p:cSld/p:spTree/p:pic", NS), (path, "expected native editable objects")
        if kind not in ("Layout", "Master"):
            return 0
        layout, master, index = find_layout(deck, slides[0])
        assert len(ET.fromstring(deck.read(layout)).findall(".//p:ph", NS)) >= 2, path
        if kind == "Master":
            related = {find_layout(deck, slide)[0] for slide in slides}
            assert len(related) == 4 and all(find_layout(deck, slide)[1] == master for slide in slides), path
            assert all(len(ET.fromstring(deck.read(slot)).findall(".//p:ph", NS)) >= 2 for slot in related), path
        return index if kind == "Layout" else 0


class Library:
    def __init__(self, archive):
        self.archive = archive
        self.assets = []
        self.categories = [{"Id": UNSORTED, "Parent": None, "Name": "未分类"}]
        self.category_paths = {}
        for name in KIND_NAMES:
            self.category(name)

    def category(self, path):
        if path not in self.category_paths:
            upper, sep, name = path.rpartition("/")
            parent = self.category(upper) if sep else None
            identifier = category_id(parent, name)
            self.categories.append({"Id": identifier, "Parent": parent, "Name": name})
            self.category_paths[path] = identifier
        return self.category_paths[path]

    def write(self, filename, data):
        info = ZipInfo(filename)
        info.compress_type = ZIP_DEFLATED
        self.archive.writestr(info, data)

    def add(self, key, name, kind, category, tags, extension, payload, thumbnail, layout=0):
        identifier = UUID(bytes=sha256(("IconShapes.Starter.v1/" + key).encode()).digest()[:16])
        self.assets.append({"Id": str(identifier), "Name": name, "CategoryId": self.category(category),
                            "Tags": tags + ",内置素材", "Kind": KINDS.index(kind),
                            "Extension": extension, "BuiltIn": True, "LayoutIndex": layout, "Version": 1})
        self.write(identifier.hex + "/asset" + extension, payload)
        self.write(identifier.hex + "/preview.png", thumbnail)

    def finish(self):
        self.write("catalog.json", json.dumps({"Schema": 2, "StarterEdition": 1,
                                               "CategoryTree": self.categories, "Assets": self.assets},
                                              ensure_ascii=False, separators=(",", ":")).encode())
        print({name: sum(a["Kind"] == i for a in self.assets) for i, name in enumerate(KINDS)})
        print("Total:", len(self.assets))


def add_icons(library, icons):
    license_text = (HERE / "LUCIDE-LICENSE.txt").read_text(encoding="utf-8")
    for row in (HERE / "icons.tsv").read_text(encoding="utf-8").splitlines():
        if not row or row.startswith("#"):
            continue
        category, color, items = row.split("\t")
        for item in items.split("|"):
            name, slug = item.split(":")
            raw = (icons / (slug + ".svg")).read_text(encoding="utf-8").replace("currentColor", "#" + color)
            # Embedded metadata carries the unaltered license through exports and migrations.
            opening = raw.index(">", raw.index("<svg")) + 1
            svg = (raw[:opening] + "<metadata>" + escape(license_text) + "</metadata>" + raw[opening:]).encode()
            thumbnail = cairosvg.svg2png(bytestring=svg, output_width=144, output_height=144)
            tags = ",".join([name, slug, *category.split("/"), "线性图标", "Lucide"])
            library.add("icon-" + slug, name, "Icon", "图标/" + category, tags, ".svg", svg, thumbnail)


def main():
    parser = ArgumentParser(description=__doc__)
    parser.add_argument("icons", type=Path, help="icons folder from lucide-static@1.92.0")
    parser.add_argument("decks", type=Path, help="output folder from build-decks.mjs")
    parser.add_argument("--output", type=Path, default=HERE / "StarterLibrary.zip")
    args = parser.parse_args()
    with ZipFile(args.output, "w") as archive:
        library = Library(archive)
        add_icons(library, args.icons)
        for item in json.loads((args.decks / "decks.json").read_text(encoding="utf-8")):
            key = item["id"]
            file = args.decks / (key + ".pptx")
            layout = check_deck(file, item["kind"])
            library.add(key, item["name"], item["kind"], item["cat"], item["tags"], ".pptx",
                        file.read_bytes(), preview(args.decks / (key + ".png"), item.get("crop")), layout)
        for key, name, category in BACKGROUNDS:
            source = HERE / "backgrounds" / (key + ".webp")
            with Image.open(source) as image:
                library.add("background-" + key, name, "Background", "背景/" + category,
                            "宽屏,背景,留白", ".png", png_bytes(image), preview(source))
        assert len({a["Id"] for a in library.assets}) == len(library.assets)
        library.finish()


if __name__ == "__main__":
    main()
