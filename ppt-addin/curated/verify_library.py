"""Check portable package consistency and all nested native PowerPoint files."""
import argparse
from collections import Counter
from hashlib import sha256
from io import BytesIO
import json
from pathlib import Path
from posixpath import dirname, join, normpath
from zipfile import ZipFile

from lxml import etree as ET
from PIL import Image
from native_parts import NS, P, PKG, tag


def validate_presentation(data):
    with ZipFile(BytesIO(data)) as deck:
        names = set(deck.namelist())
        root = ET.fromstring(deck.read("ppt/slides/slide1.xml"))
        assert root.find("p:timing", NS) is None and root.find("p:transition", NS) is None
        has_shape = any(len(list(root.iter(tag("p", name)))) for name in ("sp","pic","cxnSp","graphicFrame"))
        assert has_shape, "the derived slide has no usable object"
        for name in names:
            if not name.endswith(".rels"):
                continue
            folder = dirname(dirname(name))
            relations = ET.fromstring(deck.read(name))
            assert relations.tag == f"{{{PKG}}}Relationships"
            identifiers = set()
            for rel in relations:
                assert rel.get("TargetMode") != "External"
                dest = rel.get("Target")
                assert dest
                part = dest.lstrip("/") if dest.startswith("/") else normpath(join(folder, dest))
                assert part in names, (name, part)
                assert rel.get("Id") not in identifiers, (name, rel.get("Id"))
                identifiers.add(rel.get("Id"))
    return True


def read_payload(archive, asset, packed, verified):
    key=asset["Id"].replace("-","")
    if key not in packed:
        return archive.read(key+"/asset"+asset["Extension"])
    output=BytesIO()
    with ZipFile(output,"w") as deck:
        for part in packed[key]:
            digest=part["Hash"]
            content=archive.read("parts/"+digest)
            if digest not in verified:
                assert sha256(content).hexdigest()==digest
                verified.add(digest)
            deck.writestr(part["Name"],content)
    return output.getvalue()


def main():
    p=argparse.ArgumentParser(description=__doc__)
    p.add_argument("archive",type=Path)
    args=p.parse_args()
    with ZipFile(args.archive) as z:
        catalog=json.loads(z.read("catalog.json"))
        kinds=Counter()
        sources=set()
        errors=[]
        packed=json.loads(z.read("packed-parts.json")) if "packed-parts.json" in z.namelist() else {}
        if not packed:
            assert len(z.namelist())==2*len(catalog["Assets"])+1
        verified=set()
        assert len({x["Id"] for x in catalog["Assets"]})==len(catalog["Assets"])
        for asset in catalog["Assets"]:
            key=asset["Id"].replace("-","")+"/"
            try:
                with Image.open(BytesIO(z.read(key+"preview.png"))) as preview:
                    assert preview.width>0 and preview.height>0
                    preview.verify()
                data=read_payload(z,asset,packed,verified)
                if asset["Extension"]==".pptx":
                    validate_presentation(data)
                else:
                    with Image.open(BytesIO(data)) as image:
                        image.verify()
                kinds[asset["Kind"]]+=1
                sources.add(next(t for t in asset["Tags"].split(",") if t.endswith((".pptx",".ppt"))))
            except Exception as e:
                errors.append((asset["Id"],asset["Name"],repr(e)))
        print("Verified assets:",sum(kinds.values()),"types:",dict(kinds),"sources:",len(sources),"failures:",len(errors))
        for row in errors:
            print(*row,sep="\t")
        if errors or len(sources)!=24:
            raise SystemExit(1)


if __name__=="__main__":
    main()
