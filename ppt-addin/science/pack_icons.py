"""Build the multilingual science, animal, flag, and everyday-object expansion."""
from argparse import ArgumentParser
from collections import Counter
from hashlib import sha256
from io import BytesIO
from pathlib import Path
from uuid import UUID, uuid5
from zipfile import ZIP_DEFLATED, ZipFile, ZipInfo
import json
import re
import unicodedata

import cairosvg
from lxml import etree as ET
from PIL import Image
from original_icons import records as original_records

HERE=Path(__file__).resolve().parent
PREFIX="图标/"
UUID_NAMESPACE=UUID("9de8e9e7-1a22-41c7-837e-17883caa0c74")
UNSORTED="b7196a39-cfc6-46d1-be18-e7e53e5d9512"
SVG="http://www.w3.org/2000/svg"
LICENSES = {
    "cc-0": "https://creativecommons.org/publicdomain/zero/1.0/",
    "cc-by-4.0": "https://creativecommons.org/licenses/by/4.0/",
    "cc-by-3.0": "https://creativecommons.org/licenses/by/3.0/",
    "cc-by-sa-4.0": "https://creativecommons.org/licenses/by-sa/4.0/",
    "cc-by-sa-3.0": "https://creativecommons.org/licenses/by-sa/3.0/",
}

def rows(name):
    for row in (HERE / name).read_text(encoding="utf-8").splitlines():
        if row and not row.startswith("#"):
            yield row.split("\t")

def pairs(text):
    return [tuple(item.split(":",1)) for item in text.split("|")]

def clean_name(name):
    text = unicodedata.normalize("NFKC", name).lower()
    text = re.sub(r"(徽标|素材|线条图标|灰色图标|黑色图标|彩色图标|实心图标)$","",text)
    return re.sub(r"[^\w\u4e00-\u9fff]","",text)

def old_names(paths):
    names=set()
    for p in paths:
        with ZipFile(p) as archive:
            for item in json.loads(archive.read("catalog.json"))["Assets"]:
                if item["Kind"]==0:
                    names.add(clean_name(item["Name"].split(" · ",1)[0]))
    return names

def make_svg(data, description, accent=None):
    parser=ET.XMLParser(resolve_entities=False, no_network=True, remove_comments=False)
    graphic=ET.fromstring(data,parser)
    if graphic.tag!="{"+SVG+"}svg":
        raise ValueError("Not an SVG")
    for elt in list(graphic.iter()):
        if not isinstance(elt.tag,str):
            continue
        kind=ET.QName(elt).localname
        if kind in {"script","foreignObject","iframe","object","embed","animate","animateTransform","set"}:
            if elt.getparent() is not None:
                elt.getparent().remove(elt)
            continue
        for key,value in list(elt.attrib.items()):
            local=ET.QName(key).localname
            if local.lower().startswith("on") or (local=="href" and not value.startswith(("#","data:image/"))):
                del elt.attrib[key]
    if accent:
        graphic.set("fill",accent)
    if not graphic.get("viewBox"):
        w=graphic.get("width","")
        h=graphic.get("height","")
        sizes=[re.fullmatch(r"([0-9.]+)(?:px)?",dim) for dim in (w,h)]
        if all(sizes):
            graphic.set("viewBox",f"0 0 {sizes[0][1]} {sizes[1][1]}")
    meta=ET.Element("{"+SVG+"}metadata")
    meta.text=description
    graphic.insert(0,meta)
    return ET.tostring(graphic,encoding="UTF-8",xml_declaration=True)

