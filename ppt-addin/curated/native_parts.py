"""Build a standalone PowerPoint package from selected native slide objects."""
from copy import deepcopy
from io import BytesIO
from pathlib import Path
from posixpath import dirname, join, normpath
from zipfile import BadZipFile, ZipFile, ZipInfo
from PIL import Image
from lxml import etree as ET

P = "http://schemas.openxmlformats.org/presentationml/2006/main"
A = "http://schemas.openxmlformats.org/drawingml/2006/main"
R = "http://schemas.openxmlformats.org/officeDocument/2006/relationships"
PKG = "http://schemas.openxmlformats.org/package/2006/relationships"
CT = "http://schemas.openxmlformats.org/package/2006/content-types"
NS = {"p": P, "a": A, "r": R}
FALLBACK_THEME = Path(__file__).with_name("fallback-theme.xml").read_bytes()
MIN_GROUP = '<p:nvGrpSpPr><p:cNvPr id="1" name=""/><p:cNvGrpSpPr/><p:nvPr/></p:nvGrpSpPr><p:grpSpPr/>'
COLOR_MAP = dict(bg1="lt1", tx1="dk1", bg2="lt2", tx2="dk2",
                 **{f"accent{i}": f"accent{i}" for i in range(1, 7)}, hlink="hlink", folHlink="folHlink")
ALLOWED = {"image", "chart", "chartUserShapes", "chartColorStyle", "chartStyle", "package",
           "themeOverride", "diagramData", "diagramLayout", "diagramQuickStyle", "diagramColors", "diagramDrawing"}
GRAPHIC_URIS = {"http://schemas.openxmlformats.org/drawingml/2006/chart",
                "http://schemas.openxmlformats.org/drawingml/2006/table",
                "http://schemas.openxmlformats.org/drawingml/2006/diagram"}


def tag(prefix, name):
    return "{%s}%s" % (NS[prefix], name)


def local(node):
    return node.tag.rsplit("}", 1)[-1] if isinstance(node.tag, str) else ""


def xml(src):
    return ET.fromstring(src, ET.XMLParser(resolve_entities=False, no_network=True, remove_comments=True))


def serial(node):
    return ET.tostring(node, encoding="UTF-8", xml_declaration=True)


def xmlroot(name, body, attributes=""):
    return (f'<p:{name} xmlns:p="{P}" xmlns:a="{A}" xmlns:r="{R}" {attributes}>'
            f'{body}</p:{name}>').encode()


def relpath(part):
    return join(dirname(part), "_rels", part.rsplit("/", 1)[-1] + ".rels")


def relxml(rows):
    node = ET.Element(f"{{{PKG}}}Relationships", nsmap={None: PKG})
    for ident, kind, target in rows:
        ET.SubElement(node, f"{{{PKG}}}Relationship", Id=ident, Type=kind if "/" in kind else R + "/" + kind,
                      Target="/" + target)
    return serial(node)


def references(node):
    return {value for item in node.iter() for attr, value in item.attrib.items() if attr.startswith("{" + R + "}")}


