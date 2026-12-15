"""Deduplicate identical internal PowerPoint parts in an installable library archive."""
from argparse import ArgumentParser
from hashlib import sha256
from io import BytesIO
from pathlib import Path
from zipfile import ZIP_DEFLATED, ZipFile, ZipInfo
import json


def main():
    parser = ArgumentParser(description=__doc__)
    parser.add_argument("source", type=Path)
    parser.add_argument("destination", type=Path)
    args = parser.parse_args()
    with ZipFile(args.source) as source, ZipFile(args.destination, "w") as output:
        packed = {}
        blobs = set()
        index = source.read("catalog.json")

        def put(name, data):
            part = ZipInfo(name)
            part.compress_type = ZIP_DEFLATED
            output.writestr(part, data, compresslevel=7)

        put("catalog.json", index)
        for asset in json.loads(index)["Assets"]:
            ident = asset["Id"].replace("-", "")
            put(ident + "/preview.png", source.read(ident + "/preview.png"))
            file = ident + "/asset" + asset["Extension"]
            payload = source.read(file)
            if asset["Extension"] != ".pptx":
                put(file, payload)
                continue
            with ZipFile(BytesIO(payload)) as slides:
                parts = []
                for part in slides.namelist():
                    data = slides.read(part)
                    digest = sha256(data).hexdigest()
                    if digest not in blobs:
                        put("parts/" + digest, data)
                        blobs.add(digest)
                    parts.append({"Name": part, "Hash": digest})
                packed[ident] = parts
        put("packed-parts.json", json.dumps(packed, separators=(",", ":")).encode())
    print("Deduplicated", len(packed), "PowerPoint assets into", len(blobs), "unique parts.")


if __name__ == "__main__":
    main()