def thumbnail(data):
    render=cairosvg.svg2png(bytestring=data,output_width=176,output_height=144)
    with Image.open(BytesIO(render)) as thumb:
        rgba=thumb.convert("RGBA")
    bbox=rgba.getbbox()
    if not bbox:
        raise ValueError("Blank SVG")
    px=rgba.crop(bbox)
    px.thumbnail((158,124),Image.Resampling.LANCZOS)
    canvas=Image.new("RGBA",(172,136))
    canvas.alpha_composite(px,((172-px.width)//2,(136-px.height)//2))
    file=BytesIO()
    canvas.quantize(colors=128,method=Image.Quantize.FASTOCTREE,dither=Image.Dither.NONE).save(file,"PNG",optimize=True)
    return file.getvalue()

class Pack:
    def __init__(self, archive, old):
        self.archive = archive
        self.assets = []
        self.categories=[{"Id":UNSORTED,"Parent":None,"Name":"未分类"}]
        self.catids={}
        self.by_group=Counter()
        self.used_keys=set()
        self.known_daily=old
        self.flag_countries=0
        self.icon_report=[]

    def write(self, key, data):
        info=ZipInfo(key)
        info.compress_type=ZIP_DEFLATED
        self.archive.writestr(info,data,compresslevel=7)

    def category(self, path):
        if path not in self.catids:
            upper,sep,label=path.rpartition("/")
            parent=self.category(upper) if sep else None
            prefix=UUID(parent).hex if parent else "root"
            digest=sha256(f"IconShapes.Category.v1/preset:{prefix}/{label}".encode()).digest()
            ident=str(UUID(bytes_le=digest[:16]))
            self.categories.append({"Id":ident,"Name":label,"Parent":parent})
            self.catids[path]=ident
        return self.catids[path]

    def add(self, subgroup, name, source, key, data, credit, tokens=(), color=None):
        id_key=source + "/" + key
        # One drawing per upstream ID even if it appears in two curated branches.
        if id_key in self.used_keys:
            return False
        top=subgroup.split("/")[0]
        words=clean_name(name)
        if top=="日常物品" and words in self.known_daily:
            return False
        try:
            payload=make_svg(data,credit,color)
            picture=thumbnail(payload)
        except Exception as error:
            raise ValueError(f"Cannot package {name} ({source}/{key}): {error}") from error
        ident=uuid5(UUID_NAMESPACE,id_key)
        tags=[name,*subgroup.split("/"),"扩充图标",source,*tokens]
        asset={"Id":str(ident),"Name":name,"CategoryId":self.category(PREFIX+subgroup),"Tags":",".join(dict.fromkeys(tags)),
               "Kind":0,"Extension":".svg","BuiltIn":True,"Version":1}
        self.write(ident.hex+"/asset.svg",payload)
        self.write(ident.hex+"/preview.png",picture)
        self.assets.append(asset)
        self.by_group[top]+=1
        self.used_keys.add(id_key)
        self.icon_report.append({"id":str(ident),"name":name,"category":subgroup,"source":source,"key":key})
        if top=="日常物品":
            self.known_daily.add(words)
        return True

    def finish(self):
        catalog={"Schema":2,"CategoryTree":self.categories,"Assets":self.assets}
        self.write("catalog.json",json.dumps(catalog,ensure_ascii=False,separators=(",",":")).encode())

def add_bio(pack, root):
    icon_root=root/"static/icons"
    for group,cat,entries in rows("science.tsv"):
        for name,stem in pairs(entries):
            candidates=sorted(icon_root.glob(f"*/{cat}/*/{stem}.svg"))
            candidates=[p for p in candidates if p.relative_to(icon_root).parts[0] in LICENSES]
            if not candidates:
                raise FileNotFoundError(f"Bioicons: {cat}/{stem}")
            path=min(candidates,key=lambda p:list(LICENSES).index(p.relative_to(icon_root).parts[0]))
            rel=path.relative_to(icon_root)
            author=rel.parts[2].replace("_"," ")
            link="https://github.com/duerrsimon/bioicons/tree/30f1dd71314bf99d22668318769e5f91834660ee/static/icons/"
            license_uri=LICENSES[rel.parts[0]]
            pack.add(group,name,"Bioicons",rel.as_posix(),path.read_bytes(),
              f"{stem} by {author}, from Bioicons. Source: {link}{rel.as_posix()}. License: {license_uri}. Metadata added by IconShapes.",
              (stem,author))

def add_emoji(pack, root, animal):
    by_name={}
    for item in json.loads((root/"data/openmoji.json").read_text()):
        if not item.get("skintone"):
            by_name.setdefault(item["annotation"].casefold(),item)
    filename="animals.tsv" if animal else "everyday-emoji.tsv"
    for group,entries in rows(filename):
        for name,annotation in pairs(entries):
            item=by_name[annotation.casefold()]
            key=item["hexcode"]
            credit=f"{annotation} by {item.get('openmoji_author','OpenMoji contributors')}. OpenMoji 17.0.0, https://openmoji.org/. CC BY-SA 4.0 https://creativecommons.org/licenses/by-sa/4.0/. SVG metadata added by IconShapes."
            category=("动物科学/" if animal else "日常物品/")+group
            pack.add(category,name,"OpenMoji",key,(root/"color/svg"/(key+".svg")).read_bytes(),credit,(annotation,))

def add_mdi(pack, root):
    items={item["name"]:item for item in json.loads((root/"meta.json").read_text())}
    for group,hue,entries in rows("everyday.tsv"):
        for name,slug in pairs(entries):
            endpoint=root/"svg"/(slug+".svg")
            item=items[slug]
            author=item.get("author") or "Pictogrammers contributors"
            credit=f"{slug} by {author}, Material Design Icons 7.4.47, https://pictogrammers.com/library/mdi/icon/{slug}/. License and notices: https://github.com/Templarian/MaterialDesign/blob/v7.4.47/LICENSE. Recolored by IconShapes."
            pack.add("日常物品/"+group,name,"Material Design Icons",slug,endpoint.read_bytes(),credit,(slug,),color="#"+hue)

def add_flags(pack, root):
    for region,zh,kind,code,iso3,en in rows("flags.tsv"):
        credit=f"{en} ({code.upper()}). Flag artwork from the Wikimedia Commons-sourced country-flags collection, https://github.com/hampusborgos/country-flags/blob/c09927e63705529bbf59ca6684cd9b23225dddad/svg/{code}.svg. Metadata added by IconShapes."
        title=zh+("国旗" if kind=="国家" else "旗帜")
        if pack.add("国旗与地区旗帜/"+region,title,"Country flags",code,(root/"svg"/(code+".svg")).read_bytes(),
            credit,(zh,en,code.upper(),iso3,"国旗","旗帜",kind)) and kind=="国家":
            pack.flag_countries+=1

def main():
    parser=ArgumentParser(description=__doc__)
    parser.add_argument("sources",type=Path,help="directory containing bioicons, mdi, openmoji and country-flags")
    parser.add_argument("destination",type=Path)
    parser.add_argument("--existing",type=Path,nargs="*",default=[])
    parser.add_argument("--report",type=Path,required=True)
    args=parser.parse_args()
    with ZipFile(args.destination,"w") as archive:
        p=Pack(archive,old_names(args.existing))
        for group,name,key,data in original_records():
            p.add(group,name,"IconShapes 原创",key,data.encode(),"Original educational pictogram by IconShapes.",(key,))
        add_bio(p,args.sources/"bioicons")
        add_emoji(p,args.sources/"openmoji",True)
        add_flags(p,args.sources/"country-flags")
        add_emoji(p,args.sources/"openmoji",False)
        add_mdi(p,args.sources/"mdi")
        assert p.by_group["日常物品"]>=200
        assert p.flag_countries==195
        p.finish()
        report={"total":len(p.assets),"groups":dict(p.by_group),"countries":p.flag_countries,"items":p.icon_report}
        args.report.write_text(json.dumps(report,ensure_ascii=False,indent=2)+"\n",encoding="utf-8")
        print({key:v for key,v in report.items() if key!="items"})

if __name__=="__main__":
    main()