class SourceDeck:
    def __init__(self, path):
        self.zip = ZipFile(path)
        self.names = set(self.zip.namelist())
        node = xml(self.zip.read("[Content_Types].xml"))
        self.defaults = {x.get("Extension").lower(): x.get("ContentType") for x in node if local(x) == "Default"}
        self.overrides = {x.get("PartName").lstrip("/"): x.get("ContentType") for x in node if local(x) == "Override"}
        self.part_cache = {}
        self.rel_cache = {}
        self.inherited_cache = {}
        self.raster_cache = {}
        self.damaged = set()

    def close(self):
        self.zip.close()

    def relations(self, part):
        if part not in self.rel_cache:
            self.rel_cache[part] = {}
            p = relpath(part)
            if p in self.names:
                for rel in xml(self.zip.read(p)):
                    if rel.get("TargetMode") == "External":
                        continue
                    dest = rel.get("Target")
                    if not dest:
                        continue
                    dest = dest.lstrip("/") if dest.startswith("/") else normpath(join(dirname(part), dest))
                    if dest in self.names:
                        self.rel_cache[part][rel.get("Id")] = (rel.get("Type"), dest)
        return self.rel_cache[part]

    def child(self, part, kind):
        return next((dest for typ, dest in self.relations(part).values() if typ.endswith("/" + kind)), None)

    def source_xml(self, part):
        if part not in self.part_cache:
            self.part_cache[part] = xml(self.zip.read(part))
        return self.part_cache[part]

    def inheritance(self, slide_part, original):
        layout = self.child(slide_part, "slideLayout")
        if layout not in self.inherited_cache:
            master = self.child(layout, "slideMaster") if layout else None
            theme = self.child(master, "theme") if master else None
            root = self.source_xml(master) if master else None
            clrmap = root.find("p:clrMap", NS) if root is not None else None
            txstyles = root.find("p:txStyles", NS) if root is not None else None
            inherited_bg = None
            for part in [layout, master]:
                if part:
                    bg = self.source_xml(part).find("p:cSld/p:bg", NS)
                    if bg is not None and not references(bg):
                        inherited_bg = bg
                        break
            self.inherited_cache[layout] = (
                self.zip.read(theme) if theme else FALLBACK_THEME,
                dict(clrmap.attrib) if clrmap is not None else COLOR_MAP,
                serial(txstyles).decode().split("?>", 1)[-1] if txstyles is not None else "<p:txStyles/>",
                inherited_bg)
        theme, clrmap, txstyles, inherited_bg = self.inherited_cache[layout]
        bg = original.find("p:cSld/p:bg", NS)
        return theme, clrmap, txstyles, bg if bg is not None else inherited_bg

    def read_dependency(self, part):
        if part in self.raster_cache:
            return self.raster_cache[part]
        try:
            data = self.zip.read(part)
        except (BadZipFile, KeyError):
            self.damaged.add(part)
            return None
        suffix = Path(part).suffix.lower()
        if suffix not in {".png",".jpeg",".jpg"} or len(data) < 170000:
            return data
        try:
            with Image.open(BytesIO(data)) as pic:
                if max(pic.size) > 1664:
                    pic.thumbnail((1664,1664), Image.Resampling.LANCZOS)
                if suffix==".png":
                    converted = pic.convert("RGBA") if "A" in pic.getbands() else pic.convert("RGB")
                    method = Image.Quantize.FASTOCTREE if converted.mode=="RGBA" else Image.Quantize.MEDIANCUT
                    converted = converted.quantize(colors=256,method=method,dither=Image.Dither.NONE)
                else:
                    converted=pic.convert("RGB")
                stream=BytesIO()
                converted.save(stream,format="PNG" if suffix==".png" else "JPEG",optimize=True,quality=90)
                data=min((data,stream.getvalue()),key=len)
        except (OSError, ValueError):
            pass
        self.raster_cache[part]=data
        return data

    def copy_related(self, context, node, parts):
        relations = []
        for ident in sorted(references(node)):
            match = self.relations(context).get(ident)
            if not match or match[0].rsplit("/", 1)[-1] not in ALLOWED:
                continue
            typ, dest = match
            if dest in {"ppt/presentation.xml", "ppt/slides/slide1.xml", "ppt/slideMasters/slideMaster1.xml",
                        "ppt/slideLayouts/slideLayout1.xml", "ppt/theme/libraryTheme.xml"}:
                continue
            if dest not in parts:
                data = self.read_dependency(dest)
                if data is None:
                    continue
                if dest.endswith(".xml"):
                    child = xml(data)
                    parts[dest] = b""
                    subrels = self.copy_related(dest, child, parts)
                    if subrels:
                        parts[relpath(dest)] = relxml(subrels)
                    data = serial(child)
                parts[dest] = data
            relations.append((ident, typ, dest))
        keep = {line[0] for line in relations}
        for item in list(node.iter()):
            for attr, value in list(item.attrib.items()):
                if attr.startswith("{" + R + "}") and value not in keep:
                    del item.attrib[attr]
        # A missing or corrupt raster part cannot produce a valid p:pic. Keep the
        # other editable components and omit this damaged image's drawing node.
        for picture in list(node.iter(tag("p","pic"))):
            if not any(ref in keep for ref in references(picture)) and picture.getparent() is not None:
                picture.getparent().remove(picture)
        return relations


def sanitize(node):
    # Slide timing, source notes, action hyperlinks, embedded OLE and audio are intentionally excluded.
    for element in list(node.iter()):
        name = local(element)
        parent = element.getparent()
        if parent is not None and name in {"hlinkClick", "hlinkMouseOver", "oleObj", "videoFile", "audioFile",
                                           "wavAudioFile", "audioCd", "custDataLst", "extLst", "ph"}:
            parent.remove(element)
        if parent is not None and name == "graphicFrame":
            data = element.find("a:graphic/a:graphicData", NS)
            if data is None or data.get("uri") not in GRAPHIC_URIS:
                parent.remove(element)


def write_types(parts, source):
    typ = ET.Element(f"{{{CT}}}Types", nsmap={None: CT})
    for ext, mime in {"rels": "application/vnd.openxmlformats-package.relationships+xml",
                      "xml": "application/xml", **source.defaults}.items():
        if ext and mime and (ext in {"rels", "xml"} or any(item.lower().endswith("." + ext) for item in parts)):
            ET.SubElement(typ, f"{{{CT}}}Default", Extension=ext, ContentType=mime)
    pkgtype = "application/vnd.openxmlformats-officedocument.presentationml."
    required = {"ppt/presentation.xml": pkgtype + "presentation.main+xml",
                "ppt/slideMasters/slideMaster1.xml": pkgtype + "slideMaster+xml",
                "ppt/slideLayouts/slideLayout1.xml": pkgtype + "slideLayout+xml",
                "ppt/slides/slide1.xml": pkgtype + "slide+xml",
                "ppt/theme/libraryTheme.xml": "application/vnd.openxmlformats-officedocument.theme+xml"}
    for part in parts:
        mime = required.get(part, source.overrides.get(part))
        if mime:
            ET.SubElement(typ, f"{{{CT}}}Override", PartName="/" + part, ContentType=mime)
    return serial(typ)


def build(source, slide_part, original, objects, cx, cy, include_bg=False, fallback_bg=None):
    theme, clrmap, txstyles, bg = source.inheritance(slide_part, original)
    cm = " ".join(f'{key}="{value}"' for key, value in clrmap.items() if key in COLOR_MAP and value in COLOR_MAP.values())
    # Keep the original theme color map, but detach any decorative master objects.
    master = xmlroot("sldMaster", f'<p:cSld name="素材母版"><p:spTree>{MIN_GROUP}</p:spTree></p:cSld>'
                     f'<p:clrMap {cm}/><p:sldLayoutIdLst><p:sldLayoutId id="2147483649" r:id="rLayout"/></p:sldLayoutIdLst>{txstyles}')
    layout = xmlroot("sldLayout", f'<p:cSld name="素材"><p:spTree>{MIN_GROUP}</p:spTree></p:cSld>'
                     '<p:clrMapOvr><a:masterClrMapping/></p:clrMapOvr>', 'type="blank" preserve="1"')
    presentation = xmlroot("presentation", '<p:sldMasterIdLst><p:sldMasterId id="2147483648" r:id="rMaster"/></p:sldMasterIdLst>'
                           '<p:sldIdLst><p:sldId id="256" r:id="rSlide"/></p:sldIdLst>'
                           f'<p:sldSz cx="{cx}" cy="{cy}"/><p:notesSz cx="6858000" cy="9144000"/>')
    slide = xml(xmlroot("sld", f'<p:cSld><p:spTree>{MIN_GROUP}</p:spTree></p:cSld>',
                        'showMasterSp="0"'))
    cs = slide.find("p:cSld", NS)
    sp_tree = cs.find("p:spTree", NS)
    if include_bg:
        if bg is not None:
            cs.insert(0, deepcopy(bg))
        elif fallback_bg is not None:
            background = ET.Element(tag("p","bg"))
            properties = ET.SubElement(background,tag("p","bgPr"))
            fill = ET.SubElement(properties,tag("a","solidFill"))
            ET.SubElement(fill,tag("a","srgbClr"),val="".join(f"{c:02X}" for c in fallback_bg))
            ET.SubElement(properties,tag("a","effectLst"))
            cs.insert(0,background)
    for shape in objects:
        sp_tree.append(shape)
    cm_override = original.find("p:clrMapOvr", NS)
    if cm_override is not None:
        slide.append(deepcopy(cm_override))
    sanitize(slide)
    # Shape IDs only need to be unique within the derived slide. Diagram connectors
    # still reference the IDs of their original endpoints.
    assigned = {1}
    ids = [int(item.get("id")) for item in slide.iter(tag("p", "cNvPr")) if (item.get("id") or "").isdigit()]
    next_id = max(ids, default=1) + 1
    for item in list(slide.iter(tag("p", "cNvPr")))[1:]:
        old = item.get("id")
        if old is None or not old.isdigit() or int(old) in assigned:
            item.set("id", str(next_id))
            next_id += 1
        else:
            assigned.add(int(old))
    for item in slide.iter():
        if local(item) in {"stCxn", "endCxn"} and int(item.get("id", "0")) not in assigned:
            item.getparent().remove(item)
    parts = {
        "_rels/.rels": relxml([("rPresentation", "officeDocument", "ppt/presentation.xml")]),
        "ppt/presentation.xml": presentation,
        "ppt/_rels/presentation.xml.rels": relxml([("rMaster", "slideMaster", "ppt/slideMasters/slideMaster1.xml"),
                                                   ("rSlide", "slide", "ppt/slides/slide1.xml")]),
        "ppt/slideMasters/slideMaster1.xml": master,
        "ppt/slideMasters/_rels/slideMaster1.xml.rels": relxml([("rTheme", "theme", "ppt/theme/libraryTheme.xml"),
                                                               ("rLayout", "slideLayout", "ppt/slideLayouts/slideLayout1.xml")]),
        "ppt/theme/libraryTheme.xml": theme,
        "ppt/slideLayouts/slideLayout1.xml": layout,
        "ppt/slideLayouts/_rels/slideLayout1.xml.rels": relxml([("rMaster", "slideMaster", "ppt/slideMasters/slideMaster1.xml")]),
    }
    slide_rels = source.copy_related(slide_part, slide, parts)
    parts["ppt/slides/slide1.xml"] = serial(slide)
    parts["ppt/slides/_rels/slide1.xml.rels"] = relxml([("rLibraryLayout", "slideLayout", "ppt/slideLayouts/slideLayout1.xml"), *slide_rels])
    parts["[Content_Types].xml"] = write_types(parts, source)
    output = BytesIO()
    # Leave the OOXML parts uncompressed here. The surrounding asset ZIP then
    # compresses the whole package, including recurring Office markup.
    with ZipFile(output, "w") as archive:
        for name, data in parts.items():
            archive.writestr(ZipInfo(name), data)
    return output.getvalue()
